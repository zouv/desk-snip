using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using DeskSnip.App.Windows;
using Xunit;

namespace DeskSnip.Tests;

public class ControlChannelTests
{
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int count);

    [Fact] public void ExternalControlMessageDispatchesValidActionsOnly() => ImagingTests.Sta(() =>
    {
        var actions = new List<int>();
        using (var channel = new ControlChannel(new Dictionary<int, Action>
        {
            [ControlChannel.ActionCapture] = () => actions.Add(ControlChannel.ActionCapture),
            [ControlChannel.ActionTogglePins] = () => actions.Add(ControlChannel.ActionTogglePins)
        }))
        {
            var message = Native.RegisterWindowMessage(ControlChannel.MessageName);
            Assert.NotEqual(0u, message);
            var title = new System.Text.StringBuilder(64);
            GetWindowText(channel.Handle, title, title.Capacity);
            Assert.Equal(ControlChannel.WindowTitle, title.ToString());
            SendMessage(channel.Handle, (int)message, IntPtr.Zero, new IntPtr(ControlChannel.Magic));
            Assert.Empty(actions);
            SendMessage(channel.Handle, (int)message, new IntPtr(ControlChannel.ActionCapture), new IntPtr(ControlChannel.Magic - 1));
            Assert.Empty(actions);
            SendMessage(channel.Handle, (int)message, new IntPtr(ControlChannel.ActionCapture), new IntPtr(ControlChannel.Magic));
            SendMessage(channel.Handle, (int)message, new IntPtr(ControlChannel.ActionTogglePins), new IntPtr(ControlChannel.Magic));
            Assert.Equal(new[] { ControlChannel.ActionCapture, ControlChannel.ActionTogglePins }, actions);
        }
    });
}
