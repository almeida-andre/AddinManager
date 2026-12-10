# GRID Add-in Manager: notes for Claude

What it is:
- A desktop app (WPF, .NET Framework 4.8) that turns Revit add-ins on and off before Revit starts.
- Its Tools tab catalogs the tools each add-in puts on the ribbon.
- A Revit button (GRID C# › Utilities) opens the app and saves each version's ribbon for the Tools tab.

User-facing docs, file locations and folder layout: `README.md`. Shared history and findings:
`C:\Users\almei\OneDrive\GRID\PROJETOS\Claude\memory\addin-manager.md`.

## Build and check

- Build and check: `$env:DOTNET_CLI_UI_LANGUAGE='en'; .\build.ps1 -NoInstall -Tests -Sandbox`.
  - It builds the app and the button for 2024/2025/2026, then runs the xUnit tests.
  - It also saves one PNG per sandbox scenario to `%TEMP%\Grid.AddinManager-sandbox`. Look at them after UI changes.
- `.\build.ps1` installs for the current user. Close Revit and the app first. The setup installs to the same paths.
- Read-only checks on the real machine: `Grid.AddinManager.exe --scan-report x.tsv` and `--tools-report x.tsv`.
- Build output goes to `%LOCALAPPDATA%\RevitAddins\build\Grid.AddinManager\`, outside OneDrive. The `#` in the
  `C#` folder name does not bother MSBuild.
- A build alone does not prove the Revit side. Ask André to start Revit, then check
  `%LOCALAPPDATA%\Grid\AddinManager\ribbon\`: the `ribbon-<year>.json` files should be fresh and there should be
  no `capture.log`.

## Rules for this project

- **Core and UI hold no Revit types.** The tests and the sandbox compile those folders without Revit. Revit code
  lives only in `src/AddinManager.Revit`.
- **No NuGet runtime DLLs.**
  - The Revit button compiles against `Nice3point.Revit.Api.*` (RevitAPI, RevitAPIUI, AdWindows) at each year's
    first release: 2024.0.0, 2025.0.2, 2026.0.4. Use `ExcludeAssets="runtime" PrivateAssets="all"`.
  - Never reference `Program Files\Autodesk\Revit <year>\RevitAPI.dll`. Revit 2025.5 and 2026.5 run on .NET 10,
    and their DLLs break .NET 8 builds with CS1705.
  - Do not retarget to net10: the .NET 8 DLL loads in every update of the year.
- **Anything that runs with admin rights goes through `Core/PathGuard.cs`.** Keep it strict: only `.addin`
  files, only where Revit reads them, no links, and a rename may only add or remove `.disabled`.
- **Turning an add-in off renames `X.addin` to `X.addin.disabled` with one `File.Move`.** Never copy and then
  delete: without admin rights that leaves both files behind.
- **Files the app writes go to a unique temporary file, then `File.Replace`.** Use `RibbonFiles.TempFor` and
  `RibbonFiles.ReplaceWith`.
- **Revit's own files are only read, never written:** `AddinsData\AddInsSettings.json` (load times, Revit 2025
  and later) and `pyRevit_config.ini`.
- **UI:** keep the house style in `UI/Theme.xaml`, and keep the UI text in English.

## Releasing

1. Raise `<Version>` in `Directory.Build.props`, then commit and merge to `main`.
2. Run `.\installer\build-installer.ps1` on the commit you will tag; the exe records the commit hash.
   - It makes a Release build, runs the tests and writes `dist\GRID-AddinManager-<version>-Setup.exe`.
   - It needs Inno Setup 7. `dist/` is not committed.
3. Tag that commit (`git tag -a v<version> -m "GRID Add-in Manager <version>"`) and push the tag.
4. Publish the release.
   - Copy the setup to a folder without `#`, because `gh` reads `file#label` and the repo path contains `C#`.
   - Write the notes as UTF-8 without BOM, for example with a bash heredoc. PowerShell 5.1's `Set-Content` adds
     a BOM, which shows as an invisible character.
   - Then run `gh release create v<version> <setup> --title "GRID Add-in Manager <version>" --notes-file notes.md --verify-tag`.
5. Test the setup with Revit closed: `Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`. It refuses to run while
   Revit is open, because Revit locks the button DLL.

The setup is not code-signed (SmartScreen warns), and the repo is private.

## Known and open

- In Revit 2025, the button took about 638 ms to load. That is likely the cost of creating the GRID C# tab, since
  it is the first GRID add-in to load. Not changed.
- Load times exist for Revit 2025 and later only; Revit 2024 rows show "—".
- Bundle add-ins are turned off by renaming their per-year module. It is not confirmed that Revit never warns
  about it.
