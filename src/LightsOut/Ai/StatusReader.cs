using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using LightsOut.Core;
using LightsOut.Platform;

namespace LightsOut.Ai;

/// <summary>
/// Every few minutes: copies each screen in full colour (silently, nothing is shown), asks the local model
/// what's in progress, and passes the notes to the page. Screenshots stay in memory only.
/// </summary>
internal sealed class StatusReader : IDisposable
{
    readonly Settings _s;
    readonly IReadOnlyList<Int32Rect> _screens;
    readonly LlamaEngine _engine = new();
    readonly ScreenCapture _cap = new();
    readonly StatusTracker _tracker = new();
    CancellationTokenSource? _cts;

    public event Action<StatusTracker>? Updated;
    public event Action<string>? Problem;

    public StatusReader(Settings s, IReadOnlyList<Int32Rect> screens)
    {
        _s = s;
        _screens = screens;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = RunAsync(_cts.Token);
    }

    async Task RunAsync(CancellationToken ct)
    {
        try
        {
            var files = ModelStore.Files(_s.AiModel);
            if (files is null) { Problem?.Invoke("No AI model downloaded yet."); return; }
            await _engine.StartAsync(files.Value.Model, files.Value.Proj, _s.AiRunOn, ct);
            while (!ct.IsCancellationRequested)
            {
                await CheckOnceAsync(ct);
                await Task.Delay(TimeSpan.FromMinutes(_s.AiEveryMinutes), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Write("AI notes stopped: " + e.Message);
            Problem?.Invoke(e.Message);
        }
        finally { _engine.Stop(); }
    }

    async Task CheckOnceAsync(CancellationToken ct)
    {
        var found = new List<StatusItem>();
        foreach (var r in _screens)
        {
            // grab + encode off the UI thread
            string? png = await Task.Run(() => Snapshot(r), ct);
            if (png is null) continue;
            try
            {
                found.AddRange(await AskAsync(_engine.BaseUrl!, png, ct));
            }
            catch (HttpRequestException e) { Log.Write("AI check failed: " + e.Message); }
        }
        _tracker.Update(found.Where(i => StatusTracker.Wanted(i, _s)), DateTime.Now);
        Updated?.Invoke(_tracker);
    }

    string? Snapshot(Int32Rect r)
    {
        if (!_cap.Grab(r)) return null;
        BitmapSource img = _cap.ToColour();
        if (_s.AiQuality == ScreenshotQuality.Balanced) img = ScreenCapture.Shrink(img, 1920);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return Convert.ToBase64String(ms.GetBuffer(), 0, (int)ms.Length);
    }

    /// <summary>Sends one screenshot to the local model and reads back the list of tasks.</summary>
    public static async Task<List<StatusItem>> AskAsync(Uri baseUrl, string pngBase64, CancellationToken ct) =>
        StatusTracker.Parse(await AskRawAsync(baseUrl, pngBase64, ct));

    /// <summary>The model's reply as text, before parsing.</summary>
    public static async Task<string> AskRawAsync(Uri baseUrl, string pngBase64, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["messages"] = new JsonArray(
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonArray(
                        new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = "data:image/png;base64," + pngBase64 } },
                        new JsonObject { ["type"] = "text", ["text"] = StatusTracker.Prompt }),
                }),
            ["temperature"] = 0,
            ["max_tokens"] = 500,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "tasks", ["schema"] = StatusTracker.Schema.DeepClone() },
            },
        };
        using var resp = await ModelStore.Http.PostAsync(new Uri(baseUrl, "v1/chat/completions"),
            new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadFromJsonAsync<JsonObject>(cancellationToken: ct);
        return json?["choices"]?[0]?["message"]?["content"]?.GetValue<string>() ?? "";
    }

    /// <summary>One check right now, used by the "Test on my screen" button in settings.</summary>
    public static async Task<List<StatusItem>> TestAsync(Settings s, Int32Rect screen, CancellationToken ct)
    {
        var files = ModelStore.Files(s.AiModel) ?? throw new InvalidOperationException("Download a model first.");
        using var engine = new LlamaEngine();
        await engine.StartAsync(files.Model, files.Proj, s.AiRunOn, ct);
        using var reader = new StatusReader(s, new[] { screen });
        string png = await Task.Run(() => reader.Snapshot(screen), ct) ?? throw new InvalidOperationException("Couldn't copy the screen.");
        return await AskAsync(engine.BaseUrl!, png, ct);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _engine.Stop();
    }
}
