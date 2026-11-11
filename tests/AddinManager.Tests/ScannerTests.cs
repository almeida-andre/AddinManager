using System.IO;
using System.Linq;
using Grid.AddinManager.Core;
using Xunit;

namespace Grid.AddinManager.Tests
{
    public class ScannerTests
    {
        [Fact]
        public void Finds_on_and_off_manifests_in_year_folders()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2025\Alpha.addin", "Alpha");
                t.Manifest(t.UserAddins, @"2025\Beta.addin.disabled", "Beta");

                ScanResult r = ManifestScanner.Scan(t.Roots);

                Assert.Equal(2, r.Entries.Count);
                AddinEntry alpha = r.Entries.Single(e => e.Name == "Alpha");
                AddinEntry beta = r.Entries.Single(e => e.Name == "Beta");
                Assert.Equal(AddinState.On, alpha.State);
                Assert.Equal(AddinState.Off, beta.State);
                Assert.Equal(new[] { 2025 }, alpha.Years);
                Assert.Equal(AddinScope.CurrentUser, alpha.Scope);
                Assert.Equal(@"AppData\Addins\2025\Beta.addin", beta.Location);
                Assert.EndsWith(@"2025\Beta.addin", beta.BasePath);
                Assert.Empty(r.Problems);
            }
        }

        [Fact]
        public void Ignores_subfolders_and_non_year_folders_like_Revit_does()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2025\RhinoInside.Revit\SafeMode\RhinoInside.Revit.addin.disabled", "Rhino SafeMode");
                t.Manifest(t.UserAddins, @"Backup\Old.addin", "Old");
                t.Manifest(t.UserAddins, @"2025\Real.addin", "Real");

                ScanResult r = ManifestScanner.Scan(t.Roots);

                Assert.Equal(new[] { "Real" }, r.Entries.Select(e => e.Name));
            }
        }

        [Fact]
        public void Extension_case_does_not_matter()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.AllUsersAddins, @"2024\OffsiteWood.Revit.Addin", "Offsite");
                t.Manifest(t.AllUsersAddins, @"2024\Upper.ADDIN.Disabled", "Upper");

                ScanResult r = ManifestScanner.Scan(t.Roots);

                Assert.Equal(AddinState.On, r.Entries.Single(e => e.Name == "Offsite").State);
                AddinEntry upper = r.Entries.Single(e => e.Name == "Upper");
                Assert.Equal(AddinState.Off, upper.State);
                Assert.EndsWith("Upper.ADDIN.Disabled", upper.DisabledFile);
            }
        }

        [Fact]
        public void Both_files_present_is_a_duplicate_and_Revit_still_loads_it()
        {
            using (var t = new TempTree())
            {
                string on = t.Manifest(t.AllUsersAddins, @"2025\MKS.addin", "MKS");
                File.Copy(on, on + ".disabled");

                AddinEntry e = ManifestScanner.Scan(t.Roots).Entries.Single();

                Assert.Equal(AddinState.Duplicate, e.State);
                Assert.True(e.IsLoaded);
                Assert.True(e.DuplicateIdentical);
                Assert.Equal(AddinScope.AllUsers, e.Scope);
            }
        }

        [Fact]
        public void Reports_missing_assemblies_and_unreadable_manifests()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2026\Ghost.addin", "Ghost", withDll: false);
                t.Write(@"AppData\Autodesk\Revit\Addins\2026\Broken.addin", "<RevitAddIns><AddIn>&</AddIn>");

                ScanResult r = ManifestScanner.Scan(t.Roots);

                AddinEntry ghost = r.Entries.Single(e => e.Name == "Ghost");
                Assert.Single(ghost.MissingAssemblies);
                AddinEntry broken = r.Entries.Single(e => e.Name == "Broken");
                Assert.NotNull(broken.Problem);
            }
        }

        [Fact]
        public void Reads_a_utf8_file_that_declares_utf16_like_Revit_does()
        {
            using (var t = new TempTree())
            {
                // Bluebeam's real manifest: plain text, but the declaration says utf-16.
                t.Write(@"ProgramData\Autodesk\Revit\Addins\2025\bluebeamAddin21.addin",
                    "<?xml version=\"1.0\" encoding=\"utf-16\" standalone=\"no\"?>\r\n<RevitAddIns>\r\n  <AddIn Type=\"Application\">\r\n"
                    + "    <Name>Bluebeam Revu</Name>\r\n    <Assembly>x.dll</Assembly>\r\n  </AddIn>\r\n</RevitAddIns>");

                AddinEntry e = ManifestScanner.Scan(t.Roots).Entries.Single();

                Assert.Null(e.Problem);
                Assert.Equal("Bluebeam Revu", e.Name);
            }
        }

        [Fact]
        public void Reads_command_text_vendor_and_kind()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserAddins, @"2025\Tool.addin", "Do Things", type: "Command", vendor: "Boost Your BIM, www.byb.com");

                AddinEntry e = ManifestScanner.Scan(t.Roots).Entries.Single();

                Assert.Equal("Do Things", e.Name);
                Assert.Equal("ACME", e.Vendor); // the short <VendorId>, as Revit's Add-Ins Manager shows it
                Assert.Equal("Boost Your BIM, www.byb.com", e.VendorDescription);
                Assert.Equal("Command", e.Kind);
            }
        }

        [Fact]
        public void Bundle_components_give_years_from_series_ranges()
        {
            using (var t = new TempTree())
            {
                t.Manifest(t.UserBundles, @"FilterMore.bundle\Contents\2020\FilterMore2020.addin", "FilterMore");
                t.Manifest(t.UserBundles, @"FilterMore.bundle\Contents\2025\FilterMore.addin.disabled", "FilterMore");
                t.Manifest(t.UserBundles, @"FilterMore.bundle\Contents\version 2026\FilterMore.addin", "FilterMore");
                t.Write(@"AppData\Autodesk\ApplicationPlugins\FilterMore.bundle\PackageContents.xml",
                    "<ApplicationPackage Name=\"FilterMore\" Author=\"WiseBuild\">" +
                    "<CompanyDetails Name=\"Juan Osborne\" />" +
                    "<Components><RuntimeRequirements OS=\"Win64\" Platform=\"Revit|Revit Architecture\" SeriesMin=\"R2020\" SeriesMax=\"R2024\" />" +
                    "<ComponentEntry AppName=\"FilterMore\" ModuleName=\"./Contents/2020/FilterMore2020.addin\" /></Components>" +
                    "<Components><RuntimeRequirements Platform=\"Revit\" SeriesMin=\"R2025\" SeriesMax=\"R2025\" />" +
                    "<ComponentEntry ModuleName=\"./Contents/2025/FilterMore.addin\" /></Components>" +
                    "<Components><RuntimeRequirements Platform=\"Revit\" SeriesMin=\"R2026\" />" +
                    "<ComponentEntry ModuleName=\"./Contents/version 2026/FilterMore.addin\" /></Components>" +
                    "<Components><RuntimeRequirements Platform=\"Revit\" SeriesMin=\"R2027\" SeriesMax=\"R2027\" />" +
                    "<ComponentEntry ModuleName=\"./Contents/2027/NotInstalled.addin\" /></Components>" +
                    "</ApplicationPackage>");

                var entries = ManifestScanner.Scan(t.Roots).Entries;

                Assert.Equal(3, entries.Count);
                AddinEntry range = entries.Single(e => e.BasePath.EndsWith("FilterMore2020.addin"));
                Assert.Equal(new[] { 2020, 2021, 2022, 2023, 2024 }, range.Years);
                Assert.Equal("2020\u20132024", range.YearLabel);
                Assert.Equal("FilterMore.bundle", range.Bundle);
                Assert.Equal(AddinState.Off, entries.Single(e => e.Years.Contains(2025)).State);
                AddinEntry open = entries.Single(e => e.BasePath.Contains("version 2026"));
                Assert.True(open.OpenEnded);
                Assert.Equal("2026+", open.YearLabel);
            }
        }

        [Fact]
        public void Skips_bundles_for_other_products_and_folders_without_package_contents()
        {
            using (var t = new TempTree())
            {
                t.Write(@"AppData\Autodesk\ApplicationPlugins\SaveToWeb.bundle\PackageContents.xml",
                    "<ApplicationPackage Name=\"Save\"><Components><RuntimeRequirements Platform=\"AutoCAD*\" SeriesMin=\"R23.0\" />" +
                    "<ComponentEntry ModuleName=\"./Contents/AutoCAD/$(OS)/AcCloudAccess.dll\" /></Components></ApplicationPackage>");
                t.Manifest(t.AllUsersBundles, @"RoomFinishing.bundle\Contents\2024\RoomFinishes.addin.disabled", "Leftover");

                Assert.Empty(ManifestScanner.Scan(t.Roots).Entries);
            }
        }

        [Fact]
        public void Missing_roots_are_not_problems()
        {
            using (var t = new TempTree())
            {
                ScanResult r = ManifestScanner.Scan(t.Roots);
                Assert.Empty(r.Entries);
                Assert.Empty(r.Problems);
            }
        }

        [Theory]
        [InlineData(@"C:\a\X.addin", @"C:\a\X.addin")]
        [InlineData(@"C:\a\X.addin.disabled", @"C:\a\X.addin")]
        [InlineData(@"C:\a\X.Addin.DISABLED", @"C:\a\X.Addin")]
        [InlineData(@"C:\a\X.dll", null)]
        [InlineData(@"C:\a\X.addin.bak", null)]
        public void Base_path(string file, string expected)
        {
            Assert.Equal(expected, ManifestScanner.BasePathOf(file));
        }

        [Theory]
        [InlineData("ContentCatalog.Revit2024", "contentcatalogrevit")]
        [InlineData("ContentCatalog.Revit2025", "contentcatalogrevit")]
        [InlineData("FilterMore 2019", "filtermore")]
        [InlineData("BIM 42 Align", "bim42align")]
        [InlineData("Tool20245", "tool20245")]
        public void Name_key_drops_years_and_punctuation(string name, string expected)
        {
            Assert.Equal(expected, NameKey.For(name));
        }

        [Theory]
        [InlineData("R2024", 2024)]
        [InlineData("R2024.1", 2024)]
        [InlineData("R23.0", null)]
        [InlineData("", null)]
        public void Bundle_series(string series, int? expected)
        {
            Assert.Equal(expected, BundleParser.Year(series));
        }
    }
}
