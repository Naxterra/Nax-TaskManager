using System.IO;
using NaxTaskManager.Core.Monitoring;

namespace NaxTaskManager.Fluent.Services;

public enum CommandItemKind
{
    Action,
    App,
    Page
}

public sealed record CommandPaletteItem(
    string Id,
    string Title,
    string Subtitle,
    CommandItemKind Kind,
    string Glyph,
    string? TargetPath = null,
    string? GroupKey = null,
    string Keywords = "")
{
    public override string ToString() => Title;
}

/// <summary>
/// Pure query matcher for the global TitleBar Command Palette (Ctrl+K / Ctrl+F). Matches quick actions, workspaces,
/// running applications, and apps with saved firewall or memory rules without touching UI state.
/// </summary>
internal static class CommandPalette
{
    public static List<CommandPaletteItem> Search(
        string? query,
        IReadOnlyList<CommandPaletteItem> builtInCommands,
        IReadOnlyList<ProcessSample> processes,
        IEnumerable<string> rulePaths,
        int maxResults = 10)
    {
        string term = (query ?? "").Trim();
        var results = new List<CommandPaletteItem>(maxResults);

        if (term.Length == 0)
        {
            foreach (CommandPaletteItem item in builtInCommands.Take(Math.Min(8, maxResults)))
            {
                results.Add(item);
            }
            return results;
        }

        // 1. Matching commands / pages (up to 4)
        var matchedCommands = builtInCommands
            .Where(item => Matches(item.Title, term) || Matches(item.Subtitle, term) || Matches(item.Keywords, term))
            .OrderByDescending(item => StartsWith(item.Title, term))
            .Take(4);
        results.AddRange(matchedCommands);

        int remaining = maxResults - results.Count;
        if (remaining <= 0) return results;

        // 2. Matching running apps (grouped by executable path or process name)
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var appMatches = processes
            .Where(p => p.Pid > 0 && (Matches(p.DisplayName, term) || Matches(p.ImageName, term) || Matches(p.Company, term) || Matches(p.Path, term)))
            .GroupBy(p => !string.IsNullOrWhiteSpace(p.Path) ? p.Path : p.ImageName, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                ProcessSample lead = g.First();
                long mem = g.Sum(x => x.PrivateWorkingSet);
                double cpu = g.Sum(x => x.CpuPercent);
                return (Lead: lead, Count: g.Count(), Memory: mem, Cpu: cpu);
            })
            .OrderByDescending(x => StartsWith(x.Lead.DisplayName, term) || StartsWith(x.Lead.ImageName, term))
            .ThenByDescending(x => x.Memory)
            .Take(remaining);

        foreach (var match in appMatches)
        {
            string path = match.Lead.Path ?? "";
            if (path.Length > 0) seenPaths.Add(path);
            seenNames.Add(match.Lead.ImageName);
            string sub = match.Count > 1
                ? $"{match.Count} proc · {FormatBytesCompact(match.Memory)}"
                : FormatBytesCompact(match.Memory);
            if (!string.IsNullOrWhiteSpace(match.Lead.Company)) sub = $"{match.Lead.Company} · {sub}";
            results.Add(new CommandPaletteItem(
                Id: "app:" + (path.Length > 0 ? path : match.Lead.ImageName),
                Title: match.Lead.DisplayName,
                Subtitle: sub,
                Kind: CommandItemKind.App,
                Glyph: "\uE9F5",
                TargetPath: path.Length > 0 ? path : null,
                GroupKey: path.Length > 0 ? path : match.Lead.ImageName));
        }

        remaining = maxResults - results.Count;
        if (remaining <= 0) return results;

        // 3. Matching apps with saved rules that are not currently running
        foreach (string path in rulePaths)
        {
            if (remaining <= 0) break;
            if (string.IsNullOrWhiteSpace(path) || seenPaths.Contains(path)) continue;
            string name = Path.GetFileNameWithoutExtension(path);
            if (!Matches(name, term) && !Matches(path, term)) continue;
            seenPaths.Add(path);
            results.Add(new CommandPaletteItem(
                Id: "ruleapp:" + path,
                Title: name,
                Subtitle: path,
                Kind: CommandItemKind.App,
                Glyph: "\uE8D7",
                TargetPath: path));
            remaining--;
        }

        return results;
    }

    private static bool Matches(string? text, string term) =>
        !string.IsNullOrEmpty(text) && text.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static bool StartsWith(string? text, string term) =>
        !string.IsNullOrEmpty(text) && text.StartsWith(term, StringComparison.OrdinalIgnoreCase);

    private static string FormatBytesCompact(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024 * 1024):0.0} GB";
        if (bytes >= 1024L * 1024) return $"{bytes / (1024.0 * 1024):0} MB";
        if (bytes >= 1024L) return $"{bytes / 1024.0:0} KB";
        return $"{bytes} B";
    }
}
