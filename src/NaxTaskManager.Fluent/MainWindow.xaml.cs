using NaxTaskManager.Fluent.Controls;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.Views;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System.Reflection;
using Windows.Graphics;
using Windows.System;

namespace NaxTaskManager.Fluent;

public sealed partial class MainWindow : Window
{
    private SystemPage? systemPage;
    private NetworkWorkspacePage? networkWorkspace;
    private readonly PageSearchState pageSearch = new();
    private string currentTag = "System";

    private static readonly Dictionary<string, Type> Pages = new()
    {
        ["System"] = typeof(SystemPage),
        ["Processes"] = typeof(ProcessesPage),
        ["Network"] = typeof(NetworkWorkspacePage),
        ["Autoruns"] = typeof(StartupPage),
        ["Settings"] = typeof(SettingsPage)
    };

    public MainWindow()
    {
        InitializeComponent();
        try
        {
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
        }
        catch
        {
            // Fall back to solid AppBackgroundBrush on environments without Mica support.
        }

        NavSystemItem.Content = Loc.Get("Nav_System");
        NavAutorunsItem.Content = Loc.Get("Nav_Autoruns");
        SearchBox.PlaceholderText = Loc.Get("Palette_Placeholder");
        Inspector.CloseRequested += CloseInspector;

        Navigation.DisplayModeChanged += (_, _) => UpdateNavigationChrome();
        Navigation.Loaded += (_, _) => UpdateNavigationChrome();
        Navigation.PaneOpened += (_, _) => UpdateNavigationChrome();
        Navigation.PaneClosed += (_, _) => UpdateNavigationChrome();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");
        AppWindow.Resize(new SizeInt32(Math.Max(1024, App.Settings.WindowWidth), Math.Max(700, App.Settings.WindowHeight)));
        AppWindow.Changed += (_, args) =>
        {
            if (args.DidPresenterChange || args.DidSizeChange)
            {
                App.Monitor.ViewSuspended = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };
            }
            if (args.DidSizeChange && AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored })
            {
                App.Settings.WindowWidth = AppWindow.Size.Width;
                App.Settings.WindowHeight = AppWindow.Size.Height;
            }
        };

        ElevationBar.IsOpen = false;
        LimitedCard.Visibility = App.Monitor.IsElevated ? Visibility.Collapsed : Visibility.Visible;
        LimitedText.Text = ElevationBar.Message;
        VersionText.Text = "v" + (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0];
        MachineText.Text = Environment.MachineName;
        MachineStats.Text = Loc.Get("Design_Collecting");
        LiveText.Text = Loc.Get("Status_Waiting");
        SourceText.Text = Loc.Get("Status_SourceUnknown");

        TaskManagerSwitch.RememberExistingChoice();
        ReplaceLostBar.IsOpen = TaskManagerSwitch.WasRemoved;
        ReplaceLostBar.Closed += (_, args) =>
        {
            if (args.Reason == InfoBarCloseReason.CloseButton) App.Settings.ReplaceTaskManagerWanted = false;
        };
        ElevationBar.Closed += (_, args) =>
        {
            if (args.Reason == InfoBarCloseReason.CloseButton) App.Settings.HideElevationNotice = true;
        };

        string limitedMessage = ElevationBar.Message;
        void onCollectionFailed(string message)
        {
            CollectionBar.Message = Loc.F("Collection_Failed", message);
            CollectionBar.IsOpen = true;
        }
        void onUpdated(Core.Monitoring.MonitorSnapshot snapshot)
        {
            CollectionBar.IsOpen = false;
            ElevationBar.Message = snapshot.System.PerProcessNetworkFromService
                ? Loc.Get("Limited_FeedMessage")
                : limitedMessage;
            LimitedText.Text = ElevationBar.Message;
            UpdateStatusStrip(snapshot);
        }
        void onPauseChanged()
        {
            if (App.Monitor.Latest is { } snapshot) UpdateStatusStrip(snapshot);
            else
            {
                LiveText.Text = Loc.Get(App.Monitor.Paused ? "Status_Paused" : "Status_Waiting");
                LiveDot.Fill = ThemeResources.GetBrush(WindowRoot, App.Monitor.Paused ? "StateWarnBrush" : "StateGoodBrush");
            }
        }
        App.Monitor.CollectionFailed += onCollectionFailed;
        App.Monitor.Updated += onUpdated;
        App.Monitor.PauseChanged += onPauseChanged;
        Closed += (_, _) =>
        {
            App.Monitor.CollectionFailed -= onCollectionFailed;
            App.Monitor.Updated -= onUpdated;
            App.Monitor.PauseChanged -= onPauseChanged;
        };
        ApplyTheme(App.Settings.Theme);
        WindowRoot.ActualThemeChanged += (_, _) =>
        {
            UpdateCaptionButtons();
            if (App.Monitor.Latest is { } snapshot) UpdateStatusStrip(snapshot);
            else LiveDot.Fill = ThemeResources.GetBrush(WindowRoot, App.Monitor.Paused ? "StateWarnBrush" : "StateIdleBrush");
        };
        UpdateCaptionButtons();

        WindowRoot.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        AddAccelerator(VirtualKey.Number1, () => Navigate("System"));
        AddAccelerator(VirtualKey.Number2, () => Navigate("Processes"));
        AddAccelerator(VirtualKey.Number3, () => Navigate("Network"));
        AddAccelerator(VirtualKey.Number4, () => Navigate("Autoruns"));
        AddAccelerator(VirtualKey.F, FocusPalette);
        AddAccelerator(VirtualKey.K, FocusPalette);
        AddAccelerator(VirtualKey.P, () => App.Monitor.Paused = !App.Monitor.Paused);
        AddAccelerator((VirtualKey)188, () => Navigate("Settings"));

        string[] args = Environment.GetCommandLineArgs();
        int pageIndex = Array.IndexOf(args, "--page");
        string startPage = pageIndex >= 0 && pageIndex + 1 < args.Length ? args[pageIndex + 1] : "System";
        NavigateInitialPage(startPage);
    }

    public bool IsInspectorOpen => Inspector.Visibility == Visibility.Visible;
    public event Action<bool>? InspectorVisibilityChanged;

    public void InspectApp(string? executablePath, string? displayName = null, string? groupKey = null, string? packageFamily = null, IReadOnlyList<(int Pid, long CreateTime)>? explicitProcesses = null)
    {
        Inspector.Inspect(executablePath, displayName, groupKey, packageFamily, explicitProcesses);
        bool changed = Inspector.Visibility != Visibility.Visible;
        Inspector.Visibility = Visibility.Visible;
        if (changed) InspectorVisibilityChanged?.Invoke(true);
    }

    public void CloseInspector()
    {
        bool changed = Inspector.Visibility != Visibility.Collapsed;
        Inspector.Visibility = Visibility.Collapsed;
        if (changed) InspectorVisibilityChanged?.Invoke(false);
    }

    private void FocusPalette()
    {
        SearchBox.Focus(FocusState.Keyboard);
        UpdatePaletteSuggestions(SearchBox.Text);
        SearchBox.IsSuggestionListOpen = true;
    }

    private void NavigateInitialPage(string startPage)
    {
        if (startPage == "Settings")
        {
            Navigation.Loaded += (_, _) => Navigation.SelectedItem = Navigation.SettingsItem;
            return;
        }
        NavigatePage(startPage);
        if (Navigation.SelectedItem is null && Navigation.MenuItems.Count > 0)
        {
            Navigation.SelectedItem = Navigation.MenuItems[0];
        }
    }

    private void UpdateStatusStrip(Core.Monitoring.MonitorSnapshot snapshot)
    {
        MachineStats.Text = Loc.F("Design_MachineStats", Format.WholePercent(snapshot.System.CpuPercent), Format.WholePercent(snapshot.System.Memory.LoadPercent));
        bool paused = App.Monitor.Paused;
        LiveDot.Fill = ThemeResources.GetBrush(WindowRoot, paused ? "StateWarnBrush" : "StateGoodBrush");
        LiveText.Text = paused ? Loc.Get("Status_Paused") : Loc.F("Status_Live", snapshot.Timestamp.ToLocalTime().ToString("T", System.Globalization.CultureInfo.CurrentCulture));
        SourceText.Text = snapshot.System.PerProcessNetworkFromService ? Loc.Get("Status_SourceService")
            : App.Monitor.IsElevated ? Loc.Get("Status_SourceOwn")
            : Loc.Get("Status_SourceNone");
    }

    public void ApplyTheme(string theme)
    {
        WindowRoot.RequestedTheme = theme switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        UpdateCaptionButtons();
    }

    private void UpdateCaptionButtons()
    {
        bool dark = WindowRoot.ActualTheme == ElementTheme.Dark;
        AppWindow.TitleBar.ButtonForegroundColor = dark ? Colors.White : Colors.Black;
        AppWindow.TitleBar.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        AppWindow.TitleBar.ButtonPressedForegroundColor = dark ? Colors.White : Colors.Black;
        AppWindow.TitleBar.ButtonInactiveForegroundColor = dark ? Windows.UI.Color.FromArgb(140, 255, 255, 255) : Windows.UI.Color.FromArgb(140, 0, 0, 0);
        AppWindow.TitleBar.ButtonHoverBackgroundColor = dark ? Windows.UI.Color.FromArgb(24, 255, 255, 255) : Windows.UI.Color.FromArgb(24, 0, 0, 0);
        AppWindow.TitleBar.ButtonPressedBackgroundColor = dark ? Windows.UI.Color.FromArgb(40, 255, 255, 255) : Windows.UI.Color.FromArgb(40, 0, 0, 0);
    }

    /// <summary>Routes both consolidated workspace tags and legacy page/section names cleanly.</summary>
    public void NavigatePage(string tag, string? search = null)
    {
        if (tag is "Overview" or "Performance" or "Memory" or "Tuning" or "Cpu" or "Disk")
        {
            string section = tag == "Performance" ? App.Settings.PerformanceSection : tag;
            Navigate("System", search);
            if (ContentFrame.Content is SystemPage page) page.ShowSection(section);
            return;
        }
        if (tag is "History" or "Rules" or "Blocked")
        {
            string scope = tag switch
            {
                "History" => NetworkWorkspacePage.TodayScope,
                "Rules" => NetworkWorkspacePage.RulesScope,
                _ => NetworkWorkspacePage.BlockedScope
            };
            Navigate("Network", search);
            if (ContentFrame.Content is NetworkWorkspacePage page) page.ShowScope(scope);
            return;
        }
        if (tag is "Startup" or StartupPage.BackgroundSection or StartupPage.TasksSection)
        {
            string section = tag == "Startup" ? StartupPage.StartupSection : tag;
            App.Settings.StartupSection = section;
            Navigate("Autoruns", search);
            if (ContentFrame.Content is StartupPage page) page.ShowSection(section);
            return;
        }
        Navigate(tag, search);
    }

    /// <summary>Opens the Network workspace on the Rules view focused on one app.</summary>
    public void ShowRules(string path)
    {
        Navigate("Network");
        if (ContentFrame.Content is NetworkWorkspacePage page) page.ShowRules(path);
    }

    /// <summary>Opens Autoruns on the Background apps filter, optionally focusing one packaged app.</summary>
    public void ShowBackgroundApps(string? packageFamily = null)
    {
        Navigate("Autoruns", "");
        if (ContentFrame.Content is StartupPage page) page.ShowSection(StartupPage.BackgroundSection, packageFamily);
    }

    /// <summary>Opens the blocked connections log in the Network workspace.</summary>
    public void ShowBlockedLog()
    {
        Navigate("Network");
        if (ContentFrame.Content is NetworkWorkspacePage page) page.ShowBlocked();
    }

    /// <summary>Opens the Processes page with every app, largest first by the given column.</summary>
    public void ShowProcessesSorted(string column)
    {
        Navigate("Processes", "");
        if (ContentFrame.Content is ProcessesPage page) page.ShowSorted(column);
    }

    /// <summary>Opens the Network workspace on Live with all apps, busiest first.</summary>
    public void ShowNetworkBusiest()
    {
        Navigate("Network", "");
        if (ContentFrame.Content is NetworkWorkspacePage page) page.ShowBusiest();
    }

    private void UpdateNavigationChrome()
    {
        bool expanded = Navigation.DisplayMode == NavigationViewDisplayMode.Expanded && Navigation.IsPaneOpen;
        BrandPanel.Visibility = PaneFooterContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    internal string SearchForPage(string page)
    {
        if (page == "Startup") return pageSearch.GetForPage("Autoruns");
        return pageSearch.GetForPage(page);
    }

    public void SetSearch(string text)
    {
        pageSearch.Edit(text, fromUser: false);
        App.Monitor.SearchText = pageSearch.Text;
        SearchBox.Text = pageSearch.Text;
    }

    public void ShowProcess(Core.Monitoring.ProcessSample process)
    {
        Navigate("Processes", "");
        if (ContentFrame.Content is ProcessesPage page) page.ShowProcess(process);
    }

    public void ShowAppNetwork(Core.Monitoring.ProcessSample process)
    {
        Navigate("Network", "");
        if (ContentFrame.Content is NetworkWorkspacePage page) page.ShowApp(process);
    }

    private void Navigate(string tag, string? search = null) => TryNavigate(tag, search);

    private bool TryNavigate(string tag, string? search = null)
    {
        if (search is not null)
        {
            pageSearch.SetForPage(tag, search);
            if (currentTag == tag) SetSearch(search);
        }
        if (tag == "Settings")
        {
            if (Navigation.SettingsItem is not null) Navigation.SelectedItem = Navigation.SettingsItem;
            else Navigation.Loaded += (_, _) => Navigation.SelectedItem = Navigation.SettingsItem;
            return true;
        }
        foreach (object item in Navigation.MenuItems)
        {
            if (item is NavigationViewItem navigationItem && Equals(navigationItem.Tag, tag))
            {
                Navigation.SelectedItem = navigationItem;
                return true;
            }
        }
        return false;
    }

    private void Navigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        string tag = args.IsSettingsSelected ? "Settings" : (args.SelectedItemContainer?.Tag as string ?? "System");
        currentTag = tag;
        SetSearch(pageSearch.Select(tag));
        if (Pages.TryGetValue(tag, out Type? page) && ContentFrame.Content?.GetType() != page)
        {
            try
            {
                if (tag == "System") ContentFrame.Content = systemPage ??= new SystemPage();
                else if (tag == "Network") ContentFrame.Content = networkWorkspace ??= new NetworkWorkspacePage();
                else
                {
                    ContentFrame.Navigate(page, null, new EntranceNavigationTransitionInfo());
                    ContentFrame.BackStack.Clear();
                }
            }
            catch (Exception ex)
            {
                CrashLog.Write(ex);
                throw;
            }
        }
    }

    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        Navigation.IsPaneOpen = !Navigation.IsPaneOpen;
        UpdateNavigationChrome();
    }

    // ===== Global Command Palette =====

    private CommandPaletteItem[] BuildPaletteCommands()
    {
        return
        [
            new("cmd:standby", Loc.Get("Perf_ClearStandby"), Loc.Get("Palette_ActionMemory"), CommandItemKind.Action, "\uE81E", Keywords: "standby ram cache free memory trim"),
            new("cmd:trim", Loc.Get("Perf_Trim"), Loc.Get("Palette_ActionMemory"), CommandItemKind.Action, "\uE9F5", Keywords: "trim working set ram memory free"),
            new("cmd:pause", App.Monitor.Paused ? Loc.Get("Palette_Resume") : Loc.Get("Palette_Pause"), Loc.Get("Palette_ActionMonitor"), CommandItemKind.Action, "\uE769", Keywords: "pause resume freeze stop"),
            new("cmd:blocked", Loc.Get("Palette_BlockedAction"), Loc.Get("Palette_ActionNetwork"), CommandItemKind.Action, "\uE72E", Keywords: "blocked firewall drops wfp"),
            new("cmd:rules", Loc.Get("RulesPage_Title"), Loc.Get("Palette_ActionNetwork"), CommandItemKind.Action, "\uE8D7", Keywords: "rules firewall memory limit"),
            new("page:System", Loc.Get("Nav_System"), Loc.Get("Palette_Workspace"), CommandItemKind.Page, "\uE80F", Keywords: "overview cpu memory disk performance"),
            new("page:Processes", Loc.Get("Nav_Processes"), Loc.Get("Palette_Workspace"), CommandItemKind.Page, "\uE9F5", Keywords: "processes apps tasks pid"),
            new("page:Network", Loc.Get("Nav_Network"), Loc.Get("Palette_Workspace"), CommandItemKind.Page, "\uE968", Keywords: "network connections history dns"),
            new("page:Autoruns", Loc.Get("Nav_Autoruns"), Loc.Get("Palette_Workspace"), CommandItemKind.Page, "\uE7B5", Keywords: "startup background scheduled tasks autoruns"),
            new("page:Settings", Loc.Get("Palette_Settings"), Loc.Get("Palette_Workspace"), CommandItemKind.Page, "\uE713", Keywords: "settings language theme refresh")
        ];
    }

    private void UpdatePaletteSuggestions(string? query)
    {
        var processes = App.Monitor.Latest?.Processes ?? [];
        var rulePaths = App.Monitor.Policies.Keys
            .Concat(App.Monitor.BlockedPaths)
            .Concat(App.Monitor.MemoryRules.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        SearchBox.ItemsSource = CommandPalette.Search(query, BuildPaletteCommands(), processes, rulePaths);
    }

    private void SearchBox_GotFocus(object sender, RoutedEventArgs e) => UpdatePaletteSuggestions(SearchBox.Text);

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            UpdatePaletteSuggestions(sender.Text);
        }
        string destination = pageSearch.Edit(sender.Text, args.Reason == AutoSuggestionBoxTextChangeReason.UserInput);
        App.Monitor.SearchText = pageSearch.Text;
        if (destination != currentTag) Navigate(destination);
    }

    private void SearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is CommandPaletteItem chosen)
        {
            ExecutePaletteItem(chosen);
        }
    }

    private void ExecutePaletteItem(CommandPaletteItem item)
    {
        SearchBox.IsSuggestionListOpen = false;
        if (item.Kind == CommandItemKind.App)
        {
            InspectApp(item.TargetPath, item.Title, item.GroupKey);
            return;
        }
        if (item.Id.StartsWith("page:", StringComparison.Ordinal))
        {
            NavigatePage(item.Id["page:".Length..]);
            return;
        }
        switch (item.Id)
        {
            case "cmd:standby":
                Navigate("System");
                if (ContentFrame.Content is SystemPage s1) _ = s1.TriggerCleanupAsync("Standby");
                break;
            case "cmd:trim":
                Navigate("System");
                if (ContentFrame.Content is SystemPage s2) _ = s2.TriggerCleanupAsync("Trim");
                break;
            case "cmd:pause":
                App.Monitor.Paused = !App.Monitor.Paused;
                break;
            case "cmd:blocked":
                ShowBlockedLog();
                break;
            case "cmd:rules":
                NavigatePage("Rules");
                break;
        }
    }

    private void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape) return;
        if (!string.IsNullOrEmpty(SearchBox.Text)) SetSearch("");
        SearchBox.IsSuggestionListOpen = false;
        if (ContentFrame.Content is Control content) content.Focus(FocusState.Programmatic);
        else Navigation.Focus(FocusState.Programmatic);
        e.Handled = true;
    }

    private void RestartElevated_Click(object sender, RoutedEventArgs e) => App.RestartElevated();

    private async void RestoreReplace_Click(object sender, RoutedEventArgs e)
    {
        RestoreReplaceButton.IsEnabled = false;
        try
        {
            string? error = await TaskManagerSwitch.SetAsync(true);
            if (error is null) ReplaceLostBar.IsOpen = false;
            else ReplaceLostBar.Message = error;
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            ReplaceLostBar.Message = ex.Message;
        }
        finally
        {
            RestoreReplaceButton.IsEnabled = true;
        }
    }

    private void AddAccelerator(VirtualKey key, Action action)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
        accelerator.Invoked += (_, args) =>
        {
            action();
            args.Handled = true;
        };
        WindowRoot.KeyboardAccelerators.Add(accelerator);
    }
}
