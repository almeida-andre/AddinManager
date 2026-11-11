using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Grid.AddinManager.Core
{
    /// <summary>
    /// What Revit itself records about its add-ins: since Revit 2025, its Add-Ins Manager (Manage tab) writes
    /// %AppData%\Autodesk\Revit\Autodesk Revit &lt;year&gt;\AddinsData\AddInsSettings.json after each start, with every
    /// application's load time in milliseconds, its short vendor id and whether it is disabled there. Revit 2024 and
    /// older write nothing, so their add-ins get no load time. The file is only read, never changed.
    /// </summary>
    public sealed class RevitAddinsData
    {
        readonly string _root;
        readonly Dictionary<int, YearRecords> _cache = new Dictionary<int, YearRecords>();

        /// <param name="revitAppData">The folder holding "Autodesk Revit &lt;year&gt;" (%AppData%\Autodesk\Revit).</param>
        public RevitAddinsData(string revitAppData)
        {
            _root = revitAppData;
        }

        public static RevitAddinsData ForThisMachine() => new RevitAddinsData(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Autodesk\Revit"));

        /// <summary>Forget what was read: Revit may have started since (each scan calls this).</summary>
        public void Reset() => _cache.Clear();

        public string FileFor(int year) =>
            Path.Combine(_root, "Autodesk Revit " + year, "AddinsData", "AddInsSettings.json");

        /// <summary>Records of one Revit version, or null when it has none (not installed, 2024 or older, unreadable).</summary>
        public YearRecords Read(int year)
        {
            if (_cache.TryGetValue(year, out YearRecords cached))
                return cached;
            YearRecords records = null;
            string file = FileFor(year);
            try
            {
                if (File.Exists(file))
                {
                    // Revit may be writing it: share everything.
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var data = (SettingsFile)new DataContractJsonSerializer(typeof(SettingsFile)).ReadObject(fs);
                        records = new YearRecords(year, data?.DisableAllAddIns ?? false, File.GetLastWriteTime(file));
                        foreach (ItemSetting item in data?.AddInItemSettings ?? new List<ItemSetting>())
                            if (!string.IsNullOrWhiteSpace(item?.Guid))
                                records.ById[item.Guid.Trim('{', '}', ' ')] = item;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                                       || ex is SerializationException || ex is InvalidCastException
                                       || ex is System.Xml.XmlException)
            {
                records = null; // a damaged file only costs the load times
            }
            _cache[year] = records;
            return records;
        }

        /// <summary>Versions whose Add-Ins Manager has "disable all add-ins" on, among those given.</summary>
        public List<int> YearsWithAllDisabled(IEnumerable<int> years) =>
            years.Distinct().Where(y => Read(y)?.DisableAll == true).OrderBy(y => y).ToList();

        /// <summary>
        /// Fills load time and "disabled in Revit" on each entry, from the newest of its Revit versions that has a record of
        /// any of its applications.
        /// </summary>
        public void Annotate(IEnumerable<AddinEntry> entries)
        {
            foreach (AddinEntry entry in entries)
            {
                foreach (int year in entry.Years.OrderByDescending(y => y))
                {
                    YearRecords records = Read(year);
                    if (records == null)
                        continue;
                    var found = new List<KeyValuePair<AddinPart, ItemSetting>>();
                    foreach (AddinPart part in entry.Parts)
                        if (records.ById.TryGetValue(part.Id, out ItemSetting item))
                            found.Add(new KeyValuePair<AddinPart, ItemSetting>(part, item));
                    if (found.Count == 0)
                        continue;
                    entry.LoadTimeMs = found.Sum(f => f.Value.LoadTime);
                    entry.LoadTimeYear = year;
                    entry.LoadTimeMeasured = records.Written;
                    entry.DisabledInRevit = found.Any(f => f.Value.Disabled);
                    entry.LoadTimeParts = found.Count > 1
                        ? found.Select(f => (string.IsNullOrEmpty(f.Key.Name) ? f.Value.Name : f.Key.Name) + ": " + FormatSeconds(f.Value.LoadTime)).ToArray()
                        : new string[0];
                    break;
                }
            }
        }

        /// <summary>"15.5 s", "3.58 s", "0.64 s", "&lt;0.01 s".</summary>
        public static string FormatSeconds(double ms)
        {
            double s = ms / 1000.0;
            if (s < 0.005)
                return "<0.01 s";
            return s.ToString(s >= 10 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + " s";
        }

        public sealed class YearRecords
        {
            public YearRecords(int year, bool disableAll, DateTime written)
            {
                Year = year;
                DisableAll = disableAll;
                Written = written;
            }

            public int Year { get; }
            public bool DisableAll { get; }
            public DateTime Written { get; }
            public Dictionary<string, ItemSetting> ById { get; } = new Dictionary<string, ItemSetting>(StringComparer.OrdinalIgnoreCase);
        }

        [DataContract]
        sealed class SettingsFile
        {
            [DataMember(Name = "DisableAllAddIns")] public bool DisableAllAddIns { get; set; }
            [DataMember(Name = "AddInItemSettings")] public List<ItemSetting> AddInItemSettings { get; set; }
        }

        [DataContract]
        public sealed class ItemSetting
        {
            [DataMember(Name = "Disabled")] public bool Disabled { get; set; }
            [DataMember(Name = "GUID")] public string Guid { get; set; }
            [DataMember(Name = "LoadTime")] public double LoadTime { get; set; }
            [DataMember(Name = "Name")] public string Name { get; set; }
            [DataMember(Name = "Vendor")] public string Vendor { get; set; }
        }
    }
}
