using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.Sandbox
{
    /// <summary>
    /// A fake computer for the sandbox: the four add-in roots under a temp folder, filled with realistic manifests
    /// (several Revit versions, long names, a duplicate, a missing DLL, a bad manifest, bundles). Nothing outside the
    /// temp folder is touched.
    /// </summary>
    public sealed class FakeMachine
    {
        public FakeMachine(string dir, bool brokenBundle = false)
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
            Dir = dir;
            Roots = new[]
            {
                new AddinRoot(Path.Combine(dir, @"ProgramData\Autodesk\Revit\Addins"), AddinScope.AllUsers, RootKind.AddinsFolder, @"ProgramData\Addins"),
                new AddinRoot(Path.Combine(dir, @"AppData\Autodesk\Revit\Addins"), AddinScope.CurrentUser, RootKind.AddinsFolder, @"AppData\Addins"),
                new AddinRoot(Path.Combine(dir, @"ProgramData\Autodesk\ApplicationPlugins"), AddinScope.AllUsers, RootKind.Bundles, @"ProgramData\ApplicationPlugins"),
                new AddinRoot(Path.Combine(dir, @"AppData\Autodesk\ApplicationPlugins"), AddinScope.CurrentUser, RootKind.Bundles, @"AppData\ApplicationPlugins"),
            };
            Fill(brokenBundle);
            FakeTools.Write(this);
        }

        public string Dir { get; }
        public IReadOnlyList<AddinRoot> Roots { get; }
        AddinRoot AllUsers => Roots[0];
        AddinRoot Me => Roots[1];
        AddinRoot AllUsersBundles => Roots[2];
        AddinRoot MyBundles => Roots[3];

        /// <summary>
        /// A host over the fake folders. As on a real computer, files under ProgramData are "denied" to the user, so they
        /// go to the elevator; <paramref name="declineAdmin"/> plays a user answering No to the Windows prompt.
        /// </summary>
        public MachineHost Host(bool declineAdmin = false, IReadOnlyList<int> running = null)
        {
            var runner = new ChangeRunner(new FakeElevator(declineAdmin), new ChangeLog(Path.Combine(Dir, "changes.log")),
                Path.Combine(Dir, "backup"),
                (op, backup) => op.Source.Contains(@"\ProgramData\") ? OpResult.Denied(op) : FileOps.Execute(op, backup));
            return new MachineHost(Roots, runner, new ProfileStore(Path.Combine(Dir, "profiles.json")),
                () => new[] { 2024, 2025, 2026 }, () => running ?? new[] { 2025 },
                new RevitAddinsData(Path.Combine(Dir, @"AppData\Autodesk\Revit")),
                FakeTools.RibbonFolder(Dir), () => FakeTools.ScanPyRevit(Dir), new ToolNoteStore(FakeTools.NotesFile(Dir)));
        }

        /// <summary>Load times (ms) Revit 2025 "measured" for the fake add-ins; 2026 gets a little less.</summary>
        static readonly Dictionary<string, double> LoadTimes = new Dictionary<string, double>
        {
            ["PyRevitLoader"] = 15524, ["Kinship"] = 3576, ["Rhino.Inside.Revit"] = 2648, ["ModPlus"] = 1850,
            ["FilterMore"] = 740, ["DiRoots.One"] = 617, ["ProSheets"] = 473, ["D5 Converter"] = 210,
            ["MKS Revit Tools"] = 160, ["Revit IFC"] = 120, ["RevitLookup"] = 95, ["Worksharing Monitor"] = 88,
            ["Esquadrias"] = 46, ["eTransmit for Revit"] = 33, ["Total Carbon Analysis for Revit: embodied carbon early-stage estimator"] = 31,
            ["BatchPrint"] = 18, ["Effortless Views"] = 13, ["AlignTag"] = 3, ["Bluebeam Revu Plugin"] = 1210,
        };

        static readonly Dictionary<string, string> VendorIds = new Dictionary<string, string>
        {
            ["Autodesk, www.autodesk.com"] = "ADSK", ["Autodesk"] = "ADSK", ["DiRoots"] = "www.diroots.com",
            ["Bluebeam, Inc."] = "Bluebeam", ["D5 Render"] = "D5", ["Robert McNeel & Associates"] = "com.mcneel",
            ["Eirik Wahl & Ehsan Iran-Nejad"] = "eirannejad", ["Lookup Foundation"] = "Lookup", ["Kinship"] = "ANDK",
            ["Effortless BIM"] = "Effortless", ["Content Catalog"] = "CCAT", ["Grid"] = "GRID",
            ["Juan Osborne - WiseBuild.es"] = "JuanOsborne", ["BIM 42"] = "BM42",
        };

        /// <summary>The same add-in keeps its id in every version, as most vendors do.</summary>
        static string IdFor(string name)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
                return new Guid(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(name))).ToString();
        }

        /// <summary>Revit's own AddInsSettings.json for 2025 and 2026 (Revit 2024 writes none).</summary>
        void WriteRevitRecords()
        {
            foreach (int year in new[] { 2025, 2026 })
            {
                var items = LoadTimes.Select(kv =>
                    "{\"Disabled\":" + (year == 2025 && kv.Key == "Effortless Views" ? "true" : "false")
                    + ",\"GUID\":\"" + IdFor(kv.Key) + "\",\"LoadTime\":" + Math.Round(year == 2025 ? kv.Value : kv.Value * 0.9)
                    + ",\"Name\":\"" + kv.Key + "\",\"Vendor\":\"X\"}");
                Write(Path.Combine(Dir, @"AppData\Autodesk\Revit\Autodesk Revit " + year + @"\AddinsData\AddInsSettings.json"),
                    "{\"DisableAllAddIns\":false,\"AddInItemSettings\":[" + string.Join(",", items) + "]}");
            }
        }

        void Fill(bool brokenBundle)
        {
            WriteRevitRecords();
            foreach (int y in new[] { 2024, 2025, 2026 })
            {
                Add(AllUsers, y, "Autodesk.BatchPrint", "BatchPrint", "Autodesk, www.autodesk.com");
                Add(AllUsers, y, "Autodesk.eTransmitApplication", "eTransmit for Revit", "Autodesk, www.autodesk.com");
                Add(AllUsers, y, "Autodesk.WorksharingMonitor.Application", "Worksharing Monitor", "Autodesk, www.autodesk.com", on: y != 2024);
                Add(AllUsers, y, "Autodesk.TotalCarbonAnalysis", "Total Carbon Analysis for Revit: embodied carbon early-stage estimator", "Autodesk");
                Add(AllUsers, y, "DiRoots.One", "DiRoots.One", "DiRoots", on: y == 2026);
                Add(AllUsers, y, "DiRoots.ProSheets", "ProSheets", "DiRoots");
                Add(AllUsers, y, "bluebeamAddin21", "Bluebeam Revu Plugin", "Bluebeam, Inc.", on: y != 2025);
                Add(AllUsers, y, "D5Converter", "D5 Converter", "D5 Render");
                Add(AllUsers, y, "RhinoInside.Revit", "Rhino.Inside.Revit", "Robert McNeel & Associates");
                Add(Me, y, "pyRevit", "PyRevitLoader", "Eirik Wahl & Ehsan Iran-Nejad");
                Add(Me, y, "RevitLookup", "RevitLookup", "Lookup Foundation", on: y != 2024);
                Add(Me, y, "Kinship", "Kinship", "Kinship");
                Add(Me, y, "ModPlus", "ModPlus", "ModPlus");
                Add(Me, y, "Effortless.Views", "Effortless Views", "Effortless BIM", on: y != 2024);
            }
            Add(AllUsers, 2023, "D5Converter", "D5 Converter", "D5 Render");
            Add(AllUsers, 2023, "ContentCatalog.Revit2023", "ContentCatalog.Revit2023", "Content Catalog");
            Add(Me, 2025, "Grid.Esquadrias", "Esquadrias", "Grid");
            Add(Me, 2026, "Grid.Esquadrias", "Esquadrias", "Grid");

            // Duplicates left by a copy-then-delete tool without admin rights.
            foreach (int y in new[] { 2024, 2025 })
            {
                string mks = Add(AllUsers, y, "MKS", "MKS Revit Tools", "MKS");
                File.Copy(mks, mks + ".disabled");
            }
            // Manifest whose DLL is gone, also for a Revit version that is not installed.
            Add(AllUsers, 2026, "Vyssuals", "Vyssuals", "Vyssuals", dll: false);
            Add(Me, 2027, "Vyssuals", "Vyssuals", "Vyssuals", dll: false);
            // A manifest that is not valid XML.
            Write(Path.Combine(Me.Path, @"2025\OldTool.addin"), "<RevitAddIns><AddIn Type=\"Application\"><Name>Old & broken</Name></AddIn>");

            Bundle(MyBundles, "FilterMore.bundle", "FilterMore", "Juan Osborne - WiseBuild.es",
                new[] { "2020|2024|2020/FilterMore2020.addin", "2025|2025|2025/FilterMore.addin", "2026|2026|2026/FilterMore.addin" });
            Bundle(MyBundles, "BIM 42 Align.bundle", "AlignTag", "BIM 42",
                new[] { "2024|2024|2024/AlignTag.addin", "2025|2025|2025/AlignTag.addin", "2026|2026|2026/AlignTag.addin" });
            Bundle(AllUsersBundles, "IFC 2025.bundle", "Revit IFC", "Autodesk", new[] { "2025|2025|2025/Revit.IFC.addin" });
            if (brokenBundle)
                Write(Path.Combine(AllUsersBundles.Path, @"Broken.bundle\PackageContents.xml"), "<ApplicationPackage><Components>");
        }

        string Add(AddinRoot root, int year, string file, string name, string vendor, bool on = true, bool dll = true)
        {
            string dir = Path.Combine(root.Path, year.ToString());
            string path = Path.Combine(dir, file + ".addin" + (on ? "" : ".disabled"));
            WriteManifest(path, name, vendor, file + @"\" + file + ".dll", dll);
            return path;
        }

        void Bundle(AddinRoot root, string folder, string name, string vendor, string[] components)
        {
            string bundle = Path.Combine(root.Path, folder);
            var xml = "<ApplicationPackage SchemaVersion=\"1.0\" AutodeskProduct=\"Revit\" Name=\"" + name + "\">"
                + "<CompanyDetails Name=\"" + vendor + "\" />";
            foreach (string c in components)
            {
                string[] p = c.Split('|');
                xml += "<Components><RuntimeRequirements OS=\"Win64\" Platform=\"Revit\" SeriesMin=\"R" + p[0] + "\" SeriesMax=\"R" + p[1] + "\" />"
                    + "<ComponentEntry AppName=\"" + name + "\" ModuleName=\"./Contents/" + p[2] + "\" /></Components>";
                WriteManifest(Path.Combine(bundle, "Contents", p[2].Replace('/', '\\')), name, vendor, name + ".dll", true);
            }
            Write(Path.Combine(bundle, "PackageContents.xml"), xml + "</ApplicationPackage>");
        }

        static void WriteManifest(string path, string name, string vendor, string assembly, bool dll)
        {
            Write(path,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<RevitAddIns>\n  <AddIn Type=\"Application\">\n"
                + "    <Name>" + System.Security.SecurityElement.Escape(name) + "</Name>\n"
                + "    <Assembly>" + assembly + "</Assembly>\n"
                + "    <AddInId>" + IdFor(name) + "</AddInId>\n"
                + "    <VendorId>" + (VendorIds.TryGetValue(vendor, out string vendorId) ? vendorId : vendor.Split(' ')[0])
                + "</VendorId>\n    <VendorDescription>" + System.Security.SecurityElement.Escape(vendor) + "</VendorDescription>\n"
                + "  </AddIn>\n</RevitAddIns>\n");
            if (dll)
                Write(Path.Combine(Path.GetDirectoryName(path), assembly), "");
        }

        static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        sealed class FakeElevator : IElevator
        {
            readonly bool _decline;

            public FakeElevator(bool decline)
            {
                _decline = decline;
            }

            public IReadOnlyList<OpResult> Run(IReadOnlyList<FileOp> ops)
            {
                if (_decline)
                    throw new ElevationDeclinedException();
                return ops.Select(o => FileOps.Execute(o, Path.GetTempPath())).ToList();
            }
        }
    }
}
