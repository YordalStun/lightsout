using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LightsOut.Overlay;

/// <summary>
/// A few soft specks drifting upward. Runs at 20 frames a second (plenty for something this slow)
/// and only while switched on, so it costs almost nothing.
/// </summary>
internal sealed class DustLayer : FrameworkElement
{
    struct Mote { public double X, Y, R, A, Vx, Vy, Ph; }

    Mote[] _motes = Array.Empty<Mote>();
    readonly DispatcherTimer _timer;
    readonly Random _rnd = new(7);
    SolidColorBrush[] _brushes = Array.Empty<SolidColorBrush>();
    double _t;

    public DustLayer()
    {
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) =>
        {
            Step(0.05);
            InvalidateVisual();
        };
    }

    public void Configure(int count, Color colour)
    {
        _motes = new Mote[count];
        for (int i = 0; i < count; i++)
        {
            _motes[i] = new Mote
            {
                X = _rnd.NextDouble(), Y = _rnd.NextDouble(), R = .5 + _rnd.NextDouble() * 1.8, A = .08 + _rnd.NextDouble() * .3,
                Vx = (_rnd.NextDouble() - .5) * .0024, Vy = -(.0008 + _rnd.NextDouble() * .002), Ph = _rnd.NextDouble() * 6.28,
            };
        }
        // a handful of pre-made brushes instead of a new one per speck per frame
        _brushes = new SolidColorBrush[8];
        for (int i = 0; i < 8; i++)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * (i + 1) / 8.0 * .45), colour.R, colour.G, colour.B));
            b.Freeze();
            _brushes[i] = b;
        }
    }

    public void Start() { if (_motes.Length > 0) _timer.Start(); }
    public void Stop() => _timer.Stop();

    void Step(double dt)
    {
        _t += dt;
        for (int i = 0; i < _motes.Length; i++)
        {
            ref var m = ref _motes[i];
            m.X += (m.Vx + Math.Sin(_t / 4 + m.Ph) * .001) * dt;
            m.Y += m.Vy * dt;
            if (m.Y < -.02) { m.Y = 1.02; m.X = _rnd.NextDouble(); }
            if (m.X < -.02) m.X = 1.02;
            else if (m.X > 1.02) m.X = -.02;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, k = w / 1000;
        foreach (var m in _motes)
        {
            double a = m.A * (.6 + .4 * Math.Sin(_t / 1.8 + m.Ph));
            int idx = Math.Clamp((int)(a / .45 * 8), 0, 7);
            double r = m.R * k * 1.4;
            dc.DrawEllipse(_brushes[idx], null, new Point(m.X * w, m.Y * h), r, r);
        }
    }
}
