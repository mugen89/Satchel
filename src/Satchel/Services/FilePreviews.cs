using System.IO;
using System.IO.Compression;
using System.Windows.Media.Imaging;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services.Import;

namespace Satchel.Services;

public enum PreviewMode
{
    /// <summary>No preview for this kind of file.</summary>
    None,
    Image,
    Text,
    /// <summary>Converted to Markdown and shown like the Library (Word, spreadsheets, Markdown).</summary>
    Markdown,
    /// <summary>Shown by the browser engine from memory (PDF, SVG, audio, video).</summary>
    Web,
    /// <summary>The list of files inside a ZIP.</summary>
    Archive,
    Error
}

public sealed record ArchiveEntry(string Path, string SizeText, bool IsFolder)
{
    public string Glyph => IsFolder ? Glyphs.Folder : FileKinds.Glyph(FileKinds.Detect(Path, []));
}

/// <summary>What the vault can show of a file without it leaving Satchel.</summary>
public sealed class FilePreview
{
    public PreviewMode Mode { get; init; }
    public BitmapSource? Image { get; init; }
    /// <summary>The text, or the Markdown for <see cref="PreviewMode.Markdown"/>.</summary>
    public string Text { get; init; } = "";
    public bool Truncated { get; init; }
    public byte[]? Bytes { get; init; }
    public string Mime { get; init; } = "";
    /// <summary>Audio or video: wrapped in a small player page.</summary>
    public bool IsMedia { get; init; }
    public bool IsVideo { get; init; }
    public IReadOnlyList<ArchiveEntry> Entries { get; init; } = [];
    /// <summary>Pictures inside a converted document, by the name its Markdown uses.</summary>
    public IReadOnlyList<DocImage> Images { get; init; } = [];
    public string Message { get; init; } = "";
    /// <summary>A short line about the content: "214 lines", "1,920 × 1,080", "12 files inside".</summary>
    public string Summary { get; init; } = "";

    public bool CanCopyText => Mode == PreviewMode.Text && Text.Length > 0;
}

/// <summary>Builds previews on a background thread from a file's bytes (nothing is written to disk).</summary>
public static class FilePreviews
{
    public const int MaxTextChars = 1_000_000;
    private static readonly string[] PlayableVideo = [".mp4", ".webm", ".m4v", ".mov"];

    public static FilePreview Build(VaultFile file, byte[] bytes)
    {
        var name = file.FileName.Length > 0 ? file.FileName : file.DisplayName;
        var ext = Path.GetExtension(name).ToLowerInvariant();
        try
        {
            switch (file.Kind)
            {
                case FileKind.Image when ext == ".svg":
                    return Web(bytes, "image/svg+xml", "Vector picture");
                case FileKind.Image:
                    var image = ImageService.ToBitmap(bytes);
                    return image == null
                        ? new FilePreview { Mode = PreviewMode.None, Message = "This picture can't be shown here (Windows may need an extension for this format)." }
                        : new FilePreview { Mode = PreviewMode.Image, Image = image, Summary = $"{image.PixelWidth:#,0} × {image.PixelHeight:#,0}" };
                case FileKind.Pdf:
                    return Web(bytes, "application/pdf", "PDF");
                case FileKind.Audio when ext is ".mp3" or ".wav" or ".m4a" or ".ogg" or ".aac" or ".opus" or ".flac":
                    return new FilePreview { Mode = PreviewMode.Web, Bytes = bytes, Mime = AudioMime(ext), IsMedia = true, Summary = "Audio" };
                case FileKind.Video when PlayableVideo.Contains(ext):
                    return new FilePreview { Mode = PreviewMode.Web, Bytes = bytes, Mime = ext == ".webm" ? "video/webm" : "video/mp4", IsMedia = true, IsVideo = true, Summary = "Video" };
                case FileKind.Document or FileKind.Spreadsheet when DocumentImporter.IsSupported(name):
                    var doc = DocumentImporter.Import(bytes, name);
                    return new FilePreview
                    {
                        Mode = PreviewMode.Markdown, Text = doc.Markdown, Images = doc.Images,
                        Summary = file.Kind == FileKind.Spreadsheet ? "First rows of each sheet" : "Text of the document"
                    };
                case FileKind.Archive when ext == ".zip":
                    return Zip(bytes);
            }
            if (ext is ".md" or ".markdown")
                return new FilePreview { Mode = PreviewMode.Markdown, Text = TextFiles.Decode(bytes), Summary = "Markdown" };
            if (file.IsTextual || (file.Kind is FileKind.Other or FileKind.Key && FileKinds.LooksLikeText(bytes)))
                return Text(bytes);
            return new FilePreview
            {
                Mode = PreviewMode.None,
                Message = file.Kind switch
                {
                    FileKind.Key => "A key or certificate in binary form — save a copy or open it to use it.",
                    FileKind.Archive => "Only ZIP archives can be looked inside here.",
                    FileKind.Video => "This video format can't play here — open it in a player.",
                    _ => "There's no preview for this kind of file — open it or save a copy."
                }
            };
        }
        catch (Exception ex)
        {
            return new FilePreview { Mode = PreviewMode.Error, Message = "The preview didn't work: " + ex.Message };
        }
    }

    private static FilePreview Web(byte[] bytes, string mime, string summary) => new() { Mode = PreviewMode.Web, Bytes = bytes, Mime = mime, Summary = summary };

    private static FilePreview Text(byte[] bytes)
    {
        var text = TextFiles.Decode(bytes).Replace("\r\n", "\n");
        bool truncated = text.Length > MaxTextChars;
        if (truncated) text = text[..MaxTextChars];
        int lines = text.Length == 0 ? 0 : text.Count(c => c == '\n') + (text.EndsWith('\n') ? 0 : 1);
        return new FilePreview
        {
            Mode = PreviewMode.Text, Text = text, Truncated = truncated,
            Summary = (lines == 1 ? "1 line" : $"{lines:#,0} lines") + (truncated ? " (the first million characters)" : "")
        };
    }

    private static FilePreview Zip(byte[] bytes)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entries = archive.Entries
            .Select(e => new ArchiveEntry(e.FullName, e.FullName.EndsWith('/') ? "" : Format.Bytes(e.Length), e.FullName.EndsWith('/')))
            .OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).Take(2000).ToList();
        int files = archive.Entries.Count(e => !e.FullName.EndsWith('/'));
        return new FilePreview { Mode = PreviewMode.Archive, Entries = entries, Summary = files == 1 ? "1 file inside" : $"{files:#,0} files inside" };
    }

    private static string AudioMime(string ext) => ext switch
    {
        ".wav" => "audio/wav",
        ".m4a" or ".aac" => "audio/mp4",
        ".ogg" or ".opus" => "audio/ogg",
        ".flac" => "audio/flac",
        _ => "audio/mpeg"
    };
}
