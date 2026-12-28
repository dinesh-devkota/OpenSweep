using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    public enum Health { Unknown, Info, Good, Warn, Bad }

    public sealed class HealthCard : ObservableObject
    {
        public static string BrushKey(Health h) =>
            h == Health.Good ? "AccentDark" : h == Health.Warn ? "Warn" : h == Health.Bad ? "Danger" : "TextSub";

        public static string SoftKey(Health h) =>
            h == Health.Good ? "AccentSoft" : h == Health.Warn ? "WarnSoft" : h == Health.Bad ? "DangerSoft" : "NeutralSoft";

        public static Brush BrushFor(Health h) => (Brush)Application.Current.FindResource(BrushKey(h));
        public static Brush SoftFor(Health h) => (Brush)Application.Current.FindResource(SoftKey(h));

        public void RefreshBrushes() { Raise(nameof(Brush)); Raise(nameof(SoftBrush)); }

        public string Glyph { get; set; }
        public string Title { get; set; }
        public string Page { get; set; }
        public string LinkText { get; set; }

        string _value = Loc.T("NotScanned"), _detail = Loc.T("ClickScanPC");
        Health _state;
        public string Value { get => _value; set => Set(ref _value, value); }
        public string Detail { get => _detail; set => Set(ref _detail, value); }
        public Health State
        {
            get => _state;
            set { if (Set(ref _state, value)) { Raise(nameof(Brush)); Raise(nameof(SoftBrush)); } }
        }
        public Brush Brush => BrushFor(State);
        public Brush SoftBrush => SoftFor(State);

        public void Update(string value, string detail, Health state)
        {
            Value = value;
            Detail = detail;
            State = state;
        }
    }

    public partial class HealthCheckPage : UserControl, IPage
    {
        readonly HealthCard _junk = new HealthCard { Glyph = "\uEA99", Title = Loc.T("CleanupPreview"), Page = "cleaner", LinkText = Loc.T("ReviewCleanup") };
        readonly HealthCard _startup = new HealthCard { Glyph = "\uE7E8", Title = Loc.T("StartupPrograms"), Page = "startup", LinkText = Loc.T("ManageStartup") };
        readonly HealthCard _apps = new HealthCard { Glyph = "\uE896", Title = Loc.T("AppUpdates"), Page = "updater", LinkText = Loc.T("OpenSoftwareUpdater") };
        readonly HealthCard _windows = new HealthCard { Glyph = "\uE895", Title = Loc.T("WindowsUpdate"), Page = "winupdate", LinkText = Loc.T("OpenWindowsUpdate") };
        readonly HealthCard _disk = new HealthCard { Glyph = "\uEDA2", Title = Loc.T("DiskSpace"), Page = "disk", LinkText = Loc.T("OpenDiskAnalyzer") };

        CancellationTokenSource _cts;
        bool _running, _scanned, _appsChecking, _winChecking, _appsTried, _winTried;
        List<CleanerItem> _junkItems = new List<CleanerItem>();

        HealthCard[] Cards => new[] { _junk, _startup, _apps, _windows, _disk };

        public HealthCheckPage()
        {
            InitializeComponent();
            Loaded += (s, e) => { RefreshBrushes(); ThemeManager.Changed += RefreshBrushes; };
            Unloaded += (s, e) => ThemeManager.Changed -= RefreshBrushes;
            CardsList.ItemsSource = Cards;
            ShowIntro();
            RefreshDisk();
        }

        public void OnNavigatedTo()
        {
            if (_running) return;
            RefreshDisk();
            RefreshUpdates();
            if (_scanned) ShowSummary();
        }

        void RefreshBrushes()
        {
            foreach (var card in Cards) card.RefreshBrushes();
        }

        void ShowIntro() => SetHeader(Health.Info, "\uE95E", Loc.T("ReviewRoutineMaintenance"),
            Loc.T("ScanYourSavedCleanupSelectionStartupEntries"));

        void SetHeader(Health state, string glyph, string title, string text)
        {
            StateGlyph.Text = glyph;
            StateGlyph.SetResourceReference(TextBlock.ForegroundProperty, state == Health.Unknown ? "AccentDark" : HealthCard.BrushKey(state));
            StateBadge.SetResourceReference(Border.BackgroundProperty, state == Health.Unknown ? "AccentSoft" : HealthCard.SoftKey(state));
            StateTitle.Text = title;
            StateText.Text = text;
        }

        void SetRunning(bool running)
        {
            _running = running;
            ScanButton.IsEnabled = !running;
            ReviewCleanupButton.IsEnabled = !running;
            ScanProgress.Visibility = CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.IsEnabled = true;
            if (!running)
            {
                CurrentText.Text = "";
                ScanProgress.IsIndeterminate = false;
            }
        }

        // ---- Scan ----

        async void Scan_Click(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _scanned = false;
            SetRunning(true);
            ScanProgress.Value = 0;
            SetHeader(Health.Info, "\uE95E", Loc.T("ReadingMaintenanceInformation"),
                Loc.T("PreviewingYourSavedCleanupSelectionWithoutDeleting"));

            bool cancelled = false;
            string error = null;
            using (Ui.Busy())
            {
                try
                {
                    AppState.Instance.SaveChecked();
                    StartUpdateChecks();
                    await ScanJunkAsync(token);
                    token.ThrowIfCancellationRequested();
                    CurrentText.Text = Loc.T("ReadingStartupEntries");
                    await ScanStartupAsync(token);
                    token.ThrowIfCancellationRequested();
                    RefreshDisk();
                    _scanned = true;
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (Exception ex)
                {
                    Log.Write("Maintenance scan failed: " + ex);
                    error = ex.Message;
                }
                finally
                {
                    SetRunning(false);
                    _cts.Dispose();
                    _cts = null;
                }
            }
            if (cancelled)
                SetHeader(Health.Unknown, "\uE95E", Loc.T("LocalScanCancelled"),
                    Loc.T("CompletedResultsRemainBelowUpdateChecksMay"));
            else if (error != null)
                SetHeader(Health.Unknown, "\uE95E", Loc.T("SomeInformationCouldNotBeRead"), error + Loc.T("CompletedResultsRemainBelow"));
            else ShowSummary();
        }

        async Task ScanJunkAsync(CancellationToken token)
        {
            _junkItems = AppState.Instance.CheckedItems;
            if (_junkItems.Count == 0)
            {
                _junk.Update(Loc.T("NothingSelected"), Loc.T("TickItemsOnTheCustomCleanPage"), Health.Unknown);
                return;
            }
            _junk.Update(Loc.T("Analyzing"), "", Health.Unknown);
            int done = 0, total = _junkItems.Count;
            var progress = new Progress<(CleanerItem Item, bool Done)>(p =>
            {
                if (_cts == null || _cts.Token != token || token.IsCancellationRequested) return;
                if (!p.Done) { CurrentText.Text = Loc.T("Analyzing2") + p.Item.Group + " – " + p.Item.Name; return; }
                done++;
                ScanProgress.Value = done * 85.0 / total;
            });
            try
            {
                await CleanRunner.AnalyzeAsync(_junkItems, progress, token);
                RefreshJunk();
            }
            catch (OperationCanceledException)
            {
                _junk.Update(Loc.T("Cancelled"), Loc.T("ScanAgainToFinishCheckingTheSelected"), Health.Unknown);
                throw;
            }
            catch
            {
                _junk.Update(Loc.T("CouldnTAnalyze"), Loc.T("ScanAgainOrOpenCustomCleanFor"), Health.Unknown);
                throw;
            }
        }

        void RefreshJunk()
        {
            var completed = _junkItems.Where(i => i.HasResult).ToList();
            var found = completed.Where(i => i.Bytes > 0).ToList();
            long bytes = found.Sum(i => i.Bytes), files = found.Sum(i => i.Files);
            bool incomplete = completed.Count != _junkItems.Count || completed.Any(i => i.HasWarning);
            _junk.Update(Fmt.Bytes(bytes),
                (bytes == 0 ? Loc.T("NoRemovableFilesFoundInTheScanned")
                    : Loc.F("InReviewBeforeRemovingAnything", Fmt.Count(files, "file"), Fmt.Count(found.Count, "selected category"))) +
                (incomplete ? Loc.T("SomeCategoriesCouldNotBeChecked") : Loc.T("CachedFilesAloneDoNotMeanYour")),
                incomplete ? Health.Unknown : Health.Info);
        }

        async Task ScanStartupAsync(CancellationToken token)
        {
            _startup.Update(Loc.T("Reading"), "", Health.Unknown);
            try
            {
                var result = await Task.Run(() => StartupManager.LoadDetailed());
                token.ThrowIfCancellationRequested();
                int enabled = result.Entries.Count(x => x.State == StartupState.Enabled);
                int unknown = result.Entries.Count(x => x.State == StartupState.Unknown);
                string detail = Loc.F("ListedReviewAppsYouDoNotNeed", Fmt.Count(result.Entries.Count, "entry"));
                if (unknown > 0) detail += Loc.F("WithUnknownEnabledState", Fmt.Count(unknown, "entry"));
                if (!result.IsComplete) detail += Loc.T("SomeStartupLocationsCouldNotBeRead");
                _startup.Update(Loc.F("Enabled2", enabled), detail, result.IsComplete && unknown == 0 ? Health.Info : Health.Unknown);
                ScanProgress.Value = 100;
            }
            catch (OperationCanceledException)
            {
                _startup.Update(Loc.T("Cancelled"), Loc.T("ScanAgainToReadStartupEntries"), Health.Unknown);
                throw;
            }
            catch
            {
                _startup.Update(Loc.T("Unavailable"), Loc.T("OpenStartupForDetails"), Health.Unknown);
                throw;
            }
        }

        void RefreshDisk()
        {
            try
            {
                var d = SystemInfo.SystemDrive;
                long free = d.AvailableFreeSpace, total = d.TotalSize;
                if (total <= 0 || free < 0 || free > total)
                {
                    _disk.Update(Loc.T("Unknown"), Loc.T("WindowsDidNotReportAUsableCapacity"), Health.Unknown);
                    return;
                }
                double pct = free * 100.0 / total;
                _disk.Update(Fmt.Bytes(free) + Loc.T("Free"), Loc.F("OfOnDriveFree", Fmt.Bytes(total), d.Name.TrimEnd('\\'), pct),
                    free < 1024L * 1024 * 1024 && pct < 10 ? Health.Bad : pct < 10 ? Health.Warn : Health.Info);
            }
            catch (Exception ex) { _disk.Update(Loc.T("Unknown"), ex.Message, Health.Unknown); }
        }

        // ---- Update checks (run alongside the scan; Windows Update can take minutes) ----

        void StartUpdateChecks()
        {
            if (Ui.ExternalInstallerUnconfirmed) return;
            var main = MainWindow.Instance;
            if (main == null) return;
            if (!_appsChecking) _ = RunCheckAsync(main.GetPage<SoftwareUpdaterPage>("updater").CheckAsync, true);
            if (!_winChecking) _ = RunCheckAsync(main.GetPage<WindowsUpdatePage>("winupdate").CheckAsync, false);
        }

        async Task RunCheckAsync(Func<Task> check, bool apps)
        {
            if (apps) { _appsChecking = true; _appsTried = true; }
            else { _winChecking = true; _winTried = true; }
            RefreshUpdates();
            try { await check(); }
            catch (Exception ex)
            {
                if (apps) AppState.Instance.AppUpdatesChecked = false;
                else AppState.Instance.WinUpdatesChecked = false;
                Log.Write("Maintenance update check: " + ex.Message);
            }
            finally
            {
                if (apps) _appsChecking = false; else _winChecking = false;
                RefreshUpdates();
                if (_scanned && !_running) ShowSummary();
            }
        }

        void RefreshUpdates()
        {
            var st = AppState.Instance;
            if (st.AppUpdates.Any(a => a.Outcome == UpdateOutcome.Running))
                _apps.Update("Updating…", "An app installer is running; review progress in Software Updater", Health.Unknown);
            else if (Ui.ExternalInstallerUnconfirmed)
                _apps.Update("Completion unconfirmed", "Review the installer status on an update page before starting another installation", Health.Unknown);
            else if (st.AppUpdates.Any(a => a.RestartRequired) || MainWindow.Instance?.GetPage<SoftwareUpdaterPage>("updater").RestartRequired == true)
                _apps.Update("Restart required", "An app installer reported that Windows must restart; review Software Updater", Health.Warn);
            else if (!Winget.IsAvailable)
                _apps.Update(Loc.T("Unavailable"), Loc.T("InstallAppInstallerFromTheMicrosoftStore"), Health.Unknown);
            else if (_appsChecking)
                _apps.Update(Loc.T("Checking"), Loc.T("AskingWindowsPackageManagerForNewerVersions"), Health.Unknown);
            else if (!st.AppUpdatesChecked)
                _apps.Update(_appsTried ? Loc.T("CouldnTCheck") : Loc.T("NotChecked"),
                    _appsTried ? Loc.T("OpenSoftwareUpdaterForDetails") : Loc.T("ClickScanPC"), Health.Unknown);
            else
            {
                int n = st.AppUpdates.Count(a => a.Outcome != UpdateOutcome.Succeeded);
                _apps.Update(n == 0 ? Loc.T("NoListedUpdates") : Fmt.Count(n, "update") + Loc.T("Listed"),
                    n == 0 ? Loc.T("TheLastWindowsPackageManagerCheckListed") : Loc.T("LastCheckResultsChooseWhatToUpdate"),
                    n == 0 ? Health.Good : Health.Info);
            }

            if (st.WinUpdates.Any(u => u.Outcome == UpdateOutcome.Running))
                _windows.Update("Updating…", "Windows Update is running; review its progress before restarting", Health.Unknown);
            else if (Ui.ExternalInstallerUnconfirmed)
                _windows.Update("Completion unconfirmed", "Confirm the previous installer has finished before starting another installation", Health.Unknown);
            else if (st.WinUpdates.Any(u => u.RestartRequired) || MainWindow.Instance?.GetPage<WindowsUpdatePage>("winupdate").RestartRequired == true)
                _windows.Update("Restart required", "Windows reported a required restart; review the Windows Update page", Health.Warn);
            else if (_winChecking)
                _windows.Update(Loc.T("Checking"), Loc.T("WindowsUpdateIsSearchingThisCanTake"), Health.Unknown);
            else if (!st.WinUpdatesChecked)
                _windows.Update(_winTried ? Loc.T("CouldnTCheck") : Loc.T("NotChecked"),
                    _winTried ? Loc.T("OpenWindowsUpdateForDetails") : Loc.T("ClickScanPC"), Health.Unknown);
            else
            {
                var pending = st.WinUpdates.Where(u => u.Outcome != UpdateOutcome.Succeeded).ToList();
                int important = pending.Count(u => !u.IsOptional), optional = pending.Count - important;
                _windows.Update(important == 0 ? Loc.T("NoImportantUpdatesListed") : Fmt.Count(important, "update") + Loc.T("Listed"),
                    (important == 0 ? Loc.T("TheLastCheckListedNoImportantUpdates") : Loc.T("LastCheckResultsReviewThemOnThe")) +
                    (optional > 0 ? Loc.F("Optional", optional) : ""),
                    important == 0 ? Health.Good : Health.Info);
            }
        }

        void ShowSummary()
        {
            int incomplete = Cards.Count(c => c.State == Health.Unknown);
            bool pending = _appsChecking || _winChecking;
            if (_disk.State == Health.Warn || _disk.State == Health.Bad)
                SetHeader(_disk.State, "\uEDA2", Loc.T("SystemDriveSpaceIsRunningLow"),
                    Loc.T("ReviewTheDiskSpaceCardAndCleanup") +
                    (pending ? Loc.T("UpdateChecksAreStillRunning") : incomplete > 0 ? Loc.T("SomeChecksCouldNotBeCompletedSee") : Loc.T("AvailableUpdatesAreListedSeparately")));
            else if (pending)
                SetHeader(Health.Info, "\uE95E", Loc.T("LocalScanCompleteUpdatesAreStillChecking"),
                    Loc.T("ReviewTheAvailableCleanupAndStartupInformation"));
            else if (incomplete > 0)
                SetHeader(Health.Unknown, "\uE95E", Loc.T("ReviewTheAvailableResults"),
                    Loc.T("SomeChecksWereUnavailableOrNotSelected"));
            else
                SetHeader(Health.Info, "\uE95E", Loc.T("MaintenanceInformationIsReady"),
                    Loc.T("ReviewYourCleanupSelectionAvailableUpdatesStartup"));
        }

        async void ReviewCleanup_Click(object sender, RoutedEventArgs e) => await ReviewCleanupAsync();

        async Task ReviewCleanupAsync()
        {
            if (_running || MainWindow.Instance == null) return;
            var main = MainWindow.Instance;
            main.Navigate("cleaner");
            // Custom Clean owns its results grid. Refresh that read-only preview so the
            // handoff never shows an empty table or offers deletion based on stale totals.
            await main.GetPage<CleanerPage>("cleaner").AnalyzeSelectionAsync();
        }

        void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelButton.IsEnabled = false;
            CurrentText.Text = Loc.T("StoppingLocalScan");
        }

        async void CardLink_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.Tag is string page)) return;
            if (page == "cleaner") await ReviewCleanupAsync();
            else Ui.Go(page);
        }
    }
}
