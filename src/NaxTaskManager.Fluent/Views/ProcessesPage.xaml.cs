using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Core.Native;
using NaxTaskManager.Core.Startup;
using NaxTaskManager.Fluent.Controls;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace NaxTaskManager.Fluent.Views;

public sealed partial class ProcessesPage : Page
{
    private const string FirewallGlyph = "";

    private string? selectedKey;
    private (int Pid, long CreateTime)? flatSelectedKey;
    private bool restoringSelection;
    private bool flatMode;
    private readonly ColumnReorder groupedReorder, flatReorder;
    private readonly Button detailOpen, detailFirewall, detailRules, detailEnd, detailNetwork;
    private string? detailKey;
    private HistoryBuffer detailCpu = new(MonitorHost.HistoryLength), detailMemory = new(MonitorHost.HistoryLength);

    public ProcessesPage()
    {
        ViewModel = new ProcessesViewModel(App.Monitor, App.Settings);
        FlatViewModel = new DetailsViewModel(App.Monitor, App.Settings);
        InitializeComponent();
        Loaded += Page_Loaded;
        Unloaded += Page_Unloaded;
        groupedReorder = new ColumnReorder(GroupedHeader, ViewModel.Layout);
        flatReorder = new ColumnReorder(FlatHeader, FlatViewModel.Layout);
        ToolTipService.SetToolTip(CommitHeader, Loc.Get("Memory_CommitTooltip"));
        ToolTipService.SetToolTip(FlatCommitHeader, Loc.Get("Memory_CommitTooltip"));
        ToolTipService.SetToolTip(GpuMemoryHeader, Loc.Get("Memory_GpuTooltip"));
        ToolTipService.SetToolTip(FlatGpuMemoryHeader, Loc.Get("Memory_GpuTooltip"));
        flatMode = App.Settings.ProcessFlatView;
        ByAppMode.IsChecked = !flatMode;
        FlatMode.IsChecked = flatMode;
        ByAppMode.Content = Loc.F("Proc_ByAppCount", 0);
        FlatMode.Content = Loc.F("Proc_AllCount", 0);
        RulesOnlyPill.Content = Loc.Get("Processes_FilterRules");
        CpuTile.Caption = Loc.Get("Tile_Cpu");
        MemoryTile.Caption = Loc.Get("Tile_Memory");
        DiskTile.Caption = Loc.Get("Tile_Disk");
        NetworkTile.Caption = Loc.Get("Tile_Network");
        GpuTile.Caption = Loc.Get("Tile_Gpu");
        (CpuTile.Tone, MemoryTile.Tone, DiskTile.Tone, NetworkTile.Tone, GpuTile.Tone) = ("Cpu", "Memory", "Disk", "Receive", "Gpu");
        (Details.Tile1.Tone, Details.Tile2.Tone) = ("Cpu", "Memory");
        Details.Tile1.Caption = "CPU";
        Details.Tile1.SetResourceReference(StatTile.StrokeProperty, "ChartCpuBrush");
        Details.Tile2.Caption = Loc.Get("Memory_PrivateLabel");
        Details.Tile2.SetResourceReference(StatTile.StrokeProperty, "ChartMemoryBrush");
        detailOpen = Controls.DetailPane.ActionButton("\uE838", Loc.Get("Menu_OpenLocation"), OpenLocation_Click);
        detailFirewall = Controls.DetailPane.ActionButton("\uE785", Loc.Get("Firewall_Block"), Firewall_Click);
        detailRules = Controls.DetailPane.ActionButton("\uE8D7", Loc.Get("Rules_Menu"), (_, _) => { if (CurrentTarget() is { Path.Length: > 0 } target) App.Window.ShowRules(target.Path); });
        detailEnd = Controls.DetailPane.ActionButton("\uE711", Loc.Get("Proc_EndTask"), EndTask_Click);
        Controls.DetailPane.MakeDanger(detailEnd);
        detailNetwork = Controls.DetailPane.ActionButton("\uE968", Loc.Get("Workflow_Connections"), (_, _) => ShowNetwork());
        Details.SetActions([detailNetwork, detailOpen, detailFirewall, detailRules, detailEnd]);
        DetailsToggle.IsChecked = App.Settings.ShowDetailsPane;
        Details.Visibility = App.Settings.ShowDetailsPane ? Visibility.Visible : Visibility.Collapsed;
        ViewModel.Layout.PropertyChanged += (_, _) => UpdateTableWidth();
        FlatViewModel.Layout.PropertyChanged += (_, _) => UpdateTableWidth();
        ApplyMode();
        UpdateSortIndicators();
        UpdateFlatSortIndicators();
        SizeChanged += (_, _) => { PageCommands.MaxWidth = Math.Max(180, ActualWidth - 440); UpdateDetails(); };
        RowList.Loaded += (_, _) => { if (RowList.SelectedItem is { } item) RowList.ScrollIntoView(item); };
    }

