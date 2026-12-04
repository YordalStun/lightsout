using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using LightsOut.Ai;
using LightsOut.Core;
using LightsOut.Platform;
using WinForms = System.Windows.Forms;

namespace LightsOut.Overlay;

/// <summary>One night: from switching Lights Out on until you wake the PC. Puts every change back afterwards.</summary>
internal sealed class Session
{
    readonly Settings _s;
    readonly OverlayMode _mode;
    readonly List<OverlayWindow> _windows = new();
    readonly InputHooks _hooks = new();
    readonly AudioMuter _muter = new();
    readonly DispatcherTimer _clock = new(DispatcherPriority.Normal);
    readonly DispatcherTimer _topmost = new() { Interval = TimeSpan.FromSeconds(10) };
    readonly CancellationTokenSource _cts = new();
    StatusReader? _ai;
    DateTime _startedAt;
    bool _ending;

    public bool StartedBySchedule { get; init; }
    public event Action? Ended;

    public Session(Settings s, OverlayMode mode)
    {
        _s = s;
        _mode = mode;
    }

    public void Start()
    {
        _startedAt = DateTime.UtcNow;
        var screens = Monitors.All();
        Log.Write($"Starting {_mode} on {screens.Count} screen(s), UI thread {Monitors.ThreadAwareness()}: " +
                  string.Join("; ", screens.Select(m => $"{m.Device} {m.Bounds.Width}x{m.Bounds.Height} at {m.Bounds.X},{m.Bounds.Y}, {m.ScalePercent}%{(m.Primary ? " main" : "")}")));

        // windows take their DPI mode from the thread that creates them: make sure it's per-monitor
        using var dpi = new Monitors.PerMonitorScope();
        foreach (var sc in screens)
        {
            bool page = _mode == OverlayMode.NightPage && (sc.Primary || _s.PageOn == PageScreens.All);
            _windows.Add(new OverlayWindow(_s, sc.Bounds, _mode, page, sc.Primary));
        }
        // primary last, so it ends up in front and focused (Windows then treats it as a full-screen app
        // and Do Not Disturb can hold back notifications)
        foreach (var w in _windows.OrderBy(w => w.ShowActivated)) w.Show();
        _windows.FirstOrDefault(w => w.ShowActivated)?.Activate();

        if (_s.MuteSound) _muter.MuteAll();
        if (_s.KeepAwake) SystemTweaks.KeepAwake(true);
        if (_s.DisableWindowsAnimations && _mode == OverlayMode.NightPage) SystemTweaks.PauseAnimations();
        if (_s.DimBacklight)
        {
            var rects = screens.Select(x => new System.Drawing.Rectangle(x.Bounds.X, x.Bounds.Y, x.Bounds.Width, x.Bounds.Height)).ToList();
            Task.Run(() => MonitorBrightness.DimAll(rects));   // DDC/CI is slow, keep it off the UI thread
        }

        _hooks.KeyPressed += () => OnInput(key: true);
        _hooks.MouseMoved += () => OnInput(key: false);
        _hooks.MouseClicked += () => OnInput(key: false);
        _hooks.Start();

        _clock.Tick += (_, _) => TickClock();
        ArmClock();
        _topmost.Tick += (_, _) => { foreach (var w in _windows) w.KeepOnTop(); };
        _topmost.Start();

        // Lights Out's own windows (settings) stay out of the AI's screenshots and the grey desktop copy
        HideOwnWindows(true);

        _ = DesktopLoopAsync(_cts.Token);

        bool aiWanted = _s.AiEnabled && (_mode == OverlayMode.NightPage || _s.AiInBlackout) && ModelStore.IsInstalled(_s.AiModel) && LlamaEngine.Available;
        if (aiWanted)
        {
            _ai = new StatusReader(_s, _windows.Select(w => w.Bounds).ToList());
            _ai.Updated += t => Ui(() => { foreach (var p in Pages()) p.SetStatus(t, null); });
            _ai.Problem += msg => Ui(() => { foreach (var p in Pages()) p.SetStatus(null, msg); });
            _ai.Start();
        }
    }

