using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Grid.AddinManager.Core
{
    /// <summary>A pyRevit extension folder (X.extension) and whether pyRevit loads it.</summary>
    public sealed class PyRevitExtension
    {
        /// <summary>Folder name without ".extension" ("pyrevit-GRIDLab", "pyRevitTools").</summary>
        public string Name { get; set; }
        public string Folder { get; set; }

        /// <summary>Turned off in pyRevit's Extensions manager ("disabled = true" in pyRevit_config.ini).</summary>
        public bool Disabled { get; set; }

        public List<PyRevitTool> Tools { get; } = new List<PyRevitTool>();
    }

    /// <summary>A button bundle found in an extension's folders (it may not be on the ribbon if the extension is off).</summary>
    public sealed class PyRevitTool
    {
        public string Tab { get; set; }
        public string Panel { get; set; }
        public string Group { get; set; }
        public string Name { get; set; }
        public string ToolTip { get; set; }
        public string BundleFolder { get; set; }
        public string IconFile { get; set; }
    }

    /// <summary>
    /// Reads pyRevit extensions from their folders, without Revit: X.extension\Y.tab\Z.panel\(buttons, pull-downs, stacks).
    /// Titles and tooltips come from bundle.yaml, else from script.py (__title__, __doc__ or the module docstring), else
    /// the folder name. Good enough for a catalog; pyRevit itself has more rules (layout order, smart buttons).
    /// </summary>
    public static class PyRevitScanner
    {
        static readonly string[] ButtonTypes =
        {
            ".pushbutton", ".smartbutton", ".urlbutton", ".invokebutton", ".linkbutton", ".contentbutton", ".panelbutton",
            ".nobutton",
        };

        static readonly string[] GroupTypes = { ".pulldown", ".splitbutton", ".splitpushbutton" };

        /// <summary>
        /// The folders pyRevit looks in on this computer: each clone's built-in extensions, the default user folder and
        /// the extra folders listed in pyRevit_config.ini ([core] userextensions).
        /// </summary>
        public static List<string> RootsForThisMachine(out string configFile)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            configFile = Path.Combine(appData, @"pyRevit\pyRevit_config.ini");
            var roots = new List<string>
            {
                Path.Combine(appData, @"pyRevit-Master\extensions"),
                Path.Combine(programData, @"pyRevit-Master\extensions"),
                Path.Combine(appData, @"pyRevit\Extensions"),
            };
            if (File.Exists(configFile))
                roots.AddRange(ReadUserExtensions(SafeRead(configFile)));
            return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Every extension under <paramref name="roots"/>; on/off from the pyRevit config text.</summary>
        public static List<PyRevitExtension> Scan(IEnumerable<string> roots, string configText)
        {
            HashSet<string> disabled = ReadDisabled(configText ?? "");
            var result = new List<PyRevitExtension>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                if (!Directory.Exists(root))
                    continue;
                IEnumerable<string> folders = root.EndsWith(".extension", StringComparison.OrdinalIgnoreCase)
                    ? new[] { root }
                    : SafeDirs(root).Where(d => d.EndsWith(".extension", StringComparison.OrdinalIgnoreCase));
                foreach (string folder in folders)
                {
                    string name = Stem(folder);
                    if (!seen.Add(name)) // the first root wins, as in pyRevit
                        continue;
                    var ext = new PyRevitExtension { Name = name, Folder = folder, Disabled = disabled.Contains(name + ".extension") };
                    ReadExtension(ext);
                    result.Add(ext);
                }
            }
            return result;
        }

        static void ReadExtension(PyRevitExtension ext)
        {
            foreach (string tab in SafeDirs(ext.Folder).Where(d => d.EndsWith(".tab", StringComparison.OrdinalIgnoreCase)))
            {
                string tabTitle = Title(tab);
                foreach (string panel in SafeDirs(tab).Where(d => d.EndsWith(".panel", StringComparison.OrdinalIgnoreCase)))
                {
                    string panelTitle = Title(panel);
                    foreach (string item in SafeDirs(panel))
                        ReadItem(ext, item, tabTitle, panelTitle, null);
                }
            }
        }

        static void ReadItem(PyRevitExtension ext, string folder, string tab, string panel, string group)
        {
            string type = Path.GetExtension(folder).ToLowerInvariant();
            if (type == ".stack")
            {
                foreach (string child in SafeDirs(folder))
                    ReadItem(ext, child, tab, panel, group);
            }
            else if (GroupTypes.Contains(type))
            {
                string title = Title(folder);
                foreach (string child in SafeDirs(folder))
                    ReadItem(ext, child, tab, panel, title);
            }
            else if (ButtonTypes.Contains(type))
            {
                ReadBundle(folder, out string title, out string tip);
                ext.Tools.Add(new PyRevitTool
                {
                    Tab = tab,
                    Panel = panel,
                    Group = group,
                    Name = title ?? Stem(folder),
                    ToolTip = tip,
                    BundleFolder = folder,
                    IconFile = Icon(folder),
                });
            }
        }

        /// <summary>Title shown on the ribbon: bundle.yaml title, else the folder name without its type.</summary>
        static string Title(string folder)
        {
            ReadBundle(folder, out string title, out _);
            return title ?? Stem(folder);
        }

        static void ReadBundle(string folder, out string title, out string tip)
        {
            title = null;
            tip = null;
            string yaml = Path.Combine(folder, "bundle.yaml");
            if (File.Exists(yaml))
            {
                string text = SafeRead(yaml);
                title = OneLine(YamlValue(text, "title"));
                tip = YamlValue(text, "tooltip");
            }
            if (title != null && tip != null)
                return;
            string script = Path.Combine(folder, "script.py");
            if (!File.Exists(script))
                return;
            string code = SafeRead(script, 16000);
            title = title ?? OneLine(PythonString(code, "__title__"));
            tip = tip ?? PythonString(code, "__doc__") ?? ModuleDocstring(code);
        }

        static string Icon(string folder)
        {
            foreach (string name in new[] { "icon.png", "icon.light.png", "icon.dark.png" })
            {
                string file = Path.Combine(folder, name);
                if (File.Exists(file))
                    return file;
            }
            return null;
        }

        // ---------------------------------------------------------------- a small part of YAML

        /// <summary>
        /// A top-level key's text: "key: value", "key: |" or "key: &gt;" with an indented block, or a block of
        /// localized values ("en_us: ...") where English wins, then the first one.
        /// </summary>
        public static string YamlValue(string yaml, string key)
        {
            string[] lines = (yaml ?? "").Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = Regex.Match(lines[i], "^" + Regex.Escape(key) + @"\s*:\s*(.*)$");
                if (!m.Success)
                    continue;
                string value = m.Groups[1].Value.Trim();
                List<string> block = new List<string>();
                for (int j = i + 1; j < lines.Length; j++)
                {
                    if (lines[j].Trim().Length > 0 && !char.IsWhiteSpace(lines[j][0]))
                        break;
                    block.Add(lines[j]);
                }
                while (block.Count > 0 && block[block.Count - 1].Trim().Length == 0)
                    block.RemoveAt(block.Count - 1);

                if (value.StartsWith("|", StringComparison.Ordinal) || value.StartsWith(">", StringComparison.Ordinal))
                {
                    List<string> body = Dedent(block);
                    string text = value.StartsWith(">", StringComparison.Ordinal)
                        ? Regex.Replace(string.Join("\n", body), @"(?<!\n)\n(?!\n)", " ")
                        : string.Join("\n", body);
                    return Empty(text);
                }
                if (value.Length > 0)
                    return Empty(Unquote(value));

                // Localized: "  en_us: Title" lines.
                string first = null;
                foreach (string line in block)
                {
                    Match lm = Regex.Match(line, @"^\s+([A-Za-z_]+)\s*:\s*(.*)$");
                    if (!lm.Success)
                        continue;
                    string v = Unquote(lm.Groups[2].Value.Trim());
                    if (lm.Groups[1].Value.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                        return Empty(v);
                    first = first ?? v;
                }
                if (first != null)
                    return Empty(first);
                return Empty(string.Join("\n", Dedent(block)));
            }
            return null;
        }

        static List<string> Dedent(List<string> block)
        {
            int indent = block.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
            return block.Select(l => l.Length >= indent ? l.Substring(indent).TrimEnd() : l.Trim()).ToList();
        }

        static string Unquote(string value)
        {
            if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
            {
                string inner = value.Substring(1, value.Length - 2);
                return value[0] == '"' ? inner.Replace("\\n", "\n").Replace("\\\"", "\"") : inner.Replace("''", "'");
            }
            return value;
        }

        // ---------------------------------------------------------------- script.py

        /// <summary>__title__ = "..." / '...' / """...""" (first match).</summary>
        public static string PythonString(string code, string name)
        {
            Match m = Regex.Match(code ?? "", @"^" + Regex.Escape(name) + @"\s*=\s*[uUrR]?(""""""|'''|""|')(.*?)\1",
                RegexOptions.Multiline | RegexOptions.Singleline);
            return m.Success ? Empty(m.Groups[2].Value.Replace("\\n", "\n")) : null;
        }

        /// <summary>The docstring: the first statement of the file, when it is a triple-quoted string.</summary>
        public static string ModuleDocstring(string code)
        {
            // Atomic group with disjoint alternatives: leading blank lines never backtrack (no exponential time).
            Match m = Regex.Match(code ?? "", @"\A(?>(?:[ \t]*#[^\n]*\n|\s)*)[uUrR]?(""""""|''')(.*?)\1", RegexOptions.Singleline);
            return m.Success ? Empty(m.Groups[2].Value.Trim()) : null;
        }

        // ---------------------------------------------------------------- pyRevit_config.ini

        /// <summary>[core] userextensions = ["C:\\a", "C:\\b"].</summary>
        public static List<string> ReadUserExtensions(string ini)
        {
            Match m = Regex.Match(ini ?? "", @"^userextensions\s*=\s*\[(.*?)\]", RegexOptions.Multiline | RegexOptions.Singleline);
            if (!m.Success)
                return new List<string>();
            return Regex.Matches(m.Groups[1].Value, "\"((?:[^\"\\\\]|\\\\.)*)\"").Cast<Match>()
                .Select(x => x.Groups[1].Value.Replace("\\\\", "\\")).Where(p => p.Length > 0).ToList();
        }

        /// <summary>Sections "[X.extension]" with "disabled = true".</summary>
        public static HashSet<string> ReadDisabled(string ini)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string section = null;
            foreach (string raw in (ini ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                    section = line.Substring(1, line.Length - 2);
                else if (section != null && section.EndsWith(".extension", StringComparison.OrdinalIgnoreCase)
                         && Regex.IsMatch(line, @"^disabled\s*=\s*true$", RegexOptions.IgnoreCase))
                    set.Add(section);
            }
            return set;
        }

        // ---------------------------------------------------------------- files

        static string Stem(string folder) => Path.GetFileNameWithoutExtension(folder.TrimEnd('\\', '/'));

        static string OneLine(string text) => text == null ? null : Empty(Regex.Replace(text, @"\s+", " "));

        static string Empty(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        static IEnumerable<string> SafeDirs(string folder)
        {
            try
            {
                return Directory.GetDirectories(folder).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return new string[0];
            }
        }

        /// <summary>UTF-8 (pyRevit's encoding), at most <paramref name="max"/> characters. Empty if unreadable.</summary>
        static string SafeRead(string file, int max = 200000)
        {
            try
            {
                string text = File.ReadAllText(file, Encoding.UTF8);
                return text.Length > max ? text.Substring(0, max) : text;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return "";
            }
        }
    }
}
