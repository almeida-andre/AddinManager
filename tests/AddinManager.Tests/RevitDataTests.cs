using System.IO;
using System.Linq;
using Grid.AddinManager.Core;
using Xunit;

namespace Grid.AddinManager.Tests
{
    public class RevitDataTests
    {
        const string PyRevit = "B39107C3-A1D7-47F4-A5A1-532DDF6EDB5D";
        const string Kinship = "1A2B3C4D-0000-4000-8000-000000000001";

        /// <summary>Revit's own record file, as the Revit 2025 Add-Ins Manager writes it.</summary>
        static void WriteSettings(TempTree t, int year, string json) =>
            t.Write(@"AppData\Autodesk\Revit\Autodesk Revit " + year + @"\AddinsData\AddInsSettings.json", json);

        static RevitAddinsData Data(TempTree t) => new RevitAddinsData(Path.Combine(t.Dir, @"AppData\Autodesk\Revit"));

        [Fact]
        public void Reads_vendor_id_and_addin_ids_from_the_manifest()
        {
            using (var t = new TempTree())
            {
                string path = t.Write(@"AppData\Autodesk\Revit\Addins\2025\Two.addin",
                    "<RevitAddIns>"
                    + "<AddIn Type=\"Application\"><Name>Main</Name><Assembly>a.dll</Assembly><AddInId>{" + PyRevit + "}</AddInId>"
                    + "<VendorId>eirannejad</VendorId><VendorDescription>Ehsan Iran-Nejad, www.pyrevit.org</VendorDescription></AddIn>"
                    + "<AddIn Type=\"Command\"><Text>Tool</Text><Assembly>a.dll</Assembly><ClientId>" + Kinship + "</ClientId></AddIn>"
                    + "</RevitAddIns>");

                ManifestInfo info = ManifestParser.Read(path);

                Assert.Equal("eirannejad", info.VendorId);
                Assert.Equal("Ehsan Iran-Nejad, www.pyrevit.org", info.VendorDescription);
                Assert.Equal(new[] { PyRevit, Kinship }, info.Parts.Select(p => p.Id));
                Assert.Equal("Tool", info.Parts[1].Name);
            }
        }

        [Fact]
        public void Load_time_comes_from_Revits_own_records()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2025\pyRevit.addin", "PyRevitLoader", id: PyRevit);
                t.Manifest(t.UserAddins, @"2025\Kinship.addin", "Kinship", id: Kinship);
                t.Manifest(t.UserAddins, @"2024\pyRevit.addin", "PyRevitLoader", id: PyRevit);
                t.Manifest(t.UserAddins, @"2025\NoId.addin", "NoId");
                WriteSettings(t, 2025, "{\"DisableAllAddIns\":false,\"AddInItemSettings\":["
                    + "{\"Disabled\":false,\"GUID\":\"" + PyRevit.ToLowerInvariant() + "\",\"LoadTime\":15524,\"Name\":\"PyRevitLoader\",\"Vendor\":\"eirannejad\"},"
                    + "{\"Disabled\":true,\"GUID\":\"" + Kinship + "\",\"LoadTime\":3576,\"Name\":\"Kinship\",\"Vendor\":\"ANDK\",\"Extra\":1}]}");
                var entries = ManifestScanner.Scan(t.Roots).Entries;
                RevitAddinsData data = Data(t);

                data.Annotate(entries);

