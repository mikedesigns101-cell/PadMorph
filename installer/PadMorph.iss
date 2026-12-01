; PadMorph installer: the app plus the two drivers it needs (ViGEmBus and HidHide),
; installed silently and only when they are missing. One click, one Windows permission prompt.
; Build: ISCC.exe installer\PadMorph.iss   (expects dist\PadMorph.exe and installer\redist\*.exe)

#define AppName "PadMorph"
#define AppVersion "1.1.0"
#define ViGEmSetup "ViGEmBus_1.22.0_x64_x86_arm64.exe"
#define HidHideSetup "HidHide_1.5.230_x64.exe"

[Setup]
AppId={{C17B350A-2341-43D4-9C97-49078AA10105}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=mikedesigns101-cell
AppPublisherURL=https://github.com/mikedesigns101-cell/PadMorph
AppSupportURL=https://github.com/mikedesigns101-cell/PadMorph/issues
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=PadMorph-Setup-{#AppVersion}
SetupIconFile=..\src\PadMorph\Assets\padmorph.ico
UninstallDisplayIcon={app}\PadMorph.exe
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=force
RestartApplications=no
LicenseFile=..\LICENSE

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
es.Drivers=Instalando los drivers de mandos (ViGEmBus y HidHide)...
en.Drivers=Installing the controller drivers (ViGEmBus and HidHide)...
es.InstViGEm=Instalando ViGEmBus (mando virtual)...
en.InstViGEm=Installing ViGEmBus (virtual controller)...
es.InstHidHide=Instalando HidHide (esconde el mando real a los juegos)...
en.InstHidHide=Installing HidHide (hides the real controller from games)...
es.DriverFailed=No se pudo instalar %1 (código %2). PadMorph funcionará igual, pero puedes instalarlo a mano desde su página oficial.
en.DriverFailed=%1 could not be installed (code %2). PadMorph will still run, but you can install it manually from its official page.
es.DesktopIcon=Crear un acceso directo en el escritorio
en.DesktopIcon=Create a desktop shortcut
es.Launch=Abrir PadMorph
en.Launch=Open PadMorph

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
Source: "..\dist\PadMorph.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"
Source: "THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"
Source: "redist\{#ViGEmSetup}"; Flags: dontcopy
Source: "redist\{#HidHideSetup}"; Flags: dontcopy

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\PadMorph.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\PadMorph.exe"; Tasks: desktopicon

[Run]
; Run as the normal user, not as admin: settings and "start with Windows" belong to the user.
Filename: "{app}\PadMorph.exe"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
; Give back any hidden controller and remove the startup entry. Drivers stay: other apps may use them.
Filename: "{app}\PadMorph.exe"; Parameters: "--uninstall"; Flags: waituntilterminated; RunOnceId: "PadMorphRestore"

[Code]
var
  RebootNeeded: Boolean;

function DriverInstalled(const Service: String): Boolean;
begin
  Result := RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\' + Service);
end;

procedure KillPadMorph;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM PadMorph.exe /F', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function DriverFilePresent(const Name: String): Boolean;
begin
  Result := FileExists(ExpandConstant('{sys}\drivers\') + Name + '.sys');
end;

function RunDriverSetup(const Setup, Name: String): Integer;
begin
  // Advanced Installer bootstrapper: no UI, quiet MSI, never reboot by itself.
  if not Exec(ExpandConstant('{tmp}\') + Setup, '/exenoui /qn /norestart', '', SW_HIDE, ewWaitUntilTerminated, Result) then
    Result := -1;
  Log(Format('%s: exit code %d, driver file present: %d', [Name, Result, Ord(DriverFilePresent(Name))]));
end;

procedure InstallDriver(const Setup, Name, Status: String);
var
  Code: Integer;
begin
  WizardForm.StatusLabel.Caption := Status;
  ExtractTemporaryFile(Setup);
  Code := RunDriverSetup(Setup, Name);
  // Seen with ViGEmBus over an old version: the first pass removes the old driver and stops
  // with 1604; a second pass completes the install. Retry once whenever the driver is not there.
  if ((Code <> 0) and (Code <> 3010) and (Code <> 1641)) or not DriverFilePresent(Name) then
    Code := RunDriverSetup(Setup, Name);
  if (Code = 0) and not DriverFilePresent(Name) then
    Code := -2;
  if (Code = 3010) or (Code = 1641) then
    RebootNeeded := True
  else if Code <> 0 then
    MsgBox(FmtMessage(CustomMessage('DriverFailed'), [Name, IntToStr(Code)]), mbInformation, MB_OK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  KillPadMorph; // an older copy in the tray would lock the exe
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if not DriverInstalled('ViGEmBus') then
      InstallDriver('{#ViGEmSetup}', 'ViGEmBus', CustomMessage('InstViGEm'));
    if not DriverInstalled('HidHide') then
      InstallDriver('{#HidHideSetup}', 'HidHide', CustomMessage('InstHidHide'));
  end;
end;

function NeedRestart(): Boolean;
begin
  Result := RebootNeeded;
end;

function InitializeUninstall(): Boolean;
begin
  KillPadMorph; // then [UninstallRun] restores the hidden pads
  Result := True;
end;
