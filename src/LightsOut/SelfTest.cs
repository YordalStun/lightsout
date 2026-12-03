using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LightsOut.Ai;
using LightsOut.Core;
using LightsOut.Overlay;
using LightsOut.Platform;
using LightsOut.UI;

namespace LightsOut;

/// <summary>
/// Automatic checks run by the GitHub build on a real Windows machine:
///   --selftest-screens &lt;desktop.png&gt; &lt;outDir&gt;
///       puts a sample desktop on screen, then saves pictures of every settings page and every overlay,
///       plus what the silent screen copy sees while the overlay is up (it should be the desktop, not the overlay).
///   --selftest-ai &lt;scenesDir&gt; &lt;expected.json&gt; &lt;outDir&gt; [model repo]
///       downloads the model, starts the engine and asks it about each sample desktop, then scores the answers.
/// </summary>
internal static class SelfTest
{
    public static async Task RunAsync(App app, string[] args)
    {
        bool ai = args[0].Equals("--selftest-ai", StringComparison.OrdinalIgnoreCase);
        string Arg(int i) => args.Length > i ? args[i] : "";
        string outDir = Arg(ai ? 3 : 2);
        if (outDir.Length == 0) outDir = Path.Combine(Paths.Data, "selftest");
        Directory.CreateDirectory(outDir);
        var log = new StringBuilder();
        try
        {
            if (ai) await AiAsync(app, Arg(1), Arg(2), outDir, Arg(4).Length > 0 ? Arg(4) : app.Settings.AiModel, log);
            else await ScreensAsync(app, Arg(1), outDir, log);
        }
        catch (Exception e)
        {
            log.AppendLine("FAILED: " + e);
        }
        File.WriteAllText(Path.Combine(outDir, args[0].TrimStart('-') + ".log"), log.ToString());
        app.Shutdown();
    }

    // ---------------- screenshots ----------------

    static async Task ScreensAsync(App app, string desktopPng, string outDir, StringBuilder log)
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        log.AppendLine($"Screen: {screen.Width} x {screen.Height}");

