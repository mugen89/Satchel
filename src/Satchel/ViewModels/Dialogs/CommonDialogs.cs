using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

public sealed partial class ConfirmDialogViewModel : DialogViewModel
{
    public ConfirmDialogViewModel(string title, string message, string confirmText, string cancelText, bool danger)
    {
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        CancelText = cancelText;
        IsDanger = danger;
    }

    public string Title { get; }
    public string Message { get; }
    public string ConfirmText { get; }
    public string CancelText { get; }
    public bool IsDanger { get; }
    public string Glyph => IsDanger ? Glyphs.Warning : Glyphs.Info;
    public override double DialogWidth => 420;

    /// <summary>1.5.15: "Don't ask again in Videos" — a tick for windows that can be turned off; null = there's none.</summary>
    public string? DontAskText { get; init; }
    public bool HasDontAsk => !string.IsNullOrEmpty(DontAskText);
    [ObservableProperty] private bool _dontAsk;

    [RelayCommand]
    private void Confirm() => Close(true);
}

/// <summary>2.0.0: a date to pick — "A due date for 3 tasks". Gives the date (no time), or nothing when cancelled.</summary>
public sealed partial class PickDateDialogViewModel : DialogViewModel
{
    public PickDateDialogViewModel(string title, string? message, DateTime initial, string confirmText = "Set")
    {
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        _date = initial.Date;
    }

    public string Title { get; }
    public string? Message { get; }
    public string ConfirmText { get; }
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
    public override double DialogWidth => 400;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private DateTime? _date;

    private bool CanConfirm => Date.HasValue;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm() => Close(Date!.Value.Date);
}

public sealed partial class PromptDialogViewModel : DialogViewModel
{
    private readonly bool _allowEmpty;

    public PromptDialogViewModel(string title, string? message, string initial, string placeholder, string confirmText, bool allowEmpty = false)
    {
        _allowEmpty = allowEmpty;
        Title = title;
        Message = message;
        Placeholder = placeholder;
        ConfirmText = confirmText;
        _value = initial;
    }

    public string Title { get; }
    public string? Message { get; }
    public string Placeholder { get; }
    public string ConfirmText { get; }
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);
    public override double DialogWidth => 420;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private string _value;

    private bool CanConfirm => _allowEmpty || !string.IsNullOrWhiteSpace(Value);

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm() => Close(Value.Trim());
}
