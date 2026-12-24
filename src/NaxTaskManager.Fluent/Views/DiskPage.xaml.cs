using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Fluent.Services;
using NaxTaskManager.Fluent.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace NaxTaskManager.Fluent.Views;

/// <summary>
/// Disk activity like Resource Monitor's Disk tab. The per-file list needs a kernel trace, which runs only while that
/// list is on screen in a window with administrator rights.
/// </summary>
public sealed partial class DiskPage : Page
{
    private readonly ColumnReorder processReorder, fileReorder;
    private bool visible;

    public DiskPage()
    {
        ViewModel = new DiskViewModel(App.Monitor, App.Settings);
        InitializeComponent();
        Loaded += Page_Loaded;
        Unloaded += Page_Unloaded;
        _ = new ColumnReorder(StorageHeader, ViewModel.StorageLayout);
        processReorder = new ColumnReorder(ProcessHeader, ViewModel.ProcessLayout);
        fileReorder = new ColumnReorder(FileHeader, ViewModel.FileLayout);
        UpdateSortIndicators();
    }

    public DiskViewModel ViewModel { get; }

    public void SetEmbedded(bool embedded)
    {
        PageHeader.Visibility = embedded ? Visibility.Collapsed : Visibility.Visible;
        RootGrid.Padding = embedded ? new Thickness(24, 6, 24, 16) : new Thickness(24, 16, 24, 20);
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        App.Monitor.PauseChanged -= OnPauseChanged;
        App.Monitor.Updated -= OnUpdated;
        App.Monitor.SearchChanged -= Refresh;
        visible = true;
        App.Monitor.PauseChanged += OnPauseChanged;
        App.Monitor.Updated += OnUpdated;
        App.Monitor.SearchChanged += Refresh;
        PauseButton.IsChecked = App.Monitor.Paused;
        UpdateTrace();
        Refresh();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        visible = false;
        App.Monitor.PauseChanged -= OnPauseChanged;
        App.Monitor.Updated -= OnUpdated;
        App.Monitor.SearchChanged -= Refresh;
        UpdateTrace();
    }

    private void OnPauseChanged() => PauseButton.IsChecked = App.Monitor.Paused;

    private void OnUpdated(MonitorSnapshot snapshot) => Refresh();

    private void Refresh()
    {
        object? selected = ViewModel.FilesMode ? (FileList.SelectedItem as DiskFileSlot)?.Row : (ProcessList.SelectedItem as DiskProcessSlot)?.Row;
        ViewModel.Refresh();
        // Rows are reused slots: keep the selection on the same process or file after the list re-sorted.
        if (ViewModel.FilesMode && selected is DiskFileRow file)
            FileList.SelectedItem = ViewModel.Files.FirstOrDefault(slot => slot.Row is { } row && row.Pid == file.Pid && row.File == file.File);
        else if (!ViewModel.FilesMode && selected is DiskProcessRow process)
            ProcessList.SelectedItem = ViewModel.Processes.FirstOrDefault(slot => slot.Row is { } row && row.Pid == process.Pid && row.CreateTime == process.CreateTime);
        UpdateCommands();
    }

    /// <summary>Runs the per-file trace only while its list is visible, so its kernel buffers exist only then.</summary>
    private void UpdateTrace()
    {
        bool wanted = visible && ViewModel.FilesMode && App.Monitor.IsElevated;
        App.Monitor.SetDiskTraceEnabled(wanted);
    }

