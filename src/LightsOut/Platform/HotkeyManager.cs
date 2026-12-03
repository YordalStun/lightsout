using System;
using System.Collections.Generic;
using System.Windows.Interop;
using LightsOut.Core;

namespace LightsOut.Platform;

/// <summary>System-wide keyboard shortcuts, through a hidden message-only window.</summary>
internal sealed class HotkeyManager : IDisposable
{
    readonly HwndSource _src;
    readonly Dictionary<int, Action> _actions = new();
    int _next = 1;

    public HotkeyManager()
    {
        _src = new HwndSource(new HwndSourceParameters("LightsOutHotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _src.AddHook(WndProc);
    }

    /// <summary>Returns false if another app already uses the shortcut.</summary>
    public bool Register(string text, Action action)
    {
        if (!Hotkey.TryParse(text, out var hk)) return false;
        int id = _next++;
        if (!Native.RegisterHotKey(_src.Handle, id, hk.Modifiers, (uint)hk.Key)) return false;
        _actions[id] = action;
        return true;
    }

    public void Clear()
    {
        foreach (var id in _actions.Keys) Native.UnregisterHotKey(_src.Handle, id);
        _actions.Clear();
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && _actions.TryGetValue((int)wParam, out var a))
        {
            handled = true;
            a();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Clear();
        _src.Dispose();
    }
}
