using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grid.AddinManager.Core;
using Xunit;

namespace Grid.AddinManager.Tests
{
    /// <summary>The Tools tab's data: tooltips, pyRevit folders, the merged catalog and the user's notes.</summary>
    public class ToolTests
    {
        // ---------------------------------------------------------------- tooltip text

        [Fact]
        public void Clean_drops_pyRevit_footer_and_separator_lines()
        {
            string tip = "\n________________\nDescrição:\n\nGrava em JSON.\n\n\n\nNão altera o modelo.\n________________\n\n"
                         + "Bundle Name:\nInventarioCasework (pushbutton)\n\nAuthor(s):\nGRID";

            Assert.Equal("Descrição:\n\nGrava em JSON.\n\nNão altera o modelo.", ToolText.Clean(tip));
            Assert.Equal("Grava em JSON.", ToolText.Summary(ToolText.Clean(tip)));
        }

        [Fact]
        public void Clean_of_a_footer_only_tooltip_is_null()
        {
            Assert.Null(ToolText.Clean("Bundle Name:\nCotasCurtainWall (pushbutton)\n\nAuthor(s):\nGRID"));
            Assert.Null(ToolText.Clean("   "));
            Assert.Null(ToolText.Summary(null));
        }

        [Fact]
        public void Clean_keeps_ordinary_tooltips()
        {
            Assert.Equal("Opens Kinship Search Engine.", ToolText.Clean("Opens Kinship Search Engine.\r\n"));
        }

        // ---------------------------------------------------------------- pyRevit folders

        [Fact]
        public void Yaml_reads_plain_quoted_block_and_localized_values()
        {
            Assert.Equal("Esquadrias", PyRevitScanner.YamlValue("title: Esquadrias\nauthor: X", "title"));
            Assert.Equal("Copiar: níveis", PyRevitScanner.YamlValue("title: \"Copiar: níveis\"", "title"));
            Assert.Equal("Line one\nLine two", PyRevitScanner.YamlValue("tooltip: |\n  Line one\n  Line two\nauthor: X", "tooltip"));
            Assert.Equal("Folded text here", PyRevitScanner.YamlValue("tooltip: >\n  Folded text\n  here\n", "tooltip"));
            Assert.Equal("Profile Generator", PyRevitScanner.YamlValue("title:\n  pt_br: Gerar Perfis\n  en_us: Profile Generator\n", "title"));
            Assert.Equal("Gerar Perfis", PyRevitScanner.YamlValue("title:\n  pt_br: Gerar Perfis\n", "title"));
            Assert.Null(PyRevitScanner.YamlValue("author: X", "title"));
        }

        [Fact]
        public void Python_title_doc_and_module_docstring()
        {
            Assert.Equal("Puxadores", PyRevitScanner.PythonString("__title__ = 'Puxadores'\n", "__title__"));
            Assert.Equal("Two\nlines", PyRevitScanner.PythonString("__doc__ = \"\"\"Two\nlines\"\"\"\n", "__doc__"));
            Assert.Equal("Docstring.", PyRevitScanner.ModuleDocstring("# -*- coding: utf-8 -*-\n\n\"\"\"Docstring.\"\"\"\nimport x\n"));
            Assert.Null(PyRevitScanner.ModuleDocstring("import x\n\"\"\"Not first.\"\"\""));
        }

        [Fact]
        public void Config_lists_user_folders_and_disabled_extensions()
        {
            string ini = "[core]\nuserextensions = [\"C:\\\\A\\\\PyRevit\",\"D:\\\\B\"]\n\n[EF-Tools.extension]\ndisabled = true\n\n"
                         + "[pyRevitTools.extension]\ndisabled = false\n";

            Assert.Equal(new[] { @"C:\A\PyRevit", @"D:\B" }, PyRevitScanner.ReadUserExtensions(ini));
            Assert.Equal(new[] { "EF-Tools.extension" }, PyRevitScanner.ReadDisabled(ini));
        }

