using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Satchel.Services;

/// <summary>What Windows read in a picture: its lines, and the language it read them in.</summary>
public sealed record OcrText(IReadOnlyList<string> Lines, string Language)
{
    public string Text => string.Join(Environment.NewLine, Lines);
}

/// <summary>
/// 2.0.0: text from a picture — Windows' own text recognition (Windows.Media.Ocr), on this computer and offline. It's called
/// through COM rather than the Windows SDK's .NET projection, which would add ~25 MB to a portable app for this one thing; the
/// interface ids and method orders are the ones in Windows' metadata (checked against it). Windows reads in the first language
/// of yours it has text recognition for (Settings → Time &amp; language → Language: a language's "Optical character recognition").
/// </summary>
public static class OcrService
{
    /// <summary>The pictures it takes (the ones Satchel takes as images).</summary>
    public static bool IsPicture(string path) => ImageService.IsImageFile(path);

    private static IReadOnlyList<(string Tag, string Name)>? _languages;

    /// <summary>The languages Windows can read text in here (tag and name); none: no text recognition (or no Windows OCR at all).</summary>
    public static IReadOnlyList<(string Tag, string Name)> Languages => _languages ??= ReadLanguages();

    public static bool IsAvailable => Languages.Count > 0;

    private static IReadOnlyList<(string, string)> ReadLanguages()
    {
        try
        {
            var statics = Factory<IOcrEngineStatics>("Windows.Media.Ocr.OcrEngine");
            var list = statics.get_AvailableRecognizerLanguages();
            var result = new List<(string, string)>();
            for (uint i = 0, n = list.get_Size(); i < n; i++)
            {
                var language = list.GetAt(i);
                result.Add((Take(language.get_LanguageTag()), Take(language.get_DisplayName())));
            }
            return result;
        }
        catch
        {
            return [];
        }
    }

    /// <summary>Reads the text in a picture file. Null: Windows can't read text here (no language for it).</summary>
    public static async Task<OcrText?> ReadFileAsync(string path, CancellationToken ct = default)
    {
        var image = await Task.Run(() => Load(path), ct);
        return await ReadAsync(image, ct);
    }

