using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Fluent.Controls;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;

namespace NaxTaskManager.Fluent.Views;

/// <summary>
/// Unified System Bento dashboard (zero sub-tabs): 4 live KPI sparkline cards, Activity chart + Memory Footprint
/// (with collapsible Memory breakdown & tuning expander), and Storage Disks (with collapsible Active disk & file I/O
/// expander) + Top Applications (click to open App Inspector).
/// </summary>
public sealed class SystemPage : Page
{
    public const string OverviewSection = "Overview";
    public const string CpuSection = "Cpu";
    public const string MemorySection = "Memory";
    public const string TuningSection = "Tuning";
    public const string DiskSection = "Disk";

    private readonly StackPanel root = new() { Spacing = 14, Padding = new Thickness(24, 14, 24, 24) };
    private readonly ScrollViewer scroll;
    private readonly TextBlock summaryText = Text("", 12, secondary: true);
    private readonly SplitButton cleanupButton;
    private readonly InfoBar attentionBar = new() { Severity = InfoBarSeverity.Warning, IsClosable = false, IsOpen = false };

    // Row 1: 4 KPI tiles
    private readonly Grid kpiGrid = new() { ColumnSpacing = 12, RowSpacing = 12 };
    private readonly StatTile cpuTile = new(), memTile = new(), gpuOrNetTile = new(), diskTile = new();

