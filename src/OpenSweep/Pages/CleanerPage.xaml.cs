using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using OpenSweep.Core;

namespace OpenSweep.Pages
{
    public partial class CleanerPage : UserControl, IPage
    {
        readonly ObservableCollection<CleanerItem> _results = new ObservableCollection<CleanerItem>();
        CancellationTokenSource _cts;

        public CleanerPage()
        {
            InitializeComponent();
            GroupList.ItemsSource = AppState.Instance.Groups;
            ResultsGrid.ItemsSource = _results;
            OldTempBox.IsChecked = AppSettings.Current.OnlyOldTempFiles;
            AdminNote.Visibility = !Elevation.IsAdmin && AppState.Instance.AllItems.Any(i => i.NeedsAdmin)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        public void OnNavigatedTo() => OldTempBox.IsChecked = AppSettings.Current.OnlyOldTempFiles;

        void SetRunning(bool running)
        {
            AnalyzeButton.IsEnabled = RunButton.IsEnabled = GroupList.IsEnabled = OldTempBox.IsEnabled = !running;
            CancelButton.Visibility = Progress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.IsEnabled = true;
            if (!running) CurrentText.Text = "";
        }

        public System.Threading.Tasks.Task AnalyzeSelectionAsync() => RunAsync(false);

        async void Analyze_Click(object sender, RoutedEventArgs e) => await AnalyzeSelectionAsync();

        async void Run_Click(object sender, RoutedEventArgs e)
        {
            var count = AppState.Instance.CheckedItems.Count;
            if (count == 0) { Ui.Info(Loc.T("SelectAtLeastOneItemToClean")); return; }
            if (!Ui.ConfirmWarn(Loc.F("RunCleanerPermanentlyDeletesTheJunkFound", Fmt.Count(count, "selected item")), Loc.T("RunCleaner")))
                return;
            await RunAsync(true);
        }

        async System.Threading.Tasks.Task RunAsync(bool clean)
        {
            if (_cts != null) return;
            var items = AppState.Instance.CheckedItems;
            if (items.Count == 0) { Ui.Info(Loc.T("SelectAtLeastOneItemFirst")); return; }
            AppState.Instance.SaveChecked();
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            SetRunning(true);
            Progress.Value = 0;
            bool started = false, cancelled = false, failed = false;
            var sw = Stopwatch.StartNew();
            using (Ui.Busy())
            {
                try
                {
                    if (clean)
                    {
                        items = await CleanFlow.PrepareAsync(items, ct);
                        if (items == null || items.Count == 0) return;
                    }
                    ct.ThrowIfCancellationRequested();
                    _results.Clear();
                    SummaryTitle.Text = clean ? Loc.T("Cleaning") : Loc.T("Analyzing");
                    SummaryText.Text = "";
                    int done = 0;
                    long runningBytes = 0;
                    var progress = new Progress<(CleanerItem Item, bool Done)>(p =>
                    {
                        if (!p.Done)
                        {
                            CurrentText.Text = (clean ? Loc.T("Cleaning2") : Loc.T("Analyzing2")) + p.Item.Group + " – " + p.Item.Name;
                            return;
                        }
                        done++;
                        runningBytes += p.Item.Bytes;
                        Progress.Value = done * 100.0 / items.Count;
                        SummaryText.Text = Loc.F("OfItemsSoFar", done, items.Count, Fmt.Bytes(runningBytes));
                        _results.Add(p.Item);
                    });
                    // RunAsync may reject another active scan synchronously. Do not count its results as ours.
                    var work = clean ? CleanRunner.CleanAsync(items, progress, ct) : CleanRunner.AnalyzeAsync(items, progress, ct);
                    started = true;
                    await work;
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (Exception ex)
                {
                    failed = true;
                    Log.Write("Cleaner failed: " + ex);
                    Ui.Error(Loc.T("TheCleanerStoppedBecauseOfAnError") + ex.Message);
                }
                finally
                {
                    sw.Stop();
                    _cts.Dispose();
                    _cts = null;
                    SetRunning(false);
                }
            }

            var finished = started ? items.Where(i => i.HasResult).ToList() : new List<CleanerItem>();
            long bytes = finished.Sum(i => i.Bytes), files = finished.Sum(i => i.Files);
            var took = Loc.F("S", sw.Elapsed.TotalSeconds);
            if (clean)
            {
                SummaryTitle.Text = (failed ? Loc.T("CleaningStopped") : cancelled ? Loc.T("CleaningCancelled") : Loc.T("CleaningComplete")) + Fmt.Bytes(bytes) + Loc.T("Removed");
                SummaryText.Text = Loc.F("DeletedFromInFilesThatWereIn", Fmt.Count(files, "file"), Fmt.Count(finished.Count, "item"), took);
            }
            else
            {
                SummaryTitle.Text = (failed ? Loc.T("AnalysisStopped") : cancelled ? Loc.T("AnalysisCancelled") : "") + Fmt.Bytes(bytes) + Loc.T("CanBeFreed");
                SummaryText.Text = Loc.F("InAnalysisTookClickRunCleanerTo", Fmt.Count(files, "file"), Fmt.Count(finished.Count, "item"), took);
            }
        }

        void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            CancelButton.IsEnabled = false;
            CurrentText.Text = Loc.T("Stopping");
        }

        void All_Click(object sender, RoutedEventArgs e)
        {
            foreach (var g in AppState.Instance.Groups) g.AllChecked = true;
        }

        void None_Click(object sender, RoutedEventArgs e)
        {
            foreach (var g in AppState.Instance.Groups) g.AllChecked = false;
        }

        void Defaults_Click(object sender, RoutedEventArgs e) => AppState.Instance.ResetCheckedToDefaults();

        void OldTemp_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.Current.OnlyOldTempFiles = OldTempBox.IsChecked == true;
            AppSettings.Current.Save();
        }
    }
}
