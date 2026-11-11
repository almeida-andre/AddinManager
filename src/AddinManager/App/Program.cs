using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Grid.AddinManager.Core;
using Grid.AddinManager.UI;

namespace Grid.AddinManager.App
{
    /// <summary>
    /// GRID Add-in Manager, a desktop app (runs without Revit).
    ///   (no arguments)              opens the window
    ///   --year 2025                 opens it with Revit 2025 chosen (the GRID C# ribbon button passes its own version)
    ///   --apply ops-&lt;guid&gt;.txt     run by the app itself with administrator rights: applies the listed renames
    ///   --scan-report FILE          writes what it finds to FILE (tab-separated) and exits; changes nothing
    /// </summary>
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                string apply = Arg(args, "--apply");
                if (apply != null)
                    return RunElevated(apply);
                string report = Arg(args, "--scan-report");
                if (report != null)
                    return ScanReport(report);
            }
            catch (Exception ex)
            {
                LogError(ex);
                return 1;
            }

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {
                LogError(e.Exception);
                MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message + "\n\nDetails were saved to "
                    + AppPaths.ErrorLogFile, "Add-in Manager", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };

            int? year = int.TryParse(Arg(args, "--year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
                ? y : (int?)null;
            var host = MachineHost.ForThisMachine(new ProcessElevator());
            var window = new MainWindow(new MainViewModel(host, year));
            return app.Run(window);
        }

        /// <summary>The elevated copy: applies only what <see cref="PathGuard"/> allows, under the machine's real roots.</summary>
        static int RunElevated(string opsPath)
        {
            string backupDir = Path.Combine(AppPaths.BackupRoot, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-admin");
            return ElevatedApply.Run(Path.GetFullPath(opsPath), new PathGuard(AddinRoot.ForThisMachine()), backupDir);
        }

        static int ScanReport(string file)
        {
            ScanResult scan = MachineHost.ForThisMachine(null).Scan();
            var sb = new StringBuilder();
            sb.AppendLine("Name\tVendor\tYears\tScope\tState\tLoadMs\tLoadYear\tOffInRevit\tIdentical\tMissingDll\tProblem\tLocation");
            foreach (AddinEntry e in scan.Entries)
                sb.AppendLine(string.Join("\t", e.Name, e.Vendor, e.YearLabel, e.Scope, e.State,
                    e.LoadTimeMs?.ToString(CultureInfo.InvariantCulture) ?? "", e.LoadTimeYear?.ToString() ?? "", e.DisabledInRevit,
                    e.State == AddinState.Duplicate ? e.DuplicateIdentical.ToString() : "",
                    e.MissingAssemblies.Count, e.Problem ?? "", e.Location));
            foreach (int year in scan.RevitDisablesAllIn)
                sb.AppendLine("NOTE\tRevit " + year + " disables all add-ins in its Add-Ins Manager");
            foreach (string problem in scan.Problems)
                sb.AppendLine("PROBLEM\t" + problem);
            File.WriteAllText(Path.GetFullPath(file), sb.ToString(), new UTF8Encoding(true));
            return 0;
        }

        static string Arg(string[] args, string name)
        {
            int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static void LogError(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.LocalData);
                File.AppendAllText(AppPaths.ErrorLogFile,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine + ex + Environment.NewLine + Environment.NewLine);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
