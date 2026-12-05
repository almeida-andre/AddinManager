using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.UI
{
    /// <summary>One tool in the Tools tab: what the catalog knows, plus the user's note, tags and star (edited here).</summary>
    public sealed class ToolRow : ObservableObject
    {
        readonly ToolNote _note;
        readonly Action<ToolRow> _noteChanged;
        ImageSource _icon;
        bool _iconRead;

        public ToolRow(ToolEntry entry, ToolNote note, Action<ToolRow> noteChanged)
        {
            Entry = entry;
            _note = note ?? new ToolNote { Key = entry.Key };
            _note.Name = entry.Name;
            _noteChanged = noteChanged;
        }

        public ToolEntry Entry { get; }

        /// <summary>The note object kept by the view model (saved with the others).</summary>
        public ToolNote NoteData => _note;

        public string Name => Entry.Name;
        public string Summary => Entry.Summary;
        public bool HasSummary => !string.IsNullOrEmpty(Entry.Summary);
        public string Description => Entry.Description ?? "This tool has no tooltip.";
        public bool HasDescription => Entry.Description != null;
        public string LongDescription => Entry.LongDescription;
        public bool HasLongDescription => Entry.LongDescription != null;
        public string Plugin => Entry.Plugin;
        public string YearLabel => Entry.YearLabel;

        /// <summary>First grouping level: "pyrevit-GRIDLab", "DiRoots.One"...</summary>
        public string PluginGroup => Entry.Plugin;

        /// <summary>Second grouping level: "GRIDLab › Compatibilização".</summary>
        public string TabPanel => Entry.Tab + "  ›  " + Entry.Panel;

        /// <summary>Where to click: "GRIDLab › ArqViz › 00 (menu)".</summary>
        public string RibbonPath => Entry.Tab + " › " + Entry.Panel + (Entry.Group != null ? " › " + Entry.Group + " (menu)" : "");

        public string PluginLine
        {
            get
            {
                string text = Entry.Plugin + " · " + Entry.PluginKind;
                if (!string.IsNullOrEmpty(Entry.Vendor))
                    text += " · " + Entry.Vendor;
                return text;
            }
        }

        public string GroupLabel => Entry.Group;
        public bool HasGroup => Entry.Group != null;

        public string AddinsText => Entry.Addins.Count == 0 ? null
            : string.Join("\n", Entry.Addins.OrderByDescending(a => a.SortYear)
                .Select(a => a.Name + " (" + a.YearLabel + ")" + (a.IsLoaded ? "" : " · off") + "  " + a.ManifestPath));

        public bool HasAddins => Entry.Addins.Count > 0;
        public string Assembly => Entry.Assembly;
        public bool HasAssembly => Entry.Assembly != null;
        public string ClassName => Entry.ClassName;
        public string BundleFolder => Entry.BundleFolder;
        public bool HasBundleFolder => Entry.BundleFolder != null;

        /// <summary>A folder worth opening: the pyRevit bundle, else the DLL's folder.</summary>
        public string Folder => Entry.BundleFolder ?? (Entry.Assembly != null ? Path.GetDirectoryName(Entry.Assembly) : null);
        public bool HasFolder => Folder != null;

        // ---------------------------------------------------------------- state

        /// <summary>
        /// Short label when the tool will not be on the ribbon: its add-in or extension is off, or it was never seen on a
        /// ribbon. Null when all is well.
        /// </summary>
        public string StateLabel
        {
            get
            {
                if (Entry.ExtensionDisabled)
                    return "EXTENSION OFF";
                List<AddinEntry> addins = Entry.Addins;
                if (addins.Count > 0 && addins.All(a => !a.IsLoaded))
                    return "ADD-IN OFF";
                if (addins.Count > 0 && addins.Any(a => !a.IsLoaded))
                    return "OFF IN " + string.Join(", ", addins.Where(a => !a.IsLoaded).SelectMany(a => a.Years).Distinct().OrderBy(y => y));
                if (Entry.Source == ToolSource.PyRevitFolder)
                    return "NOT SEEN ON RIBBON";
                return null;
            }
        }

        public bool HasState => StateLabel != null;

        public string StateToolTip
        {
            get
            {
                if (Entry.ExtensionDisabled)
                    return "The pyRevit extension " + Entry.Extension + " is turned off in pyRevit's Extensions manager.";
                if (Entry.Source == ToolSource.PyRevitFolder && Entry.Addins.All(a => a.IsLoaded))
                    return "Found in the extension's folder, but no Revit has shown it on the ribbon yet. "
                           + "Open Revit with the GRID Add-in Manager button installed to save its ribbon.";
                return "The add-in that makes this tool is turned off (Add-ins tab), so Revit does not show the tool.";
            }
        }

        /// <summary>Its add-in (or pyRevit) is loaded in at least one version and the extension is on.</summary>
        public bool IsAvailable => !Entry.ExtensionDisabled && (Entry.Addins.Count == 0 || Entry.Addins.Any(a => a.IsLoaded));

        // ---------------------------------------------------------------- the user's notes

        public string Note
        {
            get => _note.Note ?? "";
            set
            {
                if (_note.Note == value)
                    return;
                _note.Note = value;
                NoteEdited(nameof(Note));
            }
        }

        public string Tags
        {
            get => _note.Tags ?? "";
            set
            {
                if (_note.Tags == value)
                    return;
                _note.Tags = value;
                NoteEdited(nameof(Tags));
                Raise(nameof(TagList));
                Raise(nameof(HasTags));
            }
        }

        public bool Favorite
        {
            get => _note.Favorite;
            set
            {
                if (_note.Favorite == value)
                    return;
                _note.Favorite = value;
                NoteEdited(nameof(Favorite));
            }
        }

        public IReadOnlyList<string> TagList => ToolNote.SplitTags(_note.Tags);
        public bool HasTags => TagList.Count > 0;
        public bool HasNote => !string.IsNullOrWhiteSpace(_note.Note);
        public bool HasNotes => !_note.IsEmpty;

        void NoteEdited(string property)
        {
            Raise(property);
            Raise(nameof(HasNote));
            Raise(nameof(HasNotes));
            _noteChanged?.Invoke(this);
        }

        // ---------------------------------------------------------------- icon

        /// <summary>The ribbon icon, read once and frozen (the file is not kept open). Null if missing.</summary>
        public ImageSource Icon
        {
            get
            {
                if (_iconRead)
                    return _icon;
                _iconRead = true;
                if (Entry.IconFile == null || !File.Exists(Entry.IconFile))
                    return null;
                try
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    image.UriSource = new Uri(Entry.IconFile);
                    image.EndInit();
                    image.Freeze();
                    _icon = image;
                }
                catch (Exception)
                {
                    _icon = null;
                }
                return _icon;
            }
        }

        public bool HasIcon => Icon != null;

        /// <summary>Everything the search box looks in.</summary>
        public bool Matches(string query) => TextFilter.Matches(query, Entry.Name, Entry.Description, Entry.LongDescription,
            Entry.Plugin, Entry.Vendor, Entry.Tab, Entry.Panel, Entry.Group, Entry.Extension, _note.Note, _note.Tags);
    }
}
