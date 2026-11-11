# GRID Add-in Manager

Choose which Revit add-ins load **before Revit starts**. It is a desktop app that runs outside Revit, like the Stantec
AddInManager and the DiRoots App Manager. A button in Revit's **GRID C#** tab (Utilities panel) also opens it,
with that Revit version already chosen.

- Lists every add-in Revit would load, for every installed version (2014 and later). It reads all five places Revit uses:
  `ProgramData` and `AppData` `\Autodesk\Revit\Addins\<year>`, plus `ApplicationPlugins` bundles in `ProgramData`,
  `AppData` and `Program Files`.
- **Search** by name, vendor or folder. **Filter** by Revit version (chips), by who it is installed for (all users / only me)
  and by state (on, off, pending, duplicates, missing DLL, unreadable).
- **Batch on/off** works by checking rows, then clicking *Turn on* or *Turn off*:
  - by selection: tick the rows (Shift+click for a range);
  - by year: choose a version chip, then check all shown;
  - by name: search for it, or click *Same name in every version* (also in the right-click menu).
- **Profiles** save the on/off state of the rows shown; *Load* stages a profile's differences.
- **Vendor** shows the short vendor id from the manifest (`ADSK`, `eirannejad`, `com.mcneel`), as Revit's own
  Add-Ins Manager does; the full description is in the tooltip and search finds both.
- **LOAD** shows how long Revit took to load each add-in the last time that version started. Since Revit 2025, Revit
  records this in `%AppData%\Autodesk\Revit\Autodesk Revit <year>\AddinsData\AddInsSettings.json`, which the app only reads.
  Revit 2024 and older record nothing, so those rows show a dash.
  - Add-ins taking 2 s or more are in amber, and the *Slow* filter lists them.
  - With one Revit version chosen, the toolbar shows that version's startup total, and what it becomes after the
    pending changes ("25.6 s → 10.1 s to load at startup").
- Add-ins switched off in **Revit's own Add-Ins Manager** (Manage tab) are labelled *OFF IN REVIT*: Revit skips them
  although their manifest is on.
- Nothing is written until **Apply**. Changes under `ProgramData` / `Program Files` need administrator rights: Apply asks
  **once** (one Windows prompt) for all of them, and only for them.

Revit reads add-ins only when it starts, so changes apply the next time each Revit version starts.

## How an add-in is turned off

Its manifest is renamed from `X.addin` to `X.addin.disabled`, and back again to turn it on. Revit only loads `*.addin`. This is the same
convention as the Stantec tool, so files it disabled show up here as Off.

- The rename is one `File.Move`. Tools that copy then delete leave **both** files behind when they lack admin rights, because
  copying into ProgramData is allowed but deleting the original is not. Revit then still loads the add-in. The list shows
  those as **DUPLICATE**. Switching one on or off keeps the right copy and deletes the other, after a backup.
- Bundles (`*.bundle\PackageContents.xml`) are handled per year: the `.addin` the bundle lists for that Revit version is renamed.
- Every change is logged in `%LOCALAPPDATA%\Grid\AddinManager\changes.log`. Deleted copies are backed up under
  `%LOCALAPPDATA%\Grid\AddinManager\backup\`.

### Administrator rights

The app runs as the current user (so the list shows that user's AppData add-ins). On Apply, each change is first tried as
the user. Those refused for lack of rights are written to `%TEMP%\Grid.AddinManager\ops-<guid>.txt`, and the app starts a
second copy of itself with `runas` and `--apply`, which shows the Windows prompt. Because that file sits in a folder the user
can write to, the elevated copy checks every line before acting (`Core/PathGuard.cs`):
- only `.addin` / `.addin.disabled` files;
- only directly in `Revit\Addins\<year>` or inside a `*.bundle` folder;
- no junctions or links along the path;
- a rename may only add or remove `.disabled`.

Answering **No** to the prompt skips only those changes. They stay pending, and the reasons are listed.

## Install

**With the installer** (no administrator rights, no Visual Studio): download `GRID-AddinManager-<version>-Setup.exe`
from the repository's [Releases](https://github.com/almeida-andre/AddinManager/releases) and run it with Revit closed.
It installs the app for your Windows user, plus the GRID C# button in each Revit version it finds (2024, 2025, 2026).
It has English and Portuguese screens, and uninstalls from Windows' *Installed apps*. Profiles and the change log are
kept. The setup is not code-signed, so Windows SmartScreen may ask for confirmation (*More info* › *Run anyway*).

To make a new installer: raise `<Version>` in `Directory.Build.props`, then run

```powershell
.\installer\build-installer.ps1   # Release build, tests, then dist\GRID-AddinManager-<version>-Setup.exe (needs Inno Setup 7)
```

**From the source** (for development): close the Revit versions you install into (Revit locks its add-in DLLs), and
the app if it is open, then:

```powershell
.\build.ps1                      # build and install the app + the Revit button for 2024, 2025, 2026
.\build.ps1 -NoDesktopShortcut   # same, without the desktop shortcut
.\build.ps1 -NoInstall           # build only
.\build.ps1 -Tests -Sandbox      # also run the tests and save pictures of the window (%TEMP%\Grid.AddinManager-sandbox)
.\build.ps1 -Uninstall           # remove everything
```

| Installed | Where |
|---|---|
| App | `%LOCALAPPDATA%\Programs\Grid.AddinManager\Grid.AddinManager.exe` + Start Menu and desktop shortcuts *GRID Add-in Manager* |
| Revit button | `%AppData%\Autodesk\Revit\Addins\<year>\Grid.AddinManager.addin` + folder `Grid.AddinManager\` |
| Profiles | `%APPDATA%\Grid\AddinManager\profiles.json` |

No administrator rights are needed to install. The first time Revit starts with the button, it asks whether to load it:
choose **Always Load**. Build output goes to `%LOCALAPPDATA%\RevitAddins\build\Grid.AddinManager\` (outside OneDrive).

Command line: `Grid.AddinManager.exe [--year 2025]` opens the window; `--scan-report file.tsv` writes what it finds and exits
(changes nothing).

## Layout

| Folder | What |
|---|---|
| `src/AddinManager/Core` | Scanning manifests and bundles, planning and running renames, elevation guard, profiles. No WPF; unit-tested. |
| `src/AddinManager/UI` | WPF window (house style: zinc palette, Aptos, card with shadow), view model. Drawn by the sandbox. |
| `src/AddinManager/App` | Desktop entry point (`Program.cs`), `ProcessElevator` (runas), manifest, icon. |
| `src/AddinManager.Revit` | The GRID C# > Utilities button: one DLL per Revit version (2024 .NET Framework 4.8, 2025/2026 .NET 8). It compiles against the first release of each year's Revit API (`Nice3point.Revit.Api.*` reference packages, compile time only), because Revit 2025.5/2026.5 moved to .NET 10 and their own DLLs cannot be referenced from .NET 8; the .NET 8 DLL loads in every update of the year. |
| `tests/` | xUnit tests of Core on throwaway folder trees. |
| `sandbox/` | The real window on a fake computer under %TEMP%; `--snapshot` saves one PNG per scenario. |
| `tools/make-icons.ps1` | Draws the ribbon PNGs and the app's `.ico`. |
| `installer/` | Inno Setup script and `build-installer.ps1` (output in `dist/`, not committed). |

The app targets .NET Framework 4.8 (part of Windows 10 and 11) and uses no NuGet packages.
