using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel.Controls;

/// <summary>
/// 2.0.0 (Files where they make sense): the files kept with a contact, a project, a task, a Home &amp; car thing, a meter, a
/// licence or a trip. Each one is in the File vault — encrypted, in Satchel's data on the drive — and opens from there (a
/// copy, in the app Windows uses for it). Added from this computer (or dropped here) or picked from the File vault; taken
/// off, a file stays in the File vault. Reads them again when it's shown, when the thing changes and when the vault does.
/// </summary>
public partial class FileBox : UserControl
{
    private int _request;
    private FileVault? _watched;

    public FileBox()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible) Reading = ReloadAsync(); };
        Loaded += (_, _) =>
        {
            if (_watched != null || App.Services?.GetService<FileVault>() is not { } vault) return;
            _watched = vault;
            vault.Changed += OnVaultChanged;
            Show(Files);
        };
        Unloaded += (_, _) =>
        {
            if (_watched != null) _watched.Changed -= OnVaultChanged;
            _watched = null;
        };
    }

    /// <summary>What it's on: a <see cref="FileLinks"/> owner's key — "contact", "project", "task", "home", "meter", "license", "trip".</summary>
    public static readonly DependencyProperty OwnerProperty = DependencyProperty.Register(
        nameof(Owner), typeof(string), typeof(FileBox), new PropertyMetadata("", OnTargetChanged));
    public string Owner { get => (string)GetValue(OwnerProperty); set => SetValue(OwnerProperty, value); }

    public static readonly DependencyProperty OwnerIdProperty = DependencyProperty.Register(
        nameof(OwnerId), typeof(int), typeof(FileBox), new PropertyMetadata(0, OnTargetChanged));
    public int OwnerId { get => (int)GetValue(OwnerIdProperty); set => SetValue(OwnerIdProperty, value); }

    /// <summary>Its name, for the picker's title ("Files for Ada Rowe").</summary>
    public static readonly DependencyProperty OwnerNameProperty = DependencyProperty.Register(
        nameof(OwnerName), typeof(string), typeof(FileBox), new PropertyMetadata(""));
    public string OwnerName { get => (string)GetValue(OwnerNameProperty); set => SetValue(OwnerNameProperty, value); }

    /// <summary>A private thing's files are private in the File vault too (the ones new to it).</summary>
    public static readonly DependencyProperty IsOwnerPrivateProperty = DependencyProperty.Register(
        nameof(IsOwnerPrivate), typeof(bool), typeof(FileBox), new PropertyMetadata(false));
    public bool IsOwnerPrivate { get => (bool)GetValue(IsOwnerPrivateProperty); set => SetValue(IsOwnerPrivateProperty, value); }

    /// <summary>A card of its own (the default), or a part of the card it's in: no frame, its title like the panel's labels.</summary>
    public static readonly DependencyProperty FramedProperty = DependencyProperty.Register(
        nameof(Framed), typeof(bool), typeof(FileBox), new PropertyMetadata(true, (d, _) => ((FileBox)d).ApplyLook()));
    public bool Framed { get => (bool)GetValue(FramedProperty); set => SetValue(FramedProperty, value); }

    /// <summary>The title's style when it isn't framed (the panel's: FieldLabel, SectionLabel…).</summary>
    public static readonly DependencyProperty TitleStyleProperty = DependencyProperty.Register(
        nameof(TitleStyle), typeof(Style), typeof(FileBox), new PropertyMetadata(null, (d, _) => ((FileBox)d).ApplyLook()));
    public Style? TitleStyle { get => (Style?)GetValue(TitleStyleProperty); set => SetValue(TitleStyleProperty, value); }

    /// <summary>Its title ("Files", "Other files for the trip").</summary>
    public static readonly DependencyProperty TitleTextProperty = DependencyProperty.Register(
        nameof(TitleText), typeof(string), typeof(FileBox), new PropertyMetadata("Files", (d, e) => ((FileBox)d).TitleRun.Text = (string)e.NewValue));
    public string TitleText { get => (string)GetValue(TitleTextProperty); set => SetValue(TitleTextProperty, value); }

    /// <summary>The files shown (for tests too).</summary>
    public IReadOnlyList<VaultFile> Files { get; private set; } = [];

    /// <summary>The last reading of them (tests wait for it).</summary>
    public Task Reading { get; private set; } = Task.CompletedTask;

