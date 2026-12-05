using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Grid.AddinManager.Core;

namespace Grid.AddinManager.Sandbox
{
    /// <summary>
    /// The Tools tab's data on the fake computer: ribbon snapshots for Revit 2025 and 2026 (none for 2024, so the window
    /// asks to open it once), drawn icons, two pyRevit extensions (one off, one on the ribbon) and a few notes.
    /// </summary>
    public static class FakeTools
    {
        public static string RibbonFolder(string dir) => Path.Combine(dir, "ribbon");
        public static string PyRevitRoot(string dir) => Path.Combine(dir, "pyRevitExtensions");
        public static string NotesFile(string dir) => Path.Combine(dir, "tool-notes.json");

        /// <summary>pyRevit config: PMARTINS turned off.</summary>
        public const string PyRevitConfig = "[core]\nuserextensions = []\n\n[pyrevit-PMARTINS.extension]\ndisabled = true\n";

        public static List<PyRevitExtension> ScanPyRevit(string dir) =>
            PyRevitScanner.Scan(new[] { PyRevitRoot(dir) }, PyRevitConfig);

        public static void Write(FakeMachine m)
        {
            string ribbon = RibbonFolder(m.Dir);
            string icons = RibbonFiles.IconFolder(ribbon);
            Directory.CreateDirectory(icons);
            foreach (int year in new[] { 2025, 2026 })
            {
                var snapshot = new RibbonSnapshot
                {
                    Year = year,
                    Captured = (year == 2026 ? DateTime.Now.AddMinutes(-12) : new DateTime(2026, 11, 12, 17, 40, 0))
                        .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    RevitBuild = year == 2026 ? "26.5.10.38" : "25.4.30.12",
                };
                foreach (Spec s in Specs(m, year))
                {
                    string key = RibbonFiles.ToolKey(s.Tab, s.Panel, s.Group, s.Name);
                    string icon = RibbonFiles.IconName(key);
                    DrawIcon(Path.Combine(icons, icon), s.Color, s.Name);
                    snapshot.Tools.Add(new RibbonTool
                    {
                        Tab = s.Tab, Panel = s.Panel, Group = s.Group, Name = s.Name, ToolTip = s.Tip, Assembly = s.Dll,
                        ClassName = s.Dll == null ? null : "Fake." + s.Name.Replace(" ", ""), Icon = icon,
                        CommandId = "CustomCtrl_%CustomCtrl_%" + s.Tab + "%" + s.Panel + "%" + s.Name,
                    });
                }
                RibbonFiles.Save(snapshot, RibbonFiles.FileFor(ribbon, year));
            }
            WritePyRevit(PyRevitRoot(m.Dir));
            WriteNotes(m.Dir);
        }

        sealed class Spec
        {
            public string Tab, Panel, Group, Name, Tip, Dll;
            public Color Color;
        }

        static IEnumerable<Spec> Specs(FakeMachine m, int year)
        {
            string addins = Path.Combine(m.Dir, @"ProgramData\Autodesk\Revit\Addins", year.ToString());
            string mine = Path.Combine(m.Dir, @"AppData\Autodesk\Revit\Addins", year.ToString());
            string pyrevit = Path.Combine(m.Dir, @"AppData\pyRevit", year.ToString());
            string gridlab = Path.Combine(pyrevit, "pyRevit_" + year + "_eb6ce9c5db635dd7_pyrevit-GRIDLab.dll");
            string tools = Path.Combine(pyrevit, "pyRevit_" + year + "_7a9b71b807440468_pyRevitTools.dll");
            string diroots = Path.Combine(addins, @"DiRoots.One\DiRoots.One.dll");
            string bluebeam = Path.Combine(addins, @"bluebeamAddin21\bluebeamAddin21.dll");
            string rhino = Path.Combine(addins, @"RhinoInside.Revit\RhinoInside.Revit.dll");
            string kinship = Path.Combine(mine, @"Kinship\Kinship.dll");
            Color blue = Color.FromRgb(0x38, 0x90, 0xC2), teal = Color.FromRgb(0x0F, 0x76, 0x6E), ink = Color.FromRgb(0x27, 0x27, 0x2A),
                red = Color.FromRgb(0xB9, 0x1C, 0x1C), amber = Color.FromRgb(0xB4, 0x53, 0x09), violet = Color.FromRgb(0x6D, 0x28, 0xD9);

            Spec S(string tab, string panel, string group, string name, string tip, string dll, Color c) =>
                new Spec { Tab = tab, Panel = panel, Group = group, Name = name, Tip = tip, Dll = dll, Color = c };

            yield return S("GRIDLab", "Compatibilização", null, "Verificar Interferências",
                "Clash entre dois grupos de elementos (A × B), com lista navegável e caixas de corte.\n\n\nBundle Name:\nInterferenceCheck (pushbutton)\n\nAuthor(s):\nGRID", gridlab, teal);
            yield return S("GRIDLab", "Marcenaria", null, "Inventário Casework",
                "\n______________________________\nDescrição:\n\nGrava em JSON tudo o que o configurador precisa saber das famílias de marcenaria do modelo aberto.\nNão altera o modelo.\n\nBundle Name:\nInventarioCasework (pushbutton)", gridlab, teal);
            yield return S("GRIDLab", "Modelo", null, "Mudar de Nivel",
                "Altera o nível de referência, nível base ou restrição base dos elementos selecionados sem mudar sua posição.\n\nBundle Name:\nMudardeNivel (pushbutton)", gridlab, teal);
            yield return S("GRIDLab", "ArqViz", "00", "Copiar Niveis do Link", "Copia níveis selecionados de um link para o arquivo atual.", gridlab, teal);
            yield return S("GRIDLab", "ArqViz", "00", "Cotas CurtainWall", "Bundle Name:\nCotasCurtainWall (pushbutton)\n\nAuthor(s):\nGRID", gridlab, teal);
            yield return S("pyRevit", "Selection", null, "Select Similar", "Selects elements similar to the current selection.", tools, ink);
            yield return S("pyRevit", "Drawing Set", "Sheets", "Renumber Sheets", "Renumber the selected sheets by a pattern.", tools, ink);
            yield return S("pyRevit", "Analysis", null, "Find Unused Views", "Lists views that are not placed on any sheet.", tools, ink);
            yield return S("Add-Ins", "Kinship", null, "Search", "Opens Kinship Search Engine.", kinship, violet);
            yield return S("Add-Ins", "Kinship", null, "New Project", "New project from template.", kinship, violet);
            yield return S("Add-Ins", "Bluebeam", null, "Revu Export", "Creates PDFs of the selected sheets with Bluebeam Revu.", bluebeam, red);
            yield return S("Rhino.Inside", "More", null, "Start", "Loads Rhinoceros inside this Revit session", rhino, ink);
            yield return S("Rhino.Inside", "Grasshopper", null, "Grasshopper Player", "Runs a Grasshopper definition without opening the editor.", null, ink);
            if (year == 2026) // DiRoots.One is on only in 2026 on this fake computer
            {
                yield return S("DiRootsOne", "Data IO", null, "SheetLink", "Sincronize facilmente os dados do modelo entre Revit e Excel", diroots, blue);
                yield return S("DiRootsOne", "Views and Sheets", null, "SheetGen", "SheetGen ajuda a gerir folhas: criar, modificar e apagar folhas em lote.", diroots, blue);
                yield return S("DiRootsOne", "Utility", null, "ReOrdering", "Numeração dinâmica de elementos ao longo de um caminho.", diroots, blue);
                yield return S("DiRootsOne", " Point Cloud", "Select Points", "Select Between Levels", "Selecione os pontos entre os níveis inicial e final.", diroots, blue);
                yield return S("GRID C#", "Esquadrias", null, "Esquadrias",
                    "Window and door profiles built from DWG blocks.", Path.Combine(mine, @"Grid.Esquadrias\Grid.Esquadrias.dll"), amber);
            }
        }

