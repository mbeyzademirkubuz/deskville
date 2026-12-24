using System.Runtime.InteropServices;

namespace Deskville;

/// <summary>Ekrandaki ekibin kullandığı Windows işlevleri.</summary>
internal static partial class Native
{
    public const int Popup = unchecked((int)0x80000000), Layered = 0x80000, ClickThrough = 0x20, ToolWindow = 0x80, Topmost = 0x8, NoActivate = 0x08000000;
    public const int ExtendedStyle = -20, NearestMonitor = 2;
    public const nint AboveAll = -1;
    public const uint KeepSize = 0x1, KeepPlace = 0x2, KeepFocus = 0x10, ShowNow = 0x40;

    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Spot(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    public struct Blend { public byte Operation, Flags, Alpha, PerPixel; }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, ImageSize, PerMeterX, PerMeterY, ColorsUsed, ColorsImportant;
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UpdateLayeredWindow(nint window, nint screen, in Spot to, in Spot size, nint source, in Spot from, int key, in Blend blend, int flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    public static partial nint SetCapture(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ReleaseCapture();

    [LibraryImport("user32.dll")]
    public static partial nint MonitorFromPoint(Spot at, int otherwise);

    [LibraryImport("shcore.dll")]
    public static partial int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateCompatibleDC(nint device);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateDIBSection(nint device, in BitmapHeader header, uint usage, out nint bits, nint file, uint offset);

    [LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint device, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint device);
}
