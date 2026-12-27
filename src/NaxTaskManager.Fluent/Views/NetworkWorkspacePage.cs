using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Fluent.Controls;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;

namespace NaxTaskManager.Fluent.Views;

/// <summary>
/// Unified Network workspace (zero 6-tab pill strip): one compact toolbar with a Time Range dropdown (Live, Today,
/// 7 days, 30 days), filter toggle chips (Blocked only, Rules), and live throughput summary.
/// </summary>
public sealed class NetworkWorkspacePage : Page
{
    public const string LiveScope = "Live";
    public const string TodayScope = "Today";
    public const string WeekScope = "Week";
    public const string MonthScope = "Month";
    public const string BlockedScope = "Blocked";
    public const string RulesScope = "Rules";

    private readonly ComboBox rangeBox = new() { MinWidth = 132, VerticalAlignment = VerticalAlignment.Center };
    private readonly ToggleButton blockedChip;
    private readonly ToggleButton rulesChip;
    private readonly TextBlock liveRateText = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid contentHost = new();

    private NetworkPage? livePage;
    private HistoryPage? historyPage;
    private Border? blockedCard;
    private BlockedLogView? blockedView;
    private RulesPage? rulesPage;
    private string activeScope = LiveScope;
    private string lastTimeScope = LiveScope;
    private bool switching;

