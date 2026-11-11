using System;
using Autodesk.Revit.UI;

namespace Grid.AddinManager.Revit
{
    public static class ErrorDialog
    {
        /// <summary>The whole exception, stack trace included under "Show details": enough to fix it from a screenshot.</summary>
        public static void Show(Exception ex)
        {
            var dialog = new TaskDialog("Add-in Manager")
            {
                MainInstruction = "Something went wrong.",
                MainContent = ex.GetType().Name + ": " + ex.Message,
                ExpandedContent = ex.ToString(),
            };
            dialog.Show();
        }
    }
}
