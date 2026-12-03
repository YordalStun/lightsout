using System;
using System.Runtime.InteropServices;

namespace LightsOut.Platform;

/// <summary>
/// Watches the keyboard and mouse while the overlay is up. Keys are swallowed so a wake press
/// doesn't type into whatever app is underneath. Hooks only exist while Lights Out is on.
/// </summary>
internal sealed class InputHooks : IDisposable
{
    readonly Native.HookProc _kb, _ms;   // kept as fields so the GC can't collect the callbacks
    IntPtr _kbHook, _msHook;
    Native.POINT? _start;

    public event Action? KeyPressed;
    public event Action? MouseMoved;      // moved a fair way
    public event Action? MouseClicked;

    public bool SwallowKeys { get; set; } = true;

    public InputHooks()
    {
        _kb = KeyboardProc;
        _ms = MouseProc;
    }

    public void Start()
    {
        var mod = Native.GetModuleHandle(null);
        _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kb, mod, 0);
        _msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _ms, mod, 0);
        if (_kbHook == IntPtr.Zero) Log.Write("Keyboard hook failed: " + Marshal.GetLastWin32Error());
    }

    IntPtr KeyboardProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            int msg = (int)wParam;
            if (msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN) KeyPressed?.Invoke();
            if (SwallowKeys) return 1;
        }
        return Native.CallNextHookEx(_kbHook, code, wParam, lParam);
    }

    IntPtr MouseProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            int msg = (int)wParam;
            if (msg == Native.WM_MOUSEMOVE)
            {
                var s = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                _start ??= s.pt;
                int dx = s.pt.X - _start.Value.X, dy = s.pt.Y - _start.Value.Y;
                if (dx * dx + dy * dy > 60 * 60) { _start = s.pt; MouseMoved?.Invoke(); }
            }
            else if (msg is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN)
            {
                MouseClicked?.Invoke();
                return 1;   // never click through to a hidden app
            }
            else if (msg is Native.WM_MOUSEWHEEL or Native.WM_MOUSEHWHEEL)
            {
                return 1;
            }
        }
        return Native.CallNextHookEx(_msHook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
        if (_msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_msHook);
        _kbHook = _msHook = IntPtr.Zero;
    }
}
