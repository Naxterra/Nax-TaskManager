using NaxTaskManager.Core.Firewall;
using NaxTaskManager.Core.Startup;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace NaxTaskManager.Fluent.Views;

public sealed partial class StartupPage : Page
{
    public const string StartupSection = "Startup";
    public const string BackgroundSection = "Background";
    public const string TasksSection = "Tasks";

    private string activeSection = StartupSection;
    private string? selectedStartupKey;
    private string? selectedBackgroundKey;
    private string? selectedTaskKey;
    private bool revealSelectedBackground;
    private bool updatingSection;

    private readonly ColumnReorder columnReorder;
    private readonly ColumnReorder backgroundReorder;
    private readonly ColumnReorder tasksReorder;

    public StartupPage()
    {
        ViewModel = new StartupViewModel(App.Settings);
        BackgroundViewModel = new BackgroundAppsViewModel(App.Settings);
        TasksViewModel = new ScheduledTasksViewModel(App.Settings);
        InitializeComponent();

        Loaded += Page_Loaded;
        Unloaded += Page_Unloaded;
        ActualThemeChanged += (_, _) => OnSearchChanged();

        columnReorder = new ColumnReorder(ColumnHeader, ViewModel.Layout);
        backgroundReorder = new ColumnReorder(BackgroundHeader, BackgroundViewModel.Layout);
        tasksReorder = new ColumnReorder(TasksHeader, TasksViewModel.Layout);

        ShowSystemAppsCheck.IsChecked = BackgroundViewModel.ShowSystemApps;
        ShowWindowsTasksCheck.IsChecked = TasksViewModel.ShowWindowsTasks;
        AutorunsTitle.Text = Loc.Get("Nav_Autoruns");
        InspectButton.Label = Loc.Get("Inspector_Open");
        PermAlwaysItem.Text = Loc.Get("BgApps_Always");
        PermOptimizedItem.Text = Loc.Get("BgApps_PowerOptimized");
        PermNeverItem.Text = Loc.Get("BgApps_Never");

        activeSection = App.Settings.StartupSection is BackgroundSection or TasksSection
            ? App.Settings.StartupSection
            : StartupSection;
        ApplySectionSelection();
        UpdateTabLabels();
        UpdateSortIndicators();
    }

    public StartupViewModel ViewModel { get; }
    public BackgroundAppsViewModel BackgroundViewModel { get; }
    public ScheduledTasksViewModel TasksViewModel { get; }

    public void ShowSection(string section, string? selectKey = null)
    {
        if (section is not (StartupSection or BackgroundSection or TasksSection)) section = StartupSection;
        activeSection = section;
        App.Settings.StartupSection = section;
        if (selectKey is not null)
        {
            if (section == BackgroundSection)
            {
                selectedBackgroundKey = selectKey;
                revealSelectedBackground = true;
            }
            else if (section == TasksSection) selectedTaskKey = selectKey;
            else selectedStartupKey = selectKey;
        }
        ApplySectionSelection();
        if (IsLoaded) _ = ReloadAllAsync();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        App.Monitor.SearchChanged -= OnSearchChanged;
        App.Monitor.SearchChanged += OnSearchChanged;
        OnSearchChanged();
        _ = ReloadAllAsync();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e) => App.Monitor.SearchChanged -= OnSearchChanged;

    private void ApplySectionSelection()
    {
        updatingSection = true;
        try
        {
            StartupSectionItem.IsChecked = activeSection == StartupSection;
            BackgroundSectionItem.IsChecked = activeSection == BackgroundSection;
            TasksSectionItem.IsChecked = activeSection == TasksSection;
        }
        finally
        {
            updatingSection = false;
        }

        StartupHost.Visibility = activeSection == StartupSection ? Visibility.Visible : Visibility.Collapsed;
        BackgroundHost.Visibility = activeSection == BackgroundSection ? Visibility.Visible : Visibility.Collapsed;
        TasksHost.Visibility = activeSection == TasksSection ? Visibility.Visible : Visibility.Collapsed;

        ShowSystemAppsCheck.Visibility = activeSection == BackgroundSection ? Visibility.Visible : Visibility.Collapsed;
        ShowWindowsTasksCheck.Visibility = activeSection == TasksSection ? Visibility.Visible : Visibility.Collapsed;

        ToggleButton.Visibility = activeSection == BackgroundSection ? Visibility.Collapsed : Visibility.Visible;
        PermissionButton.Visibility = activeSection == BackgroundSection ? Visibility.Visible : Visibility.Collapsed;

        UpdateSummary();
        UpdateCommands();
    }

