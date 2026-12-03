using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LightsOut.Core;

namespace LightsOut.Ai;

/// <summary>Downloads AI models from Hugging Face into data\models, with resume and progress.</summary>
internal sealed class ModelStore
{
    public static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LightsOut/0.1");
        return c;
    }

    sealed record Installed(string Model, string Proj);

    public static string Folder(string repo) => Path.Combine(Paths.Models, ModelCatalog.FolderName(repo));

    /// <summary>The two files llama.cpp needs, if this model has been fully downloaded.</summary>
    public static (string Model, string Proj)? Files(string repo)
    {
        try
        {
            var f = Path.Combine(Folder(repo), "installed.json");
            if (!File.Exists(f)) return null;
            var i = JsonSerializer.Deserialize<Installed>(File.ReadAllText(f));
            if (i is null) return null;
            string m = Path.Combine(Folder(repo), i.Model), p = Path.Combine(Folder(repo), i.Proj);
            return File.Exists(m) && File.Exists(p) ? (m, p) : null;
        }
        catch { return null; }
    }

    public static bool IsInstalled(string repo) => Files(repo) is not null;

    public static long SizeOnDisk(string repo)
    {
        try { return new DirectoryInfo(Folder(repo)).EnumerateFiles().Sum(f => f.Length); } catch { return 0; }
    }

    /// <summary>Asks Hugging Face which files the repo has and picks the right two.</summary>
    public static async Task<(RemoteFile Model, RemoteFile Proj)> ResolveAsync(string repo, CancellationToken ct)
    {
        var url = $"https://huggingface.co/api/models/{repo}/tree/main";
        using var resp = await Http.GetAsync(url, ct);
        if ((int)resp.StatusCode == 404) throw new InvalidOperationException("That model wasn't found on Hugging Face.");
        resp.EnsureSuccessStatusCode();
        var items = await resp.Content.ReadFromJsonAsync<List<JsonElement>>(cancellationToken: ct) ?? new();
        var files = items
            .Where(e => e.TryGetProperty("type", out var t) && t.GetString() == "file")
            .Select(e => new RemoteFile(e.GetProperty("path").GetString() ?? "", e.TryGetProperty("size", out var s) ? s.GetInt64() : 0))
            .ToList();
        return ModelCatalog.PickFiles(files)
               ?? throw new InvalidOperationException("That repo doesn't have a vision model in GGUF format (it needs an mmproj file).");
    }

    /// <summary>Downloads both files. progress gets (bytes done, bytes total).</summary>
    public static async Task DownloadAsync(string repo, Action<long, long> progress, CancellationToken ct)
    {
        var (model, proj) = await ResolveAsync(repo, ct);
        var dir = Folder(repo);
        Directory.CreateDirectory(dir);
        long total = model.Size + proj.Size, done = 0;
        foreach (var f in new[] { proj, model })
        {
            long before = done;
            await DownloadFileAsync($"https://huggingface.co/{repo}/resolve/main/{f.Path}", Path.Combine(dir, Path.GetFileName(f.Path)), f.Size,
                d => progress(before + d, total), ct);
            done += f.Size;
        }
        File.WriteAllText(Path.Combine(dir, "installed.json"),
            JsonSerializer.Serialize(new Installed(Path.GetFileName(model.Path), Path.GetFileName(proj.Path))));
    }

    static async Task DownloadFileAsync(string url, string dest, long size, Action<long> progress, CancellationToken ct)
    {
        if (File.Exists(dest) && (size == 0 || new FileInfo(dest).Length == size)) { progress(size); return; }
        var part = dest + ".part";
        long have = File.Exists(part) ? new FileInfo(part).Length : 0;

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        if (have > 0 && resp.StatusCode != System.Net.HttpStatusCode.PartialContent) have = 0;   // server ignored the range: start again

        await using (var fs = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
        await using (var net = await resp.Content.ReadAsStreamAsync(ct))
        {
            var buf = new byte[1 << 20];
            long got = have, lastReport = 0;
            int n;
            while ((n = await net.ReadAsync(buf, ct)) > 0)
            {
                await fs.WriteAsync(buf.AsMemory(0, n), ct);
                got += n;
                if (got - lastReport > 4 << 20) { progress(got); lastReport = got; }
            }
            progress(got);
        }
        File.Move(part, dest, true);
    }

    public static void Remove(string repo)
    {
        try { Directory.Delete(Folder(repo), true); } catch (Exception e) { Log.Write("Remove model: " + e.Message); }
    }
}
