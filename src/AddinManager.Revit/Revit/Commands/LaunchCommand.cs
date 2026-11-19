using System;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace Grid.AddinManager.Revit.Commands
{
    /// <summary>
    /// Opens the desktop Add-in Manager (it runs outside Revit), with this Revit's version chosen. Read-only for the
    /// model: no transaction, nothing in the document changes.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class LaunchCommand : IExternalCommand
    {
        /// <summary>Where build.ps1 installs the app (per user, no admin rights).</summary>
        public static string ExePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Programs\Grid.AddinManager\Grid.AddinManager.exe");

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                string exe = ExePath;
                if (!File.Exists(exe))
                {
                    var dialog = new TaskDialog("Add-in Manager")
                    {
                        MainInstruction = "The Add-in Manager app is not installed.",
                        MainContent = "It should be at:\n" + exe
                            + "\n\nInstall it with build.ps1 from the AddinManager project folder.",
                    };
                    dialog.Show();
                    return Result.Cancelled;
                }
                // Fresh list of ribbon tools (catches a pyRevit reload since startup). Only new tools' icons are drawn:
                // redrawing all of them takes over a second.
                RibbonCapture.TrySave(data.Application, false);
                string year = data.Application.Application.VersionNumber;
                Process.Start(new ProcessStartInfo(exe, "--year " + year) { UseShellExecute = true });
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                ErrorDialog.Show(ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
