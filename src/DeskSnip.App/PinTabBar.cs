using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskSnip.App.Windows;
using DeskSnip.Core;

namespace DeskSnip.App;

internal sealed class PinTabItem
{
    internal string Id { get; }
    internal string Title { get; }
    internal BitmapSource Thumbnail { get; }
    internal bool Active { get; }
    internal PinTabItem(string id, string title, BitmapSource thumbnail, bool active)
    {
        Id = id; Title = title; Thumbnail = thumbnail; Active = active;
    }
}

/// <summary>钉图成组后的顶部主色调页签栏：默认仅显示缩略图，自定义命名限字数显示；页签溢出时在被遮盖侧显示可点击滚动标识，空白区可直接拖动窗口。</summary>
internal sealed class PinTabBar : Border
{
    internal const double BarHeight = 30;
    internal const double MinBarWidth = 180;
    internal const int MaxDisplayChars = 6;
    private static readonly Regex DefaultResolutionTitle = new Regex(@"^(图片|Image)\s+\d+\s*[×xX]\s*\d+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private readonly ScrollViewer scroller;
    private readonly StackPanel strip;
    private readonly Button leftOverflow;
    private readonly Button rightOverflow;
    private readonly Border dragBlank;
    private readonly Canvas overlay;
    private readonly Border dropIndicator;
    private readonly List<(string Id, Border Element)> tabElements = new List<(string Id, Border Element)>();
    private string? draggingTabId;
    private bool draggingWindow;
    private bool tabDragging;
    private bool tabDraggedOutside;
    private Native.Point dragOrigin;
    private Native.Point lastWindowDrag;
    private int? currentDropSlot;

    internal Action<string>? ActivateRequested { get; set; }
    internal Action<string>? CloseTabRequested { get; set; }
    internal Action<string>? RenameTabRequested { get; set; }
    internal Action<string>? DetachTabRequested { get; set; }
    internal Action? DissolveGroupRequested { get; set; }
    internal Action? CloseGroupRequested { get; set; }
    internal Action<string, int>? ReorderRequested { get; set; }
    internal Action<string, PixelPoint>? TabDragOutsideMoved { get; set; }
    internal Action<string, PixelPoint>? TabDragOutsideEnded { get; set; }
    internal Action? WindowDragStarted { get; set; }
    internal Action<int, int>? WindowDragDelta { get; set; }
    internal Action<PixelPoint>? WindowDragMoved { get; set; }
    internal Action<PixelPoint>? WindowDragEnded { get; set; }
    internal Action? WindowDragCanceled { get; set; }
    internal IReadOnlyList<string> TabIds => tabElements.Select(item => item.Id).ToArray();
    internal bool LeftOverflowVisible => leftOverflow.Visibility == Visibility.Visible;
    internal bool RightOverflowVisible => rightOverflow.Visibility == Visibility.Visible;

    /// <summary>过滤默认“图片 W × H”分辨率名称，仅保留用户自定义命名并限制最大显示字数。</summary>
    internal static string FormatDisplayTitle(string? title)
    {
        var trimmed = (title ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed == "钉图" || string.Equals(trimmed, "Pin", StringComparison.OrdinalIgnoreCase))
            return "";
        if (DefaultResolutionTitle.IsMatch(trimmed))
            return "";
        return trimmed.Length > MaxDisplayChars ? trimmed.Substring(0, MaxDisplayChars) + "…" : trimmed;
    }

    internal PinTabBar()
    {
        Height = BarHeight;
        CornerRadius = new CornerRadius(6, 6, 0, 0);
        BorderThickness = new Thickness(1, 1, 1, 0);
        Padding = new Thickness(4, 3, 4, 0);
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Cursor = Cursors.SizeAll;

        leftOverflow = CreateOverflowButton("‹", L.Get("左侧还有更多页签（点击或滚轮向左滚动）"), () => ScrollTabsBy(-84));
        rightOverflow = CreateOverflowButton("›", L.Get("右侧还有更多页签（点击或滚轮向右滚动）"), () => ScrollTabsBy(84));

        strip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.Transparent };
        scroller = new ScrollViewer
        {
            Content = strip,
            Background = Brushes.Transparent,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false,
            Focusable = false,
            Cursor = Cursors.SizeAll
        };
        scroller.ScrollChanged += (_, _) => UpdateOverflowIndicators();

        dragBlank = new Border
        {
            MinWidth = 24,
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeAll,
            ToolTip = L.Get("拖动移动标签组"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var gripIcon = new ToolIcon(ToolGlyph.Grip)
        {
            Width = 10, Height = 14,
            Color = Freeze(new SolidColorBrush(Color.FromArgb(145, 255, 255, 255))),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 2),
            IsHitTestVisible = false
        };
        dragBlank.Child = gripIcon;

        var layout = new Grid { Background = Brushes.Transparent };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 24 });
        Grid.SetColumn(leftOverflow, 0);
        Grid.SetColumn(scroller, 1);
        Grid.SetColumn(rightOverflow, 2);
        Grid.SetColumn(dragBlank, 3);
        layout.Children.Add(leftOverflow);
        layout.Children.Add(scroller);
        layout.Children.Add(rightOverflow);
        layout.Children.Add(dragBlank);

