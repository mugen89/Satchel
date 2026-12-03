using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Satchel.Services;

/// <summary>Base for in-window modal dialogs. Views are resolved by DataTemplate.</summary>
public abstract partial class DialogViewModel : ObservableObject
{
    private readonly TaskCompletionSource<object?> _completion = new();

    [ObservableProperty] private bool _isClosing;

    internal DialogService? Host { get; set; }

    /// <summary>The window it shows in: null = the main window, or a tab in its own window (2.0.0).</summary>
    internal object? Place { get; set; }

    public Task<object?> Completion => _completion.Task;

    public virtual double DialogWidth => 460;
    public virtual bool CloseOnBackdrop => true;
    public virtual bool CloseOnEscape => true;

    [RelayCommand]
    public void Cancel() => Close(null);

    public void Close(object? result)
    {
        if (_completion.Task.IsCompleted) return;
        OnClosing(result);
        _completion.TrySetResult(result);
        Host?.Remove(this);
    }

    protected virtual void OnClosing(object? result) { }
}

public sealed class DialogService
{
    public ObservableCollection<DialogViewModel> Dialogs { get; } = [];

    public bool HasDialog => Dialogs.Count > 0;

    public async Task<object?> ShowAsync(DialogViewModel dialog)
    {
        dialog.Host = this;
        // in the window you're using (a tab in its own window, or the main one)
        dialog.Place ??= Core.WindowPlaces.Current;
        Dialogs.Add(dialog);
        return await dialog.Completion;
    }

    public async Task<T?> ShowAsync<T>(DialogViewModel dialog)
    {
        var result = await ShowAsync(dialog);
        return result is T t ? t : default;
    }

    internal async void Remove(DialogViewModel dialog)
    {
        dialog.IsClosing = true;
        await Task.Delay(Core.Anim.Enabled ? 160 : 0);
        Dialogs.Remove(dialog);
    }

    /// <summary>Esc: the top dialog of that window (null = the main window) goes.</summary>
    public bool CloseTop(object? place = null)
    {
        var top = Dialogs.LastOrDefault(d => !d.IsClosing && ReferenceEquals(d.Place, place));
        if (top == null || !top.CloseOnEscape) return false;
        top.Cancel();
        return true;
    }

    /// <summary>A dialog is open in that window (null = the main window).</summary>
    public bool IsOpenIn(object? place) => Dialogs.Any(d => ReferenceEquals(d.Place, place));

    /// <summary>A dialog covers this window (a web view in it steps aside).</summary>
    public bool Covers(System.Windows.Window? window) => IsOpenIn(Core.WindowPlaces.PlaceOf(window));

    /// <summary>A tab's window closes: its dialogs are cancelled.</summary>
    public void CancelIn(object place)
    {
        foreach (var dialog in Dialogs.Where(d => ReferenceEquals(d.Place, place)).ToList()) dialog.Cancel();
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText = "OK", bool danger = false, string cancelText = "Cancel")
    {
        var result = await ShowAsync(new ViewModels.Dialogs.ConfirmDialogViewModel(title, message, confirmText, cancelText, danger));
        return result is true;
    }

    /// <summary>Asks for a line of text; null when cancelled. <paramref name="allowEmpty"/> lets an empty answer through (to clear something).</summary>
    public async Task<string?> PromptAsync(string title, string? message = null, string initial = "", string placeholder = "", string confirmText = "Save", bool allowEmpty = false)
    {
        var result = await ShowAsync(new ViewModels.Dialogs.PromptDialogViewModel(title, message, initial, placeholder, confirmText, allowEmpty));
        return result as string;
    }
}
