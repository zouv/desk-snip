using System.Linq;
using System.Windows.Media.Imaging;
using DeskSnip.App.Imaging;
using DeskSnip.Core;
using Xunit;

namespace DeskSnip.Tests;

public class TextImageTests
{
    [Fact] public void ClipboardTextRendersAsOpaqueWhiteImage() => ImagingTests.Sta(() =>
    {
        var image = TextImageRenderer.Render("hello\r\nworld");
        Assert.IsType<RenderTargetBitmap>(image);
        Assert.True(image.PixelWidth > 32); Assert.True(image.PixelHeight > 32); Assert.True(image.PixelWidth < 552);
        var pixel = new byte[4]; image.CopyPixels(new System.Windows.Int32Rect(0, 0, 1, 1), pixel, 4, 0);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, pixel);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4]; image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        Assert.Contains(Enumerable.Range(0, pixels.Length / 4), index => pixels[index * 4] < 128);
    });
    [Fact] public void LongClipboardTextWrapsAtMaximumWidth() => ImagingTests.Sta(() =>
    {
        var image = TextImageRenderer.Render(string.Join(" ", Enumerable.Repeat("wrapping", 60)));
        Assert.InRange(image.PixelWidth, 400, 552);
        Assert.True(image.PixelHeight > 80);
    });
    [Fact] public void TrayLabelsUseRenamedActions()
    {
        Assert.Equal("预设截图", DesktopActions.Label("CustomCapture"));
        Assert.Equal("钉剪贴板", DesktopActions.Label("Pin"));
        Assert.Equal("显示 / 隐藏所有钉图", DesktopActions.Label("TogglePins"));
    }
}
