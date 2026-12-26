using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    public partial class SoftwareUpdaterPage : UserControl, IPage
    {
        CancellationTokenSource _cts;
        bool _running, _autoChecked, _checkCancelled;
        string _checkError;
        Task _checkTask;

        public SoftwareUpdaterPage()
        {
            InitializeComponent();
            AppsGrid.ItemsSource = AppState.Instance.AppUpdates;
            SilentBox.IsChecked = AppSettings.Current.SilentAppUpdates;
            UnknownBox.IsChecked = AppSettings.Current.IncludeUnknownVersions;
            UpdateState();
        }

        public async void OnNavigatedTo()
        {
            SilentBox.IsChecked = AppSettings.Current.SilentAppUpdates;
            UnknownBox.IsChecked = AppSettings.Current.IncludeUnknownVersions;
            UpdateState();
            if (!_autoChecked && !_running && !AppState.Instance.AppUpdatesChecked && Winget.IsAvailable)
            {
                _autoChecked = true;
                await CheckAsync();
            }
        }

        static int Pending => AppState.Instance.AppUpdates.Count(a => !a.IsUpdated);

        void UpdateState()
        {
            WingetMissing.Visibility = Winget.IsAvailable ? Visibility.Collapsed : Visibility.Visible;
            if (_running) return;
            UpdateButton.IsEnabled = Winget.IsAvailable && AppState.Instance.AppUpdatesChecked && Pending > 0;
            if (!Winget.IsAvailable)
            {
                StateTitle.Text = Loc.T("WindowsPackageManagerIsMissing");
                StateText.Text = Loc.T("InstallAppInstallerFromTheMicrosoftStore2");
            }
            else if (!AppState.Instance.AppUpdatesChecked)
            {
                StateTitle.Text = _checkCancelled ? Loc.T("UpdateCheckCancelled") : _checkError != null ? Loc.T("CouldnTCheckForUpdates") : Loc.T("NotCheckedYet");
                StateText.Text = _checkCancelled ? Loc.T("NoResultsFromTheCancelledCheckCan")
                    : _checkError ?? Loc.T("ClickCheckForUpdates");
            }
            else if (Pending == 0)
            {
                StateTitle.Text = Loc.T("NoUpdatesListed");
                StateText.Text = Loc.T("TheLastWindowsPackageManagerCheckListed2");
            }
            else
            {
                StateTitle.Text = Fmt.Count(Pending, "update") + Loc.T("Available2");
                StateText.Text = Loc.T("UntickAnythingYouDonTWantTo");
            }
        }

        void SetRunning(bool running, bool indeterminate = true)
        {
            _running = running;
            CheckButton.IsEnabled = SilentBox.IsEnabled = UnknownBox.IsEnabled = !running;
            UpdateButton.IsEnabled = !running && Winget.IsAvailable && AppState.Instance.AppUpdatesChecked && Pending > 0;
            Progress.IsIndeterminate = indeterminate;
            Progress.Visibility = CancelButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.IsEnabled = true;
        }

        async void Check_Click(object sender, RoutedEventArgs e) => await CheckAsync();

        public Task CheckAsync()
        {
            if (_checkTask != null && !_checkTask.IsCompleted) return _checkTask;
            if (_running) return Task.CompletedTask;
            return _checkTask = CheckCoreAsync();
        }

        async Task CheckCoreAsync()
        {
            // A refresh invalidates the old candidate list immediately. Failed/cancelled
            // checks must not leave an earlier success eligible for installation.
            _autoChecked = true;
            _checkError = null;
            _checkCancelled = false;
            AppState.Instance.AppUpdatesChecked = false;
            AppState.Instance.AppUpdates.Clear();
            if (!Winget.IsAvailable) { UpdateState(); return; }
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            SetRunning(true);
            StateTitle.Text = Loc.T("CheckingForUpdates");
            StateText.Text = Loc.T("AskingWindowsPackageManagerWhichInstalledPrograms");
            using (Ui.Busy())
            {
                try
                {
                    var list = await Winget.ListAsync(AppSettings.Current.IncludeUnknownVersions, token);
                    token.ThrowIfCancellationRequested();
                    AppState.Instance.AppUpdates.ReplaceWith(list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase));
                    AppState.Instance.AppUpdatesChecked = true;
                }
                catch (OperationCanceledException) { _checkCancelled = true; }
                catch (Exception ex)
                {
                    Log.Write("winget check failed: " + ex);
                    _checkError = ex.Message;
                }
                finally
                {
                    _cts.Dispose();
                    _cts = null;
                    SetRunning(false);
                    UpdateState();
                }
            }
        }

        async void Update_Click(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            if (!AppState.Instance.AppUpdatesChecked)
            {
                Ui.Info(Loc.T("CompleteASuccessfulUpdateCheckBeforeChoosing"));
                return;
            }
            var apps = AppState.Instance.AppUpdates.Where(a => a.IsChecked && !a.IsUpdated).ToList();
            if (apps.Count == 0) { Ui.Info(Loc.T("TickTheProgramsYouWantToUpdate")); return; }
            if (!Ui.Confirm(Loc.F("UpdateSaveYourWorkFirstInstallersMay", Fmt.Count(apps.Count, "program")), Loc.T("UpdatePrograms")))
                return;

            _cts = new CancellationTokenSource();
            SetRunning(true, false);
            Progress.Value = 0;
            LogExpander.IsExpanded = true;
            IProgress<string> log = new Progress<string>(line =>
            {
                var t = line.Trim();
                if (t.Length < 3 || t.IndexOf('█') >= 0 || t.IndexOf('▒') >= 0) return;
                Ui.AppendLog(LogBox, t);
            });

            int ok = 0, done = 0;
            bool restart = false;
            using (Ui.Busy())
            {
                try
                {
                    foreach (var a in apps)
                    {
                        if (_cts.IsCancellationRequested) { a.Status = Loc.T("Cancelled"); continue; }
                        StateTitle.Text = Loc.F("UpdatingOf", done + 1, apps.Count, a.Name);
                        StateText.Text = $"{a.Version} → {a.Available}";
                        a.Status = Loc.T("Updating");
                        log.Report($"=== {a.Name} ({a.Id}) {a.Version} -> {a.Available}");
                        try
                        {
                            var (success, status) = await Winget.UpgradeAsync(a, AppSettings.Current.SilentAppUpdates, log.Report, _cts.Token);
                            a.Status = status;
                            if (success)
                            {
                                ok++;
                                if (a.RestartRequired) restart = true;
                            }
                        }
                        catch (OperationCanceledException) { a.Status = Loc.T("Cancelled"); }
                        catch (Exception ex) { a.Status = Loc.T("Failed") + ex.Message; }
                        done++;
                        Progress.Value = done * 100.0 / apps.Count;
                    }
                }
                finally
                {
                    _cts.Dispose();
                    _cts = null;
                    SetRunning(false);
                }
            }
            StateTitle.Text = Loc.F("UpdatedOf", ok, Fmt.Count(apps.Count, "program"));
            StateText.Text = restart ? Loc.T("RestartYourPCToFinishSomeOf")
                : ok < apps.Count ? Loc.T("SeeTheStatusColumnAndTheInstaller")
                : Loc.T("AllSelectedProgramsWereUpdated");
        }

        void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelButton.IsEnabled = false;
        }

        void All_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in AppState.Instance.AppUpdates) a.IsChecked = true;
        }

        void None_Click(object sender, RoutedEventArgs e)
        {
            foreach (var a in AppState.Instance.AppUpdates) a.IsChecked = false;
        }

        void Options_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.Current.SilentAppUpdates = SilentBox.IsChecked == true;
            AppSettings.Current.IncludeUnknownVersions = UnknownBox.IsChecked == true;
            AppSettings.Current.Save();
        }

        void GetWinget_Click(object sender, RoutedEventArgs e) => ShellOps.Open(Winget.StoreLink);
    }
}
