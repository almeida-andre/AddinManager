using System;
using System.Collections.Generic;
using System.IO;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.Tests
{
    /// <summary>A throwaway folder tree shaped like the Revit add-in roots, deleted after each test.</summary>
    public sealed class TempTree : IDisposable
    {
        public TempTree()
        {
            Dir = Path.Combine(Path.GetTempPath(), "GridAddinManagerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Dir);
            AllUsersAddins = new AddinRoot(Path.Combine(Dir, @"ProgramData\Autodesk\Revit\Addins"), AddinScope.AllUsers, RootKind.AddinsFolder, @"ProgramData\Addins");
            UserAddins = new AddinRoot(Path.Combine(Dir, @"AppData\Autodesk\Revit\Addins"), AddinScope.CurrentUser, RootKind.AddinsFolder, @"AppData\Addins");
            AllUsersBundles = new AddinRoot(Path.Combine(Dir, @"ProgramData\Autodesk\ApplicationPlugins"), AddinScope.AllUsers, RootKind.Bundles, @"ProgramData\ApplicationPlugins");
            UserBundles = new AddinRoot(Path.Combine(Dir, @"AppData\Autodesk\ApplicationPlugins"), AddinScope.CurrentUser, RootKind.Bundles, @"AppData\ApplicationPlugins");
        }

        public string Dir { get; }
        public AddinRoot AllUsersAddins { get; }
        public AddinRoot UserAddins { get; }
        public AddinRoot AllUsersBundles { get; }
        public AddinRoot UserBundles { get; }
        public IReadOnlyList<AddinRoot> Roots => new[] { AllUsersAddins, UserAddins, AllUsersBundles, UserBundles };

        /// <summary>Writes a manifest (and, unless told not to, the DLL it names) and returns its path.</summary>
        public string Manifest(AddinRoot root, string relativePath, string name, string type = "Application",
            string vendor = "ACME, www.acme.com", bool withDll = true, string id = null)
        {
            string path = Path.Combine(root.Path, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tag = type == "Command" ? "Text" : "Name";
            File.WriteAllText(path,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<RevitAddIns>\n  <AddIn Type=\"" + type + "\">\n" +
                "    <" + tag + ">" + name + "</" + tag + ">\n" +
                "    <Assembly>" + name.Replace(" ", "") + ".dll</Assembly>\n" +
                (id != null ? "    <AddInId>" + id + "</AddInId>\n" : "") +
                "    <VendorId>ACME</VendorId>\n    <VendorDescription>" + vendor + "</VendorDescription>\n" +
                "  </AddIn>\n</RevitAddIns>\n");
            if (withDll)
            {
                string dll = Path.Combine(Path.GetDirectoryName(BaseOf(path)), name.Replace(" ", "") + ".dll");
                File.WriteAllText(dll, "");
            }
            return path;
        }

        public string Write(string relativePath, string text)
        {
            string path = Path.Combine(Dir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
            return path;
        }

        static string BaseOf(string path) => ManifestScanner.BasePathOf(path) ?? path;

        public void Dispose()
        {
            try
            {
                Directory.Delete(Dir, true);
            }
            catch (IOException)
            {
            }
        }
    }
}
