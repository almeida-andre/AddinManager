using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Grid.AddinManager.Core
{
    public sealed class ScanResult
    {
        public List<AddinEntry> Entries { get; } = new List<AddinEntry>();

        /// <summary>Folders or files that could not be read (shown in the window, never fatal).</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>Revit versions whose own Add-Ins Manager is set to disable every add-in.</summary>
        public List<int> RevitDisablesAllIn { get; } = new List<int>();
    }

    /// <summary>
    /// Finds every Revit add-in manifest the way Revit does, plus the ones turned off (X.addin.disabled):
    /// Revit\Addins\&lt;year&gt;\ top level only, and the .addin modules that bundles list per year.
    /// </summary>
    public static class ManifestScanner
    {
        public const string DisabledSuffix = ".disabled";
        const string AddinExtension = ".addin";

        public static ScanResult Scan(IEnumerable<AddinRoot> roots)
        {
            var result = new ScanResult();
            foreach (AddinRoot root in roots)
            {
                if (!Directory.Exists(root.Path))
                    continue;
                try
                {
                    if (root.Kind == RootKind.AddinsFolder)
                        ScanAddinsFolder(root, result);
                    else
                        ScanBundles(root, result);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    result.Problems.Add("Could not read " + root.Path + ": " + ex.Message);
                }
            }
            result.Entries.Sort((a, b) =>
            {
                int c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                if (c == 0)
                    c = b.SortYear.CompareTo(a.SortYear);
                if (c == 0)
                    c = string.Compare(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);
                return c;
            });
            return result;
        }

        /// <summary>A Revit version folder name: four digits, 2000 to 2099.</summary>
        public static bool IsYear(string folderName, out int year)
        {
            year = 0;
            return folderName != null && folderName.Length == 4 && folderName.StartsWith("20")
                && int.TryParse(folderName, out year);
        }

        /// <summary>"...\X.addin" and "...\X.addin.disabled" both give "...\X.addin" (any casing); other files give null.</summary>
        public static string BasePathOf(string file)
        {
            if (file.EndsWith(AddinExtension, StringComparison.OrdinalIgnoreCase))
                return file;
            if (file.EndsWith(AddinExtension + DisabledSuffix, StringComparison.OrdinalIgnoreCase))
                return file.Substring(0, file.Length - DisabledSuffix.Length);
            return null;
        }

        static void ScanAddinsFolder(AddinRoot root, ScanResult result)
        {
            foreach (string yearDir in Directory.GetDirectories(root.Path))
            {
                if (!IsYear(Path.GetFileName(yearDir), out int year))
                    continue;
                string[] files;
                try
                {
                    files = Directory.GetFiles(yearDir); // top level only: Revit ignores subfolders
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    result.Problems.Add("Could not read " + yearDir + ": " + ex.Message);
                    continue;
                }

                // X.addin and X.addin.disabled are the same add-in.
                var groups = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                {
                    string basePath = BasePathOf(file);
                    if (basePath == null)
                        continue;
                    if (!groups.TryGetValue(basePath, out string[] pair))
                        groups[basePath] = pair = new string[2];
                    bool disabled = !file.EndsWith(AddinExtension, StringComparison.OrdinalIgnoreCase);
                    pair[disabled ? 1 : 0] = file;
                }
                foreach (string[] pair in groups.Values)
                {
                    string basePath = pair[0] ?? BasePathOf(pair[1]);
                    result.Entries.Add(Build(root, basePath, pair[0], pair[1], new[] { year }, false, null, null, null));
                }
            }
        }

        static void ScanBundles(AddinRoot root, ScanResult result)
        {
            foreach (string bundleDir in Directory.GetDirectories(root.Path, "*.bundle"))
            {
                string packageContents = Path.Combine(bundleDir, "PackageContents.xml");
                if (!File.Exists(packageContents))
                    continue; // Revit ignores a bundle without it, whatever is inside
                BundleInfo bundle = BundleParser.Read(packageContents);
                if (bundle.Problem != null)
                {
                    result.Problems.Add(bundle.Problem);
                    continue;
                }
                foreach (BundleModule m in bundle.Modules)
                {
                    string enabled = File.Exists(m.ModulePath) ? m.ModulePath : null;
                    string disabledPath = m.ModulePath + DisabledSuffix;
                    string disabled = File.Exists(disabledPath) ? disabledPath : null;
                    if (enabled == null && disabled == null)
                        continue; // listed but not installed
                    result.Entries.Add(Build(root, m.ModulePath, enabled, disabled, m.Years, m.OpenEnded,
                        Path.GetFileName(bundleDir), m.AppName ?? bundle.Name, bundle.Vendor));
                }
            }
        }

        static AddinEntry Build(AddinRoot root, string basePath, string enabled, string disabled,
            IReadOnlyList<int> years, bool openEnded, string bundle, string fallbackName, string fallbackVendor)
        {
            ManifestInfo info = ManifestParser.Read(enabled ?? disabled);
            string relative = root.Relative(basePath) ?? Path.GetFileName(basePath);
            string fileName = Path.GetFileName(basePath);
            string name = info.Name ?? fallbackName ?? fileName.Substring(0, fileName.Length - AddinExtension.Length);
            var entry = new AddinEntry
            {
                Name = name,
                Vendor = info.VendorId ?? ManifestParser.FirstPart(info.VendorDescription) ?? fallbackVendor ?? "",
                VendorDescription = info.VendorDescription ?? fallbackVendor ?? "",
                Parts = info.Parts.ToArray(),
                Kind = info.Kind,
                Years = years.ToArray(),
                OpenEnded = openEnded,
                Root = root,
                Bundle = bundle,
                BasePath = basePath,
                EnabledFile = enabled,
                DisabledFile = disabled,
                Assemblies = info.Assemblies.ToArray(),
                MissingAssemblies = info.Assemblies.Where(a => !File.Exists(a)).ToArray(),
                Problem = info.Problem,
                Key = (root.Label + "\\" + relative).ToLowerInvariant(),
                NameKey = Core.NameKey.For(name),
                Location = root.Label + "\\" + relative,
            };
            if (enabled != null && disabled != null)
                entry.DuplicateIdentical = SameBytes(enabled, disabled);
            return entry;
        }

        static bool SameBytes(string a, string b)
        {
            try
            {
                var fa = new FileInfo(a);
                var fb = new FileInfo(b);
                return fa.Length == fb.Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
