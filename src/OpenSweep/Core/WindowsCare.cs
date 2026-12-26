using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenSweep.Core
{
    /// <summary>Only the facts deliberately collected for a local Windows care report.</summary>
    public sealed class WindowsCareSnapshot
    {
        public DateTimeOffset CapturedAt { get; }
        public string OperatingSystem { get; }
        public long? RamBytes { get; }
        public long? SystemDriveBytes { get; }
        public long? AvailableSystemDriveBytes { get; }
        public bool? IsAdministrator { get; }

        public WindowsCareSnapshot(DateTimeOffset capturedAt, string operatingSystem, long? ramBytes,
            long? systemDriveBytes, long? availableSystemDriveBytes, bool? isAdministrator)
        {
            CapturedAt = capturedAt;
            // Keep the OS caption on one line; no arbitrary errors or paths enter a report.
            var caption = new string((operatingSystem ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
            OperatingSystem = caption.Length == 0 || caption.Equals("Windows", StringComparison.OrdinalIgnoreCase)
                ? Loc.T("WindowsVersionUnavailable") : caption;
            RamBytes = ramBytes > 0 ? ramBytes : null;
            SystemDriveBytes = systemDriveBytes > 0 ? systemDriveBytes : null;
            AvailableSystemDriveBytes = SystemDriveBytes.HasValue && availableSystemDriveBytes >= 0 &&
                availableSystemDriveBytes <= SystemDriveBytes ? availableSystemDriveBytes : null;
            IsAdministrator = isAdministrator;
        }

        public string RamText => RamBytes.HasValue ? Loc.F("Installed2", Fmt.Bytes(RamBytes.Value)) : Loc.T("Unavailable");
        public string AccessText => IsAdministrator.HasValue
            ? (IsAdministrator.Value ? Loc.T("Administrator") : Loc.T("StandardUser")) : Loc.T("Unavailable");
        public double? AvailablePercentage => AvailableSystemDriveBytes.HasValue && SystemDriveBytes.HasValue
            ? AvailableSystemDriveBytes.Value * 100.0 / SystemDriveBytes.Value : (double?)null;
        public string DriveText => !SystemDriveBytes.HasValue ? Loc.T("Unavailable")
            : !AvailableSystemDriveBytes.HasValue ? Loc.F("TotalFreeSpaceUnavailable", Fmt.Bytes(SystemDriveBytes.Value))
            : Loc.F("FreeOfAvailable",
                Fmt.Bytes(AvailableSystemDriveBytes.Value), Fmt.Bytes(SystemDriveBytes.Value), AvailablePercentage.Value);

        public string ToReport()
        {
            var text = new StringBuilder();
            text.AppendLine(Loc.T("OpenSweepWindowsCareSnapshot"));
            text.AppendLine(Loc.F("CapturedUTC", CapturedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)));
            text.AppendLine(Loc.F("OperatingSystem", OperatingSystem));
            text.AppendLine(Loc.F("InstalledMemory", RawBytes(RamBytes)));
            text.AppendLine(Loc.F("SystemDriveCapacity", RawBytes(SystemDriveBytes)));
            text.AppendLine(Loc.F("SystemDriveAvailableSpace", RawBytes(AvailableSystemDriveBytes)));
            text.AppendLine(Loc.F("OpenSweepAccess2", AccessText));
            text.AppendLine();
            text.AppendLine(Loc.T("ScopeReadOnlySystemInformationMemoryCapacity"));
            text.AppendLine(Loc.T("NoPerformanceMalwareUpdateOrSystemFile"));
            text.AppendLine(Loc.T("UserNamesComputerNamesInstalledAppLists"));
            return text.ToString();
        }

        static string RawBytes(long? value) => value.HasValue
            ? Loc.F("Bytes", Fmt.Bytes(value.Value), value.Value.ToString(CultureInfo.InvariantCulture)) : Loc.T("Unavailable");
    }

    public sealed class WindowsCareAction
    {
        public string Label { get; }
        public string Key { get; }
        public bool IsExternal { get; }
        public string ToolTip => IsExternal ? Loc.T("OpensWindowsSettingsOrMicrosoftSGuide") : Loc.T("OpensThisToolInOpenSweep");

        public WindowsCareAction(string label, string key, bool isExternal)
        {
            Label = label;
            Key = key;
            IsExternal = isExternal;
        }
    }

    public sealed class WindowsCareGuide
    {
        public string Glyph { get; }
        public string Title { get; }
        public string Description { get; }
        public string Advice { get; }
        public ReadOnlyCollection<WindowsCareAction> Actions { get; }

        public WindowsCareGuide(string glyph, string title, string description, string advice, params WindowsCareAction[] actions)
        {
            Glyph = glyph;
            Title = title;
            Description = description;
            Advice = advice;
            Actions = Array.AsReadOnly(actions);
        }
    }

    /// <summary>Fixed navigation targets; button data cannot become an arbitrary command or URI.</summary>
    public static class WindowsCareCatalog
    {
        // Microsoft documents these Settings URIs in:
        // https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings-app
        static readonly Dictionary<string, string> ExternalTargets = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["startup-settings"] = "ms-settings:startupapps",
            ["storage-settings"] = "ms-settings:storagepolicies",
            ["notifications-settings"] = "ms-settings:notifications",
            ["active-hours-settings"] = "ms-settings:windowsupdate-activehours",
            ["update-settings"] = "ms-settings:windowsupdate",
            ["privacy-settings"] = "ms-settings:privacy",
            ["repair-guide"] = "https://support.microsoft.com/en-us/windows/using-system-file-checker-in-windows-365e0031-36b1-6031-f804-8fd86e0ef4ca",
            ["performance-guide"] = "https://support.microsoft.com/en-us/windows/tips-to-improve-pc-performance-in-windows-b3b3ef5b-5953-fb6a-2528-4bbed82fba96"
        };
        static readonly HashSet<string> InternalPages = new HashSet<string>(StringComparer.Ordinal)
            { "startup", "disk", "cleaner", "winupdate", "restore" };

        public static bool TryGetExternalTarget(string key, out string target)
        {
            target = null;
            return key != null && ExternalTargets.TryGetValue(key, out target);
        }

        public static bool IsInternalPage(string key) => key != null && InternalPages.Contains(key);

        public static ReadOnlyCollection<WindowsCareGuide> Guides => Array.AsReadOnly(new[]
        {
            new WindowsCareGuide("\uE7E8", Loc.T("SlowStartup"), Loc.T("ChooseWhichAppsNeedToStartWhen"),
                Loc.T("DisableNonessentialStartupAppsOneAtA"),
                new WindowsCareAction(Loc.T("ReviewStartupApps"), "startup", false),
                new WindowsCareAction(Loc.T("StartupSettings"), "startup-settings", true)),
            new WindowsCareGuide("\uEDA2", Loc.T("LowDiskSpace"), Loc.T("FindLargeFoldersBeforeDecidingWhatTo"),
                Loc.T("UseDiskAnalyzerToLocateLargeFiles"),
                new WindowsCareAction(Loc.T("AnalyzeDiskSpace"), "disk", false),
                new WindowsCareAction(Loc.T("CustomClean2"), "cleaner", false),
                new WindowsCareAction(Loc.T("StorageSense"), "storage-settings", true)),
            new WindowsCareGuide("\uE7F4", Loc.T("TooManyInterruptions"), Loc.T("AdjustNotificationsForTheAppsThatInterrupt"),
                Loc.T("InWindowsSettingsReviewEachAppS"),
                new WindowsCareAction(Loc.T("NotificationSettings"), "notifications-settings", true)),
            new WindowsCareGuide("\uE895", Loc.T("UpdatesAndRestartTiming"), Loc.T("KeepUpdatesMovingWhileChoosingABetter"),
                Loc.T("ReviewPendingUpdatesAndSetActiveHours"),
                new WindowsCareAction(Loc.T("ReviewWindowsUpdates"), "winupdate", false),
                new WindowsCareAction(Loc.T("SetActiveHours"), "active-hours-settings", true),
                new WindowsCareAction(Loc.T("WindowsUpdateSettings"), "update-settings", true)),
            new WindowsCareGuide("\uE72E", Loc.T("AppPermissions"), Loc.T("ReviewWhatAppsCanAccessInWindows"),
                Loc.T("CheckTheRelevantPrivacyCategorySuchAs"),
                new WindowsCareAction(Loc.T("PrivacySettings"), "privacy-settings", true)),
            new WindowsCareGuide("\uE90F", Loc.T("WindowsErrorsOrCrashes"), Loc.T("UseMicrosoftSRepairGuidanceWhenWindows"),
                Loc.T("InstallPendingUpdatesAndRestartFirstMicrosoft"),
                new WindowsCareAction(Loc.T("OpenMicrosoftRepairGuide"), "repair-guide", true),
                new WindowsCareAction(Loc.T("SystemRestoreTools"), "restore", false))
        });
    }
}