        // a sample desktop, so there is something realistic behind the overlay
        var desk = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.Black,
            Content = new Image { Source = new BitmapImage(new Uri(Path.GetFullPath(desktopPng))), Stretch = Stretch.Fill },
        };
        desk.SourceInitialized += (_, _) =>
            Native.SetWindowPos(new WindowInteropHelper(desk).Handle, IntPtr.Zero, screen.X, screen.Y, screen.Width, screen.Height, Native.SWP_SHOWWINDOW);
        desk.Show();
        await Wait(800);

        // settings window, every page
        var s = app.Settings;
        var win = new SettingsWindow(app) { Width = Math.Min(1060, screen.Width - 40), Height = Math.Min(860, screen.Height - 60) };
        win.Show();
        win.Activate();
        foreach (var section in new[] { "General", "Night Page", "Clock and alarm", "Screens", "Wake and shortcuts", "AI status notes", "Schedule" })
        {
            win.ShowSection(section);
            await Wait(900);
            var r = Native.FrameBounds(new WindowInteropHelper(win).Handle);
            Save(Grab(new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)), Path.Combine(outDir, $"settings-{Slug(section)}.png"));
            log.AppendLine("Saved settings page: " + section);
        }
        win.Close();
        await Wait(500);

        var sample = new StatusTracker();
        sample.Update(new[]
        {
            new StatusItem("download", "game_update.zip", 62, "2 hours left"),
            new StatusItem("render", "night_city", 46, "ETA 01:10:18"),
        }, DateTime.Now);

        var shots = new (string Name, OverlayMode Mode, Action<Settings> Set)[]
        {
            ("night-big-clock", OverlayMode.NightPage, x => { x.Layout = PageLayout.BigClock; }),
            ("night-story", OverlayMode.NightPage, x => { x.Layout = PageLayout.Story; }),
            ("night-clock-and-notes", OverlayMode.NightPage, x => { x.Layout = PageLayout.ClockAndNotes; }),
            ("night-12h-amber-dust", OverlayMode.NightPage, x => { x.Layout = PageLayout.BigClock; x.Use24Hour = false; x.TextColour = "#D39A55"; x.Dust = true; x.DustAmount = 90; }),
            ("night-colour-desktop-30", OverlayMode.NightPage, x => { x.Layout = PageLayout.ClockAndNotes; x.DesktopLook = DesktopLook.Colour; x.SeeThrough = 30; x.Font = PageFont.Sans; }),
            ("blackout", OverlayMode.Blackout, x => { x.AiInBlackout = true; }),
        };

        string baseline = JsonSerializer.Serialize(s, Settings.Json);
        foreach (var (name, mode, set) in shots)
        {
            var copy = JsonSerializer.Deserialize<Settings>(baseline, Settings.Json)!;
            set(copy);
            CopyInto(copy, s);
            app.StartSession(mode);
            var session = app.ActiveSession!;
            await Wait(1500);
            session.ShowNotes(sample);
            await Wait(1200);

            var ow = session.Windows.First(w => w.ShowActivated);
            Save(Render(ow), Path.Combine(outDir, $"overlay-{name}.png"));

            // what the silent screen copy sees while the overlay is up: it must be the sample desktop, not the page
            var seen = Grab(ow.Bounds);
            if (name == "night-big-clock") Save(seen, Path.Combine(outDir, "what-the-ai-sees.png"));
            double bright = Brightness(seen);
            log.AppendLine($"{name}: overlay hidden from capture = {ow.CaptureExcluded}, brightness of capture = {bright:0.00} (sample desktop is bright, the page is dark)");

            session.Wake();
            await Wait(800);
        }
        desk.Close();
    }

    static void CopyInto(Settings from, Settings to)
    {
        foreach (var p in typeof(Settings).GetProperties().Where(p => p.CanWrite)) p.SetValue(to, p.GetValue(from));
    }

    static BitmapSource Grab(Int32Rect r)
    {
        var cap = new ScreenCapture();
        if (!cap.Grab(r)) throw new InvalidOperationException("Screen copy failed");
        return cap.ToColour();
    }

    /// <summary>Draws the overlay window's contents the way it appears on screen (it can't be screen-captured, by design).</summary>
    static BitmapSource Render(Window w)
    {
        var root = (FrameworkElement)w.Content;
        var dpi = VisualTreeHelper.GetDpi(root);
        var bmp = new RenderTargetBitmap((int)Math.Round(root.ActualWidth * dpi.DpiScaleX), (int)Math.Round(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bmp.Render(dv);
        bmp.Freeze();
        return bmp;
    }

    static double Brightness(BitmapSource b)
    {
        var f = new FormatConvertedBitmap(b, PixelFormats.Gray8, null, 0);
        var px = new byte[f.PixelWidth * f.PixelHeight];
        f.CopyPixels(px, f.PixelWidth, 0);
        long sum = 0;
        for (int i = 0; i < px.Length; i += 7) sum += px[i];
        return sum / (px.Length / 7.0) / 255.0;
    }

    // ---------------- AI ----------------

    sealed record Expected(string Kind, string Name, double? Percent);

    static async Task AiAsync(App app, string scenesDir, string expectedFile, string outDir, string repo, StringBuilder log)
    {
        Directory.CreateDirectory(outDir);
        var expected = JsonSerializer.Deserialize<Dictionary<string, List<Expected>>>(File.ReadAllText(expectedFile),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        app.Settings.AiModel = repo;
        app.Settings.AiRunOn = AiHardware.Cpu;

        var sw = Stopwatch.StartNew();
        if (!ModelStore.IsInstalled(repo))
        {
            long lastLogged = 0;
            await ModelStore.DownloadAsync(repo, (done, total) =>
            {
                if (done - lastLogged > 256L << 20 || done == total) { lastLogged = done; log.AppendLine($"download {ModelCatalog.Size(done)} / {ModelCatalog.Size(total)}"); }
            }, CancellationToken.None);
        }
        log.AppendLine($"Model ready in {sw.Elapsed.TotalSeconds:0}s: {repo}");
        var files = ModelStore.Files(repo)!.Value;
        log.AppendLine($"Files: {Path.GetFileName(files.Model)}, {Path.GetFileName(files.Proj)}");

        using var engine = new LlamaEngine();
        sw.Restart();
        await engine.StartAsync(files.Model, files.Proj, AiHardware.Cpu, CancellationToken.None);
        log.AppendLine($"Engine started in {sw.Elapsed.TotalSeconds:0}s ({engine.Variant})");

        var md = new StringBuilder();
        md.AppendLine($"## {ModelCatalog.DisplayName(repo)}");
        md.AppendLine();
        md.AppendLine("| Scene | Expected | AI found | Score | Seconds |");
        md.AppendLine("| --- | --- | --- | --- | --- |");
        int got = 0, want = 0, extra = 0;
        var results = new List<object>();

        foreach (var png in Directory.GetFiles(scenesDir, "*.png").OrderBy(f => f))
        {
            string scene = Path.GetFileNameWithoutExtension(png);
            var exp = expected.TryGetValue(scene, out var e) ? e : new List<Expected>();
            sw.Restart();
            string raw;
            try { raw = await StatusReader.AskRawAsync(engine.BaseUrl!, Convert.ToBase64String(File.ReadAllBytes(png)), CancellationToken.None); }
            catch (Exception ex) { raw = "ERROR " + ex.Message; }
            double secs = sw.Elapsed.TotalSeconds;
            var items = StatusTracker.Parse(raw);

            var unmatched = items.ToList();
            int hits = 0;
            foreach (var x in exp)
            {
                var m = unmatched.FirstOrDefault(i => Matches(i, x));
                if (m is not null) { hits++; unmatched.Remove(m); }
            }
            got += hits;
            want += exp.Count;
            extra += unmatched.Count;
            string score = exp.Count == 0
                ? (items.Count == 0 ? "✅ nothing, correct" : $"❌ {items.Count} false")
                : $"{(hits == exp.Count && unmatched.Count == 0 ? "✅" : hits > 0 ? "🟡" : "❌")} {hits}/{exp.Count}" + (unmatched.Count > 0 ? $", {unmatched.Count} extra" : "");
            md.AppendLine($"| {scene} | {(exp.Count == 0 ? "nothing" : string.Join("<br>", exp.Select(x => $"{x.Kind} {x.Name} {x.Percent}%")))} | " +
                          $"{(items.Count == 0 ? "nothing" : string.Join("<br>", items.Select(StatusTracker.ShortLine)))} | {score} | {secs:0} |");
            results.Add(new { scene, seconds = secs, raw, items });
            log.AppendLine($"{scene}: {secs:0}s  {raw.Replace('\n', ' ')}");
        }
        md.AppendLine();
        md.AppendLine($"**Found {got} of {want} tasks, {extra} extra.** Screenshots sent at full 1920×1080, CPU only (no graphics card on the test machine).");
        File.WriteAllText(Path.Combine(outDir, "ai-report.md"), md.ToString());
        File.WriteAllText(Path.Combine(outDir, "ai-results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
    }

    static bool Matches(StatusItem i, Expected x)
    {
        bool kindOk = i.Kind == x.Kind || (x.Kind is "install" or "update" && i.Kind is "install" or "update") || (x.Kind is "download" or "copy" && i.Kind is "download" or "copy");
        bool nameOk = x.Name.Length == 0 || i.Name.Contains(x.Name, StringComparison.OrdinalIgnoreCase);
        bool pctOk = x.Percent is null || i.Percent is null || Math.Abs(i.Percent.Value - x.Percent.Value) <= 8;
        return (kindOk || (nameOk && x.Name.Length > 0)) && nameOk && pctOk;
    }

    // ---------------- helpers ----------------

    static Task Wait(int ms) => Task.Delay(ms);

    static string Slug(string s) => s.ToLowerInvariant().Replace(' ', '-');

    static void Save(BitmapSource b, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
