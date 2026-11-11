# Builds the installer: dist\GRID-AddinManager-<version>-Setup.exe
#
#   .\installer\build-installer.ps1            # Release build of the app + Revit button (2024, 2025, 2026), tests, setup
#   .\installer\build-installer.ps1 -NoTests   # without running the tests
#
# Needs Revit 2024, 2025 and 2026 installed on this computer (each DLL compiles against that year's RevitAPI.dll), the
# .NET SDK and Inno Setup 7. Works with Revit open: it only builds, it installs nothing here.
# The version comes from <Version> in Directory.Build.props.
param([switch]$NoTests)
$ErrorActionPreference = 'Continue'
$root = Split-Path $PSScriptRoot -Parent
$name = 'Grid.AddinManager'
$years = @('2024', '2025', '2026')
$stage = Join-Path $root 'dist\stage'
$buildRoot = Join-Path $env:LOCALAPPDATA "RevitAddins\build\$name\"

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props') -Encoding UTF8
$version = @($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
if (-not $version) { Write-Host 'FAILED: no <Version> in Directory.Build.props' -ForegroundColor Red; exit 1 }

$iscc = @('C:\Program Files\Inno Setup 7\ISCC.exe', "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
          'C:\Program Files (x86)\Inno Setup 6\ISCC.exe') | Where-Object { Test-Path $_ }
$iscc = @($iscc)[0]
if (-not $iscc) { Write-Host 'FAILED: Inno Setup (ISCC.exe) not found' -ForegroundColor Red; exit 1 }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'app') | Out-Null

Write-Host '== App (Release)' -ForegroundColor Cyan
& dotnet build (Join-Path $root 'src\AddinManager\AddinManager.csproj') -c Release -nologo -v:minimal
if ($LASTEXITCODE -ne 0) { Write-Host 'FAILED: build app' -ForegroundColor Red; exit 1 }
$appOut = Join-Path $buildRoot 'bin\AddinManager\Release'
Copy-Item (Join-Path $appOut "$name.exe"), (Join-Path $appOut "$name.exe.config") (Join-Path $stage 'app') -Force

foreach ($y in $years) {
    Write-Host "== Revit $y (Release)" -ForegroundColor Cyan
    if (-not (Test-Path "C:\Program Files\Autodesk\Revit $y\RevitAPI.dll")) {
        Write-Host "FAILED: Revit $y is not installed on this computer; the installer needs every version" -ForegroundColor Red; exit 1
    }
    & dotnet build (Join-Path $root 'src\AddinManager.Revit\AddinManager.Revit.csproj') -c Release "-p:RevitVersion=$y" -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { Write-Host "FAILED: build $y" -ForegroundColor Red; exit 1 }
    $dest = New-Item -ItemType Directory -Force (Join-Path $stage $y)
    Get-ChildItem (Join-Path $buildRoot "bin\AddinManager.Revit\Release\$y") -File -Filter *.dll | Copy-Item -Destination $dest -Force
}
Copy-Item (Join-Path $root "src\AddinManager.Revit\$name.addin") $stage -Force

if (-not $NoTests) {
    Write-Host '== Tests' -ForegroundColor Cyan
    & dotnet test (Join-Path $root 'tests\AddinManager.Tests\AddinManager.Tests.csproj') -nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { Write-Host 'FAILED: tests' -ForegroundColor Red; exit 1 }
}

Write-Host "== Installer $version" -ForegroundColor Cyan
& $iscc /Q "/DAppVersion=$version" "/DStage=$stage" (Join-Path $PSScriptRoot 'GridAddinManager.iss')
if ($LASTEXITCODE -ne 0) { Write-Host 'FAILED: Inno Setup' -ForegroundColor Red; exit 1 }
$exe = Join-Path $root "dist\GRID-AddinManager-$version-Setup.exe"
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash
Write-Host ("OK  {0}  ({1:N1} MB)  SHA256 {2}" -f $exe, ((Get-Item $exe).Length / 1MB), $hash) -ForegroundColor Green
