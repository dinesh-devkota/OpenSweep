using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static OpenSweep.Core.FileRule;

namespace OpenSweep.Core
{
    public static class CleanerCatalog
    {
        static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        static readonly string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        static string P(params string[] parts) => Path.Combine(parts);

        public static List<CleanerGroup> Build()
        {
            var items = new List<CleanerItem>();
            AddWindows(items);
            AddChromium(items, "Microsoft Edge", "edge", P(Local, @"Microsoft\Edge\User Data"), null, "msedge");
            AddChromium(items, "Google Chrome", "chrome", P(Local, @"Google\Chrome\User Data"), null, "chrome");
            AddChromium(items, "Brave", "brave", P(Local, @"BraveSoftware\Brave-Browser\User Data"), null, "brave");
            AddChromium(items, "Vivaldi", "vivaldi", P(Local, @"Vivaldi\User Data"), null, "vivaldi");
            foreach (var (name, folder) in new[] { ("Opera", "Opera Stable"), ("Opera GX", "Opera GX Stable") })
                AddChromium(items, name, name.ToLowerInvariant().Replace(" ", ""), P(Roaming, "Opera Software", folder),
                    P(Local, "Opera Software", folder), "opera");
            AddFirefox(items);
            AddApps(items);
            AddDeveloper(items);

            items = items.Where(IsAvailable).ToList();
            var saved = AppSettings.Current.CheckedCleanerItems;
            var set = saved != null ? new HashSet<string>(saved) : null;
            foreach (var i in items) i.IsChecked = set?.Contains(i.Id) ?? i.DefaultOn;

            return items.GroupBy(i => i.Group).Select(g =>
            {
                var grp = new CleanerGroup { Name = g.Key, Icon = IconFor(g.Key) };
                foreach (var i in g) grp.Items.Add(i);
                return grp;
            }).ToList();
        }

        static bool IsAvailable(CleanerItem i)
        {
            if (i.Kind != CleanKind.Files) return true;
            try { return i.Rules().Any(r => Directory.Exists(Environment.ExpandEnvironmentVariables(r.Dir))); }
            catch { return false; }
        }

        static string AppsGroup => Loc.T("Applications");
        static string DeveloperGroup => Loc.T("DeveloperTools");

        static string IconFor(string group)
        {
            if (group == "Windows") return "\uE770";
            if (group == AppsGroup) return "\uE71D";
            if (group == DeveloperGroup) return "\uE943";
            return "\uE774";
        }

        static CleanerItem Item(string id, string group, string name, string desc, bool on, params FileRule[] rules) =>
            new CleanerItem { Id = id, Group = group, Name = name, Description = desc, DefaultOn = on, Rules = () => rules };

