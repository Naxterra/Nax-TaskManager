using NaxTaskManager.Core.Startup;
using Microsoft.Win32;

namespace NaxTaskManager.Core.Tests;

internal static class BackgroundAndTasksTests
{
    public static IEnumerable<(string Name, string Scenario, Action Body)> All()
    {
        yield return ("background_permission_roundtrip_all_three_states",
            "Writing Never, Always, and PowerOptimized under an isolated test registry root persists the expected DWORD flags and reads back accurately.",
            () =>
            {
                string testRoot = @"Software\NaxTaskManagerTests\BgPerm_" + Guid.NewGuid().ToString("N");
                const string family = "TestVendor.SampleApp_1234567890abc";
                try
                {
                    Check.Equal(BackgroundAppPermission.PowerOptimized, BackgroundApps.ReadPermission(Registry.CurrentUser, testRoot, family));

                    BackgroundApps.WritePermission(Registry.CurrentUser, testRoot, family, BackgroundAppPermission.Never);
                    Check.Equal(BackgroundAppPermission.Never, BackgroundApps.ReadPermission(Registry.CurrentUser, testRoot, family));

                    BackgroundApps.WritePermission(Registry.CurrentUser, testRoot, family, BackgroundAppPermission.Always);
                    Check.Equal(BackgroundAppPermission.Always, BackgroundApps.ReadPermission(Registry.CurrentUser, testRoot, family));

                    BackgroundApps.WritePermission(Registry.CurrentUser, testRoot, family, BackgroundAppPermission.PowerOptimized);
                    Check.Equal(BackgroundAppPermission.PowerOptimized, BackgroundApps.ReadPermission(Registry.CurrentUser, testRoot, family));
                }
                finally
                {
                    Registry.CurrentUser.DeleteSubKeyTree(testRoot, throwOnMissingSubKey: false);
                }
            });

        yield return ("background_permission_policy_precedence_and_lock",
            "Per-app ForceDeny, ForceAllow, and UserInControl lists override global AppPrivacy policy, and GlobalUserDisabled reports effectively Never without marking locked.",
            () =>
            {
                var policy = new BackgroundApps.AppPrivacyPolicy(
                    GlobalPolicy: 2,
                    ForceDeny: new HashSet<string>(["Vendor.Denied_abc"], StringComparer.OrdinalIgnoreCase),
                    ForceAllow: new HashSet<string>(["Vendor.Allowed_abc"], StringComparer.OrdinalIgnoreCase),
                    UserInControl: new HashSet<string>(["Vendor.UserChoice_abc"], StringComparer.OrdinalIgnoreCase),
                    GlobalUserDisabled: false);

                Check.Equal(BackgroundPolicyLock.ForcedDeny, BackgroundApps.EvaluatePolicyLock(policy, "Vendor.Other_abc"));
                Check.Equal(BackgroundPolicyLock.ForcedDeny, BackgroundApps.EvaluatePolicyLock(policy, "vendor.denied_abc"));
                Check.Equal(BackgroundPolicyLock.ForcedAllow, BackgroundApps.EvaluatePolicyLock(policy, "vendor.allowed_abc"));
                Check.Equal(BackgroundPolicyLock.None, BackgroundApps.EvaluatePolicyLock(policy, "vendor.userchoice_abc"));

                var globalOff = new BackgroundApps.AppPrivacyPolicy(
                    GlobalPolicy: 0,
                    ForceDeny: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    ForceAllow: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    UserInControl: new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    GlobalUserDisabled: true);

                Check.Equal(BackgroundPolicyLock.GlobalUserDisabled, BackgroundApps.EvaluatePolicyLock(globalOff, "Vendor.Any_abc"));
                var app = new BackgroundApp("Vendor.Any_abc", "Vendor.Any_1.0_x64__abc", "Any", "Vendor", "", "",
                    BackgroundAppPermission.Always, BackgroundPolicyLock.GlobalUserDisabled, false, true, false);
                Check.That(!app.Locked, "GlobalUserDisabled should not mark the app as locked by system policy");
                Check.That(!app.CanEdit, "GlobalUserDisabled should disable per-app editing to avoid silent snap-back");
                Check.Equal(BackgroundAppPermission.Never, app.EffectivePermission);
            });

        yield return ("background_unrelated_machine_privacy_key_does_not_mask_user_policy",
            "An AppPrivacy policy key containing only unrelated values in the machine hive does not hide user-level LetAppsRunInBackground locks.",
            () =>
            {
                string testBase = @"Software\NaxTaskManagerTests\BgPolicy_" + Guid.NewGuid().ToString("N");
                string fakeMachinePolicy = testBase + @"\Machine\AppPrivacy";
                string fakeUserPolicy = testBase + @"\User\AppPrivacy";
                string fakeBgRoot = testBase + @"\User\BackgroundAccessApplications";
                try
                {
                    using (RegistryKey m = Registry.CurrentUser.CreateSubKey(fakeMachinePolicy, writable: true))
                    {
                        m.SetValue("LetAppsAccessCamera", 2, RegistryValueKind.DWord);
                    }
                    using (RegistryKey u = Registry.CurrentUser.CreateSubKey(fakeUserPolicy, writable: true))
                    {
                        u.SetValue("LetAppsRunInBackground_ForceDenyTheseApps", new[] { "Vendor.LockedByUserPolicy_abc" }, RegistryValueKind.MultiString);
                    }
                    using RegistryKey fakeMachineHive = Registry.CurrentUser.OpenSubKey(testBase + @"\Machine")!;
                    using RegistryKey fakeUserHive = Registry.CurrentUser.OpenSubKey(testBase + @"\User")!;
                    BackgroundApps.AppPrivacyPolicy policy = BackgroundApps.ReadPolicy(fakeMachineHive, fakeUserHive, "AppPrivacy", "BackgroundAccessApplications");
                    Check.Equal(BackgroundPolicyLock.ForcedDeny, BackgroundApps.EvaluatePolicyLock(policy, "Vendor.LockedByUserPolicy_abc"));
                }
                finally
                {
                    Registry.CurrentUser.DeleteSubKeyTree(testBase, throwOnMissingSubKey: false);
                }
            });

        yield return ("background_invalid_package_family_rejected",
            "Invalid, traversal, whitespace, or malformed package family names are rejected before any registry write.",
            () =>
            {
                string[] bad = ["", "   ", "NoUnderscore", @"Bad\Path_abc", "Bad/Path_abc", "Bad..Name_abc", "Has Space_abc", "_leading", "trailing_", "Bad\nLine_abc"];
                foreach (string candidate in bad)
                {
                    Check.That(!BackgroundApps.IsValidPackageFamilyName(candidate), $"accepted invalid package family '{candidate}'");
                    bool threw = false;
                    try { BackgroundApps.SetPermission(candidate, BackgroundAppPermission.Never); }
                    catch (ArgumentException) { threw = true; }
                    Check.That(threw, $"SetPermission did not reject '{candidate}'");
                }
                Check.That(BackgroundApps.IsValidPackageFamilyName("5319275A.WhatsAppDesktop_cv1g1gvanyjgm"), "rejected valid WhatsApp package family");
            });

        yield return ("background_live_enumeration_reads_installed_packages_cleanly",
            "Live read-only enumeration of packaged background apps returns installed packages with valid identifiers and no errors.",
            () =>
            {
                List<BackgroundApp> apps = BackgroundApps.Read();
                Check.That(apps.Count > 0, "expected at least one installed packaged background app on Windows 11");
                Check.That(apps.All(app => BackgroundApps.IsValidPackageFamilyName(app.PackageFamilyName)), "invalid package family returned");
                Check.That(apps.All(app => !string.IsNullOrWhiteSpace(app.DisplayName)), "blank display name returned");
            });

        yield return ("scheduled_task_path_validation_rejects_traversal_and_malformed",
            "Task path validation accepts root and nested task paths and rejects relative, traversal, slash, or control-character paths.",
            () =>
            {
                Check.That(ScheduledTasks.TrySplitTaskPath(@"\MyTask", out string rootFolder, out string rootTask), "failed to split root task");
                Check.Equal(@"\", rootFolder);
                Check.Equal("MyTask", rootTask);

                Check.That(ScheduledTasks.TrySplitTaskPath(@"\Mozilla\Firefox Background Update", out string subFolder, out string subTask), "failed to split nested task");
                Check.Equal(@"\Mozilla", subFolder);
                Check.Equal("Firefox Background Update", subTask);

                string[] bad = ["", "   ", "NoLeadingSlash", @"\", @"\Folder\", @"\A\..\B", @"\Bad/Slash", "\\Bad\0Null", "\\Bad\r\nTask"];
                foreach (string candidate in bad)
                {
                    Check.That(!ScheduledTasks.TrySplitTaskPath(candidate, out _, out _), $"accepted invalid task path '{candidate}'");
                    bool threw = false;
                    try { ScheduledTasks.SetEnabled(candidate, false); }
                    catch (ArgumentException) { threw = true; }
                    Check.That(threw, $"SetEnabled did not reject '{candidate}'");

                    bool deleteThrew = false;
                    try { ScheduledTasks.Delete(candidate); }
                    catch (ArgumentException) { deleteThrew = true; }
                    Check.That(deleteThrew, $"Delete did not reject '{candidate}'");
                }
            });

        yield return ("scheduled_task_xml_parses_triggers_actions_and_principal",
            "Task Scheduler XML parsing extracts author, description, command, deduplicated triggers, elevation, hidden flag, and COM handler fallback.",
            () =>
            {
                const string execXml = """
                    <?xml version="1.0" encoding="UTF-16"?>
                    <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                      <RegistrationInfo>
                        <Author>Example Corp</Author>
                        <Description>Checks for updates</Description>
                      </RegistrationInfo>
                      <Triggers>
                        <LogonTrigger><Enabled>true</Enabled></LogonTrigger>
                        <CalendarTrigger><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>
                        <LogonTrigger><Enabled>true</Enabled></LogonTrigger>
                      </Triggers>
                      <Principals>
                        <Principal id="Author">
                          <UserId>NT AUTHORITY\SYSTEM</UserId>
                          <RunLevel>HighestAvailable</RunLevel>
                        </Principal>
                      </Principals>
                      <Settings><Hidden>true</Hidden></Settings>
                      <Actions Context="Author">
                        <Exec>
                          <Command>cmd.exe</Command>
                          <Arguments>/c echo hi</Arguments>
                        </Exec>
                      </Actions>
                    </Task>
                    """;
                ScheduledTasks.ParsedTaskXml parsed = ScheduledTasks.ParseTaskXml(execXml);
                Check.Equal("Example Corp", parsed.Author);
                Check.Equal("Checks for updates", parsed.Description);
                Check.Equal("cmd.exe /c echo hi", parsed.Command);
                Check.That(parsed.ExecutablePath.EndsWith("cmd.exe", StringComparison.OrdinalIgnoreCase), $"expected cmd.exe path, got '{parsed.ExecutablePath}'");
                Check.Equal(2, parsed.Triggers.Count);
                Check.Equal(ScheduledTaskTriggerKind.Logon, parsed.Triggers[0]);
                Check.Equal(ScheduledTaskTriggerKind.Daily, parsed.Triggers[1]);
                Check.Equal(@"NT AUTHORITY\SYSTEM", parsed.RunAs);
                Check.That(parsed.Elevated, "expected Elevated=true");
                Check.That(parsed.Hidden, "expected Hidden=true");

                const string comXml = """
                    <Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                      <Actions><ComHandler><ClassId>{11111111-2222-3333-4444-555555555555}</ClassId><Data>Sync</Data></ComHandler></Actions>
                    </Task>
                    """;
                ScheduledTasks.ParsedTaskXml comParsed = ScheduledTasks.ParseTaskXml(comXml);
                Check.Equal("COM {11111111-2222-3333-4444-555555555555} Sync", comParsed.Command);
            });

        yield return ("scheduled_task_oa_date_filters_sentinel_values",
            "Task Scheduler OLE Automation sentinel dates return null while real run timestamps convert cleanly.",
            () =>
            {
                Check.That(ScheduledTasks.ParseOaDate(0.0) is null, "0.0 should return null");
                Check.That(ScheduledTasks.ParseOaDate(double.NaN) is null, "NaN should return null");
                Check.That(ScheduledTasks.ParseOaDate(new DateTime(1999, 12, 31).ToOADate()) is null, "pre-2000 date should return null");
                DateTime sample = new(2026, 12, 11, 14, 30, 0, DateTimeKind.Local);
                DateTime? parsed = ScheduledTasks.ParseOaDate(sample.ToOADate());
                Check.That(parsed is not null && Math.Abs((parsed.Value - sample).TotalSeconds) < 1, "valid timestamp failed roundtrip");
            });

        yield return ("scheduled_task_windows_and_privileged_classification",
            "Windows OS task folders are separated from third-party folders, and privileged accounts are flagged as requiring elevation.",
            () =>
            {
                Check.That(ScheduledTasks.IsWindowsFolder(@"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan"), "Windows folder not detected");
                Check.That(ScheduledTasks.IsWindowsFolder(@"\Microsoft\Windows Defender\Windows Defender Scheduled Scan"), "Windows Defender folder not detected");
                Check.That(!ScheduledTasks.IsWindowsFolder(@"\Mozilla\Firefox Background Update"), "Mozilla task misclassified as Windows");
                Check.That(!ScheduledTasks.IsWindowsFolder(@"\GoogleUser\GoogleUpdater\Task"), "Google task misclassified as Windows");
                Check.That(ScheduledTasks.IsPrivilegedAccount("SYSTEM"), "SYSTEM not marked privileged");
                Check.That(ScheduledTasks.IsPrivilegedAccount(@"NT AUTHORITY\SYSTEM"), "NT AUTHORITY\\SYSTEM not marked privileged");
                Check.That(ScheduledTasks.IsPrivilegedAccount("S-1-5-18"), "S-1-5-18 not marked privileged");
                Check.That(!ScheduledTasks.IsPrivilegedAccount(@"DESKTOP\User"), "standard user misclassified as privileged");
            });

        yield return ("scheduled_task_live_enumeration_reads_tasks_without_mutating",
            "Live read-only enumeration through the Task Scheduler COM API succeeds and returns tasks with valid paths.",
            () =>
            {
                List<ScheduledTaskEntry> tasks = ScheduledTasks.Read();
                Check.That(tasks.Count > 0, "expected at least one scheduled task from Task Scheduler");
                Check.That(tasks.All(task => task.Path.StartsWith('\\') && !string.IsNullOrWhiteSpace(task.Name)), "invalid task path or name returned");
            });
    }
}