    /// <summary>A picture file, decoded (its largest frame); a file that isn't one throws <see cref="InvalidDataException"/>.</summary>
    public static BitmapSource Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => (long)f.PixelWidth * f.PixelHeight).First();
            frame.Freeze();
            return frame;
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or COMException)
        {
            throw new InvalidDataException("That file isn't a picture Windows can open.", e);
        }
    }

    /// <summary>Reads the text in a picture. Null: Windows can't read text here (no language for it).</summary>
    public static async Task<OcrText?> ReadAsync(BitmapSource image, CancellationToken ct = default)
    {
        var statics = Factory<IOcrEngineStatics>("Windows.Media.Ocr.OcrEngine");
        var engine = statics.TryCreateFromUserProfileLanguages();
        if (engine == null) return null;
        // (its pixels are read on another thread)
        if (!image.IsFrozen)
        {
            if (!image.CanFreeze) image = new WriteableBitmap(image);
            image.Freeze();
        }
        string language = "";
        try { language = Take(engine.get_RecognizerLanguage().get_DisplayName()); } catch { /* the name is only for saying so */ }

        // the pixels, as BGRA, no bigger than Windows reads (10,000 px a side) — off the UI thread
        int most = (int)Math.Max(1, statics.get_MaxImageDimension());
        var (pixels, width, height) = await Task.Run(() => Pixels(image, most), ct);
        if (width == 0 || height == 0) return new OcrText([], language);

        var bitmaps = Factory<ISoftwareBitmapFactory>("Windows.Graphics.Imaging.SoftwareBitmap");
        var bitmap = bitmaps.Create(BitmapPixelFormatBgra8, width, height);
        try
        {
            Fill(bitmap, pixels, width, height);
            var operation = engine.RecognizeAsync(bitmap);
            var info = (IAsyncInfo)operation;
            try
            {
                int status;
                while ((status = info.get_Status()) == AsyncStarted)
                {
                    if (ct.IsCancellationRequested)
                    {
                        info.Cancel();
                        ct.ThrowIfCancellationRequested();
                    }
                    await Task.Delay(15, CancellationToken.None);
                }
                if (status == AsyncError) throw Marshal.GetExceptionForHR(info.get_ErrorCode()) ?? new InvalidOperationException("Windows couldn't read the picture.");
                if (status != AsyncCompleted) throw new OperationCanceledException();
                var result = operation.GetResults();
                var lines = result.get_Lines();
                var text = new List<string>();
                for (uint i = 0, n = lines.get_Size(); i < n; i++)
                {
                    var line = Take(lines.GetAt(i).get_Text()).Trim();
                    if (line.Length > 0) text.Add(line);
                }
                return new OcrText(text, language);
            }
            finally
            {
                info.Close();
            }
        }
        finally
        {
            try { ((IClosable)bitmap).Close(); } catch { /* the bitmap's memory goes with it anyway */ }
        }
    }

    /// <summary>BGRA pixels, scaled down to <paramref name="most"/> px a side when bigger.</summary>
    private static (byte[] Pixels, int Width, int Height) Pixels(BitmapSource image, int most)
    {
        BitmapSource source = image;
        double scale = Math.Min(1.0, (double)most / Math.Max(image.PixelWidth, image.PixelHeight));
        if (scale < 1.0) source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
        if (source.Format != PixelFormats.Bgra32) source = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = source.PixelWidth, h = source.PixelHeight, stride = w * 4;
        var pixels = new byte[(long)stride * h];
        source.CopyPixels(pixels, stride, 0);
        // see-through parts on white (dark text on a see-through background would be dark on black)
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];
            if (a == 255) continue;
            for (int c = 0; c < 3; c++) pixels[i + c] = (byte)((pixels[i + c] * a + 255 * (255 - a)) / 255);
            pixels[i + 3] = 255;
        }
        return (pixels, w, h);
    }

    /// <summary>Copies the pixels into the software bitmap (row by row: its rows may be wider).</summary>
    private static void Fill(ISoftwareBitmap bitmap, byte[] pixels, int width, int height)
    {
        var buffer = bitmap.LockBuffer(BitmapBufferAccessModeWrite);
        try
        {
            var plane = buffer.GetPlaneDescription(0);
            var reference = ((IMemoryBuffer)buffer).CreateReference();
            try
            {
                ((IMemoryBufferByteAccess)reference).GetBuffer(out var data, out var capacity);
                int row = width * 4;
                if (plane.Stride < row || (long)plane.StartIndex + (long)plane.Stride * (height - 1) + row > capacity)
                    throw new InvalidOperationException("The picture's memory isn't the size it should be.");
                for (int y = 0; y < height; y++)
                    Marshal.Copy(pixels, y * row, data + plane.StartIndex + y * plane.Stride, row);
            }
            finally
            {
                ((IClosable)reference).Close();
            }
        }
        finally
        {
            ((IClosable)buffer).Close();
        }
    }

    // ----- WinRT through COM -----

    private const int BitmapPixelFormatBgra8 = 87;
    private const int BitmapBufferAccessModeWrite = 2;
    private const int AsyncStarted = 0, AsyncCompleted = 1, AsyncError = 3;

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    [DllImport("combase.dll", PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern IntPtr WindowsGetStringRawBuffer(IntPtr hstring, out uint length);

    /// <summary>A WinRT class's activation factory (or its statics), as <typeparamref name="T"/>.</summary>
    private static T Factory<T>(string className) where T : class
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(className, className.Length, out var name));
        try
        {
            var iid = typeof(T).GUID;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, ref iid, out var pointer));
            try { return (T)Marshal.GetObjectForIUnknown(pointer); }
            finally { Marshal.Release(pointer); }
        }
        finally
        {
            WindowsDeleteString(name);
        }
    }

    /// <summary>The text of an HSTRING the caller owns — and it's let go.</summary>
    private static string Take(IntPtr hstring)
    {
        if (hstring == IntPtr.Zero) return "";
        try
        {
            var raw = WindowsGetStringRawBuffer(hstring, out var length);
            return length == 0 ? "" : Marshal.PtrToStringUni(raw, (int)length);
        }
        finally
        {
            WindowsDeleteString(hstring);
        }
    }

    // Each WinRT interface starts with IInspectable's three methods after IUnknown's (never called here). A method only there
    // to keep the order is never called either.

    [ComImport, Guid("5bffa85a-3384-3540-9940-699120d428a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOcrEngineStatics
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        uint get_MaxImageDimension();
        IVectorViewOfLanguage get_AvailableRecognizerLanguages();
        void IsLanguageSupported();
        void TryCreateFromLanguage();
        IOcrEngine? TryCreateFromUserProfileLanguages();
    }

    [ComImport, Guid("5a14bc41-5b76-3140-b680-8825562683ac"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOcrEngine
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IAsyncOperationOfOcrResult RecognizeAsync(ISoftwareBitmap bitmap);
        ILanguage get_RecognizerLanguage();
    }

    /// <summary>IAsyncOperation&lt;OcrResult&gt;.</summary>
    [ComImport, Guid("c7d7118e-ae36-59c0-ac76-7badee711c8b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAsyncOperationOfOcrResult
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void put_Completed();
        void get_Completed();
        IOcrResult GetResults();
    }

    [ComImport, Guid("00000036-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAsyncInfo
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        uint get_Id();
        int get_Status();
        int get_ErrorCode();
        void Cancel();
        void Close();
    }

    [ComImport, Guid("9bd235b2-175b-3d6a-92e2-388c206e2f63"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOcrResult
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IVectorViewOfOcrLine get_Lines();
        void get_TextAngle();
        IntPtr get_Text();
    }

    /// <summary>IVectorView&lt;OcrLine&gt;.</summary>
    [ComImport, Guid("60c76eac-8875-5ddb-a19b-65a3936279ea"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVectorViewOfOcrLine
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IOcrLine GetAt(uint index);
        uint get_Size();
    }

    [ComImport, Guid("0043a16f-e31f-3a24-899c-d444bd088124"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IOcrLine
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void get_Words();
        IntPtr get_Text();
    }

    /// <summary>IVectorView&lt;Windows.Globalization.Language&gt;.</summary>
    [ComImport, Guid("144b0f3d-2d59-5dd2-b012-908ec3e06435"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVectorViewOfLanguage
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        ILanguage GetAt(uint index);
        uint get_Size();
    }

    [ComImport, Guid("ea79a752-f7c2-4265-b1bd-c4dec4e4f080"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ILanguage
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IntPtr get_LanguageTag();
        IntPtr get_DisplayName();
    }

    [ComImport, Guid("c99feb69-2d62-4d47-a6b3-4fdb6a07fdf8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISoftwareBitmapFactory
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        ISoftwareBitmap Create(int format, int width, int height);
    }

    [ComImport, Guid("689e0708-7eef-483f-963f-da938818e073"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISoftwareBitmap
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void get_BitmapPixelFormat();
        void get_BitmapAlphaMode();
        void get_PixelWidth();
        void get_PixelHeight();
        void get_IsReadOnly();
        void put_DpiX();
        void get_DpiX();
        void put_DpiY();
        void get_DpiY();
        IBitmapBuffer LockBuffer(int mode);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapPlaneDescription
    {
        public int StartIndex;
        public int Width;
        public int Height;
        public int Stride;
    }

    [ComImport, Guid("a53e04c4-399c-438c-b28f-a63a6b83d1a1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IBitmapBuffer
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        int GetPlaneCount();
        BitmapPlaneDescription GetPlaneDescription(int index);
    }

    [ComImport, Guid("fbc4dd2a-245b-11e4-af98-689423260cf8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMemoryBuffer
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        IMemoryBufferReference CreateReference();
    }

    [ComImport, Guid("fbc4dd29-245b-11e4-af98-689423260cf8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMemoryBufferReference
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        uint get_Capacity();
    }

    /// <summary>A plain COM interface (no IInspectable): the bytes behind a memory buffer reference.</summary>
    [ComImport, Guid("5b0d3235-4dba-4d44-865e-8f1d0e4fd04d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMemoryBufferByteAccess
    {
        void GetBuffer(out IntPtr value, out uint capacity);
    }

    [ComImport, Guid("30d5a829-7fa4-4026-83bb-d75bae4ea99e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IClosable
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        void Close();
    }
}
