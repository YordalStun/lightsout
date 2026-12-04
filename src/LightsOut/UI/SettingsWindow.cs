using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using LightsOut.Ai;
using LightsOut.Core;
using LightsOut.Overlay;
using LightsOut.Platform;

namespace LightsOut.UI;

/// <summary>The settings window. Every change saves straight away and shows in the preview.</summary>
internal sealed class SettingsWindow : Window
{
    readonly App _app;
    Settings S => _app.Settings;
    readonly ContentControl _page = new();
    readonly StackPanel _nav = new() { Margin = new Thickness(8, 12, 8, 12) };
    readonly Button _startNight = new() { Content = "Start Night Page now", Padding = new Thickness(16, 7, 16, 7) };
    readonly Button _startBlack = new() { Content = "Start Blackout", Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0) };
    PageView? _preview;
    Border? _previewDesk;
    string _section = "General";

    static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xA8)));
    static readonly Brush Card = Freeze(new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)));
    static readonly Brush CardEdge = Freeze(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1D)));
    static readonly Brush AmberBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD9, 0xA3, 0x5B)));

    static readonly (string Name, string Glyph)[] Sections =
    {
        ("General", ""), ("Night Page", ""), ("Clock and alarm", ""), ("Screens", ""),
        ("Wake and shortcuts", ""), ("AI status notes", ""), ("Schedule", ""),
    };

    public SettingsWindow(App app)
    {
        _app = app;
        // opened from the tray while the page is up: keep it out of the AI's screenshots
        SourceInitialized += (_, _) => { if (_app.ActiveSession is not null) Session.HideFromCapture(this, true); };
        Title = "Lights Out settings";
        Width = 1060;
        Height = 780;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LightsOut.ico"));

        foreach (var (name, glyph) in Sections)
        {
            var rb = new RadioButton
            {
                Style = (Style)app.FindResource("Nav"), GroupName = "nav", IsChecked = name == _section,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Width = 28, VerticalAlignment = VerticalAlignment.Center },
                        new TextBlock { Text = name, FontSize = 14 },
                    },
                },
            };
            rb.Checked += (_, _) => Show(name);
            _nav.Children.Add(rb);
        }

        var navBox = new DockPanel { Background = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F))) };
        var folder = new StackPanel { Margin = new Thickness(16, 0, 16, 16) };
        folder.Children.Add(new TextBlock { Text = "Portable folder", FontSize = 12, Foreground = Muted });
        folder.Children.Add(new TextBlock { Text = Paths.AppDir, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) });
        var open = new Button { Content = "Open folder", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Left };
        open.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Paths.AppDir}\"") { UseShellExecute = true });
        folder.Children.Add(open);
        DockPanel.SetDock(folder, Dock.Bottom);
        navBox.Children.Add(folder);
        navBox.Children.Add(_nav);

        var footer = new DockPanel { Margin = new Thickness(28, 12, 28, 16), LastChildFill = false };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        _startNight.Click += (_, _) => _app.StartSession(OverlayMode.NightPage);
        _startBlack.Click += (_, _) => _app.StartSession(OverlayMode.Blackout);
        _startNight.SetResourceReference(StyleProperty, "AccentButtonStyle");
        buttons.Children.Add(_startNight);
        buttons.Children.Add(_startBlack);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        footer.Children.Add(new TextBlock { Text = "Changes save automatically.", Foreground = Muted, VerticalAlignment = VerticalAlignment.Center });

        var right = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        right.Children.Add(footer);
        right.Children.Add(new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(28, 20, 28, 20) });

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        root.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1);
        root.Children.Add(navBox);
        root.Children.Add(right);
        Content = root;

        PreviewKeyDown += OnKeyForShortcut;
        Closed += (_, _) =>
        {
            _preview?.StopAnimations();
            _app.HotkeysChanged -= OnHotkeysChanged;
            if (_recording is not null) _app.RegisterHotkeys();
        };
        _app.HotkeysChanged += OnHotkeysChanged;
        Show(_section);
    }

    /// <summary>Opens a page as if its button in the side bar was clicked.</summary>
    internal void ShowSection(string section)
    {
        foreach (var rb in _nav.Children.OfType<RadioButton>())
            if (((rb.Content as StackPanel)?.Children[1] as TextBlock)?.Text == section) rb.IsChecked = true;
        Show(section);
    }

    void OnHotkeysChanged() { if (_section == "Wake and shortcuts") Show(_section); }

    void Show(string section)
    {
        _section = section;
        _preview?.StopAnimations();
        _preview = null;
        var p = new StackPanel { MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Stretch };
        p.Children.Add(new TextBlock { Text = section, FontSize = 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16) });
        switch (section)
        {
            case "General": General(p); break;
            case "Night Page": NightPage(p); break;
            case "Clock and alarm": ClockSection(p); break;
            case "Screens": ScreensSection(p); break;
            case "Wake and shortcuts": WakeSection(p); break;
            case "AI status notes": AiSection(p); break;
            case "Schedule": ScheduleSection(p); break;
        }
        _page.Content = p;
    }

    // ---------------- sections ----------------

    void General(StackPanel p)
    {
        Group(p, "Mode");
        Row(p, "Mode to use", "Blackout is plain black on every screen. Night Page is the dark e-reader page with a clock.",
            Seg(new[] { ("Blackout", OverlayMode.Blackout), ("Night Page", OverlayMode.NightPage) }, () => S.Mode, v => S.Mode = v));
        Group(p, "Sound");
        Row(p, "Mute the PC", "Silences all sound while Lights Out is on, so no pings wake you.", Switch(() => S.MuteSound, v => S.MuteSound = v));
        Row(p, "Turn sound back on when I wake it", "Puts each speaker and headphone back exactly as it was.", Switch(() => S.RestoreSoundOnWake, v => S.RestoreSoundOnWake = v));
        Group(p, "App");
        Row(p, "Start with Windows", "Waits quietly in the tray until you need it.", Switch(() => S.StartWithWindows, v => { S.StartWithWindows = v; SystemTweaks.SetStartWithWindows(v); }));
        Row(p, "Keep PC awake while on", "Stops Windows sleeping, so downloads and renders finish.", Switch(() => S.KeepAwake, v => S.KeepAwake = v));
        Row(p, "Turn down the monitor backlight too", "Works with most external monitors (DDC/CI). Turned back up when you wake it.", Switch(() => S.DimBacklight, v => S.DimBacklight = v));
        Group(p, "Tip");
        Note(p, "Turn on Do Not Disturb in Windows (Settings, System, Notifications) so pop-ups can't light up the screen at night. Lights Out mutes their sound either way.");
    }

    void NightPage(StackPanel p)
    {
        Preview(p);
        Group(p, "Page layout");
        var layouts = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 3) };
        foreach (var (name, desc, value) in new[]
                 {
                     ("Big clock", "One huge clock, like a book's title page.", PageLayout.BigClock),
                     ("Story", "The time written as a sentence.", PageLayout.Story),
                     ("Clock and notes", "Clock left, notes on what the PC is doing right.", PageLayout.ClockAndNotes),
                 })
        {
            var rb = new RadioButton
            {
                GroupName = "layout", IsChecked = S.Layout == value, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(12),
                Content = new StackPanel { Children = { new TextBlock { Text = name, FontSize = 14 }, new TextBlock { Text = desc, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap } } },
            };
            rb.Checked += (_, _) => { S.Layout = value; Changed(); };
            layouts.Children.Add(new Border { Background = Card, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 4, 0), Child = rb });
        }
        p.Children.Add(layouts);

        Group(p, "Desktop behind the page");
        Row(p, "Desktop look", "Grey e-ink turns everything behind the page into soft greys.",
            Seg(new[] { ("Grey e-ink", DesktopLook.EInk), ("Normal colour", DesktopLook.Colour) }, () => S.DesktopLook, v => S.DesktopLook = v));
        Row(p, "Calm desktop motion", "Shows a still copy of the desktop and only refreshes it now and then, so progress bars and videos don't flicker behind the page.",
            Combo(new[] { ("Live (twice a second)", 0), ("Refresh every 10 seconds", 10), ("Refresh every minute", 60), ("Frozen", -1) }, () => S.CalmMotionSeconds, v => S.CalmMotionSeconds = v));
        Row(p, "Turn off Windows animations", "Stops window fades and taskbar effects while on, then turns them back on.", Switch(() => S.DisableWindowsAnimations, v => S.DisableWindowsAnimations = v));
        Row(p, "Desktop see-through", "About 10 to 20% lets you just make out your windows. 0% is a plain dark page.", Slider(0, 40, () => S.SeeThrough, v => S.SeeThrough = v, "%"));

        Group(p, "Page");
        Row(p, "Brightness", "Dims the whole screen, page and desktop together.", Slider(20, 100, () => S.Brightness, v => S.Brightness = v, "%"));
        Row(p, "Text colour", "Warmer colours have less blue light.", Swatches());
        Row(p, "Font", null, Combo(new[] { ("Book serif", PageFont.Book), ("Clean sans", PageFont.Sans) }, () => S.Font, v => S.Font = v));
        Row(p, "Floating dust", "A few soft specks drifting slowly through the dark, like dust in lamplight.", Switch(() => S.Dust, v => S.Dust = v));
        Row(p, "Amount of dust", null, Slider(10, 120, () => S.DustAmount, v => S.DustAmount = v, ""));
        Row(p, "Paper grain", "A faint texture, like real e-ink paper.", Switch(() => S.PaperGrain, v => S.PaperGrain = v));
    }

    void ClockSection(StackPanel p)
    {
        Preview(p);
        Group(p, "Clock");
        Row(p, "Time format", null, Seg(new[] { ("24-hour", true), ("12-hour", false) }, () => S.Use24Hour, v => S.Use24Hour = v));
        Row(p, "Show the date", null, Switch(() => S.ShowDate, v => S.ShowDate = v));
        Group(p, "Alarm");
        Row(p, "Show alarm on the page", "Also shows how much sleep you have left. Lights Out doesn't ring; it only shows the time.", Switch(() => S.ShowAlarm, v => S.ShowAlarm = v));
        Row(p, "Alarm time", "24-hour, for example 07:00", TimeBox(() => S.AlarmTime, v => S.AlarmTime = v));
    }

    void ScreensSection(StackPanel p)
    {
        var screens = Monitors.All();
        Group(p, "Your screens");
        int n = 1;
        foreach (var sc in screens)
            Note(p, $"{n++}. {sc.Bounds.Width} × {sc.Bounds.Height} at {sc.ScalePercent}% scaling{(sc.Primary ? "  (main screen)" : "")}");
        Group(p, "Where things go");
        Row(p, "Show the page on", null, Seg(new[] { ("Main screen", PageScreens.Main), ("Every screen", PageScreens.All) }, () => S.PageOn, v => S.PageOn = v));
        Row(p, "Other screens", "Screens without the page.", Combo(new[] { ("Fully black", OtherScreens.Black), ("Grey e-ink desktop, no page", OtherScreens.EInk) }, () => S.OtherScreens, v => S.OtherScreens = v));
    }

    void WakeSection(StackPanel p)
    {
        Group(p, "Waking up");
        Row(p, "Mouse wakes the screen", "Off means only a key press wakes it, so a bumped desk won't.", Switch(() => S.MouseWakes, v => S.MouseWakes = v));
        Row(p, "Fade time", "How slowly the page fades in, and fades back to your desktop when you wake it.",
            Combo(new[] { ("Instant", 0), ("1 second", 1000), ("3 seconds", 3000) }, () => S.FadeMs, v => S.FadeMs = v));
        Group(p, "Shortcuts");
        Row(p, "Start or stop Night Page", null, ShortcutBox(() => S.HotkeyNightPage, v => S.HotkeyNightPage = v));
        Row(p, "Start or stop Blackout", null, ShortcutBox(() => S.HotkeyBlackout, v => S.HotkeyBlackout = v));
        if (_app.HotkeyProblem.Length > 0) Note(p, _app.HotkeyProblem, AmberBrush);
    }

    void ScheduleSection(StackPanel p)
    {
        Row(p, "Start automatically", "Only if you haven't touched the PC for 5 minutes. Once you wake it, it stays awake until the next night.", Switch(() => S.ScheduleOn, v => S.ScheduleOn = v));
        Row(p, "Start at", null, TimeBox(() => S.ScheduleStart, v => S.ScheduleStart = v));
        Row(p, "Turn off at", "Your screens come back on their own.", TimeBox(() => S.ScheduleStop, v => S.ScheduleStop = v));
        Row(p, "Days", null, Combo(new[] { ("Every night", ScheduleDays.EveryNight), ("School and work nights (Sun–Thu)", ScheduleDays.SchoolAndWorkNights), ("Weekends (Fri–Sat)", ScheduleDays.Weekends) }, () => S.ScheduleDays, v => S.ScheduleDays = v));
        Row(p, "Mode", null, Seg(new[] { ("Blackout", OverlayMode.Blackout), ("Night Page", OverlayMode.NightPage) }, () => S.Mode, v => S.Mode = v));
    }

    // ---------------- AI ----------------

    static readonly Dictionary<string, (CancellationTokenSource Cts, double Pct, string Text)> Downloads = new();

    void AiSection(StackPanel p)
    {
        Row(p, "Show AI status notes",
            "A small AI model on this PC looks at your desktop and writes what's still running on the page: downloads, renders, installs and updates, with time left.",
            Switch(() => S.AiEnabled, v => S.AiEnabled = v));

        Group(p, "Try it");
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 8, 0, 0) };
        var test = new Button { Content = "Test on my screen now", HorizontalAlignment = HorizontalAlignment.Left };
        test.Click += async (_, _) =>
        {
            test.IsEnabled = false;
            result.Foreground = Muted;
            result.Text = "Starting the AI engine and reading your main screen. The first time can take a minute…";
            // keep this window out of the screenshot during the test, so the AI sees what's behind it
            Session.HideFromCapture(this, true);
            try
            {
                var items = await StatusReader.TestAsync(S, Monitors.Primary().Bounds, CancellationToken.None);
                result.Foreground = Brushes.White;
                result.Text = items.Count == 0 ? "Nothing in progress was found on your main screen." : string.Join("\n", items.Select(StatusTracker.ShortLine));
            }
            catch (Exception e)
            {
                result.Foreground = AmberBrush;
                result.Text = e.Message;
            }
            if (_app.ActiveSession is null) Session.HideFromCapture(this, false);
            test.IsEnabled = true;
        };
        var tryBox = new StackPanel();
        tryBox.Children.Add(new TextBlock { Text = "Runs one check on your main screen, the same way it happens at night. This window is left out of the screenshot.", Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 10) });
        tryBox.Children.Add(test);
        tryBox.Children.Add(result);
        p.Children.Add(CardOf(tryBox));

        Group(p, "Checking");
        Row(p, "No flash, ever", "The screenshot is copied silently in full colour. Your screens stay dark the whole time; the bright desktop is only handed to the AI, never shown.",
            new TextBlock { Text = "Always on", Foreground = AmberBrush });
        Row(p, "Check every", "Each check reads a full-colour picture of the real desktop, not the dimmed or grey one you see.",
            Combo(new[] { ("1 minute", 1), ("5 minutes", 5), ("10 minutes", 10), ("15 minutes", 15) }, () => S.AiEveryMinutes, v => S.AiEveryMinutes = v));
        Row(p, "Screenshot quality", "Full sends every pixel. Balanced shrinks big screens to 1920 wide, which is much quicker without a graphics card.",
            Combo(new[] { ("Full quality", ScreenshotQuality.Full), ("Balanced", ScreenshotQuality.Balanced) }, () => S.AiQuality, v => S.AiQuality = v));
        var look = new WrapPanel();
        look.Children.Add(Check("Downloads", () => S.AiDownloads, v => S.AiDownloads = v));
        look.Children.Add(Check("Renders and exports", () => S.AiRenders, v => S.AiRenders = v));
        look.Children.Add(Check("Installs and updates", () => S.AiInstalls, v => S.AiInstalls = v));
        look.Children.Add(Check("Other progress bars", () => S.AiOther, v => S.AiOther = v));
        Row(p, "Look for", "Videos and music players are always ignored, even when left open.", look);
        Row(p, "Also show notes in Blackout", "Small and very dim, in the bottom corner.", Switch(() => S.AiInBlackout, v => S.AiInBlackout = v));
        Row(p, "Run on", "Graphics card uses Vulkan, which works with NVIDIA, AMD and Intel. Automatic falls back to the CPU if needed.",
            Combo(new[] { ("Automatic", AiHardware.Auto), ("Graphics card", AiHardware.GraphicsCard), ("CPU only", AiHardware.Cpu) }, () => S.AiRunOn, v => S.AiRunOn = v));
        Note(p, LlamaEngine.Describe(), LlamaEngine.Available ? Muted : AmberBrush);

        Group(p, "AI model");
        var list = new StackPanel();
        p.Children.Add(list);
        void Refresh()
        {
            list.Children.Clear();
            var all = ModelCatalog.BuiltIn.Concat(S.CustomModels.Select(r => new ModelInfo(r, ModelCatalog.DisplayName(r), r)));
            foreach (var m in all) list.Children.Add(ModelRow(m, Refresh));
        }
        Refresh();

        var custom = new TextBox { Width = 320, Text = "", ToolTip = "For example ggml-org/gemma-3-4b-it-GGUF" };
        var add = new Button { Content = "Add", Margin = new Thickness(8, 0, 0, 0) };
        add.Click += (_, _) =>
        {
            var repo = custom.Text.Trim();
            if (!ModelCatalog.IsValidRepo(repo) || S.CustomModels.Contains(repo) || ModelCatalog.BuiltIn.Any(b => b.Repo == repo)) return;
            S.CustomModels.Add(repo);
            Changed();
            custom.Text = "";
            Refresh();
        };
        Row(p, "Another model", "Any Hugging Face repo with a GGUF vision model and an mmproj file.",
            new StackPanel { Orientation = Orientation.Horizontal, Children = { custom, add } });
        Row(p, "Privacy", "Everything runs on this PC. Screenshots stay in memory, are never saved to disk and never sent anywhere. Only model downloads use the internet.", new TextBlock());
    }

    UIElement ModelRow(ModelInfo m, Action refresh)
    {
        bool installed = ModelStore.IsInstalled(m.Repo);
        bool inUse = installed && S.AiModel == m.Repo;
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = m.Name, FontSize = 14 });
        if (m.Recommended)
            title.Children.Add(new Border { Background = AmberBrush, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = "Recommended", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black } });
        var left = new StackPanel();
        left.Children.Add(title);
        var note = new TextBlock { Text = (installed ? ModelCatalog.Size(ModelStore.SizeOnDisk(m.Repo)) + " · " : "") + m.Note, FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
        left.Children.Add(note);

        var act = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (Downloads.TryGetValue(m.Repo, out var d))
        {
            var bar = new ProgressBar { Width = 140, Height = 4, Maximum = 100, Value = d.Pct, VerticalAlignment = VerticalAlignment.Center };
            var pct = new TextBlock { Text = d.Text, Width = 110, Margin = new Thickness(10, 0, 10, 0), Foreground = Muted, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var cancel = new Button { Content = "Cancel" };
            cancel.Click += (_, _) => d.Cts.Cancel();
            act.Children.Add(bar);
            act.Children.Add(pct);
            act.Children.Add(cancel);
        }
        else if (inUse)
        {
            act.Children.Add(new TextBlock { Text = "In use", Foreground = AmberBrush, VerticalAlignment = VerticalAlignment.Center });
        }
        else if (installed)
        {
            var use = new Button { Content = "Use" };
            use.Click += (_, _) => { S.AiModel = m.Repo; Changed(); refresh(); };
            var rm = new Button { Content = "Remove", Margin = new Thickness(8, 0, 0, 0) };
            rm.Click += (_, _) => { ModelStore.Remove(m.Repo); refresh(); };
            act.Children.Add(use);
            act.Children.Add(rm);
        }
        else
        {
            var get = new Button { Content = "Download" };
            get.Click += async (_, _) =>
            {
                var cts = new CancellationTokenSource();
                Downloads[m.Repo] = (cts, 0, "Starting…");
                refresh();
                try
                {
                    await ModelStore.DownloadAsync(m.Repo, (done, total) => Dispatcher.BeginInvoke(() =>
                    {
                        if (!Downloads.ContainsKey(m.Repo)) return;
                        double pctDone = total > 0 ? done * 100.0 / total : 0;
                        Downloads[m.Repo] = (cts, pctDone, $"{ModelCatalog.Size(done)} of {ModelCatalog.Size(total)}");
                        if (IsLoaded && _section == "AI status notes") refresh();
                    }), cts.Token);
                    if (!ModelStore.IsInstalled(S.AiModel)) { S.AiModel = m.Repo; Changed(); }
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    Log.Write("Download failed: " + e.Message);
                    MessageBox.Show(this, "The download didn't finish:\n" + e.Message + "\n\nPress Download again to carry on where it stopped.", "Lights Out");
                }
                Downloads.Remove(m.Repo);
                if (IsLoaded && _section == "AI status notes") refresh();
            };
            act.Children.Add(get);
        }

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(act, 1);
        left.Margin = new Thickness(0, 0, 16, 0);
        g.Children.Add(left);
        g.Children.Add(act);
        var card = CardOf(g);
        if (inUse) card.BorderBrush = AmberBrush;
        return card;
    }

    // ---------------- preview ----------------

    void Preview(StackPanel p)
    {
        double h = PageView.SheetWidth * 10 / 16;
        var sheet = new Grid { Width = PageView.SheetWidth, Height = h, Background = Brushes.Black, ClipToBounds = true };
        _previewDesk = SampleDesktop();
        sheet.Children.Add(_previewDesk);
        _preview = new PageView(h);
        sheet.Children.Add(_preview);
        var dim = new Rectangle { Fill = Brushes.Black, Tag = "dim" };
        sheet.Children.Add(dim);
        RefreshPreview();
        p.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(8), BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A))), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 4), Child = new Viewbox { Child = sheet, MaxHeight = 340, Stretch = Stretch.Uniform },
        });
        p.Children.Add(new TextBlock { Text = "Preview with a sample desktop and sample AI notes.", Foreground = Muted, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) });
    }

    void RefreshPreview()
    {
        if (_preview is null || _previewDesk is null) return;
        _preview.StopAnimations();
        _preview.SoundMuted = S.MuteSound;
        _preview.Apply(S);
        var sample = new StatusTracker();
        sample.Update(new[] { new StatusItem("download", "game_update.zip", 62, "about 2 h left"), new StatusItem("render", "night_city", 46, "about 1 h 10 m left") }, DateTime.Now);
        _preview.SetStatus(sample, null);
        _preview.StartAnimations();
        _previewDesk.Opacity = S.SeeThrough / 100.0;
        _previewDesk.Effect = null;
        _previewDesk.Background = S.DesktopLook == DesktopLook.EInk
            ? Freeze(new LinearGradientBrush(Color.FromRgb(0x6A, 0x6A, 0x66), Color.FromRgb(0x2A, 0x2A, 0x28), 60))
            : Freeze(new RadialGradientBrush(Color.FromRgb(0x5D, 0x8F, 0xF7), Color.FromRgb(0x0B, 0x1F, 0x63)));
        if (((Grid)_preview.Parent).Children.OfType<Rectangle>().FirstOrDefault() is { } dim) dim.Opacity = (100 - S.Brightness) / 100.0;
    }

    static Border SampleDesktop()
    {
        var c = new Canvas();
        void Win(double x, double y, double w, double h)
        {
            var r = new Border { Width = w, Height = h, Background = Freeze(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20))), CornerRadius = new CornerRadius(10),
                BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255))), BorderThickness = new Thickness(1) };
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            c.Children.Add(r);
        }
        Win(220, 140, 540, 170);
        Win(830, 250, 580, 220);
        var bar = new Border { Width = 1600, Height = 74, Background = Freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C))) };
        Canvas.SetTop(bar, 926);
        c.Children.Add(bar);
        return new Border { Child = c };
    }

    // ---------------- building blocks ----------------

    void Changed()
    {
        _app.SettingsChanged();
        RefreshPreview();
    }

    static void Group(StackPanel p, string text) =>
        p.Children.Add(new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 18, 0, 8) });

    static void Note(StackPanel p, string text, Brush? colour = null) =>
        p.Children.Add(new TextBlock { Text = text, Foreground = colour ?? Muted, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(2, 4, 0, 6) });

    static Border CardOf(UIElement child) => new()
    {
        Background = Card, BorderBrush = CardEdge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
        Padding = new Thickness(16, 13, 16, 13), Margin = new Thickness(0, 0, 0, 3), Child = child,
    };

    static void Row(StackPanel p, string title, string? desc, UIElement control)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200 });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Margin = new Thickness(0, 0, 20, 0), VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock { Text = title, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (desc is not null) left.Children.Add(new TextBlock { Text = desc, FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        if (control is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        g.Children.Add(left);
        g.Children.Add(control);
        p.Children.Add(CardOf(g));
    }

    CheckBox Switch(Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Style = (Style)_app.FindResource("Switch"), IsChecked = get() };
        c.Click += (_, _) => { set(c.IsChecked == true); Changed(); };
        return c;
    }

    CheckBox Check(string label, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Content = label, IsChecked = get(), Margin = new Thickness(0, 0, 16, 0) };
        c.Click += (_, _) => { set(c.IsChecked == true); Changed(); };
        return c;
    }

    Border Seg<T>((string Label, T Value)[] options, Func<T> get, Action<T> set)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        string group = Guid.NewGuid().ToString("N");
        foreach (var (label, value) in options)
        {
            var rb = new RadioButton { Style = (Style)_app.FindResource("Seg"), GroupName = group, Content = label, IsChecked = EqualityComparer<T>.Default.Equals(get(), value), Margin = new Thickness(1) };
            rb.Checked += (_, _) => { set(value); Changed(); };
            sp.Children.Add(rb);
        }
        return new Border
        {
            Child = sp, Background = Freeze(new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F))), CornerRadius = new CornerRadius(6),
            BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44))), BorderThickness = new Thickness(1), Padding = new Thickness(2),
        };
    }

    ComboBox Combo<T>((string Label, T Value)[] options, Func<T> get, Action<T> set)
    {
        var cb = new ComboBox { MinWidth = 220 };
        foreach (var (label, _) in options) cb.Items.Add(label);
        int idx = Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, get()));
        cb.SelectedIndex = Math.Max(0, idx);
        cb.SelectionChanged += (_, _) => { if (cb.SelectedIndex >= 0) { set(options[cb.SelectedIndex].Value); Changed(); } };
        return cb;
    }

    StackPanel Slider(int min, int max, Func<int> get, Action<int> set, string unit)
    {
        var val = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Text = get() + unit };
        var sl = new Slider { Minimum = min, Maximum = max, Value = get(), Width = 220, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
        sl.ValueChanged += (_, e) => { set((int)e.NewValue); val.Text = (int)e.NewValue + unit; Changed(); };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { sl, val } };
    }

    TextBox TimeBox(Func<string> get, Action<string> set)
    {
        var tb = new TextBox { Text = get(), Width = 90, TextAlignment = TextAlignment.Center };
        tb.LostFocus += (_, _) =>
        {
            if (ClockText.TryParseTime(tb.Text, out var t)) { set($"{t.Hours:00}:{t.Minutes:00}"); Changed(); }
            tb.Text = get();
        };
        tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keyboard.ClearFocus(); };
        return tb;
    }

    Swatch[] _swatches = Array.Empty<Swatch>();

    sealed class Swatch : Button { public string Hex = ""; }

    StackPanel Swatches()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var list = new List<Swatch>();
        foreach (var (hex, name) in new[] { ("#C9BBA3", "Warm paper"), ("#B8B8B2", "Soft grey"), ("#D39A55", "Amber"), ("#B5584A", "Deep red") })
        {
            var b = new Swatch
            {
                Hex = hex, Width = 28, Height = 28, Margin = new Thickness(4, 0, 4, 0), ToolTip = name, Cursor = Cursors.Hand,
                Template = SwatchTemplate(), Background = Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))),
            };
            b.Click += (_, _) => { S.TextColour = hex; Changed(); MarkSwatches(); };
            AutomationName(b, name);
            list.Add(b);
            sp.Children.Add(b);
        }
        _swatches = list.ToArray();
        MarkSwatches();
        return sp;
    }

    void MarkSwatches()
    {
        foreach (var s in _swatches)
            s.BorderBrush = s.Hex.Equals(S.TextColour, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Freeze(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)));
    }

    static ControlTemplate SwatchTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var e = new FrameworkElementFactory(typeof(Ellipse));
        e.SetBinding(Shape.FillProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        e.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        e.SetValue(Shape.StrokeThicknessProperty, 2.0);
        t.VisualTree = e;
        return t;
    }

    static void AutomationName(DependencyObject d, string name) => System.Windows.Automation.AutomationProperties.SetName(d, name);

    // shortcut recording
    Action<string>? _recording;
    Button? _recordButton;

    StackPanel ShortcutBox(Func<string> get, Action<string> set)
    {
        var key = new Border
        {
            Background = Freeze(new SolidColorBrush(Color.FromRgb(0x38, 0x38, 0x38))), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3, 8, 3),
            BorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A))), BorderThickness = new Thickness(1, 1, 1, 2),
            Child = new TextBlock { Text = get(), FontFamily = new FontFamily("Consolas"), FontSize = 12.5 }, VerticalAlignment = VerticalAlignment.Center,
        };
        var change = new Button { Content = "Change", Margin = new Thickness(10, 0, 0, 0) };
        change.Click += (_, _) =>
        {
            change.Content = "Press keys… (Esc to cancel)";
            _recordButton = change;
            _app.PauseHotkeys();   // so the old shortcut doesn't start the overlay while you choose
            _recording = v => { set(v); Changed(); _app.RegisterHotkeys(); Show(_section); };
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { key, change } };
    }

    void OnKeyForShortcut(object sender, KeyEventArgs e)
    {
        if (_recording is null) return;
        e.Handled = true;
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Escape) { _recording = null; if (_recordButton is not null) _recordButton.Content = "Change"; _app.RegisterHotkeys(); return; }
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var m = Keyboard.Modifiers;
        bool win = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);
        var hk = new Hotkey(win, m.HasFlag(ModifierKeys.Control), m.HasFlag(ModifierKeys.Alt), m.HasFlag(ModifierKeys.Shift), KeyInterop.VirtualKeyFromKey(k));
        if (!hk.HasModifier) return;   // needs Win, Ctrl or Alt so it can't fire while typing
        var done = _recording;
        _recording = null;
        done(hk.ToString());
    }

    static T Freeze<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
