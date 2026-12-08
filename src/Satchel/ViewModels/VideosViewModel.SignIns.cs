using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Services.Downloads;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>A site read with your browser's sign-in, in Videos → Downloads: "Vimeo · Firefox".</summary>
public sealed record SiteSignInLine(string Site, string Name, string Browser)
{
    public string Text => $"{Name} · {Browser}";
    public string Tip => $"{Name} ({Site}) is read with your {Browser} sign-in. ✕ forgets it: Satchel asks again the next time {Name} wants you signed in.";
}

/// <summary>
/// 2.0.0 (46): sites that want you signed in (Vimeo, Reddit, Instagram…) read with your browser's sign-in — asked first, once
/// per site (<see cref="AskSignInAsync"/>); Downloads lists the sites, to forget one.
/// </summary>
public partial class VideosViewModel
{
    private SiteSignIns _signIns = null!;

    public ObservableCollection<SiteSignInLine> SignIns { get; } = [];
    public bool HasSignIns => SignIns.Count > 0;

    private void InitSignIns(SiteSignIns signIns)
    {
        _signIns = signIns;
        _signIns.Changed += RefreshSignIns;
        RefreshSignIns();
    }

    private void DisposeSignIns() => _signIns.Changed -= RefreshSignIns;

    private void RefreshSignIns()
    {
        SignIns.Clear();
        foreach (var (site, name, browser) in _signIns.All) SignIns.Add(new SiteSignInLine(site, name, browser));
        OnPropertyChanged(nameof(HasSignIns));
    }

    /// <summary>Tests: the answer to the question, instead of the window (null: not now).</summary>
    internal static Func<string, IReadOnlyList<SiteSignIns.Browser>, string?>? SignInAnswerForTest { get; set; }

    /// <summary>The site wants you signed in: which browser's sign-in to read it with (null: not now — asked again next time).</summary>
    private async Task<string?> AskSignInAsync(string site, IReadOnlyList<SiteSignIns.Browser> browsers)
    {
        if (SignInAnswerForTest is { } test) return test(site, browsers);
        return await _dialogs.ShowAsync(new SiteSignInDialogViewModel(site, browsers)) as string;
    }

    [RelayCommand]
    private void ForgetSignIn(SiteSignInLine? line)
    {
        if (line == null) return;
        _signIns.Forget(line.Site);
        _toasts.Info($"{line.Name} isn't read with your browser's sign-in any more — Satchel asks again when it wants you signed in");
    }
}
