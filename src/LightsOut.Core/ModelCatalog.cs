namespace LightsOut.Core;

public sealed record ModelInfo(string Repo, string Name, string Note, bool Recommended = false);

public sealed record RemoteFile(string Path, long Size);

/// <summary>The AI models offered for download, and how to pick the right files from a Hugging Face repo.</summary>
public static class ModelCatalog
{
    public static readonly IReadOnlyList<ModelInfo> BuiltIn = new[]
    {
        new ModelInfo("ggml-org/Qwen2.5-VL-3B-Instruct-GGUF", "Qwen2.5-VL 3B", "Best at reading small numbers and text on screen.", true),
        new ModelInfo("ggml-org/SmolVLM2-2.2B-Instruct-GGUF", "SmolVLM2 2.2B", "Smallest download. Fine for simple progress bars, can miss small text."),
        new ModelInfo("ggml-org/gemma-3-4b-it-GGUF", "Gemma 3 4B", "Good all-rounder. Wants a graphics card to be quick."),
        new ModelInfo("ggml-org/Qwen2.5-VL-7B-Instruct-GGUF", "Qwen2.5-VL 7B", "Most accurate. Needs a graphics card with about 8 GB."),
    };

    public static string FolderName(string repo) => repo.Replace('/', '_');

    public static string DisplayName(string repo) =>
        BuiltIn.FirstOrDefault(m => m.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase))?.Name
        ?? repo.Split('/').Last().Replace("-GGUF", "", StringComparison.OrdinalIgnoreCase);

    static readonly string[] ModelQuants = { "Q4_K_M", "Q4_K_S", "Q5_K_M", "Q4_0", "Q8_0" };
    static readonly string[] ProjQuants = { "Q8_0", "F16", "BF16", "F32" };

    /// <summary>Chooses the main model file (a 4-bit one if there is one) and its vision projector ("mmproj").</summary>
    public static (RemoteFile Model, RemoteFile Proj)? PickFiles(IEnumerable<RemoteFile> files)
    {
        var ggufs = files.Where(f => f.Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase) && !f.Path.Contains('/')).ToList();
        var projs = ggufs.Where(f => IsProj(f.Path)).ToList();
        var models = ggufs.Where(f => !IsProj(f.Path) && !f.Path.Contains("-of-0", StringComparison.OrdinalIgnoreCase)).ToList();
        if (projs.Count == 0 || models.Count == 0) return null;

        var model = ByPreference(models, ModelQuants) ?? models.OrderBy(f => f.Size).First();
        var proj = ByPreference(projs, ProjQuants) ?? projs.OrderBy(f => f.Size).First();
        return (model, proj);
    }

    static bool IsProj(string path) => System.IO.Path.GetFileName(path).StartsWith("mmproj", StringComparison.OrdinalIgnoreCase);

    static RemoteFile? ByPreference(List<RemoteFile> files, string[] order)
    {
        foreach (var q in order)
        {
            var hit = files.Where(f => f.Path.Contains(q, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Size).FirstOrDefault();
            if (hit is not null) return hit;
        }
        return null;
    }

    public static bool IsValidRepo(string? repo) =>
        repo is not null && System.Text.RegularExpressions.Regex.IsMatch(repo.Trim(), @"^[A-Za-z0-9_.\-]+/[A-Za-z0-9_.\-]+$");

    public static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1 << 20):0} MB";
}
