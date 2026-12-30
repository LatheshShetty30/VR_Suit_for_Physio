; PhysioVR Windows installer (Inno Setup 6.3 or later). Normally compiled by build.ps1.
; Silent options: /DATADIR="D:\PhysioVR data" chooses the patient-data folder.

#ifndef AppVersion
  #define AppVersion "0.2.0"
#endif
#ifndef BuildDir
  #define BuildDir "..\Builds\Windows"
#endif
#if !FileExists(AddBackslash(BuildDir) + "PhysioVR.exe")
  #error PhysioVR.exe was not found in the build folder. Build the Windows app in Unity first.
#endif

[Setup]
; Never change AppId: upgrades and uninstalling depend on it.
AppId={{33CE62A6-5D54-40C5-A527-807D4CEEE4E8}
AppName=PhysioVR
AppVersion={#AppVersion}
AppPublisher=PhysioVR
VersionInfoVersion={#AppVersion}
LicenseFile=..\LICENSE
OutputDir=Output
OutputBaseFilename=PhysioVR-Setup-{#AppVersion}
DefaultDirName={autopf}\PhysioVR
DefaultGroupName=PhysioVR
AllowNoIcons=yes
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\PhysioVR.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Unity's own folder. Patient data is never in here: a data folder inside {app} is refused below.
Type: filesandordirs; Name: "{app}\PhysioVR_Data"

[Dirs]
; The patient-data folder is never removed by the uninstaller.
Name: "{code:GetDataDir}"; Flags: uninsneveruninstall; Permissions: users-modify; Check: IsAdminInstallMode
Name: "{code:GetDataDir}"; Flags: uninsneveruninstall; Check: not IsAdminInstallMode

[Files]
; A leading backslash means "at the top of the build folder only". Data left there by a test must not be shipped.
Source: "{#BuildDir}\*"; DestDir: "{app}"; Excludes: "*_BackUpThisFolder_ButDontShipItWithYourGame,*DoNotShip*,\datapath.txt,\identity,\sessions,\settings,\Exports,\Backups"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
; Written by PrepareToInstall. Installed as a file so that errors are reported and the uninstaller removes it.
Source: "{tmp}\datapath.txt"; DestDir: "{app}"; Flags: external ignoreversion

[Icons]
Name: "{group}\PhysioVR"; Filename: "{app}\PhysioVR.exe"
Name: "{autodesktop}\PhysioVR"; Filename: "{app}\PhysioVR.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PhysioVR.exe"; Description: "{cm:LaunchProgram,PhysioVR}"; Flags: nowait postinstall skipifsilent unchecked

[Code]
var
  DataPage: TInputDirWizardPage;
  PreviousDataDir: String;
  UninstallDataDir: String;

function GetDataDir(Param: String): String;
begin
  Result := RemoveBackslashUnlessRoot(Trim(DataPage.Values[0]));
end;

function ReadDataPathFile(AppDir: String): String;
var
  Lines: TArrayOfString;
begin
  Result := '';
  if LoadStringsFromFile(AddBackslash(AppDir) + 'datapath.txt', Lines) then
    if GetArrayLength(Lines) > 0 then
      Result := Trim(Lines[0]);
end;

{ True when Path is Folder itself or lies inside it. }
function IsInside(Path, Folder: String): Boolean;
begin
  Result := Pos(Lowercase(AddBackslash(ExpandFileName(Folder))), Lowercase(AddBackslash(ExpandFileName(Path)))) = 1;
end;

{ Returns the reason a data folder cannot be used, or an empty string. }
function DataDirProblem(Dir: String): String;
begin
  Result := '';
  if (Length(Dir) < 3) or (Dir[2] <> ':') or (Dir[3] <> '\') then
    Result := 'Enter a full path on a drive of this PC, for example D:\PhysioVR\Data.'
  else if Length(RemoveBackslashUnlessRoot(ExpandFileName(Dir))) <= 3 then
    Result := 'Choose a folder, not a whole drive.'
  else if IsInside(Dir, WizardDirValue) or IsInside(WizardDirValue, Dir) then
    Result := 'The patient-data folder must be separate from the program folder.'
  else if IsInside(Dir, ExpandConstant('{win}')) or IsInside(Dir, ExpandConstant('{commonpf32}'))
    or IsInside(Dir, ExpandConstant('{commonpf64}')) or IsInside(ExpandConstant('{commonappdata}'), Dir)
    or IsInside(GetEnv('USERPROFILE'), Dir) then
    Result := 'Choose a folder used only for PhysioVR data, not a Windows system or profile folder.';
end;

{ The wizard page would silently turn a relative /DATADIR into a path under the current folder. }
function InitializeSetup: Boolean;
var
  Dir: String;
begin
  Dir := ExpandConstant('{param:DATADIR|}');
  Result := (Dir = '') or ((Length(Dir) >= 3) and (Dir[2] = ':') and (Dir[3] = '\'));
  if not Result then
    SuppressibleMsgBox('/DATADIR must be a full path on a drive of this PC, for example D:\PhysioVR\Data.',
      mbError, MB_OK, IDOK);
end;

procedure InitializeWizard;
begin
  DataPage := CreateInputDirPage(wpSelectDir, 'Patient-data folder',
    'Where should PhysioVR keep patient data?',
    'Use a folder on this PC that is used only for PhysioVR and is included in your backups. ' +
    'When installing for all users, every Windows user of this PC can open and change files in it. ' +
    'Uninstalling PhysioVR never deletes this folder.' + #13#10#13#10 +
    'If you change the folder during an upgrade, existing data is not moved.',
    True, 'PhysioVR Data');
  DataPage.Add('');

  { datapath.txt comes first: it is what the installed app really uses. }
  PreviousDataDir := ReadDataPathFile(WizardDirValue);
  if PreviousDataDir = '' then
    PreviousDataDir := GetPreviousData('DataDir', '');

  DataPage.Values[0] := ExpandConstant('{param:DATADIR|}');
  if DataPage.Values[0] = '' then
    DataPage.Values[0] := PreviousDataDir;
  if DataPage.Values[0] = '' then
  begin
    { "Only me" keeps the data in this user's profile, which other accounts cannot read. }
    if IsAdminInstallMode then
      DataPage.Values[0] := ExpandConstant('{commonappdata}\PhysioVR\Data')
    else
      DataPage.Values[0] := ExpandConstant('{localappdata}\PhysioVR\Data');
  end;

  CreateOutputMsgPage(wpInfoBefore, 'Before you use PhysioVR',
    'The headset software is separate and is not installed by this Setup.',
    'Each PC also needs:' + #13#10#13#10 +
    '  -  the Meta Horizon Link app, installed from Meta' + #13#10 +
    '  -  a Meta account, signed in on the PC and the headset' + #13#10 +
    '  -  a Meta Quest headset, set up and connected with Link' + #13#10 +
    '  -  Meta Horizon Link set as the active OpenXR runtime (in its settings)' + #13#10#13#10 +
    'You can do these steps before or after this installation.' + #13#10#13#10 +
    'PhysioVR is a prototype for use under the supervision of a physiotherapist. It is not a medical device.');
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(PreviousDataKey, 'DataDir', GetDataDir(''));
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Result := True;
  if CurPageID <> DataPage.ID then
    Exit;
  Problem := DataDirProblem(GetDataDir(''));
  if Problem <> '' then
  begin
    SuppressibleMsgBox(Problem, mbError, MB_OK, IDOK);
    Result := False;
  end
  else if IsAdminInstallMode and DirExists(GetDataDir(''))
    and (CompareText(GetDataDir(''), RemoveBackslashUnlessRoot(PreviousDataDir)) <> 0) then
    Result := SuppressibleMsgBox('This folder already exists:' + #13#10#13#10 + GetDataDir('') + #13#10#13#10 +
      'Every Windows user of this PC will be able to open and change everything in it. Use this folder?',
      mbConfirmation, MB_YESNO, IDYES) = IDYES;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine + 'Patient-data folder:' + NewLine + Space + GetDataDir('');
  if MemoGroupInfo <> '' then
    Result := Result + NewLine + NewLine + MemoGroupInfo;
  if MemoTasksInfo <> '' then
    Result := Result + NewLine + NewLine + MemoTasksInfo;
end;

{ Checks the data folder before anything is changed. A returned text stops the installation. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Lines: TArrayOfString;
  Probe: String;
begin
  Result := DataDirProblem(GetDataDir(''));
  if Result <> '' then
    Exit;

  Probe := AddBackslash(GetDataDir('')) + 'physiovr-setup-write-test.tmp';
  if not ForceDirectories(GetDataDir('')) or not SaveStringToFile(Probe, 'test', False) then
  begin
    Result := 'Setup cannot write to the patient-data folder: ' + GetDataDir('');
    Exit;
  end;
  DeleteFile(Probe);

  SetArrayLength(Lines, 1);
  Lines[0] := GetDataDir('');
  if not SaveStringsToUTF8FileWithoutBOM(ExpandConstant('{tmp}\datapath.txt'), Lines, False) then
    Result := 'Setup could not save the patient-data folder setting.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    UninstallDataDir := ReadDataPathFile(ExpandConstant('{app}'))
  else if (CurUninstallStep = usPostUninstall) and (UninstallDataDir <> '') then
    SuppressibleMsgBox('Patient data was not deleted. It is still in:' + #13#10#13#10 + UninstallDataDir,
      mbInformation, MB_OK, IDOK);
end;
