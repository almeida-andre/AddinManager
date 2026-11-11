using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Grid.AddinManager.Core
{
    /// <summary>What the list shows from one .addin file.</summary>
    public sealed class ManifestInfo
    {
        public string Name { get; set; }

        /// <summary>Short vendor id (&lt;VendorId&gt;: "ADSK", "eirannejad"), as Revit's own Add-Ins Manager shows it.</summary>
        public string VendorId { get; set; }

        /// <summary>&lt;VendorDescription&gt; in full ("Autodesk, www.autodesk.com").</summary>
        public string VendorDescription { get; set; }

        public string Kind { get; set; }
        public List<string> Assemblies { get; } = new List<string>();

        /// <summary>Every &lt;AddIn&gt; entry: its id is how Revit records its load time.</summary>
        public List<AddinPart> Parts { get; } = new List<AddinPart>();

        /// <summary>Why the file could not be read, or null.</summary>
        public string Problem { get; set; }
    }

    /// <summary>One &lt;AddIn&gt; entry of a manifest.</summary>
    public sealed class AddinPart
    {
        public AddinPart(string id, string name, string type)
        {
            Id = id;
            Name = name;
            Type = type;
        }

        /// <summary>The &lt;AddInId&gt; GUID, without braces.</summary>
        public string Id { get; }
        public string Name { get; }
        public string Type { get; }
    }

    /// <summary>
    /// Reads a Revit .addin manifest:
    /// &lt;RevitAddIns&gt;&lt;AddIn Type="Application|DBApplication|Command"&gt;&lt;Name/&gt; or &lt;Text/&gt;,
    /// &lt;Assembly/&gt;, &lt;VendorId/&gt;, &lt;VendorDescription/&gt;...
    /// Element names are matched ignoring case: some vendors write them differently and Revit still loads them.
    /// </summary>
    public static class ManifestParser
    {
        public static ManifestInfo Read(string file)
        {
            var info = new ManifestInfo();
            XDocument doc;
            try
            {
                doc = XmlFile.Load(file);
            }
            catch (Exception ex) when (ex is XmlException || ex is IOException || ex is UnauthorizedAccessException)
            {
                info.Problem = "The manifest could not be read: " + ex.Message;
                return info;
            }

            string dir = Path.GetDirectoryName(file);
            int apps = 0, dbApps = 0, commands = 0;
            string appName = null, commandName = null;
            foreach (XElement addin in doc.Descendants().Where(e => Is(e, "AddIn")))
            {
                string type = ((string)addin.Attributes().FirstOrDefault(a => Is(a.Name, "Type")) ?? "").Trim();
                string name = Child(addin, "Name");
                if (type.Equals("Command", StringComparison.OrdinalIgnoreCase))
                {
                    commands++;
                    // A command's label is its <Text>; <Name> is optional.
                    commandName = commandName ?? First(Child(addin, "Text"), name);
                }
                else
                {
                    if (type.Equals("DBApplication", StringComparison.OrdinalIgnoreCase))
                        dbApps++;
                    else
                        apps++;
                    appName = appName ?? name;
                }

                info.VendorId = info.VendorId ?? Child(addin, "VendorId");
                info.VendorDescription = info.VendorDescription ?? Child(addin, "VendorDescription");

                // <AddInId> (older manifests: <ClientId>) is the GUID Revit keys its own records by.
                string id = First(Child(addin, "AddInId"), Child(addin, "ClientId"));
                if (id != null)
                    info.Parts.Add(new AddinPart(id.Trim('{', '}', ' '), First(name, Child(addin, "Text")) ?? "", type));

                string assembly = Child(addin, "Assembly");
                if (assembly != null)
                {
                    string full = Resolve(dir, assembly);
                    if (full != null && !info.Assemblies.Contains(full, StringComparer.OrdinalIgnoreCase))
                        info.Assemblies.Add(full);
                }
            }

            info.Name = First(appName, commandName);
            info.Kind = Describe(apps, dbApps, commands);
            if (apps + dbApps + commands == 0)
                info.Problem = "The manifest has no <AddIn> entry.";
            return info;
        }

        /// <summary>"Application", "Command", "Application + 3 commands", "2 applications"...</summary>
        public static string Describe(int apps, int dbApps, int commands)
        {
            var parts = new List<string>();
            if (apps > 0)
                parts.Add(apps == 1 ? "application" : apps + " applications");
            if (dbApps > 0)
                parts.Add(dbApps == 1 ? "DB application" : dbApps + " DB applications");
            if (commands > 0)
                parts.Add(commands == 1 ? "command" : commands + " commands");
            if (parts.Count == 0)
                return "";
            string text = string.Join(" + ", parts);
            return char.ToUpperInvariant(text[0]) + text.Substring(1);
        }

        /// <summary>
        /// Assembly path from the manifest: relative paths are relative to the manifest's folder, as Revit reads them.
        /// Null when the text is not a valid path.
        /// </summary>
        public static string Resolve(string manifestDir, string assembly)
        {
            try
            {
                string text = assembly.Trim().Trim('"');
                if (text.Length == 0)
                    return null;
                return Path.GetFullPath(Path.IsPathRooted(text) ? text : Path.Combine(manifestDir, text));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }
        }

        /// <summary>"Autodesk, www.autodesk.com" -> "Autodesk".</summary>
        public static string FirstPart(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            string first = text.Split(',')[0].Trim();
            return first.Length > 0 ? first : text.Trim();
        }

        static string Child(XElement parent, string name)
        {
            string value = parent.Elements().FirstOrDefault(e => Is(e, name))?.Value;
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        static string First(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

        static bool Is(XElement e, string name) => Is(e.Name, name);

        static bool Is(XName xname, string name) => string.Equals(xname.LocalName, name, StringComparison.OrdinalIgnoreCase);
    }
}
