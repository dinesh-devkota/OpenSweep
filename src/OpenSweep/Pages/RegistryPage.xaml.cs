using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    public partial class RegistryPage : UserControl, IPage
    {
        CancellationTokenSource _cts;

        public RegistryPage()
        {
            InitializeComponent();
            IssuesGrid.ItemsSource = AppState.Instance.RegistryIssues;
            AdminNote.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
            UpdateState();
        }

        public void OnNavigatedTo() => UpdateState();

        void UpdateState()
        {
            var list = AppState.Instance.RegistryIssues;
            if (!AppState.Instance.RegistryScanned)
            {
                StateTitle.Text = Loc.T("NotScannedYet");
                StateText.Text = Loc.T("ClickScanForIssuesToCheckThe");
            }
            else if (list.Count == 0)
            {
                StateTitle.Text = Loc.T("NoIssuesFound");
                StateText.Text = Loc.T("YourRegistryHasNoLeftoversThatOpenSweep");
            }
            else
            {
                StateTitle.Text = Loc.F("Found", Fmt.Count(list.Count, "issue"));
                var locked = Elevation.IsAdmin ? 0 : list.Count(i => i.NeedsAdmin);
                StateText.Text = Loc.T("ReviewTheListUntickAnythingYouWant") +
                    (locked > 0 ? Loc.F("NeedAdministratorRights", Fmt.Count(locked, "issue")) : "");
            }
        }

        void SetRunning(bool running)
        {
            ScanButton.IsEnabled = FixButton.IsEnabled = !running;
            Progress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.Visibility = running && _cts != null ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.IsEnabled = true;
            if (!running) CurrentText.Text = "";
        }

        async void Scan_Click(object sender, RoutedEventArgs e)
        {
            _cts = new CancellationTokenSource();
            SetRunning(true);
            StateTitle.Text = Loc.T("ScanningTheRegistry");
            StateText.Text = "";
            var progress = new Progress<string>(s => CurrentText.Text = s);
            using (Ui.Busy())
            {
                try
                {
                    var token = _cts.Token;
                    var issues = await Task.Run(() => RegistryScanner.Scan(progress, token));
                    AppState.Instance.RegistryIssues.ReplaceWith(issues);
                    AppState.Instance.RegistryScanned = true;
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Log.Write("Registry scan failed: " + ex);
                    Ui.Error(Loc.F("TheRegistryScanFailed", ex.Message));
                }
            }
            _cts.Dispose();
            _cts = null;
            SetRunning(false);
            UpdateState();
        }

        void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelButton.IsEnabled = false;
        }

        async void Fix_Click(object sender, RoutedEventArgs e)
        {
            var selected = AppState.Instance.RegistryIssues.Where(i => i.IsChecked).ToList();
            if (selected.Count == 0) { Ui.Info(Loc.T("TickTheIssuesYouWantToFix")); return; }
            var blocked = selected.Where(i => i.NeedsAdmin && !Elevation.IsAdmin).ToList();
            var issues = selected.Except(blocked).ToList();
            if (issues.Count == 0)
            {
                Ui.Warn(Loc.T("TheSelectedIssuesAreMachineWideHKLM"));
                return;
            }
            var msg = Loc.F("FixEveryAffectedKeyIsBackedUp", Fmt.Count(issues.Count, "issue"));
            if (blocked.Count > 0) msg += Loc.F("NeedAdministratorRightsAndWillBeSkipped", Fmt.Count(blocked.Count, "issue"));
            if (!Ui.Confirm(msg, Loc.T("FixRegistryIssues"))) return;

            SetRunning(true);
            StateTitle.Text = Loc.T("Fixing2");
            var progress = new Progress<string>(s => CurrentText.Text = s);
            using (Ui.Busy())
            {
                try
                {
                    var (fixedCount, backup) = await FixIssuesAsync(issues, progress);
                    SetRunning(false);
                    UpdateState();
                    var failed = issues.Count - fixedCount;
                    Ui.Info(Loc.F("Fixed2", Fmt.Count(fixedCount, "issue")) +
                            (failed > 0 ? Loc.F("CouldNotBeFixedSeeStatus", failed) : "") +
                            Loc.F("BackupSavedTo", backup), Loc.T("Registry"));
                }
                catch (Exception ex)
                {
                    Log.Write("Registry fix failed: " + ex);
                    Ui.Error(Loc.F("FixingFailed", ex.Message));
                }
            }
            SetRunning(false);
            UpdateState();
        }

        /// <summary>Optional restore point, backup, fix; then removes fixed issues from the shared list.</summary>
        public static async Task<(int Fixed, string Backup)> FixIssuesAsync(List<RegistryIssue> issues, IProgress<string> progress)
        {
            if (AppSettings.Current.RestorePointBeforeRegistryFix && Elevation.IsAdmin)
            {
                progress?.Report(Loc.T("CreatingASystemRestorePoint"));
                var error = await Task.Run(() => SystemRestore.Create(Loc.T("OpenSweepRegistryFix")));
                if (error != null) Log.Write("Restore point not created: " + error);
            }
            var backup = await Task.Run(() => RegistryFixer.Fix(issues, progress));
            var done = issues.Where(i => i.IsFixed).ToList();
            foreach (var i in done) AppState.Instance.RegistryIssues.Remove(i);
            return (done.Count, backup);
        }

        void All_Click(object sender, RoutedEventArgs e)
        {
            foreach (var i in AppState.Instance.RegistryIssues) i.IsChecked = true;
        }

        void None_Click(object sender, RoutedEventArgs e)
        {
            foreach (var i in AppState.Instance.RegistryIssues) i.IsChecked = false;
        }

        void OpenKey_Click(object sender, RoutedEventArgs e)
        {
            if (!Ui.IsRowOrButton(IssuesGrid, e)) return;
            if (!(IssuesGrid.SelectedItem is RegistryIssue issue)) { Ui.Info(Loc.T("SelectAnIssueInTheListFirst")); return; }
            var full = (issue.Hive == "HKLM" ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER") + "\\" + issue.KeyPath;
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                    k?.SetValue("LastKey", "Computer\\" + full);
            }
            catch (Exception ex) { Log.Write("Regedit LastKey: " + ex.Message); }
            ShellOps.Open(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe"));
        }

        void Restore_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = Loc.T("RestoreARegistryBackup"),
                Filter = Loc.T("RegistryBackupsRegReg"),
                InitialDirectory = AppPaths.BackupDir
            };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            if (!Ui.Confirm(Loc.F("ImportIntoTheRegistryThisPutsBack", Path.GetFileName(dlg.FileName)), Loc.T("RestoreBackup")))
                return;
            try
            {
                RegistryBackup.Import(dlg.FileName);
                Log.Write("Registry backup import started: " + dlg.FileName);
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { } // UAC prompt cancelled
            catch (Exception ex) { Ui.Error(Loc.F("CouldNotImportTheBackup", ex.Message)); }
        }
    }
}
