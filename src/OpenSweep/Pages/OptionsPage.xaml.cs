using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    public partial class OptionsPage : UserControl, IPage
    {
        const string LicenseText =
            "MIT License\n\nCopyright (c) 2026 OpenSweep contributors\n\n" +
            "Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation " +
            "files (the \"Software\"), to deal in the Software without restriction, including without limitation the rights to use, copy, " +
            "modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software " +
            "is furnished to do so, subject to the following conditions:\n\n" +
            "The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.\n\n" +
            "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE " +
            "WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR " +
            "COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, " +
            "ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.";

        public OptionsPage()
        {
            InitializeComponent();
            VersionText.Text = "OpenSweep " + SelfInstaller.Version;
            LanguageBox.Items.Add(new ComboBoxItem { Tag = Loc.SystemDefault, Content = Loc.T("FollowSystem") });
            foreach (var language in Loc.Languages)
                LanguageBox.Items.Add(new ComboBoxItem { Tag = language.Key, Content = language.Value });
            DataText.Text = Loc.T("SettingsLogsAndRegistryBackupsAreKept") + AppPaths.DataDir;
        }

        public async void OnNavigatedTo()
        {
            var s = AppSettings.Current;
            OldTempBox.IsChecked = s.OnlyOldTempFiles;
            CloseAppsBox.IsChecked = s.CloseAppsAutomatically;
            RestorePointBox.IsChecked = s.RestorePointBeforeRegistryFix;
            SilentBox.IsChecked = s.SilentAppUpdates;
            UnknownBox.IsChecked = s.IncludeUnknownVersions;
            OnlineBox.IsChecked = s.WindowsUpdateOnline;
            SelectLanguage();
            _loadingTheme = true;
            ThemeBox.SelectedItem = ThemeBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.Theme) ?? ThemeBox.Items[0];
            _loadingTheme = false;
            SystemText.Text = SystemInfo.Summary;
            RefreshExclusions();
            ScheduleBox.SelectedItem = ScheduleBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == s.Schedule)
                                       ?? ScheduleBox.Items[0];
            TimeBox.Text = s.ScheduleTime;
            UpdateInstallState();
            await RefreshScheduleAsync();
        }

        void Setting_Click(object sender, RoutedEventArgs e)
        {
            var s = AppSettings.Current;
            s.OnlyOldTempFiles = OldTempBox.IsChecked == true;
            s.CloseAppsAutomatically = CloseAppsBox.IsChecked == true;
            s.RestorePointBeforeRegistryFix = RestorePointBox.IsChecked == true;
            s.SilentAppUpdates = SilentBox.IsChecked == true;
            s.IncludeUnknownVersions = UnknownBox.IsChecked == true;
            s.WindowsUpdateOnline = OnlineBox.IsChecked == true;
            s.Save();
        }

        bool _selectingLanguage;

        void SelectLanguage()
        {
            _selectingLanguage = true;
            LanguageBox.SelectedItem = LanguageBox.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(i => (string)i.Tag == AppSettings.Current.Language) ?? LanguageBox.Items[0];
            _selectingLanguage = false;
        }

        async void Language_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_selectingLanguage || !(LanguageBox.SelectedItem is ComboBoxItem selected)) return;
            string preference = (string)selected.Tag;
            var settings = AppSettings.Current;
            if (preference == settings.Language) return;
            bool refresh = Loc.Resolve(preference) != Loc.Current;
            if (refresh && (Ui.IsBusy || !ApplyButton.IsEnabled || !InstallButton.IsEnabled))
            {
                SelectLanguage();
                Ui.Info(Loc.T("WaitForTheCurrentTaskToFinish"));
                return;
            }
            settings.Language = preference;
            settings.Save();
            if (!refresh) return;
            MainWindow.Instance.ChangeLanguage(preference);
            ((ComboBoxItem)LanguageBox.Items[0]).Content = Loc.T("FollowSystem");
            DataText.Text = Loc.T("SettingsLogsAndRegistryBackupsAreKept") + AppPaths.DataDir;
            SystemText.Text = SystemInfo.Summary;
            UpdateInstallState();
            await RefreshScheduleAsync();
        }

        bool _loadingTheme;

        void Theme_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingTheme || !(ThemeBox.SelectedItem is ComboBoxItem item)) return;
            var s = AppSettings.Current;
            s.Theme = (string)item.Tag;
            s.Save();
            ThemeManager.Apply(s.Theme);
        }

        // ---- Excluded folders ----

        void RefreshExclusions()
        {
            var list = AppSettings.Current.ExcludedPaths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            ExclusionsList.ItemsSource = list;
            ExclusionsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void AddExclusion_Click(object sender, RoutedEventArgs e)
        {
            var path = Ui.PickFolder(Loc.T("ChooseAFolderThatOpenSweepShouldNever"));
            if (path == null) return;
            var s = AppSettings.Current;
            if (s.IsExcluded(path)) { Ui.Info(Loc.T("ThatFolderIsAlreadyExcluded")); return; }
            // A new parent folder makes exclusions inside it redundant.
            s.ExcludedPaths.RemoveAll(p => string.IsNullOrWhiteSpace(p) || IsInside(p, path));
            s.ExcludedPaths.Add(path);
            s.ExcludedPaths.Sort(StringComparer.OrdinalIgnoreCase);
            s.Save();
            RefreshExclusions();
        }

        static bool IsInside(string path, string folder)
        {
            folder = folder.TrimEnd('\\');
            return path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) &&
                   (path.Length == folder.Length || path[folder.Length] == '\\');
        }

        void RemoveExclusion_Click(object sender, RoutedEventArgs e)
        {
            var selected = ExclusionsList.SelectedItems.OfType<string>().ToList();
            if (selected.Count == 0) { Ui.Info(Loc.T("SelectOneOrMoreFoldersInThe")); return; }
            AppSettings.Current.ExcludedPaths.RemoveAll(p => selected.Contains(p));
            AppSettings.Current.Save();
            RefreshExclusions();
        }

        void Exclusion_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(ExclusionsList, d) is ListBoxItem item &&
                item.Content is string path && Directory.Exists(path))
                ShellOps.Open(path);
        }

        // ---- Scheduled cleaning ----

        async Task RefreshScheduleAsync()
        {
            ScheduleStatus.Text = Loc.T("CheckingTaskScheduler");
            bool exists;
            try { exists = await Scheduler.ExistsAsync(); }
            catch (Exception ex)
            {
                Log.Write("Schedule check: " + ex.Message);
                ScheduleStatus.Text = Loc.T("CouldnTReadTaskScheduler");
                return;
            }
            var s = AppSettings.Current;
            ScheduleStatus.Text = !exists ? Loc.T("AutomaticCleaningIsOff")
                : s.Schedule == "Off" ? Loc.F("ATaskNamedExistsInTaskScheduler", Scheduler.TaskName)
                : Loc.F("AutomaticCleaningIsOnAt", (s.Schedule == "Weekly" ? Loc.T("EverySunday") : Loc.T("EveryDay2")), s.ScheduleTime);
        }

        async void ApplySchedule_Click(object sender, RoutedEventArgs e)
        {
            var schedule = (ScheduleBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Off";
            var time = TimeBox.Text.Trim();
            ApplyButton.IsEnabled = false;
            try
            {
                AppState.Instance.SaveChecked();
                var error = await Scheduler.ApplyAsync(schedule, time, SelfInstaller.IsInstalled ? SelfInstaller.InstalledExe : null);
                if (error != null) { Ui.Warn(Loc.T("CouldnTChangeTheSchedule") + error); return; }
                var s = AppSettings.Current;
                s.Schedule = schedule;
                if (schedule != "Off" && TimeSpan.TryParse(time, out var ts)) s.ScheduleTime = $"{ts.Hours:00}:{ts.Minutes:00}";
                s.Save();
                TimeBox.Text = s.ScheduleTime;
                await RefreshScheduleAsync();
            }
            catch (Exception ex)
            {
                Log.Write("Schedule: " + ex);
                Ui.Error(Loc.T("CouldnTChangeTheSchedule") + ex.Message);
            }
            finally { ApplyButton.IsEnabled = true; }
        }

        // ---- Install ----

        void UpdateInstallState()
        {
            if (SelfInstaller.IsRunningInstalledCopy)
                InstallStatus.Text = Loc.F("OpenSweepIsInstalledForThisUserIn", SelfInstaller.Version, SelfInstaller.InstallDir);
            else if (SelfInstaller.IsInstalled)
                InstallStatus.Text = Loc.F("AnInstalledCopyIsInButThis", SelfInstaller.InstallDir, AppPaths.ExePath, SelfInstaller.Version);
            else
                InstallStatus.Text = Loc.F("RunningAsAPortableAppFromInstalling", AppPaths.ExePath) +
                                     Loc.F("AndAddsItToTheStartMenu", SelfInstaller.InstallDir);
            InstallButton.Content = SelfInstaller.IsRunningInstalledCopy ? Loc.T("RepairShortcuts")
                                  : SelfInstaller.IsInstalled ? Loc.T("UpdateInstalledCopy") : Loc.T("Install");
            UninstallButton.IsEnabled = SelfInstaller.IsInstalled;
            ScheduleHint.Visibility = SelfInstaller.IsInstalled ? Visibility.Collapsed : Visibility.Visible;
            ScheduleHintText.Text = Loc.T("ScheduledCleaningWillStartOpenSweepFrom") + AppPaths.ExePath +
                                    Loc.T("IfThatFileIsMovedOrDeleted");
        }

        async void Install_Click(object sender, RoutedEventArgs e)
        {
            bool repair = SelfInstaller.IsRunningInstalledCopy;
            InstallButton.IsEnabled = false;
            try
            {
                string scheduleError;
                try { scheduleError = await SelfInstaller.InstallAsync(DesktopBox.IsChecked == true); }
                catch (Exception ex)
                {
                    Log.Write("Install failed: " + ex);
                    Ui.Error(Loc.T("CouldnTInstallOpenSweep") + ex.Message +
                             (ex is IOException ? Loc.T("CloseAnyOtherOpenSweepWindowAndTry") : ""));
                    return;
                }
                if (scheduleError != null)
                    Ui.Warn(Loc.T("OpenSweepWasInstalledButItsCleaningSchedule") + scheduleError);
                UpdateInstallState();
                await RefreshScheduleAsync();
            }
            finally { InstallButton.IsEnabled = true; }

            if (repair) { Ui.Info(Loc.T("TheShortcutsAndTheInstalledAppsEntry")); return; }
            if (!Ui.Confirm(Loc.T("OpenSweepIsInstalledAndCanBeStarted"))) return;
            try
            {
                Process.Start(SelfInstaller.InstalledExe);
                Application.Current.Shutdown();
            }
            catch (Exception ex) { Ui.Error(Loc.T("CouldnTStartTheInstalledCopy") + ex.Message); }
        }

        void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var r = Ui.Show(Loc.T("RemoveTheInstalledCopyOfOpenSweepIts"),
                            MessageBoxButton.YesNoCancel, MessageBoxImage.Question, Loc.T("UninstallOpenSweep"));
            if (r != MessageBoxResult.Yes && r != MessageBoxResult.No) return;
            bool removeData = r == MessageBoxResult.Yes;
            bool runningInstalled = SelfInstaller.IsRunningInstalledCopy;
            try { SelfInstaller.Uninstall(removeData); }
            catch (Exception ex)
            {
                Log.Write("Uninstall failed: " + ex);
                Ui.Error(Loc.T("CouldnTUninstallOpenSweep") + ex.Message);
                return;
            }

            if (runningInstalled)
            {
                Ui.Info(Loc.T("OpenSweepHasBeenRemovedAndWillClose"), Loc.T("UninstallOpenSweep"));
                Application.Current.Shutdown();
                return;
            }
            ScheduleBox.SelectedIndex = 0;
            UpdateInstallState();
            _ = RefreshScheduleAsync();
            Ui.Info(Loc.T("TheInstalledCopyHasBeenRemoved") +
                    (removeData ? Loc.T("SettingsLogsAndRegistryBackupsWillBe") : ""),
                    Loc.T("UninstallOpenSweep"));
        }

        void DataFolder_Click(object sender, RoutedEventArgs e) => ShellOps.Open(AppPaths.DataDir);
        void LogFolder_Click(object sender, RoutedEventArgs e) => ShellOps.Open(AppPaths.LogDir);
        void License_Click(object sender, RoutedEventArgs e) => Ui.Info(LicenseText, Loc.T("OpenSweepLicense"));

        void Website_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/dinesh-devkota/OpenSweep");

        void Donate_Click(object sender, RoutedEventArgs e) => OpenUrl("https://www.paypal.biz/alinafunddevkota");

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Ui.Error(Loc.T("CouldnTOpenYourBrowser") + url + "\n\n" + ex.Message); }
        }
    }
}
