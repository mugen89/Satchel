using System.IO;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels.Dialogs;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: Satchel's own picture gallery — the pictures you customise things with, kept in Satchel's data (encrypted, in the
/// database on the drive). Choosing a picture anywhere (a cover, a contact's photo, a logo, an icon) offers the gallery
/// first; a picture from this computer comes into it as it's used. Kept apart from the pages, so the video catalog can use
/// it too.
/// </summary>
public static class PictureGallery
{
    /// <summary>The longer side a picture is kept at (big enough for a cover or a background).</summary>
    public const int ImageSize = 1600;
    public const int ThumbSize = 240;

    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>The pictures (their small ones only), the latest used first.</summary>
    public static Task<List<GalleryPicture>> ListAsync(DataStore store) => store.RunAsync(db =>
        db.GalleryPictures
            .Select(p => new GalleryPicture
            {
                Id = p.Id, Name = p.Name, Thumb = p.Thumb, Width = p.Width, Height = p.Height, Hash = p.Hash, UsedAt = p.UsedAt, UsedFor = p.UsedFor,
                CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt, IsPrivate = p.IsPrivate
            })
            .ToList()
            .OrderByDescending(p => p.UsedAt ?? p.CreatedAt).ThenByDescending(p => p.Id)
            .ToList());

    public static Task<int> CountAsync(DataStore store) => store.RunAsync(db => db.GalleryPictures.Count());

    /// <summary>The picture itself.</summary>
    public static Task<byte[]?> ImageAsync(DataStore store, int id) => store.RunAsync(db => db.GalleryPictures.Where(p => p.Id == id).Select(p => p.Image).FirstOrDefault());

    /// <summary>
    /// A picture into the gallery (or the one there already, when it's the same picture): kept at up to
    /// <see cref="ImageSize"/> pixels, with a small one for the grid. Null when it isn't a picture.
    /// </summary>
    public static async Task<GalleryPicture?> AddAsync(DataStore store, byte[] original, string name, string usedFor = "")
    {
        if (original.Length == 0) return null;
        var hash = Hash(original);
        var known = await store.RunAsync(db => db.GalleryPictures.Where(p => p.Hash == hash).Select(p => p.Id).FirstOrDefault());
        if (known > 0)
        {
            await MarkUsedAsync(store, known, usedFor);
            return (await ListAsync(store)).FirstOrDefault(p => p.Id == known);
        }
        var made = await Task.Run<(byte[] Image, byte[] Thumb, System.Windows.Size Size)?>(() =>
        {
            try
            {
                var image = ImageService.Resize(original, ImageSize, photo: true);
                var thumb = ImageService.Resize(original, ThumbSize, photo: true);
                var size = image == null ? null : ImageService.PixelSize(image);
                if (image == null || thumb == null || size == null) return null;
                return (image, thumb, size.Value);
            }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or InvalidOperationException or ArgumentException or IOException
                                           or System.Runtime.InteropServices.COMException or OverflowException)
            {
                return null;
            }
        });
        if (made is not { } m) return null;
        var picture = new GalleryPicture
        {
            Name = name.Trim(), Image = m.Image, Thumb = m.Thumb, Width = (int)m.Size.Width, Height = (int)m.Size.Height, Hash = hash,
            UsedAt = DateTime.Now, UsedFor = usedFor
        };
        await store.AddAsync(picture);
        return picture;
    }

    /// <summary>Used again (it moves to the front), and where.</summary>
    public static Task MarkUsedAsync(DataStore store, int id, string usedFor) => store.RunAsync(db =>
        usedFor.Length > 0
            ? db.GalleryPictures.Where(p => p.Id == id).ExecuteUpdate(s => s.SetProperty(p => p.UsedAt, DateTime.Now).SetProperty(p => p.UsedFor, usedFor))
            : db.GalleryPictures.Where(p => p.Id == id).ExecuteUpdate(s => s.SetProperty(p => p.UsedAt, DateTime.Now)));

    public static Task RenameAsync(DataStore store, GalleryPicture picture, string name)
    {
        picture.Name = name.Trim();
        picture.Touch();
        var id = picture.Id;
        var text = picture.Name;
        // the name goes through the store's encryption: saved as the entity, not with a raw update
        return store.RunAsync(db =>
        {
            var stored = db.GalleryPictures.AsTracking().FirstOrDefault(p => p.Id == id);
            if (stored == null) return;
            stored.Name = text;
            stored.UpdatedAt = DateTime.Now;
            db.SaveChanges();
        });
    }

    /// <summary>Out of the gallery (what it was used for keeps its own copy). Gives the whole picture back, for Undo.</summary>
    public static Task<GalleryPicture?> RemoveAsync(DataStore store, int id) => store.RunAsync(db =>
    {
        var stored = db.GalleryPictures.AsTracking().FirstOrDefault(p => p.Id == id);
        if (stored == null) return null;
        var copy = new GalleryPicture
        {
            Name = stored.Name, Image = stored.Image, Thumb = stored.Thumb, Width = stored.Width, Height = stored.Height, Hash = stored.Hash,
            UsedAt = stored.UsedAt, UsedFor = stored.UsedFor, CreatedAt = stored.CreatedAt, IsPrivate = stored.IsPrivate
        };
        db.GalleryPictures.Remove(stored);
        db.SaveChanges();
        return copy;
    });

    /// <summary>Back after Remove (a new row, the same picture).</summary>
    public static Task PutBackAsync(DataStore store, GalleryPicture copy) => store.AddAsync(copy);

    // ----- choosing a picture, anywhere -----

#if DEBUG
    /// <summary>Tests: what Windows' picker would give (null: nothing picked).</summary>
    public static Func<string?>? PickCatcher { get; set; }
#endif

    /// <summary>Windows' picker, for one picture: its bytes and name.</summary>
    public static (byte[] Bytes, string Name)? FromComputer()
    {
        string? path;
#if DEBUG
        if (PickCatcher != null) path = PickCatcher();
        else
#endif
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choose a picture",
                Filter = "Pictures|*.png;*.jpg;*.jpeg;*.jfif;*.bmp;*.gif;*.ico;*.tif;*.tiff;*.webp|All files|*.*"
            };
            path = dialog.ShowDialog() == true ? dialog.FileName : null;
        }
        if (path == null) return null;
        try { return (File.ReadAllBytes(path), Path.GetFileNameWithoutExtension(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// A picture for something: the gallery first (its latest first), or one from this computer — which comes into the gallery
    /// as it's used. <paramref name="usedFor"/> is where ("Games"); <paramref name="fromComputer"/> takes the place of Windows'
    /// picker where a page has its own (a program's icon from its .exe). Gives the picture at <paramref name="maxSize"/>
    /// (a photo as a JPEG unless it has see-through parts), or null.
    /// </summary>
    public static async Task<byte[]?> PickAsync(int maxSize, bool photo, string usedFor, Func<(byte[] Bytes, string Name)?>? fromComputer = null)
    {
        if (App.Services?.GetService<DataStore>() is not { } store || App.Services.GetService<DialogService>() is not { } dialogs) return null;
        var pictures = await ListAsync(store);
        (byte[] Bytes, string Name)? picked = null;
        if (pictures.Count == 0) picked = (fromComputer ?? FromComputer)();
        else
        {
            var result = await dialogs.ShowAsync(new PictureGalleryDialogViewModel(store, pictures, usedFor));
            if (result is GalleryPicture chosen)
            {
                var bytes = await ImageAsync(store, chosen.Id);
                if (bytes == null) return null;
                await MarkUsedAsync(store, chosen.Id, usedFor);
                return await Task.Run(() => ImageService.Resize(bytes, maxSize, photo));
            }
            if (result is not PictureGalleryDialogViewModel.FromThisComputer) return null;
            picked = (fromComputer ?? FromComputer)();
        }
        if (picked is not { } p) return null;
        var sized = await Task.Run(() =>
        {
            try { return ImageService.Resize(p.Bytes, maxSize, photo); }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or InvalidOperationException or ArgumentException or IOException
                                           or System.Runtime.InteropServices.COMException or OverflowException) { return null; }
        });
        if (sized == null)
        {
            App.Services.GetService<ToastService>()?.Warning("That isn't a picture Satchel can read");
            return null;
        }
        await AddAsync(store, p.Bytes, p.Name, usedFor);
        return sized;
    }
}
