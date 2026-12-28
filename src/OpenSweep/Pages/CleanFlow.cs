using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    /// <summary>Shared pre-clean step: deals with programs that keep their files locked while running.</summary>
    public static class CleanFlow
    {
        /// <returns>The items to clean, or null when the user cancelled.</returns>
        public static async Task<List<CleanerItem>> PrepareAsync(List<CleanerItem> items, CancellationToken ct = default, MaintenanceOperation history = null)
        {
            ct.ThrowIfCancellationRequested();
            var running = await Task.Run(() => items.Where(i => i.Processes.Length > 0 && i.IsAppRunning).ToList(), ct);
            ct.ThrowIfCancellationRequested();
            if (running.Count == 0) return items;

            var apps = running.Select(i => i.AppName ?? i.Group).Distinct().ToList();
            if (!AppSettings.Current.CloseAppsAutomatically)
            {
                var answer = Ui.Show(
                    $"These programs are open: {string.Join(", ", apps)}.\n" +
                    "Their files are locked while they run, so they can't be cleaned properly.\n\n" +
                    "Yes – close them now (save your work first) and clean\n" +
                    "No – skip their items this time\n" +
                    "Cancel – don't clean",
                    MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, Loc.T("ProgramsAreRunning"));
                if (answer == MessageBoxResult.Cancel)
                {
                    foreach (var item in items) history?.AddItem(CleanupHistory.NotRun(item, true, "Cancelled before cleanup while reviewing running apps."));
                    history?.Complete(MaintenanceOutcome.Cancelled, "Cleanup was cancelled before any files were removed.");
                    return null;
                }
                if (answer == MessageBoxResult.No)
                {
                    foreach (var item in running) history?.AddItem(CleanupHistory.Skipped(item, (item.AppName ?? item.Group) + " was running; this cleanup category was excluded by the user."));
                    return items.Except(running).ToList();
                }
            }

            var processes = running.SelectMany(i => i.Processes).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            await Task.Run(() => AppCloser.Close(processes, ct), ct);
            ct.ThrowIfCancellationRequested();
            Log.Write("Closed before cleaning: " + string.Join(", ", processes));
            return items;
        }
    }
}
