using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Grid.AddinManager.Core
{
    /// <summary>Everything the window asks of the computer. The sandbox gives it fake folders.</summary>
    public interface IAddinHost
    {
        ScanResult Scan();
        ApplyReport Apply(IReadOnlyList<StagedChange> changes);
        IReadOnlyList<int> InstalledRevitYears();

        /// <summary>Versions of Revit running now (0 = running, version unknown).</summary>
        IReadOnlyList<int> RunningRevitYears();

        ProfileStore Profiles { get; }

        /// <summary>The tools on the ribbons (snapshots saved by Revit) and in pyRevit folders, tied to these add-ins.</summary>
        ToolInventory LoadTools(IReadOnlyList<AddinEntry> addins);

        /// <summary>The user's notes, tags and stars on tools.</summary>
        ToolNoteStore Notes { get; }
    }

    /// <summary>Where the app keeps its own files.</summary>
    public static class AppPaths
    {
        public static string LocalData =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Grid\AddinManager");

        public static string RoamingData =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Grid\AddinManager");

        public static string ChangeLogFile => Path.Combine(LocalData, "changes.log");
        public static string BackupRoot => Path.Combine(LocalData, "backup");
        public static string ErrorLogFile => Path.Combine(LocalData, "errors.log");
        public static string ProfilesFile => Path.Combine(RoamingData, "profiles.json");
        public static string ToolNotesFile => Path.Combine(RoamingData, "tool-notes.json");

        /// <summary>Operations handed to the elevated copy of the app (deleted after each Apply).</summary>
        public static string TempFolder => Path.Combine(Path.GetTempPath(), "Grid.AddinManager");
    }

    /// <summary>The real computer: the five Revit add-in roots, Program Files for installed versions, running Revit.exe.</summary>
    public sealed class MachineHost : IAddinHost
    {
        readonly IReadOnlyList<AddinRoot> _roots;
        readonly ChangeRunner _runner;
        readonly RevitAddinsData _revitData;
        readonly Func<IReadOnlyList<int>> _installed;
        readonly Func<IReadOnlyList<int>> _running;
        readonly string _ribbonFolder;
        readonly Func<IReadOnlyList<PyRevitExtension>> _pyRevit;

        /// <param name="ribbonFolder">Where Revit saves ribbon-&lt;year&gt;.json (null: no ribbon snapshots).</param>
        /// <param name="pyRevit">Reads the pyRevit extensions (null: none).</param>
        public MachineHost(IReadOnlyList<AddinRoot> roots, ChangeRunner runner, ProfileStore profiles,
            Func<IReadOnlyList<int>> installed, Func<IReadOnlyList<int>> running, RevitAddinsData revitData = null,
            string ribbonFolder = null, Func<IReadOnlyList<PyRevitExtension>> pyRevit = null, ToolNoteStore notes = null)
        {
            _roots = roots;
            _runner = runner;
            Profiles = profiles;
            _installed = installed;
            _running = running;
            _revitData = revitData;
            _ribbonFolder = ribbonFolder;
            _pyRevit = pyRevit;
            Notes = notes ?? new ToolNoteStore(Path.Combine(Path.GetDirectoryName(profiles.File), "tool-notes.json"));
        }

        public static MachineHost ForThisMachine(IElevator elevator) =>
            new MachineHost(
                AddinRoot.ForThisMachine(),
                new ChangeRunner(elevator, new ChangeLog(AppPaths.ChangeLogFile), AppPaths.BackupRoot),
                new ProfileStore(AppPaths.ProfilesFile),
                RevitInfo.InstalledYears,
                RevitInfo.RunningYears,
                RevitAddinsData.ForThisMachine(),
                RibbonFiles.DefaultFolder,
                () =>
                {
                    List<string> roots = PyRevitScanner.RootsForThisMachine(out string config);
                    string text = File.Exists(config) ? File.ReadAllText(config) : "";
                    return PyRevitScanner.Scan(roots, text);
                },
                new ToolNoteStore(AppPaths.ToolNotesFile));

        public ProfileStore Profiles { get; }
        public ToolNoteStore Notes { get; }

        public ToolInventory LoadTools(IReadOnlyList<AddinEntry> addins)
        {
            var problems = new List<string>();
            IReadOnlyList<PyRevitExtension> extensions = new PyRevitExtension[0];
            if (_pyRevit != null)
            {
                try
                {
                    extensions = _pyRevit();
                }
                catch (Exception ex)
                {
                    problems.Add("pyRevit extensions could not be read: " + ex.Message);
                }
            }
            ToolInventory inventory = _ribbonFolder == null
                ? ToolCatalog.Build(new RibbonSnapshot[0], addins, extensions, null)
                : ToolCatalog.Load(_ribbonFolder, addins, extensions);
            inventory.Problems.AddRange(problems);
            return inventory;
        }

        /// <summary>The manifests on disk, with Revit's own load times and "disabled" flags when it has them.</summary>
        public ScanResult Scan()
        {
            ScanResult result = ManifestScanner.Scan(_roots);
            if (_revitData != null)
            {
                _revitData.Reset();
                _revitData.Annotate(result.Entries);
                result.RevitDisablesAllIn.AddRange(_revitData.YearsWithAllDisabled(result.Entries.SelectMany(e => e.Years)));
            }
            return result;
        }
        public ApplyReport Apply(IReadOnlyList<StagedChange> changes) => _runner.Apply(changes);
        public IReadOnlyList<int> InstalledRevitYears() => _installed();
        public IReadOnlyList<int> RunningRevitYears() => _running();
    }

    public static class RevitInfo
    {
        static readonly Regex VersionFolder = new Regex(@"Revit (\d{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Years with a Program Files\Autodesk\Revit &lt;year&gt;\Revit.exe.</summary>
        public static IReadOnlyList<int> InstalledYears()
        {
            var years = new List<int>();
            string autodesk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Autodesk");
            try
            {
                foreach (string dir in Directory.GetDirectories(autodesk, "Revit 20??"))
                {
                    Match m = VersionFolder.Match(Path.GetFileName(dir));
                    if (m.Success && File.Exists(Path.Combine(dir, "Revit.exe")))
                        years.Add(int.Parse(m.Groups[1].Value));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
            }
            years.Sort();
            return years;
        }

        /// <summary>
        /// Versions of the Revit.exe processes running now, from their folder ("...\Revit 2025\Revit.exe").
        /// 0 when a process cannot be inspected (for example Revit run as administrator).
        /// </summary>
        public static IReadOnlyList<int> RunningYears()
        {
            var years = new List<int>();
            foreach (Process p in Process.GetProcessesByName("Revit"))
            {
                using (p)
                {
                    int year = 0;
                    try
                    {
                        Match m = VersionFolder.Match(p.MainModule?.FileName ?? "");
                        if (m.Success)
                            year = int.Parse(m.Groups[1].Value);
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException)
                    {
                    }
                    if (!years.Contains(year))
                        years.Add(year);
                }
            }
            years.Sort();
            return years;
        }
    }
}
