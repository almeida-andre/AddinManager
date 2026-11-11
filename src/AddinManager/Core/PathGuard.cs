using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Grid.AddinManager.Core
{
    /// <summary>
    /// What the elevated copy of the app agrees to touch. The operations file sits in a folder the user can write to,
    /// so every line is checked before anything runs with administrator rights:
    /// - the file must be an add-in manifest (.addin or .addin.disabled);
    /// - it must be where Revit reads manifests: directly in Revit\Addins\&lt;year&gt;, or inside an X.bundle folder;
    /// - no folder on the way may be a link (junction or symbolic link) that could lead elsewhere;
    /// - a rename may only add or remove ".disabled".
    /// </summary>
    public sealed class PathGuard
    {
        readonly List<AddinRoot> _roots;

        public PathGuard(IEnumerable<AddinRoot> roots)
        {
            _roots = roots.ToList();
        }

        /// <summary>Null when the operation is allowed, else the reason it is refused.</summary>
        public string Check(FileOp op)
        {
            string reason = CheckFile(op.Source);
            if (reason != null || op.Kind == OpKind.Delete)
                return reason;
            reason = CheckFile(op.Target);
            if (reason != null)
                return reason;
            bool turnsOff = string.Equals(op.Target, op.Source + ManifestScanner.DisabledSuffix, StringComparison.OrdinalIgnoreCase);
            bool turnsOn = string.Equals(op.Source, op.Target + ManifestScanner.DisabledSuffix, StringComparison.OrdinalIgnoreCase);
            return turnsOff || turnsOn ? null : "A rename may only add or remove .disabled.";
        }

        string CheckFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "Empty path.";
            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return "Invalid path.";
            }
            // GetFullPath resolves "..": a path that changes was not written by this app.
            if (!string.Equals(full, path, StringComparison.OrdinalIgnoreCase))
                return "The path is not a plain full path.";
            if (ManifestScanner.BasePathOf(full) == null)
                return "Only add-in manifests (.addin) may be changed.";

            foreach (AddinRoot root in _roots)
            {
                string relative = root.Relative(full);
                if (relative == null)
                    continue;
                string[] parts = relative.Split('\\');
                if (root.Kind == RootKind.AddinsFolder)
                {
                    if (parts.Length != 2 || !ManifestScanner.IsYear(parts[0], out _))
                        return "Only manifests directly inside a Revit version folder may be changed.";
                }
                else if (parts.Length < 3 || !parts[0].EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                {
                    return "Only manifests inside a .bundle folder may be changed.";
                }
                return GoesThroughLink(root.Path, full) ? "The path goes through a link." : null;
            }
            return "The file is outside the Revit add-in folders.";
        }

        /// <summary>True when the root or a folder between it and the file is a junction or symbolic link.</summary>
        static bool GoesThroughLink(string rootPath, string file)
        {
            try
            {
                string dir = Path.GetDirectoryName(file);
                while (dir != null && dir.Length >= rootPath.Length)
                {
                    if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                        return true;
                    if (string.Equals(dir, rootPath, StringComparison.OrdinalIgnoreCase))
                        return false;
                    dir = Path.GetDirectoryName(dir);
                }
                return false;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return true; // cannot tell: refuse
            }
        }
    }

    /// <summary>What the app does when started elevated with --apply.</summary>
    public static class ElevatedApply
    {
        /// <summary>Reads the operations, refuses those the guard rejects, runs the rest, writes the result file.</summary>
        public static int Run(string opsPath, PathGuard guard, string backupDir)
        {
            if (!OpsFile.IsValidOpsPath(opsPath))
                return 2;
            List<FileOp> ops = OpsFile.Read(opsPath);
            var results = new List<OpResult>();
            foreach (FileOp op in ops)
            {
                string refused = guard.Check(op);
                results.Add(refused != null ? OpResult.Fail(op, "Refused: " + refused) : FileOps.Execute(op, backupDir));
            }
            OpsFile.WriteResults(OpsFile.ResultPathFor(opsPath), results);
            return 0;
        }
    }
}