        static void AddWindows(List<CleanerItem> l)
        {
            const string g = "Windows";
            l.Add(Item("win.usertemp", g, Loc.T("TemporaryFiles"), Loc.T("FilesLeftInYourPersonalTempFolder"), true,
                Contents(Path.GetTempPath(), tempAge: true)));
            l.Add(new CleanerItem
            {
                Id = "win.systemtemp", Group = g, Name = Loc.T("WindowsTemporaryFiles"), DefaultOn = true, NeedsAdmin = true,
                Description = Loc.T("FilesLeftInTheWindowsTempFolder"), Rules = () => new[] { Contents(P(Win, "Temp"), tempAge: true) }
            });
            l.Add(new CleanerItem { Id = "win.recycle", Group = g, Name = Loc.T("RecycleBin"), Kind = CleanKind.RecycleBin, DefaultOn = false,
                Description = Loc.T("PermanentlyDeletesEverythingInTheRecycleBin") });
            l.Add(Item("win.thumbs", g, Loc.T("ThumbnailCache"), Loc.T("ExplorerPictureThumbnailsClearOnlyToTroubleshoot"), false,
                Files(P(Local, @"Microsoft\Windows\Explorer"), "thumbcache_*.db")));
            l.Add(Item("win.inetcache", g, Loc.T("InternetCacheWindows"), Loc.T("CachedWebContentUsedByWindowsAnd"), true,
                Contents(P(Local, @"Microsoft\Windows\INetCache"))));
            l.Add(Item("win.wer", g, Loc.T("WindowsErrorReports"), Loc.T("CrashReportsIncludingReportsStillWaitingTo"), false,
                Contents(P(ProgramData, @"Microsoft\Windows\WER\ReportArchive")), Contents(P(ProgramData, @"Microsoft\Windows\WER\ReportQueue")),
                Contents(P(ProgramData, @"Microsoft\Windows\WER\Temp")), Contents(P(Local, @"Microsoft\Windows\WER\ReportArchive")),
                Contents(P(Local, @"Microsoft\Windows\WER\ReportQueue"))));
            l.Add(Item("win.dumps", g, Loc.T("MemoryDumps"), Loc.T("CrashDumpFilesUsedToDiagnoseWindows"), false,
                Files(Win, "MEMORY.DMP"), Contents(P(Win, "Minidump")), Contents(P(Local, "CrashDumps")),
                Contents(P(Win, "LiveKernelReports"))));
            var logs = Tree(P(Win, "Logs"), "*.log", "*.etl", "*.cab");
            logs.UseTempAge = true;
            l.Add(new CleanerItem { Id = "win.logs", Group = g, Name = Loc.T("WindowsLogFiles"), DefaultOn = false, NeedsAdmin = true,
                Description = Loc.T("SetupUpdateAndServicingLogsInWindows"), Rules = () => new[] { logs } });
            l.Add(Item("win.dxcache", g, Loc.T("DirectXShaderCache"), Loc.T("GraphicsShaderCachesClearOnlyToTroubleshoot"), false,
                Contents(P(Local, "D3DSCache")), Contents(P(Local, @"NVIDIA\DXCache")), Contents(P(Local, @"NVIDIA\GLCache")),
                Contents(P(Local, @"AMD\DxCache")), Contents(P(Local, @"AMD\DxcCache")), Contents(P(Local, @"AMD\GLCache")),
                Contents(P(Local, @"Intel\ShaderCache"))));
            l.Add(new CleanerItem { Id = "win.delivery", Group = g, Name = Loc.T("DeliveryOptimizationFiles"), Kind = CleanKind.DeliveryOptimization,
                DefaultOn = true, NeedsAdmin = true, Description = Loc.T("UpdateFilesCachedForSharingWithOther") });
            l.Add(new CleanerItem { Id = "win.wucache", Group = g, Name = Loc.T("WindowsUpdateDownloadCache"), Kind = CleanKind.WindowsUpdateCache,
                NeedsAdmin = true, Description = Loc.T("AlreadyDownloadedUpdatePackagesBrieflyStopsThe") });
            var prefetch = Files(P(Win, "Prefetch"), "*.pf");
            prefetch.MinAgeDays = 30;
            l.Add(new CleanerItem { Id = "win.prefetch", Group = g, Name = Loc.T("OldPrefetchData"), NeedsAdmin = true,
                Description = Loc.T("PrefetchFilesForAppsNotUsedIn"), Rules = () => new[] { prefetch } });
            l.Add(new CleanerItem { Id = "win.recent", Group = g, Name = Loc.T("RecentDocumentsList"), IsPrivacy = true,
                Description = Loc.T("ShortcutsInTheRecentItemsListYour"),
                Rules = () => new[] { Files(P(Roaming, @"Microsoft\Windows\Recent"), "*.lnk") } });
            l.Add(new CleanerItem { Id = "win.dns", Group = g, Name = Loc.T("DNSCache"), Kind = CleanKind.DnsCache, DefaultOn = false,
                Description = Loc.T("FlushesCachedDNSLookupsForNetworkTroubleshooting") });
            l.Add(new CleanerItem { Id = "win.clipboard", Group = g, Name = Loc.T("Clipboard"), Kind = CleanKind.Clipboard, IsPrivacy = true,
                Description = Loc.T("ClearsTheCurrentClipboardContents") });
        }

        static IEnumerable<string> ChromiumProfiles(string userData)
        {
            if (!Directory.Exists(userData)) return Enumerable.Empty<string>();
            if (File.Exists(P(userData, "Preferences"))) return new[] { userData }; // Opera keeps a single profile in the root
            try { return Directory.GetDirectories(userData).Where(d => File.Exists(P(d, "Preferences"))).ToList(); }
            catch { return Enumerable.Empty<string>(); }
        }

