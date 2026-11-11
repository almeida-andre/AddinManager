# Builds GRID Add-in Manager and installs it for the current Windows user (no administrator rights needed).
#
#   .\build.ps1                       # build the app and the Revit button for every version below, then install
#   .\build.ps1 -Years 2026           # Revit button for one version only (the app is always built)
#   .\build.ps1 -NoInstall            # build only (safe while Revit or the app is open)
#   .\build.ps1 -Tests -Sandbox       # also run the unit tests and save pictures of the window (one per scenario)
#   .\build.ps1 -NoDesktopShortcut    # install without the desktop shortcut (the Start Menu one is always made)
#   .\build.ps1 -Uninstall            # remove the app, its shortcuts and the Revit button
#
# Installs:
#   app           %LOCALAPPDATA%\Programs\Grid.AddinManager\Grid.AddinManager.exe
#                 + shortcuts "GRID Add-in Manager" in the Start Menu and on the desktop
#   Revit button  %AppData%\Autodesk\Revit\Addins\<year>\Grid.AddinManager.addin + folder Grid.AddinManager\
#                 (GRID C# tab, Utilities panel; it opens the app)
# Revit keeps its add-in DLL locked while it runs, so close that Revit version before installing.
# Build output goes to %LOCALAPPDATA%\RevitAddins\build\Grid.AddinManager\ (see Directory.Build.props).
param(
    [string[]]$Years = @('2024', '2025', '2026'),
    [string]$Config = 'Release',
    [switch]$NoInstall,
    [switch]$Tests,
    [switch]$Sandbox,
    [switch]$NoDesktopShortcut,
    [switch]$Uninstall
)
# 'Continue': in Windows PowerShell 5.1, 'Stop' turns any dotnet line on stderr into a fatal error.
# Each step is checked through $LASTEXITCODE instead.
$ErrorActionPreference = 'Continue'
$here = $PSScriptRoot
$name = 'Grid.AddinManager'
$appProject = Join-Path $here 'src\AddinManager\AddinManager.csproj'
$revitProject = Join-Path $here 'src\AddinManager.Revit\AddinManager.Revit.csproj'
$manifest = Join-Path $here "src\AddinManager.Revit\$name.addin"
# Same folder as the BuildRoot default in Directory.Build.props.
$buildRoot = Join-Path $env:LOCALAPPDATA "RevitAddins\build\$name\"
$appDir = Join-Path $env:LOCALAPPDATA "Programs\$name"
$shortcutName = 'GRID Add-in Manager.lnk'
$startMenuLink = Join-Path ([Environment]::GetFolderPath('Programs')) $shortcutName
$desktopLink = Join-Path ([Environment]::GetFolderPath('Desktop')) $shortcutName
$failed = @()

function Get-AddinsDir([string]$year) { Join-Path $env:APPDATA "Autodesk\Revit\Addins\$year" }

function New-Shortcut([string]$link, [string]$target) {
    $shell = New-Object -ComObject WScript.Shell
    $s = $shell.CreateShortcut($link)
    $s.TargetPath = $target
    $s.WorkingDirectory = Split-Path $target
    $s.IconLocation = "$target,0"
    $s.Description = 'Choose which Revit add-ins load when Revit starts'
    $s.Save()
}

# Revit versions running now (their add-in DLLs are locked), and the app itself.
$running = @(Get-Process Revit -ErrorAction SilentlyContinue | ForEach-Object {
    if ($_.Path -match 'Revit (\d{4})') { $Matches[1] }
})
$appRunning = @(Get-Process $name -ErrorAction SilentlyContinue).Count -gt 0

if ($Uninstall) {
    if ($appRunning) { Write-Warning 'The Add-in Manager app is open; close it first.'; $failed += 'uninstall app' }
    else {
        foreach ($item in @($appDir, $startMenuLink, $desktopLink)) {
            if (Test-Path $item) { Remove-Item $item -Recurse -Force -ErrorAction SilentlyContinue }
            if (Test-Path $item) { $failed += "uninstall $item"; Write-Warning "Could not remove $item" }
        }
        Write-Host 'App: removed'
    }
    foreach ($y in $Years) {
        $dir = Get-AddinsDir $y
        if ($running -contains $y) { Write-Warning "Revit $y is open; close it first."; $failed += "uninstall $y"; continue }
        foreach ($item in @((Join-Path $dir "$name.addin"), (Join-Path $dir $name))) {
            if (Test-Path $item) { Remove-Item $item -Recurse -Force -ErrorAction SilentlyContinue }
            if (Test-Path $item) { $failed += "uninstall $y"; Write-Warning "Could not remove $item" }
        }
        Write-Host "Revit ${y}: removed"
    }
    if ($failed.Count) { exit 1 } else { exit 0 }
}

