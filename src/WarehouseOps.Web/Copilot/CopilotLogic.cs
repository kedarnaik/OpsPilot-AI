using System.Text.RegularExpressions;

namespace WarehouseOps.Web.Copilot;

/// <summary>Pure helpers for the copilot: keyword retrieval, equipment detection, reference validation.</summary>
public static partial class CopilotLogic
{
    [GeneratedRegex(@"\bAMR-\d{3}\b", RegexOptions.IgnoreCase)]
    private static partial Regex EquipmentPattern();

    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "the","and","for","are","was","were","what","why","how","which","who","when","where","that","this","with","from","have","has",
        "should","would","could","show","tell","about","into","than","then","them","they","been","being","does","did","can","its","any",
        "all","first","most","recent","currently","now","normal","running","latest"
    };

    // Small synonym map so operator phrasing ("slower", "hot") reaches SOP wording. Deterministic, no ML.
    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.Ordinal)
    {
        ["slower"] = ["slow", "delay", "duration"], ["slow"] = ["delay", "duration"], ["delayed"] = ["delay", "slow"], ["delays"] = ["delay", "slow"],
        ["hot"] = ["temperature", "motor"], ["overheating"] = ["temperature", "motor"], ["temp"] = ["temperature"],
        ["stops"] = ["stop", "retry"], ["stopping"] = ["stop", "retry"], ["retries"] = ["retry", "stop"],
        ["battery"] = ["charge", "charging"], ["charge"] = ["battery", "charging"],
        ["motorTemperatureC"] = ["temperature", "motor"], ["vibrationIndex"] = ["vibration"], ["taskDurationSeconds"] = ["task", "duration", "slow", "delay"],
        ["stopRetryCount"] = ["stop", "retry"], ["batteryPercent"] = ["battery", "charging"]
    };

    public static string? ExtractEquipmentRef(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = EquipmentPattern().Match(text);
        return m.Success ? m.Value.ToUpperInvariant() : null;
    }

    public static IReadOnlySet<string> Tokens(string? text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return set;
        // split camelCase identifiers such as motorTemperatureC before lowercasing
        foreach (var raw in Regex.Split(text, @"[^A-Za-z0-9]+"))
        {
            if (raw.Length == 0) continue;
            if (Synonyms.TryGetValue(raw, out var direct)) foreach (var s in direct) set.Add(s);
            foreach (var part in Regex.Split(raw, @"(?<=[a-z])(?=[A-Z])"))
            {
                var t = part.ToLowerInvariant();
                if (t.Length < 3 || Stop.Contains(t)) continue;
                set.Add(t);
                if (Synonyms.TryGetValue(t, out var syn)) foreach (var s in syn) set.Add(s);
            }
        }
        return set;
    }

    /// <summary>Ranks documents by keyword overlap (title hits count triple). Returns only documents with a positive score.</summary>
    public static IReadOnlyList<(string Source, int Score)> Rank(IEnumerable<(string Source, string Title, string Content)> docs, string query, int take)
    {
        var q = Tokens(query);
        return docs.Select(d =>
            {
                var title = Tokens(d.Title); var body = Tokens(d.Content);
                return (d.Source, Score: q.Count(t => title.Contains(t)) * 3 + q.Count(t => body.Contains(t)));
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Source, StringComparer.Ordinal)
            .Take(take).ToList();
    }

    /// <summary>Keeps only references that exactly match a retrieved record id; returns what was dropped.</summary>
    public static (IReadOnlyList<string> Valid, IReadOnlyList<string> Dropped) FilterReferences(IEnumerable<string>? proposed, IReadOnlySet<string> allowedIds)
    {
        var valid = new List<string>(); var dropped = new List<string>();
        foreach (var r in (proposed ?? []).Select(x => x?.Trim() ?? "").Where(x => x.Length > 0).Distinct(StringComparer.Ordinal))
            (allowedIds.Contains(r) ? valid : dropped).Add(r);
        return (valid, dropped);
    }

    /// <summary>Neutralises text that came from stored records before it is placed in a prompt.</summary>
    public static string Sanitize(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var cleaned = new string(text.Where(c => !char.IsControl(c) || c == '\n' || c == ' ').ToArray())
            .Replace('<', '(').Replace('>', ')').Replace("```", "'''");
        cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();
        return cleaned.Length > maxLength ? cleaned[..maxLength] + "…" : cleaned;
    }
}
