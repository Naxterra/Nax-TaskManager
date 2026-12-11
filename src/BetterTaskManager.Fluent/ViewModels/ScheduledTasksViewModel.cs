using System.Collections.ObjectModel;
using BetterTaskManager.Core.Startup;
using BetterTaskManager.Fluent.Controls;
using BetterTaskManager.Fluent.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace BetterTaskManager.Fluent.ViewModels;

/// <summary>Windows Task Scheduler tasks that can launch apps and updaters outside standard Autostart.</summary>
public sealed class ScheduledTasksViewModel : ObservableObject
{
    public const string SortName = "Name";
    public const string SortTriggers = "Triggers";
    public const string SortStatus = "Status";
    public const string SortFolder = "Folder";

    private readonly AppSettings settings;
    private List<ScheduledTaskEntry> tasks = new();
    private string summary = "";

    public ScheduledTasksViewModel(AppSettings settings)
    {
        this.settings = settings;
        if (settings.TasksSortColumn is not (SortName or SortTriggers or SortStatus or SortFolder))
        {
            settings.TasksSortColumn = SortName;
        }
        Layout = new ColumnLayout("ScheduledTasks.", new Dictionary<string, double>
        {
            ["Name"] = 250, ["Triggers"] = 175, ["Status"] = 130, ["Folder"] = 200
        }, settings.ColumnWidths, ["Triggers", "Status", "Folder"], settings.ColumnOrder);
        ScheduledTaskRow.SharedLayout = Layout;
    }

    public ColumnLayout Layout { get; }
    public ObservableCollection<ScheduledTaskRow> Rows { get; } = new();
    public string Summary { get => summary; private set => Set(ref summary, value); }
    public string SortColumn => settings.TasksSortColumn;
    public bool SortDescending => settings.TasksSortDescending;
    public bool ShowWindowsTasks
    {
        get => settings.ShowWindowsScheduledTasks;
        set => settings.ShowWindowsScheduledTasks = value;
    }

    public int VisibleTotalCount => tasks.Count(task => ShowWindowsTasks || !task.IsWindowsTask);

    public Task LoadAsync(Func<string> currentSearch) => SearchableListLoader.LoadAsync(
        ScheduledTasks.Read, currentSearch,
        (loaded, search) =>
        {
            tasks = loaded;
            Apply(search);
        });

    public void Apply(string search)
    {
        string query = search.Trim();
        List<ScheduledTaskEntry> pool = tasks.Where(task => ShowWindowsTasks || !task.IsWindowsTask).ToList();
        IEnumerable<ScheduledTaskEntry> visible = pool.Where(task => query.Length == 0 ||
            task.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            task.Path.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            task.Author.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            task.Command.Contains(query, StringComparison.CurrentCultureIgnoreCase));

        IComparer<string> text = StringComparer.CurrentCultureIgnoreCase;
        Func<ScheduledTaskEntry, string> key = SortColumn switch
        {
            SortTriggers => task => ScheduledTaskRow.FormatTriggers(task.Triggers),
            SortStatus => task => task.Enabled ? (task.State == ScheduledTaskState.Running ? "0" : "1") : "2",
            SortFolder => task => task.Folder,
            _ => task => task.Name
        };

        var ordered = (SortDescending ? visible.OrderByDescending(key, text) : visible.OrderBy(key, text))
            .ThenBy(task => task.Name, text).ToList();

        Rows.Clear();
        foreach (ScheduledTaskEntry task in ordered) Rows.Add(new ScheduledTaskRow(task));

        int enabled = pool.Count(task => task.Enabled);
        int disabled = pool.Count - enabled;
        Summary = Loc.F("Tasks_Summary", enabled, disabled);
    }

    public void Sort(string column, string search)
    {
        settings.TasksSortDescending = settings.TasksSortColumn == column && !settings.TasksSortDescending;
        settings.TasksSortColumn = column;
        Apply(search);
    }
}

public sealed class ScheduledTaskRow : RowSlot
{
    public ScheduledTaskRow(ScheduledTaskEntry task)
    {
        Task = task;
        Triggers = FormatTriggers(task.Triggers);
        Status = task.State switch
        {
            ScheduledTaskState.Running => Loc.Get("Tasks_Running"),
            _ when task.Enabled => Loc.Get("Startup_Enabled"),
            _ => Loc.Get("Startup_Disabled")
        };
        StatusDetail = BuildScheduleDetail(task);
        RowTooltip = BuildRowTooltip(task);
        Icon = IconCache.Get(task.ExecutablePath);
    }

    public static ColumnLayout? SharedLayout { get; set; }
    public ColumnLayout Layout => SharedLayout!;

    public ScheduledTaskEntry Task { get; }
    public string Name => Task.Name;
    public string Triggers { get; }
    public string Status { get; }
    public string? StatusDetail { get; }
    public string Folder => Task.Folder;
    public string Command => Task.Command;
    public string RowTooltip { get; }
    public ImageSource? Icon { get; }
    public double Opacity => Task.Enabled ? 1 : 0.6;

    public Brush StatusBrush => ThemeResources.GetBrush(
        BetterTaskManager.Fluent.App.Window?.Content as FrameworkElement,
        Task.Enabled ? "StateGoodBrush" : "StateIdleBrush")
        ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    public static string FormatTriggers(IReadOnlyList<ScheduledTaskTriggerKind> triggers)
    {
        if (triggers.Count == 0) return Loc.Get("Tasks_TriggerManual");
        return string.Join(", ", triggers.Select(kind => kind switch
        {
            ScheduledTaskTriggerKind.Logon => Loc.Get("Tasks_TriggerLogon"),
            ScheduledTaskTriggerKind.Boot => Loc.Get("Tasks_TriggerBoot"),
            ScheduledTaskTriggerKind.Daily => Loc.Get("Tasks_TriggerDaily"),
            ScheduledTaskTriggerKind.Weekly => Loc.Get("Tasks_TriggerWeekly"),
            ScheduledTaskTriggerKind.Monthly => Loc.Get("Tasks_TriggerMonthly"),
            ScheduledTaskTriggerKind.Schedule => Loc.Get("Tasks_TriggerSchedule"),
            ScheduledTaskTriggerKind.Idle => Loc.Get("Tasks_TriggerIdle"),
            ScheduledTaskTriggerKind.Event => Loc.Get("Tasks_TriggerEvent"),
            ScheduledTaskTriggerKind.Registration => Loc.Get("Tasks_TriggerRegistration"),
            ScheduledTaskTriggerKind.SessionState => Loc.Get("Tasks_TriggerSession"),
            _ => Loc.Get("Tasks_TriggerOther")
        }));
    }

    private static string? BuildScheduleDetail(ScheduledTaskEntry task)
    {
        var lines = new List<string>(2);
        if (task.LastRunTime is { } last) lines.Add(Loc.F("Tasks_LastRun", last.ToString("g")));
        if (task.NextRunTime is { } next) lines.Add(Loc.F("Tasks_NextRun", next.ToString("g")));
        return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : null;
    }

    private static string BuildRowTooltip(ScheduledTaskEntry task)
    {
        var lines = new List<string>(3) { task.Path };
        if (task.Command.Length > 0) lines.Add(task.Command);
        if (task.Description.Length > 0) lines.Add(task.Description);
        return string.Join(Environment.NewLine, lines);
    }

    public override string ToString() => $"{Name}, {Status}";
}
