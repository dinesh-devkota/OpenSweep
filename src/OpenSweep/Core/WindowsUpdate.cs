using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace OpenSweep.Core
{
    public sealed class WinUpdate : ObservableObject
    {
        public string Title { get; set; }
        public string Kb { get; set; }
        public string Category { get; set; }
        public long Size { get; set; }
        public string SizeText => Size > 0 ? Fmt.Bytes(Size) : "";
        public bool IsDriver { get; set; }
        public bool IsOptional { get; set; }
        internal object Com { get; set; }

        bool _checked = true;
        public bool IsChecked { get => _checked; set => Set(ref _checked, value); }

        public bool IsInstalled { get; internal set; }
        string _status = "";
        public string Status { get => _status; set => Set(ref _status, value); }
    }

    /// <summary>Uses the built-in Windows Update Agent COM API (the same engine Settings › Windows Update uses).</summary>
    public static class WindowsUpdateService
    {
        static object _session;

        static dynamic Session()
        {
            if (_session == null)
            {
                dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true));
                s.ClientApplicationID = "OpenSweep";
                _session = s;
            }
            return _session;
        }

        public static Task<List<WinUpdate>> SearchAsync(bool microsoftUpdateOnline, CancellationToken ct) => Task.Run(() =>
        {
            dynamic searcher = Session().CreateUpdateSearcher();
            if (microsoftUpdateOnline) searcher.ServerSelection = 2; // ssWindowsUpdate: skip WSUS / policy server
            dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0");
            ct.ThrowIfCancellationRequested();
            // A partial or failed search must not become a misleading "Windows is up to date" result.
            if ((int)result.ResultCode != 2)
                throw new InvalidOperationException(Loc.T("WindowsUpdateDidNotCompleteTheSearch"));
            var list = new List<WinUpdate>();
            foreach (dynamic u in result.Updates)
            {
                ct.ThrowIfCancellationRequested();
                var kbs = new List<string>();
                foreach (dynamic kb in u.KBArticleIDs) kbs.Add("KB" + (string)kb);
                string category = null;
                foreach (dynamic c in u.Categories)
                    if ((string)c.Type == "UpdateClassification") { category = (string)c.Name; break; }
                bool driver = (int)u.Type == 2;
                bool optional = (bool)u.BrowseOnly;
                list.Add(new WinUpdate
                {
                    Title = (string)u.Title,
                    Kb = string.Join(", ", kbs),
                    Category = driver ? Loc.T("Driver") : category ?? Loc.T("Update"),
                    Size = Convert.ToInt64(u.MaxDownloadSize),
                    IsDriver = driver,
                    IsOptional = optional,
                    IsChecked = !optional,
                    Com = u,
                });
            }
            return list;
        }, ct);

        /// <summary>Downloads and installs each update in turn. Returns true when a restart is required.</summary>
        public static Task<bool> InstallAsync(IList<WinUpdate> updates, CancellationToken ct) => Task.Run(() =>
        {
            bool reboot = false;
            foreach (var w in updates)
            {
                if (ct.IsCancellationRequested) { w.Status = Loc.T("Cancelled"); continue; }
                try
                {
                    dynamic u = w.Com;
                    if (!(bool)u.EulaAccepted) u.AcceptEula();
                    dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl", true));
                    coll.Add(u);
                    if (!(bool)u.IsDownloaded)
                    {
                        w.Status = Loc.T("Downloading");
                        dynamic downloader = Session().CreateUpdateDownloader();
                        downloader.Updates = coll;
                        dynamic dr = downloader.Download();
                        // Download() is synchronous: honor a request made while it was running
                        // before beginning any installation. Keep earlier reboot requirements.
                        if (ct.IsCancellationRequested) { w.Status = Loc.T("Cancelled"); continue; }
                        dynamic downloadResult = dr.GetUpdateResult(0);
                        if ((int)downloadResult.ResultCode != 2 || !(bool)u.IsDownloaded)
                        {
                            w.Status = Loc.F("DownloadFailed0x", (int)downloadResult.HResult);
                            Log.Write($"Windows Update '{w.Title}': {w.Status}");
                            continue;
                        }
                    }
                    w.Status = Loc.T("Installing");
                    dynamic installer = Session().CreateUpdateInstaller();
                    installer.Updates = coll;
                    if (ct.IsCancellationRequested) { w.Status = Loc.T("Cancelled"); continue; }
                    dynamic ir = installer.Install();
                    // The aggregate result can be SucceededWithErrors. Check this update's own result.
                    dynamic updateResult = ir.GetUpdateResult(0);
                    int rc = (int)updateResult.ResultCode;
                    bool needs = (bool)ir.RebootRequired;
                    reboot |= needs;
                    w.IsInstalled = rc == 2;
                    w.Status = w.IsInstalled ? (needs ? Loc.T("InstalledRestartRequired") : Loc.T("Installed"))
                        : Loc.F("Failed0x", (int)updateResult.HResult);
                }
                catch (COMException ex) { w.Status = Loc.F("Failed2", Describe(ex.HResult)); }
                catch (Exception ex) { w.Status = Loc.F("Failed2", ex.Message); }
                Log.Write($"Windows Update '{w.Title}': {w.Status}");
            }
            return reboot;
        }, ct);

        public static string Describe(int hr)
        {
            switch ((uint)hr)
            {
                case 0x80240044: return Loc.T("AdministratorRightsAreRequired");
                case 0x8024402C: case 0x80072EE7: case 0x80072EFD: return Loc.T("CannotReachTheUpdateServerCheckNetwork");
                case 0x80240016: return Loc.T("AnotherInstallationIsInProgress");
                case 0x8024001E: return Loc.T("TheWindowsUpdateServiceIsShuttingDown");
                case 0x80070422: return Loc.T("TheWindowsUpdateServiceIsDisabled");
                default: return Loc.F("Error0x", hr);
            }
        }

        public static bool RebootRequired
        {
            get
            {
                try
                {
                    dynamic si = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.SystemInfo", true));
                    return (bool)si.RebootRequired;
                }
                catch { return false; }
            }
        }

        public static void OpenSettings() => ShellOps.Open("ms-settings:windowsupdate");
    }
}
