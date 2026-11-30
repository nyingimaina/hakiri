; Per-user Windows installer for the hakiri CLI. No administrator rights: everything lives under
; %LOCALAPPDATA%\Programs\Hakiri and the user PATH is updated (and restored on uninstall).
;
; Build with installer\build.ps1 (publishes the sidecar first, then runs Inno Setup).

#define AppName "Hakiri"
#define AppVersion "0.3.1"
#define AppPublisher "Jattac"
#define AppUrl "https://github.com/nyingimaina/hakiri"

[Setup]
AppId={{8F3A2C1D-7B4E-4A9C-9E21-5D6B7C8A1F02}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
AppUpdatesURL={#AppUrl}
DefaultDirName={localappdata}\Programs\Hakiri
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=hakiri-{#AppVersion}-setup
UninstallDisplayIcon={app}\hakiri.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ChangesEnvironment=yes
VersionInfoVersion=0.3.1.0
VersionInfoDescription=Hakiri CLI installer
VersionInfoProductName=Hakiri

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "path"; Description: "Add hakiri to my PATH (so every project can call it)"; GroupDescription: "Integration:"; Flags: checkedonce

[Files]
Source: "staging\hakiri.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\install.md"; DestDir: "{app}\docs"; Flags: ignoreversion

[Icons]
Name: "{group}\Hakiri documentation"; Filename: "{app}\docs\install.md"

[Code]
const
  EnvironmentKey = 'Environment';

function PathContains(const Path, Dir: string): Boolean;
begin
  Result := Pos(';' + Uppercase(Dir) + ';', ';' + Uppercase(Path) + ';') > 0;
end;

{ Rebuilds a semicolon list without one entry. Handles the entry being first, last, middle, or the only one. }
function WithoutEntry(const List, Entry: string): string;
var
  Rest, Item: string;
  P: Integer;
begin
  Result := '';
  Rest := List;
  while Rest <> '' do
  begin
    P := Pos(';', Rest);
    if P = 0 then
    begin
      Item := Rest;
      Rest := '';
    end
    else
    begin
      Item := Copy(Rest, 1, P - 1);
      Rest := Copy(Rest, P + 1, Length(Rest));
    end;
    if (Item <> '') and (CompareText(Item, Entry) <> 0) then
    begin
      if Result <> '' then Result := Result + ';';
      Result := Result + Item;
    end;
  end;
end;

procedure AddToUserPath;
var
  Path: string;
begin
  if not RegQueryStringValue(HKCU, EnvironmentKey, 'Path', Path) then
  begin
    Log('Hakiri: could not read the user PATH; not adding it.');
    exit;
  end;
  if PathContains(Path, ExpandConstant('{app}')) then exit;

  if Path <> '' then
    Path := Path + ';';
  Path := Path + ExpandConstant('{app}');
  RegWriteExpandStringValue(HKCU, EnvironmentKey, 'Path', Path);
  Log('Hakiri: added ' + ExpandConstant('{app}') + ' to the user PATH.');
end;

procedure RemoveFromUserPath;
var
  Path: string;
begin
  if not RegQueryStringValue(HKCU, EnvironmentKey, 'Path', Path) then
  begin
    Log('Hakiri: could not read the user PATH; nothing to remove.');
    exit;
  end;

  Path := WithoutEntry(Path, ExpandConstant('{app}'));
  RegWriteExpandStringValue(HKCU, EnvironmentKey, 'Path', Path);
  Log('Hakiri: removed ' + ExpandConstant('{app}') + ' from the user PATH.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('path') then
    AddToUserPath;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RemoveFromUserPath;
end;
