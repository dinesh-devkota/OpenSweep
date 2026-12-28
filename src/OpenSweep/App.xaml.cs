using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using OpenSweep.Core;

namespace OpenSweep
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUiException;
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Log.Write("Fatal: " + a.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (s, a) => { Log.Write("Background task: " + a.Exception); a.SetObserved(); };

            var args = e.Args.Select(a => a.Trim().ToLowerInvariant()).ToArray();
            if (args.Contains("/auto") || args.Contains("/install") || args.Contains("/uninstall"))
            {
                Loc.Apply(AppSettings.Current.Language);
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                try
                {
                    if (args.Contains("/auto")) AutoClean.Run();
                    else if (args.Contains("/install")) RunInstall();
                    else RunUninstall();
                }
                catch (Exception ex) { Log.Write("Command line mode failed: " + ex); }
                Shutdown();
                return;
            }

            ThemeManager.Apply(AppSettings.Current.Theme);
            var window = new MainWindow();
            MainWindow = window;
            window.SourceInitialized += (s, a) => ThemeManager.ApplyTitleBar(window);
            window.Show();
        }

        internal static void ApplyLanguage(string preference)
        {
            Loc.Apply(preference);
            foreach (var entry in Loc.Strings)
                Current.Resources["Strings." + entry.Key] = entry.Value;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppSettings.Current.Save();
            base.OnExit(e);
        }

        static void RunInstall()
        {
            var r = MessageBox.Show(
                Loc.T("InstallOpenSweepForTheCurrentUserIt") + SelfInstaller.InstallDir +
                Loc.T("YesInstallAndAddADesktopShortcut"),
                Loc.T("InstallOpenSweep"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            try
            {
                var scheduleError = SelfInstaller.InstallAsync(r == MessageBoxResult.Yes).GetAwaiter().GetResult();
                var message = Loc.T("OpenSweepIsInstalledYouCanStartIt");
                if (scheduleError != null)
                    message += Loc.T("ItsCleaningScheduleCouldNotBeUpdated") + scheduleError;
                MessageBox.Show(message, Loc.T("InstallOpenSweep"), MessageBoxButton.OK,
                    scheduleError == null ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("InstallationFailed") + ex.Message, Loc.T("InstallOpenSweep"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        static void RunUninstall()
        {
            var r = MessageBox.Show(
                Loc.T("RemoveOpenSweepFromThisPCYesRemove"),
                Loc.T("UninstallOpenSweep"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (r == MessageBoxResult.Cancel) return;
            SelfInstaller.Uninstall(r == MessageBoxResult.Yes);
            MessageBox.Show(Loc.T("OpenSweepHasBeenRemoved"), Loc.T("UninstallOpenSweep"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Write("UI error: " + e.Exception);
            MessageBox.Show(Loc.T("SomethingWentWrong") + e.Exception.Message + Loc.T("DetailsWereWrittenToTheLogIn") + AppPaths.LogDir,
                "OpenSweep", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }
    }
}
