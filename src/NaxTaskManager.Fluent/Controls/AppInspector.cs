using System.IO;
using NaxTaskManager.Core.Firewall;
using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Core.Native;
using NaxTaskManager.Core.Startup;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace NaxTaskManager.Fluent.Controls;

/// <summary>
/// Universal slide-over App Inspector hosted by MainWindow. Any page or the Command Palette can open it for an app
/// to inspect live resources, toggle firewall blocks or quick presets, adjust memory limits, and manage startup,
/// background permission, or scheduled tasks in one place.
/// </summary>
public sealed class AppInspector : Grid
{
    private static readonly int?[] LimitOptions = [null, 512, 1024, 2048, 4096, 8192, 16384];
    private static readonly int?[] PriorityOptions = [null, 5, 4, 3, 2, 1];

    private readonly Image icon = new() { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock titleText = new() { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock subtitleText = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock pathText = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, IsTextSelectionEnabled = true };
    private readonly Button openLocationButton, copyPathButton, closeButton;
    private readonly InfoBar statusBar = new() { IsClosable = true, IsOpen = false, Margin = new Thickness(0, 0, 0, 8) };

    // Live resources card
    private readonly Border liveCard;
    private readonly TextBlock liveCpu = MetricValue(), liveRam = MetricValue(), liveGpu = MetricValue(), liveNet = MetricValue();
    private readonly TextBlock liveMeta = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };
    private readonly Button endTaskButton, efficiencyButton, connectionsButton;

    // Network & firewall card
    private readonly Border networkCard;
    private readonly ToggleSwitch blockToggle = new() { OnContent = "", OffContent = "", MinWidth = 0 };
    private readonly TextBlock networkStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button advancedRulesButton;

    // Memory rule card
    private readonly Border memoryCard;
    private readonly ComboBox limitBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox priorityBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button saveMemoryButton;

