using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DeskSnip.App.Imaging;
using DeskSnip.App.Windows;
using DeskSnip.Core;
using Microsoft.Win32;

namespace DeskSnip.App;

internal sealed partial class PinWindow : ProductWindow
{
    private readonly Image image;
    private readonly Border frame;
    private readonly PinTabBar tabBar;
    private readonly Border mergeBanner;
    private readonly PinSelectionGlow selectionGlow;
    private readonly Border pinHint;
    private readonly TextBlock pinHintText;
    private readonly DispatcherTimer pinHintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
    private readonly Grid grid;
    private readonly Action<BitmapSource>? persist;
    private readonly bool restored;
    private readonly AppSettings initialSettings;
    private readonly PixelRect captureRegion;
    private Window? rescueToolbar;
    private AppSettings Settings => SettingsRequested?.Invoke() ?? initialSettings;
    internal BitmapSource OutputBitmap => Settings.PinOutputImage == "Original" ? original : Bitmap;
    internal BitmapSource EditableBaseImage => editableBase;
    internal AnnotationDocument? EditableDocument => editableDocument;
    internal bool CanMove => PinPreferenceRules.MovementAllowed(Settings, Presentation.Locked);
    private Native.Point dragStart;
    private double initialScale;
    private double initialLeft;
    private double initialTop;
    private bool resizing;
    private bool moving;
    private SelectionHandle resizeHandle;
    private bool forceClose;
    private bool closing;
    private bool closed;
    private BitmapSource original;
    private BitmapSource editableBase;
    private AnnotationDocument? editableDocument;
    private IntPtr handle;
    internal BitmapSource Bitmap { get; private set; }
    internal PinPresentation Presentation { get; } = new PinPresentation();
    internal Action? PresentationChanged { get; set; }
    internal Action<PinWindow, bool>? SelectRequested { get; set; }
    internal Action<PinWindow, int, int>? MoveRequested { get; set; }
    internal Action<PinWindow, PixelPoint>? DragMoveUpdated { get; set; }
    internal Action<PinWindow, PixelPoint>? DragMoveEnded { get; set; }
    internal Action<PinWindow>? DragMoveCanceled { get; set; }
    internal Action<PinWindow, int>? CycleTabRequested { get; set; }
    internal Action<string>? ActivateTabRequested { get; set; }
    internal Action<string>? CloseTabRequested { get; set; }
    internal Action<string>? RenameTabRequested { get; set; }
    internal Action<string>? DetachTabRequested { get; set; }
    internal Action<string, int>? ReorderTabRequested { get; set; }
    internal Action<string, PixelPoint>? TabDragOutsideMoved { get; set; }
    internal Action<string, PixelPoint>? TabDragOutsideEnded { get; set; }
    internal Action? DissolveTabGroupRequested { get; set; }
    internal Action? CloseTabGroupRequested { get; set; }
    internal Func<PinWindow, IReadOnlyList<(string TargetId, string Label)>>? MergeTargetsRequested { get; set; }
    internal Action<string, string>? MergeIntoTargetRequested { get; set; }
    internal Func<bool>? CanMergeSelectedRequested { get; set; }
    internal Action? MergeSelectedRequested { get; set; }
    internal Action<BitmapSource>? RecognizeRequested { get; set; }
    internal Action<BitmapSource>? ServiceRecognitionRequested { get; set; }
    internal Func<AppSettings>? SettingsRequested { get; set; }
    internal Action<BitmapSource>? CopyRequested { get; set; }
    internal Func<BitmapSource, Window, string?>? SaveRequested { get; set; }
    internal Action<BitmapSource>? QuickSaveRequested { get; set; }
    private bool selected;
    private bool selectionBorderVisible = true;
    private static readonly Brush SelectionBlue = CreateSelectionBlue();
    private static Brush CreateSelectionBlue() { var brush = new SolidColorBrush(Color.FromArgb(204, 23, 78, 150)); brush.Freeze(); return brush; }
    private bool inlineEditing;
    private AnnotationCanvas? inlineCanvas;
    private InlineAnnotationBar? inlineBar;
    private Popup? inlinePopup;
    private AnnotationListBar? inlineList;
    private Popup? inlineListPopup;
    private FloatingToolbar? inlineActionBar;
    private static readonly uint PinProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
    internal Action<AnnotationKind>? RememberToolRequested { get; set; }
    internal bool Selected { get => selected; set { selected = value; UpdateFrame(); } }
    internal bool SelectionBorderVisible => selectionBorderVisible;
    internal PinSelectionGlow SelectionGlow => selectionGlow;
    internal bool HintVisible => pinHint.Visibility == Visibility.Visible;
    internal string HintText => pinHintText.Text;
    internal string Id { get; }
    internal string GroupId { get; set; }
    internal string TabGroupId { get; set; } = "";
    internal int TabOrder { get; set; }
    internal bool TabBarVisible => tabBar.Visibility == Visibility.Visible;
    internal PinTabBar TabBar => tabBar;
    internal bool MergeBannerVisible => mergeBanner.Visibility == Visibility.Visible;
    internal bool WantedVisible { get; set; } = true;
    internal PinWindow(BitmapSource source, PinRecord? record = null, Action<BitmapSource>? persist = null, bool restored = false, BitmapSource? originalSource = null, AppSettings? settings = null, PixelRect captureRegion = default, BitmapSource? annotationBase = null, AnnotationDocument? annotations = null)
    {
        Bitmap = source; original = originalSource ?? source; editableBase = annotationBase ?? source; editableDocument = annotations; this.persist = persist; this.restored = restored;
        initialSettings = settings?.Clone() ?? new AppSettings(); this.captureRegion = captureRegion;
        Id = record?.Id ?? Guid.NewGuid().ToString("N"); GroupId = record?.GroupId ?? "default";
        TabGroupId = record?.TabGroupId ?? ""; TabOrder = record?.TabOrder ?? 0;
        Title = L.Get("DeskSnip · 钉图"); WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = record?.Topmost ?? initialSettings.PinDefaultTopmost; Presentation.Topmost = Topmost; ShowInTaskbar = !Topmost && initialSettings.PinTaskbarWhenUnpinned; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual;
        Presentation.SetOpacity(initialSettings.PinDefaultOpacity / 100d);
        if (record != null)
        {
            Title = record.Title; Presentation.SetScale(record.Scale); Presentation.SetOpacity(record.Opacity);
            Presentation.Locked = record.Locked; Presentation.ClickThrough = record.ClickThrough; Presentation.Topmost = record.Topmost;
            WantedVisible = record.Visible;
            if (restored) { Left = record.X; Top = record.Y; }
        }
        image = new Image { Source = source, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(image, initialSettings.PinSmoothScaling ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
        var grid = new Grid(); grid.Children.Add(image); this.grid = grid;
        frame = new Border { Child = grid, BorderThickness = new Thickness(1), BorderBrush = Ui.Accent, Background = Brushes.White };
        tabBar = new PinTabBar { Visibility = Visibility.Collapsed };
        tabBar.ActivateRequested = id => ActivateTabRequested?.Invoke(id);
        tabBar.CloseTabRequested = id => CloseTabRequested?.Invoke(id);
        tabBar.RenameTabRequested = id => RenameTabRequested?.Invoke(id);
        tabBar.DetachTabRequested = id => DetachTabRequested?.Invoke(id);
        tabBar.ReorderRequested = (id, index) => ReorderTabRequested?.Invoke(id, index);
        tabBar.TabDragOutsideMoved = (id, point) => TabDragOutsideMoved?.Invoke(id, point);
        tabBar.TabDragOutsideEnded = (id, point) => TabDragOutsideEnded?.Invoke(id, point);
        tabBar.DissolveGroupRequested = () => DissolveTabGroupRequested?.Invoke();
        tabBar.CloseGroupRequested = () => CloseTabGroupRequested?.Invoke();
        tabBar.WindowDragStarted = () => { if (!inlineEditing) SelectRequested?.Invoke(this, false); };
        tabBar.WindowDragDelta = (dx, dy) =>
        {
            if (inlineEditing || !CanMove) return;
            if (MoveRequested != null) MoveRequested(this, dx, dy); else MoveByPhysical(dx, dy);
        };
        tabBar.WindowDragMoved = point => { if (!inlineEditing && CanMove) DragMoveUpdated?.Invoke(this, point); };
        tabBar.WindowDragEnded = point =>
        {
            if (!inlineEditing && CanMove) DragMoveEnded?.Invoke(this, point);
            PresentationChanged?.Invoke();
        };
        tabBar.WindowDragCanceled = () => DragMoveCanceled?.Invoke(this);
        mergeBanner = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(220, 52, 137, 245)), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(8, 8, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            Child = new TextBlock { Text = L.Get("松开合并为标签组"), Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Microsoft YaHei UI") }
        };
        selectionGlow = new PinSelectionGlow { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        pinHintText = new TextBlock { Foreground = Brushes.White, FontSize = 12, FontFamily = new FontFamily("Microsoft YaHei UI") };
        pinHint = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(214, 24, 30, 38)), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 8, 4),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10), IsHitTestVisible = false, Visibility = Visibility.Collapsed, Child = pinHintText
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(tabBar, 0);
        Grid.SetRow(frame, 1); Grid.SetRow(selectionGlow, 1); Grid.SetRow(pinHint, 1); Grid.SetRow(mergeBanner, 1);
        root.Children.Add(tabBar); root.Children.Add(frame); root.Children.Add(selectionGlow); root.Children.Add(pinHint); root.Children.Add(mergeBanner);
        Content = root;
        pinHintTimer.Tick += (_, _) => { pinHintTimer.Stop(); pinHint.Visibility = Visibility.Collapsed; };
        Width = Math.Min(source.PixelWidth + 2, 900); Height = Width / source.PixelWidth * source.PixelHeight;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(Hook);
            if (!this.restored && Settings.PinAutoFit) FitToScreen(); SetInteraction(); ResizeImage();
        };
        Loaded += (_, _) =>
        {
            ResizeImage();
            if (this.restored && record != null && Native.GetWindowRect(handle, out var rect)) Native.SetWindowPos(handle, IntPtr.Zero, (int)record.X, (int)record.Y, rect.Right - rect.Left, rect.Bottom - rect.Top, 0x0014);
            if (!this.restored) PositionNew();
            if (Settings.PinRescueOnShow) Rescue();
            RefreshAppearance();
        };
        Closed += (_, _) => { closed = true; pinHintTimer.Stop(); EndInlineEdit(false); CloseRescueToolbar(); };
        LocationChanged += (_, _) => { PositionRescueToolbar(); RepositionInlinePopups(); PresentationChanged?.Invoke(); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { inlineCanvas?.CommitPendingText(); HideInlinePopups(); } else ShowInlinePopups();
            UpdateRescueToolbar();
        };
        SizeChanged += (_, _) => UpdateInlineLayout();
        InitializeConfiguredMouse();
        Activated += (_, _) => ShowInlinePopups();
        Deactivated += (_, _) => Dispatcher.BeginInvoke(new Action(CheckInlineFocus), DispatcherPriority.Background);
        PreviewKeyDown += Keys;
        AllowDrop = true;
        Drop += (_, e) =>
        {
            if (inlineEditing) return;
            if (Presentation.Locked && Settings.PinLockDrop) return;
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1) Replace(ImageFiles.Load(files[0]));
                else if (e.Data.GetDataPresent(DataFormats.Bitmap) && e.Data.GetData(DataFormats.Bitmap) is BitmapSource bitmap) Replace(ImageFiles.Normalize(bitmap));
            }
            catch (Exception error) { Ui.Error(this, error, L.Get("替换钉图")); }
        };
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!forceClose && !PinPreferenceRules.CloseAllowed(Settings, Presentation.Locked, false)) e.Cancel = true;
        base.OnClosing(e);
        if (!e.Cancel) { closing = true; CloseRescueToolbar(); }
    }
    internal void MouseAction(string action, int direction, string anchor = "TopLeft")
    {
        try
        {
            switch (action)
            {
                case "Zoom": ResizeAnchored(() => Presentation.Zoom(direction, (Keyboard.Modifiers & ModifierKeys.Alt) != 0, Settings.PinZoomStep, Settings.PinFineZoomStep, MinimumScale), anchor); ShowZoomHint(); break;
                case "Opacity": Presentation.Fade(direction, Settings.PinOpacityStep); ResizeImage(); ShowOpacityHint(); break;
                case "Original": ResizeAnchored(Presentation.ToggleOriginal, anchor); break;
                case "Close": RequestCloseFromInput(false); break;
                case "Hide": WantedVisible = false; Hide(); PresentationChanged?.Invoke(); break;
                case "Copy": Copy(); break;
                case "Lock": Presentation.Locked = !Presentation.Locked; SetInteraction(); break;
            }
        }
        catch (Exception error) { Ui.Error(this, error, L.Get("钉图鼠标操作")); }
    }
    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x0021 && Presentation.ClickThrough) { handled = true; return new IntPtr(3); }
        return IntPtr.Zero;
    }
    private void ResizeImage()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var imageDipWidth = Bitmap.PixelWidth * Presentation.Scale / dpi.DpiScaleX;
        var imageDipHeight = Bitmap.PixelHeight * Presentation.Scale / dpi.DpiScaleY;
        var tabVisible = TabBarVisible;
        var extraHeight = tabVisible ? PinTabBar.BarHeight : 0;
        var contentWidth = tabVisible ? Math.Max(PinTabBar.MinBarWidth, imageDipWidth) : imageDipWidth;
        if (tabVisible && imageDipWidth < PinTabBar.MinBarWidth)
        {
            frame.HorizontalAlignment = HorizontalAlignment.Left;
            frame.Width = Math.Max(3, imageDipWidth + 2);
        }
        else
        {
            frame.HorizontalAlignment = HorizontalAlignment.Stretch;
            frame.Width = double.NaN;
        }
        Width = Math.Max(3, contentWidth + ChromeSize);
        Height = Math.Max(3, imageDipHeight + ChromeSize + extraHeight);
        Opacity = Presentation.ClickThrough ? Math.Min(Settings.PinClickThroughOpacity / 100d, Presentation.Opacity) : Presentation.Opacity;
        PositionRescueToolbar();
        PresentationChanged?.Invoke();
    }
    private void ApplyFrameMargins()
    {
        var margin = Settings.PinShowShadow ? 6d : 0d;
        var tabVisible = TabBarVisible;
        tabBar.Margin = new Thickness(margin, margin, margin, 0);
        frame.Margin = tabVisible ? new Thickness(margin, 0, margin, margin) : new Thickness(margin);
    }
    internal void UpdateTabBar(IReadOnlyList<PinTabItem> items)
    {
        if (closed) return;
        var wasVisible = TabBarVisible;
        var nowVisible = items != null && items.Count >= 2;
        if (nowVisible) tabBar.SetTabs(items!);
        else tabBar.SetTabs(Array.Empty<PinTabItem>());
        tabBar.Visibility = nowVisible ? Visibility.Visible : Visibility.Collapsed;
        ApplyFrameMargins();
        if (wasVisible != nowVisible)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var shiftY = (int)Math.Round(PinTabBar.BarHeight * dpi.DpiScaleY);
            if (handle != IntPtr.Zero && Native.GetWindowRect(handle, out var rect))
                Native.SetWindowPos(handle, IntPtr.Zero, rect.Left, rect.Top + (nowVisible ? -shiftY : shiftY), 0, 0, 0x0015);
            else if (!double.IsNaN(Top))
                Top += nowVisible ? -PinTabBar.BarHeight : PinTabBar.BarHeight;
        }
        ResizeImage();
        UpdateFrame();
    }
    internal void ShowMergePreview(int? slot)
    {
        if (closed) return;
        if (!slot.HasValue)
        {
            tabBar.ShowDropSlot(null);
            mergeBanner.Visibility = Visibility.Collapsed;
            return;
        }
        if (TabBarVisible)
        {
            mergeBanner.Visibility = Visibility.Collapsed;
            tabBar.ShowDropSlot(slot);
        }
        else
        {
            tabBar.ShowDropSlot(null);
            mergeBanner.Visibility = Visibility.Visible;
        }
    }
    internal (bool Hit, int Slot) HitTestMergeZone(PixelPoint screenPoint)
    {
        if (closed || !IsVisible || inlineEditing || Presentation.ClickThrough || handle == IntPtr.Zero) return (false, 0);
        if (!Native.GetWindowRect(handle, out var rect)) return (false, 0);
        if (screenPoint.X < rect.Left || screenPoint.X > rect.Right) return (false, 0);
        var dpi = VisualTreeHelper.GetDpi(this);
        if (TabBarVisible)
        {
            var top = rect.Top - 8;
            var bottom = rect.Top + (int)Math.Ceiling((PinTabBar.BarHeight + 18) * dpi.DpiScaleY);
            if (screenPoint.Y < top || screenPoint.Y > bottom) return (false, 0);
            return (true, tabBar.SlotAtScreenPoint(screenPoint));
        }
        var height = Math.Max(1, rect.Bottom - rect.Top);
        var zone = Math.Min((int)Math.Ceiling(36 * dpi.DpiScaleY), Math.Max((int)Math.Ceiling(22 * dpi.DpiScaleY), height / 3));
        if (screenPoint.Y < rect.Top - 8 || screenPoint.Y > rect.Top + zone) return (false, 0);
        return (true, 1);
    }
    internal PixelPoint GetPhysicalPosition()
    {
        if (handle != IntPtr.Zero && Native.GetWindowRect(handle, out var rect)) return new PixelPoint(rect.Left, rect.Top);
        return new PixelPoint(double.IsNaN(Left) ? 0 : Left, double.IsNaN(Top) ? 0 : Top);
    }
    internal void SetPhysicalPosition(int x, int y)
    {
        if (handle != IntPtr.Zero) Native.SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x0015);
        else { var dpi = VisualTreeHelper.GetDpi(this); Left = x / dpi.DpiScaleX; Top = y / dpi.DpiScaleY; }
    }
    internal void SyncTopmost(bool topmost)
    {
        if (Presentation.Topmost == topmost) return;
        Presentation.Topmost = topmost;
        SetInteraction();
    }
    private void SetInteraction()
    {
        if (handle == IntPtr.Zero) return;
        var style = Native.GetWindowLongPtr(handle, Native.GwlExStyle).ToInt64() & ~Native.WsExNoActivate;
        style = Presentation.Topmost || !Settings.PinTaskbarWhenUnpinned ? style | Native.WsExToolWindow : style & ~Native.WsExToolWindow;
        style = Presentation.ClickThrough ? style | Native.WsExTransparent : style & ~Native.WsExTransparent;
        Native.SetWindowLongPtr(handle, Native.GwlExStyle, new IntPtr(style));
        Topmost = Presentation.Topmost; ShowInTaskbar = !Topmost && Settings.PinTaskbarWhenUnpinned;
        AllowDrop = !Presentation.Locked || !Settings.PinLockDrop;
        Native.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, 0x0037);
        UpdateFrame();
        UpdateRescueToolbar(); ResizeImage();
        PresentationChanged?.Invoke();
    }
    private void UpdateFrame()
    {
        var current = Settings;
        var normal = Presentation.ClickThrough ? Brush(current.ClickThroughColor) : Presentation.Locked && current.PinShowLockHint ? Brush(current.LockedPinColor) : Brush(current.AccentColor);
        var glow = Selected && selectionBorderVisible;
        frame.BorderBrush = glow ? SelectionBlue : normal;
        selectionGlow.Halo = frame.Margin.Left;
        selectionGlow.Visibility = glow ? Visibility.Visible : Visibility.Collapsed;
        selectionGlow.InvalidateVisual();
        frame.ToolTip = Presentation.Locked && current.PinShowLockHint ? L.Get("钉图已锁定；L 解锁") : null;
        frame.Effect = current.PinShowShadow && !glow ? new DropShadowEffect { Color = Presentation.ClickThrough ? ((SolidColorBrush)Brush(current.ClickThroughColor)).Color : Colors.Black, BlurRadius = 6, ShadowDepth = 1, Opacity = .3 } : null;
    }
    internal void ToggleSelectionBorder()
    {
        if (!Selected) return;
        selectionBorderVisible = !selectionBorderVisible;
        UpdateFrame();
    }
    private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;
    private double ChromeSize => Settings.PinShowShadow ? 14 : 2;
    internal void RefreshAppearance()
    {
        if (closed) return;
        var current = Settings;
        RenderOptions.SetBitmapScalingMode(image, current.PinSmoothScaling ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
        ApplyFrameMargins();
        tabBar.ApplyTheme();
        frame.Effect = current.PinShowShadow ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 6, ShadowDepth = 1, Opacity = .3 } : null;
        frame.Background = current.PinTransparentBackground == "Transparent" ? Brushes.Transparent : current.PinTransparentBackground == "Light" ? Brushes.White : current.PinTransparentBackground == "Dark" ? Brush("#202020") : Checkerboard();
        AllowDrop = !Presentation.Locked || !current.PinLockDrop;
        SetInteraction(); ResizeImage();
    }
    private static Brush Checkerboard()
    {
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        drawing.Children.Add(new GeometryDrawing(Brush("#DADADA"), null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
        drawing.Children.Add(new GeometryDrawing(Brush("#DADADA"), null, new RectangleGeometry(new Rect(8, 8, 8, 8))));
        var brush = new DrawingBrush(drawing) { Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.Tile, Stretch = Stretch.None }; brush.Freeze(); return brush;
    }
    private void ChangeScale(Action operation)
    {
        if (!CanMove) return;
        var locked = Presentation.Locked; Presentation.Locked = false;
        try { operation(); } finally { Presentation.Locked = locked; }
    }
    private void ResizeAnchored(Action operation, string anchor)
    {
        if (!CanMove || anchor == "Disabled") return;
        var exists = handle != IntPtr.Zero && Native.GetWindowRect(handle, out _);
        var oldWidth = Width; var oldHeight = Height; var oldPosition = new PixelPoint(double.IsNaN(Left) ? 0 : Left, double.IsNaN(Top) ? 0 : Top);
        if (exists && Native.GetWindowRect(handle, out var before)) { oldWidth = before.Right - before.Left; oldHeight = before.Bottom - before.Top; oldPosition = new PixelPoint(before.Left, before.Top); }
        Native.GetCursorPos(out var mouse); ChangeScale(operation); ResizeImage();
        var dpi = VisualTreeHelper.GetDpi(this);
        var position = PinPreferenceRules.ResizePosition(oldPosition, oldWidth, oldHeight, Width * (exists ? dpi.DpiScaleX : 1), Height * (exists ? dpi.DpiScaleY : 1), anchor, new PixelPoint(mouse.X, mouse.Y));
        if (exists) Native.SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(position.X), (int)Math.Round(position.Y), 0, 0, 0x0015);
        else { Left = position.X; Top = position.Y; }
        PresentationChanged?.Invoke();
    }
    private double MinimumScale
    {
        get
        {
            var width = Math.Max(1, Bitmap.PixelWidth); var height = Math.Max(1, Bitmap.PixelHeight);
            return Math.Min(8, Math.Max(.10, Math.Max(30.0 / width, 30.0 / height)));
        }
    }
    private void ShowZoomHint() => ShowPinHint(L.Format("缩放 {0:0}% · {1} × {2} px", Presentation.Scale * 100, Math.Round(Bitmap.PixelWidth * Presentation.Scale), Math.Round(Bitmap.PixelHeight * Presentation.Scale)));
    private void ShowOpacityHint() => ShowPinHint(L.Format("透明度 {0:0}%", Presentation.Opacity * 100));
    private void ShowPinHint(string text)
    {
        pinHintText.Text = text; pinHint.Visibility = Visibility.Visible;
        pinHintTimer.Stop(); pinHintTimer.Start();
    }
    private void PositionNew()
    {
        if (handle == IntPtr.Zero) return;
        Native.GetCursorPos(out var mouse);
        var screen = Settings.PinDisplayPosition == "PrimaryCenter" ? System.Windows.Forms.Screen.PrimaryScreen : System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(mouse.X, mouse.Y));
        var work = screen.WorkingArea; var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Ceiling(Width * dpi.DpiScaleX); var height = (int)Math.Ceiling(Height * dpi.DpiScaleY);
        var x = work.X + (work.Width - width) / 2; var y = work.Y + (work.Height - height) / 2;
        if (Settings.PinDisplayPosition == "Mouse") { x = mouse.X; y = mouse.Y; }
        else if (Settings.PinDisplayPosition == "Screenshot" && !captureRegion.IsEmpty) { x = captureRegion.X - (int)Math.Round(ChromeSize / 2 * dpi.DpiScaleX); y = captureRegion.Y - (int)Math.Round(ChromeSize / 2 * dpi.DpiScaleY); }
        Native.SetWindowPos(handle, IntPtr.Zero, x, y, width, height, 0x0014);
    }
    private void UpdateRescueToolbar()
    {
        if (closed || closing) return;
        if (!Presentation.ClickThrough || !Settings.PinClickThroughToolbar)
        { CloseRescueToolbar(); return; }
        if (rescueToolbar == null && IsLoaded && IsVisible)
        {
            rescueToolbar = new ProductWindow { Title = L.Get("DeskSnip · 解除钉图穿透"), WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Owner = this };
            var bar = new FloatingToolbar { Margin = new Thickness(6) }; rescueToolbar.Content = bar;
            bar.Items.Children.Add(FloatingTools.Button(ToolGlyph.Pin, L.Get("解除鼠标穿透"), () => { Presentation.ClickThrough = false; SetInteraction(); }));
            FloatingTools.Configure(bar.Items, Settings.ToolbarIconSize, Settings.PinShowMenuShortcuts);
            rescueToolbar.Loaded += (_, _) => PositionRescueToolbar();
        }
        if (rescueToolbar != null) { if (IsVisible) rescueToolbar.Show(); else rescueToolbar.Hide(); PositionRescueToolbar(); }
    }
    private void CloseRescueToolbar()
    {
        var toolbar = rescueToolbar; rescueToolbar = null; toolbar?.Close();
    }
    private void PositionRescueToolbar()
    {
        if (rescueToolbar == null || !rescueToolbar.IsLoaded || handle == IntPtr.Zero || !Native.GetWindowRect(handle, out var rect)) return;
        var dpi = VisualTreeHelper.GetDpi(rescueToolbar); var width = Math.Max(1, (int)Math.Ceiling(rescueToolbar.ActualWidth * dpi.DpiScaleX)); var height = Math.Max(1, (int)Math.Ceiling(rescueToolbar.ActualHeight * dpi.DpiScaleY));
        var work = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        Native.SetWindowPos(new WindowInteropHelper(rescueToolbar).Handle, Native.Topmost, Math.Max(work.Left, Math.Min(rect.Right - width, work.Right - width)), Math.Max(work.Top, Math.Min(rect.Top - height, work.Bottom - height)), width, height, 0x0010);
    }
    internal void MoveByPhysical(int dx, int dy)
    {
        if (!CanMove) return;
        if (handle != IntPtr.Zero && Native.GetWindowRect(handle, out var rect)) Native.SetWindowPos(handle, IntPtr.Zero, rect.Left + dx, rect.Top + dy, 0, 0, 0x0015);
        else { var dpi = VisualTreeHelper.GetDpi(this); Left += dx / dpi.DpiScaleX; Top += dy / dpi.DpiScaleY; }
        PresentationChanged?.Invoke();
    }
    private void FitToScreen()
    {
        var work = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        ChangeScale(() => Presentation.SetScale(Math.Min(1, Math.Min(work.Width * .9 / Bitmap.PixelWidth, work.Height * .9 / Bitmap.PixelHeight))));
    }
    private void ResizeDrag()
    {
        if (!resizing || !CanMove) return;
        Native.GetCursorPos(out var point);
        var dx = point.X - dragStart.X; var dy = point.Y - dragStart.Y;
        var horizontal = (resizeHandle & (SelectionHandle.Left | SelectionHandle.Right)) != 0;
        var vertical = (resizeHandle & (SelectionHandle.Top | SelectionHandle.Bottom)) != 0;
        var changeX = ((resizeHandle & SelectionHandle.Left) != 0 ? -dx : dx) / (double)Bitmap.PixelWidth;
        var changeY = ((resizeHandle & SelectionHandle.Top) != 0 ? -dy : dy) / (double)Bitmap.PixelHeight;
        var change = horizontal && vertical ? Math.Abs(changeX) > Math.Abs(changeY) ? changeX : changeY : horizontal ? changeX : changeY;
        ChangeScale(() => Presentation.SetScale(Math.Max(.01, initialScale + change))); ResizeImage(); var dpi = VisualTreeHelper.GetDpi(this);
        if ((resizeHandle & SelectionHandle.Left) != 0) Left = initialLeft - Bitmap.PixelWidth * (Presentation.Scale - initialScale) / dpi.DpiScaleX;
        if ((resizeHandle & SelectionHandle.Top) != 0) Top = initialTop - Bitmap.PixelHeight * (Presentation.Scale - initialScale) / dpi.DpiScaleY;
    }
    internal void Rescue()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var screens = System.Windows.Forms.Screen.AllScreens.Select(s => new PixelRect(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height)).ToArray();
        var rectangle = handle != IntPtr.Zero && Native.GetWindowRect(handle, out var rect) ? new PixelRect(rect.Left, rect.Top, Math.Max(1, rect.Right - rect.Left), Math.Max(1, rect.Bottom - rect.Top)) :
            new PixelRect((int)(double.IsNaN(Left) ? 0 : Left * dpi.DpiScaleX), (int)(double.IsNaN(Top) ? 0 : Top * dpi.DpiScaleY), Math.Max(1, (int)(Width * dpi.DpiScaleX)), Math.Max(1, (int)(Height * dpi.DpiScaleY)));
        var rescued = ScreenPlacement.Rescue(rectangle, screens);
        if (handle != IntPtr.Zero) Native.SetWindowPos(handle, IntPtr.Zero, rescued.X, rescued.Y, rescued.Width, rescued.Height, 0x0014);
        var locked = Presentation.Locked; Presentation.Locked = false;
        Presentation.SetScale(Math.Max(.01, Math.Min((rescued.Width - ChromeSize * dpi.DpiScaleX) / Bitmap.PixelWidth, (rescued.Height - ChromeSize * dpi.DpiScaleY) / Bitmap.PixelHeight)));
        Presentation.Locked = locked;
        PresentationChanged?.Invoke();
    }
    internal void CloseForExit() { forceClose = true; Close(); }
    internal void RequestClose() { if (PinPreferenceRules.CloseAllowed(Settings, Presentation.Locked, false)) Close(); }
    internal void CloseForDestruction() { forceClose = true; Close(); }
    private void RequestCloseFromInput(bool keyboard)
    {
        if (!PinPreferenceRules.CloseAllowed(Settings, Presentation.Locked, keyboard)) return;
        if ((keyboard ? Settings.PinConfirmKeyClose : Settings.PinConfirmMouseClose) && MessageBox.Show(this, L.Get("关闭当前钉图？关闭后可从历史恢复。"), L.Get("关闭钉图"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        forceClose = true; Close();
    }
    internal void CloseFromEscape()
    {
        if (!string.IsNullOrEmpty(TabGroupId) && TabBarVisible && DetachTabRequested != null)
        {
            DetachTabRequested(Id);
            return;
        }
        if (!PinPreferenceRules.CloseAllowed(Settings, Presentation.Locked, true)) return;
        forceClose = true; Close();
    }
    private void CopyAndClose()
    {
        if (!PinPreferenceRules.CloseAllowed(Settings, Presentation.Locked, false)) return;
        if (inlineEditing && inlineCanvas != null) inlineCanvas.CommitPendingText();
        var image = inlineEditing && inlineCanvas != null ? AnnotationRenderer.Flatten(inlineCanvas.Image, inlineCanvas.Document.Items) : OutputBitmap;
        forceClose = true; Close();
        Copy(image);
    }
    internal void Rename(string title) { if (string.IsNullOrWhiteSpace(title) || title.Length > 128) throw new ArgumentException(L.Get("标题需要 1–128 字符。")); Title = title; PresentationChanged?.Invoke(); }
    internal PinRecord CaptureRecord(PinRecord record)
    {
        var value = record.Clone(); value.Title = Title; value.GroupId = GroupId; value.Visible = WantedVisible;
        value.TabGroupId = TabGroupId; value.TabOrder = TabOrder;
        if (handle != IntPtr.Zero && Native.GetWindowRect(handle, out var rect)) { value.X = rect.Left; value.Y = rect.Top; }
        else { value.X = double.IsNaN(Left) ? 0 : Left; value.Y = double.IsNaN(Top) ? 0 : Top; }
        value.Scale = Presentation.Scale; value.Opacity = Presentation.Opacity; value.Locked = Presentation.Locked; value.ClickThrough = Presentation.ClickThrough; value.Topmost = Presentation.Topmost;
        value.PixelWidth = Bitmap.PixelWidth; value.PixelHeight = Bitmap.PixelHeight; return value;
    }
    internal void Replace(BitmapSource replacement)
    {
        replacement = ImageFiles.Normalize(replacement); editableBase = replacement; editableDocument = null;
        persist?.Invoke(replacement); Bitmap = replacement; image.Source = Bitmap; ResizeImage();
    }
    private void Keys(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is ComboBox) return;
        if (inlineEditing) { if (HandleInlineEditKey(e)) e.Handled = true; return; }
        if (e.Key == Key.Tab && (Keyboard.Modifiers & ModifierKeys.Control) != 0 && TabBarVisible)
        {
            CycleTabRequested?.Invoke(this, (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape) { CloseFromEscape(); e.Handled = true; return; }
        if (HandleConfiguredKey(e)) return;
        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None) { BeginInlineEdit(); e.Handled = true; return; }
        if (Settings.BuiltinShortcuts != null) return;
        var control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Shift) != 0) { RecognizeRequested?.Invoke(Bitmap); e.Handled = true; }
        else if (e.Key == Key.L) { Presentation.Locked = !Presentation.Locked; SetInteraction(); e.Handled = true; }
        else if (e.Key == Key.T && !control) { Presentation.Topmost = !Presentation.Topmost; SetInteraction(); e.Handled = true; }
        else if (e.Key == Key.B) { WantedVisible = false; Hide(); PresentationChanged?.Invoke(); e.Handled = true; }
        else if (e.Key == Key.C && control) { Copy(); e.Handled = true; }
        else if (e.Key == Key.S && control) { Save(); e.Handled = true; }
        else if (e.Key == Key.V && control && (!Presentation.Locked || !Settings.PinLockDrop)) { var bitmap = Clipboard.GetImage(); if (bitmap != null) Replace(bitmap); e.Handled = true; }
        else if (CanMove)
        {
            var dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0; var dy = e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0;
            if (dx != 0 || dy != 0) { if (MoveRequested != null) MoveRequested(this, dx, dy); else MoveByPhysical(dx, dy); e.Handled = true; }
        }
    }
    internal void RestoreInteraction()
    {
        Presentation.RestoreInteraction(); Presentation.Topmost = true; SetInteraction(); ResizeImage();
        if (!IsVisible) Show();
    }
    internal string Description => L.Format("{0} × {1} · {2:P0}{3}{4}",Bitmap.PixelWidth,Bitmap.PixelHeight,Presentation.Opacity,(Presentation.Locked ? L.Get(" · 锁定") : ""),(Presentation.ClickThrough ? L.Get(" · 穿透") : ""));
    private void Save()
    {
        if (SaveRequested != null) { SaveRequested(OutputBitmap, this); return; }
        SaveWithDialog(OutputBitmap);
    }
    private void SaveWithDialog(BitmapSource source)
    {
        var dialog = new SaveFileDialog { Filter = L.Get("PNG 图片|*.png|JPEG 图片|*.jpg|BMP 图片|*.bmp"), FileName = "DeskSnip-pin.png", AddExtension = true };
        if (dialog.ShowDialog(this) != true) return;
        try { ImageFiles.Save(source, dialog.FileName, Settings.JpegQuality, Settings.SaveExif); }
        catch (Exception e) { Ui.Error(this, e, L.Get("保存钉图")); }
    }
    private void Copy() => Copy(OutputBitmap);
    private void Copy(BitmapSource source)
    {
        try { if (CopyRequested != null) CopyRequested(source); else ClipboardRetry.SetImage(source); }
        catch (System.Runtime.InteropServices.ExternalException) { MessageBox.Show(L.Get("剪贴板暂时不可用，请稍后重试。"), L.Get("复制钉图"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        catch (Exception error) { Ui.Error(this, error, L.Get("复制钉图")); }
    }
    private void Transform(ImageTransform transform)
    {
        try { Replace(ImageTransforms.Apply(Bitmap, transform)); }
        catch (Exception e) { Ui.Error(this, e, L.Get("变换钉图")); }
    }
}

/// <summary>选中钉图的深蓝色渐变边框：内侧约 80% 不透明度，过渡带约为空白区的 2/3。</summary>
internal sealed class PinSelectionGlow : FrameworkElement
{
    private static readonly Pen[] Rings = CreateRings();
    internal double Halo { get; set; }
    private static Pen[] CreateRings()
    {
        var pens = new Pen[4];
        for (var i = 0; i < pens.Length; i++)
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)(51 + i * 51), 23, 78, 150));
            var pen = new Pen(brush, 1); brush.Freeze(); pen.Freeze(); pens[i] = pen;
        }
        return pens;
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 4 || ActualHeight < 4 || Halo < 1) return;
        var rings = Math.Min(Rings.Length, (int)Math.Floor(Halo * 2 / 3));
        for (var i = 0; i < rings; i++)
        {
            var inset = Halo - rings + .5 + i;
            dc.DrawRectangle(null, Rings[i], new Rect(inset, inset, Math.Max(0, ActualWidth - inset * 2), Math.Max(0, ActualHeight - inset * 2)));
        }
    }
}
