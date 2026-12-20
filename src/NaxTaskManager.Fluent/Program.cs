using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using NaxTaskManager.Core.Firewall;
using NaxTaskManager.Fluent.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace NaxTaskManager.Fluent;

public static class Program
{
    private const string SingleInstanceMutexName = @"Local\Naxterra.NaxTaskManager.SingleInstance";
    internal const string WaitForProcessArgument = "--wait-for-pid";
    private const string TestInstanceArgument = "--test-instance";
    internal const string StartupEnableArgument = "--startup-enable";
    internal const string StartupDisableArgument = "--startup-disable";
    internal const string StartupDeleteArgument = "--startup-delete";
    internal const string TaskEnableArgument = "--task-enable";
    internal const string TaskDisableArgument = "--task-disable";
    internal const string TaskDeleteArgument = "--task-delete";
    internal const string ReplaceTaskManagerOnArgument = "--replace-taskmanager-on";
    internal const string ReplaceTaskManagerOffArgument = "--replace-taskmanager-off";
    internal const string UninstallCleanupArgument = "--uninstall-cleanup";
    /// <summary>Optional last argument of the uninstall cleanup: also delete the history, logs and rules.</summary>
    internal const string RemoveDataArgument = "--remove-data";
    internal const string CacheTrimOnArgument = "--cache-trim-on";
    internal const string CacheTrimOffArgument = "--cache-trim-off";
    internal const string StandbyLimitArgument = "--standby-limit";
    internal const string RulesApplyArgument = "--rules-apply";
    internal const string RulesResetArgument = "--rules-reset";
    internal const string MemoryFeatureArgument = "--memory-feature";

    private static Mutex? s_singleInstance;

