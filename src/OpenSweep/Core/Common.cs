using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OpenSweep.Core
{
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
        }

        protected void Raise([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public static class Fmt
    {
        static readonly string[] Units = { "B", "KB", "MB", "GB", "TB" };

        public static string Bytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            double v = bytes;
            int u = 0;
            while (v >= 1024 && u < Units.Length - 1) { v /= 1024; u++; }
            return u == 0 ? $"{bytes} B" : $"{v:0.#} {Units[u]}";
        }

        public static string Count(long n, string singular, string plural = null)
        {
            // Translate the entire count so word order and measure words can vary by language.
            switch (singular)
            {
                case "file": return n == 1
                    ? Loc.F("File2", n)
                    : Loc.F("Files2", n);
                case "folder": return n == 1
                    ? Loc.F("Folder2", n)
                    : Loc.F("Folders2", n);
                case "group": return n == 1
                    ? Loc.F("Group", n)
                    : Loc.F("Groups", n);
                case "item": return n == 1
                    ? Loc.F("Item2", n)
                    : Loc.F("Items", n);
                case "selected item": return n == 1
                    ? Loc.F("SelectedItem", n)
                    : Loc.F("SelectedItems", n);
                case "selected category": return n == 1
                    ? Loc.F("SelectedCategory", n)
                    : Loc.F("SelectedCategories", n);
                case "selected duplicate file": return n == 1
                    ? Loc.F("SelectedDuplicateFile", n)
                    : Loc.F("SelectedDuplicateFiles", n);
                case "entry": return n == 1
                    ? Loc.F("Entry", n)
                    : Loc.F("Entries", n);
                case "startup entry": return n == 1
                    ? Loc.F("StartupEntry", n)
                    : Loc.F("StartupEntries", n);
                case "visible entry": return n == 1
                    ? Loc.F("VisibleEntry", n)
                    : Loc.F("VisibleEntries", n);
                case "update": return n == 1
                    ? Loc.F("Update2", n)
                    : Loc.F("Updates2", n);
                case "program": return n == 1
                    ? Loc.F("Program2", n)
                    : Loc.F("Programs", n);
                case "issue": return n == 1
                    ? Loc.F("Issue", n)
                    : Loc.F("Issues", n);
                case "restore point": return n == 1
                    ? Loc.F("RestorePoint", n)
                    : Loc.F("RestorePoints", n);
                case "backup": return n == 1
                    ? Loc.F("Backup", n)
                    : Loc.F("Backups", n);
            }
            return $"{n:N0} {(n == 1 ? singular : plural ?? singular + "s")}";
        }
    }

    public static class AppPaths
    {
        // Existing installations keep their settings, logs and registry backups here.
        public static string DataDir { get; } = Ensure(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenSweep"));
        public static string BackupDir => Ensure(Path.Combine(DataDir, "Backups"));
        public static string LogDir => Ensure(Path.Combine(DataDir, "Logs"));
        public static string SettingsFile => Path.Combine(DataDir, "settings.xml");
        public static string ExePath { get; } = Process.GetCurrentProcess().MainModule.FileName;

        static string Ensure(string dir) { Directory.CreateDirectory(dir); return dir; }
    }

    public static class Log
    {
        static readonly object Gate = new object();

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                    File.AppendAllText(Path.Combine(AppPaths.LogDir, $"opensweep-{DateTime.Now:yyyyMMdd}.log"),
                        $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch { /* logging must never break the app */ }
        }
    }

    public static class Elevation
    {
        public static bool IsAdmin { get; } =
            new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        public static bool RestartAsAdmin(string args = "")
        {
            try
            {
                Process.Start(new ProcessStartInfo(AppPaths.ExePath, args) { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            catch (Win32Exception) { return false; } // user cancelled UAC
        }
    }

    public static class ShellOps
    {
        public static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write($"Open '{target}' failed: {ex.Message}"); }
        }

        public static void ShowInExplorer(string path)
        {
            if (File.Exists(path)) Open2("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Open2("explorer.exe", $"\"{path}\"");
        }

        static void Open2(string exe, string args)
        {
            try { Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }); } catch { }
        }

        public static bool SendToRecycleBin(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                else
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                return true;
            }
            catch (Exception ex) { Log.Write($"Recycle '{path}' failed: {ex.Message}"); return false; }
        }

        /// <summary>
        /// Moves files or folders to the Recycle Bin in one shell operation. Windows asks first if something can't be
        /// recycled (USB sticks, files too big for the bin) and would be deleted for good. Call on the UI thread.
        /// Returns the paths that no longer exist afterwards.
        /// </summary>
        public static List<string> Recycle(IList<string> paths, IntPtr owner)
        {
            var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
            if (existing.Count > 0)
            {
                var op = new NativeMethods.SHFILEOPSTRUCT
                {
                    hwnd = owner,
                    wFunc = NativeMethods.FO_DELETE,
                    pFrom = string.Join("\0", existing) + "\0",
                    fFlags = NativeMethods.FOF_ALLOWUNDO | NativeMethods.FOF_NOCONFIRMATION | NativeMethods.FOF_WANTNUKEWARNING,
                };
                int rc = NativeMethods.SHFileOperation(ref op);
                if (rc != 0) Log.Write($"Recycle of {existing.Count} item(s) returned 0x{rc:X}");
            }
            // Only count submitted paths that are confirmed missing. Access errors must not
            // be reported as successful removals, nor should files missing before the operation.
            return existing.Where(PathCheck.IsMissing).ToList();
        }
    }
}