    private void SectionPill_Click(object sender, RoutedEventArgs e)
    {
        if (updatingSection || sender is not FrameworkElement { Tag: string tag }) return;
        activeSection = tag;
        App.Settings.StartupSection = tag;
        ApplySectionSelection();
        RestoreSelection();
    }

    private void Inspect_Click(object sender, RoutedEventArgs e)
    {
        if (activeSection == StartupSection && SelectedStartup is { } s)
            App.Window.InspectApp(s.ExecutablePath, s.DisplayName, packageFamily: s.PackageFamily);
        else if (activeSection == BackgroundSection && SelectedBackground is { } b)
            App.Window.InspectApp(b.ExecutablePath, b.DisplayName, packageFamily: b.PackageFamilyName);
        else if (activeSection == TasksSection && SelectedTask is { } t)
            App.Window.InspectApp(t.ExecutablePath, t.Name);
    }

    private void OnSearchChanged()
    {
        string search = App.Monitor.SearchText;
        ViewModel.Apply(search);
        BackgroundViewModel.Apply(search);
        TasksViewModel.Apply(search);
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    private async Task ReloadAllAsync()
    {
        Func<string> search = () => App.Window.SearchForPage("Startup");
        await Task.WhenAll(
            ViewModel.LoadAsync(search),
            BackgroundViewModel.LoadAsync(search),
            TasksViewModel.LoadAsync(search));
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    private async Task ReloadStartupAsync()
    {
        await ViewModel.LoadAsync(() => App.Window.SearchForPage("Startup"));
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    private async Task ReloadBackgroundAsync()
    {
        await BackgroundViewModel.LoadAsync(() => App.Window.SearchForPage("Startup"));
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    private async Task ReloadTasksAsync()
    {
        await TasksViewModel.LoadAsync(() => App.Window.SearchForPage("Startup"));
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    private void UpdateTabLabels()
    {
        StartupSectionItem.Content = Loc.F("Startup_TabStartupCount", ViewModel.TotalCount);
        BackgroundSectionItem.Content = Loc.F("Startup_TabBackgroundCount", BackgroundViewModel.VisibleTotalCount);
        TasksSectionItem.Content = Loc.F("Startup_TabTasksCount", TasksViewModel.VisibleTotalCount);
    }

    private void UpdateSummary()
    {
        SummaryText.Text = activeSection switch
        {
            BackgroundSection => BackgroundViewModel.Summary,
            TasksSection => TasksViewModel.Summary,
            _ => ViewModel.Summary
        };
    }

    private void RestoreSelection()
    {
        if (revealSelectedBackground && activeSection == BackgroundSection && BackgroundViewModel.HasLoaded)
        {
            revealSelectedBackground = false;
            if (BackgroundViewModel.IsHiddenSystemPackage(selectedBackgroundKey))
            {
                BackgroundViewModel.ShowSystemApps = true;
                ShowSystemAppsCheck.IsChecked = true;
                BackgroundViewModel.Apply(App.Monitor.SearchText);
                UpdateTabLabels();
                UpdateSummary();
            }
        }
        RowList.SelectedItem = ViewModel.Rows.FirstOrDefault(row => string.Equals(row.App.Key, selectedStartupKey, StringComparison.OrdinalIgnoreCase));
        BackgroundList.SelectedItem = BackgroundViewModel.Rows.FirstOrDefault(row => string.Equals(row.App.Key, selectedBackgroundKey, StringComparison.OrdinalIgnoreCase));
        TasksList.SelectedItem = TasksViewModel.Rows.FirstOrDefault(row => string.Equals(row.Task.Key, selectedTaskKey, StringComparison.OrdinalIgnoreCase));

        if (activeSection == BackgroundSection && BackgroundList.SelectedItem is not null)
        {
            BackgroundList.ScrollIntoView(BackgroundList.SelectedItem);
        }
        UpdateCommands();
    }

    private StartupApp? SelectedStartup => (RowList.SelectedItem as StartupRow)?.App;
    private BackgroundApp? SelectedBackground => (BackgroundList.SelectedItem as BackgroundAppRow)?.App;
    private ScheduledTaskEntry? SelectedTask => (TasksList.SelectedItem as ScheduledTaskRow)?.Task;

    private void RowList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RowMenu.TrackSelection(e);
        if (RowList.SelectedItem is StartupRow row) selectedStartupKey = row.App.Key;
        UpdateCommands();
    }

    private void BackgroundList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RowMenu.TrackSelection(e);
        if (BackgroundList.SelectedItem is BackgroundAppRow row) selectedBackgroundKey = row.App.Key;
        UpdateCommands();
    }

    private void TasksList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RowMenu.TrackSelection(e);
        if (TasksList.SelectedItem is ScheduledTaskRow row) selectedTaskKey = row.Task.Key;
        UpdateCommands();
    }

    private void UpdateCommands()
    {
        if (activeSection == StartupSection)
        {
            StartupApp? app = SelectedStartup;
            ToggleButton.IsEnabled = app is { Locked: false };
            DeleteButton.IsEnabled = app is { CanDelete: true };
            ToggleLabel.Text = app is { Enabled: false } ? Loc.Get("Startup_Enable") : Loc.Get("Startup_Disable");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ToggleButton, ToggleLabel.Text);
            ToggleIcon.Glyph = app is { Enabled: false } ? "\uE768" : "\uE7E8";
            bool hasPath = app is not null && app.ExecutablePath.Length > 0;
            InspectButton.IsEnabled = hasPath || (app is not null && app.PackageFamily.Length > 0);
            OpenLocationButton.IsEnabled = PropertiesButton.IsEnabled = hasPath;
            CopyCommandButton.IsEnabled = app is not null;
            CopyCommandButton.Label = Loc.Get("Startup_CopyCommand");
        }
        else if (activeSection == BackgroundSection)
        {
            BackgroundApp? app = SelectedBackground;
            PermissionButton.IsEnabled = app is { CanEdit: true };
            DeleteButton.IsEnabled = app is { CanDelete: true };
            PermissionLabel.Text = app is not null
                ? BackgroundAppRow.FormatPermission(app.EffectivePermission)
                : Loc.Get("BgApps_SetPermission");
            PermAlwaysItem.IsChecked = app?.EffectivePermission == BackgroundAppPermission.Always;
            PermOptimizedItem.IsChecked = app?.EffectivePermission == BackgroundAppPermission.PowerOptimized;
            PermNeverItem.IsChecked = app?.EffectivePermission == BackgroundAppPermission.Never;
            bool hasLocation = app is not null && (app.ExecutablePath.Length > 0 || app.InstallLocation.Length > 0);
            bool hasExe = app is not null && app.ExecutablePath.Length > 0;
            InspectButton.IsEnabled = app is not null;
            OpenLocationButton.IsEnabled = hasLocation;
            PropertiesButton.IsEnabled = hasExe;
            CopyCommandButton.IsEnabled = app is not null;
            CopyCommandButton.Label = Loc.Get("BgApps_CopyPackage");
        }
        else
        {
            ScheduledTaskEntry? task = SelectedTask;
            ToggleButton.IsEnabled = task is not null;
            DeleteButton.IsEnabled = task is not null;
            ToggleLabel.Text = task is { Enabled: false } ? Loc.Get("Startup_Enable") : Loc.Get("Startup_Disable");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ToggleButton, ToggleLabel.Text);
            ToggleIcon.Glyph = task is { Enabled: false } ? "\uE768" : "\uE7E8";
            bool hasPath = task is not null && task.ExecutablePath.Length > 0;
            InspectButton.IsEnabled = hasPath;
            OpenLocationButton.IsEnabled = PropertiesButton.IsEnabled = hasPath;
            CopyCommandButton.IsEnabled = task is not null;
            CopyCommandButton.Label = Loc.Get("Startup_CopyCommand");
        }
    }

