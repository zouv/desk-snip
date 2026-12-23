using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskSnip.App.Imaging;

/// <summary>把剪贴板文本渲染为白底黑字的图片，用于“钉剪贴板”。</summary>
public static class TextImageRenderer
{
    private const double MaxTextWidth = 520;
    private const double Padding = 16;
    private const double FontSize = 14;

    public static BitmapSource Render(string text, string fontFamily = "Microsoft YaHei UI")
    {
        if (text == null) throw new ArgumentNullException(nameof(text));
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        if (normalized.Length == 0) throw new ArgumentException("Text cannot be empty.", nameof(text));
        var typeface = new Typeface(new FontFamily(string.IsNullOrWhiteSpace(fontFamily) ? "Microsoft YaHei UI" : fontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(normalized, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, FontSize, Brushes.Black, 1.0)
        {
            MaxTextWidth = MaxTextWidth,
            Trimming = TextTrimming.None
        };
        var contentWidth = Math.Max(1, formatted.WidthIncludingTrailingWhitespace);
        var contentHeight = Math.Max(1, formatted.Height);
        var width = (int)Math.Ceiling(contentWidth + Padding * 2);
        var height = (int)Math.Ceiling(contentHeight + Padding * 2);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            drawing.DrawText(formatted, new Point(Padding, Padding));
        }
        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
}
