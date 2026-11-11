using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Grid.AddinManager.Core
{
    /// <summary>One Revit .addin listed in a bundle's PackageContents.xml.</summary>
    public sealed class BundleModule
    {
        public string ModulePath { get; set; }
        public List<int> Years { get; } = new List<int>();
        public bool OpenEnded { get; set; }
        public string AppName { get; set; }
    }

    public sealed class BundleInfo
    {
        public string Name { get; set; }
        public string Vendor { get; set; }
        public List<BundleModule> Modules { get; } = new List<BundleModule>();
        public string Problem { get; set; }
    }

    /// <summary>
    /// Reads an Autodesk app bundle (Autodesk\ApplicationPlugins\X.bundle\PackageContents.xml). Each
    /// &lt;Components&gt; has &lt;RuntimeRequirements Platform="Revit..." SeriesMin="R2024" SeriesMax="R2024"/&gt; and
    /// &lt;ComponentEntry ModuleName="./Contents/2024/X.addin"/&gt;. Components for other products (AutoCAD) are skipped.
    /// </summary>
    public static class BundleParser
    {
        static readonly Regex Series = new Regex(@"(\d{4})", RegexOptions.Compiled);

        public static BundleInfo Read(string packageContents)
        {
            var info = new BundleInfo();
            XDocument doc;
            try
            {
                doc = XmlFile.Load(packageContents);
            }
            catch (Exception ex) when (ex is XmlException || ex is IOException || ex is UnauthorizedAccessException)
            {
                info.Problem = "Could not read " + packageContents + ": " + ex.Message;
                return info;
            }

            string bundleDir = Path.GetDirectoryName(packageContents);
            XElement root = doc.Root;
            info.Name = Attr(root, "Name");
            info.Vendor = Attr(Child(root, "CompanyDetails"), "Name") ?? Attr(root, "Author");
            XElement packageRequirements = Child(root, "RuntimeRequirements");

            var byPath = new Dictionary<string, BundleModule>(StringComparer.OrdinalIgnoreCase);
            foreach (XElement components in root.Elements().Where(e => Is(e, "Components")))
            {
                XElement req = Child(components, "RuntimeRequirements") ?? packageRequirements;
                if (req == null || (Attr(req, "Platform") ?? "").IndexOf("Revit", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                int? min = Year(Attr(req, "SeriesMin"));
                int? max = Year(Attr(req, "SeriesMax"));

                foreach (XElement entry in components.Elements().Where(e => Is(e, "ComponentEntry")))
                {
                    string module = Attr(entry, "ModuleName");
                    if (module == null || module.Contains("$(")
                        || !module.EndsWith(".addin", StringComparison.OrdinalIgnoreCase))
                        continue;
                    string path;
                    try
                    {
                        path = Path.GetFullPath(Path.Combine(bundleDir, module.Replace('/', '\\')));
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
                    {
                        continue;
                    }

                    if (!byPath.TryGetValue(path, out BundleModule m))
                    {
                        m = new BundleModule { ModulePath = path, AppName = Attr(entry, "AppName") };
                        byPath[path] = m;
                        info.Modules.Add(m);
                    }
                    AddYears(m, min, max);
                }
            }
            return info;
        }

        /// <summary>"R2024" or "R2024.1" -> 2024. AutoCAD's "R23.0" -> null.</summary>
        public static int? Year(string series)
        {
            if (string.IsNullOrWhiteSpace(series))
                return null;
            Match m = Series.Match(series);
            return m.Success ? int.Parse(m.Groups[1].Value) : (int?)null;
        }

        static void AddYears(BundleModule m, int? min, int? max)
        {
            if (min == null)
                return;
            if (max == null)
                m.OpenEnded = true;
            int last = max ?? min.Value;
            // A malformed range must not create thousands of years.
            if (last < min.Value || last - min.Value > 30)
                last = min.Value;
            for (int y = min.Value; y <= last; y++)
                if (!m.Years.Contains(y))
                    m.Years.Add(y);
            m.Years.Sort();
        }

        static XElement Child(XElement parent, string name) =>
            parent?.Elements().FirstOrDefault(e => Is(e, name));

        static string Attr(XElement e, string name)
        {
            string value = (string)e?.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        static bool Is(XElement e, string name) => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);
    }
}
