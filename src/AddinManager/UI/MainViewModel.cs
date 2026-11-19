using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;
using System.Windows.Input;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.UI
{
    public enum ScopeFilter { All, AllUsers, Me }

    public enum StateFilter { All, On, Off, Pending, Slow, Duplicate, MissingDll, Unreadable, DisabledInRevit }

    /// <summary>
    /// The Add-in Manager window. Switches and batch buttons only stage changes; Apply writes them to disk (with at most
    /// one Windows administrator prompt), then the list is read again.
    /// Batch on/off: check rows (by hand, all shown, same name in every version...), then Turn on / Turn off.
    /// </summary>
    public sealed class MainViewModel : ObservableObject
    {
        readonly IAddinHost _host;
        readonly ListCollectionView _view;
        readonly HashSet<int> _years = new HashSet<int>();
        bool _batch;

        string _search = "";
        ScopeFilter _scope = ScopeFilter.All;
        Option<StateFilter> _stateOption;
        string _sortColumn = "Name";
        bool _sortDescending;
        string _status = "";
        string _revitNote;
        string _revitManagerNote;
        string _scanNote;
        string _scanNoteToolTip;
        bool _showProfiles = true;
        Profile _selectedProfile;
        string _profileName = "";
        string _reportTitle;
        bool _showTools;

        public MainViewModel(IAddinHost host, int? startYear = null)
        {
            _host = host;
            Tools = new ToolsViewModel(host, s => Status = s);
            ShowAddinsOf = new RelayCommand(p => ShowAddinsFor(p as ToolRow ?? Tools.Selected), _ => Tools.Selected != null);
            _view = (ListCollectionView)CollectionViewSource.GetDefaultView(Rows);
            _view.Filter = o => Matches((AddinRow)o);
            StateOptions = new[]
            {
                new Option<StateFilter>("All states", StateFilter.All),
                new Option<StateFilter>("On", StateFilter.On),
                new Option<StateFilter>("Off", StateFilter.Off),
                new Option<StateFilter>("Pending", StateFilter.Pending),
                new Option<StateFilter>("Slow (2 s or more)", StateFilter.Slow),
                new Option<StateFilter>("Duplicates", StateFilter.Duplicate),
                new Option<StateFilter>("Missing DLL", StateFilter.MissingDll),
                new Option<StateFilter>("Unreadable", StateFilter.Unreadable),
                new Option<StateFilter>("Off in Revit's manager", StateFilter.DisabledInRevit),
            };
            _stateOption = StateOptions[0];

            Refresh = new RelayCommand(_ => Reload(null, true));
            CheckAllShown = new RelayCommand(_ => Batch(() => { foreach (AddinRow r in ShownRows) r.IsChecked = true; }));
            CheckNone = new RelayCommand(_ => Batch(() => { foreach (AddinRow r in Rows) r.IsChecked = false; }));
            InvertShown = new RelayCommand(_ => Batch(() => { foreach (AddinRow r in ShownRows) r.IsChecked = !r.IsChecked; }));
            CheckSameName = new RelayCommand(_ => CheckSameNameInAllVersions());
            CheckOnShown = new RelayCommand(_ => Batch(() => { foreach (AddinRow r in ShownRows) r.IsChecked = r.IsOn; }));
            CheckOffShown = new RelayCommand(_ => Batch(() => { foreach (AddinRow r in ShownRows) r.IsChecked = !r.IsOn; }));
            TurnOn = new RelayCommand(_ => StageChecked(true), _ => CheckedCount > 0);
            TurnOff = new RelayCommand(_ => StageChecked(false), _ => CheckedCount > 0);
            Apply = new RelayCommand(_ => ApplyChanges(), _ => PendingCount > 0);
            Discard = new RelayCommand(_ => DiscardChanges(), _ => PendingCount > 0);
            DismissReport = new RelayCommand(_ => { ReportLines.Clear(); ReportTitle = null; });
            Sort = new RelayCommand(p => SortBy((string)p));
            AllVersions = new RelayCommand(_ => ClearYears());
            SaveProfile = new RelayCommand(_ => SaveNewProfile());
            UpdateProfile = new RelayCommand(_ => UpdateSelectedProfile(), _ => SelectedProfile != null);
            RenameProfile = new RelayCommand(_ => RenameSelectedProfile(), _ => SelectedProfile != null);
            ApplyProfile = new RelayCommand(_ => StageSelectedProfile(), _ => SelectedProfile != null);

            Profiles.CollectionChanged += (s, e) => Raise(nameof(HasNoProfiles));
            ApplySort();
            Reload(startYear, false);
            LoadProfiles();
            if (Status.Length == 0)
                Status = "Switches and buttons only stage changes: nothing is written until you click Apply.";
        }

        // ---------------------------------------------------------------- tabs

        /// <summary>The Tools tab: the tools each add-in puts on the ribbon. Read the first time it is shown.</summary>
        public ToolsViewModel Tools { get; }

        public bool ShowTools
        {
            get => _showTools;
            set
            {
                if (!Set(ref _showTools, value))
                    return;
                Raise(nameof(ShowAddins));
                if (value && !Tools.IsLoaded)
                    LoadTools();
            }
        }

        public bool ShowAddins
        {
            get => !_showTools;
            set => ShowTools = !value;
        }

        /// <summary>From a tool: back to the Add-ins tab, searching for its add-in.</summary>
        public ICommand ShowAddinsOf { get; }

        void ShowAddinsFor(ToolRow tool)
        {
            if (tool == null)
                return;
            AddinEntry addin = tool.Entry.Addins.OrderByDescending(a => a.SortYear).FirstOrDefault();
            ShowTools = false;
            ClearYears();
            StateOption = StateOptions[0];
            Search = addin?.Name ?? tool.Plugin;
            Status = addin == null
                ? "No add-in manifest was matched to \"" + tool.Name + "\"; searching for its plugin's name."
                : "Add-ins that make \"" + tool.Name + "\".";
        }

        /// <summary>Reads the tools again for the add-ins listed now, and counts each add-in's tools.</summary>
        void LoadTools()
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                IReadOnlyList<int> installed;
                try
                {
                    installed = _host.InstalledRevitYears();
                }
                catch (Exception)
                {
                    installed = new int[0];
                }
                Tools.Load(Rows.Select(r => r.Entry).ToList(), installed);
                foreach (AddinRow row in Rows)
                    row.ToolCount = Tools.ToolCountFor(row.Entry);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }

        // ---------------------------------------------------------------- list and filters

        public RowCollection Rows { get; } = new RowCollection();

        /// <summary>The list binds here: Rows filtered and sorted.</summary>
        public ICollectionView Shown => _view;

        List<AddinRow> ShownRows => _view.Cast<AddinRow>().ToList();

        public ObservableCollection<YearChip> Years { get; } = new ObservableCollection<YearChip>();

        /// <summary>The "All" chip: on when no version chip is chosen.</summary>
        public bool AllYearsShown
        {
            get => _years.Count == 0;
            set
            {
                if (value)
                    ClearYears();
                else
                    Raise(nameof(AllYearsShown));
            }
        }

        public string Search
        {
            get => _search;
            set
            {
                if (Set(ref _search, value ?? ""))
                    RefreshView();
            }
        }

        public bool ScopeAll
        {
            get => _scope == ScopeFilter.All;
            set { if (value) SetScope(ScopeFilter.All); }
        }

        public bool ScopeAllUsers
        {
            get => _scope == ScopeFilter.AllUsers;
            set { if (value) SetScope(ScopeFilter.AllUsers); }
        }

        public bool ScopeMe
        {
            get => _scope == ScopeFilter.Me;
            set { if (value) SetScope(ScopeFilter.Me); }
        }

        public IReadOnlyList<Option<StateFilter>> StateOptions { get; }

        public Option<StateFilter> StateOption
        {
            get => _stateOption;
            set
            {
                if (Set(ref _stateOption, value ?? StateOptions[0]))
                    RefreshView();
            }
        }

        public SortArrows Arrows { get; } = new SortArrows();

        // ---------------------------------------------------------------- counts and messages

        public int TotalCount => Rows.Count;
        public int ShownCount => _view.Count;
        public int CheckedCount => Rows.Count(r => r.IsChecked);
        public int PendingCount => Rows.Count(r => r.HasChange);

        /// <summary>Load time from which an add-in counts as slow.</summary>
        public const double SlowMs = 2000;

        public string ShownText
        {
            get
            {
                string text = ShownCount == TotalCount
                    ? TotalCount + (TotalCount == 1 ? " add-in" : " add-ins")
                    : ShownCount + " of " + TotalCount + " add-ins";
                string startup = StartupText;
                return startup == null ? text : text + "  ·  " + startup;
            }
        }

        /// <summary>
        /// With one Revit version chosen: what its add-ins shown take to load at startup, by Revit's last measure.
        /// With pending changes it shows now and after Apply ("39.8 s → 24.3 s").
        /// </summary>
        public string StartupText
        {
            get
            {
                if (_years.Count != 1)
                    return null;
                List<AddinRow> timed = ShownRows.Where(r => r.Entry.LoadTimeMs.HasValue && !r.Entry.DisabledInRevit).ToList();
                if (timed.Count == 0)
                    return null;
                double now = timed.Where(r => r.Entry.IsLoaded).Sum(r => r.Entry.LoadTimeMs.Value);
                double after = timed.Where(r => r.IsOn).Sum(r => r.Entry.LoadTimeMs.Value);
                string text = Math.Abs(now - after) < 0.5
                    ? RevitAddinsData.FormatSeconds(now)
                    : RevitAddinsData.FormatSeconds(now) + " → " + RevitAddinsData.FormatSeconds(after);
                return text + " to load at startup";
            }
        }

        public string ShownToolTip => _years.Count == 1
            ? "Load time: the add-ins shown that are on, as Revit " + _years.First() + " measured them the last time it started."
            : "Choose one Revit version to see how long its add-ins take to load at startup (Revit 2025 and later).";

        public string CheckedText
        {
            get
            {
                int count = CheckedCount;
                if (count == 0)
                    return "None checked";
                int hidden = count - ShownRows.Count(r => r.IsChecked);
                return count + " checked" + (hidden > 0 ? " (" + hidden + " hidden by filters)" : "");
            }
        }

        public string ApplyLabel => PendingCount > 0 ? "Apply (" + PendingCount + ")" : "Apply";

        /// <summary>The header check box: true when every row shown is checked, null when only some are.</summary>
        public bool? AllShownChecked
        {
            get
            {
                List<AddinRow> shown = ShownRows;
                int count = shown.Count(r => r.IsChecked);
                return count == 0 ? false : count == shown.Count ? true : (bool?)null;
            }
            set
            {
                bool check = value == true;
                Batch(() =>
                {
                    foreach (AddinRow r in ShownRows)
                        r.IsChecked = check;
                });
            }
        }

        public bool IsEmpty => ShownCount == 0;

        public string EmptyText => TotalCount == 0
            ? "No Revit add-in manifests were found on this computer."
            : "No add-ins match the search and filters.";

        public string Status
        {
            get => _status;
            set => Set(ref _status, value);
        }

        /// <summary>"Revit 2025 is running: ..." or null.</summary>
        public string RevitNote
        {
            get => _revitNote;
            private set => Set(ref _revitNote, value);
        }

        /// <summary>"Revit 2026's own Add-Ins Manager is set to disable all add-ins..." or null.</summary>
        public string RevitManagerNote
        {
            get => _revitManagerNote;
            private set => Set(ref _revitManagerNote, value);
        }

        /// <summary>"1 folder could not be read" or null; the details are in <see cref="ScanNoteToolTip"/>.</summary>
        public string ScanNote
        {
            get => _scanNote;
            private set => Set(ref _scanNote, value);
        }

        public string ScanNoteToolTip
        {
            get => _scanNoteToolTip;
            private set => Set(ref _scanNoteToolTip, value);
        }

        /// <summary>Changes the last Apply could not make, one line each.</summary>
        public ObservableCollection<string> ReportLines { get; } = new ObservableCollection<string>();

        public string ReportTitle
        {
            get => _reportTitle;
            private set
            {
                if (Set(ref _reportTitle, value))
                    Raise(nameof(HasReport));
            }
        }

        public bool HasReport => _reportTitle != null;

        // ---------------------------------------------------------------- commands

        public ICommand Refresh { get; }
        public ICommand CheckAllShown { get; }
        public ICommand CheckNone { get; }
        public ICommand InvertShown { get; }
        public ICommand CheckSameName { get; }
        public ICommand CheckOnShown { get; }
        public ICommand CheckOffShown { get; }
        public ICommand TurnOn { get; }
        public ICommand TurnOff { get; }
        public ICommand Apply { get; }
        public ICommand Discard { get; }
        public ICommand DismissReport { get; }
        public ICommand Sort { get; }
        public ICommand AllVersions { get; }
        public ICommand SaveProfile { get; }
        public ICommand UpdateProfile { get; }
        public ICommand RenameProfile { get; }
        public ICommand ApplyProfile { get; }

        /// <summary>Checks rows from <paramref name="from"/> to <paramref name="to"/> in the order shown (Shift+click).</summary>
        public void CheckRange(AddinRow from, AddinRow to, bool value)
        {
            List<AddinRow> shown = ShownRows;
            int a = shown.IndexOf(from), b = shown.IndexOf(to);
            if (a < 0 || b < 0)
                return;
            Batch(() =>
            {
                for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++)
                    shown[i].IsChecked = value;
            });
        }

        // ---------------------------------------------------------------- reading the disk

        /// <summary>
        /// Reads every manifest again. With <paramref name="keepState"/>, checks and staged changes survive (matched by
        /// file), so Refresh never loses work.
        /// </summary>
        void Reload(int? selectYear, bool keepState)
        {
            Dictionary<string, bool> pending = keepState
                ? Rows.Where(r => r.HasChange).ToDictionary(r => r.Entry.Key, r => r.PendingOn.Value)
                : new Dictionary<string, bool>();
            HashSet<string> checkedKeys = keepState
                ? new HashSet<string>(Rows.Where(r => r.IsChecked).Select(r => r.Entry.Key))
                : new HashSet<string>();

            ScanResult scan;
            try
            {
                scan = _host.Scan();
            }
            catch (Exception ex)
            {
                scan = new ScanResult();
                scan.Problems.Add("The add-in folders could not be read: " + ex.Message);
            }

            _batch = true;
            var rows = new List<AddinRow>();
            foreach (AddinEntry entry in scan.Entries)
            {
                var row = new AddinRow(entry, OnRowChanged);
                if (pending.TryGetValue(entry.Key, out bool on))
                    row.Stage(on);
                row.IsChecked = checkedKeys.Contains(entry.Key);
                rows.Add(row);
            }
            BuildYearChips(rows, selectYear); // before the rows: the filter reads the chosen years
            Rows.ReplaceAll(rows);
            _batch = false;

            ScanNote = scan.Problems.Count == 0 ? null
                : scan.Problems.Count == 1 ? "1 folder could not be read" : scan.Problems.Count + " folders could not be read";
            ScanNoteToolTip = scan.Problems.Count == 0 ? null : string.Join("\n", scan.Problems);
            RevitNote = DescribeRunning(SafeRunning());
            RevitManagerNote = scan.RevitDisablesAllIn.Count == 0 ? null
                : "Revit " + string.Join(", ", scan.RevitDisablesAllIn) + ": its own Add-Ins Manager (Manage tab) is set to "
                  + "disable all add-ins, so none of them load there.";
            if (keepState)
                Status = "List read again.";
            if (Tools.IsLoaded)
                LoadTools();
            Changed();
        }

        IReadOnlyList<int> SafeRunning()
        {
            try
            {
                return _host.RunningRevitYears();
            }
            catch (Exception)
            {
                return new int[0];
            }
        }

        static string DescribeRunning(IReadOnlyList<int> years)
        {
            if (years.Count == 0)
                return null;
            List<int> known = years.Where(y => y > 0).ToList();
            if (known.Count == 0)
                return "Revit is running: changes apply the next time it starts.";
            string list = known.Count == 1 ? known[0].ToString()
                : string.Join(", ", known.Take(known.Count - 1)) + " and " + known.Last();
            return "Revit " + list + (known.Count == 1 ? " is" : " are") + " running: changes apply the next time it starts.";
        }

        void BuildYearChips(List<AddinRow> rows, int? selectYear)
        {
            var keep = new HashSet<int>(_years);
            if (selectYear.HasValue)
            {
                keep.Clear();
                keep.Add(selectYear.Value);
            }
            IReadOnlyList<int> installed;
            try
            {
                installed = _host.InstalledRevitYears();
            }
            catch (Exception)
            {
                installed = new int[0];
            }

            Years.Clear();
            _years.Clear();
            foreach (int year in rows.SelectMany(r => r.Entry.Years).Distinct().OrderByDescending(y => y))
            {
                var chip = new YearChip(year, rows.Count(r => r.Entry.Years.Contains(year)), installed.Contains(year), OnYearChanged);
                if (keep.Contains(year))
                {
                    chip.SetQuietly(true);
                    _years.Add(year);
                }
                Years.Add(chip);
            }
            Raise(nameof(AllYearsShown));
        }

        // ---------------------------------------------------------------- filtering and sorting

        bool Matches(AddinRow row)
        {
            if (_years.Count > 0 && !row.Entry.Years.Any(_years.Contains))
                return false;
            if (_scope == ScopeFilter.AllUsers && row.Entry.Scope != AddinScope.AllUsers)
                return false;
            if (_scope == ScopeFilter.Me && row.Entry.Scope != AddinScope.CurrentUser)
                return false;
            switch (_stateOption.Value)
            {
                case StateFilter.On: if (!row.IsOn) return false; break;
                case StateFilter.Off: if (row.IsOn) return false; break;
                case StateFilter.Pending: if (!row.HasChange) return false; break;
                case StateFilter.Slow: if (!row.IsSlow) return false; break;
                case StateFilter.Duplicate: if (!row.IsDuplicate) return false; break;
                case StateFilter.MissingDll: if (!row.HasMissingDll) return false; break;
                case StateFilter.Unreadable: if (!row.IsUnreadable) return false; break;
                case StateFilter.DisabledInRevit: if (!row.IsDisabledInRevit) return false; break;
            }
            return TextFilter.Matches(_search, row.Name, row.Vendor, row.Entry.VendorDescription, row.Location, row.Year, row.Entry.Kind);
        }

        void SetScope(ScopeFilter scope)
        {
            _scope = scope;
            Raise(nameof(ScopeAll));
            Raise(nameof(ScopeAllUsers));
            Raise(nameof(ScopeMe));
            RefreshView();
        }

        void OnYearChanged()
        {
            _years.Clear();
            foreach (YearChip chip in Years.Where(c => c.IsChecked))
                _years.Add(chip.Year);
            Raise(nameof(AllYearsShown));
            RefreshView();
        }

        void ClearYears()
        {
            foreach (YearChip chip in Years)
                chip.SetQuietly(false);
            _years.Clear();
            Raise(nameof(AllYearsShown));
            RefreshView();
        }

        void RefreshView()
        {
            _view.Refresh();
            Changed();
        }

        void SortBy(string column)
        {
            if (column == _sortColumn)
                _sortDescending = !_sortDescending;
            else
            {
                _sortColumn = column;
                _sortDescending = column == "Year" || column == "On" || column == "Load"; // newest, on, slowest first
            }
            ApplySort();
        }

        void ApplySort()
        {
            _view.CustomSort = new RowComparer(_sortColumn, _sortDescending);
            Arrows.Set(_sortColumn, _sortDescending);
        }

        sealed class RowComparer : IComparer
        {
            readonly string _column;
            readonly bool _descending;

            public RowComparer(string column, bool descending)
            {
                _column = column;
                _descending = descending;
            }

            public int Compare(object x, object y)
            {
                var a = (AddinRow)x;
                var b = (AddinRow)y;
                int c = Primary(a, b);
                if (_descending)
                    c = -c;
                if (c == 0)
                    c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                if (c == 0)
                    c = b.SortYear.CompareTo(a.SortYear);
                if (c == 0)
                    c = string.Compare(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);
                return c;
            }

            int Primary(AddinRow a, AddinRow b)
            {
                switch (_column)
                {
                    case "Vendor": return string.Compare(a.Vendor, b.Vendor, StringComparison.CurrentCultureIgnoreCase);
                    case "Year": return a.SortYear.CompareTo(b.SortYear);
                    case "Load": return a.LoadMs.CompareTo(b.LoadMs);
                    case "Scope": return string.Compare(a.ScopeLabel, b.ScopeLabel, StringComparison.Ordinal);
                    case "Location": return string.Compare(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);
                    case "Status": return Rank(a).CompareTo(Rank(b));
                    case "On": return a.IsOn.CompareTo(b.IsOn);
                    default: return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                }
            }

            static int Rank(AddinRow r) =>
                r.HasChange ? 0 : r.IsUnreadable ? 1 : r.IsDuplicate ? 2 : r.IsDisabledInRevit ? 3 : r.HasMissingDll ? 4 : 5;
        }

        // ---------------------------------------------------------------- checking and staging

        void CheckSameNameInAllVersions()
        {
            var names = new HashSet<string>(Rows.Where(r => r.IsChecked).Select(r => r.Entry.NameKey));
            if (names.Count == 0)
            {
                Status = "Check at least one add-in first: this checks the same add-in in every Revit version.";
                return;
            }
            int before = CheckedCount;
            Batch(() =>
            {
                foreach (AddinRow r in Rows.Where(r => names.Contains(r.Entry.NameKey)))
                    r.IsChecked = true;
            });
            int added = CheckedCount - before;
            Status = added == 0
                ? "No other versions of the checked add-ins were found."
                : "Checked " + added + " more: the same add-ins in other Revit versions.";
        }

        void StageChecked(bool on)
        {
            List<AddinRow> rows = Rows.Where(r => r.IsChecked).ToList();
            Batch(() =>
            {
                foreach (AddinRow r in rows)
                    r.Stage(on);
            });
            int staged = rows.Count(r => r.HasChange);
            int tools = on ? 0 : rows.Where(r => r.HasChange).Sum(r => r.ToolCount);
            Status = staged == 0
                ? "The checked add-ins are already " + (on ? "on" : "off") + "."
                : PendingCount + " pending " + (PendingCount == 1 ? "change" : "changes") + ". Review, then Apply."
                  + (tools > 0 ? " Turning these off hides " + tools + (tools == 1 ? " tool" : " tools") + " from the ribbon (Tools tab)." : "");
        }

        void DiscardChanges()
        {
            Batch(() =>
            {
                foreach (AddinRow r in Rows)
                    r.Unstage();
            });
            Status = "Pending changes discarded.";
        }

        void ApplyChanges()
        {
            List<StagedChange> changes = Rows.Where(r => r.HasChange)
                .Select(r => new StagedChange(r.Entry, r.PendingOn.Value)).ToList();
            if (changes.Count == 0)
                return;

            ApplyReport report;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                report = _host.Apply(changes);
            }
            catch (Exception ex)
            {
                Status = "Apply failed: " + ex.Message;
                return;
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }

            // Changes that were skipped stay staged, so the user can try again (or Discard).
            var retry = new Dictionary<string, bool>();
            foreach (StagedChange c in changes)
            {
                string label = c.Entry.Name + " (" + c.Entry.YearLabel + "):";
                if (report.Skipped.Any(s => s.StartsWith(label, StringComparison.Ordinal)))
                    retry[c.Entry.Key] = c.TurnOn;
            }
            Reload(null, false);
            Batch(() =>
            {
                foreach (AddinRow r in Rows.Where(r => retry.ContainsKey(r.Entry.Key)))
                    r.Stage(retry[r.Entry.Key]);
            });

            ReportLines.Clear();
            foreach (string line in report.Skipped)
                ReportLines.Add(line);
            ReportTitle = report.Skipped.Count == 0 ? null : "NOT APPLIED (" + report.Skipped.Count + ")";
            Status = report.Summary + (report.Skipped.Count > 0 ? " The skipped changes are still pending." : "");
        }

        // ---------------------------------------------------------------- profiles

        public ObservableCollection<Profile> Profiles { get; } = new ObservableCollection<Profile>();

        public bool ShowProfiles
        {
            get => _showProfiles;
            set => Set(ref _showProfiles, value);
        }

        public Profile SelectedProfile
        {
            get => _selectedProfile;
            set
            {
                if (Set(ref _selectedProfile, value))
                    Raise(nameof(HasSelectedProfile));
            }
        }

        public bool HasSelectedProfile => _selectedProfile != null;
        public bool HasNoProfiles => Profiles.Count == 0;

        /// <summary>Name typed for Save as new and Rename.</summary>
        public string ProfileName
        {
            get => _profileName;
            set => Set(ref _profileName, value ?? "");
        }

        void LoadProfiles()
        {
            Profiles.Clear();
            try
            {
                foreach (Profile p in _host.Profiles.Load())
                    Profiles.Add(p);
            }
            catch (Exception ex)
            {
                Status = "Profiles could not be read (" + _host.Profiles.File + "): " + ex.Message;
            }
        }

        void StoreProfiles(string done)
        {
            try
            {
                _host.Profiles.Save(Profiles);
                Status = done;
            }
            catch (Exception ex)
            {
                Status = "Profiles could not be saved: " + ex.Message;
            }
        }

        IEnumerable<KeyValuePair<AddinEntry, bool>> ShownStates() =>
            ShownRows.Select(r => new KeyValuePair<AddinEntry, bool>(r.Entry, r.IsOn));

        void SaveNewProfile()
        {
            string name = ProfileName.Trim();
            if (name.Length == 0)
            {
                Status = "Type a name for the new profile first.";
                return;
            }
            if (Profiles.Any(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)))
            {
                Status = "A profile named \"" + name + "\" already exists: select it and click Update to replace it.";
                return;
            }
            if (ShownCount == 0)
            {
                Status = "No add-ins are shown: a profile saves the on/off state of the rows shown.";
                return;
            }
            Profile profile = ProfileLogic.Capture(name, ShownStates(), DateTime.Now);
            InsertSorted(profile);
            SelectedProfile = profile;
            ProfileName = "";
            StoreProfiles("Profile \"" + name + "\" saved with the " + profile.Items.Count + " add-ins shown.");
        }

        void UpdateSelectedProfile()
        {
            Profile old = SelectedProfile;
            if (old == null)
                return;
            if (ShownCount == 0)
            {
                Status = "No add-ins are shown: a profile saves the on/off state of the rows shown.";
                return;
            }
            Profile profile = ProfileLogic.Capture(old.Name, ShownStates(), DateTime.Now);
            Profiles[Profiles.IndexOf(old)] = profile;
            SelectedProfile = profile;
            StoreProfiles("Profile \"" + profile.Name + "\" updated with the " + profile.Items.Count + " add-ins shown.");
        }

        void RenameSelectedProfile()
        {
            Profile profile = SelectedProfile;
            string name = ProfileName.Trim();
            if (profile == null)
                return;
            if (name.Length == 0)
            {
                Status = "Type the new name in the box first.";
                return;
            }
            if (Profiles.Any(p => p != profile && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase)))
            {
                Status = "A profile named \"" + name + "\" already exists.";
                return;
            }
            string oldName = profile.Name;
            profile.Name = name;
            Profiles.Remove(profile);
            InsertSorted(profile);
            SelectedProfile = profile;
            ProfileName = "";
            StoreProfiles("Profile \"" + oldName + "\" renamed to \"" + name + "\".");
        }

        /// <summary>The window asks for confirmation before calling this.</summary>
        public void DeleteSelectedProfile()
        {
            Profile profile = SelectedProfile;
            if (profile == null)
                return;
            Profiles.Remove(profile);
            SelectedProfile = null;
            StoreProfiles("Profile \"" + profile.Name + "\" deleted.");
        }

        void StageSelectedProfile()
        {
            Profile profile = SelectedProfile;
            if (profile == null)
                return;
            ProfileDiff diff = ProfileLogic.Compare(profile, Rows.Select(r => r.Entry));
            Dictionary<string, AddinRow> byKey = Rows.ToDictionary(r => r.Entry.Key, StringComparer.OrdinalIgnoreCase);
            Batch(() =>
            {
                foreach (StagedChange c in diff.Changes)
                    byKey[c.Entry.Key].Stage(c.TurnOn);
            });
            string text = "Profile \"" + profile.Name + "\": "
                + (diff.Changes.Count == 0 ? "nothing to change"
                    : diff.Changes.Count + (diff.Changes.Count == 1 ? " change" : " changes") + " staged. Review, then Apply");
            if (diff.NotInstalled > 0)
                text += " · " + diff.NotInstalled + " of its add-ins are no longer installed";
            Status = text + ".";
        }

        void InsertSorted(Profile profile)
        {
            int i = 0;
            while (i < Profiles.Count && string.Compare(Profiles[i].Name, profile.Name, StringComparison.CurrentCultureIgnoreCase) < 0)
                i++;
            Profiles.Insert(i, profile);
        }

        // ---------------------------------------------------------------- change notification

        /// <summary>Many row changes at once: one refresh of the counts at the end.</summary>
        void Batch(Action action)
        {
            bool outer = !_batch;
            _batch = true;
            try
            {
                action();
            }
            finally
            {
                if (outer)
                {
                    _batch = false;
                    Changed();
                }
            }
        }

        void OnRowChanged()
        {
            if (!_batch)
                Changed();
        }

        void Changed()
        {
            Raise(nameof(TotalCount));
            Raise(nameof(ShownCount));
            Raise(nameof(ShownText));
            Raise(nameof(ShownToolTip));
            Raise(nameof(CheckedCount));
            Raise(nameof(CheckedText));
            Raise(nameof(AllShownChecked));
            Raise(nameof(PendingCount));
            Raise(nameof(ApplyLabel));
            Raise(nameof(IsEmpty));
            Raise(nameof(EmptyText));
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
