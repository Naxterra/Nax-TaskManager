using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace NaxTaskManager.Core.Startup;

/// <summary>
/// Per-app background execution preference shown in Windows Settings under Installed apps -> Advanced options.
/// </summary>
public enum BackgroundAppPermission
{
    /// <summary>Windows manages background execution based on power and usage (default).</summary>
    PowerOptimized,
    /// <summary>The app may run in the background even under energy saver restrictions.</summary>
    Always,
    /// <summary>The app is blocked from running background tasks.</summary>
    Never
}

/// <summary>Whether system policy or the user's global toggle overrides the per-app background permission.</summary>
public enum BackgroundPolicyLock
{
    None,
    ForcedAllow,
    ForcedDeny,
    GlobalUserDisabled
}

public sealed record BackgroundApp(
    string PackageFamilyName,
    string PackageFullName,
    string DisplayName,
    string Publisher,
    string ExecutablePath,
    string InstallLocation,
    BackgroundAppPermission Permission,
    BackgroundPolicyLock PolicyLock,
    bool IsSystemPackage,
    bool DeclaresBackgroundTasks,
    bool DeclaresComServer)
{
    public bool Locked => PolicyLock is BackgroundPolicyLock.ForcedAllow or BackgroundPolicyLock.ForcedDeny;
    public bool CanEdit => PolicyLock == BackgroundPolicyLock.None;
    /// <summary>
    /// True when the entry exists only as a per-user BackgroundAccessApplications registry key and can be removed
    /// without uninstalling the package. Apps that declare windows.backgroundTasks in their manifest stay listed.
    /// </summary>
    public bool CanDelete => !DeclaresBackgroundTasks && CanEdit;

    public BackgroundAppPermission EffectivePermission => PolicyLock switch
    {
        BackgroundPolicyLock.ForcedAllow => BackgroundAppPermission.Always,
        BackgroundPolicyLock.ForcedDeny => BackgroundAppPermission.Never,
        BackgroundPolicyLock.GlobalUserDisabled => BackgroundAppPermission.Never,
        _ => Permission
    };

    public string Key => PackageFamilyName;
}

/// <summary>
/// Reads and updates Windows 11 per-app background execution permissions for packaged Store and MSIX apps.
/// Settings live per user under HKCU\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications
/// and are constrained by AppPrivacy group policy values under Software\Policies\Microsoft\Windows\AppPrivacy.
/// </summary>
public static class BackgroundApps
{
    internal const string BackgroundAccessRoot = @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications";
    internal const string AppPrivacyPolicyRoot = @"Software\Policies\Microsoft\Windows\AppPrivacy";

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int ErrorInsufficientBuffer = 122;

    public static List<BackgroundApp> Read()
    {
        var result = new List<BackgroundApp>();
        IEnumerable<Windows.ApplicationModel.Package> packages;
        try
        {
            packages = new Windows.Management.Deployment.PackageManager().FindPackagesForUser("");
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            return result;
        }

        HashSet<string> registeredFamilies = ReadRegisteredFamilies(Registry.CurrentUser, BackgroundAccessRoot);
        AppPrivacyPolicy policy = ReadPolicy(Registry.LocalMachine, Registry.CurrentUser, AppPrivacyPolicyRoot, BackgroundAccessRoot);
        var seenFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Windows.ApplicationModel.Package package in packages)
        {
            try
            {
                if (package.IsFramework || package.IsResourcePackage) continue;
                string family = package.Id.FamilyName;
                if (string.IsNullOrWhiteSpace(family) || !seenFamilies.Add(family)) continue;

                string folder = package.InstalledPath;
                string manifestPath = Path.Combine(folder, "AppxManifest.xml");
                bool declaresBackgroundTasks = false;
                bool declaresComServer = false;
                string executablePath = "";

                if (File.Exists(manifestPath))
                {
                    string manifestText = File.ReadAllText(manifestPath);
                    declaresBackgroundTasks = manifestText.Contains("windows.backgroundTasks", StringComparison.Ordinal);
                    declaresComServer = manifestText.Contains("windows.comServer", StringComparison.Ordinal);
                    if (!declaresBackgroundTasks && !registeredFamilies.Contains(family)) continue;
                    executablePath = ResolvePrimaryExecutable(folder, manifestText);
                }
                else if (!registeredFamilies.Contains(family))
                {
                    continue;
                }

                BackgroundAppPermission permission = ReadPermission(Registry.CurrentUser, BackgroundAccessRoot, family);
                BackgroundPolicyLock policyLock = EvaluatePolicyLock(policy, family);
                bool isSystem = package.SignatureKind == Windows.ApplicationModel.PackageSignatureKind.System;

                result.Add(new BackgroundApp(
                    PackageFamilyName: family,
                    PackageFullName: package.Id.FullName,
                    DisplayName: SafeDisplayName(package),
                    Publisher: SafePublisher(package),
                    ExecutablePath: executablePath,
                    InstallLocation: folder,
                    Permission: permission,
                    PolicyLock: policyLock,
                    IsSystemPackage: isSystem,
                    DeclaresBackgroundTasks: declaresBackgroundTasks,
                    DeclaresComServer: declaresComServer));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or System.Xml.XmlException or ArgumentException)
            {
                // One unreadable package must not hide the others.
            }
        }