# ---- the desktop app (one build, .NET Framework 4.8)
Write-Host '== Add-in Manager app' -ForegroundColor Cyan
& dotnet build $appProject -c $Config -nologo -v:minimal
if ($LASTEXITCODE -ne 0) { $failed += 'build app' }
elseif (-not $NoInstall) {
    if ($appRunning) {
        Write-Warning 'The Add-in Manager app is open and keeps its exe locked. Close it and run this again to install.'
        $failed += 'install app (app open)'
    } else {
        $out = Join-Path $buildRoot "bin\AddinManager\$Config"
        try {
            New-Item -ItemType Directory -Force $appDir -ErrorAction Stop | Out-Null
            Get-ChildItem $out -File | Where-Object { $_.Name -like "$name.exe*" -or $_.Name -eq "$name.pdb" } |
                Copy-Item -Destination $appDir -Force -ErrorAction Stop
            $exe = Join-Path $appDir "$name.exe"
            New-Shortcut $startMenuLink $exe
            if (-not $NoDesktopShortcut) { New-Shortcut $desktopLink $exe }
            Write-Host "   installed: $exe"
        } catch {
            Write-Warning "Install of the app failed: $($_.Exception.Message)"
            $failed += 'install app'
        }
    }
}

# ---- the Revit button, one DLL per version
foreach ($y in $Years) {
    Write-Host "== Revit $y" -ForegroundColor Cyan
    if (-not (Test-Path "C:\Program Files\Autodesk\Revit $y\RevitAPI.dll")) {
        Write-Warning "Revit $y is not installed on this computer; skipped."
        continue
    }
    & dotnet build $revitProject -c $Config "-p:RevitVersion=$y" -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { $failed += "build $y"; continue }
    if ($NoInstall) { continue }

    if ($running -contains $y) {
        Write-Warning "Revit $y is open and keeps the add-in locked. Close it and run this again to install."
        $failed += "install $y (Revit open)"
        continue
    }
    $out = Join-Path $buildRoot "bin\AddinManager.Revit\$Config\$y"
    $dir = Get-AddinsDir $y
    $dest = Join-Path $dir $name
    try {
        New-Item -ItemType Directory -Force $dest -ErrorAction Stop | Out-Null
        Get-ChildItem $out -File | Where-Object { $_.Extension -in '.dll', '.pdb' } |
            Copy-Item -Destination $dest -Force -ErrorAction Stop
        Copy-Item $manifest $dir -Force -ErrorAction Stop
        Write-Host "   installed: $dir\$name.addin"
    } catch {
        Write-Warning "Install for Revit $y failed: $($_.Exception.Message)"
        $failed += "install $y"
    }
}

if ($Tests) {
    $tp = Join-Path $here 'tests\AddinManager.Tests\AddinManager.Tests.csproj'
    Write-Host '== Tests' -ForegroundColor Cyan
    & dotnet test $tp -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { $failed += 'tests' }
}

if ($Sandbox) {
    $sp = Join-Path $here 'sandbox\AddinManager.Sandbox\AddinManager.Sandbox.csproj'
    Write-Host '== Sandbox (one picture of the window per scenario)' -ForegroundColor Cyan
    $pictures = Join-Path $env:TEMP "$name-sandbox"
    & dotnet run --project $sp -c $Config -- --snapshot $pictures
    if ($LASTEXITCODE -ne 0) { $failed += 'sandbox' } else { Write-Host "   pictures: $pictures" }
}

if ($failed.Count) { Write-Host "FAILED: $($failed -join ', ')" -ForegroundColor Red; exit 1 }
Write-Host 'OK' -ForegroundColor Green