        [Fact]
        public void Scan_walks_tabs_panels_stacks_and_pulldowns()
        {
            using (var t = new TempTree())
            {
                string tab = @"ext\My Tools.extension\Lab.tab\";
                t.Write(tab + @"Model.panel\bundle.yaml", "title: Modelo\n");
                t.Write(tab + @"Model.panel\Split Wall.pushbutton\bundle.yaml", "title: Split Wall\ntooltip: Splits a wall by levels.\n");
                t.Write(tab + @"Model.panel\Split Wall.pushbutton\icon.png", "png");
                t.Write(tab + @"Model.panel\Tools.stack\Menu.pulldown\Inner.pushbutton\script.py", "\"\"\"Inner tool.\"\"\"\n");
                t.Write(tab + @"Model.panel\Tools.stack\Help.urlbutton\bundle.yaml", "title: Help\n");
                t.Write(tab + @"Model.panel\lib\helper.py", "x = 1\n");

                PyRevitExtension ext = PyRevitScanner.Scan(new[] { Path.Combine(t.Dir, "ext") },
                    "[My Tools.extension]\ndisabled = true\n").Single();

                Assert.Equal("My Tools", ext.Name);
                Assert.True(ext.Disabled);
                // Folders in name order; lib\ is not a button.
                Assert.Equal(new[] { "Split Wall", "Help", "Inner" }, ext.Tools.Select(x => x.Name));
                PyRevitTool split = ext.Tools.Single(x => x.Name == "Split Wall");
                Assert.Equal("Lab", split.Tab);
                Assert.Equal("Modelo", split.Panel);
                Assert.Equal("Splits a wall by levels.", split.ToolTip);
                Assert.EndsWith("icon.png", split.IconFile);
                PyRevitTool inner = ext.Tools.Single(x => x.Name == "Inner");
                Assert.Equal("Menu", inner.Group);
                Assert.Equal("Inner tool.", inner.ToolTip);
                Assert.Null(ext.Tools.Single(x => x.Name == "Help").Group);
            }
        }

        // ---------------------------------------------------------------- catalog