                AddinEntry py2025 = entries.Single(e => e.Name == "PyRevitLoader" && e.Years[0] == 2025);
                Assert.Equal(15524, py2025.LoadTimeMs);
                Assert.Equal(2025, py2025.LoadTimeYear);
                Assert.False(py2025.DisabledInRevit);
                Assert.True(entries.Single(e => e.Name == "Kinship").DisabledInRevit);
                // Revit 2024 records nothing; a manifest without an id cannot be matched.
                Assert.Null(entries.Single(e => e.Name == "PyRevitLoader" && e.Years[0] == 2024).LoadTimeMs);
                Assert.Null(entries.Single(e => e.Name == "NoId").LoadTimeMs);
                Assert.Empty(data.YearsWithAllDisabled(new[] { 2024, 2025 }));
            }
        }

        [Fact]
        public void A_manifest_with_several_applications_adds_them_up()
        {
            using (var t = new TempTree())
            {
                t.Write(@"AppData\Autodesk\Revit\Addins\2026\IFC.addin",
                    "<RevitAddIns>"
                    + "<AddIn Type=\"Application\"><Name>BIM IFC Exporter</Name><Assembly>a.dll</Assembly><AddInId>" + PyRevit + "</AddInId><VendorId>IFCX</VendorId></AddIn>"
                    + "<AddIn Type=\"Application\"><Name>BIM IFC Importer</Name><Assembly>a.dll</Assembly><AddInId>" + Kinship + "</AddInId><VendorId>IFCX</VendorId></AddIn>"
                    + "</RevitAddIns>");
                WriteSettings(t, 2026, "{\"DisableAllAddIns\":true,\"AddInItemSettings\":["
                    + "{\"Disabled\":false,\"GUID\":\"" + PyRevit + "\",\"LoadTime\":400},"
                    + "{\"Disabled\":false,\"GUID\":\"" + Kinship + "\",\"LoadTime\":250}]}");
                var entries = ManifestScanner.Scan(t.Roots).Entries;
                RevitAddinsData data = Data(t);

                data.Annotate(entries);

                AddinEntry ifc = Assert.Single(entries);
                Assert.Equal(650, ifc.LoadTimeMs);
                Assert.Equal(new[] { "BIM IFC Exporter: 0.40 s", "BIM IFC Importer: 0.25 s" }, ifc.LoadTimeParts);
                Assert.Equal("IFCX", ifc.Vendor);
                Assert.Equal(new[] { 2026 }, data.YearsWithAllDisabled(new[] { 2025, 2026 }));
            }
        }

        [Fact]
        public void A_bundle_over_several_versions_uses_the_newest_record()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserBundles, @"F.bundle\Contents\2020\F.addin", "F", id: PyRevit);
                t.Write(@"AppData\Autodesk\ApplicationPlugins\F.bundle\PackageContents.xml",
                    "<ApplicationPackage Name=\"F\"><Components><RuntimeRequirements Platform=\"Revit\" SeriesMin=\"R2020\" SeriesMax=\"R2026\" />"
                    + "<ComponentEntry ModuleName=\"./Contents/2020/F.addin\" /></Components></ApplicationPackage>");
                WriteSettings(t, 2025, "{\"AddInItemSettings\":[{\"GUID\":\"" + PyRevit + "\",\"LoadTime\":900}]}");
                WriteSettings(t, 2026, "{\"AddInItemSettings\":[{\"GUID\":\"" + PyRevit + "\",\"LoadTime\":700}]}");
                var entries = ManifestScanner.Scan(t.Roots).Entries;

                Data(t).Annotate(entries);

                Assert.Equal(700, entries.Single().LoadTimeMs);
                Assert.Equal(2026, entries.Single().LoadTimeYear);
            }
        }

        [Fact]
        public void A_damaged_record_file_only_loses_the_load_times()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2025\pyRevit.addin", "PyRevitLoader", id: PyRevit);
                WriteSettings(t, 2025, "{\"AddInItemSettings\":[{\"GUID\":");
                var entries = ManifestScanner.Scan(t.Roots).Entries;

                Data(t).Annotate(entries);

                Assert.Null(entries.Single().LoadTimeMs);
            }
        }

        [Theory]
        [InlineData(15524, "15.5 s")]
        [InlineData(3576, "3.58 s")]
        [InlineData(638, "0.64 s")]
        [InlineData(3, "<0.01 s")]
        public void Seconds(double ms, string expected)
        {
            Assert.Equal(expected, RevitAddinsData.FormatSeconds(ms));
        }
    }
}
