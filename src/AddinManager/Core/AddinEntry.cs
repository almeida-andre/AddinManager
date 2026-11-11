using System.Collections.Generic;
using System.Linq;

namespace Grid.AddinManager.Core
{
    public enum AddinState
    {
        /// <summary>Only X.addin exists: Revit loads it.</summary>
        On,
        /// <summary>Only X.addin.disabled exists: Revit ignores it.</summary>
        Off,
        /// <summary>
        /// Both files exist. Revit still loads it. Usually left by tools that copy to .disabled and then fail to delete
        /// the original (no admin rights for ProgramData).
        /// </summary>
        Duplicate,
    }

    /// <summary>One add-in manifest as found on disk (one row of the list). Read-only after the scan.</summary>
    public sealed class AddinEntry
    {
        public string Name { get; set; }
        public string Vendor { get; set; }

        /// <summary>"Application", "Command", "Application + 3 commands"...</summary>
        public string Kind { get; set; }

        /// <summary>Revit versions this manifest is for. A bundle component can cover several (R2020 to R2024).</summary>
        public IReadOnlyList<int> Years { get; set; } = new int[0];

        /// <summary>A bundle component with SeriesMin and no SeriesMax: this year and later.</summary>
        public bool OpenEnded { get; set; }

        public AddinRoot Root { get; set; }
        public AddinScope Scope => Root.Scope;

        /// <summary>Bundle folder name ("FilterMore.bundle"), or null for Revit\Addins\&lt;year&gt;.</summary>
        public string Bundle { get; set; }

        /// <summary>The manifest's path when it is on: "...\X.addin".</summary>
        public string BasePath { get; set; }

        /// <summary>Path of the existing X.addin, or null.</summary>
        public string EnabledFile { get; set; }

        /// <summary>Path of the existing X.addin.disabled (with its casing on disk), or null.</summary>
        public string DisabledFile { get; set; }

        public AddinState State =>
            EnabledFile != null && DisabledFile != null ? AddinState.Duplicate
            : EnabledFile != null ? AddinState.On
            : AddinState.Off;

        /// <summary>True when Revit loads it at startup (X.addin exists).</summary>
        public bool IsLoaded => EnabledFile != null;

        /// <summary>The file the details were read from: X.addin if present, else X.addin.disabled.</summary>
        public string ManifestPath => EnabledFile ?? DisabledFile;

        /// <summary>For a Duplicate: both files have the same bytes (true in every case seen so far).</summary>
        public bool DuplicateIdentical { get; set; }

        public IReadOnlyList<string> Assemblies { get; set; } = new string[0];
        public IReadOnlyList<string> MissingAssemblies { get; set; } = new string[0];

        /// <summary>Why the manifest could not be read (bad XML), or null.</summary>
        public string Problem { get; set; }

        /// <summary>Root label + relative path of the "on" file, lower case. Stable across on/off: profiles use it.</summary>
        public string Key { get; set; }

        /// <summary>Name without year numbers and punctuation: groups the same add-in across Revit versions.</summary>
        public string NameKey { get; set; }

        /// <summary>Root label + relative path, as shown in the list.</summary>
        public string Location { get; set; }

        public int SortYear => Years.Count == 0 ? 0 : Years.Max();

        /// <summary>"2025", "2020-2024" or "2024+".</summary>
        public string YearLabel
        {
            get
            {
                if (Years.Count == 0)
                    return "?";
                int min = Years.Min(), max = Years.Max();
                string label = min == max ? min.ToString() : min + "–" + max;
                return OpenEnded ? label + "+" : label;
            }
        }

        public override string ToString() => Name + " " + YearLabel + " (" + State + ")";
    }
}
