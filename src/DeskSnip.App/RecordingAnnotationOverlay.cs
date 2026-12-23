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
    private InlineAnnotationBar? inlineBar;
    private AnnotationListBar? listBar;
    private Popup? barPopup;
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
    /// <summary>标记工具选中时自动显示对应标注工具栏与侧边列表，不提供单独显隐开关。</summary>
    internal bool ToolsVisible => barPopup != null && barPopup.IsOpen;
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
        inlineBar = new InlineAnnotationBar(canvas, settings, withFinish: false, showShortcuts: settings.ScreenshotShowShortcuts);
        listBar = new AnnotationListBar(canvas);
        barPopup = CreatePopup(inlineBar, (popupSize, targetSize) => new[]
        {
            new CustomPopupPlacement(new Point(8, targetSize.Height - popupSize.Height - 8), PopupPrimaryAxis.Vertical),
            new CustomPopupPlacement(new Point(8, 8), PopupPrimaryAxis.Vertical)
        });
        listPopup = CreatePopup(listBar, (popupSize, targetSize) => new[]
        {
            new CustomPopupPlacement(new Point(-popupSize.Width - 8, 8), PopupPrimaryAxis.Vertical),
            new CustomPopupPlacement(new Point(targetSize.Width + 8, 8), PopupPrimaryAxis.Vertical),
            new CustomPopupPlacement(new Point(8, 8), PopupPrimaryAxis.Horizontal)
        });
        canvas.ToolChanged += UpdateTools;
        canvas.Changed += UpdateTools;
    }
    private Popup CreatePopup(FrameworkElement child, Func<Size, Size, CustomPopupPlacement[]> placements)
    {
        var popup = new Popup { PlacementTarget = this, Placement = PlacementMode.Custom, StaysOpen = true, AllowsTransparency = true, PopupAnimation = PopupAnimation.None, Child = child };
        popup.CustomPopupPlacementCallback = (popupSize, targetSize, _) => placements(popupSize, targetSize);
        popup.Opened += (_, _) => ExcludeFromCapture(child);
        child.Loaded += (_, _) => ExcludeFromCapture(child);
        return popup;
    }
    private void ExcludeFromCapture(Visual child)
    {
        if (PresentationSource.FromVisual(child) is HwndSource source)
            Native.SetWindowDisplayAffinity(source.Handle, settings.RecordingExcludeToolbar ? 0x11u : 0u);
    }
    private void UpdateTools()
    {
        if (barPopup == null || listPopup == null) return;
        var show = canvas.Kind.HasValue;
        if (show)
        {
            barPopup.IsOpen = true;
            listPopup.IsOpen = canvas.Document.Items.Count > 0;
            if (PresentationSource.FromVisual(inlineBar!) is HwndSource source) Native.SetWindowDisplayAffinity(source.Handle, settings.RecordingExcludeToolbar ? 0x11u : 0u);
            if (PresentationSource.FromVisual(listBar!) is HwndSource listSource) Native.SetWindowDisplayAffinity(listSource.Handle, settings.RecordingExcludeToolbar ? 0x11u : 0u);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (barPopup.IsOpen) ExcludeFromCapture(inlineBar!);
                if (listPopup.IsOpen) ExcludeFromCapture(listBar!);
            }), DispatcherPriority.Loaded);
        }
        else { barPopup.IsOpen = false; listPopup.IsOpen = false; }
    }
    private void CloseTools()
    {
        if (barPopup != null) barPopup.IsOpen = false;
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