        static void WritePyRevit(string root)
        {
            string pm = Path.Combine(root, "pyrevit-PMARTINS.extension", "PMARTINS.tab");
            File(Path.Combine(pm, @"Esquadrias.panel\bundle.yaml"), "title: Esquadrias\n");
            File(Path.Combine(pm, @"Esquadrias.panel\Gerar Perfis.pushbutton\bundle.yaml"),
                "title:\n  en_us: Profile Generator\n  pt_br: Gerar Perfis\ntooltip: |\n  Builds profile families from DWG blocks.\n  Pick the catalog file first.\n");
            File(Path.Combine(pm, @"Esquadrias.panel\Quadro.stack\Quadro de Esquadrias.pushbutton\script.py"),
                "# -*- coding: utf-8 -*-\n\"\"\"Window and door schedule on a sheet, one row per type.\"\"\"\nprint(1)\n");
            File(Path.Combine(pm, @"Esquadrias.panel\Quadro.stack\Ferragens.pulldown\Puxadores.pushbutton\script.py"),
                "__title__ = 'Puxadores'\n__doc__ = \"Places handles on casework doors.\"\n");
            // On the ribbon already (2025/2026 snapshots): only adds its bundle folder to the snapshot's tool.
            string gl = Path.Combine(root, "pyrevit-GRIDLab.extension", "GRIDLab.tab");
            File(Path.Combine(gl, @"Compatibilizacao.panel\bundle.yaml"), "title: Compatibilização\n");
            File(Path.Combine(gl, @"Compatibilizacao.panel\Verificar Interferencias.pushbutton\bundle.yaml"), "title: Verificar Interferências\n");
            File(Path.Combine(gl, @"Compatibilizacao.panel\Verificar Interferencias.pushbutton\script.py"), "pass\n");
        }

        static void WriteNotes(string dir)
        {
            new ToolNoteStore(NotesFile(dir)).Save(new[]
            {
                new ToolNote { Key = RibbonFiles.ToolKey("GRIDLab", "Compatibilização", null, "Verificar Interferências"),
                    Note = "Use before each coordination meeting. Group A = structure, B = MEP.", Tags = "QA, coordination", Favorite = true },
                new ToolNote { Key = RibbonFiles.ToolKey("DiRootsOne", "Views and Sheets", null, "SheetGen"), Tags = "sheets", Favorite = true },
                new ToolNote { Key = RibbonFiles.ToolKey("pyRevit", "Drawing Set", "Sheets", "Renumber Sheets"), Tags = "sheets" },
            });
        }

        static void File(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, text);
        }

        /// <summary>A coloured rounded square with the tool's first letter, like a ribbon icon.</summary>
        static void DrawIcon(string file, Color color, string name)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawRoundedRectangle(new SolidColorBrush(color), null, new Rect(3, 3, 26, 26), 5, 5);
                var text = new FormattedText(name.Substring(0, 1).ToUpperInvariant(), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 16, Brushes.White, 1.0);
                dc.DrawText(text, new Point(16 - text.Width / 2, 16 - text.Height / 2));
            }
            var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream fs = System.IO.File.Create(file))
                encoder.Save(fs);
        }
    }
}
