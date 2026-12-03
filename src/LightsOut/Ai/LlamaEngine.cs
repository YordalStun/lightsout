using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LightsOut.Core;
using LightsOut.Platform;

namespace LightsOut.Ai;

/// <summary>
/// Runs llama.cpp's llama-server from the engine folder, only on this PC (127.0.0.1).
/// engine\vulkan works on NVIDIA, AMD and Intel graphics; engine\cpu is the fallback.
/// It is started when Lights Out turns on and closed when you wake the PC, so it never holds graphics memory during the day.
/// </summary>
internal sealed class LlamaEngine : IDisposable
{
    static readonly IntPtr Job = CreateKillOnCloseJob();

    Process? _proc;
    readonly Queue<string> _tail = new();

    public Uri? BaseUrl { get; private set; }
    public string Variant { get; private set; } = "";

    public static string? ServerPath(string variant)
    {
        var p = Path.Combine(Paths.Engine, variant, "llama-server.exe");
        return File.Exists(p) ? p : null;
    }

    public static bool Available => ServerPath("vulkan") is not null || ServerPath("cpu") is not null;

    public static string Describe()
    {
        bool v = ServerPath("vulkan") is not null, c = ServerPath("cpu") is not null;
        return v && c ? "Graphics card (Vulkan) and CPU engines found." : v ? "Graphics card (Vulkan) engine found." : c ? "CPU engine found." : "AI engine not found in the engine folder.";
    }

    public async Task StartAsync(string modelPath, string projPath, AiHardware hw, CancellationToken ct)
    {
        var order = hw switch
        {
            AiHardware.GraphicsCard => new[] { "vulkan" },
            AiHardware.Cpu => new[] { "cpu" },
            _ => new[] { "vulkan", "cpu" },
        };
        Exception? last = null;
        foreach (var v in order)
        {
            var exe = ServerPath(v) ?? (v == "cpu" && hw == AiHardware.Cpu ? ServerPath("vulkan") : null);
            if (exe is null) continue;
            try
            {
                await StartOneAsync(exe, v, modelPath, projPath, ct);
                return;
            }
            catch (OperationCanceledException) { Stop(); throw; }
            catch (Exception e)
            {
                last = e;
                Log.Write($"AI engine ({v}) failed: {e.Message}");
                Stop();
            }
        }
        throw last ?? new InvalidOperationException("The AI engine is missing from the engine folder.");
    }

    async Task StartOneAsync(string exe, string variant, string model, string proj, CancellationToken ct)
    {
        int port = FreePort();
        bool gpu = variant == "vulkan" && !exe.Contains(Path.DirectorySeparatorChar + "cpu" + Path.DirectorySeparatorChar);
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        foreach (var a in new[]
                 {
                     "-m", model, "--mmproj", proj, "--host", "127.0.0.1", "--port", port.ToString(),
                     "-c", "16384", "-ngl", gpu ? "999" : "0", "--parallel", "1",
                 })
            psi.ArgumentList.Add(a);

        _proc = Process.Start(psi) ?? throw new InvalidOperationException("Could not start the AI engine.");
        if (Job != IntPtr.Zero) Native.AssignProcessToJobObject(Job, _proc.Handle);
        try { _proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }   // your renders and downloads come first
        _proc.ErrorDataReceived += (_, e) => Keep(e.Data);
        _proc.OutputDataReceived += (_, e) => Keep(e.Data);
        _proc.BeginErrorReadLine();
        _proc.BeginOutputReadLine();

        BaseUrl = new Uri($"http://127.0.0.1:{port}/");
        Variant = variant;

        // wait for the model to load
        var until = DateTime.UtcNow.AddMinutes(4);
        while (DateTime.UtcNow < until)
        {
            ct.ThrowIfCancellationRequested();
            if (_proc.HasExited) throw new InvalidOperationException("The AI engine closed while loading: " + Tail());
            try
            {
                using var r = await ModelStore.Http.GetAsync(new Uri(BaseUrl, "health"), ct);
                if (r.StatusCode == HttpStatusCode.OK) { Log.Write($"AI engine ready ({variant})."); return; }
            }
            catch (HttpRequestException) { }
            await Task.Delay(500, ct);
        }
        throw new TimeoutException("The AI engine took too long to load the model.");
    }

    void Keep(string? line)
    {
        if (line is null) return;
        lock (_tail)
        {
            _tail.Enqueue(line);
            while (_tail.Count > 12) _tail.Dequeue();
        }
    }

    string Tail()
    {
        lock (_tail)
        {
            var sb = new StringBuilder();
            foreach (var l in _tail) sb.AppendLine(l);
            return sb.ToString().Trim();
        }
    }

    public bool Running => _proc is { HasExited: false };

    public void Stop()
    {
        try { if (_proc is { HasExited: false }) _proc.Kill(true); } catch { }
        _proc?.Dispose();
        _proc = null;
        BaseUrl = null;
    }

    public void Dispose() => Stop();

    static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    static IntPtr CreateKillOnCloseJob()
    {
        try
        {
            var job = Native.CreateJobObject(IntPtr.Zero, null);
            var info = new Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.Basic.LimitFlags = Native.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            Native.SetInformationJobObject(job, Native.JobObjectExtendedLimitInformation, ref info,
                (uint)Marshal.SizeOf<Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION>());
            return job;
        }
        catch { return IntPtr.Zero; }
    }
}
