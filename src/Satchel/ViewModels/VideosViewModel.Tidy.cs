using CommunityToolkit.Mvvm.Input;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>After 1.6.2: the tab's tidy-up (<see cref="VideoTidy"/>) — the rules and what they'd take in a window; one Undo for all that went.</summary>
public partial class VideosViewModel
{
    [RelayCommand]
    private async Task TidyUp()
    {
        var dialog = new VideoTidyDialogViewModel(_store, _settings, VideoTidy.Busy());
        if (await _dialogs.ShowAsync(dialog) is not VideoTidy.Result done) return;
        ClearPick();
        if (!_disposed) await LoadAsync();
        _ = _feed.PublishUnseenAsync();
        var text = $"{VideosText(done.Count)} tidied away, into Recently deleted" + (done.Bytes > 0 ? $" (their pictures: about {Core.Format.Bytes(done.Bytes)})" : "");
        _toasts.Show(text, ToastKind.Info, "Undo", async () =>
        {
            var back = await _store.RestoreFromBinAsync(done.Entry);
            if (back.Problem != null) { _toasts.Warning("Couldn't bring them back: " + back.Problem); return; }
            if (!_disposed) await LoadAsync();
            _ = _feed.PublishUnseenAsync();
        }, durationMs: 10000);
    }
}