    public ProcessesViewModel ViewModel { get; }
    public DetailsViewModel FlatViewModel { get; }

    /// <summary>Shows every app, largest first by <paramref name="column"/> (the Overview's tiles open this).</summary>
    public void ShowSorted(string column)
    {
        selectedKey = null;
        ViewModel.SortBy(column, descending: true);
        if (column == ProcessTree.SortCpu) FlatViewModel.SortBy(DetailsViewModel.SortCpu, descending: true);
        else if (column == ProcessTree.SortMemory) FlatViewModel.SortBy(DetailsViewModel.SortMemory, descending: true);
        UpdateSortIndicators();
        UpdateFlatSortIndicators();
        if (RowList.Items.Count > 0) RowList.ScrollIntoView(RowList.Items[0]);
        if (FlatList.Items.Count > 0) FlatList.ScrollIntoView(FlatList.Items[0]);
    }

    public void ShowProcess(ProcessSample process)
    {
        flatMode = false;
        App.Settings.ProcessFlatView = false;
        ByAppMode.IsChecked = true;
        FlatMode.IsChecked = false;
        ViewModel.RulesOnly = false;
        RulesOnlyPill.IsChecked = false;
        selectedKey = ProcessTree.GroupKey(process);
        ApplyMode();
        Refresh();
        if (RowList.SelectedItem is { } item) RowList.ScrollIntoView(item);
    }

    private void ShowNetwork()
    {
        if (CurrentTarget() is not { } target || App.Monitor.Latest is not { } snapshot) return;
        var keys = target.Processes.ToHashSet();
        if (snapshot.Processes.FirstOrDefault(p => keys.Contains(p.Key)) is { } process) App.Window.ShowAppNetwork(process);
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        // Loaded can arrive twice without Unloaded in between; never subscribe twice.
        App.Monitor.PauseChanged -= OnPauseChanged;
        App.Monitor.Updated -= OnUpdated;
        App.Monitor.SearchChanged -= Refresh;
        App.Monitor.FirewallChanged -= Refresh;
        App.Window.InspectorVisibilityChanged -= OnInspectorVisibilityChanged;
        App.Monitor.PauseChanged += OnPauseChanged;
        App.Monitor.Updated += OnUpdated;
        App.Monitor.SearchChanged += Refresh;
        App.Monitor.FirewallChanged += Refresh;
        App.Window.InspectorVisibilityChanged += OnInspectorVisibilityChanged;
        PauseButton.IsChecked = App.Monitor.Paused;
        DetailsToggle.IsChecked = App.Window.IsInspectorOpen;
        Refresh();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        App.Monitor.PauseChanged -= OnPauseChanged;
        App.Monitor.Updated -= OnUpdated;
        App.Monitor.SearchChanged -= Refresh;
        App.Monitor.FirewallChanged -= Refresh;
        App.Window.InspectorVisibilityChanged -= OnInspectorVisibilityChanged;
    }

    private void OnInspectorVisibilityChanged(bool open) => DetailsToggle.IsChecked = open;

    private void OnPauseChanged() => PauseButton.IsChecked = App.Monitor.Paused;

    private void OnUpdated(MonitorSnapshot snapshot) => Refresh();