        static void AddChromium(List<CleanerItem> l, string browser, string id, string userData, string localRoot, params string[] procs)
        {
            if (!Directory.Exists(userData)) return;
            IEnumerable<FileRule> Cache()
            {
                var roots = ChromiumProfiles(userData).ToList();
                if (localRoot != null) roots.Add(localRoot);
                foreach (var p in roots)
                    foreach (var sub in new[] { "Cache", "Code Cache" })
                        yield return Contents(P(p, sub));
            }
            IEnumerable<FileRule> GraphicsCache()
            {
                var roots = ChromiumProfiles(userData).ToList();
                if (localRoot != null) roots.Add(localRoot);
                foreach (var p in roots)
                    foreach (var sub in new[] { "GPUCache", "DawnGraphiteCache", "DawnWebGPUCache", "ShaderCache" })
                        yield return Contents(P(p, sub));
                foreach (var sub in new[] { "ShaderCache", "GrShaderCache", "GraphiteDawnCache" })
                    yield return Contents(P(userData, sub));
            }
            CleanerItem Make(string suffix, string name, string desc, bool on, bool privacy, Func<IEnumerable<FileRule>> rules) =>
                new CleanerItem { Id = $"{id}.{suffix}", Group = browser, Name = name, Description = desc, DefaultOn = on,
                    IsPrivacy = privacy, AppName = browser, Processes = procs, Rules = rules };

            l.Add(Make("cache", Loc.T("InternetCache"), Loc.F("CachedPagesImagesAndScriptsStaysSigned", browser), true, false, Cache));
            l.Add(Make("shadercache", Loc.T("GraphicsAndShaderCache"), Loc.T("ForGraphicsTroubleshootingRebuildingThisCacheCan"), false, false, GraphicsCache));
            l.Add(Make("history", Loc.T("History"), Loc.T("BrowsingHistoryTypedAddressesAndTopSites"), false, true,
                () => ChromiumProfiles(userData).Select(p => Files(p, "History", "History-journal", "Visited Links", "Top Sites",
                    "Top Sites-journal", "Shortcuts", "Shortcuts-journal", "Network Action Predictor", "Network Action Predictor-journal"))));
            l.Add(Make("cookies", Loc.T("Cookies"), Loc.T("WebsiteCookiesThisSignsYouOutOf"), false, true,
                () => ChromiumProfiles(userData).SelectMany(p => new[]
                    { Files(P(p, "Network"), "Cookies", "Cookies-journal"), Files(p, "Cookies", "Cookies-journal") })));
            l.Add(Make("session", Loc.T("SessionOpenTabs"), Loc.T("SavedTabsUsedToRestoreYourLast"), false, true,
                () => ChromiumProfiles(userData).SelectMany(p => new[]
                    { Contents(P(p, "Sessions")), Files(p, "Current Session", "Current Tabs", "Last Session", "Last Tabs") })));
        }

        static void AddFirefox(List<CleanerItem> l)
        {
            var roaming = P(Roaming, @"Mozilla\Firefox\Profiles");
            var local = P(Local, @"Mozilla\Firefox\Profiles");
            if (!Directory.Exists(roaming) && !Directory.Exists(local)) return;
            IEnumerable<string> Dirs(string root)
            {
                try { return Directory.Exists(root) ? Directory.GetDirectories(root) : new string[0]; }
                catch { return new string[0]; }
            }
            const string g = "Mozilla Firefox";
            var procs = new[] { "firefox" };
            l.Add(new CleanerItem { Id = "firefox.cache", Group = g, Name = Loc.T("InternetCache"), DefaultOn = true, AppName = g, Processes = procs,
                Description = Loc.T("CachedPagesImagesAndScriptsFirefoxStays"),
                Rules = () => Dirs(local).SelectMany(d => new[] { "cache2", "startupCache", "thumbnails", "jumpListCache", "OfflineCache" }
                    .Select(s => Contents(P(d, s)))) });
            l.Add(new CleanerItem { Id = "firefox.cookies", Group = g, Name = Loc.T("Cookies"), IsPrivacy = true, AppName = g, Processes = procs,
                Description = Loc.T("WebsiteCookiesThisSignsYouOutOf"),
                Rules = () => Dirs(roaming).Select(d => Files(d, "cookies.sqlite", "cookies.sqlite-wal", "cookies.sqlite-shm")) });
            l.Add(new CleanerItem { Id = "firefox.session", Group = g, Name = Loc.T("SessionOpenTabs"), IsPrivacy = true, AppName = g, Processes = procs,
                Description = Loc.T("SavedTabsUsedToRestoreYourLast"),
                Rules = () => Dirs(roaming).SelectMany(d => new[] { Contents(P(d, "sessionstore-backups")), Files(d, "sessionstore.jsonlz4") }) });
        }

