using System;
using System.Linq;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.UI
{
    /// <summary>One row of the list: an add-in manifest, whether it is checked, and its staged (pending) change.</summary>
    public sealed class AddinRow : ObservableObject
    {
        readonly Action _changed;
        bool _isChecked;
        bool? _pendingOn;

        public AddinRow(AddinEntry entry, Action changed)
        {
            Entry = entry;
            _changed = changed;
        }

        public AddinEntry Entry { get; }

        public string Name => Entry.Name;
        public string Vendor => Entry.Vendor;
        public string Year => Entry.YearLabel;
        public int SortYear => Entry.SortYear;
        public string Location => Entry.Location;

        /// <summary>Path below the add-in folder ("2025\RevitLookup.addin"); the folder itself is in the tooltip.</summary>
        public string FileText => Entry.Root?.Relative(Entry.BasePath) ?? Entry.Location;
        public string ScopeLabel => Entry.Scope == AddinScope.AllUsers ? "All users" : "Me";

        /// <summary>Under ProgramData or Program Files: changing it usually asks for administrator permission.</summary>
        public bool IsProtected => Entry.Scope == AddinScope.AllUsers;

        public string ScopeToolTip => IsProtected
            ? "Installed for every user of this computer. Changing it asks for administrator permission."
            : "Installed for your Windows user only.";

        /// <summary>Tools this add-in puts on the ribbon (Tools tab), once the tools have been read; -1 before.</summary>
        public int ToolCount
        {
            get => _toolCount;
            set
            {
                if (Set(ref _toolCount, value))
                    Raise(nameof(NameToolTip));
            }
        }

        int _toolCount = -1;

        public string NameToolTip
        {
            get
            {
                string text = Entry.Name;
                if (ToolCount > 0)
                    text += "\n" + ToolCount + (ToolCount == 1 ? " tool" : " tools") + " on the ribbon (see the Tools tab)";
                if (!string.IsNullOrEmpty(Entry.Kind))
                    text += "\n" + Entry.Kind;
                if (!string.IsNullOrEmpty(VendorToolTip))
                    text += " · " + VendorToolTip;
                if (Entry.Bundle != null)
                    text += "\nBundle: " + Entry.Bundle;
                foreach (string dll in Entry.Assemblies)
                    text += "\n" + dll;
                return text;
            }
        }

        public string LocationToolTip
        {
            get
            {
                string text = string.Join("\n", new[] { Entry.EnabledFile, Entry.DisabledFile }.Where(f => f != null));
                return text + "\nRight-click to open the folder or copy the path.";
            }
        }

        public string VendorToolTip => string.IsNullOrEmpty(Entry.VendorDescription) ? Entry.Vendor : Entry.VendorDescription;

        /// <summary>"15.5 s", or a dash when Revit has no record.</summary>
        public string LoadText => Entry.LoadTimeMs.HasValue ? RevitAddinsData.FormatSeconds(Entry.LoadTimeMs.Value) : "—";

        /// <summary>For sorting: -1 when unknown.</summary>
        public double LoadMs => Entry.LoadTimeMs ?? -1;

        /// <summary>2 seconds or more: worth a look when Revit is slow to start.</summary>
        public bool IsSlow => Entry.LoadTimeMs >= MainViewModel.SlowMs;

        public string LoadToolTip
        {
            get
            {
                if (!Entry.LoadTimeMs.HasValue)
                    return Entry.Years.Count > 0 && Entry.Years.Max() < 2025
                        ? "Revit 2024 and older do not record load times."
                        : "No record yet. Revit 2025 and later record it each time they start with the add-in on.";
                string text = "Revit " + Entry.LoadTimeYear + " took " + LoadText + " to load it the last time it started"
                    + (Entry.LoadTimeMeasured.HasValue ? " (" + Entry.LoadTimeMeasured.Value.ToString("yyyy-MM-dd HH:mm") + ")" : "") + ".";
                foreach (string part in Entry.LoadTimeParts)
                    text += "\n  " + part;
                if (!Entry.IsLoaded)
                    text += "\nIt is off now: the time is from when it was on.";
                return text;
            }
        }

        public bool IsDisabledInRevit => Entry.DisabledInRevit;

        public string DisabledInRevitToolTip => "Turned off in Revit " + Entry.LoadTimeYear + "'s own Add-Ins Manager (Manage tab): "
            + "Revit skips it even though its manifest is on. Turn it back on there.";

        public bool IsDuplicate => Entry.State == AddinState.Duplicate;

        public string DuplicateToolTip => "Both " + System.IO.Path.GetFileName(Entry.BasePath) + " and its .disabled copy exist"
            + (Entry.DuplicateIdentical ? " (same content)" : " (different content)")
            + ". Revit loads it. Switch it on or off to keep one copy; the other is backed up and deleted.";

        public bool IsUnreadable => Entry.Problem != null;
        public string UnreadableToolTip => Entry.Problem;

        public bool HasMissingDll => Entry.Problem == null && Entry.MissingAssemblies.Count > 0;
        public string MissingDllToolTip => "Revit will not find:\n" + string.Join("\n", Entry.MissingAssemblies);

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (Set(ref _isChecked, value))
                    _changed?.Invoke();
            }
        }

        /// <summary>What the switch shows: the staged state if any, else what Revit loads now.</summary>
        public bool IsOn
        {
            get => _pendingOn ?? Entry.IsLoaded;
            set => Stage(value);
        }

        public bool HasChange => _pendingOn.HasValue;
        public bool? PendingOn => _pendingOn;
        public string PendingToolTip => _pendingOn.HasValue ? ChangePlanner.Describe(Entry, _pendingOn.Value) : null;

        /// <summary>
        /// Stages "turn on" or "turn off". Going back to the current state cancels the change, except for a Duplicate:
        /// either way it stays pending, because Apply then removes the extra copy.
        /// </summary>
        public void Stage(bool on)
        {
            bool? next = Entry.State != AddinState.Duplicate && on == Entry.IsLoaded ? (bool?)null : on;
            bool changed = next != _pendingOn;
            _pendingOn = next;
            RaiseState();
            if (changed)
                _changed?.Invoke();
        }

        public void Unstage()
        {
            if (_pendingOn == null)
                return;
            _pendingOn = null;
            RaiseState();
            _changed?.Invoke();
        }

        void RaiseState()
        {
            Raise(nameof(IsOn));
            Raise(nameof(HasChange));
            Raise(nameof(PendingToolTip));
        }
    }

    /// <summary>The rows, replaced all at once after each scan: one Reset instead of hundreds of Add notifications.</summary>
    public sealed class RowCollection : System.Collections.ObjectModel.ObservableCollection<AddinRow>
    {
        public void ReplaceAll(System.Collections.Generic.IEnumerable<AddinRow> rows)
        {
            Items.Clear();
            foreach (AddinRow row in rows)
                Items.Add(row);
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Count"));
            OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
                System.Collections.Specialized.NotifyCollectionChangedAction.Reset));
        }
    }

    /// <summary>A Revit version chip above the list.</summary>
    public sealed class YearChip : ObservableObject
    {
        readonly Action _changed;
        bool _isChecked;

        public YearChip(int year, int count, bool installed, Action changed)
        {
            Year = year;
            Count = count;
            IsInstalled = installed;
            _changed = changed;
        }

        public int Year { get; }
        public int Count { get; }
        public bool IsInstalled { get; }

        public string ToolTip => (IsInstalled ? "Revit " + Year + " is installed" : "Revit " + Year + " is not installed on this computer")
            + " · " + Count + (Count == 1 ? " add-in" : " add-ins");

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (Set(ref _isChecked, value))
                    _changed?.Invoke();
            }
        }

        /// <summary>Changes the check without telling the window (used while rebuilding the chips).</summary>
        internal void SetQuietly(bool value)
        {
            _isChecked = value;
            Raise(nameof(IsChecked));
        }
    }

    public sealed class Option<T>
    {
        public Option(string label, T value)
        {
            Label = label;
            Value = value;
        }

        public string Label { get; }
        public T Value { get; }
        public override string ToString() => Label;
    }

    /// <summary>Arrow next to the sorted column's title. Bind as {Binding Arrows[Name]}.</summary>
    public sealed class SortArrows : ObservableObject
    {
        string _column;
        bool _descending;

        public string this[string column] => column == _column ? (_descending ? " ↓" : " ↑") : "";

        public void Set(string column, bool descending)
        {
            _column = column;
            _descending = descending;
            Raise("Item[]");
        }
    }
}
