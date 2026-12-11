using BetterTaskManager.Fluent.Controls;
using BetterTaskManager.Fluent.Services;
using BetterTaskManager.Fluent.Views;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System.Reflection;
using Windows.Graphics;
using Windows.System;

namespace BetterTaskManager.Fluent;

public sealed partial class MainWindow : Window
{
    private OverviewPage? overview;
    private PerformancePage? performancePage;
    private RulesPage? rulesPage;
    private readonly PageSearchState pageSearch = new();
    private static readonly Dictionary<string, Type> Pages = new()
    {
        ["Overview"] = typeof(OverviewPage),
        ["Processes"] = typeof(ProcessesPage),
        ["Performance"] = typeof(PerformancePage),
        ["Rules"] = typeof(RulesPage),
        ["Network"] = typeof(NetworkPage),
        ["Disk"] = typeof(DiskPage),
        ["History"] = typeof(HistoryPage),
        ["Startup"] = typeof(StartupPage),
        ["Settings"] = typeof(SettingsPage)
    };

    public MainWindow()
    {
        InitializeComponent();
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

        // Limited mode lives in the pane footer card; the old bar across the top stays closed.
        ElevationBar.IsOpen = false;
        LimitedCard.Visibility = App.Monitor.IsElevated ? Visibility.Collapsed : Visibility.Visible;
        LimitedText.Text = ElevationBar.Message;
        VersionText.Text = "v" + (System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0];
        MachineText.Text = Environment.MachineName;
        MachineStats.Text = Loc.Get("Design_Collecting");
        LiveText.Text = Loc.Get("Status_Waiting");
        SourceText.Text = Loc.Get("Status_SourceUnknown");
        // "Replace Windows Task Manager" was on and the redirect is gone: say so instead of silently opening Windows'.
        TaskManagerSwitch.RememberExistingChoice();
        ReplaceLostBar.IsOpen = TaskManagerSwitch.WasRemoved;
        ReplaceLostBar.Closed += (_, args) =>
        {
            if (args.Reason == InfoBarCloseReason.CloseButton) App.Settings.ReplaceTaskManagerWanted = false;
        };
        // Remember when the user closes the notice, so it does not reappear on every launch.
        ElevationBar.Closed += (_, args) =>
        {
            if (args.Reason == InfoBarCloseReason.CloseButton) App.Settings.HideElevationNotice = true;
        };
        string limitedMessage = ElevationBar.Message;
        // A failed collection leaves the last numbers on screen: say so until a new snapshot arrives.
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
        AddAccelerator(VirtualKey.Number0, () => Navigate("Overview"));
        AddAccelerator(VirtualKey.Number1, () => Navigate("Processes"));
        AddAccelerator(VirtualKey.Number2, () => Navigate("Performance"));
        AddAccelerator(VirtualKey.Number3, () => Navigate("Network"));
        AddAccelerator(VirtualKey.Number4, () => Navigate("Disk"));
        AddAccelerator(VirtualKey.Number5, () => Navigate("History"));
        AddAccelerator(VirtualKey.Number6, () => Navigate("Startup"));
        AddAccelerator(VirtualKey.Number7, () => Navigate("Rules"));
        AddAccelerator(VirtualKey.F, () => SearchBox.Focus(FocusState.Keyboard));
        AddAccelerator(VirtualKey.K, () => SearchBox.Focus(FocusState.Keyboard));
        AddAccelerator(VirtualKey.P, () => App.Monitor.Paused = !App.Monitor.Paused);
        AddAccelerator((VirtualKey)188, () => Navigate("Settings"));

        string[] args = Environment.GetCommandLineArgs();
        int pageIndex = Array.IndexOf(args, "--page");
        string startPage = pageIndex >= 0 && pageIndex + 1 < args.Length ? args[pageIndex + 1] : "Overview";
        // The Memory page is now a section of the Performance page.
        if (startPage == "Memory")
        {
            App.Settings.PerformanceSection = PerformancePage.MemorySection;
            startPage = "Performance";
        }
        else if (startPage is StartupPage.BackgroundSection or StartupPage.TasksSection)
        {
            App.Settings.StartupSection = startPage;
            startPage = "Startup";
        }
        // The settings entry only exists once the NavigationView template has loaded.
        if (startPage == "Settings") Navigation.Loaded += (_, _) => Navigation.SelectedItem = Navigation.SettingsItem;
        else if (!TryNavigate(startPage))
        {
            Navigation.SelectedItem = Navigation.MenuItems[0];
        }
    }

