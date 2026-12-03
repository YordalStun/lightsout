using System;
using Microsoft.Win32;

namespace LightsOut.Platform;

/// <summary>Small Windows settings changed only while Lights Out is on, then put back.</summary>
internal static class SystemTweaks
{
    static bool? _animWas;

    public static void KeepAwake(bool on) =>
        Native.SetThreadExecutionState(on
            ? Native.ES_CONTINUOUS | Native.ES_SYSTEM_REQUIRED | Native.ES_DISPLAY_REQUIRED
            : Native.ES_CONTINUOUS);

    /// <summary>Turns off window and taskbar animations for this session only (not saved, so a restart also undoes it).</summary>
    public static void PauseAnimations()
    {
        if (_animWas is not null) return;
        if (Native.SystemParametersInfoGet(Native.SPI_GETCLIENTAREAANIMATION, 0, out bool on, 0))
        {
            _animWas = on;
            if (on) Native.SystemParametersInfoSet(Native.SPI_SETCLIENTAREAANIMATION, 0, IntPtr.Zero, Native.SPIF_SENDCHANGE);
        }
    }

    public static void RestoreAnimations()
    {
        if (_animWas == true) Native.SystemParametersInfoSet(Native.SPI_SETCLIENTAREAANIMATION, 0, new IntPtr(1), Native.SPIF_SENDCHANGE);
        _animWas = null;
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Points Windows at wherever the portable folder is now (it may have been moved).</summary>
    public static void SetStartWithWindows(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (key is null) return;
            if (on) key.SetValue("LightsOut", $"\"{Paths.Exe}\" --tray");
            else if (key.GetValue("LightsOut") is not null) key.DeleteValue("LightsOut");
        }
        catch (Exception e) { Log.Write("Startup setting: " + e.Message); }
    }
}
