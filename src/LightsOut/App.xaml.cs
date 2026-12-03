using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LightsOut.Core;
using LightsOut.Overlay;
using LightsOut.Platform;
using LightsOut.UI;

namespace LightsOut;

public partial class App : Application
{
    // one copy per folder: running LightsOut.exe again just opens the settings (or starts a mode)
    static readonly string Id = "LightsOut-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Paths.AppDir.ToLowerInvariant())))[..16];
    Mutex? _single;
    EventWaitHandle? _signal;
    MemoryMappedCommand? _cmd;

    internal Settings Settings { get; private set; } = new();
    internal Session? ActiveSession { get; private set; }
    internal event Action? SessionChanged;
    internal event Action? HotkeysChanged;
    internal string HotkeyProblem { get; private set; } = "";

    HotkeyManager? _hotkeys;
    TrayIcon? _tray;
    SettingsWindow? _settingsWindow;
    readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly DispatcherTimer _schedule = new() { Interval = TimeSpan.FromSeconds(30) };
    DateTime? _lastAutoNight;

    internal static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Write("Crash: " + ex.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Write("Background error: " + ex.Exception); ex.SetObserved(); };
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Write("Error: " + ex.Exception);
            ex.Handled = true;
            ActiveSession?.Wake();   // never leave the screens covered after an error
        };
        string command = e.Args.FirstOrDefault()?.ToLowerInvariant() ?? "";

        if (command.StartsWith("--selftest"))
        {
            // used by the GitHub build to take screenshots and run the AI tests on a real Windows machine
            Settings = new Settings { AiModel = ModelCatalog.BuiltIn[0].Repo, DimBacklight = false, MuteSound = false, KeepAwake = false, FadeMs = 300 };
            _ = SelfTest.RunAsync(this, e.Args);
            return;
        }

        _single = new Mutex(true, Id, out bool first);
        if (!first)
        {
            MemoryMappedCommand.Send(Id, command);
            Shutdown();
            return;
        }

        MonitorBrightness.RestoreAll();   // in case the PC lost power while the backlight was turned down
        Settings = Core.Settings.Load(Paths.SettingsFile);
        if (string.IsNullOrEmpty(Settings.AiModel)) Settings.AiModel = ModelCatalog.BuiltIn[0].Repo;
        if (Settings.StartWithWindows) SystemTweaks.SetStartWithWindows(true);   // keeps the path right if the folder moved

        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            try { Settings.Save(Paths.SettingsFile); } catch (Exception ex) { Log.Write("Save failed: " + ex.Message); }
        };

        _hotkeys = new HotkeyManager();
        RegisterHotkeys();
        _tray = new TrayIcon(this);

        _cmd = new MemoryMappedCommand(Id);
        _signal = _cmd.Signal;
        Task.Run(ListenForOtherCopies);

        _schedule.Tick += (_, _) => CheckSchedule();
        _schedule.Start();

        switch (command)
        {
            case "--tray": break;
            case "--night": StartSession(OverlayMode.NightPage); break;
            case "--blackout": StartSession(OverlayMode.Blackout); break;
            default: ShowSettings(); break;
        }
    }

    void ListenForOtherCopies()
    {
        while (_signal!.WaitOne())
        {
            var cmd = _cmd!.Read();
            Dispatcher.BeginInvoke(() =>
            {
                switch (cmd)
                {
                    case "--night": StartSession(OverlayMode.NightPage); break;
                    case "--blackout": StartSession(OverlayMode.Blackout); break;
                    case "--tray": break;
                    default: ShowSettings(); break;
                }
            });
        }
    }

    internal void SettingsChanged()
    {
        Settings.Clamp();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    internal void RegisterHotkeys()
    {
        if (_hotkeys is null) return;
        _hotkeys.Clear();
        var bad = new System.Collections.Generic.List<string>();
        if (!_hotkeys.Register(Settings.HotkeyNightPage, () => Toggle(OverlayMode.NightPage))) bad.Add(Settings.HotkeyNightPage);
        if (!_hotkeys.Register(Settings.HotkeyBlackout, () => Toggle(OverlayMode.Blackout))) bad.Add(Settings.HotkeyBlackout);
        HotkeyProblem = bad.Count == 0 ? "" : $"{string.Join(" and ", bad)} is already used by another app. Pick another shortcut.";
        HotkeysChanged?.Invoke();
    }

    internal void PauseHotkeys() => _hotkeys?.Clear();

    void Toggle(OverlayMode mode)
    {
        if (ActiveSession is not null) ActiveSession.Wake();
        else StartSession(mode);
    }

    internal void StartSession(OverlayMode mode, bool bySchedule = false)
    {
        if (ActiveSession is not null) return;
        try
        {
            var s = new Session(Settings, mode) { StartedBySchedule = bySchedule };
            s.Ended += () =>
            {
                ActiveSession = null;
                SessionChanged?.Invoke();
            };
            ActiveSession = s;
            s.Start();
            SessionChanged?.Invoke();
        }
        catch (Exception e)
        {
            Log.Write("Could not start: " + e);
            ActiveSession?.Wake();
            ActiveSession = null;
        }
    }

    void CheckSchedule()
    {
        var now = DateTime.Now;
        if (ActiveSession is null)
        {
            if (Schedule.ShouldStart(Settings, now, Native.IdleTime(), _lastAutoNight))
            {
                ClockText.TryParseTime(Settings.ScheduleStart, out var a);
                ClockText.TryParseTime(Settings.ScheduleStop, out var b);
                _lastAutoNight = Schedule.NightOf(now, a, b);
                StartSession(Settings.Mode, bySchedule: true);
            }
        }
        else if (ActiveSession.StartedBySchedule && Schedule.ShouldStop(Settings, now))
        {
            ActiveSession.Wake();
        }
    }

    internal void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    internal void Quit()
    {
        ActiveSession?.Wake();
        _saveTimer.Stop();
        try { Settings.Save(Paths.SettingsFile); } catch { }
        _tray?.Dispose();
        _hotkeys?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        base.OnExit(e);
    }
}

/// <summary>Lets a second LightsOut.exe pass "--night", "--blackout" or "show settings" to the running one.</summary>
internal sealed class MemoryMappedCommand
{
    readonly System.IO.MemoryMappedFiles.MemoryMappedFile _map;
    public readonly EventWaitHandle Signal;

    public MemoryMappedCommand(string id)
    {
        _map = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateOrOpen(id + "-cmd", 256);
        Signal = new EventWaitHandle(false, EventResetMode.AutoReset, id + "-signal");
    }

    public string Read()
    {
        using var v = _map.CreateViewAccessor();
        int n = v.ReadByte(0);
        var buf = new byte[n];
        v.ReadArray(1, buf, 0, n);
        return System.Text.Encoding.UTF8.GetString(buf);
    }

    public static void Send(string id, string cmd)
    {
        try
        {
            using var map = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(id + "-cmd");
            using var v = map.CreateViewAccessor();
            var bytes = System.Text.Encoding.UTF8.GetBytes(cmd.Length > 64 ? cmd[..64] : cmd);
            v.Write(0, (byte)bytes.Length);
            v.WriteArray(1, bytes, 0, bytes.Length);
            using var ev = EventWaitHandle.OpenExisting(id + "-signal");
            ev.Set();
        }
        catch { }
    }
}
