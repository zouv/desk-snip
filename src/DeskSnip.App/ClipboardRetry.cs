using System;
using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace DeskSnip.App;

/// <summary>剪贴板可能被其它程序短暂占用；图像走带重试的 WPF 写入，文件列表走原生 Win32 CF_HDROP 避免 OLE 延迟与跨进程等待。</summary>
internal static class ClipboardRetry
{
    private const uint CfHdrop = 15;
    private const uint GmemMoveable = 0x0002;
    private const uint GmemZeroinit = 0x0040;
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalFree(IntPtr hMem);

    internal static void SetImage(BitmapSource image) { var data = new DataObject(); data.SetImage(image); SetDataObject(data); }
    internal static void SetFileDropList(StringCollection files)
    {
        if (files == null || files.Count == 0) throw new ArgumentException("文件列表不能为空。", nameof(files));
        // DROPFILES 结构（20 字节：pFiles=20, pt={0,0}, fNC=0, fWide=1）+ UTF-16LE 路径列表 + 双空终止符。
        var builder = new StringBuilder();
        foreach (string? file in files)
        {
            if (string.IsNullOrEmpty(file)) continue;
            builder.Append(file).Append('\0');
        }
        builder.Append('\0');
        var pathBytes = Encoding.Unicode.GetBytes(builder.ToString());
        const int headerSize = 20;
        var totalSize = headerSize + pathBytes.Length;
        for (var attempt = 0; ; attempt++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                var hGlobal = IntPtr.Zero;
                var transferred = false;
                try
                {
                    if (!EmptyClipboard()) throw new ExternalException("EmptyClipboard failed.", Marshal.GetHRForLastWin32Error());
                    hGlobal = GlobalAlloc(GmemMoveable | GmemZeroinit, (UIntPtr)totalSize);
                    if (hGlobal == IntPtr.Zero) throw new ExternalException("GlobalAlloc failed.", Marshal.GetHRForLastWin32Error());
                    var pointer = GlobalLock(hGlobal);
                    if (pointer == IntPtr.Zero) throw new ExternalException("GlobalLock failed.", Marshal.GetHRForLastWin32Error());
                    try
                    {
                        Marshal.WriteInt32(pointer, 0, headerSize); // pFiles
                        Marshal.WriteInt32(pointer, 16, 1);         // fWide = TRUE
                        Marshal.Copy(pathBytes, 0, IntPtr.Add(pointer, headerSize), pathBytes.Length);
                    }
                    finally { GlobalUnlock(hGlobal); }
                    if (SetClipboardData(CfHdrop, hGlobal) == IntPtr.Zero)
                        throw new ExternalException("SetClipboardData failed.", Marshal.GetHRForLastWin32Error());
                    transferred = true;
                    return;
                }
                finally
                {
                    CloseClipboard();
                    if (!transferred && hGlobal != IntPtr.Zero) GlobalFree(hGlobal);
                }
            }
            if (attempt >= 9) throw new ExternalException("OpenClipboard failed.", Marshal.GetHRForLastWin32Error());
            Thread.Sleep(20);
        }
    }
    internal static void SetDataObject(DataObject data)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { Clipboard.SetDataObject(data, true); return; }
            catch (ExternalException) when (attempt < 9) { Thread.Sleep(50); }
        }
    }
}
