using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using Grid.AddinManager.Core;
using AW = Autodesk.Windows;

namespace Grid.AddinManager.Revit
{
    /// <summary>
    /// Saves the add-in tools on this Revit's ribbon to %LOCALAPPDATA%\Grid\AddinManager\ribbon\ribbon-&lt;year&gt;.json,
    /// for the desktop app's Tools tab. Read-only for Revit: nothing on the ribbon or in the model changes.
    ///
    /// Two sources, because neither has everything:
    /// - the ribbon control itself (AdWindows): every tab, label, tooltip and icon, also for tabs whose name is unknown;
    /// - the Revit API (GetRibbonPanels): which DLL and class each button runs, used to tell which add-in it belongs to.
    /// Buttons made by add-ins have ids starting with "CustomCtrl_%"; Revit's own commands ("ID_...") are left out.
    /// </summary>
    public static class RibbonCapture
    {
        const string Prefix = "CustomCtrl_%";
        const int IconSize = 32;

        public static string Folder => RibbonFiles.DefaultFolder;

        /// <summary>Never throws: a failure only costs the snapshot, and is written to ribbon\capture.log.</summary>
        public static void TrySave(UIApplication uiapp, bool redrawIcons)
        {
            try
            {
                Save(uiapp, Folder, redrawIcons);
            }
            catch (Exception ex)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    File.WriteAllText(Path.Combine(Folder, "capture.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + Environment.NewLine + ex);
                }
                catch (Exception)
                {
                    // Nothing more to do: the app shows the snapshot as missing or old.
                }
            }
        }

        /// <summary>
        /// Writes the snapshot and returns the number of tools. Icons are drawn only when their file is missing (drawing all
        /// of them takes a fraction of a second), or for every tool with <paramref name="redrawIcons"/>.
        /// </summary>
        public static int Save(UIApplication uiapp, string folder, bool redrawIcons)
        {
            AW.RibbonControl ribbon = AW.ComponentManager.Ribbon;
            if (ribbon == null)
                return 0;

            var found = new List<Found>();
            foreach (AW.RibbonTab tab in ribbon.Tabs)
            {
                if (tab == null || tab.IsContextualTab)
                    continue;
                foreach (AW.RibbonPanel panel in tab.Panels)
                {
                    if (panel?.Source == null)
                        continue;
                    foreach (AW.RibbonItem item in panel.Source.Items)
                        Walk(item, tab, panel.Source, null, found);
                }
            }

            Dictionary<string, PushButton> buttons = ApiButtons(uiapp, found.Select(f => f.Tab).Distinct());
            string iconFolder = RibbonFiles.IconFolder(folder);
            Directory.CreateDirectory(iconFolder);

            // Icons changed by an add-in update are picked up: every icon is redrawn once a day.
            string marker = Path.Combine(iconFolder, "drawn.txt");
            if (!File.Exists(marker) || DateTime.Now - File.GetLastWriteTime(marker) > TimeSpan.FromDays(1))
            {
                redrawIcons = true;
                File.WriteAllText(marker, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            }

            var snapshot = new RibbonSnapshot
            {
                Year = int.Parse(uiapp.Application.VersionNumber, CultureInfo.InvariantCulture),
                Captured = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                RevitBuild = uiapp.Application.VersionBuild,
            };
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Found f in found)
            {
                var tool = new RibbonTool
                {
                    Tab = Label(f.Tab.Title) ?? f.Tab.Id,
                    Panel = Label(f.Panel.Title) ?? Label(f.Panel.Name),
                    Group = f.Parent == null ? null : Label(f.Parent.Text) ?? Label(f.Parent.Name),
                    Name = Label(f.Item.Text) ?? Label(f.Item.Name) ?? LastPart(f.Item.Id),
                    CommandId = f.Item.Id,
                };
                if (tool.Name == null)
                    continue;
                tool.ToolTip = TipText(f.Item, out string longTip);
                tool.LongToolTip = longTip;
                if (buttons.TryGetValue(ApiKey(f.Item.Id), out PushButton button))
                {
                    tool.Assembly = Safe(() => button.AssemblyName);
                    tool.ClassName = Safe(() => button.ClassName);
                }

                // Same labels as an earlier button (two add-ins with a "Tools" panel on the Add-Ins tab): tell them apart
                // by DLL file name (the same in every Revit version), else by position.
                string key = RibbonFiles.ToolKey(tool.Tab, tool.Panel, tool.Group, tool.Name);
                if (keys.Contains(key))
                {
                    string alt = key + "|" + RibbonFiles.Norm(Path.GetFileName(tool.Assembly ?? ""));
                    for (int n = 2; keys.Contains(alt); n++)
                        alt = key + "|#" + n;
                    key = alt;
                }
                keys.Add(key);
                tool.Key = key;
                tool.Icon = SaveIcon(f.Item, iconFolder, RibbonFiles.IconName(key), redrawIcons);
                snapshot.Tools.Add(tool);
            }

            RibbonFiles.Save(snapshot, RibbonFiles.FileFor(folder, snapshot.Year));
            return snapshot.Tools.Count;
        }

