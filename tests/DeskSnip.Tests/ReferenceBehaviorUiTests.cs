using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using DeskSnip.App;
using DeskSnip.App.Imaging;
using DeskSnip.App.Recognition;
using DeskSnip.App.Windows;
using DeskSnip.Core;
using Xunit;

namespace DeskSnip.Tests;

public class ReferenceBehaviorUiTests
{
    private static void Preview(FrameworkElement element, int width, int height, string name)
    {
        var directory = Environment.GetEnvironmentVariable("DESK_SNIP_TEST_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout();
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(element);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(Path.Combine(directory, name)); encoder.Save(output);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { foreach (var item in LogicalTreeHelper.GetChildren(root)) if (item is DependencyObject child) { yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static BitmapSource Image(int width = 180, int height = 120)
    { var data = new byte[width * height * 4]; for (var i = 0; i < data.Length; i += 4) { data[i] = 31; data[i + 1] = 63; data[i + 2] = 127; data[i + 3] = 255; } var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, data, width * 4); image.Freeze(); return image; }
    [Fact] public void LongCaptureAndPlaybackReviewUseInPlaceBorderlessWindows() => ImagingTests.Sta(() =>
    {
        var bar = new LongScreenshotBar(new PixelRect(100, 100, 200, 200), new AppSettings(), (_, _) => { }, () => { });
        Assert.Equal(WindowStyle.None, bar.WindowStyle); Assert.True(bar.Topmost); Assert.False(bar.ShowInTaskbar); Assert.Equal(300, bar.Width); Assert.Equal(SizeToContent.Height, bar.SizeToContent);
        Assert.True(((Size)typeof(LongScreenshotBar).GetField("panelSize", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bar)!).Height > 400);
        Assert.Equal(0, typeof(LongScreenshotBar).GetField("direction", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bar));
        Assert.Empty(Descendants(bar).OfType<ScrollViewer>());
        Assert.Equal(Stretch.Uniform, Descendants(bar).OfType<Image>().Single().Stretch);
        Assert.Contains(Descendants(bar).OfType<Button>(), button => AutomationProperties.GetName(button) == "退出截图");
        Assert.DoesNotContain(Descendants(bar).OfType<Button>(), button => AutomationProperties.GetName(button) == "返回普通截图");
        Assert.Equal(HorizontalAlignment.Center, Descendants(bar).OfType<FloatingToolbar>().Single().HorizontalAlignment);
        var menu = Descendants(bar).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "更多长截图操作").ContextMenu!;
        var firstItem = menu.Items.OfType<MenuItem>().First(); var submenu = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "方向与拼接"));
        Assert.Equal(firstItem.Padding, submenu.Padding); Assert.Equal(HorizontalAlignment.Left, firstItem.HorizontalContentAlignment); Assert.Equal(firstItem.HorizontalContentAlignment, submenu.HorizontalContentAlignment);
        bar.Close();
        var transitioning = new LongScreenshotBar(new PixelRect(100, 100, 200, 200), new AppSettings(), (_, _) => { }, () => { }, () => { });
        Assert.Contains(Descendants(transitioning).OfType<Button>(), button => AutomationProperties.GetName(button) == "返回普通截图");
        var back = Descendants(transitioning).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "返回普通截图");
        Assert.Equal(ToolGlyph.Back, ((ToolIcon)back.Content).Glyph);
        transitioning.Close();
        var overlay = new PlaybackWindow("missing.mp4", "MP4", inlineRegion: new PixelRect(100, 100, 200, 200));
        Assert.Equal(WindowStyle.None, overlay.WindowStyle); Assert.False(overlay.Topmost); Assert.True(overlay.ShowInTaskbar); Assert.Equal(WindowStartupLocation.Manual, overlay.WindowStartupLocation);
        Assert.Equal(204, overlay.Width); Assert.True(overlay.Height >= 204); Assert.Equal(0, overlay.MinWidth); Assert.Equal(0, overlay.MinHeight);
        var outer = Assert.IsType<StackPanel>(overlay.Content); var frame = Assert.IsType<Border>(outer.Children[0]);
        Assert.Same(FloatingTools.Blue, frame.BorderBrush); Assert.Equal(new Thickness(2), frame.BorderThickness); Assert.Equal(204, frame.Width); Assert.Equal(204, frame.Height);
        var normal = new PlaybackWindow("missing.mp4", "MP4");
        Assert.NotEqual(WindowStyle.None, normal.WindowStyle); Assert.False(normal.Topmost);
    });

    [Fact] public void LongScreenshotPanelGrowsAndStaysInsideWorkArea() => ImagingTests.Sta(() =>
    {
        var work = SystemParameters.WorkArea;
        var region = new PixelRect((int)work.Left + 80, (int)work.Bottom - 260, 200, 200);
        var bar = new LongScreenshotBar(region, new AppSettings { ToolbarIconSize = "Large" }, (_, _) => { }, () => { }, () => { });
        bar.Show();
        var status = (TextBlock)typeof(LongScreenshotBar).GetField("status", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bar)!;
        status.Text = "已尝试 199 次 · 连续画面之间缺少可靠重叠，请滚回最后成功位置后继续。· 12 帧待连接";
        bar.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
        Assert.True(bar.ActualHeight >= ((FrameworkElement)bar.Content).DesiredSize.Height - 1, $"window={bar.ActualHeight}, content={((FrameworkElement)bar.Content).DesiredSize.Height}");
        Assert.True(Native.GetWindowRect(new WindowInteropHelper(bar).Handle, out var rect));
        Assert.True(rect.Bottom <= work.Bottom * VisualTreeHelper.GetDpi(bar).DpiScaleY + 1, $"panel bottom={rect.Bottom}, work bottom={work.Bottom}");
        bar.Close();
    });

    [Fact] public void LongScreenshotReturnAndCloseHaveSeparateActions() => ImagingTests.Sta(() =>
    {
        var returned = 0; var cancelled = 0;
        var bar = new LongScreenshotBar(new PixelRect(100, 100, 200, 200), new AppSettings(), (_, _) => { }, () => cancelled++, () => returned++);
        bar.Show();
        Descendants(bar).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "返回普通截图").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, returned); Assert.Equal(0, cancelled); Assert.False(bar.IsVisible);
        bar = new LongScreenshotBar(new PixelRect(100, 100, 200, 200), new AppSettings(), (_, _) => { }, () => cancelled++, () => returned++);
        bar.Show();
        Descendants(bar).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "退出截图").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, returned); Assert.Equal(1, cancelled); Assert.False(bar.IsVisible);
    });

    [Fact] public void InlinePlaybackEditorUsesCompactToolbarAndSaveFormat() => ImagingTests.Sta(() =>
    {
        var overlay = new PlaybackWindow("missing.mp4", "MP4", inlineRegion: new PixelRect(100, 100, 400, 300));
        var root = (Panel)overlay.Content;
        var buttons = Descendants(root).OfType<Button>().ToArray();
        Assert.Contains(buttons, button => AutomationProperties.GetName(button) == "播放");
        Assert.Contains(buttons, button => AutomationProperties.GetName(button) == "保存录屏");
        Assert.Contains(buttons, button => AutomationProperties.GetName(button) == "剪辑与导出选项");
        Assert.Contains(buttons, button => AutomationProperties.GetName(button) == "复制录制文件");
        var format = Descendants(root).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "保存格式");
        Assert.Equal(new[] { "MP4", "GIF", "WebP" }, format.ContextMenu!.Items.OfType<MenuItem>().Select(item => item.Header as string).ToArray());
        var speed = Descendants(root).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "播放倍速");
        Assert.Contains(speed.ContextMenu!.Items.OfType<MenuItem>(), item => Equals(item.Header, "1.0X"));
        Assert.Contains(Descendants(root).OfType<Button>(), button => AutomationProperties.GetName(button) == "窗口置顶");
        Assert.Single(Descendants(root).OfType<Slider>());
        Assert.False(overlay.Topmost);
        typeof(PlaybackWindow).GetMethod("ToggleTopmost", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null);
        Assert.True(overlay.Topmost);
        Preview((FrameworkElement)overlay.Content, 820, 560, "playback-inline.png");
    });

    [Fact] public void PendingPlaybackDefaultsToOriginalSaveFormat() => ImagingTests.Sta(() =>
    {
        var overlay = new PlaybackWindow("missing.mp4", "MP4", inlineRegion: new PixelRect(100, 100, 400, 300),
            pending: true, defaultSaveFormat: "GIF", sourceRequiresExport: true);
        var root = (Panel)overlay.Content;
        var format = Descendants(root).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "保存格式");
        Assert.Equal("GIF", Descendants(format).OfType<TextBlock>().First().Text);
    });

    [Fact] public void PendingPlaybackReplacesReplayWithManualRestart() => RecognitionServiceUiTests.StaAsync(async () =>
    {
        var restarted = 0;
        var overlay = new PlaybackWindow(Path.Combine(Path.GetTempPath(), "missing.mp4"), "MP4", inlineRegion: new PixelRect(100, 100, 400, 300),
            pending: true, restartRecording: () => restarted++);
        var root = (Panel)overlay.Content;
        Assert.DoesNotContain(Descendants(root).OfType<Button>(), button => AutomationProperties.GetName(button) == "从头播放");
        var restart = Descendants(root).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "重新录制");
        restart.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await overlay.CloseSafelyAsync();
        Assert.Equal(1, restarted);
        Assert.False(overlay.IsVisible);
    });

    [Fact] public void InlinePlaybackKeepsFirstFrameUntilPlaybackOrSeek() => ImagingTests.Sta(() =>
    {
        var overlay = new PlaybackWindow("missing.mp4", "MP4", inlineRegion: new PixelRect(100, 100, 400, 300));
        var frame = (Image)typeof(PlaybackWindow).GetField("firstFrame", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
        frame.Source = Image(); frame.Visibility = Visibility.Visible;
        typeof(PlaybackWindow).GetMethod("PrepareFirstFrame", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null);
        Assert.Equal(Visibility.Visible, frame.Visibility);
        Assert.NotNull(frame.Source);
        var seek = Descendants((Panel)overlay.Content).OfType<Slider>().Single();
        seek.Maximum = 10; seek.Measure(new Size(400, 18)); seek.Arrange(new Rect(0, 0, 400, 18));
        typeof(PlaybackWindow).GetMethod("UpdateSeek", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, new object[] { seek.ActualWidth / 2 });
        Assert.Equal(Visibility.Collapsed, frame.Visibility);
        Assert.Equal(5d, seek.Value, 3);
    });

    [Fact] public void InlinePlaybackDefersEarlyPlayUntilSourceIsReady() => ImagingTests.Sta(() =>
    {
        var overlay = new PlaybackWindow(Path.Combine(Path.GetTempPath(), "missing.mp4"), "MP4", inlineRegion: new PixelRect(100, 100, 400, 300));
        var frame = (Image)typeof(PlaybackWindow).GetField("firstFrame", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
        var player = (MediaElement)typeof(PlaybackWindow).GetField("player", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
        frame.Source = Image(); frame.Visibility = Visibility.Visible;
        typeof(PlaybackWindow).GetMethod("Toggle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null);
        Assert.True((bool)typeof(PlaybackWindow).GetField("playing", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!);
        Assert.Equal(Visibility.Visible, frame.Visibility);
        player.Source = new Uri(Path.Combine(Path.GetTempPath(), "missing.mp4"));
        typeof(PlaybackWindow).GetMethod("FinishPlaybackLoad", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null);
        Assert.Equal(Visibility.Collapsed, frame.Visibility);
        Assert.Contains(Descendants((Panel)overlay.Content).OfType<Button>(), button => AutomationProperties.GetName(button) == "暂停");
    });

    [Fact] public void InlineSeekStartsDraggingImmediatelyAndRestoresOnlyPreviousPlayback() => ImagingTests.Sta(() =>
    {
        var overlay = new PlaybackWindow("missing.mp4", "MP4", inlineRegion: new PixelRect(100, 100, 400, 300));
        var seek = Descendants((Panel)overlay.Content).OfType<Slider>().Single();
        seek.Maximum = 10; seek.Measure(new Size(400, 18)); seek.Arrange(new Rect(0, 0, 400, 18));
        var playing = typeof(PlaybackWindow).GetField("playing", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dragging = typeof(PlaybackWindow).GetField("seekDragging", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var resume = typeof(PlaybackWindow).GetField("resumeAfterSeek", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var begin = typeof(PlaybackWindow).GetMethod("BeginSeek", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var update = typeof(PlaybackWindow).GetMethod("UpdateSeek", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var end = typeof(PlaybackWindow).GetMethod("EndSeek", BindingFlags.Instance | BindingFlags.NonPublic)!;
        playing.SetValue(overlay, true);
        begin.Invoke(overlay, new object[] { seek.ActualWidth / 2 });
        Assert.True((bool)dragging.GetValue(overlay)!); Assert.True((bool)resume.GetValue(overlay)!); Assert.False((bool)playing.GetValue(overlay)!);
        Assert.Equal(5d, seek.Value, 3);
        update.Invoke(overlay, new object[] { seek.ActualWidth * .75 });
        Assert.Equal(7.5d, seek.Value, 3);
        end.Invoke(overlay, null);
        Assert.False((bool)dragging.GetValue(overlay)!); Assert.True((bool)playing.GetValue(overlay)!);
        typeof(PlaybackWindow).GetMethod("Toggle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null);
        begin.Invoke(overlay, new object[] { seek.ActualWidth * .25 });
        Assert.False((bool)resume.GetValue(overlay)!); Assert.Equal(2.5d, seek.Value, 3);
        end.Invoke(overlay, null);
        Assert.False((bool)playing.GetValue(overlay)!);
    });

    [Fact] public void PlaybackCopyShowsTransferProgressAndDisablesCopy() => ImagingTests.Sta(() =>
    {
        var overlay = new PlaybackWindow("missing.mp4", "MP4", inlineRegion: new PixelRect(100, 100, 400, 300));
        var root = (Panel)overlay.Content;
        var copy = Descendants(root).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "复制录制文件");
        var bar = Descendants(root).OfType<ProgressBar>().Single();
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        var begin = typeof(PlaybackWindow).GetMethod("BeginTransfer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var report = typeof(PlaybackWindow).GetMethod("ReportTransfer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var end = typeof(PlaybackWindow).GetMethod("EndTransfer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        try
        {
            begin.Invoke(overlay, new object[] { "正在准备复制…", true, 0d });
            Assert.Equal(Visibility.Visible, bar.Visibility);
            Assert.True(bar.IsIndeterminate);
            Assert.False(copy.IsEnabled);
            report.Invoke(overlay, new object[] { 42d, "正在复制 {0:0}%…" });
            Assert.False(bar.IsIndeterminate);
            Assert.Equal(42d, bar.Value, 3);
            Assert.False(copy.IsEnabled);
            Preview((FrameworkElement)overlay.Content, 820, 560, "playback-copy-progress.png");
        }
        finally { end.Invoke(overlay, null); }
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        Assert.True(copy.IsEnabled);
    });

    [Fact] public void PlaybackCopyStreamCopiesFileAndReportsProgress() => ImagingTests.Sta(() =>
    {
        var source = Path.Combine(Path.GetTempPath(), "DeskSnip-copy-" + Guid.NewGuid().ToString("N") + ".bin");
        var destination = source + ".copy";
        try
        {
            File.WriteAllBytes(source, new byte[3 * 1024 * 1024 + 17]);
            var progress = new CollectProgress();
            var method = typeof(PlaybackWindow).GetMethod("CopyFileWithProgressAsync", BindingFlags.Static | BindingFlags.NonPublic)!;
            var task = (Task)method.Invoke(null, new object[] { source, destination, CancellationToken.None, progress })!;
            task.GetAwaiter().GetResult();
            Assert.Equal(new FileInfo(source).Length, new FileInfo(destination).Length);
            Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(destination));
            lock (progress.Values) Assert.Contains(progress.Values, value => value >= 100);
        }
        finally
        {
            if (File.Exists(source)) File.Delete(source);
            if (File.Exists(destination)) File.Delete(destination);
        }
    });

    [Fact] public void InlinePlaybackAutoPlaysOnLoadAndSkipsReencodeWhenUnedited() => ImagingTests.Sta(() =>
    {
        var info = new DeskSnip.App.Recording.MediaInfo { Width = 400, Height = 300, Duration = 2.5, Fps = 30 };
        var settings = new AppSettings { VideoQuality = 90, VideoEncoder = VideoEncoder.Auto };
        var first = Image(400, 300);
        var overlay = new PlaybackWindow(Path.Combine(Path.GetTempPath(), "missing.mp4"), "MP4", inlineRegion: new PixelRect(100, 100, 400, 300),
            pending: true, defaultSaveFormat: "MP4", sourceRequiresExport: true, settings: settings,
            initialInfo: info, initialFirstFrame: first, sourceFps: 30);
        var frame = (Image)typeof(PlaybackWindow).GetField("firstFrame", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
        var player = (MediaElement)typeof(PlaybackWindow).GetField("player", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
        Assert.Same(first, frame.Source);
        Assert.Equal(Visibility.Visible, frame.Visibility);
        var canDirect = (bool)typeof(PlaybackWindow).GetMethod("CanDirectCopySource", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, new object[] { "MP4" })!;
        Assert.True(canDirect);
        player.Source = new Uri(Path.Combine(Path.GetTempPath(), "missing.mp4"));
        typeof(PlaybackWindow).GetMethod("FinishPlaybackLoad", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(overlay, null);
        Assert.True((bool)typeof(PlaybackWindow).GetField("playing", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!);
        Assert.Equal(Visibility.Collapsed, frame.Visibility);
        Assert.Contains(Descendants((Panel)overlay.Content).OfType<Button>(), button => AutomationProperties.GetName(button) == "暂停");
    });

    [Fact] public void NativeFileDropClipboardRoundTripsUnicodePaths() => ImagingTests.Sta(() =>
    {
        var sample = Path.Combine(Path.GetTempPath(), "DeskSnip 测试 录屏.mp4");
        ClipboardRetry.SetFileDropList(new System.Collections.Specialized.StringCollection { sample });
        var drop = Clipboard.GetFileDropList();
        Assert.NotNull(drop);
        Assert.Single(drop);
        Assert.Equal(sample, drop[0]);
    });

    private sealed class CollectProgress : IProgress<double>
    {
        internal readonly List<double> Values = new List<double>();
        public void Report(double value) { lock (Values) Values.Add(value); }
    }

    [Fact] public void PinCopyCloseAndEscapeBypassCloseConfirmation() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image(), settings: new AppSettings { PinShowShadow = false, PinConfirmKeyClose = true, PinConfirmMouseClose = true });
        var copied = false; var closed = false; pin.Closed += (_, _) => closed = true; pin.CopyRequested = _ => copied = true;
        typeof(PinWindow).GetMethod("CopyAndClose", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pin, null);
        Assert.True(copied); Assert.True(closed);
        var escapePin = new PinWindow(Image(), settings: new AppSettings { PinShowShadow = false, PinConfirmKeyClose = true });
        try { typeof(PinWindow).GetMethod("CloseFromEscape", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(escapePin, null); }
        finally { escapePin.Close(); }
    });

    [Fact] public void PinInlineEditingCommitsAnnotationsAndRemembersTool() => ImagingTests.Sta(() =>
    {
        BitmapSource? persisted = null; AnnotationKind? remembered = null;
        var pin = new PinWindow(Image(), persist: value => persisted = value, settings: new AppSettings { PinShowShadow = false });
        try
        {
            pin.RememberToolRequested = kind => remembered = kind;
            pin.BeginInlineEdit(AnnotationKind.Rectangle);
            Assert.True(pin.InlineEditing); Assert.NotNull(pin.InlineCanvas);
            pin.InlineCanvas!.Document.Add(new Annotation(AnnotationKind.Rectangle, new[] { new PixelPoint(20, 20), new PixelPoint(80, 60) }, 0xff0000ff, 3, appearance: new AnnotationAppearance(fill: true)));
            pin.CommitInlineEdit();
            Assert.False(pin.InlineEditing); Assert.Same(persisted, pin.Bitmap); Assert.Equal(AnnotationKind.Rectangle, remembered);
            var pixel = new byte[4]; pin.Bitmap.CopyPixels(new Int32Rect(50, 40, 1, 1), pixel, 4, 0);
            Assert.True(pixel[0] > 200); Assert.True(pixel[2] < 80);
        }
        finally { pin.Close(); }
    });

    [Fact] public void CapturePreferencesChangeControlsAndFrozenCursorSource() => ImagingTests.Sta(() =>
    {
        var clean = Image(800, 600); var cursor = Image(800, 600); var settings = new AppSettings { ScreenshotUiDetection = "None", ScreenshotShowInfoBar = false, ScreenshotShowMagnifier = false, GuideMagnifier = false, ScreenshotGuideVisibility = "Never", ScreenshotShowShortcuts = false, SelectionBorderFollowsTheme = false, SelectionBorderColor = "#F08020", SelectionBorderWidth = 4, SelectionAnchorDisplay = "Four", ScreenshotSecondaryButtons = false, ToolbarIconSize = "Large", ScreenshotCursorVisible = true };
        var window = new CaptureWindow(clean, new PixelRect(-800, 0, 800, 600), false, settings: settings, desktopWithCursor: cursor); var root = (Grid)window.Content;
        root.Measure(new Size(800, 600)); root.Arrange(new Rect(0, 0, 800, 600)); window.SetSelection(new PixelRect(-700, 100, 400, 200)); root.UpdateLayout();
        Assert.Same(cursor, window.SelectedDesktop); Assert.Equal(Visibility.Collapsed, Descendants(root).OfType<SelectionInfoBar>().Single().Visibility); Assert.Equal(Visibility.Collapsed, Descendants(root).OfType<PixelMagnifier>().Single().Visibility);
        Assert.Equal(4, Descendants(root).OfType<System.Windows.Shapes.Ellipse>().Count(handle => handle.Visibility == Visibility.Visible && handle.Width == 7 && handle.Height == 7));
        var outline = Descendants(root).OfType<System.Windows.Shapes.Rectangle>().Single(); Assert.Equal(4, outline.StrokeThickness); Assert.Equal(Color.FromRgb(240, 128, 32), ((SolidColorBrush)outline.Stroke).Color);
        var bar = Descendants(root).OfType<FloatingToolbar>().Single(toolbar => toolbar.Name == "CaptureActions"); Assert.DoesNotContain(bar.Items.Children.OfType<Button>(), button => AutomationProperties.GetName(button) == "联网识别"); Assert.Equal(38, bar.Items.Children.OfType<Button>().Last().Height);
        Assert.Equal(CaptureAction.QuickSave, CaptureWindow.MouseCaptureAction("QuickSave")); Assert.Null(CaptureWindow.MouseCaptureAction("None")); window.Close();
    });
    [Fact] public void PinMouseActionsConsumeStepsLocksAndOriginalOutput() => ImagingTests.Sta(() =>
    {
        var original = Image(); var settings = new AppSettings { PinZoomStep = 35, PinOpacityStep = 17, PinLockMovement = false, PinDefaultOpacity = 85, PinOutputImage = "Original", PinShowShadow = false };
        var pin = new PinWindow(original, settings: settings); pin.MouseAction("Zoom", 1); Assert.Equal(1.05, pin.Presentation.Scale, 8); pin.MouseAction("Opacity", -1); Assert.Equal(.68, pin.Presentation.Opacity, 8);
        pin.Presentation.Locked = true; Assert.True(pin.CanMove); pin.MouseAction("Zoom", 1); Assert.Equal(1.4, pin.Presentation.Scale, 8); Assert.True(pin.Presentation.Locked);
        pin.Replace(Image(100, 60)); Assert.Same(original, pin.OutputBitmap); var copied = (BitmapSource?)null; pin.CopyRequested = image => copied = image; pin.MouseAction("Copy", 1); Assert.Same(original, copied); pin.CloseForExit();
    });
    [Fact] public void ClickThroughToolbarFollowsVisibilityAndCannotBeRecreatedAfterPinCloses() => ImagingTests.Sta(() =>
    {
        var pin = new PinWindow(Image(), settings: new AppSettings { PinShowShadow = false, PinClickThroughToolbar = true });
        var field = typeof(PinWindow).GetField("rescueToolbar", BindingFlags.Instance | BindingFlags.NonPublic)!;
        try
        {
            pin.Show(); pin.Presentation.ClickThrough = true; pin.RefreshAppearance(); pin.UpdateLayout();
            var toolbar = (Window)field.GetValue(pin)!; Assert.True(toolbar.IsVisible);
            pin.Hide(); Assert.False(toolbar.IsVisible); pin.Show(); Assert.True(toolbar.IsVisible);
            var cancel = true; pin.Closing += (_, e) => e.Cancel = cancel; pin.CloseForExit(); Assert.True(pin.IsVisible); Assert.True(toolbar.IsVisible);
            cancel = false; pin.CloseForExit(); Assert.False(toolbar.IsVisible); Assert.Null(field.GetValue(pin));
            pin.RefreshAppearance(); Assert.Null(field.GetValue(pin));
        }
        finally { pin.CloseForExit(); }
    });
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PinClosingHonorsSeparateMouseAndKeyLockRestrictions(bool keyboard) => ImagingTests.Sta(() =>
    {
        var settings = new AppSettings { PinConfirmKeyClose = false, PinConfirmMouseClose = false, PinLockMouseClose = keyboard, PinLockKeyClose = !keyboard, PinShowShadow = false };
        var pin = new PinWindow(Image(), settings: settings); var closed = false; pin.Closed += (_, _) => closed = true;
        try
        {
            pin.Show(); pin.Presentation.Locked = true;
            var close = typeof(PinWindow).GetMethod("RequestCloseFromInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
            close.Invoke(pin, new object[] { !keyboard }); Assert.False(closed);
            close.Invoke(pin, new object[] { keyboard }); Assert.True(closed);
        }
        finally { pin.CloseForExit(); }
    });
    [Theory]
    [InlineData(".jpg", "/app1/ifd/{ushort=305}")]
    [InlineData(".tiff", "/ifd/{ushort=305}")]
    public void ExifOptionWritesOnlyProductAndTimeMetadata(string extension, string query) => ImagingTests.Sta(() =>
    {
        var root = Path.Combine(Path.GetTempPath(), "DeskSnip-exif-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "sample" + extension); ImageFiles.Save(Image(), path, 0, true);
            using (var stream = File.OpenRead(path)) { var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); var metadata = (BitmapMetadata)frame.Metadata; Assert.Equal("DeskSnip", metadata.GetQuery(query)); Assert.Null(metadata.CameraManufacturer); Assert.Null(metadata.CameraModel); }
        }
        finally { Directory.Delete(root, true); }
    });
    [Fact] public void ProxyModeChangesHttpHandlerWithoutMakingNetworkRequests()
    {
        using (var none = ServiceClient.CreateHandler(new AppSettings { NetworkProxyMode = "None" })) Assert.False(none.UseProxy);
        using (var system = ServiceClient.CreateHandler(new AppSettings())) { Assert.True(system.UseProxy); Assert.Null(system.Proxy); }
        using (var custom = ServiceClient.CreateHandler(new AppSettings { NetworkProxyMode = "Http", NetworkProxyHost = "proxy.example.com", NetworkProxyPort = 3128 })) Assert.Equal(new Uri("http://proxy.example.com:3128"), custom.Proxy.GetProxy(new Uri("https://example.com")));
    }
    [Fact] public void ImageCommandReachesExistingInstanceChannelAndStopsCleanly()
    {
        var identity = "test-" + Guid.NewGuid().ToString("N"); string? received = null; using (var signal = new ManualResetEvent(false))
        using (var channel = new PinFileChannel(identity, path => { received = path; signal.Set(); }))
        { PinFileChannel.Send(identity, "example-image.png"); Assert.True(signal.WaitOne(3000)); Assert.Equal("example-image.png", received); }
    }
    [Fact] public void ImageChannelRejectsMalformedFramesAndAcceptsRepeatedCommandsWhileOldClientIsOpen()
    {
        var identity = "test-" + Guid.NewGuid().ToString("N"); string? received = null;
        using (var signal = new AutoResetEvent(false))
        using (var channel = new PinFileChannel(identity, path => { received = path; signal.Set(); }))
        {
            foreach (var invalid in new[] { 0, 32769 })
            using (var client = new NamedPipeClientStream(".", "DeskSnip.PinFile." + identity, PipeDirection.Out))
            { client.Connect(3000); using (var writer = new BinaryWriter(client, Encoding.UTF8, true)) { writer.Write(invalid); writer.Flush(); } }
            using (var oldClient = new NamedPipeClientStream(".", "DeskSnip.PinFile." + identity, PipeDirection.Out))
            {
                oldClient.Connect(3000); var bytes = Encoding.UTF8.GetBytes("旧连接.png"); using (var writer = new BinaryWriter(oldClient, Encoding.UTF8, true)) { writer.Write(bytes.Length); writer.Write(bytes); writer.Flush(); }
                Assert.True(signal.WaitOne(3000)); Assert.Equal("旧连接.png", received);
                for (var i = 0; i < 12; i++) { PinFileChannel.Send(identity, "参考图-" + i + ".png"); Assert.True(signal.WaitOne(3000)); Assert.Equal("参考图-" + i + ".png", received); }
            }
            Assert.Throws<ArgumentException>(() => PinFileChannel.Send(identity, ""));
        }
    }
    [Fact] public async Task ImageChannelTimesOutIncompleteInputAndStillHandlesNextCommand()
    {
        var identity = "test-" + Guid.NewGuid().ToString("N");
        using (var signal = new ManualResetEvent(false))
        using (var channel = new PinFileChannel(identity, _ => signal.Set()))
        using (var client = new NamedPipeClientStream(".", "DeskSnip.PinFile." + identity, PipeDirection.Out))
        {
            client.Connect(3000); using (var writer = new BinaryWriter(client, Encoding.UTF8, true)) { writer.Write(8); writer.Write((byte)1); writer.Flush(); }
            await Task.Delay(3400); Assert.False(signal.WaitOne(0)); PinFileChannel.Send(identity, "next.png"); Assert.True(signal.WaitOne(3000));
        }
    }
}
