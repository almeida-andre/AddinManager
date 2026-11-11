namespace Grid.AddinManager.Core
{
    /// <summary>Turns "this add-in on/off" into the file operation that does it.</summary>
    public static class ChangePlanner
    {
        /// <summary>The operation that brings the entry to the wanted state, or null when it is already there.</summary>
        public static FileOp Plan(AddinEntry entry, bool turnOn)
        {
            switch (entry.State)
            {
                case AddinState.On:
                    return turnOn ? null
                        : new FileOp(OpKind.Rename, entry.EnabledFile, entry.EnabledFile + ManifestScanner.DisabledSuffix);
                case AddinState.Off:
                    return turnOn ? new FileOp(OpKind.Rename, entry.DisabledFile, entry.BasePath) : null;
                default:
                    // Duplicate: keep the copy that gives the wanted state and delete the other one (after a backup).
                    return turnOn
                        ? new FileOp(OpKind.Delete, entry.DisabledFile)
                        : new FileOp(OpKind.Delete, entry.EnabledFile);
            }
        }

        /// <summary>Text for the pending badge's tooltip.</summary>
        public static string Describe(AddinEntry entry, bool turnOn)
        {
            if (entry.State == AddinState.Duplicate)
                return turnOn
                    ? "Keep it on: delete the extra .addin.disabled copy (a backup is kept)."
                    : "Turn it off: delete the .addin and keep the .addin.disabled copy (a backup is kept).";
            return turnOn ? "Turn on: rename .addin.disabled to .addin." : "Turn off: rename .addin to .addin.disabled.";
        }
    }
}
