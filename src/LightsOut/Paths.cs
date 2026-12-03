using System;
using System.IO;

namespace LightsOut;

/// <summary>
/// Everything lives next to LightsOut.exe so the whole app is one portable folder:
///   LightsOut.exe, engine\ (AI runtime), data\ (settings, models, log).
/// If that folder can't be written to, data goes to %LOCALAPPDATA%\LightsOut instead.
/// </summary>
internal static class Paths
{
    public static readonly string AppDir = AppContext.BaseDirectory;
    public static readonly string Exe = Environment.ProcessPath ?? Path.Combine(AppDir, "LightsOut.exe");
    public static readonly string Data = PickDataDir();
    public static string Models => Ensure(Path.Combine(Data, "models"));
    public static string Engine => Path.Combine(AppDir, "engine");
    public static string SettingsFile => Path.Combine(Data, "settings.json");

    static string PickDataDir()
    {
        var local = Path.Combine(AppDir, "data");
        try
        {
            Directory.CreateDirectory(local);
            var probe = Path.Combine(local, ".write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return local;
        }
        catch
        {
            return Ensure(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightsOut"));
        }
    }

    static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }
}

internal static class Log
{
    static readonly object Gate = new();
    static string File => Path.Combine(Paths.Data, "log.txt");

    public static void Write(string line)
    {
        lock (Gate)
        {
            try
            {
                var fi = new FileInfo(File);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();   // keep it small
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}");
            }
            catch { }
        }
    }
}
