using System;
using System.Drawing;
using System.Windows.Forms;
using LightsOut.Core;

namespace LightsOut;

/// <summary>The moon in the taskbar corner: right-click for either mode, double-click for settings.</summary>
internal sealed class TrayIcon : IDisposable
{
    readonly NotifyIcon _icon;
    readonly ToolStripMenuItem _night, _black, _wake;
    readonly App _app;

    public TrayIcon(App app)
    {
        _app = app;
        try { System.Windows.Forms.Application.SetColorMode(SystemColorMode.Dark); } catch { }

        var menu = new ContextMenuStrip { ShowImageMargin = false };
        _night = new ToolStripMenuItem("Night Page", null, (_, _) => app.StartSession(OverlayMode.NightPage));
        _black = new ToolStripMenuItem("Blackout", null, (_, _) => app.StartSession(OverlayMode.Blackout));
        _wake = new ToolStripMenuItem("Wake now", null, (_, _) => app.ActiveSession?.Wake()) { Visible = false };
        menu.Items.Add(_night);
        menu.Items.Add(_black);
        menu.Items.Add(_wake);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Settings…", null, (_, _) => app.ShowSettings()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quit", null, (_, _) => app.Quit()));
        menu.Opening += (_, _) => Refresh();

        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/LightsOut.ico"))!.Stream;
        _icon = new NotifyIcon
        {
            Icon = new Icon(stream, SystemInformation.SmallIconSize),
            Text = "Lights Out",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => app.ShowSettings();
        app.HotkeysChanged += Refresh;
        Refresh();
    }

    void Refresh()
    {
        _night.ShortcutKeyDisplayString = _app.Settings.HotkeyNightPage;
        _black.ShortcutKeyDisplayString = _app.Settings.HotkeyBlackout;
        bool on = _app.ActiveSession is not null;
        _night.Visible = _black.Visible = !on;
        _wake.Visible = on;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