    private void ModePill_Click(object sender, RoutedEventArgs e)
    {
        flatMode = ReferenceEquals(sender, FlatMode);
        ByAppMode.IsChecked = !flatMode;
        FlatMode.IsChecked = flatMode;
        App.Settings.ProcessFlatView = flatMode;
        detailKey = null;
        ApplyMode();
        Refresh();
    }

    private void RulesOnlyPill_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.RulesOnly = RulesOnlyPill.IsChecked == true;
        if (ViewModel.RulesOnly && flatMode)
        {
            flatMode = false;
            ByAppMode.IsChecked = true;
            FlatMode.IsChecked = false;
            App.Settings.ProcessFlatView = false;
            ApplyMode();
        }
        Refresh();
    }

    private void ApplyMode()
    {
        GroupedHeader.Visibility = RowList.Visibility = flatMode ? Visibility.Collapsed : Visibility.Visible;
        FlatHeader.Visibility = FlatList.Visibility = flatMode ? Visibility.Visible : Visibility.Collapsed;
        UpdateTableWidth();
    }

    private void UpdateTableWidth() =>
        TableHost.MinWidth = flatMode ? FlatViewModel.Layout.TableWidth : ViewModel.Layout.TableWidth;

    private void List_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Delete || CurrentTarget() is null) return;
        e.Handled = true;
        _ = EndSelectedAsync(entireTree: false);
    }

    private void Refresh()
    {
        if (flatMode)
        {
            FlatViewModel.Refresh();
            RestoreFlatSelection();
        }
        else
        {
            ViewModel.Refresh();
            RestoreSelection();
        }
        UpdateSummary();
        UpdateTiles();
        UpdateCommands();
        UpdateDetails();
    }

    private void DetailsToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = DetailsToggle.IsChecked == true;
        App.Settings.ShowDetailsPane = open;
        detailKey = null;
        if (open)
        {
            if (CurrentTarget() is { } target) InspectTarget(target);
            else DetailsToggle.IsChecked = App.Window.IsInspectorOpen;
        }
        else
        {
            App.Window.CloseInspector();
        }
    }

    private void InspectTarget(Target target)
    {
        string key = flatMode && FlatList.SelectedItem is DetailSlot flatSlot
            ? $"pid:{flatSlot.Key.Pid}:{flatSlot.Key.CreateTime}"
            : "group:" + selectedKey;
        detailKey = key;
        if (flatMode)
        {
            App.Window.InspectApp(target.Path, target.Name, groupKey: null, explicitProcesses: target.Processes);
        }
        else
        {
            App.Window.InspectApp(target.Path, target.Name, groupKey: selectedKey, explicitProcesses: target.Processes);
        }
    }

    /// <summary>Syncs the universal App Inspector when open; the narrow legacy DetailPane stays collapsed.</summary>
    private void UpdateDetails()
    {
        Details.Visibility = Visibility.Collapsed;
        Target? target = CurrentTarget();
        if (App.Window.IsInspectorOpen && target is not null)
        {
            string key = flatMode && FlatList.SelectedItem is DetailSlot flatSlot
                ? $"pid:{flatSlot.Key.Pid}:{flatSlot.Key.CreateTime}"
                : "group:" + selectedKey;
            if (key != detailKey) InspectTarget(target);
        }
        else if (target is null)
        {
            detailKey = null;
        }
    }

    /// <summary>The strip under the title: totals with the last minute as sparklines.</summary>
    private void UpdateTiles()
    {
        if (App.Monitor.Latest is not { } snapshot) return;
        SystemSample system = snapshot.System;
        MonitorHost monitor = App.Monitor;
        CpuTile.Update(Format.WholePercent(system.CpuPercent), Loc.F("Tile_Processes", Format.Count(system.ProcessCount)), monitor.CpuHistory, 100);
        string memoryDetail = Loc.F("Tile_MemoryDetail", Format.Gigabytes(system.Memory.InUse), Format.Gigabytes(system.Memory.Total));
        MemoryTile.Update(Format.WholePercent(system.Memory.LoadPercent), memoryDetail, monitor.MemoryHistory, 100);
        double read = system.Disks.Sum(disk => disk.ReadPerSecond), write = system.Disks.Sum(disk => disk.WritePerSecond);
        double diskMax = Math.Max(Math.Max(monitor.DiskReadHistory.Max(), monitor.DiskWriteHistory.Max()), 1048576);
        DiskTile.Update(Format.ByteRate(read + write), Loc.F("Tile_DiskDetail", Format.ByteRate(read), Format.ByteRate(write)), monitor.DiskReadHistory, diskMax, monitor.DiskWriteHistory);
        double networkMax = Math.Max(Math.Max(monitor.ReceiveHistory.Max(), monitor.SendHistory.Max()), 131072);
        NetworkTile.Update("↓ " + Format.NetworkRate(system.NetworkReceiveBytesPerSecond), "↑ " + Format.NetworkRate(system.NetworkSendBytesPerSecond), monitor.ReceiveHistory, networkMax, monitor.SendHistory);
        bool gpu = system.GpuAvailable;
        GpuTile.Visibility = gpu ? Visibility.Visible : Visibility.Collapsed;
        GpuTileColumn.Width = gpu ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (gpu)
        {
            string gpuDetail = Loc.F("Tile_PeakDetail", Format.WholePercent(monitor.GpuHistory.Max()));
            if (system.GpuDedicatedMemory is { } vram) gpuDetail += " · " + Loc.F("Memory_GpuSummary", Format.Memory(vram));
            GpuTile.Update(Format.WholePercent(system.GpuPercent), gpuDetail, monitor.GpuHistory, 100);
        }
    }

    private void UpdateSummary()
    {
        if (App.Monitor.Latest is not { } snapshot) return;
        SystemSample system = snapshot.System;
        SummaryText.Text = flatMode
            ? FlatViewModel.Summary
            : Loc.F("Proc_Summary", Format.Count(system.ProcessCount), Format.Count(system.ThreadCount),
                Format.Count(system.HandleCount), Format.Duration(system.Uptime));
        int apps = flatMode
            ? snapshot.Processes.Where(process => process.Pid != 0 && process.WindowTitle is not null)
                .Select(ProcessTree.GroupKey).Distinct(StringComparer.OrdinalIgnoreCase).Count()
            : ViewModel.Rows.Count(slot => slot.Data?.Kind == RowKind.Group && slot.Data.IsApp);
        ByAppMode.Content = Loc.F("Proc_ByAppCount", apps);
        FlatMode.Content = Loc.F("Proc_AllCount", Format.Count(system.ProcessCount));
    }

    // ===== Selection =====

    private ProcessSlot? Selected => RowList.SelectedItem as ProcessSlot is { Data.Kind: not RowKind.Section } slot ? slot : null;

    private void RowList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RowMenu.TrackSelection(e);
        if (restoringSelection) return;
        if (RowList.SelectedItem is ProcessSlot { Data.Kind: RowKind.Section })
        {
            restoringSelection = true;
            RowList.SelectedIndex = -1;
            restoringSelection = false;
            selectedKey = null;
        }
        else
        {
            selectedKey = (RowList.SelectedItem as ProcessSlot)?.Key;
        }
        UpdateCommands();
        UpdateDetails();
    }

    private void FlatList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RowMenu.TrackSelection(e);
        if (restoringSelection) return;
        flatSelectedKey = (FlatList.SelectedItem as DetailSlot)?.Key;
        UpdateCommands();
        UpdateDetails();
    }

    private void RestoreSelection()
    {
        restoringSelection = true;
        try
        {
            int index = -1;
            if (selectedKey is not null)
            {
                for (int i = 0; i < ViewModel.Rows.Count; i++)
                {
                    if (ViewModel.Rows[i].Key == selectedKey) { index = i; break; }
                }
            }
            if (RowList.SelectedIndex != index) RowList.SelectedIndex = index;
            if (index < 0) selectedKey = null;
        }
        finally
        {
            restoringSelection = false;
        }
    }

    private void RestoreFlatSelection()
    {
        restoringSelection = true;
        try
        {
            int index = -1;
            if (flatSelectedKey is { } key)
            {
                for (int i = 0; i < FlatViewModel.Rows.Count; i++)
                {
                    if (FlatViewModel.Rows[i].Key == key) { index = i; break; }
                }
            }
            if (FlatList.SelectedIndex != index) FlatList.SelectedIndex = index;
            if (index < 0) flatSelectedKey = null;
        }
        finally
        {
            restoringSelection = false;
        }
    }

    // ===== The process(es) the command bar and menu act on, in either mode =====

    private sealed record Target(string Name, IReadOnlyList<(int Pid, long CreateTime)> Processes, string Path, bool Efficiency, bool Critical);

    private Target? CurrentTarget()
    {
        if (flatMode)
        {
            return FlatList.SelectedItem is DetailSlot { Process: { } process }
                ? new Target(ProcessTree.NameWithVmOwner(process), new[] { process.Key }, process.Path, process.Efficiency, process.IsCritical)
                : null;
        }
        return Selected is { Data: { } data }
            ? new Target(data.Name, data.Processes, data.Path, data.Efficiency, data.Critical)
            : null;
    }

    private void UpdateCommands()
    {
        Target? target = CurrentTarget();
        bool any = target is not null;
        bool hasPath = target is { Path.Length: > 0 };
        EndTaskButton.IsEnabled = EndTreeButton.IsEnabled = any;
        OpenLocationButton.IsEnabled = PropertiesButton.IsEnabled = CopyPathButton.IsEnabled = hasPath;
        FirewallButton.IsEnabled = hasPath;
        EfficiencyButton.IsEnabled = any && !target!.Critical;
        EfficiencyButton.IsChecked = target?.Efficiency == true;
        bool blocked = hasPath && App.Monitor.IsBlocked(target!.Path);
        FirewallButton.Label = blocked ? Loc.Get("Firewall_AllowShort") : Loc.Get("Firewall_BlockShort");
        FirewallIcon.Glyph = FirewallGlyph;
    }

    // ===== Sorting =====

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (groupedReorder.SuppressClick) return;
        if (sender is FrameworkElement { Tag: string column })
        {
            ViewModel.Sort(column);
            UpdateSortIndicators();
            RestoreSelection();
        }
    }

    private void FlatHeader_Click(object sender, RoutedEventArgs e)
    {
        if (flatReorder.SuppressClick) return;
        if (sender is FrameworkElement { Tag: string column })
        {
            FlatViewModel.Sort(column);
            UpdateFlatSortIndicators();
            RestoreFlatSelection();
        }
    }

    private void UpdateSortIndicators()
    {
        var indicators = new Dictionary<string, FontIcon>
        {
            [ProcessTree.SortName] = SortName, [ProcessTree.SortCpu] = SortCpu, [ProcessTree.SortMemory] = SortMemory,
            [ProcessTree.SortCommit] = SortCommit, [ProcessTree.SortGpuMemory] = SortGpuMemory,
            [ProcessTree.SortIo] = SortIo, [ProcessTree.SortBandwidth] = SortBandwidth, [ProcessTree.SortNetwork] = SortNetwork, [ProcessTree.SortGpu] = SortGpu,
            [ProcessTree.SortPublisher] = SortPublisher, [ProcessTree.SortPath] = SortPath
        };
        foreach (var (column, icon) in indicators)
        {
            icon.Visibility = column == ViewModel.SortColumn ? Visibility.Visible : Visibility.Collapsed;
            icon.Glyph = ViewModel.SortDescending ? "" : "";
        }
    }

    private void UpdateFlatSortIndicators()
    {
        var indicators = new Dictionary<string, FontIcon>
        {
            [DetailsViewModel.SortName] = FlatSortName, [DetailsViewModel.SortPid] = FlatSortPid, [DetailsViewModel.SortStatus] = FlatSortStatus,
            [DetailsViewModel.SortUser] = FlatSortUser, [DetailsViewModel.SortCpu] = FlatSortCpu, [DetailsViewModel.SortMemory] = FlatSortMemory, [DetailsViewModel.SortGpu] = FlatSortGpu,
            [DetailsViewModel.SortDescription] = FlatSortDescription,
            [DetailsViewModel.SortCommit] = FlatSortCommit, [DetailsViewModel.SortGpuMemory] = FlatSortGpuMemory
        };
        foreach (var (column, icon) in indicators)
        {
            icon.Visibility = column == FlatViewModel.SortColumn ? Visibility.Visible : Visibility.Collapsed;
            icon.Glyph = FlatViewModel.SortDescending ? "" : "";
        }
    }

    private void GroupedSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) ViewModel.Layout.Resize(column, e.HorizontalChange);
    }

    private void FlatSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) FlatViewModel.Layout.Resize(column, e.HorizontalChange);
    }

    // ===== Grouped-only interactions =====

    private void Chevron_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ProcessSlot slot }) ViewModel.ToggleExpanded(slot.Key);
        RestoreSelection();
    }

    private void RowList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: ProcessSlot { Data: { Expandable: true } } slot })
        {
            ViewModel.ToggleExpanded(slot.Key);
            RestoreSelection();
        }
    }

    // ===== Context menus =====

    private void RowList_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var source = e.OriginalSource as FrameworkElement;
        ProcessSlot? slot = source?.DataContext as ProcessSlot ?? (source as ListViewItem)?.Content as ProcessSlot ?? Selected;
        if (source is null || slot is null || slot.Data?.Kind == RowKind.Section) return;
        RowList.SelectedItem = slot;
        ShowContextMenu(source, e);
    }

    private void FlatList_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var source = e.OriginalSource as FrameworkElement;
        DetailSlot? slot = source?.DataContext as DetailSlot ?? (source as ListViewItem)?.Content as DetailSlot ?? FlatList.SelectedItem as DetailSlot;
        if (source is null || slot?.Process is null) return;
        FlatList.SelectedItem = slot;
        ShowContextMenu(source, e);
    }

    private void Row_PointerEntered(object sender, PointerRoutedEventArgs e) => RowMenu.Hover(sender, true);

    private void Row_PointerExited(object sender, PointerRoutedEventArgs e) => RowMenu.Hover(sender, false);

    /// <summary>The row's "…" button: selects its row and opens the same menu as a right-click.</summary>
    private void RowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: var context }) return;
        if (context is ProcessSlot slot) RowList.SelectedItem = slot;
        else if (context is DetailSlot detail) FlatList.SelectedItem = detail;
        if (BuildMenu() is { } menu) RowMenu.Show(menu, sender);
    }

    private void ShowContextMenu(FrameworkElement source, ContextRequestedEventArgs e)
    {
        if (BuildMenu() is not { } menu) return;
        if (e.TryGetPosition(source, out Windows.Foundation.Point point)) menu.ShowAt(source, point);
        else menu.ShowAt(source);
        e.Handled = true;
    }

    private MenuFlyout? BuildMenu()
    {
        if (CurrentTarget() is not { } target) return null;
        bool hasPath = target.Path.Length > 0;
        bool blocked = hasPath && App.Monitor.IsBlocked(target.Path);

        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(Loc.Get("Workflow_Connections"), "\uE968", (_, _) => ShowNetwork()));
        if (ExplorerShell.IsExplorer(target.Path)) menu.Items.Add(MenuItem(Loc.Get("Proc_Restart"), "", (_, _) => _ = RestartExplorerAsync(), !ProcessActions.RestartingExplorer));
        menu.Items.Add(MenuItem(Loc.Get("Proc_EndTask"), "", (_, _) => _ = EndSelectedAsync(entireTree: false)));
        menu.Items.Add(MenuItem(Loc.Get("Proc_EndTree"), "", (_, _) => _ = EndSelectedAsync(entireTree: true)));
        var efficiency = new ToggleMenuFlyoutItem { Text = Loc.Get("Proc_Efficiency"), IsChecked = target.Efficiency, IsEnabled = !target.Critical };
        efficiency.Click += (_, _) => _ = ToggleEfficiencyAsync();
        menu.Items.Add(efficiency);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Menu_OpenLocation"), "", (_, _) => ProcessActions.OpenFileLocation(target.Path), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Proc_Properties"), "", (_, _) => ProcessActions.ShowProperties(target.Path), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Proc_CopyPath"), "", (_, _) => ProcessActions.CopyText(target.Path), hasPath));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(blocked ? Loc.Get("Firewall_Allow") : Loc.Get("Firewall_Block"), FirewallGlyph,
            (_, _) => _ = ToggleFirewallAsync(target.Path), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Rules_Menu"), "", (_, _) => App.Window.ShowRules(target.Path), hasPath));
        if (FindPackageFamily(target.Processes) is { } packageFamily)
        {
            menu.Items.Add(BuildBackgroundPermissionSubMenu(target.Name, packageFamily));
        }
        return menu;
    }

    private static string? FindPackageFamily(IReadOnlyList<(int Pid, long CreateTime)> processes)
    {
        foreach ((int pid, _) in processes)
        {
            string? family = BackgroundApps.TryGetPackageFamilyForProcess(pid);
            if (!string.IsNullOrEmpty(family)) return family;
        }
        return null;
    }

    private MenuFlyoutSubItem BuildBackgroundPermissionSubMenu(string appName, string packageFamily)
    {
        (BackgroundAppPermission permission, BackgroundPolicyLock policyLock) = BackgroundApps.GetState(packageFamily);
        BackgroundAppPermission effective = policyLock switch
        {
            BackgroundPolicyLock.ForcedAllow => BackgroundAppPermission.Always,
            BackgroundPolicyLock.ForcedDeny => BackgroundAppPermission.Never,
            BackgroundPolicyLock.GlobalUserDisabled => BackgroundAppPermission.Never,
            _ => permission
        };
        bool editable = policyLock == BackgroundPolicyLock.None;

        var sub = new MenuFlyoutSubItem
        {
            Text = Loc.Get("BgApps_Menu"),
            Icon = new FontIcon { Glyph = "\uE7B5" }
        };
        sub.Items.Add(BackgroundChoiceItem(Loc.Get("BgApps_Always"), effective == BackgroundAppPermission.Always, editable,
            () => SetProcessBackgroundPermissionAsync(appName, packageFamily, BackgroundAppPermission.Always)));
        sub.Items.Add(BackgroundChoiceItem(Loc.Get("BgApps_PowerOptimized"), effective == BackgroundAppPermission.PowerOptimized, editable,
            () => SetProcessBackgroundPermissionAsync(appName, packageFamily, BackgroundAppPermission.PowerOptimized)));
        sub.Items.Add(BackgroundChoiceItem(Loc.Get("BgApps_Never"), effective == BackgroundAppPermission.Never, editable,
            () => SetProcessBackgroundPermissionAsync(appName, packageFamily, BackgroundAppPermission.Never)));
        sub.Items.Add(new MenuFlyoutSeparator());
        sub.Items.Add(MenuItem(Loc.Get("BgApps_OpenInStartup"), "\uE8A7", (_, _) => App.Window.ShowBackgroundApps(packageFamily)));
        return sub;
    }

    private static ToggleMenuFlyoutItem BackgroundChoiceItem(string text, bool isChecked, bool enabled, Func<Task> action)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = isChecked, IsEnabled = enabled };
        item.Click += (_, _) => _ = action();
        return item;
    }

    private async Task SetProcessBackgroundPermissionAsync(string appName, string packageFamily, BackgroundAppPermission permission)
    {
        try
        {
            await Task.Run(() => BackgroundApps.SetPermission(packageFamily, permission));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
        {
            await ShowMessageAsync(Loc.F("BgApps_NotChanged", appName), ex.Message);
        }
    }

    private static MenuFlyoutItem MenuItem(string text, string glyph, RoutedEventHandler click, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        item.Click += click;
        return item;
    }

    // ===== Command bar =====

    private void EndTask_Click(object sender, RoutedEventArgs e) => _ = EndSelectedAsync(entireTree: false);

    private void EndTree_Click(object sender, RoutedEventArgs e) => _ = EndSelectedAsync(entireTree: true);

    private void Efficiency_Click(object sender, RoutedEventArgs e) => _ = ToggleEfficiencyAsync();

    private void Properties_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTarget() is { } target) ProcessActions.ShowProperties(target.Path);
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTarget() is { } target) ProcessActions.CopyText(target.Path);
    }

    private void OpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTarget() is { } target) ProcessActions.OpenFileLocation(target.Path);
    }

    private void Firewall_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentTarget() is { } target) _ = ToggleFirewallAsync(target.Path);
    }

    private void Pause_Click(object sender, RoutedEventArgs e) => App.Monitor.Paused = PauseButton.IsChecked == true;

    private async Task EndSelectedAsync(bool entireTree)
    {
        if (CurrentTarget() is not { } target) return;
        string name = target.Name;

        if (target.Critical)
        {
            if (!await ConfirmAsync(Loc.Get("Proc_CriticalTitle"), Loc.F("Proc_CriticalText", name), Loc.Get("Proc_EndAnyway"))) return;
        }
        else if (entireTree)
        {
            if (!await ConfirmAsync(Loc.F("Proc_TreeTitle", name), Loc.Get("Proc_TreeText"), Loc.Get("Proc_EndTree"))) return;
        }

        ProcessActions.EndResult result = await ProcessActions.EndAsync(target.Processes, entireTree);
        App.Monitor.RequestRefresh();
        if (result.Failures.Count > 0)
        {
            string hint = App.Monitor.IsElevated ? "" : "\n\n" + Loc.Get("Proc_RestartHint");
            await ShowMessageAsync(Loc.F("Proc_CouldNotEnd", name), string.Join("\n", result.Failures.Take(5)) + hint);
        }
    }

    private async Task RestartExplorerAsync()
    {
        if (CurrentTarget() is not { } target) return;
        if (await ProcessActions.RestartExplorerAsync(target.Processes) is not { } result) return;
        App.Monitor.RequestRefresh();
        if (result.NothingEnded) await ShowMessageAsync(Loc.Get("Proc_RestartFailed"), Loc.Get("Proc_RestartNothing"));
        else if (result.Failures.Count > 0) await ShowMessageAsync(Loc.Get("Proc_RestartFailed"), string.Join("\n", result.Failures.Take(5)));
    }

    private async Task ToggleEfficiencyAsync()
    {
        if (CurrentTarget() is not { } target) return;
        bool on = !target.Efficiency;
        ProcessActions.ChangeResult result = await ProcessActions.ChangeAsync(target.Processes,
            (pid, createTime) => ProcessControl.SetEfficiency(pid, createTime, on));
        App.Monitor.InvalidateProcessDetails();
        if (result.Failures.Count > 0)
        {
            string hint = result.AccessDenied && !App.Monitor.IsElevated ? "\n\n" + Loc.Get("Proc_RestartHintChange") : "";
            await ShowMessageAsync(Loc.F("Proc_EfficiencyFailed", target.Name), string.Join("\n", result.Failures.Take(5)) + hint);
        }
    }

    private async Task ToggleFirewallAsync(string path)
    {
        bool block = !App.Monitor.IsBlocked(path);
        if (block && !await ConfirmAsync(Loc.Get("Firewall_ConfirmTitle"), Loc.F("Firewall_ConfirmText", path), Loc.Get("Firewall_BlockButton"))) return;

        string? error = await App.Monitor.SetBlockedAsync(path, block);
        if (error is not null) await ShowMessageAsync(Loc.Get("Firewall_NotChanged"), error);
        UpdateCommands();
    }

    private Task<bool> ConfirmAsync(string title, string message, string primary) =>
        Dialogs.ConfirmAsync(XamlRoot, title, message, primary);

    private Task ShowMessageAsync(string title, string message) =>
        Dialogs.ShowAsync(XamlRoot, title, message);
}
