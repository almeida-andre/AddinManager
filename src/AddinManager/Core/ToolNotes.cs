using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Grid.AddinManager.Core
{
    /// <summary>What the user wrote about a tool: a note, tags and a star. Kept by tool key, so it survives new Revit versions.</summary>
    [DataContract]
    public sealed class ToolNote
    {
        /// <summary><see cref="ToolEntry.Key"/>.</summary>
        [DataMember(Order = 1)] public string Key { get; set; }

        /// <summary>For people reading the file; not used to match.</summary>
        [DataMember(Order = 2)] public string Name { get; set; }

        [DataMember(Order = 3)] public string Note { get; set; }

        /// <summary>Comma-separated, as typed ("sheets, favorite").</summary>
        [DataMember(Order = 4)] public string Tags { get; set; }

        [DataMember(Order = 5)] public bool Favorite { get; set; }

        public bool IsEmpty => string.IsNullOrWhiteSpace(Note) && string.IsNullOrWhiteSpace(Tags) && !Favorite;

        /// <summary>"sheets, favorite" → ["sheets", "favorite"], trimmed, without duplicates.</summary>
        public static List<string> SplitTags(string tags) =>
            (tags ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim()).Where(t => t.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    [DataContract]
    sealed class ToolNoteFile
    {
        [DataMember(Order = 1)] public int Version { get; set; } = 1;
        [DataMember(Order = 2)] public List<ToolNote> Notes { get; set; } = new List<ToolNote>();
    }

    /// <summary>Notes saved as JSON next to the profiles (DataContractJsonSerializer: part of .NET, no extra DLL).</summary>
    public sealed class ToolNoteStore
    {
        public ToolNoteStore(string file)
        {
            File = file;
        }

        public string File { get; }

        /// <summary>Notes by key. Empty when the file does not exist yet.</summary>
        public Dictionary<string, ToolNote> Load()
        {
            var result = new Dictionary<string, ToolNote>(StringComparer.Ordinal);
            if (!System.IO.File.Exists(File))
                return result;
            using (FileStream fs = System.IO.File.OpenRead(File))
            {
                var data = (ToolNoteFile)new DataContractJsonSerializer(typeof(ToolNoteFile)).ReadObject(fs);
                foreach (ToolNote n in data?.Notes ?? new List<ToolNote>())
                    if (!string.IsNullOrEmpty(n?.Key) && !n.IsEmpty)
                        result[n.Key] = n;
            }
            return result;
        }

        /// <summary>Empty notes are dropped. Writes a temporary file first, then replaces the old one.</summary>
        public void Save(IEnumerable<ToolNote> notes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            var data = new ToolNoteFile
            {
                Notes = notes.Where(n => n != null && !n.IsEmpty).OrderBy(n => n.Key, StringComparer.Ordinal).ToList(),
            };
            string temp = File + ".tmp";
            using (FileStream fs = System.IO.File.Create(temp))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, false, true))
            {
                new DataContractJsonSerializer(typeof(ToolNoteFile)).WriteObject(writer, data);
                writer.Flush();
            }
            if (System.IO.File.Exists(File))
                System.IO.File.Delete(File);
            System.IO.File.Move(temp, File);
        }
    }
}
