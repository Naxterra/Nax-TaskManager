using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Fluent.Controls;
using NaxTaskManager.Fluent.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;

namespace NaxTaskManager.Fluent.Views;

/// <summary>
/// Consolidated System workspace unifying Overview, CPU, Memory (with collapsible Tuning), and Disk under one slim
/// single-line header with segmented pills and an exception-based attention strip.
/// </summary>
public sealed class SystemPage : Page
{
    public const string OverviewSection = "Overview";
    public const string CpuSection = "Cpu";
    public const string MemorySection = "Memory";
    public const string TuningSection = "Tuning";
    public const string DiskSection = "Disk";

    private readonly Dictionary<string, ToggleButton> pills = new();
    private readonly Grid contentHost = new();
    private readonly InfoBar attentionBar = new()
    {
        Severity = InfoBarSeverity.Warning,
        IsClosable = false,
        IsOpen = false,
        Margin = new Thickness(24, 0, 24, 8)
    };
    private readonly TextBlock summaryText = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly SplitButton cleanupButton;

    private OverviewPage? overviewPage;
    private PerformancePage? performancePage;
    private DiskPage? diskPage;
    private string activeSection = OverviewSection;
    private bool switching;

    public SystemPage()
    {
        NavigationCacheMode = NavigationCacheMode.Required;
        summaryText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Slim single-line header
        var header = new Grid { Padding = new Thickness(24, 14, 24, 10), ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, MinWidth = 220 };
        titleRow.Children.Add(Ui.IconBadge("\uE80F", "Brand", 30));
        var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleBlock.Children.Add(new TextBlock { Text = Loc.Get("Nav_System"), FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        titleBlock.Children.Add(summaryText);
        titleRow.Children.Add(titleBlock);
        header.Children.Add(titleRow);

        var pillStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(24, 0, 0, 0) };
        AddPill(pillStrip, OverviewSection, Loc.Get("System_PillOverview"));
        AddPill(pillStrip, CpuSection, Loc.Get("Perf_SectionCpu"));
        AddPill(pillStrip, MemorySection, Loc.Get("Perf_SectionMemory"));
        AddPill(pillStrip, DiskSection, Loc.Get("System_PillDisk"));
        Grid.SetColumn(pillStrip, 1);
        header.Children.Add(pillStrip);

        var cleanupMenu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        foreach ((string kind, string key, string glyph) in new[] { ("Trim", "Perf_Trim", "\uE9F5"), ("Standby", "Perf_ClearStandby", "\uE81E"), ("System", "Perf_EmptyAll", "\uE7EF") })
        {
            var item = new MenuFlyoutItem { Text = Loc.Get(key), Icon = new FontIcon { Glyph = glyph } };
            if (kind != "Trim" && !App.Monitor.IsElevated)
            {
                item.IsEnabled = false;
                item.Text += Loc.Get("Cleanup_NeedsAdmin");
            }
            item.Click += async (_, _) => await TriggerCleanupAsync(kind);
            cleanupMenu.Items.Add(item);
        }
        cleanupButton = new SplitButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { new FontIcon { Glyph = "\uE74D", FontSize = 13 }, new TextBlock { Text = Loc.Get("Perf_FreeUp"), FontSize = 12 } }
            },
            Flyout = cleanupMenu,
            VerticalAlignment = VerticalAlignment.Center
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(cleanupButton, Loc.Get("Perf_FreeUp"));
        cleanupButton.Click += async (_, _) => await TriggerCleanupAsync(null);
        Grid.SetColumn(cleanupButton, 2);
        header.Children.Add(cleanupButton);

        root.Children.Add(header);

        // Exception-based attention strip (only opens when a real warning exists, e.g. kernel pool alert)
        var inspectMemoryBtn = new Button { Content = Loc.Get("Memory_Open") };
        inspectMemoryBtn.Click += (_, _) => ShowSection(MemorySection);
        attentionBar.ActionButton = inspectMemoryBtn;
        Grid.SetRow(attentionBar, 1);
        root.Children.Add(attentionBar);

        Grid.SetRow(contentHost, 2);
        root.Children.Add(contentHost);
        Content = root;

        string initial = App.Settings.SystemSection is OverviewSection or CpuSection or MemorySection or DiskSection
            ? App.Settings.SystemSection
            : OverviewSection;
        ShowSection(initial);

        Loaded += (_, _) =>
        {
            App.Monitor.Updated -= OnUpdated;
            App.Monitor.Updated += OnUpdated;
            if (App.Monitor.Latest is { } snap) OnUpdated(snap);
        };
        Unloaded += (_, _) => App.Monitor.Updated -= OnUpdated;
    }

    public string ActiveSection => activeSection;

    public void ShowSection(string section)
    {
        bool openTuning = section == TuningSection;
        string normalized = section switch
        {
            CpuSection => CpuSection,
            MemorySection or TuningSection => MemorySection,
            DiskSection => DiskSection,
            _ => OverviewSection
        };
        activeSection = normalized;
        App.Settings.SystemSection = normalized;

        switching = true;
        try
        {
            foreach (var (key, pill) in pills) pill.IsChecked = key == normalized;
        }
        finally
        {
            switching = false;
        }

        UIElement target;
        if (normalized == OverviewSection)
        {
            if (overviewPage is null)
            {
                overviewPage = new OverviewPage();
                overviewPage.SetEmbedded(true);
            }
            target = overviewPage;
        }
        else if (normalized == DiskSection)
        {
            if (diskPage is null)
            {
                diskPage = new DiskPage();
                diskPage.SetEmbedded(true);
            }
            target = diskPage;
        }
        else
        {
            if (performancePage is null)
            {
                performancePage = new PerformancePage();
                performancePage.SetEmbedded(true);
            }
            performancePage.ShowSection(openTuning ? PerformancePage.TuningSection : normalized);
            target = performancePage;
        }

        if (contentHost.Children.Count != 1 || !ReferenceEquals(contentHost.Children[0], target))
        {
            contentHost.Children.Clear();
            contentHost.Children.Add(target);
        }
    }

    public async Task TriggerCleanupAsync(string? kind)
    {
        ShowSection(MemorySection);
        if (performancePage is null) return;
        cleanupButton.IsEnabled = false;
        try
        {
            await performancePage.TriggerCleanupAsync(kind, XamlRoot);
        }
        finally
        {
            cleanupButton.IsEnabled = true;
        }
    }

    private void OnUpdated(MonitorSnapshot snapshot)
    {
        SystemSample s = snapshot.System;
        summaryText.Text = Loc.F("Design_OverviewSummary", Environment.MachineName, Format.Count(s.ProcessCount));

        KernelPoolService.Instance.Refresh(s.Memory);
        string? warning = KernelPoolService.Instance.WarningText();
        if (warning is not null && activeSection != MemorySection)
        {
            attentionBar.Title = Loc.Get("Kernel_WarningTitle");
            attentionBar.Message = warning;
            attentionBar.IsOpen = true;
        }
        else
        {
            attentionBar.IsOpen = false;
        }
    }

    private void AddPill(StackPanel panel, string tag, string label)
    {
        var pill = new ToggleButton
        {
            Content = label,
            Tag = tag,
            Padding = new Thickness(12, 5, 12, 6),
            CornerRadius = new CornerRadius(15),
            FontSize = 12
        };
        pill.Click += (_, _) =>
        {
            if (!switching) ShowSection(tag);
        };
        pills[tag] = pill;
        panel.Children.Add(pill);
    }
}
