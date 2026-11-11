using System;
using System.Collections.Generic;
using System.IO;

namespace Grid.AddinManager.Core
{
    /// <summary>Who an add-in is installed for.</summary>
    public enum AddinScope
    {
        /// <summary>Under ProgramData or Program Files: every Windows user, and changing it needs admin rights.</summary>
        AllUsers,
        /// <summary>Under the user's AppData: only this user, no admin rights needed.</summary>
        CurrentUser,
    }

    /// <summary>How Revit finds the manifests below a root.</summary>
    public enum RootKind
    {
        /// <summary>Autodesk\Revit\Addins\&lt;year&gt;\*.addin, top level only (Revit ignores subfolders).</summary>
        AddinsFolder,
        /// <summary>Autodesk\ApplicationPlugins\*.bundle\PackageContents.xml, which lists the .addin of each year.</summary>
        Bundles,
    }

    /// <summary>A folder where Revit looks for add-in manifests when it starts.</summary>
    public sealed class AddinRoot
    {
        public AddinRoot(string path, AddinScope scope, RootKind kind, string label)
        {
            Path = System.IO.Path.GetFullPath(path).TrimEnd('\\');
            Scope = scope;
            Kind = kind;
            Label = label;
        }

        public string Path { get; }
        public AddinScope Scope { get; }
        public RootKind Kind { get; }

        /// <summary>
        /// Short name, e.g. "ProgramData\Addins". Shown in the Location column and used in profile keys,
        /// so a profile still matches after the user name or drive changes.
        /// </summary>
        public string Label { get; }

        /// <summary>The five places Revit 2014 and later read add-ins from on this computer.</summary>
        public static IReadOnlyList<AddinRoot> ForThisMachine()
        {
            string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return new[]
            {
                new AddinRoot(System.IO.Path.Combine(programData, @"Autodesk\Revit\Addins"),
                    AddinScope.AllUsers, RootKind.AddinsFolder, @"ProgramData\Addins"),
                new AddinRoot(System.IO.Path.Combine(appData, @"Autodesk\Revit\Addins"),
                    AddinScope.CurrentUser, RootKind.AddinsFolder, @"AppData\Addins"),
                new AddinRoot(System.IO.Path.Combine(programData, @"Autodesk\ApplicationPlugins"),
                    AddinScope.AllUsers, RootKind.Bundles, @"ProgramData\ApplicationPlugins"),
                new AddinRoot(System.IO.Path.Combine(appData, @"Autodesk\ApplicationPlugins"),
                    AddinScope.CurrentUser, RootKind.Bundles, @"AppData\ApplicationPlugins"),
                new AddinRoot(System.IO.Path.Combine(programFiles, @"Autodesk\ApplicationPlugins"),
                    AddinScope.AllUsers, RootKind.Bundles, @"ProgramFiles\ApplicationPlugins"),
            };
        }

        /// <summary>Path relative to this root, or null when the file is not below it.</summary>
        public string Relative(string fullPath)
        {
            string prefix = Path + "\\";
            return fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? fullPath.Substring(prefix.Length) : null;
        }

        public override string ToString() => Label + " (" + Path + ")";
    }
}
