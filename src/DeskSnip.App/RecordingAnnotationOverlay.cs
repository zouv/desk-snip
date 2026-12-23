using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskSnip.App.Windows;
using DeskSnip.Core;

namespace DeskSnip.App;

/// <summary>录屏区域的透明标注层：位于实时画面之上，默认鼠标穿透，选择标记工具后才接收绘制。</summary>
internal sealed class RecordingAnnotationOverlay : Window
{
    private readonly PixelRect region;
    private readonly AnnotationCanvas canvas;
    private readonly AppSettings settings;
    private AnnotationListBar? listBar;
    private Popup? listPopup;
    internal RecordingAnnotationOverlay(PixelRect region, IEnumerable<Annotation>? annotations = null, AppSettings? settings = null)
    {
        this.region = region; this.settings = settings?.Clone() ?? new AppSettings();
        Title = L.Get("DeskSnip · 录屏标注"); WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual;
        canvas = new AnnotationCanvas(Transparent(region.Width, region.Height), this.settings) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, HideEditorChrome = true, ExcludeTextPopupFromCapture = true };
        canvas.SetTool(null); canvas.IsHitTestVisible = false;
        if (annotations != null) foreach (var annotation in annotations) { try { canvas.Document.Add(annotation); } catch (ArgumentException) { } }
        Content = canvas;
        BuildTools();
        Width = region.Width; Height = region.Height;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle; var dpi = VisualTreeHelper.GetDpi(this);
            Width = region.Width / dpi.DpiScaleX; Height = region.Height / dpi.DpiScaleY;
            Native.SetWindowPos(handle, Native.Topmost, region.X, region.Y, region.Width, region.Height, 0x0040);
            SetClickThrough(true); UpdateCanvasScale();
        };
        Loaded += (_, _) => { UpdateCanvasScale(); SetClickThrough(!canvas.Kind.HasValue); UpdateTools(); };
        SizeChanged += (_, _) => UpdateCanvasScale();
        Closed += (_, _) => CloseTools();
    }
    internal AnnotationCanvas Canvas => canvas;
    internal IReadOnlyList<Annotation> Annotations => canvas.Document.Items;
    /// <summary>标记工具选中且已有标记时自动显示侧边标记列表；标注工具栏由录制控制条承载。</summary>
    internal bool ListVisible => listPopup != null && listPopup.IsOpen;
    internal void SetTool(AnnotationKind? kind)
    {
        canvas.SetTool(kind); canvas.IsHitTestVisible = kind.HasValue;
        SetClickThrough(!kind.HasValue);
        if (kind.HasValue) { Show(); Activate(); canvas.Focus(); Keyboard.Focus(canvas); }
        UpdateTools();
    }
    internal void SetClickThrough(bool enabled)
    {
        var handle = new WindowInteropHelper(this).Handle; if (handle == IntPtr.Zero) return;
        var style = Native.GetWindowLongPtr(handle, Native.GwlExStyle).ToInt64();
        if (enabled) style |= Native.WsExTransparent | Native.WsExNoActivate | Native.WsExToolWindow;
        else style &= ~(Native.WsExTransparent | Native.WsExNoActivate);
        Native.SetWindowLongPtr(handle, Native.GwlExStyle, new IntPtr(style));
        Native.SetWindowPos(handle, Native.Topmost, 0, 0, 0, 0, 0x0013);
    }
    internal void CloseForExit() => Close();
    private void BuildTools()
    {
        listBar = new AnnotationListBar(canvas);
        listPopup = new Popup { PlacementTarget = this, Placement = PlacementMode.Custom, StaysOpen = true, AllowsTransparency = true, PopupAnimation = PopupAnimation.None, Child = listBar };
        listPopup.CustomPopupPlacementCallback = (popupSize, targetSize, _) => new[]
        {
            new CustomPopupPlacement(new Point(-popupSize.Width - 8, 8), PopupPrimaryAxis.Vertical),
            new CustomPopupPlacement(new Point(targetSize.Width + 8, 8), PopupPrimaryAxis.Vertical)
        };
        listPopup.Opened += (_, _) => ExcludeFromCapture(listBar);
        listBar.Loaded += (_, _) => ExcludeFromCapture(listBar);
        canvas.ToolChanged += UpdateTools;
        canvas.Changed += UpdateTools;
    }
    private void ExcludeFromCapture(Visual child)
    {
        if (PresentationSource.FromVisual(child) is HwndSource source)
            Native.SetWindowDisplayAffinity(source.Handle, settings.RecordingExcludeToolbar ? 0x11u : 0u);
    }
    private void UpdateTools()
    {
        if (listPopup == null) return;
        var show = canvas.Kind.HasValue && canvas.Document.Items.Count > 0;
        listPopup.IsOpen = show;
        if (!show) return;
        if (PresentationSource.FromVisual(listBar!) is HwndSource listSource) Native.SetWindowDisplayAffinity(listSource.Handle, settings.RecordingExcludeToolbar ? 0x11u : 0u);
        Dispatcher.BeginInvoke(new Action(() => { if (listPopup.IsOpen) ExcludeFromCapture(listBar!); }), DispatcherPriority.Loaded);
    }
    private void CloseTools()
    {
        if (listPopup != null) listPopup.IsOpen = false;
    }
    private void UpdateCanvasScale()
    {
        if (canvas.Image.PixelWidth < 1 || ActualWidth < 1 || ActualHeight < 1) return;
        canvas.LayoutTransform = new ScaleTransform(ActualWidth / canvas.Image.PixelWidth, ActualHeight / canvas.Image.PixelHeight);
    }
    private static BitmapSource Transparent(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var index = 3; index < pixels.Length; index += 4) pixels[index] = 1;
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        image.Freeze(); return image;
    }
}
