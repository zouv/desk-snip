using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DeskSnip.Core;

namespace DeskSnip.App;

/// <summary>完整的标记工具区：选择 + 各工具组，主工具栏右侧统一使用；点击后由宿主决定进入就地标注或切换工具。</summary>
internal sealed class AnnotationToolStrip
{
    private readonly AppSettings settings;
    private readonly Action<AnnotationKind?> select;
    private readonly List<(Button Button, AnnotationKind?[] Kinds)> buttons = new List<(Button, AnnotationKind?[])>();
    private AnnotationCanvas? canvas;
    internal AnnotationToolStrip(AppSettings settings, Action<AnnotationKind?> select)
    {
        this.settings = settings; this.select = select;
    }
    internal void BuildInto(Panel items)
    {
        var selectButton = FloatingTools.Button(ToolGlyph.Select, L.Get("选择"), () => Choose(null));
        selectButton.Tag = (Action)(() => Choose(null));
        items.Children.Add(selectButton); buttons.Add((selectButton, new AnnotationKind?[] { null }));
        foreach (var group in (settings.MarkToolbarTools ?? "").Split(',').Where(g => AnnotationPreferenceRules.ToolbarGroups.Contains(g))) AddGroup(items, group);
        UpdateSelection();
    }
    internal void Attach(AnnotationCanvas? value)
    {
        if (canvas != null) canvas.ToolChanged -= UpdateSelection;
        canvas = value;
        if (canvas != null) canvas.ToolChanged += UpdateSelection;
        UpdateSelection();
    }
    internal void UpdateSelection()
    {
        var kind = canvas?.Kind;
        foreach (var pair in buttons) FloatingTools.SetSelected(pair.Button, pair.Kinds.Contains(kind));
    }
    private void Choose(AnnotationKind? kind) => select(kind);
    private void AddGroup(Panel items, string group)
    {
        var kinds = AnnotationPreferenceRules.GroupTools(group);
        var (glyph, name) = GroupStyle(group);
        if (kinds.Length == 1)
        {
            var kind = kinds[0];
            var button = FloatingTools.Button(glyph, name, () => Choose(kind));
            button.Tag = (Action)(() => Choose(kind));
            items.Children.Add(button); buttons.Add((button, new AnnotationKind?[] { kind }));
            return;
        }
        var menu = FloatingTools.Menu(); Button split = null!;
        void UpdateGroupLabel()
        {
            var label = AnnotationToolDefaults.Label(name, AnnotationToolDefaults.Get(group, kinds[0]));
            AutomationProperties.SetName(split, label); split.ToolTip = label;
        }
        foreach (var kind in kinds)
        {
            var tool = kind;
            var item = FloatingTools.Item(EditorWindow.ToolNames[(int)tool], () => { AnnotationToolDefaults.Set(group, tool); Choose(tool); UpdateGroupLabel(); });
            item.Tag = tool; menu.Items.Add(item);
        }
        menu.Opened += (_, _) => { for (var index = 0; index < kinds.Length; index++) ((MenuItem)menu.Items[index]).IsChecked = canvas?.Kind == kinds[index]; };
        split = FloatingTools.SplitMenuButton(glyph, name, () => Choose(AnnotationToolDefaults.Get(group, kinds[0])), menu);
        items.Children.Add(split); buttons.Add((split, kinds.Select(kind => (AnnotationKind?)kind).ToArray()));
        UpdateGroupLabel();
    }
    private static (ToolGlyph Glyph, string Name) GroupStyle(string group) => group switch
    {
        "Rectangle" => (ToolGlyph.Rectangle, L.Get("形状工具")),
        "Arrow" => (ToolGlyph.Arrow, L.Get("箭头与线条")),
        "Pen" => (ToolGlyph.Brush, L.Get("画笔与高亮")),
        "Text" => (ToolGlyph.Text, L.Get("文字与水印")),
        "Number" => (ToolGlyph.Number, L.Get("序号")),
        "Mosaic" => (ToolGlyph.Mosaic, L.Get("马赛克与模糊")),
        "Cover" => (ToolGlyph.Cover, L.Get("遮挡工具")),
        "Eraser" => (ToolGlyph.Eraser, L.Get("橡皮擦")),
        "Spotlight" => (ToolGlyph.Spotlight, L.Get("聚光与放大")),
        _ => (ToolGlyph.More, group)
    };
}

/// <summary>统一浮动面板：第一行主工具栏（左业务区 + 右标记工具区），第二行附加当前标记工具的样式栏。</summary>
internal sealed class AnnotationPanel : Border
{
    private readonly StackPanel stack = new StackPanel { Orientation = Orientation.Vertical };
    private readonly Border separator = new Border { Height = 1, Background = FloatingTools.Edge, Margin = new Thickness(6, 0, 6, 0), Visibility = Visibility.Collapsed };
    internal FloatingToolbar Main { get; }
    internal AnnotationOptionsBar? Options { get; private set; }
    internal AnnotationPanel(FloatingToolbar main)
    {
        Main = main;
        Background = Brushes.White; BorderBrush = FloatingTools.Edge; BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(7);
        Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 10, ShadowDepth = 2, Opacity = .14 };
        SnapsToDevicePixels = true; UseLayoutRounding = true; Cursor = System.Windows.Input.Cursors.Arrow;
        main.Background = Brushes.Transparent; main.BorderThickness = new Thickness(0); main.CornerRadius = new CornerRadius(0); main.Effect = null; main.Padding = new Thickness(3, 4, 4, 4);
        Child = stack; stack.Children.Add(main); stack.Children.Add(separator);
    }
    internal void AttachOptions(AnnotationCanvas canvas, AppSettings settings)
    {
        DetachOptions();
        Options = new AnnotationOptionsBar(canvas, settings, includeHistory: true)
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
            Effect = null, Padding = new Thickness(4, 2, 4, 4), Margin = new Thickness(0)
        };
        stack.Children.Add(Options);
        UpdateStyleVisibility();
    }
    internal void DetachOptions()
    {
        if (Options != null) stack.Children.Remove(Options);
        Options = null;
        separator.Visibility = Visibility.Collapsed;
    }
    internal void UpdateStyleVisibility()
        => separator.Visibility = Options != null && Options.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
}
