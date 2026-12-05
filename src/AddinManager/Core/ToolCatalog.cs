using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Grid.AddinManager.Core
{
    public enum ToolSource
    {
        /// <summary>Seen on a Revit ribbon (a snapshot).</summary>
        Ribbon,
        /// <summary>Only in a pyRevit extension's folders: no snapshot has it (the extension is off, or Revit never saved one).</summary>
        PyRevitFolder,
    }

    /// <summary>One tool of the catalog: the same button in every Revit version is one entry. Read-only after the build.</summary>
    public sealed class ToolEntry
    {
        /// <summary><see cref="RibbonFiles.ToolKey"/>: notes are saved under it.</summary>
        public string Key { get; set; }

        /// <summary>The add-in (manifest name) or pyRevit extension the tool belongs to; the tab title when unknown.</summary>
        public string Plugin { get; set; }

        /// <summary>"pyRevit extension", "Add-in", or "Unknown add-in".</summary>
        public string PluginKind { get; set; }

        public string Vendor { get; set; }
        public string Tab { get; set; }
        public string Panel { get; set; }
        public string Group { get; set; }
        public string Name { get; set; }

        /// <summary>Cleaned tooltip (see <see cref="ToolText.Clean"/>), or null.</summary>
        public string Description { get; set; }
        public string LongDescription { get; set; }

        /// <summary>First meaningful line of the description, for the list.</summary>
        public string Summary { get; set; }

        /// <summary>Revit versions whose ribbon had it (empty for a tool known only from pyRevit folders).</summary>
        public List<int> Years { get; } = new List<int>();

        public ToolSource Source { get; set; }
        public string Assembly { get; set; }
        public string ClassName { get; set; }
        public string CommandId { get; set; }

        /// <summary>Full path of a PNG, or null.</summary>
        public string IconFile { get; set; }

        /// <summary>The pyRevit bundle folder (X.pushbutton), when known.</summary>
        public string BundleFolder { get; set; }

        /// <summary>pyRevit extension name, or null.</summary>
        public string Extension { get; set; }

        /// <summary>The pyRevit extension is turned off in pyRevit's Extensions manager.</summary>
        public bool ExtensionDisabled { get; set; }

        /// <summary>Manifests that load this tool (one per Revit version); empty when unknown. Their on/off state is read live.</summary>
        public List<AddinEntry> Addins { get; } = new List<AddinEntry>();

        /// <summary>"2024–2026", "2025", or "—".</summary>
        public string YearLabel
        {
            get
            {
                if (Years.Count == 0)
                    return "—";
                int min = Years.Min(), max = Years.Max();
                if (min == max)
                    return min.ToString(CultureInfo.InvariantCulture);
                bool contiguous = Years.Count == max - min + 1;
                return contiguous ? min + "–" + max : string.Join(", ", Years);
            }
        }

        public override string ToString() => Plugin + " › " + Tab + " › " + Panel + " › " + Name;
    }

    /// <summary>What the Tools tab shows: every tool, and what each Revit version's snapshot says.</summary>
    public sealed class ToolInventory
    {
        public List<ToolEntry> Tools { get; } = new List<ToolEntry>();

        /// <summary>Snapshot found per Revit version (missing years are absent).</summary>
        public Dictionary<int, RibbonSnapshot> Snapshots { get; } = new Dictionary<int, RibbonSnapshot>();

        /// <summary>Files that could not be read, one line each.</summary>
        public List<string> Problems { get; } = new List<string>();
    }

    /// <summary>
    /// Builds the catalog: the ribbon snapshots (one per Revit version) merged into one entry per tool, each tool tied to
    /// its add-in manifest or pyRevit extension, plus tools of pyRevit extensions no snapshot shows.
    /// </summary>
    public static class ToolCatalog
    {
        /// <summary>pyRevit compiles one DLL per extension: "pyRevit_2026_eb6ce9c5db635dd7_pyrevit-GRIDLab.dll".</summary>
        static readonly Regex PyRevitDll = new Regex(@"^pyRevit_\d{4}_[0-9a-f]+_(.+)\.dll$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>pyRevit's own extensions show as one plugin, "pyRevit".</summary>
        static readonly HashSet<string> PyRevitBuiltIn = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "pyRevitCore", "pyRevitTools", "pyRevitTags", "pyRevitTemplates", "pyRevitBundlesCreatorExtension",
            "pyRevitDevTools", "pyRevitTutor",
        };

        public const string KindPyRevit = "pyRevit extension";
        public const string KindAddin = "Add-in";
        public const string KindUnknown = "Unknown add-in";

        /// <summary>Reads every ribbon-&lt;year&gt;.json in <paramref name="folder"/>.</summary>
        public static ToolInventory Load(string folder, IReadOnlyList<AddinEntry> addins, IReadOnlyList<PyRevitExtension> extensions)
        {
            var snapshots = new Dictionary<int, RibbonSnapshot>();
            var problems = new List<string>();
            if (Directory.Exists(folder))
            {
                foreach (string file in Directory.GetFiles(folder, "ribbon-*.json"))
                {
                    try
                    {
                        RibbonSnapshot s = RibbonFiles.Load(file);
                        if (s != null && s.Year > 0)
                            snapshots[s.Year] = s;
                    }
                    catch (Exception ex)
                    {
                        problems.Add(Path.GetFileName(file) + ": " + ex.Message);
                    }
                }
            }
            ToolInventory inventory = Build(snapshots.Values, addins, extensions, RibbonFiles.IconFolder(folder));
            inventory.Problems.AddRange(problems);
            return inventory;
        }

        public static ToolInventory Build(IEnumerable<RibbonSnapshot> snapshots, IReadOnlyList<AddinEntry> addins,
            IReadOnlyList<PyRevitExtension> extensions, string iconFolder)
        {
            var inventory = new ToolInventory();
            var byKey = new Dictionary<string, ToolEntry>(StringComparer.Ordinal);
            var extByName = (extensions ?? new PyRevitExtension[0]).ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
            var extOnRibbon = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            addins = addins ?? new AddinEntry[0];

            // Oldest version first, so the newest one's tooltip and icon win.
            foreach (RibbonSnapshot snapshot in snapshots.OrderBy(s => s.Year))
            {
                inventory.Snapshots[snapshot.Year] = snapshot;
                foreach (RibbonTool t in snapshot.Tools)
                {
                    string key = t.Key ?? RibbonFiles.ToolKey(t.Tab, t.Panel, t.Group, t.Name);
                    if (!byKey.TryGetValue(key, out ToolEntry entry))
                    {
                        entry = new ToolEntry { Key = key, Source = ToolSource.Ribbon };
                        byKey[key] = entry;
                    }
                    entry.Tab = t.Tab;
                    entry.Panel = t.Panel;
                    entry.Group = t.Group;
                    entry.Name = t.Name;
                    entry.Description = ToolText.Clean(t.ToolTip) ?? entry.Description;
                    entry.LongDescription = ToolText.Clean(t.LongToolTip) ?? entry.LongDescription;
                    entry.Assembly = t.Assembly ?? entry.Assembly;
                    entry.ClassName = t.ClassName ?? entry.ClassName;
                    entry.CommandId = t.CommandId ?? entry.CommandId;
                    if (t.Icon != null && iconFolder != null)
                    {
                        string icon = Path.Combine(iconFolder, t.Icon);
                        if (File.Exists(icon))
                            entry.IconFile = icon;
                    }
                    if (!entry.Years.Contains(snapshot.Year))
                        entry.Years.Add(snapshot.Year);

                    string ext = PyRevitExtensionOf(t.Assembly);
                    if (ext != null)
                    {
                        extOnRibbon.Add(ext);
                        entry.Extension = ext;
                    }
                    AddinEntry addin = ext != null ? PyRevitLoader(addins, snapshot.Year) : AddinFor(t.Assembly, addins, snapshot.Year);
                    if (addin != null && !entry.Addins.Contains(addin))
                        entry.Addins.Add(addin);
                }
            }

            foreach (ToolEntry entry in byKey.Values)
                Attribute(entry, extByName);
            InferFromNeighbours(byKey.Values.ToList());

            // pyRevit folders: details for tools already on a ribbon, and the tools of extensions no ribbon shows.
            foreach (PyRevitExtension ext in extByName.Values)
            {
                foreach (PyRevitTool t in ext.Tools)
                {
                    string key = RibbonFiles.ToolKey(t.Tab, t.Panel, t.Group, t.Name);
                    if (byKey.TryGetValue(key, out ToolEntry onRibbon))
                    {
                        onRibbon.BundleFolder = onRibbon.BundleFolder ?? t.BundleFolder;
                        continue;
                    }
                    if (extOnRibbon.Contains(ext.Name))
                        continue; // the ribbon is right about what this extension shows; folders may hold hidden bundles
                    var entry = new ToolEntry
                    {
                        Key = key,
                        Source = ToolSource.PyRevitFolder,
                        Tab = t.Tab,
                        Panel = t.Panel,
                        Group = t.Group,
                        Name = t.Name,
                        Description = ToolText.Clean(t.ToolTip),
                        BundleFolder = t.BundleFolder,
                        IconFile = t.IconFile,
                        Extension = ext.Name,
                    };
                    entry.Addins.AddRange(addins.Where(IsPyRevitLoader));
                    Attribute(entry, extByName);
                    byKey[key] = entry;
                }
            }

            foreach (ToolEntry entry in byKey.Values)
            {
                entry.Years.Sort();
                entry.Summary = ToolText.Summary(entry.Description);
            }
            inventory.Tools.AddRange(byKey.Values
                .OrderBy(e => e.Plugin, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Tab, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Panel, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Group ?? "", StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase));
            return inventory;
        }

        /// <summary>The extension name from a pyRevit DLL path, or null.</summary>
        public static string PyRevitExtensionOf(string assembly)
        {
            if (string.IsNullOrEmpty(assembly))
                return null;
            Match m = PyRevitDll.Match(Path.GetFileName(assembly));
            return m.Success ? m.Groups[1].Value : null;
        }

        static void Attribute(ToolEntry entry, Dictionary<string, PyRevitExtension> extByName)
        {
            if (entry.Extension != null)
            {
                entry.PluginKind = KindPyRevit;
                entry.Plugin = PyRevitBuiltIn.Contains(entry.Extension) ? "pyRevit" : entry.Extension;
                entry.Vendor = PyRevitBuiltIn.Contains(entry.Extension) ? "eirannejad" : null;
                if (extByName.TryGetValue(entry.Extension, out PyRevitExtension ext))
                    entry.ExtensionDisabled = ext.Disabled;
                return;
            }
            AddinEntry addin = entry.Addins.OrderByDescending(a => a.SortYear).FirstOrDefault();
            if (addin != null)
            {
                entry.PluginKind = KindAddin;
                entry.Plugin = addin.Name;
                entry.Vendor = addin.Vendor;
            }
        }

        /// <summary>
        /// Buttons whose DLL Revit does not tell (made without the Revit API) take the add-in of the other buttons in the
        /// same panel, else the same tab; failing that, the tab's title.
        /// </summary>
        static void InferFromNeighbours(List<ToolEntry> tools)
        {
            foreach (ToolEntry entry in tools.Where(t => t.Plugin == null))
            {
                ToolEntry model =
                    tools.FirstOrDefault(t => t.Plugin != null && t.Tab == entry.Tab && t.Panel == entry.Panel)
                    ?? tools.FirstOrDefault(t => t.Plugin != null && t.Tab == entry.Tab && t.Tab != "Add-Ins" && t.Tab != "Analyze");
                if (model != null)
                {
                    entry.Plugin = model.Plugin;
                    entry.PluginKind = model.PluginKind;
                    entry.Vendor = model.Vendor;
                    entry.Extension = model.Extension;
                    entry.ExtensionDisabled = model.ExtensionDisabled;
                    foreach (AddinEntry a in model.Addins.Where(a => !entry.Addins.Contains(a)))
                        entry.Addins.Add(a);
                }
                else
                {
                    entry.Plugin = entry.Tab == "Add-Ins" || entry.Tab == "Analyze" ? entry.Panel : entry.Tab;
                    entry.PluginKind = KindUnknown;
                }
            }
        }

        /// <summary>
        /// The manifest for <paramref name="year"/> naming this DLL; else one whose DLL sits in the same folder or a parent
        /// folder (a loader DLL starting the real one).
        /// </summary>
        static AddinEntry AddinFor(string assembly, IReadOnlyList<AddinEntry> addins, int year)
        {
            if (string.IsNullOrEmpty(assembly))
                return null;
            List<AddinEntry> forYear = addins.Where(a => a.Years.Contains(year)).ToList();
            AddinEntry exact = forYear.FirstOrDefault(a => a.Assemblies.Any(x => SamePath(x, assembly)));
            if (exact != null)
                return exact;
            string dir = SafeDir(assembly);
            if (dir == null)
                return null;
            return forYear
                .Select(a => new { Addin = a, Dir = a.Assemblies.Select(SafeDir).Where(d => d != null && IsUnder(dir, d)).OrderByDescending(d => d.Length).FirstOrDefault() })
                .Where(x => x.Dir != null && !IsRevitAddinsRoot(x.Dir))
                .OrderByDescending(x => x.Dir.Length)
                .Select(x => x.Addin)
                .FirstOrDefault();
        }

        static bool IsPyRevitLoader(AddinEntry a) =>
            (a.Name ?? "").IndexOf("pyRevit", StringComparison.OrdinalIgnoreCase) >= 0
            || a.Assemblies.Any(x => Path.GetFileName(x).StartsWith("pyRevitLoader", StringComparison.OrdinalIgnoreCase));

        static AddinEntry PyRevitLoader(IReadOnlyList<AddinEntry> addins, int year) =>
            addins.FirstOrDefault(a => a.Years.Contains(year) && IsPyRevitLoader(a));

        /// <summary>"...\Revit\Addins\2026" itself holds many add-ins' DLLs: never a match by folder alone.</summary>
        static bool IsRevitAddinsRoot(string dir) =>
            Regex.IsMatch(dir.TrimEnd('\\'), @"\\Revit\\Addins\\\d{4}$", RegexOptions.IgnoreCase);

        static bool SamePath(string a, string b) =>
            string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);

        static bool IsUnder(string dir, string parent) =>
            (Normalize(dir) + "\\").StartsWith(Normalize(parent) + "\\", StringComparison.OrdinalIgnoreCase);

        static string Normalize(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\');
            }
            catch (Exception)
            {
                return (path ?? "").TrimEnd('\\');
            }
        }

        static string SafeDir(string path)
        {
            try
            {
                return Path.GetDirectoryName(path);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
