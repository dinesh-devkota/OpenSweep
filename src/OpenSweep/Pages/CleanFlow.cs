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
        public static async Task<List<CleanerItem>> PrepareAsync(List<CleanerItem> items, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var running = await Task.Run(() => items.Where(i => i.Processes.Length > 0 && i.IsAppRunning).ToList(), ct);
            ct.ThrowIfCancellationRequested();
            if (running.Count == 0) return items;

            var apps = running.Select(i => i.AppName ?? i.Group).Distinct().ToList();
            if (!AppSettings.Current.CloseAppsAutomatically)
            {
                var answer = Ui.Show(
                    Loc.F("TheseProgramsAreOpenTheirFilesAre", string.Join(", ", apps)),
                    MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, Loc.T("ProgramsAreRunning"));
                if (answer == MessageBoxResult.Cancel) return null;
                if (answer == MessageBoxResult.No) return items.Except(running).ToList();
            }

            var processes = running.SelectMany(i => i.Processes).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            await Task.Run(() => AppCloser.Close(processes, ct), ct);
            ct.ThrowIfCancellationRequested();
            Log.Write("Closed before cleaning: " + string.Join(", ", processes));
            return items;
        }
    }
}
