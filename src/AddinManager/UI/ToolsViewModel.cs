using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.UI
{
    public enum ToolShow { All, Favorites, WithNotes, Available, Off, NotOnRibbon }

    /// <summary>
    /// The Tools tab: every add-in tool on the Revit ribbons (saved by Revit) and in pyRevit folders, grouped by plugin,
    /// then tab and panel. Read-only for Revit and the add-ins; only the user's notes are written (tool-notes.json).
    /// </summary>
    public sealed class ToolsViewModel : ObservableObject
    {
        public const string AllPlugins = "All plugins";

        readonly IAddinHost _host;
        readonly Action<string> _status;
        readonly ListCollectionView _view;
        readonly DispatcherTimer _saveTimer;
        Dictionary<string, ToolNote> _notes = new Dictionary<string, ToolNote>(StringComparer.Ordinal);
        readonly HashSet<string> _dirtyKeys = new HashSet<string>(StringComparer.Ordinal);

        string _search = "";
        Option<string> _plugin;
        Option<int> _year;
        Option<ToolShow> _show;
        ToolRow _selected;
        string _snapshotText = "";
        string _snapshotHint;
        string _problemText;

        public ToolsViewModel(IAddinHost host, Action<string> status)
        {
            _host = host;
            _status = status ?? (_ => { });
            _view = (ListCollectionView)CollectionViewSource.GetDefaultView(Rows);
            _view.Filter = o => Matches((ToolRow)o);
            _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ToolRow.PluginGroup)));
            _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ToolRow.TabPanel)));

            ShowOptions = new[]
            {
                new Option<ToolShow>("All tools", ToolShow.All),
                new Option<ToolShow>("Starred", ToolShow.Favorites),
                new Option<ToolShow>("With my notes or tags", ToolShow.WithNotes),
                new Option<ToolShow>("Add-in on", ToolShow.Available),
                new Option<ToolShow>("Add-in or extension off", ToolShow.Off),
                new Option<ToolShow>("Not seen on a ribbon", ToolShow.NotOnRibbon),
            };
            _show = ShowOptions[0];
            _plugin = new Option<string>(AllPlugins, null);
            _year = new Option<int>("All versions", 0);

            // Notes are written shortly after typing stops, and when the window closes.
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _saveTimer.Tick += (s, e) => SaveNotes();

            ClearFilters = new RelayCommand(_ => ResetFilters());
        }

        // ---------------------------------------------------------------- list

        public ToolRowCollection Rows { get; } = new ToolRowCollection();

        /// <summary>The list binds here: rows filtered, grouped by plugin, then "tab › panel".</summary>
        public ICollectionView Shown => _view;

        public bool IsLoaded { get; private set; }

        public ToolInventory Inventory { get; private set; }

        public ToolRow Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                    Raise(nameof(HasSelection));
            }
        }

        public bool HasSelection => _selected != null;

        // ---------------------------------------------------------------- filters

        public string Search
        {
            get => _search;
            set
            {
                if (Set(ref _search, value ?? ""))
                    RefreshView();
            }
        }

        public ObservableCollection<Option<string>> PluginOptions { get; } = new ObservableCollection<Option<string>>();

        public Option<string> Plugin
        {
            get => _plugin;
            set
            {
                if (value != null && Set(ref _plugin, value))
                    RefreshView();
            }
        }

        public ObservableCollection<Option<int>> YearOptions { get; } = new ObservableCollection<Option<int>>();

        public Option<int> Year
        {
            get => _year;
            set
            {
                if (value != null && Set(ref _year, value))
                    RefreshView();
            }
        }

        public IReadOnlyList<Option<ToolShow>> ShowOptions { get; }

        public Option<ToolShow> Show
        {
            get => _show;
            set
            {
                if (value != null && Set(ref _show, value))
                    RefreshView();
            }
        }

        public ICommand ClearFilters { get; }

        bool Matches(ToolRow row)
        {
            if (_plugin.Value != null && row.Entry.Plugin != _plugin.Value)
                return false;
            if (_year.Value != 0 && !row.Entry.Years.Contains(_year.Value))
                return false;
            switch (_show.Value)
            {
                case ToolShow.Favorites: if (!row.Favorite) return false; break;
                case ToolShow.WithNotes: if (!row.HasNotes) return false; break;
                case ToolShow.Available: if (!row.IsAvailable) return false; break;
                case ToolShow.Off: if (row.IsAvailable) return false; break;
                case ToolShow.NotOnRibbon: if (row.Entry.Source != ToolSource.PyRevitFolder) return false; break;
            }
            return row.Matches(_search);
        }

        void ResetFilters()
        {
            _search = "";
            _plugin = PluginOptions.FirstOrDefault() ?? _plugin;
            _year = YearOptions.FirstOrDefault() ?? _year;
            _show = ShowOptions[0];
            Raise(nameof(Search));
            Raise(nameof(Plugin));
            Raise(nameof(Year));
            Raise(nameof(Show));
            RefreshView();
        }

        void RefreshView()
        {
            _view.Refresh();
            if (_selected != null && !_view.Contains(_selected))
                Selected = null;
            Changed();
        }

        // ---------------------------------------------------------------- counts and notes

        public int TotalCount => Rows.Count;
        public int ShownCount => _view.Count;
        public int PluginCount => Rows.Select(r => r.Entry.Plugin).Distinct().Count();

        public string ShownText => ShownCount == TotalCount
            ? TotalCount + (TotalCount == 1 ? " tool" : " tools") + " in " + PluginCount + (PluginCount == 1 ? " plugin" : " plugins")
            : ShownCount + " of " + TotalCount + " tools";

        public bool IsEmpty => ShownCount == 0;

        public string EmptyText => TotalCount == 0
            ? "No tools yet. Open Revit with the GRID Add-in Manager button installed: it saves the tools on its ribbon."
            : "No tools match the search and filters.";

        /// <summary>"Ribbon saved by Revit 2026 (today 09:58) and 2025 (2026-11-12)."</summary>
        public string SnapshotText
        {
            get => _snapshotText;
            private set => Set(ref _snapshotText, value);
        }

        /// <summary>What to do for the versions without a snapshot, or null.</summary>
        public string SnapshotHint
        {
            get => _snapshotHint;
            private set => Set(ref _snapshotHint, value);
        }

        public string ProblemText
        {
            get => _problemText;
            private set => Set(ref _problemText, value);
        }

        // ---------------------------------------------------------------- loading

        /// <summary>
        /// Reads the snapshots, pyRevit folders and notes again, tied to the add-ins just scanned. Keeps the selection and
        /// filters when the same items still exist.
        /// </summary>
        public void Load(IReadOnlyList<AddinEntry> addins, IReadOnlyList<int> installedYears)
        {
            SaveNotes();
            ToolInventory inventory;
            try
            {
                inventory = _host.LoadTools(addins);
            }
            catch (Exception ex)
            {
                inventory = new ToolInventory();
                inventory.Problems.Add("The tools could not be read: " + ex.Message);
            }
            try
            {
                _notes = _host.Notes.Load();
            }
            catch (Exception ex)
            {
                _notes = new Dictionary<string, ToolNote>(StringComparer.Ordinal);
                inventory.Problems.Add("Notes could not be read (" + _host.Notes.File + "): " + ex.Message);
            }

            string selectedKey = _selected?.Entry.Key;
            Inventory = inventory;
            var rows = new List<ToolRow>();
            foreach (ToolEntry entry in inventory.Tools)
            {
                _notes.TryGetValue(entry.Key, out ToolNote note);
                var row = new ToolRow(entry, note, OnNoteChanged);
                if (note == null)
                    _notes[entry.Key] = row.NoteData;
                rows.Add(row);
            }
            Rows.ReplaceAll(rows); // one Reset: DeferRefresh + Add throws (see RowCollection)

            BuildFilterOptions(installedYears);
            DescribeSnapshots(inventory, installedYears);
            ProblemText = inventory.Problems.Count == 0 ? null : string.Join("\n", inventory.Problems);
            IsLoaded = true;
            Selected = selectedKey == null ? null : rows.FirstOrDefault(r => r.Entry.Key == selectedKey);
            RefreshView();
        }

        void BuildFilterOptions(IReadOnlyList<int> installedYears)
        {
            string plugin = _plugin.Value;
            int year = _year.Value;
            PluginOptions.Clear();
            PluginOptions.Add(new Option<string>(AllPlugins, null));
            foreach (var g in Rows.GroupBy(r => r.Entry.Plugin).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
                PluginOptions.Add(new Option<string>(g.Key + "  (" + g.Count() + ")", g.Key));
            _plugin = PluginOptions.FirstOrDefault(o => o.Value == plugin) ?? PluginOptions[0];

            YearOptions.Clear();
            YearOptions.Add(new Option<int>("All versions", 0));
            foreach (int y in Rows.SelectMany(r => r.Entry.Years).Distinct().OrderByDescending(y => y))
                YearOptions.Add(new Option<int>("Revit " + y, y));
            _year = YearOptions.FirstOrDefault(o => o.Value == year) ?? YearOptions[0];
            Raise(nameof(Plugin));
            Raise(nameof(Year));
        }

        void DescribeSnapshots(ToolInventory inventory, IReadOnlyList<int> installedYears)
        {
            List<RibbonSnapshot> snapshots = inventory.Snapshots.Values.OrderByDescending(s => s.Year).ToList();
            SnapshotText = snapshots.Count == 0
                ? "No Revit has saved its ribbon yet."
                : "Ribbon saved by " + string.Join(", ", snapshots.Select(s => "Revit " + s.Year + " (" + When(s.Captured) + ")")) + ".";
            List<int> missing = (installedYears ?? new int[0]).Where(y => y >= 2024 && !inventory.Snapshots.ContainsKey(y))
                .OrderByDescending(y => y).ToList();
            SnapshotHint = missing.Count == 0 ? null
                : "To list the tools of Revit " + string.Join(", ", missing) + ", open " + (missing.Count == 1 ? "it" : "each")
                  + " once with the GRID Add-in Manager button installed.";
        }

        /// <summary>"today 09:58", "yesterday 17:20" or "2026-11-12".</summary>
        static string When(string captured)
        {
            if (!DateTime.TryParseExact(captured, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t))
                return captured ?? "?";
            if (t.Date == DateTime.Today)
                return "today " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (t.Date == DateTime.Today.AddDays(-1))
                return "yesterday " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
            return t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- notes

        void OnNoteChanged(ToolRow row)
        {
            _dirtyKeys.Add(row.Entry.Key);
            _saveTimer.Stop();
            _saveTimer.Start();
            if (_show.Value == ToolShow.Favorites || _show.Value == ToolShow.WithNotes)
                Changed(); // the row stays until the filter is applied again, so a click never makes it vanish
        }

        /// <summary>
        /// Writes the notes edited here, merged into what is on disk now: another copy of the app may have saved since.
        /// If the file cannot be read, nothing is written (it would be replaced by this copy's notes only).
        /// Called by the timer, before a reload and when the window closes.
        /// </summary>
        public void SaveNotes()
        {
            _saveTimer.Stop();
            if (_dirtyKeys.Count == 0)
                return;
            Dictionary<string, ToolNote> onDisk;
            try
            {
                onDisk = _host.Notes.Load();
            }
            catch (Exception ex)
            {
                _status("Notes not saved: " + _host.Notes.File + " could not be read (" + ex.Message
                        + "). Fix or remove that file, then edit a note again.");
                return;
            }
            foreach (string key in _dirtyKeys)
            {
                if (_notes.TryGetValue(key, out ToolNote note) && !note.IsEmpty)
                    onDisk[key] = note;
                else
                    onDisk.Remove(key);
            }
            try
            {
                _host.Notes.Save(onDisk.Values);
                _dirtyKeys.Clear();
            }
            catch (Exception ex)
            {
                _status("Notes could not be saved: " + ex.Message);
            }
        }

        /// <summary>For the Add-ins tab: how many tools each add-in puts on the ribbon.</summary>
        public int ToolCountFor(AddinEntry addin) => Rows.Count(r => r.Entry.Addins.Contains(addin));

        void Changed()
        {
            Raise(nameof(TotalCount));
            Raise(nameof(ShownCount));
            Raise(nameof(ShownText));
            Raise(nameof(IsEmpty));
            Raise(nameof(EmptyText));
        }
    }

    /// <summary>Replaced all at once after each load, like <see cref="RowCollection"/>.</summary>
    public sealed class ToolRowCollection : ObservableCollection<ToolRow>
    {
        public void ReplaceAll(IEnumerable<ToolRow> rows)
        {
            Items.Clear();
            foreach (ToolRow row in rows)
                Items.Add(row);
            OnPropertyChanged(new PropertyChangedEventArgs("Count"));
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
                System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
        }
    }
}
