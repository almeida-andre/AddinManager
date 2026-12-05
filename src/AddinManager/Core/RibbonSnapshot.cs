using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace Grid.AddinManager.Core
{
    /// <summary>
    /// The add-in tools on one Revit version's ribbon, as Revit itself built it. Written inside Revit by the GRID C# button
    /// (its first idle moment after startup, and again each time the button is clicked), read by the desktop app's Tools tab.
    /// This file is compiled into both: keep it free of WPF and Revit types.
    /// </summary>
    [DataContract]
    public sealed class RibbonSnapshot
    {
        [DataMember(Order = 1)] public int Version { get; set; } = 1;
        [DataMember(Order = 2)] public int Year { get; set; }

        /// <summary>Local time, "yyyy-MM-dd HH:mm:ss".</summary>
        [DataMember(Order = 3)] public string Captured { get; set; }

        /// <summary>"26.5.10.38".</summary>
        [DataMember(Order = 4)] public string RevitBuild { get; set; }

        [DataMember(Order = 5)] public List<RibbonTool> Tools { get; set; } = new List<RibbonTool>();
    }

    /// <summary>One clickable add-in button: a plain button, or an item inside a split button or pull-down.</summary>
    [DataContract]
    public sealed class RibbonTool
    {
        /// <summary>Tab title as shown ("GRIDLab", "Add-Ins").</summary>
        [DataMember(Order = 1)] public string Tab { get; set; }

        /// <summary>Panel title as shown ("Compatibilização").</summary>
        [DataMember(Order = 2)] public string Panel { get; set; }

        /// <summary>Label of the split button or pull-down holding it, or null for a plain button.</summary>
        [DataMember(Order = 3)] public string Group { get; set; }

        /// <summary>Button label, line breaks turned into spaces.</summary>
        [DataMember(Order = 4)] public string Name { get; set; }

        /// <summary>Tooltip text as the add-in wrote it (pyRevit's "Bundle Name" footer included; see <see cref="ToolText"/>).</summary>
        [DataMember(Order = 5)] public string ToolTip { get; set; }

        /// <summary>Extended tooltip (the part shown after hovering longer), when it is text.</summary>
        [DataMember(Order = 6)] public string LongToolTip { get; set; }

        /// <summary>Full path of the DLL behind the button (from the Revit API), or null when Revit does not say.</summary>
        [DataMember(Order = 7)] public string Assembly { get; set; }

        [DataMember(Order = 8)] public string ClassName { get; set; }

        /// <summary>Revit's internal id of the button ("CustomCtrl_%CustomCtrl_%GRIDLab%ADG%DoorPanel").</summary>
        [DataMember(Order = 9)] public string CommandId { get; set; }

        /// <summary>File name of the 32 x 32 PNG in <see cref="RibbonFiles.IconFolder"/>, or null.</summary>
        [DataMember(Order = 10)] public string Icon { get; set; }

        /// <summary>
        /// <see cref="RibbonFiles.ToolKey"/>, with a suffix when another button has the same labels. Null in snapshots
        /// saved before it existed: then the key is built from the labels.
        /// </summary>
        [DataMember(Order = 11)] public string Key { get; set; }
    }

    /// <summary>Where the snapshots live, and reading and writing them (JSON, no extra DLL).</summary>
    public static class RibbonFiles
    {
        public static string DefaultFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Grid\AddinManager\ribbon");

        public static string IconFolder(string folder) => Path.Combine(folder, "icons");

        public static string FileFor(string folder, int year) => Path.Combine(folder, "ribbon-" + year + ".json");

        /// <summary>Same tool, same key in every Revit version: tab, panel, group and name, ignoring case and spacing.</summary>
        public static string ToolKey(string tab, string panel, string group, string name) =>
            string.Join("|", Norm(tab), Norm(panel), Norm(group), Norm(name));

        /// <summary>Icon file for a tool key: 16 hex characters of its SHA-1, so any label is a valid file name.</summary>
        public static string IconName(string key)
        {
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                var sb = new StringBuilder();
                for (int i = 0; i < 8; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.Append(".png").ToString();
            }
        }

        /// <summary>Lower case, line breaks and repeated spaces collapsed.</summary>
        public static string Norm(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            var sb = new StringBuilder(text.Length);
            bool space = false;
            foreach (char c in text.Trim())
            {
                if (char.IsWhiteSpace(c))
                {
                    if (!space)
                        sb.Append(' ');
                    space = true;
                }
                else
                {
                    sb.Append(char.ToLowerInvariant(c));
                    space = false;
                }
            }
            return sb.ToString();
        }

        public static RibbonSnapshot Load(string file)
        {
            using (FileStream fs = File.OpenRead(file))
            {
                var snapshot = (RibbonSnapshot)new DataContractJsonSerializer(typeof(RibbonSnapshot)).ReadObject(fs);
                if (snapshot != null && snapshot.Tools == null)
                    snapshot.Tools = new List<RibbonTool>();
                return snapshot;
            }
        }

        /// <summary>Writes a temporary file first, then replaces the old one: a crash never leaves half a file.</summary>
        public static void Save(RibbonSnapshot snapshot, string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = TempFor(file);
            using (FileStream fs = File.Create(temp))
            using (XmlDictionaryWriterHolder writer = new XmlDictionaryWriterHolder(fs))
                new DataContractJsonSerializer(typeof(RibbonSnapshot)).WriteObject(writer.Writer, snapshot);
            ReplaceWith(temp, file);
        }

        /// <summary>A temporary name next to the file, unique, so two writers (two Revit sessions) never share one.</summary>
        public static string TempFor(string file) => file + "." + Guid.NewGuid().ToString("N") + ".tmp";

        /// <summary>
        /// Puts <paramref name="temp"/> in place of <paramref name="file"/> in one step (File.Replace when the file exists),
        /// so a reader never finds it missing. The temporary file is removed if anything fails.
        /// </summary>
        public static void ReplaceWith(string temp, string file)
        {
            try
            {
                if (File.Exists(file))
                    File.Replace(temp, file, null);
                else
                    File.Move(temp, file);
            }
            finally
            {
                try
                {
                    if (File.Exists(temp))
                        File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                }
            }
        }

        /// <summary>Indented UTF-8 JSON, so the file is readable by people too.</summary>
        sealed class XmlDictionaryWriterHolder : IDisposable
        {
            public XmlDictionaryWriterHolder(Stream stream)
            {
                Writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, false, true);
            }

            public System.Xml.XmlDictionaryWriter Writer { get; }

            public void Dispose()
            {
                Writer.Flush();
                Writer.Dispose();
            }
        }
    }
}
