using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskSnip.Core;

namespace DeskSnip.App.Windows;

public interface IFrameSource : IDisposable
{
    void Copy(byte[] destination, bool cursor);
}

public sealed class FrameGrabber : IFrameSource
{
    private readonly PixelRect region;
    private readonly bool fillAlpha;
    private IntPtr screen;
    private IntPtr memory;
    private IntPtr bitmap;
    private IntPtr previous;
    private IntPtr bits;
    public FrameGrabber(PixelRect region, bool fillAlpha = true)
    {
        if (region.IsEmpty || (long)region.Width * region.Height > 100_000_000) throw new ArgumentOutOfRangeException(nameof(region));
        this.region = region; this.fillAlpha = fillAlpha;
        try
        {
            screen = Native.GetDC(IntPtr.Zero);
            memory = Native.CreateCompatibleDC(screen);
            var info = new Native.BitmapInfo { Size = 40, Width = region.Width, Height = -region.Height, Planes = 1, BitCount = 32 };
            bitmap = Native.CreateDIBSection(screen, ref info, 0, out bits, IntPtr.Zero, 0);
            if (screen == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero || bits == IntPtr.Zero)
                throw new Win32Exception(L.Get("无法分配桌面图像，请缩小捕获范围。"));
            previous = Native.SelectObject(memory, bitmap);
        }
        catch { Dispose(); throw; }
    }
    public void Copy(byte[] destination, bool cursor)
    {
        if (bitmap == IntPtr.Zero) throw new ObjectDisposedException(nameof(FrameGrabber));
        if (destination.Length != checked(region.Width * region.Height * 4)) throw new ArgumentException(TextCatalog.Get("帧尺寸不匹配。"));
        if (!Native.BitBlt(memory, 0, 0, region.Width, region.Height, screen, region.X, region.Y, 0x40cc0020))
            throw new Win32Exception(Marshal.GetLastWin32Error(), L.Get("桌面捕获失败。"));
        if (cursor) DrawCursor();
        Marshal.Copy(bits, destination, 0, destination.Length);
        // GDI 的保留 alpha 字节不可靠，需要透明通道时才填充；录屏编码不读 alpha 可跳过整帧扫描。
        if (fillAlpha) for (var i = 3; i < destination.Length; i += 4) destination[i] = 255;
    }
    /// <summary>直接从 DIBSection 指针创建冻结的 Bgr32 图像，省去托管大数组分配、二次拷贝与全屏 alpha 填充。</summary>
    internal BitmapSource CaptureBgr32(bool cursor)
    {
        if (bitmap == IntPtr.Zero) throw new ObjectDisposedException(nameof(FrameGrabber));
        if (!Native.BitBlt(memory, 0, 0, region.Width, region.Height, screen, region.X, region.Y, 0x40cc0020))
            throw new Win32Exception(Marshal.GetLastWin32Error(), L.Get("桌面捕获失败。"));
        if (cursor) DrawCursor();
        var stride = checked(region.Width * 4);
        var image = BitmapSource.Create(region.Width, region.Height, 96, 96, PixelFormats.Bgr32, null, bits, checked(stride * region.Height), stride);
        image.Freeze(); return image;
    }
    internal BitmapSource CaptureCursorBgr32()
    {
        if (bitmap == IntPtr.Zero) throw new ObjectDisposedException(nameof(FrameGrabber));
        DrawCursor();
        var stride = checked(region.Width * 4);
        var image = BitmapSource.Create(region.Width, region.Height, 96, 96, PixelFormats.Bgr32, null, bits, checked(stride * region.Height), stride);
        image.Freeze(); return image;
    }
    internal void CopyCursorFrame(byte[] destination)
    {
        if (bitmap == IntPtr.Zero) throw new ObjectDisposedException(nameof(FrameGrabber));
        if (destination.Length != checked(region.Width * region.Height * 4)) throw new ArgumentException(TextCatalog.Get("帧尺寸不匹配。"));
        DrawCursor(); Marshal.Copy(bits, destination, 0, destination.Length);
        if (fillAlpha) for (var i = 3; i < destination.Length; i += 4) destination[i] = 255;
    }
    internal CursorSnapshot? CaptureCursor()
    {
        var info = new Native.CursorInfo { Size = Marshal.SizeOf<Native.CursorInfo>() };
        if (!Native.GetCursorInfo(ref info) || info.Flags != 1 || !Native.GetIconInfo(info.Cursor, out var icon)) return null;
        try
        {
            var copy = Native.CopyIcon(info.Cursor);
            return copy == IntPtr.Zero ? null : new CursorSnapshot(info.Position.X, info.Position.Y, icon.HotspotX, icon.HotspotY, copy);
        }
        finally
        {
            if (icon.Mask != IntPtr.Zero) Native.DeleteObject(icon.Mask);
            if (icon.Color != IntPtr.Zero) Native.DeleteObject(icon.Color);
        }
    }
    private void DrawCursor()
    {
        var info = new Native.CursorInfo { Size = Marshal.SizeOf<Native.CursorInfo>() };
        if (!Native.GetCursorInfo(ref info) || info.Flags != 1 || !Native.GetIconInfo(info.Cursor, out var icon)) return;
        try { Native.DrawIconEx(memory, info.Position.X - region.X - icon.HotspotX, info.Position.Y - region.Y - icon.HotspotY, info.Cursor, 0, 0, 0, IntPtr.Zero, 3); }
        finally
        {
            if (icon.Mask != IntPtr.Zero) Native.DeleteObject(icon.Mask);
            if (icon.Color != IntPtr.Zero) Native.DeleteObject(icon.Color);
        }
    }
    public void Dispose()
    {
        if (previous != IntPtr.Zero && memory != IntPtr.Zero) Native.SelectObject(memory, previous);
        if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
        if (memory != IntPtr.Zero) Native.DeleteDC(memory);
        if (screen != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screen);
        previous = bitmap = memory = screen = bits = IntPtr.Zero;
    }
}

