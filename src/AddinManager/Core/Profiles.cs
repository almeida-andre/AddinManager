using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Grid.AddinManager.Core
{
    /// <summary>A named set of on/off states, saved from the rows shown in the window.</summary>
    [DataContract]
    public sealed class Profile
    {
        [DataMember(Order = 1)] public string Name { get; set; }
        [DataMember(Order = 2)] public string Saved { get; set; }
        [DataMember(Order = 3)] public List<ProfileItem> Items { get; set; } = new List<ProfileItem>();

        public int OnCount => Items.Count(i => i.On);

        /// <summary>"12 add-ins (8 on) · 2026-11-11 10:15".</summary>
        public string Summary => Items.Count + (Items.Count == 1 ? " add-in" : " add-ins") + " (" + OnCount + " on) · " + Saved;
    }

    [DataContract]
    public sealed class ProfileItem
    {
        /// <summary><see cref="AddinEntry.Key"/>: root label + relative path, so the item survives on/off renames.</summary>
        [DataMember(Order = 1)] public string Key { get; set; }
        [DataMember(Order = 2)] public bool On { get; set; }

        /// <summary>For people reading the file; not used to match.</summary>
        [DataMember(Order = 3)] public string Name { get; set; }
        [DataMember(Order = 4)] public string Year { get; set; }
    }

    [DataContract]
    sealed class ProfileFile
    {
        [DataMember(Order = 1)] public int Version { get; set; } = 1;
        [DataMember(Order = 2)] public List<Profile> Profiles { get; set; } = new List<Profile>();
    }

    /// <summary>Changes a profile asks for, compared with what is on disk now.</summary>
    public sealed class ProfileDiff
    {
        public List<StagedChange> Changes { get; } = new List<StagedChange>();

        /// <summary>Items of the profile found among the add-ins installed now.</summary>
        public int Matched { get; set; }

        /// <summary>Items of the profile no longer installed (left alone).</summary>
        public int NotInstalled { get; set; }
    }

    public static class ProfileLogic
    {
        /// <summary>A profile with the given on/off state of each add-in (what the switches show, pending changes included).</summary>
        public static Profile Capture(string name, IEnumerable<KeyValuePair<AddinEntry, bool>> states, DateTime now)
        {
            var profile = new Profile { Name = name.Trim(), Saved = now.ToString("yyyy-MM-dd HH:mm") };
            foreach (var s in states)
                profile.Items.Add(new ProfileItem { Key = s.Key.Key, On = s.Value, Name = s.Key.Name, Year = s.Key.YearLabel });
            return profile;
        }

        /// <summary>
        /// What applying the profile changes. A Duplicate in the profile is always resolved toward the profile's state.
        /// Add-ins not in the profile are not touched.
        /// </summary>
        public static ProfileDiff Compare(Profile profile, IEnumerable<AddinEntry> entries)
        {
            var byKey = new Dictionary<string, AddinEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (AddinEntry e in entries)
                byKey[e.Key] = e;
            var diff = new ProfileDiff();
            foreach (ProfileItem item in profile.Items)
            {
                if (!byKey.TryGetValue(item.Key, out AddinEntry entry))
                {
                    diff.NotInstalled++;
                    continue;
                }
                diff.Matched++;
                if (entry.State == AddinState.Duplicate || entry.IsLoaded != item.On)
                    diff.Changes.Add(new StagedChange(entry, item.On));
            }
            return diff;
        }
    }

    /// <summary>Profiles saved as JSON (DataContractJsonSerializer: part of .NET, no extra DLL).</summary>
    public sealed class ProfileStore
    {
        public ProfileStore(string file)
        {
            File = file;
        }

        public string File { get; }

        /// <summary>Saved profiles, sorted by name. Empty when the file does not exist yet.</summary>
        public List<Profile> Load()
        {
            if (!System.IO.File.Exists(File))
                return new List<Profile>();
            using (FileStream fs = System.IO.File.OpenRead(File))
            {
                var data = (ProfileFile)new DataContractJsonSerializer(typeof(ProfileFile)).ReadObject(fs);
                return (data?.Profiles ?? new List<Profile>())
                    .Where(p => !string.IsNullOrWhiteSpace(p?.Name))
                    .Select(p => { p.Items = p.Items ?? new List<ProfileItem>(); return p; })
                    .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
        }

        /// <summary>Writes a temporary file first, then replaces the old one: a crash never leaves half a file.</summary>
        public void Save(IEnumerable<Profile> profiles)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File));
            var data = new ProfileFile { Profiles = profiles.ToList() };
            string temp = File + ".tmp";
            using (FileStream fs = System.IO.File.Create(temp))
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(fs, Encoding.UTF8, false, true))
            {
                new DataContractJsonSerializer(typeof(ProfileFile)).WriteObject(writer, data);
                writer.Flush();
            }
            if (System.IO.File.Exists(File))
                System.IO.File.Delete(File);
            System.IO.File.Move(temp, File);
        }
    }
}