        return result;
    }

    public static void SetPermission(string packageFamilyName, BackgroundAppPermission permission)
    {
        if (!IsValidPackageFamilyName(packageFamilyName))
        {
            throw new ArgumentException("Invalid package family name.", nameof(packageFamilyName));
        }

        AppPrivacyPolicy policy = ReadPolicy(Registry.LocalMachine, Registry.CurrentUser, AppPrivacyPolicyRoot, BackgroundAccessRoot);
        BackgroundPolicyLock policyLock = EvaluatePolicyLock(policy, packageFamilyName);
        if (policyLock is BackgroundPolicyLock.ForcedAllow or BackgroundPolicyLock.ForcedDeny)
        {
            throw new UnauthorizedAccessException("This app's background permission is locked by system policy.");
        }

        WritePermission(Registry.CurrentUser, BackgroundAccessRoot, packageFamilyName, permission);
    }

    /// <summary>
    /// Removes a package's per-user registration under BackgroundAccessApplications without uninstalling the app.
    /// </summary>
    public static void Delete(string packageFamilyName)
    {
        if (!IsValidPackageFamilyName(packageFamilyName))
        {
            throw new ArgumentException("Invalid package family name.", nameof(packageFamilyName));
        }

        AppPrivacyPolicy policy = ReadPolicy(Registry.LocalMachine, Registry.CurrentUser, AppPrivacyPolicyRoot, BackgroundAccessRoot);
        BackgroundPolicyLock policyLock = EvaluatePolicyLock(policy, packageFamilyName);
        if (policyLock is BackgroundPolicyLock.ForcedAllow or BackgroundPolicyLock.ForcedDeny)
        {
            throw new UnauthorizedAccessException("This app's background permission is locked by system policy.");
        }

        DeleteRegistration(Registry.CurrentUser, BackgroundAccessRoot, packageFamilyName);
    }

    /// <summary>Returns the current permission and policy state for a single package family name.</summary>
    public static (BackgroundAppPermission Permission, BackgroundPolicyLock PolicyLock) GetState(string packageFamilyName)
    {
        if (!IsValidPackageFamilyName(packageFamilyName))
        {
            return (BackgroundAppPermission.PowerOptimized, BackgroundPolicyLock.None);
        }
        AppPrivacyPolicy policy = ReadPolicy(Registry.LocalMachine, Registry.CurrentUser, AppPrivacyPolicyRoot, BackgroundAccessRoot);
        return (ReadPermission(Registry.CurrentUser, BackgroundAccessRoot, packageFamilyName), EvaluatePolicyLock(policy, packageFamilyName));
    }

    /// <summary>Returns the package family name of a running packaged process, or null for classic Win32 processes.</summary>
    public static string? TryGetPackageFamilyForProcess(int pid)
    {
        if (pid <= 0) return null;
        IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            uint length = 0;
            int status = GetPackageFamilyName(handle, ref length, null);
            if (status != ErrorInsufficientBuffer || length == 0 || length > 256) return null;
            var buffer = new StringBuilder((int)length);
            status = GetPackageFamilyName(handle, ref length, buffer);
            return status == 0 && buffer.Length > 0 ? buffer.ToString() : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    internal static bool IsValidPackageFamilyName(string? family)
    {
        if (string.IsNullOrWhiteSpace(family) || family.Length > 128) return false;
        if (family.Contains('\\') || family.Contains('/') || family.Contains("..")) return false;
        int underscore = family.LastIndexOf('_');
        if (underscore <= 0 || underscore >= family.Length - 1) return false;
        foreach (char c in family)
        {
            if (char.IsControl(c) || char.IsWhiteSpace(c)) return false;
        }
        return true;
    }

    internal static BackgroundAppPermission ReadPermission(RegistryKey root, string basePath, string family)
    {
        try
        {
            using RegistryKey? key = root.OpenSubKey(basePath + "\\" + family);
            if (key is null) return BackgroundAppPermission.PowerOptimized;
            bool disabled = ReadDword(key, "Disabled") == 1
                || ReadDword(key, "DisabledByUser") == 1
                || ReadDword(key, "SleepDisabled") == 1;
            if (disabled) return BackgroundAppPermission.Never;

            bool always = ReadDword(key, "IgnoreBatterySaver") == 1
                || ReadDword(key, "SleepIgnoreBatterySaver") == 1;
            return always ? BackgroundAppPermission.Always : BackgroundAppPermission.PowerOptimized;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return BackgroundAppPermission.PowerOptimized;
        }
    }

    internal static void WritePermission(RegistryKey root, string basePath, string family, BackgroundAppPermission permission)
    {
        if (!IsValidPackageFamilyName(family)) throw new ArgumentException("Invalid package family name.", nameof(family));
        using RegistryKey key = root.CreateSubKey(basePath + "\\" + family, writable: true);
        switch (permission)
        {
            case BackgroundAppPermission.Never:
                key.SetValue("Disabled", 1, RegistryValueKind.DWord);
                key.SetValue("DisabledByUser", 1, RegistryValueKind.DWord);
                key.SetValue("SleepDisabled", 1, RegistryValueKind.DWord);
                key.SetValue("IgnoreBatterySaver", 0, RegistryValueKind.DWord);
                key.SetValue("SleepIgnoreBatterySaver", 0, RegistryValueKind.DWord);
                break;
            case BackgroundAppPermission.Always:
                key.SetValue("Disabled", 0, RegistryValueKind.DWord);
                key.SetValue("DisabledByUser", 0, RegistryValueKind.DWord);
                key.SetValue("SleepDisabled", 0, RegistryValueKind.DWord);
                key.SetValue("IgnoreBatterySaver", 1, RegistryValueKind.DWord);
                key.SetValue("SleepIgnoreBatterySaver", 1, RegistryValueKind.DWord);
                break;
            default:
                key.SetValue("Disabled", 0, RegistryValueKind.DWord);
                key.SetValue("DisabledByUser", 0, RegistryValueKind.DWord);
                key.SetValue("SleepDisabled", 0, RegistryValueKind.DWord);
                key.SetValue("IgnoreBatterySaver", 0, RegistryValueKind.DWord);
                key.SetValue("SleepIgnoreBatterySaver", 0, RegistryValueKind.DWord);
                break;
        }
    }

    internal static void DeleteRegistration(RegistryKey root, string basePath, string family)
    {
        if (!IsValidPackageFamilyName(family)) throw new ArgumentException("Invalid package family name.", nameof(family));
        using RegistryKey? parent = root.OpenSubKey(basePath, writable: true);
        parent?.DeleteSubKeyTree(family, throwOnMissingSubKey: false);
    }

    internal sealed record AppPrivacyPolicy(
        int? GlobalPolicy,
        HashSet<string> ForceDeny,
        HashSet<string> ForceAllow,
        HashSet<string> UserInControl,
        bool GlobalUserDisabled);

    internal static AppPrivacyPolicy ReadPolicy(RegistryKey machineRoot, RegistryKey userRoot, string policyPath, string backgroundRoot)
    {
        var forceDeny = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var forceAllow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var userInControl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? globalPolicy = null;

        bool readHive(RegistryKey hive)
        {
            try
            {
                using RegistryKey? key = hive.OpenSubKey(policyPath);
                if (key is null) return false;
                bool foundAny = false;
                if (key.GetValue("LetAppsRunInBackground") is int mode)
                {
                    globalPolicy = mode;
                    foundAny = true;
                }
                foundAny |= AddMultiString(key, "LetAppsRunInBackground_ForceDenyTheseApps", forceDeny);
                foundAny |= AddMultiString(key, "LetAppsRunInBackground_ForceAllowTheseApps", forceAllow);
                foundAny |= AddMultiString(key, "LetAppsRunInBackground_UserInControlOfTheseApps", userInControl);
                return foundAny;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                return false;
            }
        }

        // Machine policy is authoritative when it defines background-app policy values; otherwise fall back to user policy.
        if (!readHive(machineRoot))
        {
            readHive(userRoot);
        }

        bool globalUserDisabled = false;
        try
        {
            using RegistryKey? bgKey = userRoot.OpenSubKey(backgroundRoot);
            globalUserDisabled = bgKey is not null && ReadDword(bgKey, "GlobalUserDisabled") == 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        return new AppPrivacyPolicy(globalPolicy, forceDeny, forceAllow, userInControl, globalUserDisabled);
    }

    internal static BackgroundPolicyLock EvaluatePolicyLock(AppPrivacyPolicy policy, string family)
    {
        if (policy.ForceDeny.Contains(family)) return BackgroundPolicyLock.ForcedDeny;
        if (policy.ForceAllow.Contains(family)) return BackgroundPolicyLock.ForcedAllow;
        if (policy.UserInControl.Contains(family))
        {
            return policy.GlobalUserDisabled ? BackgroundPolicyLock.GlobalUserDisabled : BackgroundPolicyLock.None;
        }
        return policy.GlobalPolicy switch
        {
            2 => BackgroundPolicyLock.ForcedDeny,
            1 => BackgroundPolicyLock.ForcedAllow,
            _ => policy.GlobalUserDisabled ? BackgroundPolicyLock.GlobalUserDisabled : BackgroundPolicyLock.None
        };
    }

    private static HashSet<string> ReadRegisteredFamilies(RegistryKey root, string basePath)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using RegistryKey? key = root.OpenSubKey(basePath);
            if (key is null) return result;
            foreach (string name in key.GetSubKeyNames())
            {
                if (!string.IsNullOrWhiteSpace(name)) result.Add(name);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }
        return result;
    }

    private static string ResolvePrimaryExecutable(string folder, string manifestText)
    {
        try
        {
            XDocument doc = XDocument.Parse(manifestText);
            foreach (XElement app in doc.Descendants().Where(element => element.Name.LocalName == "Application"))
            {
                string? exe = (string?)app.Attribute("Executable");
                if (string.IsNullOrWhiteSpace(exe)) continue;
                string full = Path.Combine(folder, exe);
                if (File.Exists(full)) return full;
            }
            foreach (XElement server in doc.Descendants().Where(element => element.Name.LocalName == "ExeServer"))
            {
                string? exe = (string?)server.Attribute("Executable");
                if (string.IsNullOrWhiteSpace(exe)) continue;
                string full = Path.Combine(folder, exe);
                if (File.Exists(full)) return full;
            }
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or ArgumentException or IOException)
        {
        }
        return "";
    }

    private static bool AddMultiString(RegistryKey key, string valueName, HashSet<string> target)
    {
        object? raw = key.GetValue(valueName);
        if (raw is null) return false;
        if (raw is string[] items)
        {
            foreach (string item in items)
            {
                if (!string.IsNullOrWhiteSpace(item)) target.Add(item.Trim());
            }
            return true;
        }
        if (raw is string single && !string.IsNullOrWhiteSpace(single))
        {
            target.Add(single.Trim());
            return true;
        }
        return false;
    }

    private static int ReadDword(RegistryKey key, string name) => key.GetValue(name) is int value ? value : 0;

    private static string SafeDisplayName(Windows.ApplicationModel.Package package)
    {
        try { return string.IsNullOrWhiteSpace(package.DisplayName) ? package.Id.Name : package.DisplayName; }
        catch (COMException) { return package.Id.Name; }
    }

    private static string SafePublisher(Windows.ApplicationModel.Package package)
    {
        try { return package.PublisherDisplayName ?? ""; }
        catch (COMException) { return ""; }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFamilyName(IntPtr process, ref uint packageFamilyNameLength, StringBuilder? packageFamilyName);
}
