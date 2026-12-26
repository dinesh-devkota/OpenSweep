using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    public partial class WindowsUpdatePage : UserControl, IPage
    {
        CancellationTokenSource _cts;
        bool _running, _checkCancelled;
        string _checkError;
        Task _checkTask;

        public WindowsUpdatePage()
        {
            InitializeComponent();
            UpdatesGrid.ItemsSource = AppState.Instance.WinUpdates;
            OnlineBox.IsChecked = AppSettings.Current.WindowsUpdateOnline;
            AdminNote.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
            UpdateState();
        }

        public async void OnNavigatedTo()
        {
            OnlineBox.IsChecked = AppSettings.Current.WindowsUpdateOnline;
            UpdateState();
            var reboot = await Task.Run(() => WindowsUpdateService.RebootRequired);
            if (reboot) RebootBanner.Visibility = Visibility.Visible;
        }

        static int Pending => AppState.Instance.WinUpdates.Count(u => !u.IsInstalled);

        void UpdateState()
        {
            if (_running) return;
            InstallButton.IsEnabled = AppState.Instance.WinUpdatesChecked && Pending > 0;
            if (!AppState.Instance.WinUpdatesChecked)
            {
                StateTitle.Text = _checkCancelled ? Loc.T("UpdateCheckCancelled") : _checkError != null ? Loc.T("CouldnTCheckForUpdates") : Loc.T("NotCheckedYet");
                StateText.Text = _checkCancelled ? Loc.T("ResultsFromTheCancelledCheckWereDiscarded")
                    : _checkError ?? Loc.T("ClickCheckForUpdatesSearchingCanTake");
            }
            else if (Pending == 0)
            {
                StateTitle.Text = Loc.T("NoUpdatesListed");
                StateText.Text = Loc.T("TheLastSuccessfulWindowsUpdateCheckListed");
            }
            else
            {
                var optional = AppState.Instance.WinUpdates.Count(u => u.IsOptional);
                StateTitle.Text = Fmt.Count(Pending, "update") + Loc.T("Available2");
                StateText.Text = optional > 0
                    ? Loc.F("OfThemAreOptionalDriversOrPreviews", optional)
                    : Loc.T("ClickInstallSelectedToDownloadAndInstall");
            }
        }

        void SetRunning(bool running, bool cancellable = false)
        {
            _running = running;
            CheckButton.IsEnabled = OnlineBox.IsEnabled = !running;
            InstallButton.IsEnabled = !running && AppState.Instance.WinUpdatesChecked && Pending > 0;
            Progress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.Visibility = running && cancellable ? Visibility.Visible : Visibility.Collapsed;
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
            _checkError = null;
            _checkCancelled = false;
            AppState.Instance.WinUpdatesChecked = false;
            AppState.Instance.WinUpdates.Clear();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            SetRunning(true, cancellable: true);
            StateTitle.Text = Loc.T("CheckingForUpdates");
            StateText.Text = Loc.T("WindowsUpdateIsSearchingCancelDiscardsThe");
            using (Ui.Busy())
            {
                try
                {
                    var list = await WindowsUpdateService.SearchAsync(AppSettings.Current.WindowsUpdateOnline, token);
                    token.ThrowIfCancellationRequested();
                    AppState.Instance.WinUpdates.ReplaceWith(list.OrderBy(u => u.IsOptional).ThenBy(u => u.Title));
                    AppState.Instance.WinUpdatesChecked = true;
                }
                catch (OperationCanceledException) { _checkCancelled = true; }
                catch (COMException ex) { _checkError = Loc.T("WindowsUpdate2") + WindowsUpdateService.Describe(ex.HResult); }
                catch (Exception ex) { _checkError = ex.Message; }
                finally
                {
                    if (_checkError != null) Log.Write("Windows Update search failed: " + _checkError);
                    _cts.Dispose();
                    _cts = null;
                    SetRunning(false);
                    UpdateState();
                }
            }
        }

        async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            if (!AppState.Instance.WinUpdatesChecked)
            {
                Ui.Info(Loc.T("CompleteASuccessfulWindowsUpdateCheckBefore"));
                return;
            }
            var updates = AppState.Instance.WinUpdates.Where(u => u.IsChecked && !u.IsInstalled).ToList();
            if (updates.Count == 0) { Ui.Info(Loc.T("TickTheUpdatesYouWantToInstall")); return; }
            if (!Elevation.IsAdmin)
            {
                if (Ui.Confirm(Loc.T("InstallingWindowsUpdatesNeedsAdministratorRightsRestart")))
                    MainWindow.Instance?.RestartElevated();
                return;
            }
            var size = updates.Sum(u => u.Size);
            if (!Ui.Confirm(Loc.F("DownloadAndInstall", Fmt.Count(updates.Count, "update")) + (size > 0 ? Loc.F("UpTo", Fmt.Bytes(size)) : "") +
                            Loc.T("YouCanKeepUsingYourPCWhile"), Loc.T("InstallUpdates")))
                return;

            _cts = new CancellationTokenSource();
            SetRunning(true, cancellable: true);
            StateTitle.Text = Loc.T("InstallingUpdates");
            StateText.Text = Loc.T("FollowProgressInTheStatusColumnCancel");
            bool reboot = false;
            using (Ui.Busy())
            {
                try { reboot = await WindowsUpdateService.InstallAsync(updates, _cts.Token); }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Log.Write("Windows Update install failed: " + ex);
                    Ui.Error(Loc.T("InstallingUpdatesFailed") + ex.Message);
                }
                finally
                {
                    _cts.Dispose();
                    _cts = null;
                    SetRunning(false);
                }
            }
            var ok = updates.Count(u => u.IsInstalled);
            StateTitle.Text = Loc.F("InstalledOf", ok, Fmt.Count(updates.Count, "update"));
            StateText.Text = reboot ? Loc.T("RestartYourPCToFinishInstalling")
                : ok < updates.Count ? Loc.T("SeeTheStatusColumnForDetails") : Loc.T("AllSelectedUpdatesWereInstalled");
            if (reboot || await Task.Run(() => WindowsUpdateService.RebootRequired)) RebootBanner.Visibility = Visibility.Visible;
        }

        void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelButton.IsEnabled = false;
            if (_checkTask != null && !_checkTask.IsCompleted)
                StateText.Text = Loc.T("CancelRequestedWaitingForTheCurrentWindows");
        }

        void Restart_Click(object sender, RoutedEventArgs e)
        {
            if (!Ui.ConfirmWarn(Loc.T("RestartThePCIn10SecondsSave"), Loc.T("Restart"))) return;
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"),
                    "/r /t 10 /c \"Restarting to finish installing updates\"") { UseShellExecute = false, CreateNoWindow = true });
            }
            catch (Exception ex) { Ui.Error(Loc.T("CouldNotRestart") + ex.Message); }
        }

        void All_Click(object sender, RoutedEventArgs e)
        {
            foreach (var u in AppState.Instance.WinUpdates) u.IsChecked = true;
        }

        void None_Click(object sender, RoutedEventArgs e)
        {
            foreach (var u in AppState.Instance.WinUpdates) u.IsChecked = false;
        }

        void Settings_Click(object sender, RoutedEventArgs e) => WindowsUpdateService.OpenSettings();

        void Online_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.Current.WindowsUpdateOnline = OnlineBox.IsChecked == true;
            AppSettings.Current.Save();
        }
    }
}