    // Persistence (Autoruns) card
    private readonly Border persistenceCard;
    private readonly StackPanel persistenceRows = new() { Spacing = 8 };
    private readonly TextBlock persistenceStatus = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };

    private string? currentPath;
    private string? currentDisplayName;
    private string? currentPackageFamily;
    private string? currentGroupKey;
    private IReadOnlyList<(int Pid, long CreateTime)>? currentExplicitProcesses;
    private int? currentLimitCustom;
    private string? savingPath;
    private bool updatingControls;
    private int persistenceGeneration;

    private bool IsSavingCurrent => savingPath is not null && string.Equals(savingPath, currentPath, StringComparison.OrdinalIgnoreCase);

    public event Action? CloseRequested;

    public AppInspector()
    {
        Width = 396;
        BorderThickness = new Thickness(1, 0, 0, 0);
        this.SetResourceReference(BackgroundProperty, "AppPaneBrush");
        this.SetResourceReference(BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        subtitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        pathText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
        liveMeta.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        networkStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        persistenceStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");

        var root = new Grid { Padding = new Thickness(16, 14, 16, 14), RowSpacing = 12 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Header
        var header = new StackPanel { Spacing = 8 };
        var topRow = new Grid { ColumnSpacing = 10 };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.Children.Add(icon);
        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        titleStack.Children.Add(titleText);
        titleStack.Children.Add(subtitleText);
        Grid.SetColumn(titleStack, 1);
        topRow.Children.Add(titleStack);
        closeButton = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 12 },
            Padding = new Thickness(7),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top
        };
        ToolTipService.SetToolTip(closeButton, Loc.Get("Inspector_Close"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(closeButton, Loc.Get("Inspector_Close"));
        closeButton.Click += (_, _) => CloseRequested?.Invoke();
        Grid.SetColumn(closeButton, 2);
        topRow.Children.Add(closeButton);
        header.Children.Add(topRow);

        var pathRow = new Grid { ColumnSpacing = 4 };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pathText.VerticalAlignment = VerticalAlignment.Center;
        pathRow.Children.Add(pathText);
        copyPathButton = IconActionButton("\uE8C8", Loc.Get("Details_Copy"), (_, _) => { if (!string.IsNullOrWhiteSpace(currentPath)) ProcessActions.CopyText(currentPath); });
        openLocationButton = IconActionButton("\uE838", Loc.Get("Menu_OpenLocation"), (_, _) => { if (!string.IsNullOrWhiteSpace(currentPath)) ProcessActions.OpenFileLocation(currentPath); });
        Grid.SetColumn(copyPathButton, 1);
        Grid.SetColumn(openLocationButton, 2);
        pathRow.Children.Add(copyPathButton);
        pathRow.Children.Add(openLocationButton);
        header.Children.Add(pathRow);

        root.Children.Add(header);

        // Scrollable cards
        var body = new StackPanel { Spacing = 12 };
        body.Children.Add(statusBar);

        // 1. Live activity card
        var livePanel = new StackPanel { Spacing = 10 };
        livePanel.Children.Add(SectionHeading("\uE9F5", "Cpu", Loc.Get("Inspector_LiveSection")));
        var metricsGrid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metricsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        metricsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        AddMetricCell(metricsGrid, 0, 0, "CPU", liveCpu);
        AddMetricCell(metricsGrid, 0, 1, Loc.Get("Tile_Memory"), liveRam);
        AddMetricCell(metricsGrid, 1, 0, Loc.Get("Tile_Gpu"), liveGpu);
        AddMetricCell(metricsGrid, 1, 1, Loc.Get("Tile_Network"), liveNet);
        livePanel.Children.Add(metricsGrid);
        livePanel.Children.Add(liveMeta);

        endTaskButton = DetailPane.ActionButton("\uE711", Loc.Get("Proc_EndTask"), EndTask_Click);
        DetailPane.MakeDanger(endTaskButton);
        efficiencyButton = DetailPane.ActionButton("\uE945", Loc.Get("Inspector_EfficiencyLabel"), Efficiency_Click);
        connectionsButton = DetailPane.ActionButton("\uE968", Loc.Get("Workflow_Connections"), Connections_Click);

        var liveActions = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
        liveActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liveActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        liveActions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        liveActions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        endTaskButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        efficiencyButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        connectionsButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        liveActions.Children.Add(endTaskButton);
        Grid.SetColumn(efficiencyButton, 1);
        liveActions.Children.Add(efficiencyButton);
        Grid.SetRow(connectionsButton, 1);
        Grid.SetColumnSpan(connectionsButton, 2);
        liveActions.Children.Add(connectionsButton);
        livePanel.Children.Add(liveActions);
        liveCard = Card(livePanel);
        body.Children.Add(liveCard);

        // 2. Network & Firewall card
        var netPanel = new StackPanel { Spacing = 10 };
        var netHeader = new Grid();
        netHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        netHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        netHeader.Children.Add(SectionHeading("\uE968", "Receive", Loc.Get("Inspector_NetworkSection")));
        blockToggle.Toggled += BlockToggle_Toggled;
        Grid.SetColumn(blockToggle, 1);
        netHeader.Children.Add(blockToggle);
        netPanel.Children.Add(netHeader);
        netPanel.Children.Add(networkStatus);

        var presetsWrap = new WrapPanel { Spacing = 6 };
        presetsWrap.Children.Add(PresetButton(Loc.Get("Inspector_PresetAllow"), () => ApplyNetworkPresetAsync(null)));
        presetsWrap.Children.Add(PresetButton(Loc.Get("Rules_PresetWeb"), () => ApplyNetworkPresetAsync("+ Localhost\n+ * TCP/80\n+ * TCP/443\n+ * UDP/443\n- *")));
        presetsWrap.Children.Add(PresetButton(Loc.Get("Rules_PresetLan"), () => ApplyNetworkPresetAsync("+ Localhost\n+ LAN\n- *")));
        presetsWrap.Children.Add(PresetButton(Loc.Get("Rules_PresetLocal"), () => ApplyNetworkPresetAsync("+ Localhost\n- *")));
        netPanel.Children.Add(presetsWrap);

        advancedRulesButton = DetailPane.ActionButton("\uE8D7", Loc.Get("Inspector_AdvancedRules"), (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(currentPath)) App.Window.ShowRules(currentPath);
        });
        advancedRulesButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        netPanel.Children.Add(advancedRulesButton);
        networkCard = Card(netPanel);
        body.Children.Add(networkCard);

        // 3. Memory limit & priority card
        var memPanel = new StackPanel { Spacing = 10 };
        memPanel.Children.Add(SectionHeading("\uE964", "Memory", Loc.Get("Inspector_MemorySection")));
        var memGrid = new Grid { ColumnSpacing = 8, RowSpacing = 6 };
        memGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        memGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        memGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        memGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var capLabel = new TextBlock { Text = Loc.Get("Inspector_MemoryLimit"), FontSize = 11 };
        capLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var prioLabel = new TextBlock { Text = Loc.Get("Inspector_MemoryPriority"), FontSize = 11 };
        prioLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        Grid.SetColumn(prioLabel, 1);
        Grid.SetRow(limitBox, 1);
        Grid.SetRow(priorityBox, 1);
        Grid.SetColumn(priorityBox, 1);
        memGrid.Children.Add(capLabel);
        memGrid.Children.Add(prioLabel);
        memGrid.Children.Add(limitBox);
        memGrid.Children.Add(priorityBox);
        memPanel.Children.Add(memGrid);

        PopulatePriorityBox();
        PopulateLimitBox(null);
        limitBox.SelectionChanged += (_, _) => UpdateMemorySaveState();
        priorityBox.SelectionChanged += (_, _) => UpdateMemorySaveState();

        saveMemoryButton = new Button
        {
            Content = Loc.Get("Inspector_ApplyMemoryRule"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            IsEnabled = false
        };
        saveMemoryButton.Click += SaveMemoryButton_Click;
        memPanel.Children.Add(saveMemoryButton);
        memoryCard = Card(memPanel);
        body.Children.Add(memoryCard);

        // 4. Persistence (Autoruns) card
        var persPanel = new StackPanel { Spacing = 10 };
        persPanel.Children.Add(SectionHeading("\uE7B5", "Warn", Loc.Get("Inspector_AutorunsSection")));
        persPanel.Children.Add(persistenceStatus);
        persPanel.Children.Add(persistenceRows);
        persistenceCard = Card(persPanel);
        body.Children.Add(persistenceCard);

        var scroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Children.Add(root);

        Loaded += (_, _) => Subscribe();
        Unloaded += (_, _) => Unsubscribe();
    }

    public bool HasTarget => !string.IsNullOrWhiteSpace(currentPath) || !string.IsNullOrWhiteSpace(currentGroupKey) || !string.IsNullOrWhiteSpace(currentPackageFamily) || currentExplicitProcesses is { Count: > 0 };

    public void Inspect(string? executablePath, string? displayName = null, string? groupKey = null, string? packageFamily = null, IReadOnlyList<(int Pid, long CreateTime)>? explicitProcesses = null)
    {
        currentPath = string.IsNullOrWhiteSpace(executablePath) ? null : executablePath;
        currentDisplayName = string.IsNullOrWhiteSpace(displayName)
            ? (currentPath is not null ? Path.GetFileNameWithoutExtension(currentPath) : "")
            : displayName;
        currentGroupKey = groupKey;
        currentPackageFamily = string.IsNullOrWhiteSpace(packageFamily) ? null : packageFamily;
        currentExplicitProcesses = explicitProcesses is { Count: > 0 } ? explicitProcesses.ToList() : null;
        statusBar.IsOpen = false;

        if (currentPackageFamily is null && currentPath is not null && App.Monitor.Latest is { } snap)
        {
            ProcessSample? match = snap.Processes.FirstOrDefault(p => string.Equals(p.Path, currentPath, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                currentGroupKey ??= ProcessTree.GroupKey(match);
                if (string.IsNullOrWhiteSpace(currentDisplayName)) currentDisplayName = match.DisplayName;
                currentPackageFamily = BackgroundApps.TryGetPackageFamilyForProcess(match.Pid);
            }
        }

        UpdateHeader();
        RefreshLive();
        RefreshRules();
        _ = LoadPersistenceAsync();
    }

    public void Clear()
    {
        currentPath = null;
        currentDisplayName = null;
        currentGroupKey = null;
        currentPackageFamily = null;
        currentExplicitProcesses = null;
        statusBar.IsOpen = false;
    }

    private void Subscribe()
    {
        App.Monitor.Updated -= OnMonitorUpdated;
        App.Monitor.FirewallChanged -= OnFirewallChanged;
        App.Monitor.Updated += OnMonitorUpdated;
        App.Monitor.FirewallChanged += OnFirewallChanged;
        if (HasTarget)
        {
            RefreshLive();
            RefreshRules();
        }
    }

    private void Unsubscribe()
    {
        App.Monitor.Updated -= OnMonitorUpdated;
        App.Monitor.FirewallChanged -= OnFirewallChanged;
    }

    private void OnMonitorUpdated(MonitorSnapshot snapshot)
    {
        if (Visibility == Visibility.Visible && HasTarget) RefreshLive();
    }

    private void OnFirewallChanged()
    {
        if (Visibility == Visibility.Visible && HasTarget) RefreshRules();
    }

    private void UpdateHeader()
    {
        icon.Source = currentPath is not null ? IconCache.Get(currentPath) : null;
        icon.Visibility = icon.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        titleText.Text = string.IsNullOrWhiteSpace(currentDisplayName) ? Loc.Get("Inspector_UnknownApp") : currentDisplayName;

        string sub = "";
        if (currentPath is not null)
        {
            sub = Path.GetFileName(currentPath);
            if (App.Monitor.Latest is { } snap)
            {
                ProcessSample? p = snap.Processes.FirstOrDefault(x => string.Equals(x.Path, currentPath, StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(p?.Company)) sub = p.Company;
            }
        }
        else if (currentPackageFamily is not null)
        {
            sub = currentPackageFamily;
        }
        subtitleText.Text = sub;
        subtitleText.Visibility = sub.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        bool hasPath = !string.IsNullOrWhiteSpace(currentPath);
        pathText.Text = hasPath ? currentPath! : (currentPackageFamily ?? "");
        pathText.Visibility = pathText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        copyPathButton.Visibility = openLocationButton.Visibility = hasPath ? Visibility.Visible : Visibility.Collapsed;
        networkCard.Visibility = memoryCard.Visibility = hasPath ? Visibility.Visible : Visibility.Collapsed;
    }

    private List<ProcessSample> MatchingProcesses()
    {
        if (App.Monitor.Latest is not { } snapshot) return [];
        if (currentExplicitProcesses is { Count: > 0 })
        {
            var keys = currentExplicitProcesses.ToHashSet();
            return snapshot.Processes.Where(p => keys.Contains(p.Key)).ToList();
        }
        if (!string.IsNullOrWhiteSpace(currentPath))
            return snapshot.Processes.Where(p => string.Equals(p.Path, currentPath, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(currentGroupKey))
            return snapshot.Processes.Where(p => string.Equals(ProcessTree.GroupKey(p), currentGroupKey, StringComparison.OrdinalIgnoreCase)).ToList();
        return [];
    }

    private void RefreshLive()
    {
        List<ProcessSample> procs = MatchingProcesses();
        if (procs.Count == 0)
        {
            liveCard.Visibility = Visibility.Collapsed;
            return;
        }

        liveCard.Visibility = Visibility.Visible;
        double cpu = procs.Sum(p => p.CpuPercent);
        long ram = procs.Sum(p => p.PrivateWorkingSet);
        long gpu = procs.Sum(p => p.GpuDedicatedMemory ?? 0);
        double down = procs.Sum(p => p.NetworkReceiveBytesPerSecond);
        double up = procs.Sum(p => p.NetworkSendBytesPerSecond);

        liveCpu.Text = Format.Percent(cpu);
        liveRam.Text = Format.Bytes(ram);
        liveGpu.Text = gpu > 0 ? Format.Bytes(gpu) : "0 MB";
        liveNet.Text = (down > 0 || up > 0) ? $"{Format.Rate(down)} / {Format.Rate(up)}" : "0 B/s";

        int connections = App.Monitor.Latest?.Connections.Count(c => procs.Any(p => p.Pid == c.Pid)) ?? 0;
        string pids = string.Join(", ", procs.Take(4).Select(p => p.Pid)) + (procs.Count > 4 ? ", ..." : "");
        liveMeta.Text = Loc.F("Inspector_LiveMeta", procs.Count, pids, connections);

        bool anyEfficiency = procs.Any(p => p.Efficiency);
        DetailPane.SetActionText(efficiencyButton, anyEfficiency ? Loc.Get("Inspector_EfficiencyOn") : Loc.Get("Inspector_EfficiencyLabel"));
        connectionsButton.IsEnabled = connections > 0 || !string.IsNullOrWhiteSpace(currentPath);
    }

    private void RefreshRules()
    {
        if (string.IsNullOrWhiteSpace(currentPath)) return;

        updatingControls = true;
        try
        {
            bool blocked = App.Monitor.IsBlocked(currentPath);
            bool hasRules = App.Monitor.HasRules(currentPath);
            blockToggle.IsOn = blocked;
            blockToggle.IsEnabled = !IsSavingCurrent;

            networkStatus.Text = blocked
                ? Loc.Get("Inspector_NetBlocked")
                : hasRules
                    ? Loc.Get("Inspector_NetCustom")
                    : Loc.Get("Inspector_NetOpen");

            App.Monitor.MemoryRules.TryGetValue(currentPath, out AppMemoryRule? memRule);
            int? limit = memRule?.LimitMegabytes;
            int? priority = memRule?.Priority;
            PopulateLimitBox(limit);
            SelectTag(limitBox, limit);
            SelectTag(priorityBox, priority);
            saveMemoryButton.IsEnabled = false;
        }
        finally
        {
            updatingControls = false;
        }
    }

    private void PopulateLimitBox(int? currentLimit)
    {
        int? custom = currentLimit is int mb && !LimitOptions.Contains(mb) ? mb : null;
        if (limitBox.Items.Count > 0 && custom == currentLimitCustom) return;
        currentLimitCustom = custom;
        limitBox.Items.Clear();
        foreach (int? option in LimitOptions)
        {
            string label = option is null ? Loc.Get("Inspector_NoLimit")
                : option >= 1024 ? $"{option / 1024} GB"
                : $"{option} MB";
            limitBox.Items.Add(new ComboBoxItem { Content = label, Tag = option });
        }
        if (custom is int customMb)
        {
            limitBox.Items.Add(new ComboBoxItem { Content = $"{customMb} MB", Tag = (int?)customMb });
        }
    }

    private void PopulatePriorityBox()
    {
        priorityBox.Items.Clear();
        foreach (int? option in PriorityOptions)
        {
            string label = option switch
            {
                null => Loc.Get("Inspector_PriorityDefault"),
                5 => Loc.Get("Inspector_PriorityNormal"),
                1 => Loc.Get("Inspector_PriorityVeryLow"),
                _ => option.Value.ToString()
            };
            priorityBox.Items.Add(new ComboBoxItem { Content = label, Tag = option });
        }
    }

    private static void SelectTag(ComboBox box, int? value)
    {
        for (int i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is ComboBoxItem item && Equals(item.Tag, value))
            {
                box.SelectedIndex = i;
                return;
            }
        }
        box.SelectedIndex = 0;
    }

    private void UpdateMemorySaveState()
    {
        if (updatingControls || string.IsNullOrWhiteSpace(currentPath)) return;
        int? selectedLimit = (limitBox.SelectedItem as ComboBoxItem)?.Tag as int?;
        int? selectedPriority = (priorityBox.SelectedItem as ComboBoxItem)?.Tag as int?;
        App.Monitor.MemoryRules.TryGetValue(currentPath, out AppMemoryRule? existing);
        saveMemoryButton.IsEnabled = !IsSavingCurrent && (selectedLimit != existing?.LimitMegabytes || selectedPriority != existing?.Priority);
    }

    private async void BlockToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (updatingControls || IsSavingCurrent || string.IsNullOrWhiteSpace(currentPath)) return;
        bool block = blockToggle.IsOn;
        await RunRuleChangeAsync(new RuleChange { Path = currentPath, Blocked = block },
            block ? Loc.Get("Inspector_SavedBlocked") : Loc.Get("Inspector_SavedUnblocked"));
    }

    private async Task ApplyNetworkPresetAsync(string? outgoingRules)
    {
        if (IsSavingCurrent || string.IsNullOrWhiteSpace(currentPath)) return;
        if (App.Monitor.PoliciesDamaged)
        {
            ShowStatus(InfoBarSeverity.Error, Loc.Get("RulesPage_DamagedText"));
            return;
        }
        AppNetworkPolicy policy = App.Monitor.PolicyFor(currentPath);
        policy.BlockInternet = false;
        policy.BlockLan = false;
        policy.BlockLocalhost = false;
        policy.Outgoing = outgoingRules is null
            ? []
            : outgoingRules.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        await RunRuleChangeAsync(new RuleChange { Path = currentPath, Blocked = false, Network = policy }, Loc.Get("Inspector_SavedPreset"));
    }

    private async void SaveMemoryButton_Click(object sender, RoutedEventArgs e)
    {
        if (IsSavingCurrent || string.IsNullOrWhiteSpace(currentPath)) return;
        int? limit = (limitBox.SelectedItem as ComboBoxItem)?.Tag as int?;
        int? priority = (priorityBox.SelectedItem as ComboBoxItem)?.Tag as int?;
        var rule = new AppMemoryRule { Path = currentPath, LimitMegabytes = limit, Priority = priority };
        await RunRuleChangeAsync(new RuleChange { Path = currentPath, Memory = rule }, Loc.Get("Inspector_SavedMemory"));
    }

    private async Task RunRuleChangeAsync(RuleChange change, string successMessage)
    {
        string targetPath = change.Path;
        savingPath = targetPath;
        blockToggle.IsEnabled = false;
        saveMemoryButton.IsEnabled = false;
        try
        {
            string? error = await App.Monitor.ApplyRulesAsync(change);
            if (string.Equals(currentPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                if (error is not null) ShowStatus(InfoBarSeverity.Error, error);
                else ShowStatus(InfoBarSeverity.Success, successMessage);
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            if (string.Equals(currentPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                ShowStatus(InfoBarSeverity.Error, ex.Message);
            }
        }
        finally
        {
            if (string.Equals(savingPath, targetPath, StringComparison.OrdinalIgnoreCase)) savingPath = null;
            RefreshRules();
        }
    }

    private async void EndTask_Click(object sender, RoutedEventArgs e)
    {
        List<ProcessSample> procs = MatchingProcesses();
        if (procs.Count == 0) return;
        var keys = procs.Select(p => p.Key).ToList();
        if (ProcessActions.AnyCritical(keys))
        {
            bool confirmed = await Dialogs.ConfirmAsync(XamlRoot, Loc.Get("Proc_CriticalTitle"), Loc.F("Proc_CriticalText", currentDisplayName ?? ""), Loc.Get("Proc_EndTask"));
            if (!confirmed) return;
        }
        int gen = persistenceGeneration;
        ProcessActions.EndResult result = await ProcessActions.EndAsync(keys, entireTree: false);
        if (result.Failures.Count > 0 && gen == persistenceGeneration) ShowStatus(InfoBarSeverity.Error, string.Join(" ", result.Failures));
        else App.Monitor.RequestRefresh();
    }

    private async void Efficiency_Click(object sender, RoutedEventArgs e)
    {
        List<ProcessSample> procs = MatchingProcesses();
        if (procs.Count == 0) return;
        bool enable = !procs.Any(p => p.Efficiency);
        var keys = procs.Select(p => p.Key).ToList();
        List<string> failures = await Task.Run(() =>
        {
            var errors = new List<string>();
            foreach (var (pid, createTime) in keys)
            {
                ControlResult res = ProcessControl.SetEfficiency(pid, createTime, enable);
                if (!res.Succeeded && !res.Gone) errors.Add($"PID {pid}: {res.Error}");
            }
            return errors;
        });
        App.Monitor.InvalidateProcessDetails();
        App.Monitor.RequestRefresh();
        if (failures.Count > 0) ShowStatus(InfoBarSeverity.Warning, string.Join(" ", failures));
    }

    private void Connections_Click(object sender, RoutedEventArgs e)
    {
        List<ProcessSample> procs = MatchingProcesses();
        if (procs.Count > 0) App.Window.ShowAppNetwork(procs[0]);
        else if (!string.IsNullOrWhiteSpace(currentPath)) App.Window.NavigatePage("Network", Path.GetFileNameWithoutExtension(currentPath));
    }

    private async Task LoadPersistenceAsync()
    {
        int generation = Interlocked.Increment(ref persistenceGeneration);
        string? path = currentPath;
        string? pfn = currentPackageFamily;
        persistenceRows.Children.Clear();
        persistenceStatus.Text = Loc.Get("Design_Collecting");
        persistenceStatus.Visibility = Visibility.Visible;

        try
        {
            var result = await Task.Run(() =>
            {
                List<StartupApp> startups = [];
                BackgroundApp? bg = null;
                List<ScheduledTaskEntry> tasks = [];

                if (!string.IsNullOrWhiteSpace(path))
                {
                    startups = StartupApps.Read()
                        .Where(s => string.Equals(s.ExecutablePath, path, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    tasks = ScheduledTasks.Read()
                        .Where(t => string.Equals(t.ExecutablePath, path, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }
                if (!string.IsNullOrWhiteSpace(pfn))
                {
                    bg = BackgroundApps.Read()
                        .FirstOrDefault(b => string.Equals(b.PackageFamilyName, pfn, StringComparison.OrdinalIgnoreCase));
                }
                return (startups, bg, tasks);
            });

            if (generation != persistenceGeneration || !IsLoaded) return;

            persistenceRows.Children.Clear();
            int total = 0;

            foreach (StartupApp entry in result.startups)
            {
                total++;
                AddStartupRow(entry);
            }
            if (result.bg is { } bgEntry)
            {
                total++;
                AddBackgroundRow(bgEntry);
            }
            foreach (ScheduledTaskEntry task in result.tasks)
            {
                total++;
                AddTaskRow(task);
            }

            if (total == 0)
            {
                persistenceStatus.Text = Loc.Get("Inspector_NoAutoruns");
                persistenceStatus.Visibility = Visibility.Visible;
            }
            else
            {
                persistenceStatus.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            if (generation == persistenceGeneration)
            {
                persistenceStatus.Text = ex.Message;
                persistenceStatus.Visibility = Visibility.Visible;
            }
        }
    }

    private void AddStartupRow(StartupApp entry)
    {
        int gen = persistenceGeneration;
        var toggle = new ToggleSwitch { IsOn = entry.Enabled, IsEnabled = !entry.Locked, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        bool busy = false;
        toggle.Toggled += async (_, _) =>
        {
            if (busy || entry.Locked) return;
            busy = true;
            toggle.IsEnabled = false;
            bool wanted = toggle.IsOn;
            try
            {
                string? error = await SetStartupEnabledAsync(entry, wanted);
                if (error is not null)
                {
                    if (gen == persistenceGeneration) ShowStatus(InfoBarSeverity.Error, error);
                    toggle.IsOn = !wanted;
                }
            }
            finally
            {
                toggle.IsEnabled = !entry.Locked;
                busy = false;
            }
        };
        persistenceRows.Children.Add(PersistenceItemRow(Loc.Get("Autoruns_ChipStartup"), "Warn", entry.DisplayName, entry.Source.ToString(), toggle));
    }

    private void AddBackgroundRow(BackgroundApp entry)
    {
        int gen = persistenceGeneration;
        var box = new ComboBox { MinWidth = 136, VerticalAlignment = VerticalAlignment.Center };
        box.Items.Add(new ComboBoxItem { Content = Loc.Get("BgApps_Always"), Tag = BackgroundAppPermission.Always });
        box.Items.Add(new ComboBoxItem { Content = Loc.Get("BgApps_PowerOptimized"), Tag = BackgroundAppPermission.PowerOptimized });
        box.Items.Add(new ComboBoxItem { Content = Loc.Get("BgApps_Never"), Tag = BackgroundAppPermission.Never });
        int committedIndex = entry.EffectivePermission switch
        {
            BackgroundAppPermission.Always => 0,
            BackgroundAppPermission.PowerOptimized => 1,
            _ => 2
        };
        box.SelectedIndex = committedIndex;
        box.IsEnabled = entry.CanEdit;
        bool busy = false;
        box.SelectionChanged += async (_, _) =>
        {
            if (busy || !entry.CanEdit || box.SelectedItem is not ComboBoxItem { Tag: BackgroundAppPermission perm }) return;
            int attemptedIndex = box.SelectedIndex;
            busy = true;
            box.IsEnabled = false;
            try
            {
                string? error = await Task.Run(() =>
                {
                    try
                    {
                        BackgroundApps.SetPermission(entry.PackageFamilyName, perm);
                        return null;
                    }
                    catch (Exception ex) { return ex.Message; }
                });
                if (error is not null)
                {
                    if (gen == persistenceGeneration) ShowStatus(InfoBarSeverity.Error, error);
                    box.SelectedIndex = committedIndex;
                }
                else
                {
                    committedIndex = attemptedIndex;
                }
            }
            finally
            {
                box.IsEnabled = entry.CanEdit;
                busy = false;
            }
        };
        string sub = entry.PolicyLock switch
        {
            BackgroundPolicyLock.ForcedAllow => Loc.Get("BgApps_PolicyForcedAllow"),
            BackgroundPolicyLock.ForcedDeny => Loc.Get("BgApps_PolicyForcedDeny"),
            BackgroundPolicyLock.GlobalUserDisabled => Loc.Get("BgApps_PolicyGlobalDisabled"),
            _ => entry.Publisher
        };
        persistenceRows.Children.Add(PersistenceItemRow(Loc.Get("Autoruns_ChipBackground"), "Gpu", entry.DisplayName, sub, box));
    }

    private void AddTaskRow(ScheduledTaskEntry task)
    {
        int gen = persistenceGeneration;
        var toggle = new ToggleSwitch { IsOn = task.Enabled, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        bool busy = false;
        toggle.Toggled += async (_, _) =>
        {
            if (busy) return;
            busy = true;
            toggle.IsEnabled = false;
            bool wanted = toggle.IsOn;
            try
            {
                string? error = await SetTaskEnabledAsync(task, wanted);
                if (error is not null)
                {
                    if (gen == persistenceGeneration) ShowStatus(InfoBarSeverity.Error, error);
                    toggle.IsOn = !wanted;
                }
            }
            finally
            {
                toggle.IsEnabled = true;
                busy = false;
            }
        };
        string triggers = task.Triggers.Count > 0 ? string.Join(", ", task.Triggers) : task.Folder;
        persistenceRows.Children.Add(PersistenceItemRow(Loc.Get("Autoruns_ChipTask"), "Cpu", task.Name, triggers, toggle));
    }

    private static async Task<string?> SetStartupEnabledAsync(StartupApp entry, bool enabled)
    {
        if (entry.AllUsers && !App.Monitor.IsElevated)
        {
            string arg = enabled ? Program.StartupEnableArgument : Program.StartupDisableArgument;
            return await ElevatedHelper.RunAsync([arg, entry.Source.ToString(), entry.Name]);
        }
        return await Task.Run(() =>
        {
            try
            {
                StartupApps.SetEnabled(entry, enabled);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        });
    }

    private static async Task<string?> SetTaskEnabledAsync(ScheduledTaskEntry task, bool enabled)
    {
        if (!App.Monitor.IsElevated)
        {
            string arg = enabled ? Program.TaskEnableArgument : Program.TaskDisableArgument;
            return await ElevatedHelper.RunAsync([arg, task.Path], withResultFile: true);
        }
        return await Task.Run(() =>
        {
            try
            {
                ScheduledTasks.SetEnabled(task.Path, enabled);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        });
    }

    private static Border PersistenceItemRow(string badgeText, string tone, string name, string detail, FrameworkElement control)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        top.Children.Add(Ui.Chip(badgeText, tone));
        top.Children.Add(new TextBlock { Text = name, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        left.Children.Add(top);
        if (!string.IsNullOrWhiteSpace(detail))
        {
            var sub = new TextBlock { Text = detail, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            left.Children.Add(sub);
        }
        grid.Children.Add(left);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);

        var border = new Border { Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8) };
        border.SetResourceReference(Border.BackgroundProperty, "SurfaceRaisedBrush");
        border.Child = grid;
        return border;
    }

    private void ShowStatus(InfoBarSeverity severity, string message)
    {
        statusBar.Severity = severity;
        statusBar.Message = message;
        statusBar.IsOpen = true;
    }

    private static Button PresetButton(string text, Func<Task> action)
    {
        var btn = new Button { Content = text, FontSize = 12, Padding = new Thickness(10, 4, 10, 5), CornerRadius = new CornerRadius(14) };
        btn.Click += async (_, _) => await action();
        return btn;
    }

    private static Button IconActionButton(string glyph, string tooltip, RoutedEventHandler click)
    {
        var btn = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 12 },
            Padding = new Thickness(6),
            MinWidth = 0,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0)
        };
        ToolTipService.SetToolTip(btn, tooltip);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(btn, tooltip);
        btn.Click += click;
        return btn;
    }

    private static TextBlock MetricValue() => new() { FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };

    private static void AddMetricCell(Grid grid, int row, int col, string label, TextBlock value)
    {
        var cell = new Border { Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8) };
        cell.SetResourceReference(Border.BackgroundProperty, "SurfaceRaisedBrush");
        var stack = new StackPanel { Spacing = 2 };
        var lbl = new TextBlock { Text = label, FontSize = 11 };
        lbl.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        stack.Children.Add(lbl);
        stack.Children.Add(value);
        cell.Child = stack;
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, col);
        grid.Children.Add(cell);
    }

    private static StackPanel SectionHeading(string glyph, string tone, string title)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Ui.IconBadge(glyph, tone, 24));
        row.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private static Border Card(UIElement child)
    {
        var border = new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = child
        };
        border.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeBrush");
        return border;
    }
}
