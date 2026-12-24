using NaxTaskManager.Core.Network;
using NaxTaskManager.Core.Monitoring;
using NaxTaskManager.Fluent.Services;

namespace NaxTaskManager.Fluent.ViewModels;

public sealed class ProcessesViewModel : ObservableObject
{
    private readonly MonitorHost monitor;
    private readonly AppSettings settings;
    private readonly HashSet<string> expanded = new(StringComparer.OrdinalIgnoreCase);
    private string cpuHeader = "", memoryHeader = "", ioHeader = "", networkHeader = "", bandwidthHeader = "", bandwidthTooltip = "", gpuHeader = "", ioLabel = "", ioTooltip = "";

    public ProcessesViewModel(MonitorHost monitor, AppSettings settings)
    {
        this.monitor = monitor;
        this.settings = settings;
        Layout = new ColumnLayout("Processes.", new Dictionary<string, double>
        {
            ["Name"] = 360, ["Cpu"] = 88, ["Memory"] = 130, ["Commit"] = 140, ["GpuMemory"] = 150,
            ["Io"] = 140, ["Bandwidth"] = 104, ["Network"] = 104, ["Gpu"] = 88, ["Publisher"] = 200
        }, settings.ColumnWidths, ["Cpu", "Memory", "Commit", "GpuMemory", "Io", "Bandwidth", "Network", "Gpu", "Publisher"], settings.ColumnOrder);
        ProcessSlot.SharedLayout = Layout;
        Rows = new SlotCollection<ProcessSlot, (ProcessRowData, ProcessRowContext)>(ProcessSlot.Load);
    }

    public ColumnLayout Layout { get; }
    public SlotCollection<ProcessSlot, (ProcessRowData, ProcessRowContext)> Rows { get; }
    public bool RulesOnly { get; set; }

    public string SortColumn => settings.ProcessSortColumn;
    public bool SortDescending => settings.ProcessSortDescending;

    public string CpuHeader { get => cpuHeader; private set => Set(ref cpuHeader, value); }
    public string MemoryHeader { get => memoryHeader; private set => Set(ref memoryHeader, value); }
    private string commitHeader = "", gpuMemoryHeader = "";
    public string CommitHeader { get => commitHeader; private set => Set(ref commitHeader, value); }
    public string GpuMemoryHeader { get => gpuMemoryHeader; private set => Set(ref gpuMemoryHeader, value); }
    public string IoHeader { get => ioHeader; private set => Set(ref ioHeader, value); }
    public string NetworkHeader { get => networkHeader; private set => Set(ref networkHeader, value); }
    public string BandwidthHeader { get => bandwidthHeader; private set => Set(ref bandwidthHeader, value); }
    public string BandwidthTooltip { get => bandwidthTooltip; private set => Set(ref bandwidthTooltip, value); }
    public string GpuHeader { get => gpuHeader; private set => Set(ref gpuHeader, value); }
    public string IoLabel { get => ioLabel; private set => Set(ref ioLabel, value); }
    public string IoTooltip { get => ioTooltip; private set => Set(ref ioTooltip, value); }

    public void Refresh()
    {
        MonitorSnapshot? snapshot = monitor.Latest;
        if (snapshot is null) return;

        SystemSample system = snapshot.System;
        CpuHeader = system.CpuSampled ? Format.WholePercent(system.CpuPercent) : "…";
        MemoryHeader = Format.Memory(system.Memory.ProcessPrivate);
        CommitHeader = Format.Memory(system.Memory.CommitTotal);
        GpuMemoryHeader = system.GpuDedicatedMemory is { } dedicated ? Format.Memory(dedicated) : "–";
        // Real disk bytes when they are measured (Task Manager's Disk column); else all file and device I/O.
        bool realDisk = system.PerProcessDiskAvailable && system.Disks.Count > 0;
        IoHeader = realDisk ? Format.ByteRate(system.Disks.Sum(disk => disk.ReadPerSecond + disk.WritePerSecond)) : Format.Rate(system.IoBytesPerSecond);
        IoLabel = realDisk ? Loc.Get("Column_Disk") : Loc.Get("Column_DiskIo");
        IoTooltip = realDisk ? Loc.Get("Column_DiskTooltip") : Loc.Get("Column_DiskIoTooltip");
        NetworkHeader = Format.Count(snapshot.Connections.Count);
        GpuHeader = system.GpuAvailable ? Format.WholePercent(system.GpuPercent) : "–";
        bool bandwidth = system.PerProcessNetworkAvailable;
        BandwidthHeader = bandwidth ? Format.Mbps(snapshot.Processes.Where(process => !VpnTunnels.IsTunnel(process)).Sum(process => process.NetworkBytesPerSecond))
            : monitor.IsElevated ? Loc.Get("Header_Paused") : Loc.Get("Header_Admin");
        BandwidthTooltip = bandwidth
            ? system.PerProcessNetworkFromService
                ? Loc.Get("Bandwidth_TooltipService")
                : Loc.Get("Bandwidth_TooltipKernel")
            : monitor.IsElevated ? Loc.NetworkStatus(system.PerProcessNetworkStatus)
            : Loc.NetworkStatus(system.PerProcessNetworkStatus) + Loc.Get("Bandwidth_UseRestart");

        List<ProcessRowData> rows = ProcessTree.Build(snapshot.Processes, monitor.SearchText, SortColumn, SortDescending, expanded, realDisk);
        if (RulesOnly)
        {
            rows = rows.Where(row => !string.IsNullOrWhiteSpace(row.Path) &&
                (monitor.IsBlocked(row.Path) || monitor.HasRules(row.Path) || monitor.MemoryRules.ContainsKey(row.Path))).ToList();
        }
        var context = new ProcessRowContext(system.Memory.Total, bandwidth, monitor.IsBlocked, system.GpuAvailable, realDisk);
        Rows.Apply(rows.Select(row => (row, context)).ToList());
    }

    /// <summary>Sets the order without flipping it; used when another page opens this one sorted.</summary>
    public void SortBy(string column, bool descending)
    {
        settings.ProcessSortColumn = column;
        settings.ProcessSortDescending = descending;
        Raise(nameof(SortColumn));
        Refresh();
    }

    public void Sort(string column)
    {
        if (settings.ProcessSortColumn == column)
        {
            settings.ProcessSortDescending = !settings.ProcessSortDescending;
        }
        else
        {
            settings.ProcessSortColumn = column;
            // Names read naturally A→Z; resource columns are most useful largest-first.
            settings.ProcessSortDescending = column is not (ProcessTree.SortName or ProcessTree.SortPublisher or ProcessTree.SortPath);
        }
        Raise(nameof(SortColumn));
        Refresh();
    }

    public void ToggleExpanded(string key)
    {
        if (!expanded.Remove(key)) expanded.Add(key);
        Refresh();
    }
}
