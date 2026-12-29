using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskSnip.App.Imaging;
using DeskSnip.Core;

namespace DeskSnip.App;

internal sealed class PixelMagnifier : FrameworkElement
{
    private int Radius => Math.Max(1, (int)Math.Ceiling(GridSize / Cell / 2));
    private double Cell => settings.MagnifierZoom;
    private const double Padding = 12;
    private const double GridSize = 121;
    private static readonly SolidColorBrush PanelBrush = Freeze(new SolidColorBrush(Color.FromArgb(248, 23, 38, 50)));
    private static readonly Pen WhitePen = Freeze(new Pen(Brushes.White, 1));
    private static readonly Pen CrossPen = Freeze(new Pen(Brushes.Yellow, 1));
    private static readonly Pen CenterPen = Freeze(new Pen(Brushes.Yellow, 2));
    private static readonly Rect GridRect = new Rect(Padding, Padding, GridSize, GridSize);
    private static readonly RectangleGeometry GridClip = Freeze(new RectangleGeometry(GridRect));
    private readonly PixelInspector inspector;
    private readonly AppSettings settings;
    private readonly Pen gridPen;
    private readonly Typeface typeface;
    private PixelPoint point;
    private PixelRect selection;
    private PixelColorFormat format;
    private bool relative;
    private static T Freeze<T>(T value) where T : Freezable { value.Freeze(); return value; }
    internal PixelMagnifier(PixelInspector inspector, AppSettings? settings = null)
    {
        this.inspector = inspector; this.settings = settings?.Clone() ?? new AppSettings();
        var gridBrush = (Brush)new BrushConverter().ConvertFromString(this.settings.MagnifierGridColor)!;
        if (gridBrush.CanFreeze) gridBrush.Freeze();
        gridPen = Freeze(new Pen(gridBrush, .5));
        typeface = new Typeface(this.settings.InterfaceFont);
        Width = GridSize + Padding * 2; Height = GridSize + (this.settings.MagnifierShowShortcuts ? 113 : 75);
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, this.settings.MagnifierSmooth ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
    }
    internal void Update(PixelPoint position, PixelRect region, PixelColorFormat colorFormat, bool selectionRelative)
    {
        point = inspector.Clamp(position); selection = region; format = colorFormat; relative = selectionRelative;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRoundedRectangle(PanelBrush, WhitePen, new Rect(0, 0, Width, Height), 7, 7);
        var viewport = inspector.Viewport(point, Radius);
        var localX = (int)point.X - inspector.Bounds.X; var localY = (int)point.Y - inspector.Bounds.Y;
        var sample = new CroppedBitmap(inspector.Image, viewport);
        dc.PushClip(GridClip);
        dc.DrawRectangle(Brushes.Black, null, GridRect);
        var origin = Padding + (GridSize - Cell) / 2;
        dc.DrawImage(sample, new Rect(origin + (viewport.X - localX) * Cell, origin + (viewport.Y - localY) * Cell, viewport.Width * Cell, viewport.Height * Cell));
        if (settings.MagnifierGrid) for (var i = -Radius; i <= Radius + 1; i++)
        {
            dc.DrawLine(gridPen, new Point(origin + i * Cell, Padding), new Point(origin + i * Cell, Padding + GridSize));
            dc.DrawLine(gridPen, new Point(Padding, origin + i * Cell), new Point(Padding + GridSize, origin + i * Cell));
        }
        if (settings.MagnifierCrosshair)
        {
            var center = Padding + GridSize / 2;
            dc.DrawLine(CrossPen, new Point(Padding, center), new Point(origin - 2, center)); dc.DrawLine(CrossPen, new Point(origin + Cell + 2, center), new Point(Padding + GridSize, center));
            dc.DrawLine(CrossPen, new Point(center, Padding), new Point(center, origin - 2)); dc.DrawLine(CrossPen, new Point(center, origin + Cell + 2), new Point(center, Padding + GridSize));
        }
        if (settings.MagnifierCenter) dc.DrawRectangle(null, CenterPen, new Rect(origin, origin, Cell, Cell));
        dc.Pop();
        var color = inspector.Sample(point);
        var swatch = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue)); swatch.Freeze();
        dc.DrawRectangle(swatch, WhitePen, new Rect(Padding, GridSize + 24, 16, 16));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Text(dc, color.Format(format), Padding, GridSize + 45, 12, dpi);
        if (settings.MagnifierCoordinates) Text(dc, (relative && !selection.IsEmpty ? L.Get("选区 ") : L.Get("屏幕 ")) + PixelColor.Coordinates(point, selection, relative), Padding + 23, GridSize + 24, 11, dpi);
        if (settings.MagnifierShowShortcuts) { Text(dc, L.Get("C 取色 · Shift 格式 · P 坐标"), Padding, GridSize + 65, 10, dpi); Text(dc, L.Get("Alt+C 复制坐标 · WASD 微调"), Padding, GridSize + 82, 10, dpi); }
    }
    private void Text(DrawingContext dc, string text, double x, double y, double size, double pixelsPerDip)
    {
        var value = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size,
            Brushes.White, pixelsPerDip) { MaxTextWidth = Width - Padding * 2 };
        dc.DrawText(value, new Point(x, y));
    }
}