        sealed class Found
        {
            public AW.RibbonTab Tab;
            public AW.RibbonPanelSource Panel;
            public AW.RibbonItem Parent;
            public AW.RibbonItem Item;
        }

        /// <summary>
        /// Rows and fold panels only arrange other items; split buttons and pull-downs hold the real buttons. A list
        /// button with no items is a button on its own.
        /// </summary>
        static void Walk(AW.RibbonItem item, AW.RibbonTab tab, AW.RibbonPanelSource panel, AW.RibbonItem parent, List<Found> found)
        {
            if (item == null || !item.IsVisible)
                return;
            if (item is AW.RibbonRowPanel row)
            {
                foreach (AW.RibbonItem child in row.Items)
                    Walk(child, tab, panel, parent, found);
                return;
            }
            if (item is AW.RibbonListButton list && list.Items.Count > 0)
            {
                foreach (AW.RibbonItem child in list.Items)
                    Walk(child, tab, panel, item, found);
                return;
            }
            if (item is AW.RibbonSeparator || item.Id == null || !item.Id.StartsWith(Prefix, StringComparison.Ordinal))
                return;
            found.Add(new Found { Tab = tab, Panel = panel, Parent = parent, Item = item });
        }

        /// <summary>
        /// Buttons made through the Revit API, by "tab%panel%name" (and "%child" inside a pull-down), the same path their
        /// ribbon id carries after the "CustomCtrl_%" prefixes. Revit's own tabs throw here; they are skipped.
        /// </summary>
        static Dictionary<string, PushButton> ApiButtons(UIApplication uiapp, IEnumerable<AW.RibbonTab> tabs)
        {
            var map = new Dictionary<string, PushButton>(StringComparer.Ordinal);
            foreach (AW.RibbonTab tab in tabs)
            {
                IList<RibbonPanel> panels;
                try
                {
                    panels = tab.Id == "Add-Ins" ? uiapp.GetRibbonPanels(Tab.AddIns)
                        : tab.Id == "Analyze" ? uiapp.GetRibbonPanels(Tab.Analyze)
                        : uiapp.GetRibbonPanels(tab.Id);
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (RibbonPanel panel in panels)
                {
                    string prefix = tab.Id + "%" + panel.Name + "%";
                    foreach (RibbonItem item in Safe(() => panel.GetItems()) ?? new List<RibbonItem>())
                    {
                        if (item is PulldownButton pulldown) // split buttons too
                        {
                            foreach (PushButton child in Safe(() => pulldown.GetItems()) ?? new List<PushButton>())
                                map[prefix + item.Name + "%" + child.Name] = child;
                        }
                        else if (item is PushButton button)
                            map[prefix + item.Name] = button;
                    }
                }
            }
            return map;
        }

        /// <summary>"CustomCtrl_%CustomCtrl_%GRIDLab%ADG%DoorPanel" → "GRIDLab%ADG%DoorPanel".</summary>
        static string ApiKey(string id)
        {
            string key = id ?? "";
            while (key.StartsWith(Prefix, StringComparison.Ordinal))
                key = key.Substring(Prefix.Length);
            return key;
        }

        static string LastPart(string id)
        {
            string key = ApiKey(id);
            int i = key.LastIndexOf('%');
            return Label(i >= 0 ? key.Substring(i + 1) : key);
        }

        /// <summary>The tooltip's text: a rich tooltip's content, a plain text tooltip, or else the item's description.</summary>
        static string TipText(AW.RibbonItem item, out string longTip)
        {
            longTip = null;
            string text = null;
            object tip = item.ToolTip;
            if (tip is AW.RibbonToolTip rich)
            {
                text = rich.Content as string;
                longTip = Text(rich.ExpandedContent as string);
            }
            else if (tip is string plain)
                text = plain;
            if (string.IsNullOrWhiteSpace(text))
                text = item.Description;
            return Text(text);
        }

        static string Text(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Replace("\r\n", "\n").Trim();

        /// <summary>Ribbon labels break lines with \n or \r\n: one line for the list.</summary>
        static string Label(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            return string.Join(" ", text.Split(new[] { '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>The large image (or the small one, scaled) drawn on a 32 x 32 PNG. Null when the button has none.</summary>
        static string SaveIcon(AW.RibbonItem item, string iconFolder, string name, bool redraw)
        {
            ImageSource image = item.LargeImage ?? item.Image;
            if (image == null)
                return null;
            string file = Path.Combine(iconFolder, name);
            if (!redraw && File.Exists(file))
                return name;
            try
            {
                var visual = new DrawingVisual();
                using (DrawingContext dc = visual.RenderOpen())
                    dc.DrawImage(image, new Rect(0, 0, IconSize, IconSize));
                var bitmap = new RenderTargetBitmap(IconSize, IconSize, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                string temp = file + ".tmp";
                using (FileStream fs = File.Create(temp))
                    encoder.Save(fs);
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(temp, file);
                return name;
            }
            catch (Exception)
            {
                return File.Exists(file) ? name : null;
            }
        }

        static T Safe<T>(Func<T> read) where T : class
        {
            try
            {
                return read();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