internal sealed class CursorSnapshot : IDisposable
{
    internal int X { get; }
    internal int Y { get; }
    internal int HotspotX { get; }
    internal int HotspotY { get; }
    internal IntPtr Icon { get; private set; }
    internal CursorSnapshot(int x, int y, int hotspotX, int hotspotY, IntPtr icon)
    { X = x; Y = y; HotspotX = hotspotX; HotspotY = hotspotY; Icon = icon; }
    public void Dispose()
    {
        if (Icon != IntPtr.Zero) { Native.DestroyIcon(Icon); Icon = IntPtr.Zero; }
    }
}

/// <summary>首帧只抓取干净桌面；带光标的画面在需要时按抓取时的光标位置与图标懒合成。</summary>
internal sealed class CaptureScene : IDisposable
{
    private readonly PixelRect region;
    private CursorSnapshot? cursor;
    private BitmapSource? withCursor;
    internal BitmapSource Image { get; }
    internal CaptureScene(PixelRect region, BitmapSource image, CursorSnapshot? cursor)
    { this.region = region; Image = image; this.cursor = cursor; }
    internal BitmapSource WithCursor()
    {
        if (withCursor != null) return withCursor;
        if (cursor == null) return Image;
        withCursor = ScreenCapture.CompositeCursor(Image, region, cursor);
        cursor.Dispose(); cursor = null;
        return withCursor;
    }
    public void Dispose()
    {
        cursor?.Dispose(); cursor = null;
    }
}

internal static class ScreenCapture
{
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Native.Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    internal static double MonitorScale(PixelPoint point)
    {
        var monitor = MonitorFromPoint(new Native.Point { X = (int)point.X, Y = (int)point.Y }, 2);
        return GetDpiForMonitor(monitor, 0, out var x, out _) >= 0 && x > 0 ? x / 96d : 1;
    }
    internal static PixelRect DesktopBounds => new PixelRect(Native.GetSystemMetrics(76), Native.GetSystemMetrics(77), Native.GetSystemMetrics(78), Native.GetSystemMetrics(79));
    internal static PixelRect MonitorBounds(PixelPoint point)
    {
        var monitor = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)point.X, (int)point.Y)).Bounds;
        return new PixelRect(monitor.X, monitor.Y, monitor.Width, monitor.Height);
    }
    internal static BitmapSource Capture(PixelRect region, bool cursor)
    {
        using (var grabber = new FrameGrabber(region, fillAlpha: false))
            return grabber.CaptureBgr32(cursor);
    }
    internal static CaptureScene CaptureScene(PixelRect region)
    {
        using (var grabber = new FrameGrabber(region, fillAlpha: false))
            return new CaptureScene(region, grabber.CaptureBgr32(false), grabber.CaptureCursor());
    }
    internal static BitmapSource CompositeCursor(BitmapSource image, PixelRect region, CursorSnapshot cursor)
    {
        var width = image.PixelWidth; var height = image.PixelHeight; var stride = checked(width * 4);
        var screen = Native.GetDC(IntPtr.Zero); var memory = Native.CreateCompatibleDC(screen); IntPtr bitmap = IntPtr.Zero, previous = IntPtr.Zero, bits = IntPtr.Zero;
        try
        {
            var info = new Native.BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            bitmap = Native.CreateDIBSection(screen, ref info, 0, out bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero || bits == IntPtr.Zero) return image;
            previous = Native.SelectObject(memory, bitmap);
            var size = checked(stride * height);
            image.CopyPixels(new System.Windows.Int32Rect(0, 0, width, height), bits, size, stride);
            Native.DrawIconEx(memory, cursor.X - region.X - cursor.HotspotX, cursor.Y - region.Y - cursor.HotspotY, cursor.Icon, 0, 0, 0, IntPtr.Zero, 3);
            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, bits, size, stride); result.Freeze(); return result;
        }
        finally
        {
            if (previous != IntPtr.Zero) Native.SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            if (memory != IntPtr.Zero) Native.DeleteDC(memory);
            if (screen != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }
    internal static (BitmapSource Image, BitmapSource WithCursor) CapturePair(PixelRect region)
    {
        using (var grabber = new FrameGrabber(region, fillAlpha: false))
        {
            var clean = grabber.CaptureBgr32(false);
            var cursor = grabber.CaptureCursorBgr32();
            return (clean, cursor);
        }
    }
    internal static BitmapSource Crop(BitmapSource desktop, PixelRect bounds, PixelRect selection)
    {
        var clipped = selection.Intersect(bounds);
        if (clipped.IsEmpty) throw new ArgumentException(TextCatalog.Get("截图区域为空。"));
        var image = new CroppedBitmap(desktop, new System.Windows.Int32Rect(clipped.X - bounds.X, clipped.Y - bounds.Y, clipped.Width, clipped.Height));
        image.Freeze(); return image;
    }
}
