using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using DeskSnip.App.Windows;
using DeskSnip.Core;

namespace DeskSnip.App.Recording;

/// <summary>Windows 原生 H.264 / MP4。实例必须在同一工作线程创建、写入、释放。</summary>
public sealed class Mp4Writer : IDisposable
{
    private IntPtr sink;
    private readonly uint streamIndex;
    private readonly int width;
    private readonly int height;
    private readonly byte[] nv12;
    private bool started;
    private bool comInitialized;
    private bool complete;
    private long lastTimestamp = -1;
    public Mp4Writer(string path, int width, int height, int fps, int quality = 80, bool manageMediaFoundation = true)
    {
        if (width < 2 || height < 2 || width % 2 != 0 || height % 2 != 0 || width > 4096 || height > 4096 || (long)width * height > 8_294_400)
            throw new ArgumentException(L.Get("MP4 选区需为偶数尺寸，且不超过 4096 边长和 829 万像素，请缩小选区。"));
        if (fps < 1 || fps > 60 || quality < 1 || quality > 100) throw new ArgumentOutOfRangeException(nameof(fps));
        this.width = width; this.height = height; nv12 = new byte[width * height * 3 / 2];
        IntPtr attributes = IntPtr.Zero, output = IntPtr.Zero, input = IntPtr.Zero;
        try
        {
            if (manageMediaFoundation)
            {
                Mf.Check(Native.CoInitializeEx(IntPtr.Zero, 0)); comInitialized = true;
                Mf.Check(Mf.MFStartup(0x00020070, 0)); started = true;
            }
            Mf.Check(Mf.MFCreateAttributes(out attributes, 3));
            Mf.Uint(attributes, "08b845d8-2b74-4afe-9d53-be16d2d5ae4f", 1); // DISABLE_THROTTLING：节奏由录制循环控制。
            Mf.Uint(attributes, "a634a91c-822b-41b9-a494-4de4643612b0", 1); // MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS：允许硬件 H.264 编码。
            Mf.Check(Mf.MFCreateSinkWriterFromURL(path, IntPtr.Zero, attributes, out sink));
            Mf.Check(Mf.MFCreateMediaType(out output)); SetVideoType(output, "34363248-0000-0010-8000-00aa00389b71", fps);
            Mf.Uint(output, "20332624-fb0d-4d9e-bd0d-cbf6786c102e", TargetBitrate(width, height, fps, quality));
            Mf.Check(Mf.Method<Mf.AddStream>(sink, 3)(sink, output, out streamIndex));
            Mf.Check(Mf.MFCreateMediaType(out input)); SetVideoType(input, "3231564e-0000-0010-8000-00aa00389b71", fps); // NV12
            Mf.Uint(input, "644b4e48-1e02-4516-b0eb-c01ca9d49ac6", (uint)width);
            Mf.Check(Mf.Method<Mf.SetInput>(sink, 4)(sink, streamIndex, input, IntPtr.Zero));
            Mf.Check(Mf.Method<Mf.Simple>(sink, 5)(sink));
        }
        catch { Dispose(); throw; }
        finally { Mf.Release(ref input); Mf.Release(ref output); Mf.Release(ref attributes); }
    }
    /// <summary>按分辨率线性、帧率开方计算桌面录屏合理码率，避免 1080p/60fps 产生过大文件拖慢复制与粘贴。</summary>
    internal static uint TargetBitrate(int width, int height, int fps, int quality)
    {
        var estimated = width * (double)height * Math.Sqrt(fps / 15.0) * (0.4 + 2.6 * quality / 100.0) * 0.65;
        return (uint)Math.Max(600_000, Math.Min(20_000_000, estimated));
    }
    private void SetVideoType(IntPtr type, string subtype, int fps)
    {
        Mf.GuidValue(type, "48eba18e-f8c9-4687-bf11-0a74c9f96a8f", "73646976-0000-0010-8000-00aa00389b71");
        Mf.GuidValue(type, "f7e34c9a-42e8-4714-b74b-cb29d72c35e5", subtype);
        Mf.Ulong(type, "1652c33d-d6b2-4012-b834-72030849a37d", (ulong)(uint)width << 32 | (uint)height);
        Mf.Ulong(type, "c459a2e8-3d2c-4e44-b132-fee5156c7bb0", (ulong)(uint)fps << 32 | 1);
        Mf.Ulong(type, "c6376a1e-8d0a-4027-be45-6d9a0ad39bb6", 1ul << 32 | 1);
        Mf.Uint(type, "e2724bb8-e676-4806-b4b2-a8d6efb44ccd", 2); // progressive
        Mf.Uint(type, "3e23d450-2c75-4d25-a00e-b91670d12327", 2); // MF_MT_YUV_MATRIX：BT.601
        Mf.Uint(type, "c21b8ee5-b956-4071-8daf-325edf5cab11", 2); // MF_MT_VIDEO_NOMINAL_RANGE：16-235
    }
    public void WriteFrame(byte[] bgra, long timestampTicks, long durationTicks)
    {
        if (sink == IntPtr.Zero || complete) throw new ObjectDisposedException(nameof(Mp4Writer));
        if (bgra.Length != width * height * 4 || durationTicks <= 0 || timestampTicks < 0 || timestampTicks <= lastTimestamp)
            throw new ArgumentException(TextCatalog.Get("帧或时间戳无效。"));
        ConvertNv12(bgra);
        IntPtr sample = IntPtr.Zero, buffer = IntPtr.Zero;
        try
        {
            Mf.Check(Mf.MFCreateMemoryBuffer(nv12.Length, out buffer));
            Mf.Check(Mf.Method<Mf.LockBuffer>(buffer, 3)(buffer, out var pointer, out _, out _));
            try { Marshal.Copy(nv12, 0, pointer, nv12.Length); }
            finally { Mf.Check(Mf.Method<Mf.Simple>(buffer, 4)(buffer)); }
            Mf.Check(Mf.Method<Mf.SetLength>(buffer, 6)(buffer, nv12.Length));
            Mf.Check(Mf.MFCreateSample(out sample));
            Mf.Check(Mf.Method<Mf.SetPointer>(sample, 42)(sample, buffer));
            Mf.Check(Mf.Method<Mf.SetLong>(sample, 36)(sample, timestampTicks));
            Mf.Check(Mf.Method<Mf.SetLong>(sample, 38)(sample, durationTicks));
            Mf.Check(Mf.Method<Mf.WriteSample>(sink, 6)(sink, streamIndex, sample));
            lastTimestamp = timestampTicks;
        }
        finally { Mf.Release(ref sample); Mf.Release(ref buffer); }
    }
    private void ConvertNv12(byte[] pixels)
    {
        var w = width; var h = height; var chroma = w * h; var dst = nv12; var rowPairs = h >> 1;
        void ConvertRowPair(int pair)
        {
            var y0 = pair << 1;
            var yRow0 = y0 * w;
            var yRow1 = yRow0 + w;
            var pRow0 = yRow0 << 2;
            var pRow1 = yRow1 << 2;
            var uvRow = chroma + pair * w;
            for (var x = 0; x < w; x += 2)
            {
                var o00 = pRow0 + (x << 2);
                var b00 = pixels[o00]; var g00 = pixels[o00 + 1]; var r00 = pixels[o00 + 2];
                var b01 = pixels[o00 + 4]; var g01 = pixels[o00 + 5]; var r01 = pixels[o00 + 6];
                var o10 = pRow1 + (x << 2);
                var b10 = pixels[o10]; var g10 = pixels[o10 + 1]; var r10 = pixels[o10 + 2];
                var b11 = pixels[o10 + 4]; var g11 = pixels[o10 + 5]; var r11 = pixels[o10 + 6];
                dst[yRow0 + x] = (byte)(((66 * r00 + 129 * g00 + 25 * b00 + 128) >> 8) + 16);
                dst[yRow0 + x + 1] = (byte)(((66 * r01 + 129 * g01 + 25 * b01 + 128) >> 8) + 16);
                dst[yRow1 + x] = (byte)(((66 * r10 + 129 * g10 + 25 * b10 + 128) >> 8) + 16);
                dst[yRow1 + x + 1] = (byte)(((66 * r11 + 129 * g11 + 25 * b11 + 128) >> 8) + 16);
                var rAvg = (r00 + r01 + r10 + r11) >> 2;
                var gAvg = (g00 + g01 + g10 + g11) >> 2;
                var bAvg = (b00 + b01 + b10 + b11) >> 2;
                var uv = uvRow + x;
                dst[uv] = (byte)(((-38 * rAvg - 74 * gAvg + 112 * bAvg + 128) >> 8) + 128);
                dst[uv + 1] = (byte)(((112 * rAvg - 94 * gAvg - 18 * bAvg + 128) >> 8) + 128);
            }
        }
        if (chroma >= 128_000) Parallel.For(0, rowPairs, ConvertRowPair);
        else for (var pair = 0; pair < rowPairs; pair++) ConvertRowPair(pair);
    }
    public void Complete()
    {
        if (complete) return;
        if (sink == IntPtr.Zero) throw new ObjectDisposedException(nameof(Mp4Writer));
        Mf.Check(Mf.Method<Mf.Simple>(sink, 11)(sink)); complete = true;
    }
    public void Dispose()
    {
        Mf.Release(ref sink);
        if (started) { Mf.MFShutdown(); started = false; }
        if (comInitialized) { Native.CoUninitialize(); comInitialized = false; }
    }
}
