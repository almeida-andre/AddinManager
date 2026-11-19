using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace Grid.AddinManager.Revit
{
    /// <summary>
    /// Entry point named in the .addin manifest. Adds one button, GRID C# > Utilities > Add-in Manager, which opens the
    /// desktop app. Revit calls OnStartup once, when Revit starts, so any change to the ribbon shows up only after
    /// restarting Revit.
    /// </summary>
    public sealed class App : IExternalApplication
    {
        /// <summary>Shared with the other GRID C# add-ins (Esquadrias...). Empty = Revit's own Add-Ins tab.</summary>
        const string TabName = "GRID C#";
        const string PanelName = "Utilities";

        public Result OnStartup(UIControlledApplication app)
        {
            try
            {
                RibbonPanel panel = FindOrCreatePanel(app);
                AddButton<Commands.LaunchCommand>(panel, "Add-in\nManager",
                    "Opens the GRID Add-in Manager: choose which add-ins Revit loads when it starts, and browse "
                    + "the tools each add-in puts on the ribbon. Changes apply the next time Revit starts.", "icon");
                // The ribbon is complete only once every add-in has started: read it at the first idle moment.
                app.Idling += OnFirstIdle;
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                // Only this add-in's button is lost; Revit keeps starting normally.
                TaskDialog.Show("Add-in Manager", "The add-in could not create its ribbon button.\n\n" + ex);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication app) => Result.Succeeded;

        /// <summary>
        /// Once per Revit session: saves the add-in tools on the ribbon for the desktop app's Tools tab (see
        /// <see cref="RibbonCapture"/>), then stops listening. Only icons not saved before are drawn, so later starts
        /// cost a few milliseconds.
        /// </summary>
        static void OnFirstIdle(object sender, Autodesk.Revit.UI.Events.IdlingEventArgs e)
        {
            if (!(sender is UIApplication uiapp))
                return;
            uiapp.Idling -= OnFirstIdle;
            RibbonCapture.TrySave(uiapp, false);
        }

        /// <summary>
        /// Several independent add-ins can share one custom tab (and one panel): whichever loads first creates it,
        /// the others reuse it. Revit allows only 20 custom tabs; past that, the panel goes to the Add-Ins tab.
        /// </summary>
        static RibbonPanel FindOrCreatePanel(UIControlledApplication app)
        {
            string tab = TabName;
            if (tab.Length > 0)
            {
                try
                {
                    app.CreateRibbonTab(tab);
                }
                // Matched by name: Revit throws its own exception types, not the System ones.
                catch (Exception ex) when (ex.GetType().Name == "ArgumentException")
                {
                    // The tab already exists: another add-in created it.
                }
                catch (Exception ex) when (ex.GetType().Name == "InvalidOperationException")
                {
                    tab = ""; // 20 custom tabs already exist.
                }
            }
            if (tab.Length == 0)
                return app.GetRibbonPanels(Tab.AddIns).FirstOrDefault(p => p.Name == PanelName)
                       ?? app.CreateRibbonPanel(Tab.AddIns, PanelName);
            return app.GetRibbonPanels(tab).FirstOrDefault(p => p.Name == PanelName)
                   ?? app.CreateRibbonPanel(tab, PanelName);
        }

        /// <summary>
        /// The button's internal name is the command's full class name, so it stays unique even when another
        /// add-in shares the panel. A "\n" in the text splits the label over two lines.
        /// </summary>
        static void AddButton<TCommand>(RibbonPanel panel, string text, string toolTip, string icon)
            where TCommand : IExternalCommand
        {
            Type type = typeof(TCommand);
            var data = new PushButtonData(type.FullName, text, type.Assembly.Location, type.FullName)
            {
                ToolTip = toolTip,
                LargeImage = Icon(icon + "32.png"),
                Image = Icon(icon + "16.png"),
                // Also on the start screen: managing add-ins needs no open document.
                AvailabilityClassName = typeof(AlwaysAvailable).FullName,
            };
            panel.AddItem(data);
        }

        /// <summary>PNG embedded from Resources\ (see the .csproj). Null if missing: the button just has no image.</summary>
        static ImageSource Icon(string file)
        {
            using (Stream s = typeof(App).Assembly.GetManifestResourceStream("Icons." + file))
            {
                if (s == null)
                    return null;
                return BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
        }
    }

    /// <summary>Keeps the button enabled with or without an open document. Revit calls this very often: keep it cheap.</summary>
    public sealed class AlwaysAvailable : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication app, Autodesk.Revit.DB.CategorySet selectedCategories) => true;
    }
}
