#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 (39): Satchel's own picture gallery — kept in Satchel's data, offered wherever a picture is chosen. The pictures
/// are drawn here (made-up names); Windows' picker is never shown (its answer is caught).
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>A picture drawn for the test: two colours and a word, as a PNG or a JPEG.</summary>
    private static byte[] GalleryImage200(int width, int height, Color from, Color to, string word, bool jpeg = false)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(from, to, 35), null, new Rect(0, 0, width, height));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), null, new Point(width * 0.72, height * 0.3), height * 0.18, height * 0.18);
            var text = new FormattedText(word, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"),
                Math.Max(12, height / 9.0), Brushes.White, 1.0);
            dc.DrawText(text, new Point(width * 0.07, height * 0.68));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 90 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static string GalleryFile200(string dir, string name, byte[] bytes)
    {
        var folder = Path.Combine(dir, "gallery");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static async Task GalleryEmpty200Async(DataStore store)
    {
        await store.RunAsync(db => db.GalleryPictures.IgnoreQueryFilters().ExecuteDelete());
    }

    // ===== the store: kept smaller, the same picture once, its name encrypted =====

    private static async Task GalleryStore200Async(string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        await GalleryEmpty200Async(store);
        var big = GalleryImage200(2400, 1500, Color.FromRgb(16, 94, 120), Color.FromRgb(240, 170, 90), "Harbour", jpeg: true);
        var first = await PictureGallery.AddAsync(store, big, "Harbour at dusk (made-up)", "Games");
        var kept = first == null ? null : await PictureGallery.ImageAsync(store, first.Id);
        var size = ImageService.PixelSize(kept);
        var thumb = ImageService.PixelSize(first?.Thumb);
        Check(log, first != null && size is { Width: 1600, Height: 1000 } && thumb is { Width: 240, Height: 150 } && first.Width == 1600 && first.Height == 1000
                   && first.Line == "1600 × 1000 · Games" && first.UsedFor == "Games",
            $"a 2400 × 1500 picture kept at {size?.Width} × {size?.Height} (its small one {thumb?.Width} × {thumb?.Height}): “{first?.Line}”");
        if (first == null) return;

        await Task.Delay(30);
        var again = await PictureGallery.AddAsync(store, big, "Another name", "Contacts");
        int count = await PictureGallery.CountAsync(store);
        Check(log, again?.Id == first.Id && count == 1 && again.UsedFor == "Contacts" && again.Name == "Harbour at dusk (made-up)",
            $"the same picture again: the one there ({count} in the gallery), now used for {again?.UsedFor}");

        var icon = GalleryImage200(128, 128, Color.FromRgb(30, 158, 138), Color.FromRgb(20, 90, 80), "SQ");
        var square = await PictureGallery.AddAsync(store, icon, "Square icon (made-up)", "Software");
        var list = await PictureGallery.ListAsync(store);
        Check(log, square != null && list.Count == 2 && list[0].Id == square.Id && list[1].Id == first.Id && list.All(p => p.Image.Length == 0 && p.Thumb.Length > 0),
            "the latest used first; the list carries the small ones only");

        var junk = new byte[4000];
        new Random(39).NextBytes(junk);
        var none = await PictureGallery.AddAsync(store, junk, "Not a picture", "");
        Check(log, none == null && await PictureGallery.CountAsync(store) == 2, "something that isn't a picture isn't kept");

        await PictureGallery.RenameAsync(store, first, "Harbour lights (made-up)");
        var renamed = (await PictureGallery.ListAsync(store)).First(p => p.Id == first.Id);
        var raw = store.Run(db => db.Database.SqlQueryRaw<string>("""SELECT "Name" AS "Value" FROM "GalleryPictures" WHERE "Id" = {0}""", first.Id).ToList()).FirstOrDefault() ?? "";
        Check(log, renamed.Name == "Harbour lights (made-up)" && raw.Length > 0 && !raw.Contains("Harbour", StringComparison.Ordinal),
            "renamed — and its name isn't readable in the database file (encrypted, like the picture)");

        var copy = await PictureGallery.RemoveAsync(store, square!.Id);
        bool gone = await PictureGallery.CountAsync(store) == 1;
        if (copy != null) await PictureGallery.PutBackAsync(store, copy);
        var back = (await PictureGallery.ListAsync(store)).FirstOrDefault(p => p.Hash == square.Hash);
        Check(log, gone && back != null && back.Name == "Square icon (made-up)" && await PictureGallery.CountAsync(store) == 2, "taken out, and put back (Undo)");
    }

    // ===== choosing one: the gallery first, from this computer, cancelled; a trip's picture =====

    private static async Task GalleryPick200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        await SplitReset200(vm);
        await GalleryEmpty200Async(store);
        var lighthouse = GalleryFile200(dir, "Lighthouse (made-up).png", GalleryImage200(900, 600, Color.FromRgb(200, 60, 50), Color.FromRgb(250, 220, 140), "Light"));
        var cove = GalleryFile200(dir, "Quiet cove (made-up).jpg", GalleryImage200(1200, 800, Color.FromRgb(40, 120, 90), Color.FromRgb(150, 210, 230), "Cove", jpeg: true));
        int asked = 0;
        string? answer = lighthouse;
        PictureGallery.PickCatcher = () => { asked++; return answer; };
        try
        {
            // nothing in the gallery yet: straight to Windows' picker — and the picture comes into the gallery
            var bytes = await PictureGallery.PickAsync(256, false, "Contacts");
            var size = ImageService.PixelSize(bytes);
            var all = await PictureGallery.ListAsync(store);
            Check(log, asked == 1 && size is { Width: 256, Height: 171 } && all.Count == 1 && all[0].Name == "Lighthouse (made-up)" && all[0].UsedFor == "Contacts",
                $"an empty gallery: Windows' picker at once; {size?.Width} × {size?.Height} for the contact, and the picture is in the gallery (“{all.FirstOrDefault()?.Name}”)");

            // with pictures: the gallery first
            var picking = PictureGallery.PickAsync(600, true, "Games");
            var dialog = await Dialog1411<PictureGalleryDialogViewModel>();
            Check(log, dialog is { IsPicking: true, Title: "Choose a picture" } && dialog.Pictures.Count == 1 && asked == 1,
                $"the gallery first: “{dialog?.Title}” — {dialog?.Pictures.Count} picture, Windows' picker not shown");
            dialog?.PickCommand.Execute(dialog.Pictures.FirstOrDefault());
            var picked = await picking;
            var pickedSize = ImageService.PixelSize(picked);
            Check(log, pickedSize is { Width: 600, Height: 400 } && (await PictureGallery.ListAsync(store))[0].UsedFor == "Games",
                $"picked: {pickedSize?.Width} × {pickedSize?.Height} for the game; it remembers it was used for Games");

            // from this computer: it comes in too
            answer = cove;
            picking = PictureGallery.PickAsync(600, true, "Recipes");
            dialog = await Dialog1411<PictureGalleryDialogViewModel>();
            dialog?.ComputerCommand.Execute(null);
            picked = await picking;
            all = await PictureGallery.ListAsync(store);
            Check(log, ImageService.PixelSize(picked) is { Width: 600 } && asked == 2 && all.Count == 2 && all[0].Name == "Quiet cove (made-up)" && all[0].UsedFor == "Recipes",
                $"From this computer…: Windows' picker, and the picture joins the gallery ({all.Count} now, “{all.FirstOrDefault()?.Name}” first)");

            // cancelled: nothing
            picking = PictureGallery.PickAsync(600, true, "Recipes");
            dialog = await Dialog1411<PictureGalleryDialogViewModel>();
            dialog?.Cancel();
            Check(log, await picking == null && asked == 2, "cancelled: no picture, nothing asked");

            // a trip's picture (new in 2.0.0): chosen from the gallery, shown in its header and on its row
            var trip = new Trip { Name = "Island hop (made-up)", Place = "Vell", StartsOn = DateTime.Today.AddDays(30), EndsOn = DateTime.Today.AddDays(33) };
            await store.AddAsync(trip);
            var travel = await PageAsync<TravelViewModel>(vm, "Travel", trip.Id, 1000);
            await Until(() => travel.Selected?.Id == trip.Id, 30);
            var choosing = travel.ChoosePictureCommand.ExecuteAsync(null);
            dialog = await Dialog1411<PictureGalleryDialogViewModel>();
            var light = dialog?.Pictures.FirstOrDefault(p => p.Name == "Lighthouse (made-up)");
            dialog?.PickCommand.Execute(light);
            await choosing;
            var saved = store.Run(db => db.Trips.First(t => t.Id == trip.Id));
            await Task.Delay(300);
            var header = FindVisuals<System.Windows.Controls.Button>(window).FirstOrDefault(b => b.Name == "TripPicture" && b.IsVisible);
            Check(log, travel.Selected is { HasPicture: true } && saved.Picture is { Length: > 0 } && ImageService.PixelSize(saved.Picture) is { Width: 600 } && header != null,
                "a trip's picture: from the gallery, saved with the trip, in its header");
            await travel.RemovePictureCommand.ExecuteAsync(null);
            Check(log, travel.Selected is { HasPicture: false } && store.Run(db => db.Trips.First(t => t.Id == trip.Id)).Picture == null, "No picture: the aeroplane again");
        }
        finally { PictureGallery.PickCatcher = null; }
    }

    // ===== looking after them: Settings → Appearance =====

    private static async Task GalleryManage200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        await SplitReset200(vm);
        vm.Shell!.NavigateTo("Settings");
        await Task.Delay(900);
        var settings = vm.Shell.GetPage<SettingsViewModel>("Settings");
        if (settings == null)
        {
            Check(log, false, "Settings didn't open");
            return;
        }
        int before = await PictureGallery.CountAsync(store);
        await Until(() => settings.GalleryText.StartsWith($"{before} pictures", StringComparison.Ordinal), 30);
        Check(log, settings.GalleryText == $"{before} pictures you've customised things with — offered again wherever a picture is chosen.",
            $"Settings → Appearance → Your pictures: “{settings.GalleryText}”");

        var lighthouse = Path.Combine(dir, "gallery", "Lighthouse (made-up).png");
        var boats = GalleryFile200(dir, "Boats in a row (made-up).png", GalleryImage200(1000, 640, Color.FromRgb(60, 80, 170), Color.FromRgb(120, 200, 220), "Boats"));
        PictureGalleryDialogViewModel.AddCatcher = () => [boats, lighthouse];
        try
        {
            var opening = settings.OpenGalleryCommand.ExecuteAsync(null);
            var dialog = await Dialog1411<PictureGalleryDialogViewModel>();
            Check(log, dialog is { IsManaging: true, Title: "Your pictures" } && dialog.Pictures.Count == before, $"Open the gallery…: “{dialog?.Title}”, {dialog?.Pictures.Count} pictures");
            if (dialog == null) return;

            await dialog.AddPicturesCommand.ExecuteAsync(null);
            Check(log, dialog.Pictures.Count == before + 1 && dialog.Pictures[0].Name == "Boats in a row (made-up)" && toasts.Toasts.LastOrDefault()?.Message == "1 picture added to the gallery",
                $"Add pictures…: two picked, one there already — “{toasts.Toasts.LastOrDefault()?.Message}”");

            var boatsPicture = dialog.Pictures[0];
            var renaming = dialog.RenameCommand.ExecuteAsync(boatsPicture);
            var prompt = await Dialog1411<PromptDialogViewModel>();
            if (prompt != null)
            {
                prompt.Value = "Fishing boats (made-up)";
                prompt.ConfirmCommand.Execute(null);
            }
            await renaming;
            var stored = (await PictureGallery.ListAsync(store)).First(p => p.Id == boatsPicture.Id);
            Check(log, stored.Name == "Fishing boats (made-up)" && boatsPicture.DisplayName == "Fishing boats (made-up)", $"renamed: “{stored.Name}”");

            dialog.Query = "fishing";
            bool found = dialog.Pictures.Count == 1;
            dialog.Query = "nothing called this";
            bool none = dialog.Pictures.Count == 0 && dialog.HasNoMatch;
            dialog.Query = "";
            Check(log, found && none && dialog.Pictures.Count == before + 1, "searched by name: one; by a name none has: “None of them is called that.”");

            await dialog.RemoveCommand.ExecuteAsync(boatsPicture);
            bool removed = dialog.Pictures.Count == before && await PictureGallery.CountAsync(store) == before;
            var toast = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo");
            Check(log, removed && toast?.Message == "Fishing boats (made-up) is out of the gallery — what it's used for keeps it", $"taken out: “{toast?.Message}”");
            toast?.Action?.Invoke();
            await Until(() => dialog.Pictures.Count == before + 1, 30);
            Check(log, dialog.Pictures.Count == before + 1 && await PictureGallery.CountAsync(store) == before + 1, "Undo: back in the gallery");

            dialog.Cancel();
            await opening;
            await Until(() => settings.GalleryText.StartsWith($"{before + 1} pictures", StringComparison.Ordinal), 30);
            Check(log, settings.GalleryText.StartsWith($"{before + 1} pictures", StringComparison.Ordinal), $"Done: “{settings.GalleryText}”");
        }
        finally { PictureGalleryDialogViewModel.AddCatcher = null; }
    }

    // ===== how it looks =====

    private static async Task GalleryLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var settingsService = Svc<SettingsService>().Current;
        var theme = settingsService.Theme;
        try
        {
            await SplitReset200(vm);
            var looks = new (string Name, Color A, Color B, string Word, string For)[]
            {
                ("Old town roofs (made-up)", Color.FromRgb(190, 90, 60), Color.FromRgb(250, 200, 120), "Roofs", "Travel"),
                ("Mountain hut (made-up)", Color.FromRgb(70, 110, 80), Color.FromRgb(210, 225, 200), "Hut", "Projects"),
                ("Night market (made-up)", Color.FromRgb(30, 40, 80), Color.FromRgb(230, 120, 60), "Market", "Recipes"),
                ("Reading nook (made-up)", Color.FromRgb(120, 80, 50), Color.FromRgb(240, 220, 180), "Nook", "Reading"),
            };
            foreach (var l in looks) await PictureGallery.AddAsync(store, GalleryImage200(900, 600, l.A, l.B, l.Word), l.Name, l.For);
            var picking = PictureGallery.PickAsync(600, true, "Travel");
            var dialog = await Dialog1411<PictureGalleryDialogViewModel>();
            Svc<ToastService>().Toasts.Clear();
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "gallery-pick.png"));
            dialog?.Cancel();
            await picking;

            var trip = (await store.ListAsync<Trip>()).First(t => t.Name == "Island hop (made-up)");
            var cove = (await PictureGallery.ListAsync(store)).First(p => p.Name == "Old town roofs (made-up)");
            trip.Picture = ImageService.Resize((await PictureGallery.ImageAsync(store, cove.Id))!, 600, photo: true);
            await store.UpdateAsync(trip);
            var travel = await PageAsync<TravelViewModel>(vm, "Travel", trip.Id, 1000);
            await travel.LoadAsync();
            travel = await PageAsync<TravelViewModel>(vm, "Travel", trip.Id, 1000);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "gallery-trip.png"));

            settingsService.Theme = "graphite";
            vm.Shell!.NavigateTo("Settings");
            await Task.Delay(900);
            var settings = vm.Shell.GetPage<SettingsViewModel>("Settings");
            var opening = settings?.OpenGalleryCommand.ExecuteAsync(null);
            var manage = await Dialog1411<PictureGalleryDialogViewModel>();
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "gallery-manage-dark.png"));
            manage?.Cancel();
            if (opening != null) await opening;
            Check(log, dialog != null && manage != null, "pictures: gallery-pick, gallery-trip, gallery-manage-dark");
        }
        finally { settingsService.Theme = theme; }
    }
}
#endif
