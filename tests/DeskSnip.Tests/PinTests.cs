using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using DeskSnip.App;
using DeskSnip.App.Imaging;
using DeskSnip.Core;
using Xunit;

namespace DeskSnip.Tests;

public class PinTests
{
    private static BitmapSource Image()
    {
        var pixels = new byte[40 * 30 * 4]; for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var image = BitmapSource.Create(40, 30, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 160); image.Freeze(); return image;
    }
    private static void PreviewGlow(PinWindow pin, string name)
    {
        var directory = Environment.GetEnvironmentVariable("DESK_SNIP_TEST_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        System.IO.Directory.CreateDirectory(directory);
        var root = (FrameworkElement)pin.Content; var width = pin.Width; var height = pin.Height;
        root.Measure(new Size(width, height)); root.Arrange(new Rect(new Point(), new Size(width, height))); root.UpdateLayout();
        const double scale = 10;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output = System.IO.File.Create(System.IO.Path.Combine(directory, name)); encoder.Save(output);
    }
    private static void Preview(FrameworkElement element, string name)
    {
        var directory = Environment.GetEnvironmentVariable("DESK_SNIP_TEST_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        System.IO.Directory.CreateDirectory(directory);
        element.Measure(new Size(420, 900)); element.Arrange(new Rect(new Point(), element.DesiredSize)); element.UpdateLayout();
        var width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth)); var height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight));
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(element);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output = System.IO.File.Create(System.IO.Path.Combine(directory, name)); encoder.Save(output);
    }
    [Fact] public void WheelHintsShowZoomSizeAndOpacity() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image());
        try
        {
            pin.MouseAction("Zoom", 1, "TopLeft");
            Assert.True(pin.HintVisible); Assert.Contains("110%", pin.HintText); Assert.Contains("44 × 33", pin.HintText);
            pin.MouseAction("Opacity", -1);
            Assert.True(pin.HintVisible); Assert.Contains("95%", pin.HintText);
        }
        finally { pin.Close(); }
    });
    [Fact] public void WheelZoomStopsAtThirtyPixelShortSide() => ImagingTests.Sta(() =>
    {
        var pixels = new byte[100 * 50 * 4]; for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var image = BitmapSource.Create(100, 50, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 400); image.Freeze();
        var pin = new PinWindow(image);
        try
        {
            for (var i = 0; i < 20; i++) pin.MouseAction("Zoom", -1, "TopLeft");
            Assert.Equal(.6, pin.Presentation.Scale, 5);
            Assert.Equal(60, Math.Round(100 * pin.Presentation.Scale)); Assert.Equal(30, Math.Round(50 * pin.Presentation.Scale));
        }
        finally { pin.Close(); }
    });
    [Fact] public void CopyAndCloseFlattensInlineAnnotationsEvenWithMarkingToolActive() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image()); BitmapSource? copied = null; pin.CopyRequested = image => copied = image;
        try
        {
            pin.BeginInlineEdit(AnnotationKind.Rectangle);
            pin.InlineCanvas!.Document.Add(new Annotation(AnnotationKind.Rectangle, new[] { new PixelPoint(5, 5), new PixelPoint(20, 20) }, 0xffff0000, 3, appearance: new AnnotationAppearance(fill: true)));
            typeof(PinWindow).GetMethod("CopyAndClose", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(pin, null);
            Assert.NotNull(copied);
            var pixel = new byte[4]; copied!.CopyPixels(new Int32Rect(10, 10, 1, 1), pixel, 4, 0);
            Assert.True(pixel[2] > 200); Assert.True(pixel[0] < 80);
        }
        finally { pin.Close(); }
    });
    [Fact] public void PinInlineEditingExposesSameAnnotationListAsScreenshot() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image());
        try
        {
            pin.BeginInlineEdit(AnnotationKind.Rectangle);
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var list = (AnnotationListBar)typeof(PinWindow).GetField("inlineList", flags)!.GetValue(pin)!;
            Assert.NotNull(list);
            pin.InlineCanvas!.Document.Add(new Annotation(AnnotationKind.Rectangle, new[] { new PixelPoint(5, 5), new PixelPoint(20, 20) }, 0xffff0000, 3));
            pin.InlineCanvas.Refresh();
            Assert.Equal(System.Windows.Visibility.Visible, list.Visibility);
            Assert.Contains(Descendants(list).OfType<Button>(), button => AutomationProperties.GetName(button) == "1 · 矩形");
        }
        finally { pin.Close(); }
    });
    [Fact] public void PinReopensInheritedAnnotationsAndCancelDoesNotCommitChanges() => ImagingTests.Sta(() =>
    {
        var clean = Image(); var inherited = new AnnotationDocument(40, 30);
        inherited.Add(new Annotation(AnnotationKind.Rectangle, new[] { new PixelPoint(5, 5), new PixelPoint(20, 20) }, 0xffff0000, 3));
        var flat = AnnotationRenderer.Flatten(clean, inherited.Items);
        var pin = new PinWindow(flat, annotationBase: clean, annotations: inherited, settings: new AppSettings { PinShowShadow = false });
        try
        {
            pin.BeginInlineEdit(AnnotationKind.Ellipse); Assert.Single(pin.InlineCanvas!.Document.Items); Assert.NotSame(inherited, pin.InlineCanvas.Document);
            pin.InlineCanvas.Document.Remove(0); pin.InlineCanvas.Document.Add(new Annotation(AnnotationKind.Ellipse, new[] { new PixelPoint(4, 4), new PixelPoint(22, 18) }, 0xff00ff00, 3));
            pin.CommitInlineEdit(); Assert.Same(clean, pin.EditableBaseImage); Assert.Equal(AnnotationKind.Ellipse, pin.EditableDocument!.Items.Single().Kind); Assert.Single(inherited.Items);
            pin.BeginInlineEdit(); pin.InlineCanvas!.Document.Remove(0); pin.CancelInlineEdit(); Assert.Single(pin.EditableDocument.Items);
            pin.BeginInlineEdit(); Assert.Equal(AnnotationKind.Ellipse, pin.InlineCanvas!.Document.Items.Single().Kind); pin.CancelInlineEdit();
            pin.Replace(Image()); Assert.Null(pin.EditableDocument); Assert.Same(pin.Bitmap, pin.EditableBaseImage);
        }
        finally { pin.CloseForExit(); }
    });

    [Fact] public void HiddenPinKeepsInlineSessionAndExposesCaptureLikeActions() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image(), settings: new AppSettings { PinShowShadow = false });
        try
        {
            pin.Show(); pin.BeginInlineEdit(AnnotationKind.Rectangle); var canvas = pin.InlineCanvas!;
            canvas.Document.Add(new Annotation(AnnotationKind.Rectangle, new[] { new PixelPoint(5, 5), new PixelPoint(20, 20) }, 0xffff0000, 3));
            var popup = (System.Windows.Controls.Primitives.Popup)typeof(PinWindow).GetField("inlinePopup", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(pin)!;
            var actions = Descendants(popup.Child).OfType<FloatingToolbar>().Single(bar => bar.Name == "PinInlineActions");
            var names = Descendants(actions).OfType<Button>().Select(AutomationProperties.GetName).ToArray();
            Assert.Contains("文字识别", names); Assert.Contains("联网识别", names); Assert.Contains("保存", names); Assert.Contains("拖动钉图面板", names); Assert.Contains("复制当前标注图", names);
            pin.Hide(); Assert.True(pin.InlineEditing); Assert.Same(canvas, pin.InlineCanvas); Assert.Single(canvas.Document.Items);
            pin.Show(); Assert.True(pin.InlineEditing); Assert.Same(canvas, pin.InlineCanvas); pin.CommitInlineEdit(); Assert.Single(pin.EditableDocument!.Items);
        }
        finally { pin.CloseForExit(); }
    });

    [Fact] public void RightLongPressMovesPinAndHonorsMovementLock() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image(), settings: new AppSettings { PinLockMovement = true, PinShowShadow = false });
        try
        {
            var moves = new List<PixelPoint>(); pin.MoveRequested = (_, dx, dy) => moves.Add(new PixelPoint(dx, dy));
            pin.BeginRightDrag(new PixelPoint(100, 100), "Menu");
            Assert.False(pin.UpdateRightDrag(new PixelPoint(150, 150), 199)); Assert.Empty(moves);
            Assert.True(pin.UpdateRightDrag(new PixelPoint(130, 120), 250)); Assert.Equal(new PixelPoint(30, 20), Assert.Single(moves));
            pin.Presentation.Locked = true; pin.BeginRightDrag(new PixelPoint(130, 120), "Menu");
            Assert.True(pin.UpdateRightDrag(new PixelPoint(180, 170), 250)); Assert.Single(moves);
        }
        finally { pin.CloseForExit(); }
    });

    [Fact] public void PinContextMenuUsesIconsAndShortcutHintsAndSelectionGlowToggles() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image());
        try
        {
            var menu = pin.BuildContextMenu();
            var items = menu.Items.OfType<MenuItem>().ToArray();
            Assert.NotEmpty(items);
            Assert.All(items, item => Assert.NotNull(item.Icon));
            Assert.All(items, item => Assert.NotNull(item.Style));
            var copy = items.Single(item => Equals(item.Header, "复制图片")); Assert.Equal("Ctrl+C", copy.InputGestureText);
            var topmost = items.Single(item => Equals(item.Header, "窗口置顶")); Assert.True(topmost.IsCheckable); Assert.Equal("T", topmost.InputGestureText);
            var close = items.Single(item => Equals(item.Header, "关闭（可在控制台恢复）")); Assert.Equal("Esc", close.InputGestureText);
            Preview(menu, "pin-context-menu.png");
            Assert.Equal(Visibility.Collapsed, pin.SelectionGlow.Visibility);
            pin.RefreshAppearance();
            pin.Selected = true;
            Assert.True(pin.SelectionBorderVisible); Assert.Equal(Visibility.Visible, pin.SelectionGlow.Visibility);
            PreviewGlow(pin, "pin-selection-glow.png");
            pin.ToggleSelectionBorder(); Assert.False(pin.SelectionBorderVisible); Assert.Equal(Visibility.Collapsed, pin.SelectionGlow.Visibility);
            pin.ToggleSelectionBorder(); Assert.True(pin.SelectionBorderVisible); Assert.Equal(Visibility.Visible, pin.SelectionGlow.Visibility);
            pin.Selected = false; Assert.Equal(Visibility.Collapsed, pin.SelectionGlow.Visibility);
        }
        finally { pin.Close(); }
    });
    [Fact] public void LockedPinCannotBeResized()
    {
        var pin = new PinPresentation(); pin.Zoom(1); var scale = pin.Scale;
        pin.Locked = true; pin.Zoom(-1); pin.ResetScale(); Assert.Equal(scale, pin.Scale);
    }
    [Fact] public void ScaleAndOpacityAreBounded()
    {
        var pin = new PinPresentation(); for (var i = 0; i < 100; i++) { pin.Zoom(1); pin.Fade(-1); }
        Assert.Equal(8, pin.Scale); Assert.Equal(.1, pin.Opacity);
        for (var i = 0; i < 100; i++) { pin.Zoom(-1); pin.Fade(1); }
        Assert.Equal(.1, pin.Scale); Assert.Equal(1, pin.Opacity);
    }
    [Fact] public void ManualZoomStopsAtTenPercentOrRequestedPixelFloor()
    {
        var pin = new PinPresentation(); for (var i = 0; i < 30; i++) pin.Zoom(-1);
        Assert.Equal(.1, pin.Scale, 5); pin.Zoom(-1); Assert.Equal(.1, pin.Scale, 5);
        var small = new PinPresentation(); for (var i = 0; i < 30; i++) small.Zoom(-1, minimumScale: .3);
        Assert.Equal(.3, small.Scale, 5); small.Zoom(1); Assert.Equal(.4, small.Scale, 5);
    }
    [Fact] public void RecoveryAlwaysRestoresInteraction()
    {
        var pin = new PinPresentation { Locked = true, ClickThrough = true }; pin.Fade(-1); pin.RestoreInteraction();
        Assert.False(pin.Locked); Assert.False(pin.ClickThrough); Assert.Equal(1, pin.Opacity);
    }
    [Fact] public void MiddleClickRestoresOriginalThenPreviousView()
    {
        var pin = new PinPresentation(); pin.SetScale(.5); pin.SetOpacity(.35); pin.ToggleOriginal();
        Assert.Equal(1, pin.Scale); Assert.Equal(1, pin.Opacity); pin.ToggleOriginal();
        Assert.Equal(.5, pin.Scale); Assert.Equal(.35, pin.Opacity);
        pin.Locked = true; pin.ToggleOriginal(); Assert.Equal(.5, pin.Scale);
    }
    [Fact] public void FineZoomAndFadeUseIndependentSteps()
    {
        var pin = new PinPresentation(); pin.Zoom(1, true); Assert.Equal(1.01, pin.Scale, 5);
        pin.Fade(-1); Assert.Equal(.95, pin.Opacity);
    }
    [Fact] public void WheelZoomSnapsToStepTicksBeforeStepping()
    {
        var pin = new PinPresentation(); pin.SetScale(.8537);
        pin.Zoom(1); Assert.Equal(.9, pin.Scale, 5);
        pin.Zoom(-1); Assert.Equal(.8, pin.Scale, 5);
        pin.Zoom(1); Assert.Equal(.9, pin.Scale, 5);
        pin.Zoom(1); Assert.Equal(1, pin.Scale, 5);
        pin.Zoom(-1); Assert.Equal(.9, pin.Scale, 5);
    }
    [Fact] public void PinTabBarExpandsOnlyWhenGroupedAndShowsMergePreviewAndContextMenu() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image(), settings: new AppSettings { PinShowShadow = false });
        try
        {
            pin.RefreshAppearance();
            Assert.False(pin.TabBarVisible);
            Assert.False(pin.MergeBannerVisible);
            var soloHeight = pin.Height;
            pin.ShowMergePreview(1);
            Assert.True(pin.MergeBannerVisible);
            pin.ShowMergePreview(null);
            Assert.False(pin.MergeBannerVisible);

            var closedId = "";
            pin.CloseTabRequested = id => closedId = id;
            pin.TabGroupId = Guid.NewGuid().ToString("N");
            pin.MergeTargetsRequested = _ => new[] { (Guid.NewGuid().ToString("N"), "其它钉图") };
            pin.UpdateTabBar(new[]
            {
                new PinTabItem(pin.Id, "第一张", Image(), true),
                new PinTabItem(Guid.NewGuid().ToString("N"), "第二张", Image(), false)
            });
            Assert.True(pin.TabBarVisible);
            Assert.Equal(soloHeight + PinTabBar.BarHeight, pin.Height, 1);
            Assert.Equal(2, pin.TabBar.TabIds.Count);
            var closeSecond = Descendants(pin.TabBar).OfType<Button>().Single(b => AutomationProperties.GetName(b) == "关闭页签 第二张");
            closeSecond.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(pin.TabBar.TabIds[1], closedId);

            var menu = pin.BuildContextMenu();
            var tabSub = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "标签组"));
            var subHeaders = tabSub.Items.OfType<MenuItem>().Select(item => item.Header as string).ToArray();
            Assert.Contains("合并到其他钉图", subHeaders);
            Assert.Contains("下一个页签", subHeaders);
            Assert.Contains("从标签组移出", subHeaders);
            Assert.Contains("解散此标签组", subHeaders);
            Assert.Contains("关闭整组", subHeaders);

            pin.UpdateTabBar(Array.Empty<PinTabItem>());
            Assert.False(pin.TabBarVisible);
            Assert.Equal(soloHeight, pin.Height, 1);
        }
        finally { pin.CloseForExit(); }
    });
    [Fact] public void EscapeDetachesGroupedPinAndClosesUngroupedPin() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image(), settings: new AppSettings { PinShowShadow = false });
        try
        {
            pin.Show();
            pin.TabGroupId = Guid.NewGuid().ToString("N");
            var detachedId = "";
            pin.DetachTabRequested = id =>
            {
                detachedId = id;
                pin.TabGroupId = "";
                pin.UpdateTabBar(Array.Empty<PinTabItem>());
            };
            pin.UpdateTabBar(new[]
            {
                new PinTabItem(pin.Id, "图1", Image(), true),
                new PinTabItem(Guid.NewGuid().ToString("N"), "图2", Image(), false)
            });
            Assert.IsType<System.Windows.Media.LinearGradientBrush>(pin.TabBar.Background);
            var moved = (0, 0);
            pin.MoveRequested = (_, dx, dy) => moved = (dx, dy);
            pin.TabBar.WindowDragDelta?.Invoke(18, -12);
            Assert.Equal((18, -12), moved);

            // 分组状态下按 Esc 脱离分组，不关闭窗口。
            pin.CloseFromEscape();
            Assert.Equal(pin.Id, detachedId);
            Assert.True(pin.IsVisible);
            Assert.False(pin.TabBarVisible);

            // 未分组状态下按 Esc 正常退出关闭。
            pin.CloseFromEscape();
            Assert.False(pin.IsVisible);
        }
        finally { pin.CloseForExit(); }
    });
    [Fact] public void PinTabBarHidesDefaultResolutionLimitsCustomTitleAndShowsOverflowButtons() => ImagingTests.Sta(() =>
    {
        Assert.Equal("", PinTabBar.FormatDisplayTitle("图片 291 × 138"));
        Assert.Equal("", PinTabBar.FormatDisplayTitle("Image 640 x 480"));
        Assert.Equal("", PinTabBar.FormatDisplayTitle("钉图"));
        Assert.Equal("接口文档", PinTabBar.FormatDisplayTitle("接口文档"));
        Assert.Equal("超长自定义名…", PinTabBar.FormatDisplayTitle("超长自定义名称测试"));

        var bar = new PinTabBar { Width = 180 };
        var items = new[]
        {
            new PinTabItem("1", "图片 291 × 138", Image(), true),
            new PinTabItem("2", "超长自定义名称测试", Image(), false),
            new PinTabItem("3", "配色方案", Image(), false),
            new PinTabItem("4", "设计稿对比", Image(), false),
            new PinTabItem("5", "接口说明", Image(), false)
        };
        bar.SetTabs(items);
        var texts = Descendants(bar).OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.DoesNotContain(texts, t => t.Contains("291"));
        Assert.Contains("超长自定义名…", texts);

        bar.Measure(new Size(180, PinTabBar.BarHeight));
        bar.Arrange(new Rect(0, 0, 180, PinTabBar.BarHeight));
        bar.UpdateLayout();
        bar.UpdateOverflowIndicators();
        bar.Measure(new Size(180, PinTabBar.BarHeight));
        bar.Arrange(new Rect(0, 0, 180, PinTabBar.BarHeight));
        bar.UpdateLayout();
        bar.UpdateOverflowIndicators();
        Assert.False(bar.LeftOverflowVisible);
        Assert.True(bar.RightOverflowVisible);

        var rightBtn = Descendants(bar).OfType<Button>().Single(b => Equals(b.Content, "›"));
        rightBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        bar.UpdateLayout();
        bar.UpdateOverflowIndicators();
        Assert.True(bar.LeftOverflowVisible);
    });
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var item in LogicalTreeHelper.GetChildren(root))
            if (item is DependencyObject child) { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
}