        static void AddApps(List<CleanerItem> l)
        {
            string g = AppsGroup;
            CleanerItem App(string id, string name, string desc, string[] procs, Func<IEnumerable<FileRule>> rules) =>
                new CleanerItem { Id = id, Group = g, Name = name, Description = desc, AppName = name, Processes = procs, Rules = rules };

            var teamsNew = P(Local, @"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView");
            l.Add(App("app.teams", "Microsoft Teams", Loc.T("TeamsWebCacheYouStaySignedIn"), new[] { "ms-teams", "Teams" }, () =>
            {
                var rules = new List<FileRule>();
                try
                {
                    if (Directory.Exists(teamsNew))
                        foreach (var d in Directory.GetDirectories(teamsNew))
                            rules.AddRange(new[] { "Cache", "Code Cache", "GPUCache" }.Select(s => Contents(P(d, s))));
                }
                catch { }
                rules.AddRange(new[] { "Cache", "Code Cache", "GPUCache", "tmp" }.Select(s => Contents(P(Roaming, @"Microsoft\Teams", s))));
                return rules;
            }));
            l.Add(App("app.vscode", "Visual Studio Code", Loc.T("EditorCachesCachedExtensionPackagesAndLogs"), new[] { "Code" },
                () => new[] { "Cache", "CachedData", "Code Cache", "GPUCache", "CachedExtensionVSIXs", "logs" }.Select(s => Contents(P(Roaming, "Code", s)))));
            l.Add(App("app.discord", "Discord", Loc.T("DiscordMediaCache"), new[] { "Discord" },
                () => new[] { "Cache", "Code Cache", "GPUCache" }.Select(s => Contents(P(Roaming, "discord", s)))));
            l.Add(App("app.slack", "Slack", Loc.T("SlackMediaCache"), new[] { "slack" },
                () => new[] { "Cache", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" }.Select(s => Contents(P(Roaming, "Slack", s)))));
            l.Add(App("app.spotify", "Spotify", Loc.T("CachedSongsAndArtworkReDownloadedWhen"), new[] { "Spotify" },
                () => new[] { Contents(P(Local, @"Spotify\Data")), Contents(P(Local, @"Spotify\Browser\Cache")) }));
        }

        static void AddDeveloper(List<CleanerItem> l)
        {
            string g = DeveloperGroup;
            CleanerItem Dev(string id, string name, string desc, params FileRule[] rules) =>
                Item(id, g, name, desc + Loc.T("ReDownloadedAutomaticallyWhenNeeded"), false, rules);
            l.Add(Dev("dev.npm", Loc.T("NpmCache"), Loc.T("DownloadedNpmPackages"), Contents(P(Local, "npm-cache"))));
            l.Add(Dev("dev.yarn", Loc.T("YarnCache"), Loc.T("DownloadedYarnPackages"), Contents(P(Local, @"Yarn\Cache"))));
            l.Add(Dev("dev.pip", Loc.T("PipCache"), Loc.T("DownloadedPythonPackages"), Contents(P(Local, @"pip\Cache"))));
            l.Add(Dev("dev.nuget", Loc.T("NuGetHTTPCache"), Loc.T("CachedNuGetFeedResponsesInstalledPackagesAre"),
                Contents(P(Local, @"NuGet\v3-cache")), Contents(P(Local, @"NuGet\plugins-cache"))));
            l.Add(Dev("dev.go", Loc.T("GoBuildCache"), Loc.T("CompiledGoBuildOutputs"), Contents(P(Local, "go-build"))));
        }
    }
}