    // Row 2: Activity + Memory Footprint
    private readonly Grid midGrid = new() { ColumnSpacing = 14, RowSpacing = 14 };
    private readonly TrendChart activityChart = new() { Height = 152, Filled = true };
    private readonly TextBlock cpuDetailText = Text("", 12, secondary: true);
    private readonly TextBlock memValue = Text("", 28, strong: true), memDetail = Text("", 12, secondary: true);
    private readonly Grid memCapacityBar = new() { Height = 10, ColumnSpacing = 2, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 8, 0, 10) };
    private readonly TextBlock availValue = Text("", 12, strong: true), commitValue = Text("", 12, strong: true), kernelValue = Text("", 12, strong: true);
    private readonly Border activityCard, memoryCard;

    // Row 3: Storage Disks + Top Applications
    private readonly Grid lowGrid = new() { ColumnSpacing = 14, RowSpacing = 14 };
    private readonly StackPanel diskRows = new() { Spacing = 4 };
    private readonly StackPanel appRows = new() { Spacing = 2 };
    private readonly Border disksCard, appsCard;

    // Collapsible deep expanders (lazy-loaded on expand so initial load stays instant and zero sub-tabs are needed)
    private readonly Expander memoryDeepExpander;
    private readonly Grid memoryDeepHost = new();
    private readonly Expander diskDeepExpander;
    private readonly Grid diskDeepHost = new();

    private PerformancePage? performancePage;
    private DiskPage? diskPage;
    private int layoutMode = -1;

    public SystemPage()
    {
        NavigationCacheMode = NavigationCacheMode.Required;

        // Top action row
        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(Ui.IconBadge("\uE80F", "Brand", 30));
        var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleBlock.Children.Add(Text(Loc.Get("Nav_System"), 20, strong: true));
        titleBlock.Children.Add(summaryText);
        titleRow.Children.Add(titleBlock);
        header.Children.Add(titleRow);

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
        Grid.SetColumn(cleanupButton, 1);
        header.Children.Add(cleanupButton);
        root.Children.Add(header);

        // Exception-based attention strip (only opens when kernel pool alert is active)
        var inspectMemoryBtn = new Button { Content = Loc.Get("Memory_Open") };
        inspectMemoryBtn.Click += (_, _) => ShowSection(MemorySection);
        attentionBar.ActionButton = inspectMemoryBtn;
        root.Children.Add(attentionBar);

        // Row 1: 4 KPI tiles
        ConfigureTile(cpuTile, "Tile_Cpu", "ChartCpuBrush", "Cpu", () => App.Window.ShowProcessesSorted(ProcessTree.SortCpu));
        ConfigureTile(memTile, "Tile_Memory", "ChartMemoryBrush", "Memory", () => ShowSection(MemorySection));
        ConfigureTile(gpuOrNetTile, "Tile_Gpu", "ChartGpuBrush", "Gpu", () => App.Window.ShowProcessesSorted(ProcessTree.SortGpu));
        ConfigureTile(diskTile, "Tile_Disk", "ChartDiskBrush", "Disk", () => ShowSection(DiskSection));
        root.Children.Add(kpiGrid);

        // Row 2: Activity chart (left 60%) + Memory Footprint (right 40%)
        var actStack = new StackPanel { Spacing = 10 };
        actStack.Children.Add(CardHeader(Loc.Get("Design_Activity"), Loc.Get("Design_LastSamples"), "\uE9D9", "Cpu"));
        activityChart.SetResourceReference(TrendChart.StrokeProperty, "ChartCpuBrush");
        activityChart.SetResourceReference(TrendChart.SecondStrokeProperty, "ChartMemoryBrush");
        actStack.Children.Add(activityChart);
        var actBottom = new Grid();
        actBottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actBottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        legend.Children.Add(Legend("CPU", "ChartCpuBrush"));
        legend.Children.Add(Legend(Loc.Get("Tile_Memory"), "ChartMemoryBrush"));
        actBottom.Children.Add(legend);
        cpuDetailText.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(cpuDetailText, 1);
        actBottom.Children.Add(cpuDetailText);
        actStack.Children.Add(actBottom);
        activityCard = Card(actStack);
        midGrid.Children.Add(activityCard);

        var memStack = new StackPanel { Spacing = 6 };
        memStack.Children.Add(Titled("\uE964", "Memory", Loc.Get("Design_MemoryFootprint")));
        var memTop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Bottom };
        memTop.Children.Add(memValue);
        memDetail.Margin = new Thickness(0, 0, 0, 5);
        memTop.Children.Add(memDetail);
        memStack.Children.Add(memTop);

        string[] segBrushes = ["ChartMemoryBrush", "MemoryModifiedBrush", "BrandBrush"];
        for (int i = 0; i < 3; i++)
        {
            memCapacityBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var seg = new Border();
            seg.SetResourceReference(Border.BackgroundProperty, segBrushes[i]);
            Grid.SetColumn(seg, i);
            memCapacityBar.Children.Add(seg);
        }
        memStack.Children.Add(memCapacityBar);
        memStack.Children.Add(Fact(Loc.Get("Design_Available"), availValue));
        memStack.Children.Add(Fact(Loc.Get("Design_Committed"), commitValue));
        memStack.Children.Add(Fact(Loc.Get("Kernel_Line"), kernelValue));
        memoryCard = Card(memStack);
        midGrid.Children.Add(memoryCard);
        root.Children.Add(midGrid);

        // Row 3: Storage Disks (left) + Top Applications (right)
        var diskStack = new StackPanel { Spacing = 8 };
        diskStack.Children.Add(Titled("\uEDA2", "Disk", Loc.Get("System_StorageDisks")));
        diskStack.Children.Add(DiskHeaderRow());
        diskStack.Children.Add(diskRows);
        disksCard = Card(diskStack);
        lowGrid.Children.Add(disksCard);

        var appsStack = new StackPanel { Spacing = 8 };
        var openProcs = new HyperlinkButton { Content = Loc.Get("Design_Open") + " " + Loc.Get("Nav_Processes"), Padding = new Thickness(0), FontSize = 12 };
        openProcs.Click += (_, _) => App.Window.NavigatePage("Processes", "");
        var appsHead = new Grid();
        appsHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        appsHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        appsHead.Children.Add(Titled("\uE9F5", "Brand", Loc.Get("Design_ResourceLeaders")));
        Grid.SetColumn(openProcs, 1);
        appsHead.Children.Add(openProcs);
        appsStack.Children.Add(appsHead);
        appsStack.Children.Add(appRows);
        appsCard = Card(appsStack);
        lowGrid.Children.Add(appsCard);
        root.Children.Add(lowGrid);

        // Collapsible deep expanders (zero sub-tabs!)
        memoryDeepExpander = new Expander
        {
            Header = Loc.Get("System_ExpandMemoryTuning"),
            Content = memoryDeepHost,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = false
        };
        memoryDeepExpander.Expanding += (_, _) => EnsurePerformanceLoaded(PerformancePage.MemorySection);
        root.Children.Add(memoryDeepExpander);

        diskDeepExpander = new Expander
        {
            Header = Loc.Get("System_ExpandDiskIo"),
            Content = diskDeepHost,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsExpanded = false
        };
        diskDeepExpander.Expanding += (_, _) => EnsureDiskLoaded();
        root.Children.Add(diskDeepExpander);

        scroll = new ScrollViewer
        {
            Content = root,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Content = scroll;

        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        Loaded += (_, _) =>
        {
            App.Monitor.Updated -= OnUpdated;
            App.Monitor.Updated += OnUpdated;
            if (App.Monitor.Latest is { } snap) OnUpdated(snap);
        };
        Unloaded += (_, _) =>
        {
            App.Monitor.Updated -= OnUpdated;
            foreach (StatTile tile in new[] { cpuTile, memTile, gpuOrNetTile, diskTile })
            {
                tile.SetResourceReference(Grid.BorderBrushProperty, "SurfaceStrokeBrush");
            }
        };
    }

    public void ShowSection(string section)
    {
        if (section is MemorySection or TuningSection)
        {
            EnsurePerformanceLoaded(section == TuningSection ? PerformancePage.TuningSection : PerformancePage.MemorySection);
            memoryDeepExpander.IsExpanded = true;
            if (section == TuningSection) performancePage?.ShowSection(PerformancePage.TuningSection);
            DispatcherQueue?.TryEnqueue(() => memoryDeepExpander.StartBringIntoView());
        }
        else if (section == DiskSection)
        {
            EnsureDiskLoaded();
            diskDeepExpander.IsExpanded = true;
            DispatcherQueue?.TryEnqueue(() => diskDeepExpander.StartBringIntoView());
        }
        else
        {
            scroll.ChangeView(null, 0, null, disableAnimation: true);
        }
    }

    public async Task TriggerCleanupAsync(string? kind)
    {
        EnsurePerformanceLoaded(PerformancePage.MemorySection);
        memoryDeepExpander.IsExpanded = true;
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

    private void EnsurePerformanceLoaded(string section)
    {
        if (performancePage is null)
        {
            performancePage = new PerformancePage();
            performancePage.SetEmbedded(true);
            memoryDeepHost.Children.Add(performancePage);
        }
        performancePage.ShowSection(section);
    }

    private void EnsureDiskLoaded()
    {
        if (diskPage is null)
        {
            diskPage = new DiskPage();
            diskPage.SetEmbedded(true);
            diskPage.MaxHeight = 640;
            diskDeepHost.Children.Add(diskPage);
        }
    }

    private void Arrange(double width)
    {
        int mode = width < 820 ? 0 : width < 1050 ? 1 : 2;
        if (layoutMode == mode) return;
        layoutMode = mode;

        kpiGrid.ColumnDefinitions.Clear();
        kpiGrid.RowDefinitions.Clear();
        int cols = mode == 0 ? 2 : 4;
        for (int i = 0; i < cols; i++) kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 4 / cols; i++) kpiGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < kpiGrid.Children.Count; i++)
        {
            Grid.SetColumn((FrameworkElement)kpiGrid.Children[i], i % cols);
            Grid.SetRow((FrameworkElement)kpiGrid.Children[i], i / cols);
        }

        ArrangePair(midGrid, memoryCard, mode == 0, 1.5);
        ArrangePair(lowGrid, appsCard, mode < 2, 1.15);
    }

    private static void ArrangePair(Grid grid, FrameworkElement second, bool stacked, double ratio)
    {
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(stacked ? 1 : ratio, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (stacked) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        else grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(second, stacked ? 1 : 0);
        Grid.SetColumn(second, stacked ? 0 : 1);
    }

    private void OnUpdated(MonitorSnapshot snapshot)
    {
        SystemSample s = snapshot.System;
        summaryText.Text = Loc.F("Design_OverviewSummary", Environment.MachineName, Format.Count(s.ProcessCount))
            + " · " + Loc.F("Design_Uptime", Format.Duration(s.Uptime));

        // Row 1 tiles
        cpuTile.Update(s.CpuSampled ? Format.WholePercent(s.CpuPercent) : "–", Loc.F("Design_LogicalCores", Environment.ProcessorCount), App.Monitor.CpuHistory, 100);
        memTile.Update(Format.WholePercent(s.Memory.LoadPercent), Loc.F("Tile_MemoryDetail", Format.Gigabytes(s.Memory.InUse), Format.Gigabytes(s.Memory.Total)), App.Monitor.MemoryHistory, 100);
        if (s.GpuAvailable)
        {
            string gpuSub = s.GpuDedicatedMemory is { } vram ? "VRAM: " + Format.Gigabytes(vram) : "";
            gpuOrNetTile.Caption = Loc.Get("Tile_Gpu");
            gpuOrNetTile.Update(Format.WholePercent(s.GpuPercent), gpuSub, App.Monitor.GpuHistory, 100);
        }
        else
        {
            gpuOrNetTile.Caption = Loc.Get("Tile_Download");
            gpuOrNetTile.Update(s.NetworkSampled ? Format.NetworkRate(s.NetworkReceiveBytesPerSecond) : "–", Loc.Get("Design_AllAdapters"), App.Monitor.ReceiveHistory, Math.Max(1024, App.Monitor.ReceiveHistory.Max()));
        }
        double read = s.Disks.Sum(d => d.ReadPerSecond), write = s.Disks.Sum(d => d.WritePerSecond);
        double diskMax = Math.Max(Math.Max(App.Monitor.DiskReadHistory.Max(), App.Monitor.DiskWriteHistory.Max()), 1048576);
        diskTile.Update(Format.ByteRate(read + write), Loc.F("Tile_DiskDetail", Format.ByteRate(read), Format.ByteRate(write)), App.Monitor.DiskReadHistory, diskMax, App.Monitor.DiskWriteHistory);

        // Row 2: Activity & Memory
        activityChart.Update(App.Monitor.CpuHistory, 100, App.Monitor.MemoryHistory);
        cpuDetailText.Text = Loc.F("Perf_CpuDetail", Format.Count(s.ProcessCount), Format.Count(s.ThreadCount), Format.Count(s.HandleCount), Environment.ProcessorCount, Format.Duration(s.Uptime));

        MemoryBreakdown m = s.Memory;
        memValue.Text = Format.Gigabytes(m.InUse);
        memDetail.Text = Loc.F("Design_MemoryTotal", Format.Gigabytes(m.Total));
        double totalBytes = Math.Max(1, m.Total);
        memCapacityBar.ColumnDefinitions[0].Width = new GridLength(Math.Max(0.5, m.InUse / totalBytes * 100), GridUnitType.Star);
        memCapacityBar.ColumnDefinitions[1].Width = new GridLength(Math.Max(0.2, m.Modified / totalBytes * 100), GridUnitType.Star);
        memCapacityBar.ColumnDefinitions[2].Width = new GridLength(Math.Max(0.5, m.Available / totalBytes * 100), GridUnitType.Star);
        availValue.Text = Format.Gigabytes(m.Available);
        commitValue.Text = Format.Gigabytes(m.CommitTotal) + " / " + Format.Gigabytes(m.CommitLimit);

        KernelPoolService.Instance.Refresh(m);
        kernelValue.Text = m.Detailed ? Format.Gigabytes(m.PagedPoolResident + m.NonpagedPool) : "–";
        string? warning = KernelPoolService.Instance.WarningText();
        if (warning is not null)
        {
            attentionBar.Title = Loc.Get("Kernel_WarningTitle");
            attentionBar.Message = warning;
            attentionBar.IsOpen = true;
        }
        else
        {
            attentionBar.IsOpen = false;
        }

        // Row 3: Disks
        int dIdx = 0;
        foreach (DiskSample disk in s.Disks)
        {
            if (dIdx == diskRows.Children.Count) diskRows.Children.Add(CreateDiskRow());
            var row = (Grid)diskRows.Children[dIdx++];
            string letters = disk.Volumes.Count > 0 ? string.Join(" ", disk.Volumes.Select(v => v.Letter)) : "";
            string label = letters.Length > 0 ? $"Disk {disk.Number} ({letters}) {disk.Model}".Trim() : $"Disk {disk.Number} {disk.Model}".Trim();
            string free = disk.Volumes.Count > 0
                ? string.Join(" · ", disk.Volumes.Select(v => $"{v.Letter} {Format.Gigabytes(v.Free)} / {Format.Gigabytes(v.Total)}"))
                : disk.Kind;
            ((TextBlock)row.Children[0]).Text = label;
            ((TextBlock)row.Children[1]).Text = Format.Percent(disk.ActivePercent);
            ((TextBlock)row.Children[2]).Text = Format.ByteRate(disk.ReadPerSecond);
            ((TextBlock)row.Children[3]).Text = Format.ByteRate(disk.WritePerSecond);
            ((TextBlock)row.Children[4]).Text = free;
        }
        while (diskRows.Children.Count > dIdx) diskRows.Children.RemoveAt(diskRows.Children.Count - 1);

        // Row 3: Top Applications (click opens App Inspector!)
        var leaders = snapshot.Processes.Where(p => p.Pid > 0)
            .GroupBy(ProcessTree.GroupKey, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Key = g.Key,
                Process = g.FirstOrDefault(p => !AppIdentityRules.IsEmbeddedHost(p)) ?? g.First(),
                Memory = g.Sum(p => p.PrivateWorkingSet),
                Cpu = g.Sum(p => p.CpuPercent),
                Count = g.Count()
            })
            .OrderByDescending(g => g.Memory)
            .Take(6);

        int aIdx = 0;
        foreach (var app in leaders)
        {
            if (aIdx == appRows.Children.Count) appRows.Children.Add(CreateAppRow());
            var btn = (Button)appRows.Children[aIdx++];
            var row = (Grid)btn.Content;
            ((Image)row.Children[0]).Source = IconCache.Get(app.Process.Path);
            ((TextBlock)row.Children[1]).Text = app.Process.DisplayName + (app.Count > 1 ? $" ({app.Count})" : "");
            ((TextBlock)row.Children[2]).Text = Format.Percent(app.Cpu);
            ((TextBlock)row.Children[3]).Text = Format.Memory(app.Memory);
            btn.Tag = (app.Process, app.Key);
        }
        while (appRows.Children.Count > aIdx) appRows.Children.RemoveAt(appRows.Children.Count - 1);
    }

    private void ConfigureTile(StatTile tile, string captionKey, string strokeBrush, string tone, Action click)
    {
        tile.Caption = Loc.Get(captionKey);
        tile.Tone = tone;
        tile.SetResourceReference(StatTile.StrokeProperty, strokeBrush);
        var btn = new Button
        {
            Content = tile,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
        };
        btn.PointerEntered += (_, _) => tile.BorderBrush = tile.Stroke;
        btn.PointerExited += (_, _) => tile.SetResourceReference(Grid.BorderBrushProperty, "SurfaceStrokeBrush");
        btn.Click += (_, _) =>
        {
            tile.SetResourceReference(Grid.BorderBrushProperty, "SurfaceStrokeBrush");
            click();
        };
        kpiGrid.Children.Add(btn);
    }

    private static Grid DiskHeaderRow()
    {
        var row = DiskRowGrid(24);
        string[] labels = [Loc.Get("System_PillDisk"), Loc.Get("System_DiskActive"), Loc.Get("System_DiskRead"), Loc.Get("System_DiskWrite"), Loc.Get("System_DiskFree")];
        for (int i = 0; i < labels.Length; i++)
        {
            var tb = Text(labels[i], 11, secondary: true);
            if (i is >= 1 and <= 3) tb.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tb, i);
            row.Children.Add(tb);
        }
        return row;
    }

    private static Grid CreateDiskRow()
    {
        var row = DiskRowGrid(32);
        for (int i = 0; i < 5; i++)
        {
            var tb = Text("", 12, strong: i == 0, secondary: i == 4);
            if (i is >= 1 and <= 3) tb.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tb, i);
            row.Children.Add(tb);
        }
        return row;
    }

    private static Grid DiskRowGrid(double height)
    {
        var row = new Grid { ColumnSpacing = 10, Height = height };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        return row;
    }

    private static Button CreateAppRow()
    {
        var row = new Grid { ColumnSpacing = 10, Height = 36 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        row.Children.Add(new Image { Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center });
        for (int i = 1; i <= 3; i++)
        {
            var tb = Text("", i == 1 ? 13 : 12, strong: i == 1, secondary: i == 2);
            if (i > 1) tb.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(tb, i);
            row.Children.Add(tb);
        }
        var btn = new Button
        {
            Content = row,
            Padding = new Thickness(8, 2, 8, 2),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
        };
        btn.Click += (_, _) =>
        {
            if (btn.Tag is ValueTuple<ProcessSample, string> target)
            {
                App.Window.InspectApp(target.Item1.Path, target.Item1.DisplayName, target.Item2);
            }
        };
        return btn;
    }

    private static TextBlock Text(string text, double size, bool strong = false, bool secondary = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = strong ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, secondary ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        return block;
    }

    private static Border Card(UIElement content)
    {
        var border = new Border { Child = content, Padding = new Thickness(16), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeBrush");
        return border;
    }

    private static Grid CardHeader(string title, string hint, string glyph, string tone)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(Titled(glyph, tone, title));
        var secondary = Text(hint, 11, secondary: true);
        Grid.SetColumn(secondary, 1);
        grid.Children.Add(secondary);
        return grid;
    }

    private static StackPanel Titled(string glyph, string tone, string title)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(Ui.IconBadge(glyph, tone, 24));
        row.Children.Add(Text(title, 14, strong: true));
        return row;
    }

    private static Ellipse Dot(string brush)
    {
        var dot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, brush);
        return dot;
    }

    private static StackPanel Legend(string label, string brush)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        panel.Children.Add(Dot(brush));
        panel.Children.Add(Text(label, 11, secondary: true));
        return panel;
    }

    private static Grid Fact(string label, TextBlock value)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.Children.Add(Text(label, 12, secondary: true));
        value.HorizontalAlignment = HorizontalAlignment.Right;
        row.Children.Add(value);
        return row;
    }
}