#if DEBUG
    /// <summary>Tests: what Windows' picker would give (null: nothing picked).</summary>
    public static Func<string[]?>? PickCatcher { get; set; }
#endif

    private FileOwner? Kind => FileLinks.Of(Owner);
    private static DataStore? Store => App.Services?.GetService<DataStore>();
    private static FileVault? Vault => App.Services?.GetService<FileVault>();
    private static ToastService? Toasts => App.Services?.GetService<ToastService>();

    private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var box = (FileBox)d;
        // another thing: its files, not the last one's, even for a moment
        if (e.Property == OwnerIdProperty || e.Property == OwnerProperty) box.Show([]);
        if (box.IsVisible || box.OwnerId > 0) box.Reading = box.ReloadAsync();
    }

    private void OnVaultChanged() => Dispatcher.BeginInvoke(() => { if (IsLoaded) Reading = ReloadAsync(); });

    private void ApplyLook()
    {
        Frame.Style = Framed ? (Style)FindResource("Card") : null;
        if (!Framed)
        {
            Frame.Background = System.Windows.Media.Brushes.Transparent;
            Frame.Padding = new Thickness(0);
        }
        HeadIcon.Visibility = Framed ? Visibility.Visible : Visibility.Collapsed;
        Head.Style = Framed ? (Style)FindResource("FileBoxHeader") : null;
        if (!Framed) Head.Margin = new Thickness(0, 0, 0, 6);
        Title.Style = TitleStyle ?? (Style)FindResource(Framed ? "Subtitle" : "FieldLabel");
        // the panel's labels have their own room around them (a side panel's): here the box's line gives it
        if (!Framed) Title.Margin = new Thickness(0);
    }

    public async Task ReloadAsync()
    {
        int request = ++_request;
        var hidden = PrivacyState.IsTabHidden("Files") || (PrivacyState.HiddenTabs & TabBits.Files) != 0;
        if (OwnerId <= 0 || Kind is null || hidden || Store is not { } store)
        {
            Visibility = Visibility.Collapsed;
            Show([]);
            return;
        }
        Visibility = Visibility.Visible;
        try
        {
            var files = await FileLinks.FilesOfAsync(store, Owner, OwnerId);
            if (request == _request) Show(files);
        }
        catch (Exception ex) { App.Log("Files kept with " + Owner, ex); }
    }

    private void Show(IReadOnlyList<VaultFile> files)
    {
        Files = files;
        List.ItemsSource = files;
        CountRun.Text = files.Count == 0 ? "" : $"  {files.Count}";
        Empty.Text = (Kind?.Hint ?? "Files kept with it.") + " Drop one here, or Add a file….";
        Empty.Visibility = files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ----- adding -----

    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        string[]? paths;
#if DEBUG
        if (PickCatcher != null) paths = PickCatcher();
        else
#endif
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Files to keep with it", Filter = "All files|*.*", Multiselect = true };
            paths = dialog.ShowDialog() == true ? dialog.FileNames : null;
        }
        if (paths is { Length: > 0 }) await AddPathsAsync(paths);
    }

    /// <summary>Files from this computer: into the File vault (its folder for this tab), kept with this thing. Gives how many are with it now.</summary>
    public async Task<int> AddPathsAsync(IReadOnlyList<string> paths)
    {
        if (OwnerId <= 0 || Kind is not { } kind || Store is not { } store || Vault is not { } vault || paths.Count == 0) return 0;
        int owner = OwnerId;
        var had = Files.Select(f => f.Id).ToHashSet();
        var (files, problems) = await FileLinks.AddAsync(store, vault, kind, owner, paths, IsOwnerPrivate);
        if (owner == OwnerId) await ReloadAsync();
        if (files.Count == 0)
        {
            Toasts?.Warning(problems.FirstOrDefault() ?? "The file couldn't be added");
            return 0;
        }
        var added = files.Where(f => !had.Contains(f.Id)).ToList();
        var more = problems.Count == 0 ? "" : $" — {problems.Count} couldn't be: {problems[0]}";
        if (added.Count == 0) Toasts?.Info((files.Count == 1 ? files[0].DisplayName + " is" : "They're") + " kept with it already" + more);
        else Toasts?.Success((added.Count == 1 ? added[0].DisplayName + " is" : $"{added.Count} files are") + $" kept with it, in the File vault (folder {kind.Folder}){more}");
        return added.Count;
    }

    private async void OnFromVault(object sender, RoutedEventArgs e) => await PickFromVaultAsync();

    /// <summary>Files of the File vault kept with it (one picked at a time; the ones with it already aren't offered).</summary>
    public async Task<VaultFile?> PickFromVaultAsync()
    {
        if (OwnerId <= 0 || Kind is not { } kind || Store is not { } store || Vault is not { } vault
            || App.Services?.GetService<DialogService>() is not { } dialogs) return null;
        int owner = OwnerId;
        var have = Files.Select(f => f.Id).ToHashSet();
        var files = (await vault.LoadAsync()).Where(f => f.TrashedAt == null && !have.Contains(f.Id)).OrderByDescending(f => f.CreatedAt).ToList();
        if (files.Count == 0)
        {
            Toasts?.Info(have.Count == 0 ? "The File vault is empty — Add a file… takes one from this computer" : "Every file of the File vault is kept with it already");
            return null;
        }
        var options = files.Select(f => new PickOption(f.DisplayName,
            string.Join(" · ", new[] { f.Folder.Trim(), f.Subtitle, Format.Date(f.CreatedAt) }.Where(s => s.Length > 0)), f.Glyph, f)).ToList();
        var name = OwnerName.Trim();
        if (await dialogs.ShowAsync(new PickDialogViewModel("A file from the File vault", name.Length > 0 ? $"Kept with {name}." : null, options, "Search the File vault"))
            is not PickOption { Value: VaultFile file } || owner != OwnerId) return null;
        await FileLinks.LinkAsync(store, kind.Key, owner, [file.Id]);
        await ReloadAsync();
        Toasts?.Success($"{file.DisplayName} is kept with it");
        return file;
    }

    // ----- a file -----

    private async void OnOpen(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is VaultFile file) await OpenAsync(file);
    }

    /// <summary>Opens a copy from Satchel's data in its app (changes saved there are offered as a new version, like the File vault's).</summary>
    public async Task<bool> OpenAsync(VaultFile file)
    {
        if (Vault is not { } vault) return false;
        try { return await vault.OpenAsync(file); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Toasts?.Warning($"{file.DisplayName} couldn't be opened: {ex.Message}");
            return false;
        }
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: VaultFile file } button) return;
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string text, string glyph, Action act)
        {
            var item = new MenuItem { Header = text, Icon = new TextBlock { Text = glyph, FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"), FontSize = 13 } };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        Add("Open", Glyphs.Document, () => _ = OpenAsync(file));
        Add("Show it in the File vault", Glyphs.ProtectedDocument, () => ShowInVault(file));
        menu.Items.Add(new Separator());
        Add("Take it off (it stays in the File vault)", Glyphs.Remove, () => _ = TakeOffAsync(file));
        menu.IsOpen = true;
    }

    /// <summary>The File vault, the file picked (the way a link to it opens).</summary>
    public static void ShowInVault(VaultFile file) => App.Services?.GetService<LinkService>()?.Open($"satchel://file/{file.Id}");

    /// <summary>Not kept with it any more — the file stays in the File vault. Undo puts it back.</summary>
    public async Task TakeOffAsync(VaultFile file)
    {
        if (Kind is not { } kind || Store is not { } store) return;
        int owner = OwnerId;
        await FileLinks.UnlinkAsync(store, kind.Key, owner, file.Id);
        await ReloadAsync();
        Toasts?.Show($"{file.DisplayName} isn't kept with it any more — it stays in the File vault", ToastKind.Info, "Undo", async () =>
        {
            await FileLinks.LinkAsync(store, kind.Key, owner, [file.Id]);
            if (owner == OwnerId) await ReloadAsync();
        }, durationMs: 6000);
    }

    // ----- dropping -----

    private void OnDragOver(object sender, DragEventArgs e)
    {
        bool files = OwnerId > 0 && e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = files ? DragDropEffects.Copy : DragDropEffects.None;
        DropHint.Visibility = files ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
        e.Handled = true;
        await AddPathsAsync(paths);
    }
}
