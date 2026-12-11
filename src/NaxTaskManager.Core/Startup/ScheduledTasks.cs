using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace NaxTaskManager.Core.Startup;

public enum ScheduledTaskState
{
    Unknown = 0,
    Disabled = 1,
    Queued = 2,
    Ready = 3,
    Running = 4
}

public enum ScheduledTaskTriggerKind
{
    Logon,
    Boot,
    Schedule,
    Daily,
    Weekly,
    Monthly,
    Idle,
    Event,
    Registration,
    SessionState,
    Other
}

public sealed record ScheduledTaskEntry(
    string Path,
    string Name,
    string Folder,
    string Author,
    string Description,
    string Command,
    string ExecutablePath,
    IReadOnlyList<ScheduledTaskTriggerKind> Triggers,
    bool Enabled,
    ScheduledTaskState State,
    DateTime? LastRunTime,
    DateTime? NextRunTime,
    string RunAs,
    bool Elevated,
    bool Hidden,
    bool IsWindowsTask)
{
    public string Key => Path;
    public bool RequiresElevation => Elevated || ScheduledTasks.IsPrivilegedAccount(RunAs);
}

/// <summary>
/// Reads, toggles, and deletes Windows Task Scheduler 2.0 tasks directly through the native Schedule.Service COM API.
/// Toggling only changes the task's Enabled flag and never modifies actions, triggers or security descriptors.
/// </summary>
public static class ScheduledTasks
{
    private const int TaskEnumHidden = 1;
    private static readonly DateTime MinimumValidDate = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Local);

    public static List<ScheduledTaskEntry> Read()
    {
        var result = new List<ScheduledTaskEntry>();
        ITaskService? service = null;
        ITaskFolder? root = null;
        try
        {
            service = Connect();
            root = service.GetFolder(@"\");
            WalkFolder(root, result);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            // Task Scheduler service unavailable or denied.
        }
        finally
        {
            ReleaseCom(root);
            ReleaseCom(service);
        }
        return result;
    }

    public static void SetEnabled(string taskPath, bool enabled)
    {
        if (!TrySplitTaskPath(taskPath, out string folderPath, out string taskName))
        {
            throw new ArgumentException("Invalid scheduled task path.", nameof(taskPath));
        }

        ITaskService? service = null;
        ITaskFolder? folder = null;
        IRegisteredTask? task = null;
        try
        {
            service = Connect();
            folder = service.GetFolder(folderPath);
            task = folder.GetTask(taskName);
            task.Enabled = enabled;
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070005))
        {
            throw new UnauthorizedAccessException("Administrator rights are required to change this scheduled task.", ex);
        }
        finally
        {
            ReleaseCom(task);
            ReleaseCom(folder);
            ReleaseCom(service);
        }
    }

    public static void Delete(string taskPath)
    {
        if (!TrySplitTaskPath(taskPath, out string folderPath, out string taskName))
        {
            throw new ArgumentException("Invalid scheduled task path.", nameof(taskPath));
        }

        ITaskService? service = null;
        ITaskFolder? folder = null;
        try
        {
            service = Connect();
            folder = service.GetFolder(folderPath);
            folder.DeleteTask(taskName, 0);
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070005))
        {
            throw new UnauthorizedAccessException("Administrator rights are required to delete this scheduled task.", ex);
        }
        finally
        {
            ReleaseCom(folder);
            ReleaseCom(service);
        }
    }

    internal static bool TrySplitTaskPath(string? taskPath, out string folderPath, out string taskName)
    {
        folderPath = "";
        taskName = "";
        if (string.IsNullOrWhiteSpace(taskPath) || taskPath.Length > 512) return false;
        if (!taskPath.StartsWith('\\') || taskPath.Contains('/') || taskPath.Contains("..")) return false;
        foreach (char c in taskPath)
        {
            if (char.IsControl(c)) return false;
        }
        int lastSlash = taskPath.LastIndexOf('\\');
        if (lastSlash < 0 || lastSlash == taskPath.Length - 1) return false;
        folderPath = lastSlash == 0 ? @"\" : taskPath[..lastSlash];
        taskName = taskPath[(lastSlash + 1)..];
        return taskName.Length > 0;
    }

    internal static bool IsWindowsFolder(string path) =>
        path.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(@"\Microsoft\Windows Defender", StringComparison.OrdinalIgnoreCase);

    internal static bool IsPrivilegedAccount(string runAs)
    {
        if (string.IsNullOrWhiteSpace(runAs)) return false;
        string trimmed = runAs.Trim();
        return trimmed.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(@"NT AUTHORITY\SYSTEM", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("S-1-5-18", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("LOCAL SERVICE", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(@"NT AUTHORITY\LOCAL SERVICE", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("S-1-5-19", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("NETWORK SERVICE", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(@"NT AUTHORITY\NETWORK SERVICE", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("S-1-5-20", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Administrators", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals(@"BUILTIN\Administrators", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("S-1-5-32-544", StringComparison.OrdinalIgnoreCase);
    }

    internal sealed record ParsedTaskXml(
        string Author,
        string Description,
        string Command,
        string ExecutablePath,
        IReadOnlyList<ScheduledTaskTriggerKind> Triggers,
        string RunAs,
        bool Elevated,
        bool Hidden);

    internal static ParsedTaskXml ParseTaskXml(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return new ParsedTaskXml("", "", "", "", Array.Empty<ScheduledTaskTriggerKind>(), "", false, false);
        }
        try
        {
            XDocument doc = XDocument.Parse(xml);
            XElement? root = doc.Root;
            if (root is null)
            {
                return new ParsedTaskXml("", "", "", "", Array.Empty<ScheduledTaskTriggerKind>(), "", false, false);
            }

            XElement? reg = Element(root, "RegistrationInfo");
            string author = ResolveIndirect(ElementText(reg, "Author"));
            string description = ResolveIndirect(ElementText(reg, "Description"));

            XElement? principal = Element(Element(root, "Principals"), "Principal");
            string runAs = ElementText(principal, "UserId");
            if (runAs.Length == 0) runAs = ElementText(principal, "GroupId");
            bool elevated = string.Equals(ElementText(principal, "RunLevel"), "HighestAvailable", StringComparison.OrdinalIgnoreCase);

            XElement? settings = Element(root, "Settings");
            bool hidden = string.Equals(ElementText(settings, "Hidden"), "true", StringComparison.OrdinalIgnoreCase);

            var triggers = new List<ScheduledTaskTriggerKind>();
            var seenTriggers = new HashSet<ScheduledTaskTriggerKind>();
            XElement? triggerList = Element(root, "Triggers");
            if (triggerList is not null)
            {
                foreach (XElement trigger in triggerList.Elements())
                {
                    ScheduledTaskTriggerKind kind = MapTrigger(trigger);
                    if (seenTriggers.Add(kind)) triggers.Add(kind);
                }
            }

            string command = "";
            string executable = "";
            XElement? actions = Element(root, "Actions");
            if (actions is not null)
            {
                XElement? exec = actions.Elements().FirstOrDefault(e => e.Name.LocalName == "Exec");
                if (exec is not null)
                {
                    string rawPath = ElementText(exec, "Command");
                    string rawArgs = ElementText(exec, "Arguments");
                    string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
                    string unquoted = expanded.Length >= 2 && expanded.StartsWith('"') && expanded.EndsWith('"')
                        ? expanded[1..^1]
                        : expanded;
                    executable = ResolveExecutablePath(unquoted);
                    command = rawArgs.Length > 0 ? $"{rawPath} {rawArgs}" : rawPath;
                }
                else
                {
                    XElement? com = actions.Elements().FirstOrDefault(e => e.Name.LocalName == "ComHandler");
                    if (com is not null)
                    {
                        string clsid = ElementText(com, "ClassId");
                        string data = ElementText(com, "Data");
                        command = data.Length > 0 ? $"COM {clsid} {data}" : $"COM {clsid}";
                    }
                }
            }

            return new ParsedTaskXml(author, description, command.Trim(), executable, triggers, runAs, elevated, hidden);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or ArgumentException)
        {
            return new ParsedTaskXml("", "", "", "", Array.Empty<ScheduledTaskTriggerKind>(), "", false, false);
        }
    }

    private static ScheduledTaskTriggerKind MapTrigger(XElement trigger) => trigger.Name.LocalName switch
    {
        "LogonTrigger" => ScheduledTaskTriggerKind.Logon,
        "BootTrigger" => ScheduledTaskTriggerKind.Boot,
        "TimeTrigger" => ScheduledTaskTriggerKind.Schedule,
        "CalendarTrigger" => MapCalendarTrigger(trigger),
        "IdleTrigger" => ScheduledTaskTriggerKind.Idle,
        "EventTrigger" => ScheduledTaskTriggerKind.Event,
        "RegistrationTrigger" => ScheduledTaskTriggerKind.Registration,
        "SessionStateChangeTrigger" => ScheduledTaskTriggerKind.SessionState,
        _ => ScheduledTaskTriggerKind.Other
    };

    private static ScheduledTaskTriggerKind MapCalendarTrigger(XElement trigger)
    {
        if (Element(trigger, "ScheduleByDay") is not null) return ScheduledTaskTriggerKind.Daily;
        if (Element(trigger, "ScheduleByWeek") is not null) return ScheduledTaskTriggerKind.Weekly;
        if (Element(trigger, "ScheduleByMonth") is not null || Element(trigger, "ScheduleByMonthDayOfWeek") is not null)
        {
            return ScheduledTaskTriggerKind.Monthly;
        }
        return ScheduledTaskTriggerKind.Schedule;
    }

    private static void WalkFolder(ITaskFolder folder, List<ScheduledTaskEntry> result)
    {
        string folderPath;
        try
        {
            folderPath = folder.Path ?? @"\";
        }
        catch (COMException)
        {
            return;
        }

        IRegisteredTaskCollection? tasks = null;
        try
        {
            tasks = folder.GetTasks(TaskEnumHidden);
            int count = tasks.Count;
            for (int i = 1; i <= count; i++)
            {
                IRegisteredTask? task = null;
                try
                {
                    task = tasks.GetItem(i);
                    result.Add(ReadTask(task, folderPath));
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                {
                    // Skip unreadable tasks without aborting the folder.
                }
                finally
                {
                    ReleaseCom(task);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            // One protected folder must not hide the rest.
        }
        finally
        {
            ReleaseCom(tasks);
        }

        ITaskFolderCollection? subFolders = null;
        try
        {
            subFolders = folder.GetFolders(0);
            int count = subFolders.Count;
            for (int i = 1; i <= count; i++)
            {
                ITaskFolder? sub = null;
                try
                {
                    sub = subFolders.GetItem(i);
                    WalkFolder(sub, result);
                }
                catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                {
                }
                finally
                {
                    ReleaseCom(sub);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
        }
        finally
        {
            ReleaseCom(subFolders);
        }
    }

    private static ScheduledTaskEntry ReadTask(IRegisteredTask task, string folderPath)
    {
        string name = task.Name ?? "";
        string path = task.Path ?? (folderPath == @"\" ? @"\" + name : folderPath + @"\" + name);
        bool enabled = task.Enabled;
        int rawState = task.State;
        ScheduledTaskState state = rawState is >= 0 and <= 4 ? (ScheduledTaskState)rawState : ScheduledTaskState.Unknown;
        DateTime? lastRun = ParseOaDate(task.LastRunTime);
        DateTime? nextRun = ParseOaDate(task.NextRunTime);
        ParsedTaskXml parsed = ParseTaskXml(SafeGetXml(task));

        return new ScheduledTaskEntry(
            Path: path,
            Name: name,
            Folder: folderPath,
            Author: parsed.Author,
            Description: parsed.Description,
            Command: parsed.Command,
            ExecutablePath: parsed.ExecutablePath,
            Triggers: parsed.Triggers,
            Enabled: enabled,
            State: state,
            LastRunTime: lastRun,
            NextRunTime: nextRun,
            RunAs: parsed.RunAs,
            Elevated: parsed.Elevated,
            Hidden: parsed.Hidden,
            IsWindowsTask: IsWindowsFolder(path));
    }

    private static string? SafeGetXml(IRegisteredTask task)
    {
        try { return task.Xml; }
        catch (COMException) { return null; }
    }

    internal static DateTime? ParseOaDate(double oaDate)
    {
        if (oaDate <= 1.0 || double.IsNaN(oaDate) || double.IsInfinity(oaDate)) return null;
        try
        {
            DateTime dt = DateTime.FromOADate(oaDate);
            return dt >= MinimumValidDate ? dt : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string ResolveExecutablePath(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return "";
        if (File.Exists(candidate)) return candidate;
        if (!Path.IsPathRooted(candidate))
        {
            string sys = Path.Combine(Environment.SystemDirectory, candidate);
            if (File.Exists(sys)) return sys;
            if (!candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                string sysExe = sys + ".exe";
                if (File.Exists(sysExe)) return sysExe;
            }
        }
        return "";
    }

    private static string ResolveIndirect(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string trimmed = text.Trim();
        if (trimmed.StartsWith("$(@", StringComparison.Ordinal) && trimmed.EndsWith(')'))
        {
            string indirect = "@" + trimmed[3..^1];
            var buffer = new StringBuilder(512);
            if (SHLoadIndirectString(indirect, buffer, buffer.Capacity, IntPtr.Zero) == 0 && buffer.Length > 0)
            {
                return buffer.ToString().Trim();
            }
            return "";
        }
        return trimmed;
    }

    private static XElement? Element(XElement? parent, string localName) =>
        parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    private static string ElementText(XElement? parent, string localName) =>
        Element(parent, localName)?.Value.Trim() ?? "";

    private static ITaskService Connect()
    {
        var service = (ITaskService)new TaskSchedulerCom();
        service.Connect(Type.Missing, Type.Missing, Type.Missing, Type.Missing);
        return service;
    }

    private static void ReleaseCom(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, int outputSize, IntPtr reserved);

    [ComImport, Guid("0f87369f-a4e5-4cfc-bd3e-73e6154572dd")]
    private class TaskSchedulerCom;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsDual), Guid("2faba4c7-4da9-4013-9697-20cc3fd40f85")]
    private interface ITaskService
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        ITaskFolder GetFolder([MarshalAs(UnmanagedType.BStr)] string path);
        [return: MarshalAs(UnmanagedType.Interface)]
        object GetRunningTasks(int flags);
        [return: MarshalAs(UnmanagedType.Interface)]
        object NewTask(uint flags);
        void Connect(object serverName, object user, object domain, object password);
        bool Connected { [return: MarshalAs(UnmanagedType.VariantBool)] get; }
        string TargetServer { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string ConnectedUser { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string ConnectedDomain { [return: MarshalAs(UnmanagedType.BStr)] get; }
        uint HighestVersion { get; }
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsDual), Guid("8cfac062-a080-4c15-9a88-aa7c2af80dfc")]
    private interface ITaskFolder
    {
        string Name { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string Path { [return: MarshalAs(UnmanagedType.BStr)] get; }
        [return: MarshalAs(UnmanagedType.Interface)]
        ITaskFolder GetFolder([MarshalAs(UnmanagedType.BStr)] string path);
        [return: MarshalAs(UnmanagedType.Interface)]
        ITaskFolderCollection GetFolders(int flags);
        [return: MarshalAs(UnmanagedType.Interface)]
        ITaskFolder CreateFolder([MarshalAs(UnmanagedType.BStr)] string subFolderName, object sddl);
        void DeleteFolder([MarshalAs(UnmanagedType.BStr)] string subFolderName, int flags);
        [return: MarshalAs(UnmanagedType.Interface)]
        IRegisteredTask GetTask([MarshalAs(UnmanagedType.BStr)] string path);
        [return: MarshalAs(UnmanagedType.Interface)]
        IRegisteredTaskCollection GetTasks(int flags);
        void DeleteTask([MarshalAs(UnmanagedType.BStr)] string name, int flags);
        [return: MarshalAs(UnmanagedType.Interface)]
        IRegisteredTask RegisterTask([MarshalAs(UnmanagedType.BStr)] string path, [MarshalAs(UnmanagedType.BStr)] string xmlText, int flags, object userId, object password, int logonType, object sddl);
        [return: MarshalAs(UnmanagedType.Interface)]
        IRegisteredTask RegisterTaskDefinition([MarshalAs(UnmanagedType.BStr)] string path, [MarshalAs(UnmanagedType.Interface)] object definition, int flags, object userId, object password, int logonType, object sddl);
        [return: MarshalAs(UnmanagedType.BStr)]
        string GetSecurityDescriptor(int securityInformation);
        void SetSecurityDescriptor([MarshalAs(UnmanagedType.BStr)] string sddl, int flags);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsDual), Guid("79184a66-8664-423f-97f1-637356a5d812")]
    private interface ITaskFolderCollection
    {
        int Count { get; }
        [return: MarshalAs(UnmanagedType.Interface)]
        ITaskFolder GetItem(object index);
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetNewEnum();
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsDual), Guid("9c86f320-dee3-4dd1-b972-a303f26b061e")]
    private interface IRegisteredTask
    {
        string Name { [return: MarshalAs(UnmanagedType.BStr)] get; }
        string Path { [return: MarshalAs(UnmanagedType.BStr)] get; }
        int State { get; }
        bool Enabled { [return: MarshalAs(UnmanagedType.VariantBool)] get; [param: MarshalAs(UnmanagedType.VariantBool)] set; }
        [return: MarshalAs(UnmanagedType.Interface)]
        object Run(object parameters);
        [return: MarshalAs(UnmanagedType.Interface)]
        object RunEx(object parameters, int flags, int sessionId, [MarshalAs(UnmanagedType.BStr)] string user);
        [return: MarshalAs(UnmanagedType.Interface)]
        object GetInstances(int flags);
        double LastRunTime { get; }
        int LastTaskResult { get; }
        int NumberOfMissedRuns { get; }
        double NextRunTime { get; }
        object Definition { [return: MarshalAs(UnmanagedType.Interface)] get; }
        string Xml { [return: MarshalAs(UnmanagedType.BStr)] get; }
        [return: MarshalAs(UnmanagedType.BStr)]
        string GetSecurityDescriptor(int securityInformation);
        void SetSecurityDescriptor([MarshalAs(UnmanagedType.BStr)] string sddl, int flags);
        void Stop(int flags);
        void GetRunTimes(IntPtr start, IntPtr end, ref uint count, out IntPtr runTimes);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsDual), Guid("86627eb4-42a7-41e4-a4d9-ac33a72f2d52")]
    private interface IRegisteredTaskCollection
    {
        int Count { get; }
        [return: MarshalAs(UnmanagedType.Interface)]
        IRegisteredTask GetItem(object index);
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetNewEnum();
    }
}
