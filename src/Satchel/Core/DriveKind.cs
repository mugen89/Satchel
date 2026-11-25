using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Satchel.Core;

/// <summary>
/// Whether the disk a folder is on stays in the computer (1.5.18). A flash drive, a card, a USB disk can be pulled out, a
/// network folder can go away: the database isn't kept open for long there.
/// </summary>
public static class DriveKind
{
    public static bool CanGo(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return true;
            if (new DriveInfo(root).DriveType != DriveType.Fixed) return true;
            // a USB disk (some flash drives too) calls itself a fixed disk
            return Look(root[0]) is { } disk && (disk.Removable || disk.Bus is BusFireWire or BusUsb or BusSd);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return true;
        }
    }

    private const int BusFireWire = 4, BusUsb = 7, BusSd = 12;

    private const uint IoctlStorageQueryProperty = 0x002D1400;

    /// <summary>How the disk with this letter is connected (null = Windows doesn't say). Only asks; nothing is opened for reading.</summary>
    private static (int Bus, bool Removable)? Look(char letter)
    {
        using var volume = CreateFileW($@"\\.\{letter}:", 0, 3 /* others may read and write */, IntPtr.Zero, 3 /* there already */, 0, IntPtr.Zero);
        if (volume.IsInvalid) return null;
        var query = new byte[12]; // the device's description, the standard way
        var answer = new byte[1024];
        if (!DeviceIoControl(volume, IoctlStorageQueryProperty, query, query.Length, answer, answer.Length, out int length, IntPtr.Zero) || length < 32) return null;
        return (BitConverter.ToInt32(answer, 28), answer[10] != 0);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
}
