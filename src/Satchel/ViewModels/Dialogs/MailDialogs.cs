using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Mail;

namespace Satchel.ViewModels.Dialogs;

/// <summary>One step of the Google setup, with the page it happens on.</summary>
public sealed record SetupStep(int Number, string Title, string Text, string? Url, string? LinkText);

/// <summary>
/// Connecting Gmail needs a Google "app" of your own (Google doesn't let one shared app read strangers' mail without a
/// review): a free Google Cloud project with the Gmail API on and a "Desktop app" sign-in client. The dialog walks through it
/// and takes the downloaded JSON file (or the id and secret). Returns true when saved.
/// </summary>
public sealed partial class GoogleSetupDialogViewModel : DialogViewModel
{
    private readonly MailService _mail;

    public GoogleSetupDialogViewModel(MailService mail)
    {
        _mail = mail;
        _ = LoadAsync();
    }

    public override double DialogWidth => 640;

    public IReadOnlyList<SetupStep> Steps { get; } =
    [
        new(1, "Create a project", "In Google Cloud (free, with your Google account), make a new project — call it “Satchel”.",
            "https://console.cloud.google.com/projectcreate", "Open Google Cloud"),
        new(2, "Switch on the Gmail API", "With the project selected: APIs & Services → Library → Gmail API → Enable.",
            "https://console.cloud.google.com/apis/library/gmail.googleapis.com", "Gmail API"),
        new(3, "Describe the app", "Google Auth Platform → Get started: app name “Satchel”, your email, Audience “External”, your email again as the contact.",
            "https://console.cloud.google.com/auth/overview", "Google Auth Platform"),
        new(4, "Let yourself in", "Audience → Test users → add every Gmail address you want in Satchel. (Optional: “Publish app” so Google stops asking you to sign in again every 7 days — it then shows a “Google hasn't verified this app” page once: it's your own app, so Advanced → Go to Satchel.)",
            "https://console.cloud.google.com/auth/audience", "Audience"),
        new(5, "Make the sign-in client", "Clients → Create client → Application type “Desktop app” → Create → Download JSON.",
            "https://console.cloud.google.com/auth/clients", "Clients"),
        new(6, "Bring it into Satchel", "Load the JSON file below (or paste the client ID and secret). Then Connect Gmail opens Google's sign-in in your browser.", null, null),
    ];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _clientId = "";
    [ObservableProperty] private string _clientSecret = "";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private bool _isConfigured;

    private async Task LoadAsync()
    {
        if (await _mail.GetAppAsync() is { } app)
        {
            ClientId = app.ClientId;
            ClientSecret = app.ClientSecret;
            IsConfigured = true;
        }
    }

    [RelayCommand]
    private void OpenLink(string? url)
    {
        if (!string.IsNullOrEmpty(url)) Behaviors.UiCommands.OpenLink(url);
    }

    [RelayCommand]
    private void LoadJson()
    {
        var dialog = new OpenFileDialog { Title = "The JSON file Google gave you (client_secret_….json)", Filter = "JSON|*.json|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var app = GoogleApp.FromJson(File.ReadAllText(dialog.FileName));
            if (app == null) { Error = "That file has no client ID in it — it should be the one from Clients → Download JSON."; return; }
            ClientId = app.ClientId;
            ClientSecret = app.ClientSecret;
            Error = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error = "Couldn't read the file: " + ex.Message; }
    }

    private bool CanSave => ClientId.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        var id = ClientId.Trim();
        if (!id.EndsWith(".apps.googleusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            Error = "A client ID ends with “.apps.googleusercontent.com”.";
            return;
        }
        await _mail.SaveAppAsync(new GoogleApp { ClientId = id, ClientSecret = ClientSecret.Trim() });
        Close(true);
    }
}

/// <summary>
/// Waiting for Google: the browser shows Google's sign-in, and this dialog waits for the answer (or Cancel). Returns the
/// account once it's connected.
/// </summary>
public sealed partial class MailSignInDialogViewModel : DialogViewModel
{
    private readonly CancellationTokenSource _cts = new();

    public MailSignInDialogViewModel(Func<CancellationToken, Task<MailAccount>> work, string heading)
    {
        Heading = heading;
        _ = RunAsync(work);
    }

    public string Heading { get; }
    public override double DialogWidth => 460;
    public override bool CloseOnBackdrop => false;

    [ObservableProperty] private string _status = "Your browser opens Google's sign-in. Pick the account, allow Satchel to read, compose and send mail, then come back here.";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private bool _isWorking = true;

    private async Task RunAsync(Func<CancellationToken, Task<MailAccount>> work)
    {
        try
        {
            var account = await work(_cts.Token);
            Close(account);
        }
        catch (OperationCanceledException)
        {
            if (!_cts.IsCancellationRequested) { IsWorking = false; Error = "Google's page didn't answer within 5 minutes. Try again."; }
        }
        catch (Exception ex)
        {
            IsWorking = false;
            Error = ex.Message;
            if (ex is not (InvalidOperationException or GmailException or GoogleSignInExpiredException)) App.Log("Mail sign-in", ex);
        }
    }

    [RelayCommand]
    private void Stop()
    {
        _cts.Cancel();
        Cancel();
    }

    protected override void OnClosing(object? result) => _cts.Cancel();
}
