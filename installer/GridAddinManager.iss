; Installer for GRID Add-in Manager (Inno Setup 7). Do not run ISCC directly: use installer\build-installer.ps1, which
; builds the app and the Revit button (Release) for each Revit version, fills the staging folder and passes AppVersion
; and Stage here.
;
; Installs for the current user only, without administrator rights, in the same places as build.ps1:
;   app           {localappdata}\Programs\Grid.AddinManager\Grid.AddinManager.exe (the Revit button looks for it there)
;   Revit button  {userappdata}\Autodesk\Revit\Addins\<year>\Grid.AddinManager.addin + ...\<year>\Grid.AddinManager\*.dll
; Profiles, the change log and backups (%APPDATA% and %LOCALAPPDATA%\Grid\AddinManager) are kept on uninstall.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Stage
  #define Stage "..\dist\stage"
#endif
#define AppName "GRID Add-in Manager"
#define AddinName "Grid.AddinManager"
#define ExeName "Grid.AddinManager.exe"

[Setup]
; Fixed AppId: a newer installer recognises the installed version and replaces it.
AppId={{11916686-313B-4891-B9FB-76599EFB271D}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=GRID
AppComments=Choose which Revit add-ins load when Revit starts
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} setup
DefaultDirName={localappdata}\Programs\{#AddinName}
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=GRID-AddinManager-{#AppVersion}-Setup
SetupIconFile=..\src\AddinManager\App\AppIcon.ico
UninstallDisplayIcon={app}\{#ExeName}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Files in use (the app open, or Revit holding the button's DLL): Windows offers to close them.
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Messages]
en.WelcomeLabel2=This will install [name/ver] for your Windows user only.%n%nA desktop app to choose which Revit add-ins load when Revit starts, plus a button in Revit's GRID C# tab (Utilities panel) that opens it.%n%nClose Revit before continuing.
ptbr.WelcomeLabel2=Isto vai instalar o [name/ver] só para o seu usuário do Windows.%n%nUm app para escolher quais add-ins o Revit carrega ao abrir, e um botão na aba GRID C# do Revit (painel Utilities) que o abre.%n%nFeche o Revit antes de continuar.

[CustomMessages]
en.TypeFull=App and the Revit button for the Revit versions found
en.TypeAppOnly=App only
en.TypeCustom=Choose
en.CompApp=Add-in Manager app
en.CompButton=Button in Revit's GRID C# tab
en.DesktopIcon=Create a desktop shortcut
en.LaunchApp=Open the Add-in Manager now
en.NoNet48=This app needs .NET Framework 4.8, which comes with Windows 10 (May 2019 update) and Windows 11.%n%nInstall .NET Framework 4.8 from Microsoft and run this setup again.
en.RevitOpen=Revit is open and keeps the button's files locked. Close every Revit version, then click Back and Next.
en.RevitOpenUninstall=Close Revit before uninstalling the Add-in Manager.
ptbr.TypeFull=App e o botão do Revit para as versões encontradas
ptbr.TypeAppOnly=Só o app
ptbr.TypeCustom=Escolher
ptbr.CompApp=App Add-in Manager
ptbr.CompButton=Botão na aba GRID C# do Revit
ptbr.DesktopIcon=Criar atalho na área de trabalho
ptbr.LaunchApp=Abrir o Add-in Manager agora
ptbr.NoNet48=Este app precisa do .NET Framework 4.8, que vem com o Windows 10 (atualização de maio de 2019) e com o Windows 11.%n%nInstale o .NET Framework 4.8 da Microsoft e rode este instalador de novo.
ptbr.RevitOpen=O Revit está aberto e prende os arquivos do botão. Feche todas as versões do Revit e clique em Voltar e depois Avançar.
ptbr.RevitOpenUninstall=Feche o Revit antes de desinstalar o Add-in Manager.

[Types]
Name: "full"; Description: "{cm:TypeFull}"
Name: "apponly"; Description: "{cm:TypeAppOnly}"
Name: "custom"; Description: "{cm:TypeCustom}"; Flags: iscustom

[Components]
Name: "app"; Description: "{cm:CompApp}"; Types: full apponly custom; Flags: fixed
Name: "button"; Description: "{cm:CompButton}"; Types: full custom
Name: "button\r2024"; Description: "Revit 2024"; Types: full custom; Check: RevitInstalled('2024')
Name: "button\r2025"; Description: "Revit 2025"; Types: full custom; Check: RevitInstalled('2025')
Name: "button\r2026"; Description: "Revit 2026"; Types: full custom; Check: RevitInstalled('2026')

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"

[Files]
Source: "{#Stage}\app\*"; DestDir: "{app}"; Components: app; Flags: ignoreversion
Source: "{#Stage}\2024\*.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2024\{#AddinName}"; Components: button\r2024; Flags: ignoreversion
Source: "{#Stage}\{#AddinName}.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2024"; Components: button\r2024; Flags: ignoreversion
Source: "{#Stage}\2025\*.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025\{#AddinName}"; Components: button\r2025; Flags: ignoreversion
Source: "{#Stage}\{#AddinName}.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2025"; Components: button\r2025; Flags: ignoreversion
Source: "{#Stage}\2026\*.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026\{#AddinName}"; Components: button\r2026; Flags: ignoreversion
Source: "{#Stage}\{#AddinName}.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\2026"; Components: button\r2026; Flags: ignoreversion

[Icons]
; Same names as build.ps1 uses, so an earlier build.ps1 install is replaced, not doubled.
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#ExeName}"; Comment: "Choose which Revit add-ins load when Revit starts"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[InstallDelete]
; An earlier install by build.ps1 leaves .pdb files next to the exe and the DLLs.
Type: files; Name: "{app}\*.pdb"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2024\{#AddinName}\*.pdb"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\{#AddinName}\*.pdb"
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2026\{#AddinName}\*.pdb"

[UninstallDelete]
Type: files; Name: "{userdesktop}\{#AppName}.lnk"
Type: dirifempty; Name: "{userappdata}\Autodesk\Revit\Addins\2024\{#AddinName}"
Type: dirifempty; Name: "{userappdata}\Autodesk\Revit\Addins\2025\{#AddinName}"
Type: dirifempty; Name: "{userappdata}\Autodesk\Revit\Addins\2026\{#AddinName}"

[Run]
Filename: "{app}\{#ExeName}"; Description: "{cm:LaunchApp}"; Flags: postinstall nowait skipifsilent

[Code]
function RevitInstalled(Year: String): Boolean;
begin
  Result := FileExists(ExpandConstant('{commonpf64}\Autodesk\Revit ' + Year + '\RevitAPI.dll'));
end;

{ .NET Framework 4.8 or later: Release 528040 and up. }
function HasNet48: Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
            and (Release >= 528040);
end;

function ProcessRunning(ExeFile: String): Boolean;
var
  Wmi, Found: Variant;
begin
  Result := False;
  try
    Wmi := CreateOleObject('WbemScripting.SWbemLocator');
    Found := Wmi.ConnectServer('.', 'root\CIMV2').ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''' + ExeFile + '''');
    Result := Found.Count > 0;
  except
    Result := False;
  end;
end;

function InitializeSetup: Boolean;
begin
  Result := HasNet48;
  if not Result then
    SuppressibleMsgBox(CustomMessage('NoNet48'), mbError, MB_OK, IDOK);
end;

{ Revit only matters when the button is being installed (it may hold the DLL of an earlier version). }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if WizardIsComponentSelected('button') and ProcessRunning('Revit.exe') then
    Result := CustomMessage('RevitOpen');
end;

function InitializeUninstall: Boolean;
begin
  Result := True;
  if ProcessRunning('Revit.exe') then
  begin
    SuppressibleMsgBox(CustomMessage('RevitOpenUninstall'), mbError, MB_OK, IDOK);
    Result := False;
  end;
end;
