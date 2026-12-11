using System.Text.Json;

namespace BetterTaskManager.Fluent.Services;

public sealed class AppSettings
{
    private static readonly string Folder = Environment.GetCommandLineArgs().Contains("--preview") ? Path.Combine(AppContext.BaseDirectory, "PreviewData") : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NaxTaskManager");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    /// <summary>Settings from before the rename to Nax-TaskManager; read once when no new file exists.</summary>
    private static readonly string LegacyFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BetterTaskManager", "fluent-settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public int RefreshIntervalMilliseconds { get; set; } = 1000;
    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";
    /// <summary>"System" (Windows display language), "en-US" or "de-DE". Takes effect on the next start.</summary>
    public string Language { get; set; } = "System";
    public string ProcessSortColumn { get; set; } = "Memory";
    public bool ProcessSortDescending { get; set; } = true;
    /// <summary>Network page: by app name by default, so rows do not move while traffic changes.</summary>
    public string NetworkSortColumn { get; set; } = "Name";
    public bool NetworkSortDescending { get; set; }
    public string? NetworkConnectionSortColumn { get; set; }
    public bool NetworkConnectionSortDescending { get; set; }
    /// <summary>History page: app list by data used, connection log newest first.</summary>
    public string HistoryAppSortColumn { get; set; } = "Data";
    public bool HistoryAppSortDescending { get; set; } = true;
    public string HistoryLogSortColumn { get; set; } = "Time";
    public bool HistoryLogSortDescending { get; set; } = true;
    public string DetailsSortColumn { get; set; } = "Name";
    public bool DetailsSortDescending { get; set; }
    public string DiskSortColumn { get; set; } = "Total";
    public bool DiskSortDescending { get; set; } = true;
    public string DiskFilesSortColumn { get; set; } = "Total";
    public bool DiskFilesSortDescending { get; set; } = true;
    public string StartupSortColumn { get; set; } = "Name";
    public bool StartupSortDescending { get; set; }
    /// <summary>Startup page section: Startup, Background or Tasks.</summary>
    public string StartupSection { get; set; } = "Startup";
    public string BackgroundSortColumn { get; set; } = "Name";
    public bool BackgroundSortDescending { get; set; }
    public bool ShowSystemBackgroundApps { get; set; }
    public string TasksSortColumn { get; set; } = "Name";
    public bool TasksSortDescending { get; set; }
    public bool ShowWindowsScheduledTasks { get; set; }
    /// <summary>Processes page: false shows the grouped "by app" layout, true the flat "all processes" layout.</summary>
    public bool ProcessFlatView { get; set; }
    /// <summary>The details card on the right of the Processes and Network pages.</summary>
    public bool ShowDetailsPane { get; set; } = true;
    /// <summary>The section the Performance page shows: Cpu, Memory or Tuning.</summary>
    public string PerformanceSection { get; set; } = "Memory";
    /// <summary>The user dismissed the limited-mode notice; do not show it again.</summary>
    public bool HideElevationNotice { get; set; }
    /// <summary>The user turned "Replace Windows Task Manager" on; used to notice when something removed it.</summary>
    public bool ReplaceTaskManagerWanted { get; set; }
    public Dictionary<string, double> ColumnWidths { get; set; } = new();
    /// <summary>Column order per table ("Processes.", "Details."), comma-separated; absent = default order.</summary>
    public Dictionary<string, string> ColumnOrder { get; set; } = new();
    public int WindowWidth { get; set; } = 1500;
    public int WindowHeight { get; set; } = 980;

    public static AppSettings Load()
    {
        try
        {
            if (Environment.GetCommandLineArgs().Contains("--preview") && !File.Exists(FilePath)) return new AppSettings();
            string path = File.Exists(FilePath) ? FilePath : LegacyFilePath;
            if (File.Exists(path))
            {
                return FromJson(Core.AtomicFile.ReadAllTextShared(path));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Corrupt or unreadable settings fall back to defaults.
        }
        return new AppSettings();
    }

    // JSON can contain null even for non-nullable properties; repair individual values, keeping other preferences.
    internal static AppSettings FromJson(string json)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        settings.ColumnWidths = (settings.ColumnWidths ?? []).Where(pair => double.IsFinite(pair.Value) && pair.Value > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        settings.ColumnOrder = (settings.ColumnOrder ?? []).Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        settings.RefreshIntervalMilliseconds = Math.Clamp(settings.RefreshIntervalMilliseconds, 250, 10000);
        settings.WindowWidth = Math.Clamp(settings.WindowWidth, 1024, 16384);
        settings.WindowHeight = Math.Clamp(settings.WindowHeight, 700, 16384);
        settings.Theme ??= "System";
        settings.Language ??= "System";
        settings.PerformanceSection ??= "Memory";
        settings.ProcessSortColumn ??= "Memory";
        settings.NetworkSortColumn ??= "Name";
        settings.HistoryAppSortColumn ??= "Data";
        settings.HistoryLogSortColumn ??= "Time";
        settings.DetailsSortColumn ??= "Name";
        settings.DiskSortColumn ??= "Total";
        settings.DiskFilesSortColumn ??= "Total";
        settings.StartupSortColumn ??= "Name";
        settings.StartupSection ??= "Startup";
        settings.BackgroundSortColumn ??= "Name";
        settings.TasksSortColumn ??= "Name";
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            Core.AtomicFile.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Settings are a convenience; never fail on exit because of them.
        }
    }
}

internal static class CrashLog
{
    public static void Write(Exception exception)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NaxTaskManager");
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder, "crash.log"), $"{DateTimeOffset.Now:O}\r\n{exception}\r\n\r\n");
        }
        catch
        {
            // Diagnostics must never hide the original failure.
        }
    }
}