        dropIndicator = new Border
        {
            Width = 2, Height = BarHeight - 7, CornerRadius = new CornerRadius(1),
            Background = Brushes.White, Visibility = Visibility.Collapsed, IsHitTestVisible = false
        };
        overlay = new Canvas { IsHitTestVisible = false };
        overlay.Children.Add(dropIndicator);

        var container = new Grid { Background = Brushes.Transparent };
        container.Children.Add(layout);
        container.Children.Add(overlay);
        Child = container;
        ApplyTheme();

        SizeChanged += (_, _) => UpdateScrollerConstraint();
        PreviewMouseWheel += (_, e) =>
        {
            if (scroller.ScrollableWidth <= 0) return;
            ScrollTabsBy(-e.Delta * .45);
            e.Handled = true;
        };
        PreviewMouseLeftButtonDown += OnBarPreviewMouseLeftButtonDown;
        MouseMove += OnBarMouseMove;
        MouseLeftButtonUp += OnBarMouseUp;
        LostMouseCapture += (_, _) => CancelDrag();
    }

    private static Button CreateOverflowButton(string symbol, string tooltip, Action onClick)
    {
        var idleBg = Freeze(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)));
        var hoverBg = Freeze(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)));
        var border = Freeze(new SolidColorBrush(Color.FromArgb(95, 255, 255, 255)));
        var button = new Button
        {
            Content = symbol,
            Width = 18,
            Height = BarHeight - 6,
            Margin = new Thickness(0, 0, 2, 2),
            Padding = new Thickness(0, -2, 0, 0),
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Background = idleBg,
            BorderBrush = border,
            BorderThickness = new Thickness(.8),
            Cursor = Cursors.Hand,
            Focusable = false,
            ToolTip = tooltip,
            Visibility = Visibility.Collapsed,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, tooltip);
        button.MouseEnter += (_, _) => button.Background = hoverBg;
        button.MouseLeave += (_, _) => button.Background = idleBg;
        button.Click += (_, e) => { e.Handled = true; onClick(); };
        return button;
    }

    private void ScrollTabsBy(double delta)
    {
        if (scroller.ScrollableWidth <= 0) return;
        scroller.ScrollToHorizontalOffset(Math.Max(0, Math.Min(scroller.ScrollableWidth, scroller.HorizontalOffset + delta)));
        UpdateOverflowIndicators();
    }

    private void UpdateScrollerConstraint()
    {
        var overflowReserved = (leftOverflow.Visibility == Visibility.Visible ? 20 : 0) + (rightOverflow.Visibility == Visibility.Visible ? 20 : 0);
        var available = Math.Max(36, ActualWidth - Padding.Left - Padding.Right - 26 - overflowReserved);
        scroller.MaxWidth = available;
        UpdateOverflowIndicators();
    }

    internal void UpdateOverflowIndicators()
    {
        var hasOverflow = scroller.ScrollableWidth > .5;
        var showLeft = hasOverflow && scroller.HorizontalOffset > .5;
        var showRight = hasOverflow && scroller.HorizontalOffset < scroller.ScrollableWidth - .5;
        var leftVis = showLeft ? Visibility.Visible : Visibility.Collapsed;
        var rightVis = showRight ? Visibility.Visible : Visibility.Collapsed;
        if (leftOverflow.Visibility != leftVis || rightOverflow.Visibility != rightVis)
        {
            leftOverflow.Visibility = leftVis;
            rightOverflow.Visibility = rightVis;
            var overflowReserved = (showLeft ? 20 : 0) + (showRight ? 20 : 0);
            var available = Math.Max(36, ActualWidth - Padding.Left - Padding.Right - 26 - overflowReserved);
            scroller.MaxWidth = available;
        }
    }

    internal void ApplyTheme()
    {
        var accent = AccentColor();
        var top = Blend(accent, Color.FromRgb(18, 42, 74), .14);
        var bottom = Blend(accent, Color.FromRgb(12, 30, 56), .28);
        var gradient = new LinearGradientBrush(top, bottom, new Point(0, 0), new Point(0, 1));
        gradient.Freeze();
        Background = gradient;
        BorderBrush = Freeze(new SolidColorBrush(Blend(accent, Color.FromRgb(10, 24, 46), .35)));
        dropIndicator.Background = Brushes.White;
    }

    internal void SetTabs(IReadOnlyList<PinTabItem> items)
    {
        ApplyTheme();
        strip.Children.Clear();
        tabElements.Clear();
        ShowDropSlot(null);
        if (items == null || items.Count < 2)
        {
            leftOverflow.Visibility = rightOverflow.Visibility = Visibility.Collapsed;
            return;
        }

        var accent = AccentColor();
        var activeBg = Application.Current?.TryFindResource("PanelBrush") as Brush ?? Brushes.White;
        var activeFg = Ui.Ink;
        var inactiveBg = Freeze(new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)));
        var inactiveHoverBg = Freeze(new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)));
        var inactiveBorder = Freeze(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)));
        var inactiveFg = Freeze(new SolidColorBrush(Color.FromArgb(238, 255, 255, 255)));
        var activeBorder = Freeze(new SolidColorBrush(Blend(accent, Colors.White, .25)));
        var thumbBorder = Freeze(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)));
        var closeHoverBg = Freeze(new SolidColorBrush(Color.FromArgb(215, 220, 68, 68)));
        Border? activeElement = null;

        foreach (var item in items)
        {
            var tabId = item.Id;
            var isActive = item.Active;
            var displayTitle = FormatDisplayTitle(item.Title);
            var hasCustomTitle = displayTitle.Length > 0;
            var closeIdleFg = isActive ? Ui.Subtle : Freeze(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)));

            var closeBtn = new Button
            {
                Content = "×", Width = 14, Height = 14, Padding = new Thickness(0), Margin = new Thickness(hasCustomTitle ? 4 : 3, 0, 0, 0),
                FontSize = 11, FontWeight = FontWeights.Bold, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Foreground = closeIdleFg, Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center,
                ToolTip = L.Get("关闭此页签"), Opacity = isActive ? .8 : .45
            };
            AutomationProperties.SetName(closeBtn, L.Format("关闭页签 {0}", item.Title));
            closeBtn.MouseEnter += (_, _) => { closeBtn.Opacity = 1; closeBtn.Background = closeHoverBg; closeBtn.Foreground = Brushes.White; };
            closeBtn.MouseLeave += (_, _) => { closeBtn.Opacity = isActive ? .8 : .45; closeBtn.Background = Brushes.Transparent; closeBtn.Foreground = closeIdleFg; };
            closeBtn.Click += (_, e) => { e.Handled = true; CloseTabRequested?.Invoke(tabId); };

            var thumb = new Border
            {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(2.5), BorderThickness = new Thickness(.6),
                BorderBrush = thumbBorder, Margin = new Thickness(0, 0, hasCustomTitle ? 5 : 0, 0), ClipToBounds = true, IsHitTestVisible = false,
                Child = new Image { Source = item.Thumbnail, Stretch = Stretch.UniformToFill }
            };
            RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.Fant);

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(thumb);
            if (hasCustomTitle)
            {
                row.Children.Add(new TextBlock
                {
                    Text = displayTitle,
                    VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isActive ? activeFg : inactiveFg,
                    IsHitTestVisible = false
                });
            }
            row.Children.Add(closeBtn);

            var topBar = new Border
            {
                Height = 2, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(1),
                Background = isActive ? Ui.Accent : Brushes.Transparent, IsHitTestVisible = false,
                Margin = new Thickness(-6, 0, -4, 0)
            };
            var tabGrid = new Grid();
            tabGrid.Children.Add(topBar);
            tabGrid.Children.Add(row);

            var tab = new Border
            {
                Background = isActive ? activeBg : inactiveBg,
                BorderBrush = isActive ? activeBorder : inactiveBorder,
                BorderThickness = new Thickness(.8, .8, .8, 0),
                CornerRadius = new CornerRadius(5, 5, 0, 0),
                Padding = new Thickness(hasCustomTitle ? 6 : 5, 0, 4, 0),
                Margin = new Thickness(0, 0, 3, 0),
                Cursor = Cursors.Hand,
                ToolTip = item.Title,
                Tag = tabId,
                Child = tabGrid
            };
            AutomationProperties.SetName(tab, L.Format("页签 {0}", item.Title));

            tab.MouseEnter += (_, _) =>
            {
                if (!isActive) tab.Background = inactiveHoverBg;
                closeBtn.Opacity = .95;
            };
            tab.MouseLeave += (_, _) =>
            {
                tab.Background = isActive ? activeBg : inactiveBg;
                closeBtn.Opacity = isActive ? .8 : .45;
            };
            tab.MouseLeftButtonDown += (_, e) =>
            {
                if (IsInsideElement(e.OriginalSource as DependencyObject, closeBtn)) return;
                if (e.ClickCount >= 2)
                {
                    e.Handled = true;
                    RenameTabRequested?.Invoke(tabId);
                    return;
                }
                draggingTabId = tabId;
                tabDragging = false;
                tabDraggedOutside = false;
                Native.GetCursorPos(out dragOrigin);
                CaptureMouse();
                e.Handled = true;
            };
            tab.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                OpenTabMenu(tab, tabId, isActive);
            };

            strip.Children.Add(tab);
            tabElements.Add((tabId, tab));
            if (isActive) activeElement = tab;
        }
        Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdateScrollerConstraint();
            activeElement?.BringIntoView();
            UpdateOverflowIndicators();
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    internal int SlotAtScreenPoint(PixelPoint screenPoint)
    {
        if (tabElements.Count == 0 || !IsLoaded) return tabElements.Count;
        var local = PointFromScreen(new Point(screenPoint.X, screenPoint.Y));
        return SlotAtLocalX(local.X);
    }

    internal void ShowDropSlot(int? slot)
    {
        currentDropSlot = slot;
        if (!slot.HasValue || tabElements.Count == 0)
        {
            dropIndicator.Visibility = Visibility.Collapsed;
            return;
        }
        var clamped = Math.Max(0, Math.Min(tabElements.Count, slot.Value));
        double x = 2;
        if (clamped < tabElements.Count)
        {
            var elem = tabElements[clamped].Element;
            if (elem.IsLoaded) x = elem.TranslatePoint(new Point(0, 0), overlay).X - 2;
        }
        else
        {
            var last = tabElements[tabElements.Count - 1].Element;
            if (last.IsLoaded) x = last.TranslatePoint(new Point(last.ActualWidth, 0), overlay).X + 1;
        }
        Canvas.SetLeft(dropIndicator, Math.Max(0, Math.Min(Math.Max(0, ActualWidth - 2), x)));
        Canvas.SetTop(dropIndicator, 3);
        dropIndicator.Visibility = Visibility.Visible;
    }

    private int SlotAtLocalX(double x)
    {
        for (var i = 0; i < tabElements.Count; i++)
        {
            var elem = tabElements[i].Element;
            if (!elem.IsLoaded) continue;
            var origin = elem.TranslatePoint(new Point(0, 0), this);
            if (x < origin.X + elem.ActualWidth / 2) return i;
        }
        return tabElements.Count;
    }

    private bool IsInsideInteractiveChild(DependencyObject? source)
    {
        for (var node = source; node != null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (ReferenceEquals(node, leftOverflow) || ReferenceEquals(node, rightOverflow)) return true;
            for (var i = 0; i < tabElements.Count; i++)
                if (ReferenceEquals(node, tabElements[i].Element)) return true;
        }
        return false;
    }

    private void OnBarPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideInteractiveChild(e.OriginalSource as DependencyObject)) return;
        draggingWindow = true;
        Native.GetCursorPos(out lastWindowDrag);
        WindowDragStarted?.Invoke();
        CaptureMouse();
        e.Handled = true;
    }

    private void OnBarMouseMove(object sender, MouseEventArgs e)
    {
        if (draggingWindow)
        {
            Native.GetCursorPos(out var current);
            var dx = current.X - lastWindowDrag.X;
            var dy = current.Y - lastWindowDrag.Y;
            lastWindowDrag = current;
            if (dx != 0 || dy != 0)
            {
                WindowDragDelta?.Invoke(dx, dy);
                WindowDragMoved?.Invoke(new PixelPoint(current.X, current.Y));
            }
            e.Handled = true;
            return;
        }
        if (draggingTabId == null) return;
        Native.GetCursorPos(out var point);
        if (!tabDragging)
        {
            if (Math.Abs(point.X - dragOrigin.X) < 6 && Math.Abs(point.Y - dragOrigin.Y) < 6) return;
            tabDragging = true;
        }
        var local = e.GetPosition(this);
        var outside = local.Y < -28 || local.Y > ActualHeight + 28 || local.X < -28 || local.X > ActualWidth + 28;
        tabDraggedOutside = outside;
        if (outside)
        {
            ShowDropSlot(null);
            TabDragOutsideMoved?.Invoke(draggingTabId, new PixelPoint(point.X, point.Y));
        }
        else
        {
            TabDragOutsideMoved?.Invoke(draggingTabId, new PixelPoint(int.MinValue, int.MinValue));
            ShowDropSlot(SlotAtLocalX(local.X));
        }
        e.Handled = true;
    }

    private void OnBarMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (draggingWindow)
        {
            draggingWindow = false;
            Native.GetCursorPos(out var end);
            ReleaseMouseCapture();
            WindowDragEnded?.Invoke(new PixelPoint(end.X, end.Y));
            e.Handled = true;
            return;
        }
        if (draggingTabId == null) return;
        var tabId = draggingTabId;
        var wasDragging = tabDragging;
        var wasOutside = tabDraggedOutside;
        var slot = currentDropSlot;
        Native.GetCursorPos(out var dropPoint);
        CancelDrag();
        ReleaseMouseCapture();
        e.Handled = true;
        if (!wasDragging)
        {
            ActivateRequested?.Invoke(tabId);
            return;
        }
        if (wasOutside)
        {
            TabDragOutsideEnded?.Invoke(tabId, new PixelPoint(dropPoint.X, dropPoint.Y));
            return;
        }
        if (slot.HasValue)
        {
            var oldIndex = tabElements.FindIndex(item => item.Id == tabId);
            if (oldIndex >= 0)
            {
                var targetIndex = slot.Value > oldIndex ? slot.Value - 1 : slot.Value;
                if (targetIndex != oldIndex) ReorderRequested?.Invoke(tabId, targetIndex);
            }
        }
    }

    private void CancelDrag()
    {
        var wasWindow = draggingWindow;
        draggingTabId = null;
        draggingWindow = false;
        tabDragging = false;
        tabDraggedOutside = false;
        ShowDropSlot(null);
        if (wasWindow) WindowDragCanceled?.Invoke();
    }

    private void OpenTabMenu(FrameworkElement target, string tabId, bool isActive)
    {
        var menu = FloatingTools.Menu();
        if (!isActive) menu.Items.Add(FloatingTools.Item(L.Get("切换到此页签"), () => ActivateRequested?.Invoke(tabId)));
        menu.Items.Add(FloatingTools.Item(L.Get("重命名页签…"), () => RenameTabRequested?.Invoke(tabId)));
        menu.Items.Add(FloatingTools.Item(L.Get("移出标签组"), () => DetachTabRequested?.Invoke(tabId), isActive ? "Esc" : ""));
        menu.Items.Add(FloatingTools.Item(L.Get("关闭此页签"), () => CloseTabRequested?.Invoke(tabId)));
        menu.Items.Add(new Separator());
        menu.Items.Add(FloatingTools.Item(L.Get("解散标签组"), () => DissolveGroupRequested?.Invoke()));
        menu.Items.Add(FloatingTools.Item(L.Get("关闭整组"), () => CloseGroupRequested?.Invoke()));
        menu.PlacementTarget = target;
        menu.IsOpen = true;
    }

    private static bool IsInsideElement(DependencyObject? source, DependencyObject target)
    {
        for (var node = source; node != null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (ReferenceEquals(node, target)) return true;
        return false;
    }

    private static Color AccentColor() => Ui.Accent is SolidColorBrush brush ? brush.Color : Color.FromRgb(52, 137, 245);
    private static Color Blend(Color baseColor, Color target, double weight)
    {
        byte Mix(byte a, byte b) => (byte)Math.Max(0, Math.Min(255, Math.Round(a + (b - a) * weight)));
        return Color.FromRgb(Mix(baseColor.R, target.R), Mix(baseColor.G, target.G), Mix(baseColor.B, target.B));
    }
    private static T Freeze<T>(T value) where T : Freezable { value.Freeze(); return value; }
}
