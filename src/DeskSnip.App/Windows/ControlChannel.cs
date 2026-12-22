using System;
using System.Collections.Generic;
using System.Windows.Interop;

namespace DeskSnip.App.Windows;

internal sealed class ControlChannel : IDisposable
{
    internal const string WindowTitle = "DeskSnipMain";
    internal const string MessageName = "DeskSnip.Control";
    internal const int ActionCapture = 1;
    internal const int ActionTogglePins = 2;
    internal const long Magic = 0x44534E31;
    private static readonly uint message = Native.RegisterWindowMessage(MessageName);
    private readonly HwndSource source;
    private readonly Dictionary<int, Action> actions;
    internal IntPtr Handle => source.Handle;
    internal ControlChannel(IDictionary<int, Action> actions)
    {
        this.actions = new Dictionary<int, Action>(actions);
        source = new HwndSource(new HwndSourceParameters(WindowTitle) { Width = 0, Height = 0, WindowStyle = 0 });
        source.AddHook(Hook);
    }
    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != 0 && msg == (int)message && lParam.ToInt64() == Magic)
        {
            handled = true;
            if (actions.TryGetValue(wParam.ToInt32(), out var action)) action();
        }
        return IntPtr.Zero;
    }
    public void Dispose()
    {
        source.RemoveHook(Hook);
        source.Dispose();
    }
}
