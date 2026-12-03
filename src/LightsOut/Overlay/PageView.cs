using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LightsOut.Core;

namespace LightsOut.Overlay;

/// <summary>
/// The dark e-reader page. It is laid out on a 1600-wide sheet and scaled to the screen, so text keeps
/// the same proportions on any monitor. Built once per settings change; the clock updates once a minute.
/// </summary>
internal sealed class PageView : Grid
{
    public const double SheetWidth = 1600;
    static readonly FontFamily Literata = new(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Literata");
    static readonly FontFamily Sans = new("Segoe UI Variable Display, Segoe UI");
    static readonly Brush Amber = Frozen(Color.FromRgb(0xD9, 0xA3, 0x5B));
    static readonly ImageBrush Grain = MakeGrain();

    Settings _s = new();
    Brush _ink = Brushes.Wheat;
    readonly DustLayer _dust = new();
    readonly Grid _layout = new();
    readonly List<Action<DateTime>> _tickers = new();
    StackPanel? _notes;
    StatusTracker? _status;
    string? _problem;
    bool _blackout;

    public bool SoundMuted { get; set; } = true;

    public PageView(double height)
    {
        Width = SheetWidth;
        Height = height;
        ClipToBounds = true;
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
    }

    public void Apply(Settings s, bool blackout = false)
    {
        _s = s;
        _blackout = blackout;
        _ink = Frozen((Color)ColorConverter.ConvertFromString(s.TextColour));
        Children.Clear();
        _tickers.Clear();
        _layout.Children.Clear();

        if (!blackout)
        {
            Children.Add(new Border
            {
                Background = new RadialGradientBrush(Colors.Transparent, Color.FromArgb(0x88, 0, 0, 0))
                {
                    GradientOrigin = new Point(.5, .45), Center = new Point(.5, .45), RadiusX = 1.2, RadiusY = .9,
                    GradientStops = { new GradientStop(Colors.Transparent, .4), new GradientStop(Color.FromArgb(0x88, 0, 0, 0), 1) },
                },
            });
            if (s.PaperGrain) Children.Add(new Border { Background = Grain, Opacity = .06 });
        }

        Children.Add(_layout);
        if (blackout) BuildBlackout();
        else
        {
            switch (s.Layout)
            {
                case PageLayout.Story: BuildStory(); break;
                case PageLayout.ClockAndNotes: BuildNotes(); break;
                default: BuildBigClock(); break;
            }
        }

        if (!blackout && s.Dust)
        {
            _dust.Configure(s.DustAmount, ((SolidColorBrush)_ink).Color);
            Children.Add(_dust);
        }
        Tick(DateTime.Now);
        RenderNotes();
    }

    public void StartAnimations() { if (_s.Dust && !_blackout) _dust.Start(); }
    public void StopAnimations() => _dust.Stop();

    public void Tick(DateTime now)
    {
        foreach (var t in _tickers) t(now);
    }

    public void SetStatus(StatusTracker? t, string? problem)
    {
        _status = t;
        _problem = problem;
        RenderNotes();
    }

    // ---------- layouts ----------

    FontFamily Face => _s.Font == PageFont.Sans ? Sans : Literata;

    TextBlock Text(double size, double opacity = 1, bool italic = false, FontWeight? weight = null) => new()
    {
        FontFamily = Face,
        FontSize = size,
        Foreground = _ink,
        Opacity = opacity,
        FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
        FontWeight = weight ?? FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    TextBlock Clock(double size)
    {
        var tb = Text(size, 1, false, FontWeights.Light);
        tb.TextWrapping = TextWrapping.NoWrap;
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        Typography.SetNumeralStyle(tb, FontNumeralStyle.Lining);
        _tickers.Add(now =>
        {
            tb.Inlines.Clear();
            tb.Inlines.Add(new Run(ClockText.Time(now.Hour, now.Minute, _s.Use24Hour)));
            if (!_s.Use24Hour)
                tb.Inlines.Add(new Run(" " + ClockText.AmPm(now.Hour)) { FontSize = size * .22, FontStyle = FontStyles.Italic, Foreground = Fade(_ink, .7) });
        });
        return tb;
    }

    TimeSpan AlarmAt => ClockText.TryParseTime(_s.AlarmTime, out var t) ? t : new TimeSpan(7, 0, 0);
    string AlarmText => ClockText.Time(AlarmAt.Hours, AlarmAt.Minutes, _s.Use24Hour) + (_s.Use24Hour ? "" : " " + ClockText.AmPm(AlarmAt.Hours));
    string SleepLeft(DateTime now) => ClockText.Duration(ClockText.UntilNext(now, AlarmAt));

    DockPanel Frame(Func<DateTime, string> headLeft, Func<DateTime, string> headRight, Func<DateTime, string> footLeft, Func<DateTime, string> footRight)
    {
        var dock = new DockPanel { Margin = new Thickness(112, 58, 112, 58), LastChildFill = true };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
        var hl = Text(18.5, .55, true);
        var hr = Text(18.5, .55, true);
        DockPanel.SetDock(hr, Dock.Right);
        head.Children.Add(hr);
        head.Children.Add(hl);
        var headBox = new Border { BorderBrush = Fade(_ink, .2), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 14), Child = head };
        DockPanel.SetDock(headBox, Dock.Top);

        var foot = new DockPanel();
        var fl = Text(18.5, .55, true);
        var fr = Text(18.5, .55, true);
        DockPanel.SetDock(fr, Dock.Right);
        foot.Children.Add(fr);
        foot.Children.Add(fl);
        DockPanel.SetDock(foot, Dock.Bottom);

        dock.Children.Add(headBox);
        dock.Children.Add(foot);
        _tickers.Add(now =>
        {
            hl.Text = headLeft(now);
            hr.Text = headRight(now);
            fl.Text = footLeft(now);
            fr.Text = footRight(now);
        });
        _layout.Children.Add(dock);
        return dock;
    }

    void BuildBigClock()
    {
        var dock = Frame(
            now => _s.ShowDate ? ClockText.DayName(now) : "",
            _ => "Lights Out",
            _ => _s.ShowAlarm ? "Alarm " + AlarmText : "",
            now => _s.ShowAlarm ? SleepLeft(now) + " of sleep left" : "");

        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var clock = Clock(272);
        clock.HorizontalAlignment = HorizontalAlignment.Center;
        clock.Margin = new Thickness(0, 0, 0, 10);
        mid.Children.Add(clock);
        if (_s.ShowDate)
        {
            var date = Text(30, .8, true);
            date.HorizontalAlignment = HorizontalAlignment.Center;
            _tickers.Add(now => date.Text = ClockText.DateWords(now));
            mid.Children.Add(date);
        }
        var orn = Text(26, .4);
        orn.Text = "·   ·   ·";
        orn.HorizontalAlignment = HorizontalAlignment.Center;
        orn.Margin = new Thickness(0, 18, 0, 0);
        mid.Children.Add(orn);
        _notes = new StackPanel { Margin = new Thickness(0, 36, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 1100 };
        mid.Children.Add(_notes);
        dock.Children.Add(mid);
    }

    void BuildStory()
    {
        var dock = Frame(
            now => ClockText.Chapter(now.Hour),
            now => _s.ShowDate ? ClockText.DayName(now) : "",
            _ => "Lights Out",
            now => $"page {(now.Hour == 0 ? 24 : now.Hour)} of 24");

        var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(176, 0, 176, 40) };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var cap = Text(170, .85);
        cap.Foreground = Amber;
        cap.TextWrapping = TextWrapping.NoWrap;
        cap.Margin = new Thickness(0, -30, 18, 0);
        cap.VerticalAlignment = VerticalAlignment.Top;
        var body = Text(56, 1, false, FontWeights.Light);
        body.LineHeight = 76;
        body.Margin = new Thickness(0, 6, 0, 0);
        Grid.SetColumn(body, 1);
        row.Children.Add(cap);
        row.Children.Add(body);
        _tickers.Add(now =>
        {
            var s = ClockText.Sentence(now.Hour, now.Minute);
            cap.Text = s[..1];
            body.Text = s[1..];
        });
        mid.Children.Add(row);

        var small = Text(24, .6);
        small.Margin = new Thickness(0, 40, 0, 0);
        _tickers.Add(now => small.Text = ClockText.TimeWithSuffix(now.Hour, now.Minute, _s.Use24Hour) +
                                         (_s.ShowAlarm ? $" · alarm at {AlarmText}, {SleepLeft(now)} away" : ""));
        mid.Children.Add(small);
        _notes = new StackPanel { Margin = new Thickness(0, 30, 0, 0) };
        mid.Children.Add(_notes);
        dock.Children.Add(mid);
    }

    void BuildNotes()
    {
        var dock = Frame(
            now => _s.ShowDate ? ClockText.DayAndDate(now) : "",
            _ => "Lights Out",
            _ => "Lights Out",
            _ => $"Screens at {_s.Brightness}%");

        var g = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 60) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(752) });
        g.ColumnDefinitions.Add(new ColumnDefinition());

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        left.Children.Add(Clock(208));
        if (_s.ShowAlarm)
        {
            var d = Text(30, .75, true);
            d.Margin = new Thickness(0, 22, 0, 0);
            _tickers.Add(now => d.Text = $"{SleepLeft(now)} until your {AlarmText} alarm");
            left.Children.Add(d);
        }
        g.Children.Add(left);

        var right = new StackPanel();
        var rightBox = new Border
        {
            BorderBrush = Fade(_ink, .2), BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(48, 4, 0, 4),
            Child = right, Opacity = .85, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 0, 0),
        };
        Grid.SetColumn(rightBox, 1);
        var title = Text(18.5, .7, true);
        title.Text = "Tonight on this PC";
        title.Margin = new Thickness(0, 0, 0, 18);
        right.Children.Add(title);
        _notes = new StackPanel();
        right.Children.Add(_notes);
        var sound = Text(26);
        sound.Text = SoundMuted ? "Sound muted until morning." : "Sound is on.";
        sound.Margin = new Thickness(0, 0, 0, 18);
        right.Children.Add(sound);
        var wake = Text(26);
        wake.Text = _s.MouseWakes ? "Move the mouse or press any key to wake." : "Press any key to wake.";
        right.Children.Add(wake);
        g.Children.Add(rightBox);
        dock.Children.Add(g);
    }

    void BuildBlackout()
    {
        _notes = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(80, 0, 0, 80) };
        _layout.Children.Add(_notes);
    }

    // ---------- AI notes ----------

    void RenderNotes()
    {
        if (_notes is null) return;
        _notes.Children.Clear();
        if (!_s.AiEnabled || (_blackout && !_s.AiInBlackout)) return;
        var items = _status?.Current ?? (IReadOnlyList<StatusItem>)Array.Empty<StatusItem>();
        var finished = _status?.Finished ?? (IReadOnlyList<string>)Array.Empty<string>();

        if (_blackout)
        {
            foreach (var i in items)
                _notes.Children.Add(new TextBlock
                {
                    Text = StatusTracker.ShortLine(i), FontFamily = Face, FontSize = 21, Foreground = Frozen(Color.FromArgb(0x4D, 255, 255, 255)),
                    Margin = new Thickness(0, 0, 0, 6),
                });
            return;
        }

        string? stamp = _status?.CheckedAt is DateTime at ? $"Seen by AI at {ClockText.TimeWithSuffix(at.Hour, at.Minute, _s.Use24Hour)}" : null;
        if (items.Count == 0 && finished.Count == 0)
        {
            if (_status?.CheckedAt is null) return;   // first check not done yet: show nothing rather than a placeholder
        }

        switch (_s.Layout)
        {
            case PageLayout.Story:
            {
                var p = Text(26, .75, true);
                p.LineHeight = 42;
                var lines = items.Select(StatusTracker.StorySentence).Concat(finished.Select(f => $"{f} looks finished."));
                var text = string.Join(" ", lines);
                p.Text = text.Length > 0 ? text : "Nothing on the screen is still working.";
                _notes.Children.Add(p);
                break;
            }
            case PageLayout.ClockAndNotes:
                foreach (var i in items)
                {
                    var tb = Text(26);
                    tb.Margin = new Thickness(0, 0, 0, 18);
                    tb.Inlines.Add(new Run(StatusTracker.KindLabel(i.Kind) + " ") { FontWeight = FontWeights.SemiBold });
                    tb.Inlines.Add(new Run(i.Name + (i.Percent is double pc ? $", {Math.Round(pc)}%" : "") + (i.TimeLeft is not null ? $", {i.TimeLeft}" : "") + "."));
                    _notes.Children.Add(tb);
                }
                foreach (var f in finished)
                {
                    var tb = Text(26);
                    tb.Margin = new Thickness(0, 0, 0, 18);
                    tb.Text = $"{f} looks finished.";
                    _notes.Children.Add(tb);
                }
                if (items.Count == 0 && finished.Count == 0)
                {
                    var tb = Text(26);
                    tb.Margin = new Thickness(0, 0, 0, 18);
                    tb.Text = "Nothing on the screen is still working.";
                    _notes.Children.Add(tb);
                }
                break;
            default:
                foreach (var line in items.Select(StatusTracker.ShortLine).Concat(finished.Select(f => $"{f} looks finished")))
                {
                    var tb = Text(23, .75);
                    tb.TextAlignment = TextAlignment.Center;
                    tb.Text = line;
                    _notes.Children.Add(tb);
                }
                break;
        }

        if (stamp is not null)
        {
            var st = Text(17, .45, true);
            st.Text = stamp;
            st.Margin = new Thickness(0, 8, 0, _s.Layout == PageLayout.ClockAndNotes ? 22 : 0);
            if (_s.Layout == PageLayout.BigClock) st.TextAlignment = TextAlignment.Center;
            _notes.Children.Add(st);
        }
        if (_problem is not null && items.Count == 0)
        {
            var pr = Text(17, .45, true);
            pr.Text = "AI notes paused: " + _problem;
            _notes.Children.Add(pr);
        }
    }

    // ---------- helpers ----------

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    static Brush Fade(Brush b, double alpha)
    {
        var c = ((SolidColorBrush)b).Color;
        return Frozen(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B));
    }

    static ImageBrush MakeGrain()
    {
        const int n = 160;
        var px = new byte[n * n];
        new Random(7).NextBytes(px);
        var bmp = BitmapSource.Create(n, n, 96, 96, PixelFormats.Gray8, null, px, n);
        bmp.Freeze();
        var brush = new ImageBrush(bmp) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, n, n), ViewportUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }
}