    // ===== Sorting & resizing =====

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (columnReorder.SuppressClick) return;
        if (sender is not FrameworkElement { Tag: string column }) return;
        ViewModel.Sort(column, App.Monitor.SearchText);
        UpdateSortIndicators();
        RestoreSelection();
    }

    private void BgHeader_Click(object sender, RoutedEventArgs e)
    {
        if (backgroundReorder.SuppressClick) return;
        if (sender is not FrameworkElement { Tag: string column }) return;
        BackgroundViewModel.Sort(column, App.Monitor.SearchText);
        UpdateSortIndicators();
        RestoreSelection();
    }

    private void TasksHeader_Click(object sender, RoutedEventArgs e)
    {
        if (tasksReorder.SuppressClick) return;
        if (sender is not FrameworkElement { Tag: string column }) return;
        TasksViewModel.Sort(column, App.Monitor.SearchText);
        UpdateSortIndicators();
        RestoreSelection();
    }

    private void UpdateSortIndicators()
    {
        UpdateIndicatorGroup(new Dictionary<string, FontIcon>
        {
            [StartupViewModel.SortName] = SortName,
            [StartupViewModel.SortPublisher] = SortPublisher,
            [StartupViewModel.SortStatus] = SortStatus,
            [StartupViewModel.SortScope] = SortScope
        }, ViewModel.SortColumn, ViewModel.SortDescending);

        UpdateIndicatorGroup(new Dictionary<string, FontIcon>
        {
            [BackgroundAppsViewModel.SortName] = BgSortName,
            [BackgroundAppsViewModel.SortPublisher] = BgSortPublisher,
            [BackgroundAppsViewModel.SortPermission] = BgSortPermission,
            [BackgroundAppsViewModel.SortCapabilities] = BgSortCapabilities
        }, BackgroundViewModel.SortColumn, BackgroundViewModel.SortDescending);

        UpdateIndicatorGroup(new Dictionary<string, FontIcon>
        {
            [ScheduledTasksViewModel.SortName] = TasksSortName,
            [ScheduledTasksViewModel.SortTriggers] = TasksSortTriggers,
            [ScheduledTasksViewModel.SortStatus] = TasksSortStatus,
            [ScheduledTasksViewModel.SortFolder] = TasksSortFolder
        }, TasksViewModel.SortColumn, TasksViewModel.SortDescending);
    }

    private static void UpdateIndicatorGroup(Dictionary<string, FontIcon> indicators, string activeColumn, bool descending)
    {
        foreach (var (key, icon) in indicators)
        {
            icon.Visibility = key == activeColumn ? Visibility.Visible : Visibility.Collapsed;
            icon.Glyph = descending ? "\uE70D" : "\uE70E";
        }
    }

    private void Splitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) ViewModel.Layout.Resize(column, e.HorizontalChange);
    }

    private void BgSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) BackgroundViewModel.Layout.Resize(column, e.HorizontalChange);
    }

    private void TasksSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) TasksViewModel.Layout.Resize(column, e.HorizontalChange);
    }

    // ===== Filter checkboxes =====

    private void ShowSystemApps_Click(object sender, RoutedEventArgs e)
    {
        revealSelectedBackground = false;
        BackgroundViewModel.ShowSystemApps = ShowSystemAppsCheck.IsChecked == true;
        if (!BackgroundViewModel.ShowSystemApps && SelectedBackground is { IsSystemPackage: true })
        {
            selectedBackgroundKey = null;
        }
        BackgroundViewModel.Apply(App.Monitor.SearchText);
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    private void ShowWindowsTasks_Click(object sender, RoutedEventArgs e)
    {
        TasksViewModel.ShowWindowsTasks = ShowWindowsTasksCheck.IsChecked == true;
        TasksViewModel.Apply(App.Monitor.SearchText);
        UpdateTabLabels();
        UpdateSummary();
        RestoreSelection();
    }

    // ===== Row interactions & context menus =====

    private void RowList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: StartupRow { App: { Locked: false } app } })
        {
            _ = SetStartupEnabledAsync(app, !app.Enabled);
        }
    }

    private void BackgroundList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: BackgroundAppRow { App: { CanEdit: true } app } })
        {
            BackgroundAppPermission next = app.EffectivePermission == BackgroundAppPermission.Never
                ? BackgroundAppPermission.PowerOptimized
                : BackgroundAppPermission.Never;
            _ = SetBackgroundPermissionAsync(app, next);
        }
    }

    private void TasksList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: ScheduledTaskRow { Task: { } task } })
        {
            _ = SetTaskEnabledAsync(task, !task.Enabled);
        }
    }

    private void RowList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Delete && activeSection == StartupSection && SelectedStartup is { CanDelete: true } app)
        {
            e.Handled = true;
            _ = DeleteStartupAsync(app);
        }
    }

    private void BackgroundList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Delete && activeSection == BackgroundSection && SelectedBackground is { CanDelete: true } app)
        {
            e.Handled = true;
            _ = DeleteBackgroundAsync(app);
        }
    }

    private void TasksList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Delete && activeSection == TasksSection && SelectedTask is { } task)
        {
            e.Handled = true;
            _ = DeleteTaskAsync(task);
        }
    }

    private void Row_PointerEntered(object sender, PointerRoutedEventArgs e) => RowMenu.Hover(sender, true);

    private void Row_PointerExited(object sender, PointerRoutedEventArgs e) => RowMenu.Hover(sender, false);

    private void RowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: StartupRow row }) return;
        RowList.SelectedItem = row;
        RowMenu.Show(BuildStartupMenu(row), sender);
    }

    private void BgRowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BackgroundAppRow row }) return;
        BackgroundList.SelectedItem = row;
        RowMenu.Show(BuildBackgroundMenu(row), sender);
    }

    private void TasksRowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ScheduledTaskRow row }) return;
        TasksList.SelectedItem = row;
        RowMenu.Show(BuildTaskMenu(row), sender);
    }

    private void RowList_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var source = e.OriginalSource as FrameworkElement;
        StartupRow? row = source?.DataContext as StartupRow ?? (source as ListViewItem)?.Content as StartupRow ?? RowList.SelectedItem as StartupRow;
        if (source is null || row is null) return;
        RowList.SelectedItem = row;
        ShowFlyout(BuildStartupMenu(row), source, e);
    }

    private void BackgroundList_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var source = e.OriginalSource as FrameworkElement;
        BackgroundAppRow? row = source?.DataContext as BackgroundAppRow ?? (source as ListViewItem)?.Content as BackgroundAppRow ?? BackgroundList.SelectedItem as BackgroundAppRow;
        if (source is null || row is null) return;
        BackgroundList.SelectedItem = row;
        ShowFlyout(BuildBackgroundMenu(row), source, e);
    }

    private void TasksList_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var source = e.OriginalSource as FrameworkElement;
        ScheduledTaskRow? row = source?.DataContext as ScheduledTaskRow ?? (source as ListViewItem)?.Content as ScheduledTaskRow ?? TasksList.SelectedItem as ScheduledTaskRow;
        if (source is null || row is null) return;
        TasksList.SelectedItem = row;
        ShowFlyout(BuildTaskMenu(row), source, e);
    }

    private static void ShowFlyout(MenuFlyout menu, FrameworkElement source, ContextRequestedEventArgs e)
    {
        if (e.TryGetPosition(source, out Windows.Foundation.Point point)) menu.ShowAt(source, point);
        else menu.ShowAt(source);
        e.Handled = true;
    }

    private MenuFlyout BuildStartupMenu(StartupRow row)
    {
        StartupApp app = row.App;
        bool hasPath = app.ExecutablePath.Length > 0;
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(app.Enabled ? Loc.Get("Startup_Disable") : Loc.Get("Startup_Enable"), app.Enabled ? "\uE7E8" : "\uE768",
            (_, _) => _ = SetStartupEnabledAsync(app, !app.Enabled), !app.Locked));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Menu_OpenLocation"), "\uE838", (_, _) => ProcessActions.OpenFileLocation(app.ExecutablePath), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Proc_Properties"), "\uE946", (_, _) => ProcessActions.ShowProperties(app.ExecutablePath), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Startup_CopyCommand"), "\uE8C8", (_, _) => ProcessActions.CopyText(app.Command)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Tasks_Delete"), "\uE74D", (_, _) => _ = DeleteStartupAsync(app), app.CanDelete));
        return menu;
    }

    private MenuFlyout BuildBackgroundMenu(BackgroundAppRow row)
    {
        BackgroundApp app = row.App;
        bool editable = app.CanEdit;
        bool hasExe = app.ExecutablePath.Length > 0;
        bool hasLocation = hasExe || app.InstallLocation.Length > 0;

        var menu = new MenuFlyout();
        menu.Items.Add(ToggleItem(Loc.Get("BgApps_Always"), app.EffectivePermission == BackgroundAppPermission.Always,
            (_, _) => _ = SetBackgroundPermissionAsync(app, BackgroundAppPermission.Always), editable));
        menu.Items.Add(ToggleItem(Loc.Get("BgApps_PowerOptimized"), app.EffectivePermission == BackgroundAppPermission.PowerOptimized,
            (_, _) => _ = SetBackgroundPermissionAsync(app, BackgroundAppPermission.PowerOptimized), editable));
        menu.Items.Add(ToggleItem(Loc.Get("BgApps_Never"), app.EffectivePermission == BackgroundAppPermission.Never,
            (_, _) => _ = SetBackgroundPermissionAsync(app, BackgroundAppPermission.Never), editable));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Menu_OpenLocation"), "\uE838", (_, _) => OpenBackgroundLocation(app), hasLocation));
        menu.Items.Add(MenuItem(Loc.Get("Proc_Properties"), "\uE946", (_, _) => ProcessActions.ShowProperties(app.ExecutablePath), hasExe));
        menu.Items.Add(MenuItem(Loc.Get("BgApps_CopyPackage"), "\uE8C8", (_, _) => ProcessActions.CopyText(app.PackageFamilyName)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Tasks_Delete"), "\uE74D", (_, _) => _ = DeleteBackgroundAsync(app), app.CanDelete));
        return menu;
    }

    private MenuFlyout BuildTaskMenu(ScheduledTaskRow row)
    {
        ScheduledTaskEntry task = row.Task;
        bool hasPath = task.ExecutablePath.Length > 0;
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(task.Enabled ? Loc.Get("Startup_Disable") : Loc.Get("Startup_Enable"), task.Enabled ? "\uE7E8" : "\uE768",
            (_, _) => _ = SetTaskEnabledAsync(task, !task.Enabled)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Menu_OpenLocation"), "\uE838", (_, _) => ProcessActions.OpenFileLocation(task.ExecutablePath), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Proc_Properties"), "\uE946", (_, _) => ProcessActions.ShowProperties(task.ExecutablePath), hasPath));
        menu.Items.Add(MenuItem(Loc.Get("Startup_CopyCommand"), "\uE8C8", (_, _) => ProcessActions.CopyText(task.Command.Length > 0 ? task.Command : task.Path)));
        menu.Items.Add(MenuItem(Loc.Get("Tasks_CopyPath"), "\uE8C8", (_, _) => ProcessActions.CopyText(task.Path)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Loc.Get("Tasks_Delete"), "\uE74D", (_, _) => _ = DeleteTaskAsync(task)));
        return menu;
    }

    private static MenuFlyoutItem MenuItem(string text, string glyph, RoutedEventHandler click, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        item.Click += click;
        return item;
    }

    private static ToggleMenuFlyoutItem ToggleItem(string text, bool isChecked, RoutedEventHandler click, bool enabled = true)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = isChecked, IsEnabled = enabled };
        item.Click += click;
        return item;
    }

    // ===== Toolbar buttons =====

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (activeSection == StartupSection && SelectedStartup is { } app) _ = SetStartupEnabledAsync(app, !app.Enabled);
        else if (activeSection == TasksSection && SelectedTask is { } task) _ = SetTaskEnabledAsync(task, !task.Enabled);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (activeSection == StartupSection && SelectedStartup is { CanDelete: true } app) _ = DeleteStartupAsync(app);
        else if (activeSection == BackgroundSection && SelectedBackground is { CanDelete: true } bg) _ = DeleteBackgroundAsync(bg);
        else if (activeSection == TasksSection && SelectedTask is { } task) _ = DeleteTaskAsync(task);
    }

    private void PermAlways_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBackground is { } app) _ = SetBackgroundPermissionAsync(app, BackgroundAppPermission.Always);
    }

    private void PermOptimized_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBackground is { } app) _ = SetBackgroundPermissionAsync(app, BackgroundAppPermission.PowerOptimized);
    }

    private void PermNever_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedBackground is { } app) _ = SetBackgroundPermissionAsync(app, BackgroundAppPermission.Never);
    }

    private void OpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (activeSection == StartupSection && SelectedStartup is { } app) ProcessActions.OpenFileLocation(app.ExecutablePath);
        else if (activeSection == BackgroundSection && SelectedBackground is { } bg) OpenBackgroundLocation(bg);
        else if (activeSection == TasksSection && SelectedTask is { } task) ProcessActions.OpenFileLocation(task.ExecutablePath);
    }

    private void Properties_Click(object sender, RoutedEventArgs e)
    {
        if (activeSection == StartupSection && SelectedStartup is { } app) ProcessActions.ShowProperties(app.ExecutablePath);
        else if (activeSection == BackgroundSection && SelectedBackground is { } bg) ProcessActions.ShowProperties(bg.ExecutablePath);
        else if (activeSection == TasksSection && SelectedTask is { } task) ProcessActions.ShowProperties(task.ExecutablePath);
    }

    private void CopyCommand_Click(object sender, RoutedEventArgs e)
    {
        if (activeSection == StartupSection && SelectedStartup is { } app) ProcessActions.CopyText(app.Command);
        else if (activeSection == BackgroundSection && SelectedBackground is { } bg) ProcessActions.CopyText(bg.PackageFamilyName);
        else if (activeSection == TasksSection && SelectedTask is { } task) ProcessActions.CopyText(task.Command.Length > 0 ? task.Command : task.Path);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = ReloadAllAsync();

    private static void OpenBackgroundLocation(BackgroundApp app)
    {
        if (app.ExecutablePath.Length > 0)
        {
            ProcessActions.OpenFileLocation(app.ExecutablePath);
        }
        else if (app.InstallLocation.Length > 0 && Directory.Exists(app.InstallLocation))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{app.InstallLocation}\"") { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
            }
        }
    }

    // ===== Actions =====

    private async Task SetStartupEnabledAsync(StartupApp app, bool enabled)
    {
        string? error = null;
        if (!app.AllUsers || FirewallRules.IsElevated)
        {
            try
            {
                await Task.Run(() => StartupApps.SetEnabled(app, enabled));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                error = ex.Message;
            }
        }
        else
        {
            error = await ElevatedHelper.RunAsync(
                [enabled ? Program.StartupEnableArgument : Program.StartupDisableArgument, app.Source.ToString(), app.Name]);
        }
        await ReloadStartupAsync();
        if (error is not null) await Dialogs.ShowAsync(XamlRoot, Loc.F("Startup_NotChanged", app.DisplayName), error);
    }

    private async Task DeleteStartupAsync(StartupApp app)
    {
        if (!app.CanDelete) return;
        string message = Loc.F("Startup_DeleteText", StartupApps.DescribeLocation(app), app.Command);
        if (app.AllUsers)
        {
            message += Environment.NewLine + Environment.NewLine + Loc.Get("Startup_DeleteAllUsersWarning");
        }
        if (!await Dialogs.ConfirmAsync(XamlRoot, Loc.F("Startup_DeleteTitle", app.DisplayName), message, Loc.Get("Tasks_Delete")))
        {
            return;
        }

        string? error = null;
        if (!app.AllUsers || FirewallRules.IsElevated)
        {
            try
            {
                await Task.Run(() => StartupApps.Delete(app));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
            {
                error = ex.Message;
            }
        }
        else
        {
            error = await ElevatedHelper.RunAsync(
                [Program.StartupDeleteArgument, app.Source.ToString(), app.Name],
                withResultFile: true);
        }

        if (error is null && string.Equals(selectedStartupKey, app.Key, StringComparison.OrdinalIgnoreCase))
        {
            selectedStartupKey = null;
        }
        await ReloadStartupAsync();
        if (error is not null) await Dialogs.ShowAsync(XamlRoot, Loc.F("Startup_NotDeleted", app.DisplayName), error);
    }

    private async Task SetBackgroundPermissionAsync(BackgroundApp app, BackgroundAppPermission permission)
    {
        string? error = null;
        try
        {
            await Task.Run(() => BackgroundApps.SetPermission(app.PackageFamilyName, permission));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
        {
            error = ex.Message;
        }
        await ReloadBackgroundAsync();
        if (error is not null) await Dialogs.ShowAsync(XamlRoot, Loc.F("BgApps_NotChanged", app.DisplayName), error);
    }

    private async Task DeleteBackgroundAsync(BackgroundApp app)
    {
        if (!app.CanDelete) return;
        string message = Loc.F("BgApps_DeleteText", app.PackageFamilyName);
        if (!await Dialogs.ConfirmAsync(XamlRoot, Loc.F("BgApps_DeleteTitle", app.DisplayName), message, Loc.Get("Tasks_Delete")))
        {
            return;
        }

        string? error = null;
        try
        {
            await Task.Run(() => BackgroundApps.Delete(app.PackageFamilyName));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
        {
            error = ex.Message;
        }

        if (error is null && string.Equals(selectedBackgroundKey, app.Key, StringComparison.OrdinalIgnoreCase))
        {
            selectedBackgroundKey = null;
        }
        await ReloadBackgroundAsync();
        if (error is not null) await Dialogs.ShowAsync(XamlRoot, Loc.F("BgApps_NotDeleted", app.DisplayName), error);
    }

    private async Task SetTaskEnabledAsync(ScheduledTaskEntry task, bool enabled)
    {
        string? error = null;
        bool tryDirect = FirewallRules.IsElevated || !task.RequiresElevation;
        bool needsElevation = !tryDirect;

        if (tryDirect)
        {
            try
            {
                await Task.Run(() => ScheduledTasks.SetEnabled(task.Path, enabled));
            }
            catch (UnauthorizedAccessException ex)
            {
                if (!FirewallRules.IsElevated) needsElevation = true;
                else error = ex.Message;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or ArgumentException)
            {
                error = ex.Message;
            }
        }

        if (needsElevation)
        {
            error = await ElevatedHelper.RunAsync(
                [enabled ? Program.TaskEnableArgument : Program.TaskDisableArgument, task.Path],
                withResultFile: true);
        }

        await ReloadTasksAsync();
        if (error is not null) await Dialogs.ShowAsync(XamlRoot, Loc.F("Tasks_NotChanged", task.Name), error);
    }

    private async Task DeleteTaskAsync(ScheduledTaskEntry task)
    {
        string message = Loc.F("Tasks_DeleteText", task.Path);
        if (task.IsWindowsTask)
        {
            message += Environment.NewLine + Environment.NewLine + Loc.Get("Tasks_DeleteWindowsWarning");
        }
        if (!await Dialogs.ConfirmAsync(XamlRoot, Loc.F("Tasks_DeleteTitle", task.Name), message, Loc.Get("Tasks_Delete")))
        {
            return;
        }

        string? error = null;
        bool tryDirect = FirewallRules.IsElevated || !task.RequiresElevation;
        bool needsElevation = !tryDirect;

        if (tryDirect)
        {
            try
            {
                await Task.Run(() => ScheduledTasks.Delete(task.Path));
            }
            catch (UnauthorizedAccessException ex)
            {
                if (!FirewallRules.IsElevated) needsElevation = true;
                else error = ex.Message;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or ArgumentException)
            {
                error = ex.Message;
            }
        }

        if (needsElevation)
        {
            error = await ElevatedHelper.RunAsync(
                [Program.TaskDeleteArgument, task.Path],
                withResultFile: true);
        }

        if (error is null && string.Equals(selectedTaskKey, task.Key, StringComparison.OrdinalIgnoreCase))
        {
            selectedTaskKey = null;
        }
        await ReloadTasksAsync();
        if (error is not null) await Dialogs.ShowAsync(XamlRoot, Loc.F("Tasks_NotDeleted", task.Name), error);
    }
}
