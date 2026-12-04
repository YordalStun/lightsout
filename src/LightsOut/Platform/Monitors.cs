using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace LightsOut.Platform;

/// <summary>One screen, in real pixels.</summary>
internal sealed record MonitorInfo(string Device, Int32Rect Bounds, bool Primary, uint Dpi)
{
    public int ScalePercent => (int)Math.Round(Dpi * 100 / 96.0);
}

/// <summary>
/// Lists screens in real pixels. Windows reports scaled sizes to code that isn't fully DPI aware,
/// and parts of WinForms can switch the thread to that mode, so this always asks as per-monitor aware.
/// </summary>
internal static partial class Monitors
{
    public static List<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        using (new PerMonitorScope())
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
            {
                var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(h, ref mi))
                {
                    var r = mi.rcMonitor;
                    uint dpi = GetDpiForMonitor(h, 0, out var dx, out _) == 0 ? dx : 96;
                    list.Add(new MonitorInfo(mi.szDevice, new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), (mi.dwFlags & 1) != 0, dpi));
                }
                return true;
            }, IntPtr.Zero);
        }
        if (list.Count == 0)   // should never happen; fall back to WinForms
            list.AddRange(System.Windows.Forms.Screen.AllScreens.Select(s =>
                new MonitorInfo(s.DeviceName, new Int32Rect(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height), s.Primary, 96)));
        if (!list.Any(m => m.Primary)) list[0] = list[0] with { Primary = true };
        return list;
    }

    public static MonitorInfo Primary() => All().First(m => m.Primary);

    /// <summary>Runs the enclosed code as per-monitor DPI aware (v2), then puts the thread back.</summary>
    public readonly struct PerMonitorScope : IDisposable
    {
        readonly IntPtr _old;
        public PerMonitorScope() { _old = SetThreadDpiAwarenessContext(new IntPtr(-4)); }   // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        public void Dispose() { if (_old != IntPtr.Zero) SetThreadDpiAwarenessContext(_old); }
    }

    /// <summary>How the current thread sees DPI, for the log.</summary>
    public static string ThreadAwareness() => GetAwarenessFromDpiAwarenessContext(GetThreadDpiAwarenessContext()) switch
    {
        0 => "unaware", 1 => "system aware", 2 => "per-monitor aware", var n => n.ToString(),
    };

    delegate bool MonitorEnumProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize; public Native.RECT rcMonitor; public Native.RECT rcWork; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [LibraryImport("user32.dll")]
    private static partial IntPtr SetThreadDpiAwarenessContext(IntPtr context);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetThreadDpiAwarenessContext();

    [LibraryImport("user32.dll")]
    private static partial int GetAwarenessFromDpiAwarenessContext(IntPtr context);
}
