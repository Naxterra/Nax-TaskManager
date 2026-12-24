using NaxTaskManager.Core.History;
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
/// Consolidated Network workspace uniting live connections, 30-day history (Today / 7d / 30d), blocked connections log,
/// and per-app firewall & memory rules behind one slim time-scope header bar.
/// </summary>
public sealed class NetworkWorkspacePage : Page
{
    public const string LiveScope = "Live";
    public const string TodayScope = "Today";
    public const string WeekScope = "Week";
    public const string MonthScope = "Month";
    public const string BlockedScope = "Blocked";
    public const string RulesScope = "Rules";

    private readonly Dictionary<string, ToggleButton> pills = new();
    private readonly Grid contentHost = new();

    private NetworkPage? livePage;
    private HistoryPage? historyPage;
    private Border? blockedCard;
    private BlockedLogView? blockedView;
    private RulesPage? rulesPage;
    private string activeScope = LiveScope;
    private bool switching;

    public NetworkWorkspacePage()
    {
        NavigationCacheMode = NavigationCacheMode.Required;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Slim single-line header with time-scope pills
        var header = new Grid { Padding = new Thickness(24, 14, 24, 10), ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(Ui.IconBadge("\uE968", "Receive", 30));
        titleRow.Children.Add(new TextBlock { Text = Loc.Get("Nav_Network"), FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(titleRow);

        var pillStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(24, 0, 0, 0) };
        AddPill(pillStrip, LiveScope, Loc.Get("Network_ScopeLive"));
        AddPill(pillStrip, TodayScope, Loc.Get("Network_ScopeToday"));
        AddPill(pillStrip, WeekScope, Loc.Get("Network_ScopeWeek"));
        AddPill(pillStrip, MonthScope, Loc.Get("Network_ScopeMonth"));
        AddPill(pillStrip, BlockedScope, Loc.Get("RulesPage_TabBlocked"));
        AddPill(pillStrip, RulesScope, Loc.Get("RulesPage_TabRules"));
        Grid.SetColumn(pillStrip, 1);
        header.Children.Add(pillStrip);

        root.Children.Add(header);
        Grid.SetRow(contentHost, 1);
        root.Children.Add(contentHost);
        Content = root;

        ShowScope(LiveScope);
    }

    public string ActiveScope => activeScope;

    public void ShowScope(string scope)
    {
        string normalized = scope is LiveScope or TodayScope or WeekScope or MonthScope or BlockedScope or RulesScope
            ? scope
            : LiveScope;
        activeScope = normalized;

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

    private void AddPill(StackPanel panel, string tag, string label)
    {
        var pill = new ToggleButton
        {
            Content = label,
            Tag = tag,
            Padding = new Thickness(11, 5, 11, 6),
            CornerRadius = new CornerRadius(15),
            FontSize = 12
        };
        pill.Click += (_, _) =>
        {
            if (!switching) ShowScope(tag);
        };
        pills[tag] = pill;
        panel.Children.Add(pill);
    }
}
