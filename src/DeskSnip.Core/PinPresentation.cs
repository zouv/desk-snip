using System;

namespace DeskSnip.Core;

public sealed class PinPresentation
{
    private double? previousScale;
    private double previousOpacity;
    public double Scale { get; private set; } = 1;
    public double Opacity { get; private set; } = 1;
    public bool Locked { get; set; }
    public bool ClickThrough { get; set; }
    public bool Topmost { get; set; } = true;
    public void Zoom(int direction, bool fine = false, int step = 10, int fineStep = 1, double minimumScale = .10)
    {
        if (step < 1 || step > 100 || fineStep < 1 || fineStep > 100) throw new ArgumentOutOfRangeException(nameof(step));
        if (double.IsNaN(minimumScale) || double.IsInfinity(minimumScale) || minimumScale <= 0 || minimumScale > 8) throw new ArgumentOutOfRangeException(nameof(minimumScale));
        if (Locked || direction == 0) return;
        if (direction < 0 && Scale <= minimumScale) return;
        if (fine) { SetScale(Math.Max(minimumScale, Scale + fineStep / 100d * Math.Sign(direction))); return; }
        // 普通滚轮按 step 的整数百分比刻度定位：中间值先跳到缩放方向上最近的刻度。
        var percent = Scale * 100d;
        var ticks = percent / step;
        var snapped = Math.Abs(ticks - Math.Round(ticks)) < 1e-6
            ? percent + Math.Sign(direction) * step
            : (direction > 0 ? Math.Ceiling(ticks) : Math.Floor(ticks)) * step;
        SetScale(Math.Max(minimumScale, snapped / 100d));
    }
    public void SetScale(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
        if (!Locked) Scale = Math.Max(.01, Math.Min(8, value));
    }
    public void SetOpacity(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
        Opacity = Math.Max(.1, Math.Min(1, value));
    }
    public void ToggleOriginal()
    {
        if (Locked) return;
        if (previousScale.HasValue && Scale == 1 && Opacity == 1)
        { Scale = previousScale.Value; Opacity = previousOpacity; previousScale = null; }
        else { previousScale = Scale; previousOpacity = Opacity; Scale = Opacity = 1; }
    }
    public void ResetScale() { if (!Locked) Scale = 1; }
    public void Fade(int direction, int step = 5)
    {
        if (step < 1 || step > 100) throw new ArgumentOutOfRangeException(nameof(step));
        SetOpacity(Math.Round(Opacity + Math.Sign(direction) * step / 100d, 2));
    }
    public void RestoreInteraction() { ClickThrough = false; Locked = false; Opacity = 1; }
}
