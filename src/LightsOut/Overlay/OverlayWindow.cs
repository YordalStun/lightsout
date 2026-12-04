using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using LightsOut.Core;
using LightsOut.Platform;

namespace LightsOut.Overlay;

/// <summary>
/// One full-screen window per monitor. It is fully opaque and draws its own copy of the desktop behind
/// the page, so it can turn the desktop grey, slow it down, and never flash. It is hidden from screen
/// capture, so the copies (and the AI's screenshots) see the real desktop, not this window.
/// </summary>
internal sealed class OverlayWindow : Window
{
    public readonly Int32Rect Bounds;
    public readonly bool ShowsDesktop;
    public readonly bool ColourDesktop;
    public readonly PageView? Page;
    public bool CaptureExcluded { get; private set; }

    readonly Image _desktop = new() { Stretch = Stretch.Fill };
    readonly Image _wakeImage = new() { Stretch = Stretch.Fill, Opacity = 0 };
    readonly Rectangle _dim = new() { Fill = Brushes.Black, IsHitTestVisible = false };
    readonly Grid _content = new();
    readonly TextBlock _hint;
    WriteableBitmap? _bmp;
    readonly ScreenCapture _cap = new();
    byte[] _buf = Array.Empty<byte>();

    public OverlayWindow(Settings s, Int32Rect bounds, OverlayMode mode, bool showPage, bool primary)
    {
        Bounds = bounds;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        ShowActivated = primary;
        Title = "Lights Out";
        Cursor = System.Windows.Input.Cursors.None;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(_desktop, BitmapScalingMode.LowQuality);   // 1:1 copy, no smoothing needed

        bool night = mode == OverlayMode.NightPage;
        ShowsDesktop = night && (showPage ? s.SeeThrough > 0 : s.OtherScreens == OtherScreens.EInk);
        ColourDesktop = s.DesktopLook == DesktopLook.Colour;
        _desktop.Opacity = showPage ? s.SeeThrough / 100.0 : 0.16;
        _content.Children.Add(_desktop);

        if (showPage || (!night && primary))
        {
            Page = new PageView(PageView.SheetWidth * bounds.Height / Math.Max(1, bounds.Width)) { SoundMuted = s.MuteSound };
            Page.Apply(s, blackout: !night);
            _content.Children.Add(new Viewbox { Stretch = Stretch.Fill, Child = Page });
        }

        _hint = new TextBlock
        {
            Text = s.MouseWakes ? "Move the mouse or press any key to wake" : "Press any key to wake",
            Foreground = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)),
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 24),
            Opacity = 0,
        };
        if (!night && primary) _content.Children.Add(_hint);

        _dim.Opacity = night ? (100 - s.Brightness) / 100.0 : 0;
        _content.Children.Add(_dim);
        _content.Opacity = 0;

        var root = new Grid();
        root.Children.Add(_content);
        root.Children.Add(_wakeImage);
        Content = root;

        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) => FillScreen();
        // screens with different scaling (e.g. 150% and 100%): Windows rescales the window as it moves between them
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(FillScreen, DispatcherPriority.Background);
    }

    /// <summary>Exact pixel placement and "hide from capture", before the window is ever drawn.</summary>
    void Place()
    {
        var h = new WindowInteropHelper(this).Handle;
        var ex = (long)Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW));
        CaptureExcluded = Native.SetWindowDisplayAffinity(h, Native.WDA_EXCLUDEFROMCAPTURE);
        if (!CaptureExcluded) Log.Write("Could not hide the overlay from capture; the desktop behind the page is turned off.");
        // move onto the right screen first, then maximise there: Windows then sizes it for that screen's scaling
        MoveTo(h);
        WindowState = WindowState.Maximized;
    }

    /// <summary>Makes sure the window covers exactly its screen, and the page inside it does too.</summary>
    internal void FillScreen()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (Covers(h)) break;
            WindowState = WindowState.Normal;
            MoveTo(h);
            WindowState = WindowState.Maximized;
            UpdateLayout();
        }
        var r = WindowRect(h);
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        Log.Write($"Overlay {Bounds.Width}x{Bounds.Height} at {Bounds.X},{Bounds.Y}: window {r.Right - r.Left}x{r.Bottom - r.Top} at {r.Left},{r.Top}, " +
                  $"page {Math.Round(ActualWidth * scale)}x{Math.Round(ActualHeight * scale)} px at {scale * 100:0}% scaling");
    }

    /// <summary>True when both the window and what WPF draws inside it match the screen's pixels.</summary>
    bool Covers(IntPtr h)
    {
        var r = WindowRect(h);
        bool window = r.Left <= Bounds.X && r.Top <= Bounds.Y && r.Right >= Bounds.X + Bounds.Width && r.Bottom >= Bounds.Y + Bounds.Height;
        var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        bool inside = ActualWidth <= 0 || Math.Abs(ActualWidth * scale - (r.Right - r.Left)) < 4;
        return window && inside;
    }

    /// <summary>Pixel positions only mean real pixels when asked as per-monitor aware.</summary>
    void MoveTo(IntPtr h)
    {
        using var _ = new Monitors.PerMonitorScope();
        Native.SetWindowPos(h, Native.HWND_TOPMOST, Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, Native.SWP_NOACTIVATE);
    }

    static Native.RECT WindowRect(IntPtr h)
    {
        using var _ = new Monitors.PerMonitorScope();
        Native.GetWindowRect(h, out var r);
        return r;
    }

    public void KeepOnTop()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    public void FadeIn(int ms)
    {
        _content.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Math.Max(1, ms))));
        Page?.StartAnimations();
    }

    /// <summary>Runs on a worker thread: copies the desktop under this window and converts it.</summary>
    public bool GrabDesktop()
    {
        if (!CaptureExcluded || !_cap.Grab(Bounds)) return false;
        int need = ColourDesktop ? _cap.Width * _cap.Height * 4 : _cap.Width * _cap.Height;
        if (_buf.Length != need) _buf = new byte[need];
        if (ColourDesktop) _cap.WriteColour(_buf); else _cap.WriteEInk(_buf);
        return true;
    }

    /// <summary>On the UI thread: shows the last copy. Reuses one bitmap, so refreshing costs no new memory.</summary>
    public void PresentDesktop()
    {
        int w = _cap.Width, h = _cap.Height;
        if (w == 0) return;
        if (_bmp is null || _bmp.PixelWidth != w || _bmp.PixelHeight != h)
        {
            _bmp = new WriteableBitmap(w, h, 96, 96, ColourDesktop ? PixelFormats.Bgr32 : PixelFormats.Gray8, null);
            _desktop.Source = _bmp;
        }
        _bmp.WritePixels(new Int32Rect(0, 0, w, h), _buf, ColourDesktop ? w * 4 : w, 0);
    }

    public void ShowHint()
    {
        _hint.BeginAnimation(OpacityProperty, null);
        _hint.Opacity = 1;
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(1.5)) { BeginTime = TimeSpan.FromSeconds(6) };
        _hint.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// Wake: fades from the page to a fresh full-colour copy of the desktop, then closes. Because the
    /// last frame matches the real desktop, there is no jump when the window goes away.
    /// </summary>
    public void FadeOutAndClose(int ms)
    {
        Page?.StopAnimations();
        if (ms <= 0 || !CaptureExcluded || !_cap.Grab(Bounds)) { Close(); return; }
        _wakeImage.Source = _cap.ToColour();
        var a = new DoubleAnimation(1, TimeSpan.FromMilliseconds(ms));
        a.Completed += (_, _) => Close();
        _wakeImage.BeginAnimation(OpacityProperty, a);
    }
}
