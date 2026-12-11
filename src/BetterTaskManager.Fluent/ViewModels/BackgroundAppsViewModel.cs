using System.Collections.ObjectModel;
using BetterTaskManager.Core.Startup;
using BetterTaskManager.Fluent.Controls;
using BetterTaskManager.Fluent.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace BetterTaskManager.Fluent.ViewModels;

/// <summary>Packaged Store and MSIX apps with Windows 11 per-app background execution permissions.</summary>
public sealed class BackgroundAppsViewModel : ObservableObject
{
    public const string SortName = "Name";
    public const string SortPublisher = "Publisher";
    public const string SortPermission = "Permission";
    public const string SortCapabilities = "Capabilities";

    private readonly AppSettings settings;
    private List<BackgroundApp> apps = new();
    private string summary = "";

    public BackgroundAppsViewModel(AppSettings settings)
    {
        this.settings = settings;
        if (settings.BackgroundSortColumn is not (SortName or SortPublisher or SortPermission or SortCapabilities))
        {
            settings.BackgroundSortColumn = SortName;
        }
        Layout = new ColumnLayout("BackgroundApps.", new Dictionary<string, double>
        {
            ["Name"] = 260, ["Publisher"] = 200, ["Permission"] = 180, ["Capabilities"] = 180
        }, settings.ColumnWidths, ["Publisher", "Permission", "Capabilities"], settings.ColumnOrder);
        BackgroundAppRow.SharedLayout = Layout;
    }

    public ColumnLayout Layout { get; }
    public ObservableCollection<BackgroundAppRow> Rows { get; } = new();
    public string Summary { get => summary; private set => Set(ref summary, value); }
    public string SortColumn => settings.BackgroundSortColumn;
    public bool SortDescending => settings.BackgroundSortDescending;
    public bool ShowSystemApps
    {
        get => settings.ShowSystemBackgroundApps;
        set => settings.ShowSystemBackgroundApps = value;
    }

    public bool HasLoaded { get; private set; }
    public int VisibleTotalCount => apps.Count(app => ShowSystemApps || !app.IsSystemPackage);

    public bool IsHiddenSystemPackage(string? packageFamily) =>
        !ShowSystemApps
        && !string.IsNullOrWhiteSpace(packageFamily)
        && apps.Any(app => app.IsSystemPackage && app.PackageFamilyName.Equals(packageFamily, StringComparison.OrdinalIgnoreCase));

    public Task LoadAsync(Func<string> currentSearch) => SearchableListLoader.LoadAsync(
        BackgroundApps.Read, currentSearch,
        (loaded, search) =>
        {
            apps = loaded;
            HasLoaded = true;
            Apply(search);
        });

    public void Apply(string search)
    {
        string query = search.Trim();
        List<BackgroundApp> pool = apps.Where(app => ShowSystemApps || !app.IsSystemPackage).ToList();
        IEnumerable<BackgroundApp> visible = pool.Where(app => query.Length == 0 ||
            app.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            app.Publisher.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            app.PackageFamilyName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            app.ExecutablePath.Contains(query, StringComparison.CurrentCultureIgnoreCase));

        IComparer<string> text = StringComparer.CurrentCultureIgnoreCase;
        Func<BackgroundApp, string> key = SortColumn switch
        {
            SortPublisher => app => app.Publisher,
            SortPermission => app => app.EffectivePermission switch
            {
                BackgroundAppPermission.Always => "0",
                BackgroundAppPermission.PowerOptimized => "1",
                _ => "2"
            },
            SortCapabilities => app => CapabilitiesSortKey(app),
            _ => app => app.DisplayName
        };

        var ordered = (SortDescending ? visible.OrderByDescending(key, text) : visible.OrderBy(key, text))
            .ThenBy(app => app.DisplayName, text).ToList();

        Rows.Clear();
        foreach (BackgroundApp app in ordered) Rows.Add(new BackgroundAppRow(app));

        int always = pool.Count(app => app.EffectivePermission == BackgroundAppPermission.Always);
        int optimized = pool.Count(app => app.EffectivePermission == BackgroundAppPermission.PowerOptimized);
        int never = pool.Count(app => app.EffectivePermission == BackgroundAppPermission.Never);
        string textSummary = Loc.F("BgApps_Summary", always, optimized, never);
        if (pool.Any(app => app.PolicyLock == BackgroundPolicyLock.GlobalUserDisabled))
        {
            textSummary += " · " + Loc.Get("BgApps_GlobalDisabledNote");
        }
        Summary = textSummary;
    }

    public void Sort(string column, string search)
    {
        settings.BackgroundSortDescending = settings.BackgroundSortColumn == column && !settings.BackgroundSortDescending;
        settings.BackgroundSortColumn = column;
        Apply(search);
    }

    private static string CapabilitiesSortKey(BackgroundApp app) =>
        (app.DeclaresBackgroundTasks ? "0" : "1") + (app.DeclaresComServer ? "0" : "1");
}

public sealed class BackgroundAppRow : RowSlot
{
    public BackgroundAppRow(BackgroundApp app)
    {
        App = app;
        Permission = FormatPermission(app.EffectivePermission);
        if (app.Locked) Permission += Loc.Get("Startup_ByPolicy");
        PermissionDetail = app.PolicyLock switch
        {
            BackgroundPolicyLock.ForcedAllow => Loc.Get("BgApps_PolicyForcedAllow"),
            BackgroundPolicyLock.ForcedDeny => Loc.Get("BgApps_PolicyForcedDeny"),
            BackgroundPolicyLock.GlobalUserDisabled => Loc.Get("BgApps_PolicyGlobalDisabled"),
            _ => null
        };
        Capabilities = FormatCapabilities(app);
        Icon = IconCache.Get(app.ExecutablePath);
    }

    public static ColumnLayout? SharedLayout { get; set; }
    public ColumnLayout Layout => SharedLayout!;

    public BackgroundApp App { get; }
    public string Name => App.DisplayName;
    public string Publisher => App.Publisher;
    public string Permission { get; }
    public string? PermissionDetail { get; }
    public string Capabilities { get; }
    public string Package => App.PackageFamilyName;
    public string DetailTooltip => App.ExecutablePath.Length > 0 ? App.ExecutablePath : App.PackageFamilyName;
    public ImageSource? Icon { get; }
    public double Opacity => App.EffectivePermission == BackgroundAppPermission.Never ? 0.6 : 1;

    public Brush StatusBrush => ThemeResources.GetBrush(
        BetterTaskManager.Fluent.App.Window?.Content as FrameworkElement,
        App.EffectivePermission switch
        {
            BackgroundAppPermission.Always => "StateGoodBrush",
            BackgroundAppPermission.PowerOptimized => "StateWarnBrush",
            _ => "StateIdleBrush"
        }) ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent);

    public static string FormatPermission(BackgroundAppPermission permission) => permission switch
    {
        BackgroundAppPermission.Always => Loc.Get("BgApps_Always"),
        BackgroundAppPermission.Never => Loc.Get("BgApps_Never"),
        _ => Loc.Get("BgApps_PowerOptimized")
    };

    private static string FormatCapabilities(BackgroundApp app)
    {
        if (app.DeclaresBackgroundTasks && app.DeclaresComServer) return Loc.Get("BgApps_CapBgAndCom");
        if (app.DeclaresBackgroundTasks) return Loc.Get("BgApps_CapBackground");
        if (app.DeclaresComServer) return Loc.Get("BgApps_CapCom");
        return Loc.Get("BgApps_CapRegistered");
    }

    public override string ToString() => $"{Name}, {Permission}";
}