    private void ModeSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (ViewModel is null) return;
        ViewModel.FilesMode = ReferenceEquals(ModeSelector.SelectedItem, FilesMode);
        ProcessHeader.Visibility = ProcessList.Visibility = ViewModel.FilesMode ? Visibility.Collapsed : Visibility.Visible;
        FileHeader.Visibility = FileList.Visibility = ViewModel.FilesMode ? Visibility.Visible : Visibility.Collapsed;
        UpdateTrace();
        UpdateSortIndicators();
        Refresh();
    }

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if ((ViewModel.FilesMode ? fileReorder : processReorder).SuppressClick) return;
        if (sender is not FrameworkElement { Tag: string column }) return;
        ViewModel.Sort(column);
        UpdateSortIndicators();
    }

    private void UpdateSortIndicators()
    {
        var process = new Dictionary<string, FontIcon>
        {
            [DiskViewModel.SortName] = ProcSortName, [DiskViewModel.SortPid] = ProcSortPid, [DiskViewModel.SortRead] = ProcSortRead,
            [DiskViewModel.SortWrite] = ProcSortWrite, [DiskViewModel.SortTotal] = ProcSortTotal
        };
        foreach (var (column, icon) in process)
        {
            icon.Visibility = column == ViewModel.ProcessSortColumn ? Visibility.Visible : Visibility.Collapsed;
            icon.Glyph = ViewModel.ProcessSortDescending ? "" : "";
        }
        var file = new Dictionary<string, FontIcon>
        {
            [DiskViewModel.SortName] = FileSortName, [DiskViewModel.SortPid] = FileSortPid, [DiskViewModel.SortFile] = FileSortFile,
            [DiskViewModel.SortRead] = FileSortRead, [DiskViewModel.SortWrite] = FileSortWrite, [DiskViewModel.SortTotal] = FileSortTotal,
            [DiskViewModel.SortPriority] = FileSortPriority, [DiskViewModel.SortResponse] = FileSortResponse
        };
        foreach (var (column, icon) in file)
        {
            icon.Visibility = column == ViewModel.FileSortColumn ? Visibility.Visible : Visibility.Collapsed;
            icon.Glyph = ViewModel.FileSortDescending ? "" : "";
        }
    }

    private void StorageSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) ViewModel.StorageLayout.Resize(column, e.HorizontalChange);
    }

    private void ProcessSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) ViewModel.ProcessLayout.Resize(column, e.HorizontalChange);
    }

    private void FileSplitter_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string column }) ViewModel.FileLayout.Resize(column, e.HorizontalChange);
    }

    /// <summary>True when the selected row has a file or executable path to open (checked without disk I/O).</summary>
    private bool HasSelectedPath()
    {
        if (ViewModel.FilesMode && FileList.SelectedItem is DiskFileSlot { Row: { } file })
            return file.File.Length > 0 || file.ProcessPath.Length > 0;
        return (ProcessList.SelectedItem as DiskProcessSlot)?.Row?.Path.Length > 0;
    }

    /// <summary>The selected file if it still exists, otherwise the program that did the I/O (resolved on user action).</summary>
    private string SelectedPath()
    {
        if (ViewModel.FilesMode && FileList.SelectedItem is DiskFileSlot { Row: { } file })
            return file.File.Length > 0 && File.Exists(file.File) ? file.File : file.ProcessPath;
        return (ProcessList.SelectedItem as DiskProcessSlot)?.Row?.Path ?? "";
    }

    private void UpdateCommands() => OpenLocationButton.IsEnabled = HasSelectedPath();

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RowMenu.TrackSelection(e);
        UpdateCommands();
    }

    private void Row_PointerEntered(object sender, PointerRoutedEventArgs e) => RowMenu.Hover(sender, true);

    private void Row_PointerExited(object sender, PointerRoutedEventArgs e) => RowMenu.Hover(sender, false);

    /// <summary>The row's "…" button: selects its row and opens the same menu as a right-click.</summary>
    private void RowMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: var context }) return;
        if (context is DiskProcessSlot process) ProcessList.SelectedItem = process;
        else if (context is DiskFileSlot file) FileList.SelectedItem = file;
        else return;
        RowMenu.Show(BuildMenu(), sender);
    }

    private void List_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source) return;
        object? context = source.DataContext ?? (source as ListViewItem)?.Content
            ?? (ViewModel.FilesMode ? FileList.SelectedItem : ProcessList.SelectedItem);
        if (context is DiskProcessSlot process) ProcessList.SelectedItem = process;
        else if (context is DiskFileSlot file) FileList.SelectedItem = file;
        else return;
        MenuFlyout menu = BuildMenu();
        if (e.TryGetPosition(source, out Windows.Foundation.Point point)) menu.ShowAt(source, point);
        else menu.ShowAt(source);
        e.Handled = true;
    }

    private MenuFlyout BuildMenu()
    {
        string path = SelectedPath();
        var menu = new MenuFlyout();
        var location = new MenuFlyoutItem { Text = Loc.Get("Menu_OpenLocation"), Icon = new FontIcon { Glyph = "\uE838" }, IsEnabled = path.Length > 0 };
        location.Click += (_, _) => ProcessActions.OpenFileLocation(path);
        menu.Items.Add(location);
        var copy = new MenuFlyoutItem { Text = Loc.Get("Proc_CopyPath"), Icon = new FontIcon { Glyph = "\uE8C8" }, IsEnabled = path.Length > 0 };
        copy.Click += (_, _) => ProcessActions.CopyText(path);
        menu.Items.Add(copy);
        return menu;
    }

    private void List_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: DiskProcessSlot or DiskFileSlot })
            ProcessActions.OpenFileLocation(SelectedPath());
    }

    private void OpenLocation_Click(object sender, RoutedEventArgs e) => ProcessActions.OpenFileLocation(SelectedPath());

    private void Pause_Click(object sender, RoutedEventArgs e) => App.Monitor.Paused = PauseButton.IsChecked == true;

    private void RestartElevated_Click(object sender, RoutedEventArgs e) => App.RestartElevated();
}
