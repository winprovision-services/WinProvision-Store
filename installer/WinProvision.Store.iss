#ifndef AppVersion
  #define AppVersion "1.0.15"
#endif
#ifndef FileVersion
  #define FileVersion "1.0.15.0"
#endif
#ifndef SourceDir
  #define SourceDir SourcePath + "..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

#define AppName "WinProvision Store"
#define AppExeName "WinProvision.Store.exe"
#define AppURL "https://github.com/winprovision-services/WinProvision-Store"

#if !FileExists(SourceDir + "\" + AppExeName) || !FileExists(SourceDir + "\winget-worker\WinProvision.WinGet.Worker.exe") || !FileExists(SourceDir + "\cli\winprovision.exe") || !FileExists(SourceDir + "\Tool\gsudo\WinProvision Elevator.exe")
  #error O publish Release deve conter a Store, o Worker WinGet, a CLI e o Elevator.
#endif

[Setup]
AppId={{71B03A9D-2C64-4E81-BF6D-3A90257F1C49}
AppName={#AppName}
LicenseFile=..\LICENSE
InfoBeforeFile=..\PRIVACY.md
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=WinProvision Store
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription=Instalador do {#AppName}
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
UsePreviousAppDir=no
DirExistsWarning=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutputDir}
OutputBaseFilename=WinProvision.Store-Setup
SetupIconFile=..\src\WinProvision.Store\app.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter={#AppExeName}
RestartApplications=no
ChangesEnvironment=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
; Keep the task name for existing /MERGETASKS callers. PATH registration is mandatory.
Name: "clipath"; Description: "Disponibilizar winprovision no PATH (CLI)"; GroupDescription: "Linha de comando:"; Check: ShowCliPathTask

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
const
  CliRegistryKey = 'Software\WinProvision Store\CLI';

function WithoutCliPath(const CurrentPath, CliPath: string): string;
var
  Part: string;
  I, Start, Kept: Integer;
begin
  Result := '';
  Kept := 0;
  Start := 1;
  for I := 1 to Length(CurrentPath) + 1 do
  begin
    if (I > Length(CurrentPath)) or (CurrentPath[I] = ';') then
    begin
      Part := Copy(CurrentPath, Start, I - Start);
      if CompareText(RemoveBackslashUnlessRoot(Trim(Part)), RemoveBackslashUnlessRoot(CliPath)) <> 0 then
      begin
        if Kept > 0 then Result := Result + ';';
        Result := Result + Part;
        Kept := Kept + 1;
      end;
      Start := I + 1;
    end;
  end;
end;

function ShowCliPathTask: Boolean;
begin
  Result := False;
end;

function EnvironmentRegistryKey: string;
begin
  if IsAdminInstallMode then
    Result := 'SYSTEM\CurrentControlSet\Control\Session Manager\Environment'
  else
    Result := 'Environment';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  CurrentPath, CliPath: string;
begin
  if CurStep = ssPostInstall then
  begin
    CliPath := ExpandConstant('{app}\cli');
    RegQueryStringValue(HKA, EnvironmentRegistryKey, 'Path', CurrentPath);
    if WithoutCliPath(CurrentPath, CliPath) = CurrentPath then
    begin
      if CurrentPath <> '' then CurrentPath := CurrentPath + ';';
      if not RegWriteExpandStringValue(HKA, EnvironmentRegistryKey, 'Path', CurrentPath + CliPath) then
        RaiseException('Não foi possível adicionar a CLI ao PATH.');
      if not RegWriteStringValue(HKA, CliRegistryKey, 'OwnedPath', CliPath) then
        RaiseException('Não foi possível registrar a configuração do PATH.');
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  CurrentPath, CliPath: string;
begin
  if (CurUninstallStep = usUninstall) and RegQueryStringValue(HKA, CliRegistryKey, 'OwnedPath', CliPath) then
  begin
    if CompareText(CliPath, ExpandConstant('{app}\cli')) = 0 then
    begin
      if RegQueryStringValue(HKA, EnvironmentRegistryKey, 'Path', CurrentPath) then
        if not RegWriteExpandStringValue(HKA, EnvironmentRegistryKey, 'Path', WithoutCliPath(CurrentPath, CliPath)) then
          RaiseException('Não foi possível remover a CLI do PATH.');
      RegDeleteValue(HKA, CliRegistryKey, 'OwnedPath');
      RegDeleteKeyIfEmpty(HKA, CliRegistryKey);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): string;
begin
  Result := '';
  if CompareText(RemoveBackslashUnlessRoot(WizardDirValue),
    ExpandConstant('{autopf}\{#AppName}')) <> 0 then
    Result := 'O destino da instalação deve ser WinProvision Store em Arquivos de Programas.';
end;