    /// <summary>For screenshots: shows the given notes as if the AI had just checked.</summary>
    internal void ShowNotes(StatusTracker t) { foreach (var p in Pages()) p.SetStatus(t, null); }

    internal IReadOnlyList<OverlayWindow> Windows => _windows;

    /// <summary>Hides or shows every Lights Out window other than the overlays in screen copies.</summary>
    static void HideOwnWindows(bool hide)
    {
        foreach (Window w in Application.Current.Windows)
            if (w is not OverlayWindow) HideFromCapture(w, hide);
    }

    internal static void HideFromCapture(Window w, bool hide)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        if (h != IntPtr.Zero) Native.SetWindowDisplayAffinity(h, hide ? Native.WDA_EXCLUDEFROMCAPTURE : Native.WDA_NONE);
    }

    IEnumerable<PageView> Pages() => _windows.Where(w => w.Page is not null).Select(w => w.Page!);

    void Ui(Action a) => Application.Current?.Dispatcher.BeginInvoke(a);

    /// <summary>Copies the desktop behind the page as often as "Calm desktop motion" allows.</summary>
    async Task DesktopLoopAsync(CancellationToken ct)
    {
        var withDesktop = _windows.Where(w => w.ShowsDesktop).ToList();
        bool first = true;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var w in withDesktop)
                {
                    bool ok = await Task.Run(w.GrabDesktop, ct);
                    if (ok) await Application.Current.Dispatcher.InvokeAsync(w.PresentDesktop);
                }
                if (first)
                {
                    first = false;
                    // fade in only once there's a picture to show, so nothing pops
                    await Application.Current.Dispatcher.InvokeAsync(() => { foreach (var w in _windows) w.FadeIn(_s.FadeMs); });
                }
                if (withDesktop.Count == 0 || _s.CalmMotionSeconds < 0) return;   // frozen, or nothing to refresh
                await Task.Delay(_s.CalmMotionSeconds == 0 ? TimeSpan.FromMilliseconds(500) : TimeSpan.FromSeconds(_s.CalmMotionSeconds), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Write("Desktop refresh stopped: " + e.Message); }
        finally
        {
            // whatever happened, the page still appears
            if (first && !_ending)
                Application.Current?.Dispatcher.BeginInvoke(() => { foreach (var w in _windows) w.FadeIn(_s.FadeMs); });
        }
    }

    /// <summary>The clock only needs to change on the minute, so it sleeps until then.</summary>
    void ArmClock()
    {
        var now = DateTime.Now;
        _clock.Interval = TimeSpan.FromMilliseconds(60000 - now.Second * 1000 - now.Millisecond + 50);
        _clock.Start();
    }

    void TickClock()
    {
        _clock.Stop();
        var now = DateTime.Now;
        foreach (var p in Pages()) p.Tick(now);
        ArmClock();
    }

    void OnInput(bool key)
    {
        // ignore the shortcut's own key releases and the hand moving away from the mouse
        if ((DateTime.UtcNow - _startedAt).TotalMilliseconds < 1200) return;
        Ui(() =>
        {
            if (key || _s.MouseWakes) Wake();
            else foreach (var w in _windows) w.ShowHint();
        });
    }

    public void Wake()
    {
        if (_ending) return;
        _ending = true;
        _hooks.Dispose();
        _cts.Cancel();
        _clock.Stop();
        _topmost.Stop();
        _ai?.Dispose();

        if (_s.RestoreSoundOnWake) _muter.Restore(); else _muter.Forget();
        SystemTweaks.RestoreAnimations();
        SystemTweaks.KeepAwake(false);
        if (_s.DimBacklight) Task.Run(MonitorBrightness.RestoreAll);

        HideOwnWindows(false);
        foreach (var w in _windows) w.FadeOutAndClose(_s.FadeMs);
        Ended?.Invoke();
    }
}
