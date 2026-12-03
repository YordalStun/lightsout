using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LightsOut.Core;

public sealed record StatusItem(string Kind, string Name, double? Percent, string? TimeLeft);

/// <summary>
/// Turns the AI model's JSON answers into the short notes shown on the page, and works out
/// "time left" by comparing two checks when the screen itself doesn't show one.
/// </summary>
public sealed partial class StatusTracker
{
    sealed record Seen(double Percent, DateTime At);
    readonly Dictionary<string, Seen> _last = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<StatusItem> Current { get; private set; } = Array.Empty<StatusItem>();
    public IReadOnlyList<string> Finished { get; private set; } = Array.Empty<string>();
    public DateTime? CheckedAt { get; private set; }

    public const string Prompt =
        "This is a screenshot of a Windows desktop. List every task that is still in progress and shows its progress: " +
        "downloads, renders or exports, installs, updates, file copies, and any other progress bar. " +
        "Ignore videos, music, games, chats and anything that is not a task making progress. " +
        "For each task give: kind (download, render, install, update, copy or other), a short name (the file or app name), " +
        "percent done if shown, and the time left exactly as written on screen if shown. " +
        "Text like 'frame 1842 / 4000' or 'Sample 512/1024' is progress too: work out the percent from it. " +
        "Time left can be written as Remaining, ETA, or 'minutes left'. " +
        "If a bar has no number, estimate the percent from how full the bar is; only say 100 if it says done. " +
        "Each task once, even if several lines show it. " +
        "If nothing is in progress, return an empty list. Do not guess. Reply with JSON only.";

    public static readonly JsonObject Schema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["tasks"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["kind"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("download", "render", "install", "update", "copy", "other") },
                        ["name"] = new JsonObject { ["type"] = "string" },
                        ["percent"] = new JsonObject { ["type"] = new JsonArray("number", "null") },
                        ["time_left"] = new JsonObject { ["type"] = new JsonArray("string", "null") },
                    },
                    ["required"] = new JsonArray("kind", "name", "percent", "time_left"),
                },
            },
        },
        ["required"] = new JsonArray("tasks"),
    };

    /// <summary>Reads the model's reply. Copes with extra text or code fences around the JSON.</summary>
    public static List<StatusItem> Parse(string reply)
    {
        var list = new List<StatusItem>();
        if (string.IsNullOrWhiteSpace(reply)) return list;
        int a = reply.IndexOf('{'), b = reply.LastIndexOf('}');
        if (a < 0 || b <= a) return list;
        try
        {
            var root = JsonNode.Parse(reply[a..(b + 1)]);
            if (root?["tasks"] is not JsonArray tasks) return list;
            foreach (var t in tasks)
            {
                if (t is not JsonObject o) continue;
                string name = Clean(Str(o["name"])) ?? "";
                if (name.Length == 0) continue;
                string kind = (Str(o["kind"]) ?? "other").Trim().ToLowerInvariant();
                double? pct = Num(o["percent"]);
                if (pct is < 0 or > 100) pct = null;
                string? left = Clean(Str(o["time_left"]));
                // a time left has to contain a time: drop "Remaining", "35%" or "Copying new files"
                if (left is not null && (!left.Any(char.IsDigit) || Regex.IsMatch(left, @"^\s*[\d.]+\s*%\s*$"))) left = null;
                // a real task shows some progress: a part-done percent or a time left. Anything else is a guess.
                bool partDone = pct is > 0 and < 100;
                bool hasTime = left is not null && left.Any(c => c is >= '1' and <= '9');
                if (!partDone && !hasTime) continue;
                list.Add(new StatusItem(kind, name, pct, left));
            }
        }
        catch (JsonException) { }
        // the same task twice (e.g. a window and its taskbar preview) is shown once
        return list.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Take(6).ToList();
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.TryGetValue(out double d)) return d;
        if (v.TryGetValue(out string? s) && double.TryParse(s.Trim().TrimEnd('%'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out d)) return d;
        return null;
    }

    static string? Clean(string? s)
    {
        if (s is null) return null;
        s = Spaces().Replace(s, " ").Trim();
        return s.Length > 48 ? s[..47] + "…" : s;
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    public static bool Wanted(StatusItem i, Settings s) => i.Kind switch
    {
        "download" or "copy" => s.AiDownloads,
        "render" => s.AiRenders,
        "install" or "update" => s.AiInstalls,
        _ => s.AiOther,
    };

    /// <summary>Records a new check. Fills in time left from the change since the last check when the screen gave none.</summary>
    public void Update(IEnumerable<StatusItem> items, DateTime now)
    {
        var result = new List<StatusItem>();
        var seenNow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var i in items)
        {
            seenNow.Add(i.Name);
            var item = i;
            if (item.TimeLeft is null && item.Percent is double p && _last.TryGetValue(item.Name, out var prev))
            {
                double gained = p - prev.Percent, mins = (now - prev.At).TotalMinutes;
                if (gained > 0.05 && mins > 0.2)
                    item = item with { TimeLeft = "about " + ClockText.Duration(TimeSpan.FromMinutes((100 - p) / (gained / mins))) };
            }
            result.Add(item);
        }

        // something that was nearly done last time and has now gone has probably finished
        Finished = _last.Where(kv => !seenNow.Contains(kv.Key) && kv.Value.Percent >= 85).Select(kv => kv.Key).ToList();

        _last.Clear();
        foreach (var i in result)
            if (i.Percent is double p) _last[i.Name] = new Seen(p, now);

        Current = result;
        CheckedAt = now;
    }

    public void Reset()
    {
        _last.Clear();
        Current = Array.Empty<StatusItem>();
        Finished = Array.Empty<string>();
        CheckedAt = null;
    }

    public static string KindLabel(string kind) => kind switch
    {
        "download" => "Download",
        "render" => "Render",
        "install" => "Install",
        "update" => "Update",
        "copy" => "Copy",
        _ => "Progress",
    };

    /// <summary>"Download game_update.zip · 62% · about 2 h left"</summary>
    public static string ShortLine(StatusItem i)
    {
        var parts = new List<string> { $"{KindLabel(i.Kind)} {i.Name}" };
        if (i.Percent is double p) parts.Add($"{Math.Round(p)}%");
        if (i.TimeLeft is not null) parts.Add(LeftText(i.TimeLeft));
        return string.Join(" · ", parts);
    }

    /// <summary>"Your download of game_update.zip is 62% done, with about 2 h to go."</summary>
    public static string StorySentence(StatusItem i)
    {
        string what = i.Kind switch
        {
            "download" => $"Your download of {i.Name}",
            "render" => $"The render of {i.Name}",
            "install" => $"The install of {i.Name}",
            "update" => $"The {i.Name} update",
            "copy" => $"Copying {i.Name}",
            _ => i.Name,
        };
        string s = what + (i.Percent is double p ? $" is {Math.Round(p)}% done" : " is still going");
        if (i.TimeLeft is not null) s += ", with " + LeftText(i.TimeLeft).Replace(" left", "") + " to go";
        return s + ".";
    }

    static string LeftText(string left)
    {
        left = left.Trim();
        if (left.EndsWith("left", StringComparison.OrdinalIgnoreCase) || left.EndsWith("remaining", StringComparison.OrdinalIgnoreCase))
            return left;
        return left + " left";
    }
}