    public NetworkWorkspacePage()
    {
        NavigationCacheMode = NavigationCacheMode.Required;
        liveRateText.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Compact unified toolbar
        var header = new Grid { Padding = new Thickness(24, 12, 24, 8), ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftControls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        rangeBox.Items.Add(new ComboBoxItem { Content = Loc.Get("Network_ScopeLive"), Tag = LiveScope });
        rangeBox.Items.Add(new ComboBoxItem { Content = Loc.Get("Network_ScopeToday"), Tag = TodayScope });
        rangeBox.Items.Add(new ComboBoxItem { Content = Loc.Get("Network_ScopeWeek"), Tag = WeekScope });
        rangeBox.Items.Add(new ComboBoxItem { Content = Loc.Get("Network_ScopeMonth"), Tag = MonthScope });
        rangeBox.SelectedIndex = 0;
        rangeBox.SelectionChanged += RangeBox_SelectionChanged;
        rangeBox.DropDownClosed += (_, _) =>
        {
            if (!switching && activeScope is BlockedScope or RulesScope && rangeBox.SelectedItem is ComboBoxItem { Tag: string tag })
            {
                ShowScope(tag);
            }
        };
        leftControls.Children.Add(rangeBox);

        blockedChip = MakeChip(Loc.Get("RulesPage_TabBlocked"), "\uE72E", isChecked =>
        {
            if (switching) return;
            ShowScope(isChecked ? BlockedScope : lastTimeScope);
        });
        rulesChip = MakeChip(Loc.Get("RulesPage_TabRules"), "\uE8D7", isChecked =>
        {
            if (switching) return;
            ShowScope(isChecked ? RulesScope : lastTimeScope);
        });
        leftControls.Children.Add(blockedChip);
        leftControls.Children.Add(rulesChip);
        header.Children.Add(leftControls);

        var ratePill = new Border { Padding = new Thickness(10, 5, 10, 5), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
        ratePill.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        ratePill.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeBrush");
        ratePill.Child = liveRateText;
        Grid.SetColumn(ratePill, 2);
        header.Children.Add(ratePill);

        root.Children.Add(header);
        Grid.SetRow(contentHost, 1);
        root.Children.Add(contentHost);
        Content = root;

        ShowScope(LiveScope);

        Loaded += (_, _) =>
        {
            App.Monitor.Updated -= OnUpdated;
            App.Monitor.Updated += OnUpdated;
            if (App.Monitor.Latest is { } snap) OnUpdated(snap);
        };
        Unloaded += (_, _) => App.Monitor.Updated -= OnUpdated;
    }

    public string ActiveScope => activeScope;

    private void OnUpdated(MonitorSnapshot snapshot)
    {
        SystemSample s = snapshot.System;
        string down = s.NetworkSampled ? Format.NetworkRate(s.NetworkReceiveBytesPerSecond) : "–";
        string up = s.NetworkSampled ? Format.NetworkRate(s.NetworkSendBytesPerSecond) : "–";
        int conns = snapshot.Connections.Count;
        liveRateText.Text = $"↓ {down} · ↑ {up} · {Format.Count(conns)}";
    }

    private void RangeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (switching || rangeBox.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        ShowScope(tag);
    }

    public void ShowScope(string scope)
    {
        string normalized = scope is LiveScope or TodayScope or WeekScope or MonthScope or BlockedScope or RulesScope
            ? scope
            : LiveScope;
        activeScope = normalized;
        if (normalized is LiveScope or TodayScope or WeekScope or MonthScope) lastTimeScope = normalized;

        switching = true;
        try
        {
            int idx = lastTimeScope switch
            {
                TodayScope => 1,
                WeekScope => 2,
                MonthScope => 3,
                _ => 0
            };
            if (rangeBox.SelectedIndex != idx) rangeBox.SelectedIndex = idx;
            blockedChip.IsChecked = normalized == BlockedScope;
            rulesChip.IsChecked = normalized == RulesScope;
        }
        finally
        {
            switching = false;
        }

        UIElement target;
        if (normalized == LiveScope)
        {
            if (livePage is null)
            {
                livePage = new NetworkPage();
                livePage.SetEmbedded(true);
            }
            target = livePage;
        }
        else if (normalized is TodayScope or WeekScope or MonthScope)
        {
            if (historyPage is null)
            {
                historyPage = new HistoryPage();
                historyPage.SetEmbedded(true);
            }
            HistoryRange range = normalized switch
            {
                WeekScope => HistoryRange.Week,
                MonthScope => HistoryRange.Month,
                _ => HistoryRange.Today
            };
            historyPage.SetRange(range);
            target = historyPage;
        }
        else if (normalized == BlockedScope)
        {
            if (blockedCard is null)
            {
                blockedView = new BlockedLogView(path => App.Window.InspectApp(path));
                blockedCard = new Border
                {
                    Margin = new Thickness(24, 6, 24, 16),
                    Padding = new Thickness(18, 14, 6, 12),
                    CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(1),
                    Child = blockedView
                };
                blockedCard.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
                blockedCard.SetResourceReference(Border.BorderBrushProperty, "SurfaceStrokeBrush");
            }
            target = blockedCard;
        }
        else
        {
            if (rulesPage is null)
            {
                rulesPage = new RulesPage();
                rulesPage.SetEmbedded(true);
            }
            target = rulesPage;
        }

        if (contentHost.Children.Count != 1 || !ReferenceEquals(contentHost.Children[0], target))
        {
            contentHost.Children.Clear();
            contentHost.Children.Add(target);
        }
    }

    public void ShowBusiest()
    {
        ShowScope(LiveScope);
        livePage?.ShowBusiest();
    }

    public void ShowApp(ProcessSample process)
    {
        ShowScope(LiveScope);
        livePage?.ShowApp(process);
    }

    public void ShowRules(string path)
    {
        ShowScope(RulesScope);
        rulesPage?.ShowApp(path);
    }

    public void ShowBlocked(string? path = null)
    {
        ShowScope(BlockedScope);
        if (path is not null) blockedView?.FilterApp(path);
    }

    private static ToggleButton MakeChip(string label, string glyph, Action<bool> onClick)
    {
        var btn = new ToggleButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { new FontIcon { Glyph = glyph, FontSize = 12 }, new TextBlock { Text = label, FontSize = 12 } }
            },
            Padding = new Thickness(11, 5, 11, 6),
            CornerRadius = new CornerRadius(15)
        };
        btn.Click += (_, _) => onClick(btn.IsChecked == true);
        return btn;
    }
}
