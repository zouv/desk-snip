using System;
using System.Windows.Automation;
using DeskSnip.Core;

namespace DeskSnip.App.Windows;

/// <summary>从光标下的顶层窗口按 UIA 子树找到最深的可见元素，覆盖无子 HWND 的浏览器/资源管理器元素。</summary>
internal static class UiAutomationTargetReader
{
    private static CacheRequest CreateChildCache()
    {
        var cache = new CacheRequest { TreeScope = TreeScope.Children, AutomationElementMode = AutomationElementMode.Full };
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.IsOffscreenProperty);
        return cache;
    }
    internal static PixelRect? ElementAt(IntPtr window, PixelPoint point)
    {
        if (window == IntPtr.Zero) return null;
        try
        {
            var root = AutomationElement.FromHandle(window);
            if (root == null) return null;
            var cache = CreateChildCache();
            var best = Deepest(root, point, 0, cache);
            if (!best.HasValue) return null;
            var rect = best.Value;
            if (rect.IsEmpty || rect.Width < 2 || rect.Height < 2) return null;
            return new PixelRect((int)Math.Round(rect.Left), (int)Math.Round(rect.Top), Math.Max(1, (int)Math.Round(rect.Width)), Math.Max(1, (int)Math.Round(rect.Height)));
        }
        catch (Exception) { return null; }
    }
    private static System.Windows.Rect? Deepest(AutomationElement element, PixelPoint point, int depth, CacheRequest cache)
    {
        if (depth > 16) return null;
        AutomationElementCollection children;
        try
        {
            using (cache.Activate()) children = element.FindAll(TreeScope.Children, Condition.TrueCondition);
        }
        catch (Exception) { return null; }
        if (children.Count == 0 || children.Count > 256) return null;
        AutomationElement? best = null; System.Windows.Rect bestRect = default; var bestArea = double.MaxValue;
        foreach (AutomationElement child in children)
        {
            try
            {
                var cached = child.Cached;
                if (cached.IsOffscreen) continue;
                var rect = cached.BoundingRectangle;
                if (rect.IsEmpty || rect.Width < 2 || rect.Height < 2) continue;
                if (point.X < rect.Left || point.X >= rect.Right || point.Y < rect.Top || point.Y >= rect.Bottom) continue;
                var area = rect.Width * rect.Height;
                if (area < bestArea) { best = child; bestRect = rect; bestArea = area; }
            }
            catch (Exception) { }
        }
        return best == null ? (System.Windows.Rect?)null : Deepest(best, point, depth + 1, cache) ?? bestRect;
    }
}