    /// <summary>The strip at the bottom: whether the numbers are live and which process measures them.</summary>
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

    /// <summary>Opens a page by its tag; "Memory" and "Tuning" open those sections of the Performance page.</summary>
    public void NavigatePage(string tag, string? search = null)
    {
        if (tag is "Memory" or "Tuning" or "Cpu")
        {
            Navigate("Performance", search);
            if (ContentFrame.Content is PerformancePage page) page.ShowSection(tag);
            return;
        }
        if (tag is StartupPage.BackgroundSection or StartupPage.TasksSection)
        {
            Navigate("Startup", search);
            if (ContentFrame.Content is StartupPage page) page.ShowSection(tag);
            return;
        }
        Navigate(tag, search);
    }

    /// <summary>Opens the Rules page with one app's rules.</summary>
    public void ShowRules(string path)
    {
        Navigate("Rules");
        if (ContentFrame.Content is RulesPage page) page.ShowApp(path);
    }

    /// <summary>Opens the Startup page on the Background apps tab, optionally focusing one packaged app.</summary>
    public void ShowBackgroundApps(string? packageFamily = null)
    {
        Navigate("Startup", "");
        if (ContentFrame.Content is StartupPage page) page.ShowSection(StartupPage.BackgroundSection, packageFamily);
    }

    /// <summary>Opens the blocked log on the Rules page.</summary>
    public void ShowBlockedLog()
    {
        Navigate("Rules");
        if (ContentFrame.Content is RulesPage page) page.ShowBlocked();
    }

    /// <summary>Opens the Processes page with every app, largest first by the given column.</summary>
    public void ShowProcessesSorted(string column)
    {
        Navigate("Processes", "");
        if (ContentFrame.Content is ProcessesPage page) page.ShowSorted(column);
    }

    /// <summary>Opens the Network page with all apps, the busiest first.</summary>
    public void ShowNetworkBusiest()
    {
        Navigate("Network", "");
        if (ContentFrame.Content is NetworkPage page) page.ShowBusiest();
    }

    private void UpdateNavigationChrome()
    {
        // Footer cards need the expanded pane; in the icon rail they would wrap into very tall strips.
        bool expanded = Navigation.DisplayMode == NavigationViewDisplayMode.Expanded && Navigation.IsPaneOpen;
        BrandPanel.Visibility = PaneFooterContent.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    internal string SearchForPage(string page) => pageSearch.GetForPage(page);

    public void SetSearch(string text)
    {
        pageSearch.Edit(text, fromUser: false);
        App.Monitor.SearchText = pageSearch.Text;
        SearchBox.Text = pageSearch.Text;
    }

    public void ShowProcess(BetterTaskManager.Core.Monitoring.ProcessSample process)
    {
        Navigate("Processes", "");
        if (ContentFrame.Content is ProcessesPage page) page.ShowProcess(process);
    }

    public void ShowAppNetwork(BetterTaskManager.Core.Monitoring.ProcessSample process)
    {
        Navigate("Network", "");
        if (ContentFrame.Content is NetworkPage page) page.ShowApp(process);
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
        string tag = args.IsSettingsSelected ? "Settings" : (args.SelectedItemContainer?.Tag as string ?? "Overview");
        currentTag = tag;
        // The destination must see its own query during Loaded, including when it is a cached page.
        SetSearch(pageSearch.Select(tag));
        if (Pages.TryGetValue(tag, out Type? page) && ContentFrame.Content?.GetType() != page)
        {
            try
            {
                if (tag == "Overview") ContentFrame.Content = overview ??= new OverviewPage();
                else if (tag == "Performance") ContentFrame.Content = performancePage ??= new PerformancePage();
                else if (tag == "Rules") ContentFrame.Content = rulesPage ??= new RulesPage();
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

    /// <summary>The page shown now, so typing in the search box on a page without a list can open Processes.</summary>
    private string currentTag = "Overview";

    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        Navigation.IsPaneOpen = !Navigation.IsPaneOpen;
        UpdateNavigationChrome();
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        string destination = pageSearch.Edit(sender.Text, args.Reason == AutoSuggestionBoxTextChangeReason.UserInput);
        App.Monitor.SearchText = pageSearch.Text;
        // The box stays usable on every page. Typing on a page without a list (Overview, Performance, Rules, Settings)
        // opens Processes, which then shows the search at once.
        if (destination != currentTag) Navigate(destination);
    }

    private void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape) return;
        if (!string.IsNullOrEmpty(SearchBox.Text)) SetSearch("");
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