    /// <summary>
    /// Restores Windows Task Manager if it points at <paramref name="executablePath"/>, removes every block this app
    /// made (WFP filters and older Windows Firewall rules) and the History service. Each step runs even if another
    /// failed. Then the memory manager switches go back to how they were before the app first changed them, and the
    /// memory settings files are deleted; with <paramref name="removeData"/> the whole data folder goes, including the
    /// history and the logs. The exit code has one bit per failed step (1 Task Manager, 2 blocks, 4 service, 8 memory
    /// settings, 16 data folder) and bit 32 for a memory settings record that could not be read and was dropped. Details
    /// go to <paramref name="resultFile"/>.
    /// </summary>
    private static int UninstallCleanup(string executablePath, string resultFile, bool removeData)
    {
        int code = 0;
        var details = new List<string>();
        // An open window of this install could make new blocks or rules after they are removed here. This step runs
        // elevated, so it can close an elevated window too, and it only touches windows of the program being removed.
        CloseWindowsOf(executablePath);
        try
        {
            Core.Native.TaskManagerReplacement.DisableIfOurs(executablePath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            code |= 1;
            details.Add("Task Manager: " + ex.Message);
        }
        try
        {
            FirewallRules.RemoveAll();
        }
        catch (Exception ex) when (ex is Core.Firewall.WfpException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            code |= 2;
            details.Add("Blocks: " + ex.Message);
        }
        CommandResult service = Core.History.HistoryServiceControl.Uninstall(keepFolder: Services.HistoryServiceSetup.BundledFolder);
        if (!service.Succeeded)
        {
            code |= 4;
            details.Add("History service: " + service.FailureSummary());
        }
        try
        {
            // An unreadable record cannot be restored now or later. It is only reported (bit 32), so it never stops the
            // uninstall or keeps the data folder.
            if (Core.Native.MemoryManager.RestoreOriginal() is { } note)
            {
                code |= 32;
                details.Add("Memory settings: " + note);
            }
            // While the service still runs (its removal failed and the uninstall may be cancelled), it keeps following
            // these files, so they stay.
            if ((code & 4) == 0)
            {
                foreach (string file in new[] { Core.Native.MemoryRuleStore.FilePath, Core.Native.StandbyLimiter.ConfigPath, Core.Disk.CacheTrimmer.DisabledMarkerPath, Core.Native.MemoryManager.StatePath })
                {
                    if (File.Exists(file)) File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or System.Management.ManagementException or System.Runtime.InteropServices.COMException or System.ServiceProcess.TimeoutException)
        {
            code |= 8;
            details.Add("Memory settings: " + ex.Message);
        }
        // A failed restore keeps its record in the data folder for another attempt, so the folder stays then too.
        if (removeData && (code & (4 | 8)) == 0)
        {
            try
            {
                Core.DataFolder.DeleteAll();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                code |= 16;
                details.Add("Data folder: " + ex.Message);
            }
        }
        Core.HelperResultFile.TryWrite(resultFile, code == 0 ? "OK" : string.Join(Environment.NewLine, details));
        return code;
    }

    /// <summary>Closes every other running copy of <paramref name="executablePath"/>: politely first, then by force after ten seconds.</summary>
    private static void CloseWindowsOf(string executablePath)
    {
        foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executablePath)))
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId || process.MainModule?.FileName is not { } file || !IsThisExecutable(file, executablePath)) continue;
                    process.CloseMainWindow();
                    if (!process.WaitForExit(10_000)) process.Kill();
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // Gone already, or not ours to touch.
                }
            }
        }
    }

    private static bool IsThisExecutable(string path, string self)
    {
        try
        {
            return string.Equals(Path.GetFullPath(path), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        // Elevated helper mode: install or remove the background history service and exit.
        if (args.Length == 2 && (args[0] == HistoryServiceSetup.InstallArgument || args[0] == HistoryServiceSetup.UninstallArgument))
        {
            if (!FirewallRules.IsElevated) return 5;
            return HistoryServiceSetup.RunHelper(args[0], args[1]);
        }

        // Elevated helper mode: turn an all-users startup entry on or off and exit.
        if (args.Length == 3 && (args[0] == StartupEnableArgument || args[0] == StartupDisableArgument))
        {
            if (!FirewallRules.IsElevated) return 5;
            if (!Enum.TryParse(args[1], out Core.Startup.StartupSource source) || !Enum.IsDefined(source) || source == Core.Startup.StartupSource.Package) return 2;
            try
            {
                Core.Startup.StartupApps.SetEnabled(source, args[2], args[0] == StartupEnableArgument);
                return 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException)
            {
                return 1;
            }
        }

        // Elevated helper mode: permanently remove an all-users startup entry and exit.
        if (args.Length is 3 or 4 && args[0] == StartupDeleteArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            if (!Enum.TryParse(args[1], out Core.Startup.StartupSource source)
                || source is not (Core.Startup.StartupSource.MachineRun or Core.Startup.StartupSource.MachineRun32 or Core.Startup.StartupSource.MachineFolder))
            {
                return 87;
            }
            if (args.Length == 4 && !Core.HelperResultFile.IsAcceptable(args[3])) return 87;
            try
            {
                Core.Startup.StartupApps.Delete(source, args[2]);
                return 0;
            }
            catch (ArgumentException)
            {
                return 87;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                if (args.Length == 4) Core.HelperResultFile.TryWrite(args[3], ex.Message);
                return 1;
            }
        }

        // Elevated helper mode: enable or disable a scheduled task and exit.
        if (args.Length is 2 or 3 && (args[0] == TaskEnableArgument || args[0] == TaskDisableArgument))
        {
            if (!FirewallRules.IsElevated) return 5;
            try
            {
                Core.Startup.ScheduledTasks.SetEnabled(args[1], args[0] == TaskEnableArgument);
                return 0;
            }
            catch (ArgumentException)
            {
                return 87;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or IOException)
            {
                if (args.Length == 3) Core.HelperResultFile.TryWrite(args[2], ex.Message);
                return 1;
            }
        }

        // Elevated helper mode: delete a scheduled task and exit.
        if (args.Length is 2 or 3 && args[0] == TaskDeleteArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            try
            {
                Core.Startup.ScheduledTasks.Delete(args[1]);
                return 0;
            }
            catch (ArgumentException)
            {
                return 87;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or IOException)
            {
                if (args.Length == 3) Core.HelperResultFile.TryWrite(args[2], ex.Message);
                return 1;
            }
        }

        // Elevated helper mode: make this app replace Windows Task Manager, or restore the built-in one, then exit. Only
        // this executable may become the replacement (any program can start the helper with any path), and only from a
        // folder that only administrators can change.
        if (args.Length == 2 && args[0] == ReplaceTaskManagerOnArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            if (Environment.ProcessPath is not { } self || !IsThisExecutable(args[1], self)) return 87;
            try
            {
                Core.Native.TaskManagerReplacement.Enable(self);
                return 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                return 1;
            }
            catch (InvalidOperationException)
            {
                return 6;
            }
        }
        if (args.Length is 1 or 2 && args[0] == ReplaceTaskManagerOffArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            try
            {
                // With a path (uninstall), only restore if the redirect is ours, so another tool's entry stays.
                if (args.Length == 2) Core.Native.TaskManagerReplacement.DisableIfOurs(args[1]);
                else Core.Native.TaskManagerReplacement.Disable();
                return 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                return 1;
            }
        }

        // Elevated helper mode: switch the service's removal of written files from RAM on or off, then exit.
        if (args.Length == 1 && (args[0] == CacheTrimOnArgument || args[0] == CacheTrimOffArgument))
        {
            if (!FirewallRules.IsElevated) return 5;
            try
            {
                Core.Disk.CacheTrimmer.SetEnabled(args[0] == CacheTrimOnArgument);
                return 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return 1;
            }
        }

        // Elevated helper mode: set the standby limit in megabytes, or "off", for the History service, then exit.
        if (args.Length == 2 && args[0] == StandbyLimitArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            int? megabytes = args[1] == "off" ? null : int.TryParse(args[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value) ? value : -1;
            if (megabytes is < 0) return 87;
            try
            {
                Core.Native.StandbyLimiter.SetLimit(megabytes);
                return 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return 1;
            }
        }

        // Elevated helper mode: save one app's rules from the Rules page (JSON, Base64) in one step, then exit. With a
        // third argument, what failed is written to that file for the window that started the helper.
        if ((args.Length == 2 || args.Length == 3) && args[0] == RulesApplyArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            var details = new List<string>();
            int code;
            try
            {
                RuleChange? change = System.Text.Json.JsonSerializer.Deserialize<RuleChange>(Convert.FromBase64String(args[1]));
                code = change?.Apply(details) ?? RuleChange.Invalid;
            }
            catch (Exception ex) when (ex is FormatException or System.Text.Json.JsonException)
            {
                details.Add(ex.Message);
                code = RuleChange.Invalid;
            }
            if (args.Length == 3 && code != 0) Core.HelperResultFile.TryWrite(args[2], string.Join(Environment.NewLine, details));
            return code;
        }

        // Elevated helper mode: recovery for a damaged rules file. Removes every rule filter and the file, so both
        // agree again; whole-app blocks stay. Then exit.
        if (args.Length == 1 && args[0] == RulesResetArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            CommandResult result = FirewallRules.ResetPolicies();
            return result.Succeeded ? 0 : (result.ExitCode == 0 ? 1 : result.ExitCode);
        }

        // Elevated helper mode: switch one of Windows' memory manager features on or off, then exit.
        if (args.Length is 3 or 4 && args[0] == MemoryFeatureArgument && (args[2] == "on" || args[2] == "off"))
        {
            if (!FirewallRules.IsElevated) return 5;
            if (!Core.Native.MemoryManager.Features.Contains(args[1])) return 87;
            if (args.Length == 4 && !Core.HelperResultFile.IsAcceptable(args[3])) return 87;
            try
            {
                Core.Native.MemoryManager.Set(args[1], args[2] == "on");
                return 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException
                or System.Management.ManagementException or System.Runtime.InteropServices.COMException or System.ServiceProcess.TimeoutException or System.Text.Json.JsonException)
            {
                if (args.Length == 4) Core.HelperResultFile.TryWrite(args[3], ex.Message);
                return 1;
            }
        }

        // Elevated helper mode for the uninstaller: undo everything outside the app folder, then exit.
        if ((args.Length == 3 || (args.Length == 4 && args[3] == RemoveDataArgument)) && args[0] == UninstallCleanupArgument)
        {
            if (!FirewallRules.IsElevated) return 5;
            if (Environment.ProcessPath is not { } self || !IsThisExecutable(args[1], self)) return 87;
            return UninstallCleanup(self, args[2], removeData: args.Length == 4);
        }

        WaitForPreviousInstance(args);
        // --test-instance: automated UI tests run a build next to the copy the user has open.
        if (!args.Contains(TestInstanceArgument) && !TryAcquireSingleInstance())
        {
            ActivateExistingWindow();
            return 0;
        }

        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            // The language must be chosen before XAML loads any resource; --lang overrides the setting for tests.
            int langIndex = Array.IndexOf(args, "--lang");
            Loc.ApplyLanguage(langIndex >= 0 && langIndex + 1 < args.Length ? args[langIndex + 1] : AppSettings.Load().Language);
            Application.Start(_ =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                new App();
            });
            return 0;
        }
        finally
        {
            ReleaseSingleInstance();
        }
    }

    private static bool TryAcquireSingleInstance()
    {
        try
        {
            s_singleInstance = new Mutex(initiallyOwned: false, SingleInstanceMutexName);
        }
        catch (UnauthorizedAccessException)
        {
            // An elevated instance created the mutex; a standard-user process may not open it. That still means
            // another instance is running, so hand over to it instead of crashing.
            return false;
        }

        try
        {
            return s_singleInstance.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    internal static void ReleaseSingleInstance()
    {
        if (s_singleInstance is null) return;
        try
        {
            s_singleInstance.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned by this thread/process.
        }
        s_singleInstance.Dispose();
        s_singleInstance = null;
    }

    /// <summary>After "Restart as administrator" the new process waits until the old window has closed.</summary>
    private static void WaitForPreviousInstance(string[] args)
    {
        int index = Array.IndexOf(args, WaitForProcessArgument);
        if (index < 0 || index + 1 >= args.Length) return;
        if (!int.TryParse(args[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid)) return;
        try
        {
            using Process previous = Process.GetProcessById(pid);
            previous.WaitForExit(10000);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already gone, or cannot be opened from this integrity level.
        }
    }

    private static void ActivateExistingWindow()
    {
        string name = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "NaxTaskManager");
        foreach (Process process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId || process.MainWindowHandle == IntPtr.Zero) continue;
                if (IsIconic(process.MainWindowHandle)) ShowWindow(process.MainWindowHandle, 9);
                SetForegroundWindow(process.MainWindowHandle);
                return;
            }
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
}