        static AddinEntry Addin(TempTree t, int year, string name, string dll, bool on = true)
        {
            string manifest = t.Manifest(t.AllUsersAddins, year + @"\" + name + ".addin" + (on ? "" : ".disabled"), name);
            return new AddinEntry
            {
                Name = name,
                Vendor = "V",
                Years = new[] { year },
                Root = t.AllUsersAddins,
                EnabledFile = on ? manifest : null,
                DisabledFile = on ? null : manifest,
                Assemblies = new[] { dll },
            };
        }

        static RibbonTool Tool(string tab, string panel, string name, string dll, string tip = null, string group = null) =>
            new RibbonTool { Tab = tab, Panel = panel, Name = name, Group = group, Assembly = dll, ToolTip = tip };

        [Fact]
        public void Same_tool_in_two_versions_is_one_entry_with_both_years_and_the_newest_tooltip()
        {
            using (var t = new TempTree())
            {
                string dll25 = Path.Combine(t.Dir, @"Addins\2025\DiRoots\DiRoots.dll");
                string dll26 = Path.Combine(t.Dir, @"Addins\2026\DiRoots\DiRoots.dll");
                var addins = new[] { Addin(t, 2025, "DiRoots.One", dll25, on: false), Addin(t, 2026, "DiRoots.One", dll26) };
                var s25 = new RibbonSnapshot { Year = 2025, Tools = { Tool("DiRootsOne", "Data IO", "SheetLink", dll25, "Old text") } };
                var s26 = new RibbonSnapshot { Year = 2026, Tools = { Tool("DiRootsOne", "Data IO", "SheetLink", dll26, "New text") } };

                ToolEntry tool = ToolCatalog.Build(new[] { s26, s25 }, addins, null, null).Tools.Single();

                Assert.Equal(new[] { 2025, 2026 }, tool.Years);
                Assert.Equal("New text", tool.Description);
                Assert.Equal("DiRoots.One", tool.Plugin);
                Assert.Equal(ToolCatalog.KindAddin, tool.PluginKind);
                Assert.Equal(2, tool.Addins.Count);
                Assert.Equal("2025–2026", tool.YearLabel);
            }
        }

        [Fact]
        public void PyRevit_dll_names_the_extension_and_ties_the_tool_to_the_loader()
        {
            using (var t = new TempTree())
            {
                AddinEntry loader = Addin(t, 2026, "PyRevitLoader", Path.Combine(t.Dir, @"pyRevit\bin\pyRevitLoader.dll"));
                var snapshot = new RibbonSnapshot
                {
                    Year = 2026,
                    Tools =
                    {
                        Tool("GRIDLab", "ADG", "Door Panel", @"C:\x\pyRevit_2026_eb6ce9c5db635dd7_pyrevit-GRIDLab.dll"),
                        Tool("pyRevit", "Selection", "Select Similar", @"C:\x\pyRevit_2026_7a9b71b807440468_pyRevitTools.dll"),
                    },
                };

                List<ToolEntry> tools = ToolCatalog.Build(new[] { snapshot }, new[] { loader }, null, null).Tools;

                ToolEntry door = tools.Single(x => x.Name == "Door Panel");
                Assert.Equal("pyrevit-GRIDLab", door.Plugin);
                Assert.Equal(ToolCatalog.KindPyRevit, door.PluginKind);
                Assert.Same(loader, door.Addins.Single());
                Assert.Equal("pyRevit", tools.Single(x => x.Name == "Select Similar").Plugin);
            }
        }

        [Fact]
        public void Loader_dll_in_a_parent_folder_still_finds_the_addin_but_the_shared_addins_folder_does_not()
        {
            using (var t = new TempTree())
            {
                string root = Path.Combine(t.Dir, @"ProgramData\Autodesk\Revit\Addins\2026");
                AddinEntry rhino = Addin(t, 2026, "Rhino.Inside", Path.Combine(root, @"RhinoInside.Revit\RhinoInside.Revit.dll"));
                AddinEntry loose = Addin(t, 2026, "Loose", Path.Combine(root, "Loose.dll"));
                var snapshot = new RibbonSnapshot
                {
                    Year = 2026,
                    Tools =
                    {
                        Tool("Rhino.Inside", "More", "About", Path.Combine(root, @"RhinoInside.Revit\R9\RhinoInside.Revit.AddIn.dll")),
                        Tool("Rhino.Inside", "Grasshopper", "Wire", null), // made without the Revit API: no DLL
                        Tool("Other", "P", "Thing", Path.Combine(root, @"Other\Other.dll")),
                    },
                };

                List<ToolEntry> tools = ToolCatalog.Build(new[] { snapshot }, new[] { rhino, loose }, null, null).Tools;

                Assert.Equal("Rhino.Inside", tools.Single(x => x.Name == "About").Plugin);
                Assert.Equal("Rhino.Inside", tools.Single(x => x.Name == "Wire").Plugin); // from its tab's neighbours
                ToolEntry other = tools.Single(x => x.Name == "Thing");
                Assert.Equal("Other", other.Plugin); // the tab's name, not "Loose"
                Assert.Equal(ToolCatalog.KindUnknown, other.PluginKind);
            }
        }

        [Fact]
        public void PyRevit_folders_add_tools_only_for_extensions_no_ribbon_shows()
        {
            var onRibbon = new PyRevitExtension { Name = "pyrevit-GRIDLab" };
            onRibbon.Tools.Add(new PyRevitTool { Tab = "GRIDLab", Panel = "ADG", Name = "Door Panel", BundleFolder = @"C:\b\Door.pushbutton" });
            onRibbon.Tools.Add(new PyRevitTool { Tab = "GRIDLab", Panel = "ADG", Name = "Hidden bundle" });
            var off = new PyRevitExtension { Name = "EF-Tools", Disabled = true };
            off.Tools.Add(new PyRevitTool { Tab = "EF-Tools", Panel = "Views", Name = "Align Views", ToolTip = "Aligns views." });
            var snapshot = new RibbonSnapshot
            {
                Year = 2026,
                Tools = { Tool("GRIDLab", "ADG", "Door Panel", @"C:\x\pyRevit_2026_eb6ce9c5db635dd7_pyrevit-GRIDLab.dll") },
            };

            List<ToolEntry> tools = ToolCatalog.Build(new[] { snapshot }, new AddinEntry[0], new[] { onRibbon, off }, null).Tools;

            Assert.Equal(new[] { "Align Views", "Door Panel" }, tools.Select(x => x.Name).OrderBy(n => n));
            Assert.Equal(@"C:\b\Door.pushbutton", tools.Single(x => x.Name == "Door Panel").BundleFolder);
            ToolEntry align = tools.Single(x => x.Name == "Align Views");
            Assert.Equal(ToolSource.PyRevitFolder, align.Source);
            Assert.True(align.ExtensionDisabled);
            Assert.Equal("EF-Tools", align.Plugin);
            Assert.Empty(align.Years);
            Assert.Equal("Aligns views.", align.Summary);
        }

        // ---------------------------------------------------------------- files

        [Fact]
        public void Snapshot_and_notes_survive_a_round_trip()
        {
            using (var t = new TempTree())
            {
                string folder = Path.Combine(t.Dir, "ribbon");
                var snapshot = new RibbonSnapshot { Year = 2026, Captured = "2026-11-19 10:05:08", Tools = { Tool("Tab", "Panel", "Ção", @"C:\a.dll", "Tip") } };
                RibbonFiles.Save(snapshot, RibbonFiles.FileFor(folder, 2026));
                RibbonFiles.Save(snapshot, RibbonFiles.FileFor(folder, 2026)); // replaces the old file

                ToolInventory inventory = ToolCatalog.Load(folder, new AddinEntry[0], null);
                Assert.Equal("Ção", inventory.Tools.Single().Name);
                Assert.Equal("2026-11-19 10:05:08", inventory.Snapshots[2026].Captured);

                var store = new ToolNoteStore(Path.Combine(t.Dir, @"notes\tool-notes.json"));
                string key = RibbonFiles.ToolKey("Tab", "Panel", null, "Ção");
                store.Save(new[]
                {
                    new ToolNote { Key = key, Note = "Use it", Tags = "a, b, a", Favorite = true },
                    new ToolNote { Key = "empty" }, // dropped
                });
                Dictionary<string, ToolNote> notes = store.Load();
                Assert.Single(notes);
                Assert.True(notes[key].Favorite);
                Assert.Equal(new[] { "a", "b" }, ToolNote.SplitTags(notes[key].Tags));
            }
        }

        [Fact]
        public void Tool_key_ignores_case_and_line_breaks_and_icon_names_are_file_safe()
        {
            Assert.Equal(RibbonFiles.ToolKey("GRIDLab", "ArqViz", null, "Copiar\nNiveis"), RibbonFiles.ToolKey("gridlab", "ArqViz", "", "copiar  niveis"));
            string icon = RibbonFiles.IconName(RibbonFiles.ToolKey("A/B", "C:D", null, "E*?"));
            Assert.Matches("^[0-9a-f]{16}\\.png$", icon);
        }

        [Fact]
        public void Bad_snapshot_file_is_reported_not_thrown()
        {
            using (var t = new TempTree())
            {
                t.Write(@"ribbon\ribbon-2025.json", "{ not json");

                ToolInventory inventory = ToolCatalog.Load(Path.Combine(t.Dir, "ribbon"), new AddinEntry[0], null);

                Assert.Empty(inventory.Tools);
                Assert.Contains(inventory.Problems, p => p.StartsWith("ribbon-2025.json"));
            }
        }
    }
}
