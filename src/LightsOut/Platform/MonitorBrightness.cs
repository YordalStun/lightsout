using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LightsOut.Platform;

/// <summary>
/// Turns the monitors' backlight down through DDC/CI (most external monitors support it) and back up on wake.
/// The old values are written to a file first, so if the PC loses power they are put back next time the app starts.
/// </summary>
internal static partial class MonitorBrightness
{
    sealed record Saved(int X, int Y, int Index, uint Value);

    static string RestoreFile => Path.Combine(Paths.Data, "restore-brightness.json");

    public static void DimAll(IEnumerable<System.Drawing.Rectangle> screens)
    {
        var saved = new List<Saved>();
        foreach (var r in screens)
        {
            ForEach(r, (idx, h) =>
            {
                if (!GetMonitorBrightness(h, out uint min, out uint cur, out _)) return;
                saved.Add(new Saved(r.X + r.Width / 2, r.Y + r.Height / 2, idx, cur));
                SetMonitorBrightness(h, min);
            });
        }
        if (saved.Count > 0)
            try { File.WriteAllText(RestoreFile, JsonSerializer.Serialize(saved)); } catch { }
    }

    /// <summary>Puts back whatever was saved. Also called at startup in case the last night ended badly.</summary>
    public static void RestoreAll()
    {
        List<Saved>? saved = null;
        try
        {
            if (!File.Exists(RestoreFile)) return;
            saved = JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(RestoreFile));
        }
        catch { }
        foreach (var s in saved ?? new())
        {
            var r = new System.Drawing.Rectangle(s.X, s.Y, 1, 1);
            ForEach(r, (idx, h) => { if (idx == s.Index) SetMonitorBrightness(h, s.Value); });
        }
        try { File.Delete(RestoreFile); } catch { }
    }

    static void ForEach(System.Drawing.Rectangle r, Action<int, IntPtr> act)
    {
        try
        {
            var hmon = Native.MonitorFromPoint(new Native.POINT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 }, 2);
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hmon, out uint n) || n == 0) return;
            var arr = new PHYSICAL_MONITOR[n];
            if (!GetPhysicalMonitorsFromHMONITOR(hmon, n, arr)) return;
            try { for (int i = 0; i < n; i++) act(i, arr[i].hPhysicalMonitor); }
            finally { DestroyPhysicalMonitors(n, arr); }
        }
        catch (Exception e) { Log.Write("Backlight: " + e.Message); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string desc;
    }

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hmon, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hmon, uint count, [Out] PHYSICAL_MONITOR[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] monitors);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool SetMonitorBrightness(IntPtr h, uint value);
}
