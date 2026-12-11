#ifndef AppVersion
  #error AppVersion must be defined by the build script
#endif
#ifndef NumericVersion
  #error NumericVersion must be defined by the build script
#endif
#ifndef SourceDir
  #error SourceDir must be defined by the build script
#endif
#ifndef OutputDir
  #error OutputDir must be defined by the build script
#endif
#ifndef InstallerBaseName
  #error InstallerBaseName must be defined by the build script
#endif
#ifndef IconPath
  #error IconPath must be defined by the build script
#endif
#ifndef AppIdValue
  #define AppIdValue "{{9B62E509-9DBE-4C73-88EC-DF93F70835A1}"
#endif
#ifndef AppNameValue
  #define AppNameValue "Nax-TaskManager"
#endif
#ifndef CloseApplicationsValue
  #define CloseApplicationsValue "yes"
#endif
#ifndef UninstallRegistryId
  #define UninstallRegistryId "{9B62E509-9DBE-4C73-88EC-DF93F70835A1}"
#endif

#define AppName AppNameValue
#define AppPublisher "Naxterra"
#define AppExeName "Nax-TaskManager.exe"
; Up to 2.0.0-alpha.14 the program was NaxTaskManager.exe.
#define LegacyExeName "NaxTaskManager.exe"
#define AppUrl "https://github.com/Naxterra/Nax-TaskManager"

[Setup]
AppId={#AppIdValue}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#NumericVersion}
VersionInfoProductVersion={#NumericVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} Setup
DefaultDirName={autopf}\{#AppName}
; Reuse the existing install directory, Start Menu group, and task choices on upgrades.
UsePreviousAppDir=yes
UsePreviousGroup=yes
UsePreviousTasks=yes
DirExistsWarning=auto
DefaultGroupName={#AppName}
AllowNoIcons=yes
DisableProgramGroupPage=no
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UsePreviousPrivileges=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename={#InstallerBaseName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
SetupLogging=yes
SetupIconFile={#IconPath}
CloseApplications={#CloseApplicationsValue}
CloseApplicationsFilter={#AppExeName},{#LegacyExeName}
RestartApplications=no
UninstallDisplayIcon={app}\{#AppExeName}
LicenseFile={#SourceDir}\LICENSE

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
english.DesktopShortcut=Create a &desktop shortcut
german.DesktopShortcut=&Desktopverknüpfung erstellen
english.LaunchApplication=Launch Nax-TaskManager
german.LaunchApplication=Nax-TaskManager starten
english.RemovingPreviousVersion=Removing the existing installation...
german.RemovingPreviousVersion=Die vorhandene Installation wird entfernt...
english.PreviousUninstallFailed=The existing installation could not be removed. Setup will not continue. Uninstaller exit code:
german.PreviousUninstallFailed=Die vorhandene Installation konnte nicht entfernt werden. Setup wird nicht fortgesetzt. Deinstallations-Fehlercode:
english.PreviousUninstallerMissing=An existing installation was detected, but its uninstaller is missing. Remove or repair the existing installation in Windows Settings before trying again.
german.PreviousUninstallerMissing=Eine vorhandene Installation wurde erkannt, aber das Deinstallationsprogramm fehlt. Entfernen oder reparieren Sie die vorhandene Installation in den Windows-Einstellungen und versuchen Sie es erneut.
english.TaskManagerRestoreFailed=Windows Task Manager could not be restored, so it still opens Nax-TaskManager. If you uninstall now, Task Manager will not open until the setting is removed.%n%nUninstall anyway?
german.TaskManagerRestoreFailed=Der Windows-Task-Manager konnte nicht wiederhergestellt werden und öffnet weiterhin Nax-TaskManager. Wenn Sie jetzt deinstallieren, öffnet sich der Task-Manager nicht mehr, bis die Einstellung entfernt ist.%n%nTrotzdem deinstallieren?
english.CleanupFailed=Not everything could be cleaned up (blocked programs or the History service may remain).%n%n%1%n%nUninstall anyway?
german.CleanupFailed=Nicht alles konnte aufgeräumt werden (gesperrte Programme oder der Verlaufsdienst können bleiben).%n%n%1%n%nTrotzdem deinstallieren?
english.RemoveDataQuestion=Also delete the recorded network history, the blocked log and the settings?%n%nBlocks and rules are removed in any case. Choose No to keep the history for a later installation.
german.RemoveDataQuestion=Auch den aufgezeichneten Netzwerkverlauf, das Sperrprotokoll und die Einstellungen löschen?%n%nSperren und Regeln werden in jedem Fall entfernt. Wählen Sie Nein, um den Verlauf für eine spätere Installation zu behalten.
english.CleanupPartly=Nax-TaskManager will now be removed, but not everything could be put back.%n%n%1
german.CleanupPartly=Nax-TaskManager wird jetzt entfernt, aber nicht alles konnte zurückgesetzt werden.%n%n%1
english.MemoryRestoreFailed=The Windows memory settings this app changed (memory compression, page combining, prefetching or SysMain) could not be put back as they were.%n%n%1%n%nIf you uninstall now, they stay as they are. Uninstall anyway?
german.MemoryRestoreFailed=Die Windows-Speichereinstellungen, die diese App geändert hat (Speicherkomprimierung, Seitenzusammenführung, Prefetching oder SysMain), konnten nicht wiederhergestellt werden.%n%n%1%n%nWenn Sie jetzt deinstallieren, bleiben sie so. Trotzdem deinstallieren?
english.ServiceMoveFailed=The History service could not be moved to its new folder and may not be running. Turn it off and on again in Settings > History.%n%n%1
german.ServiceMoveFailed=Der Verlaufsdienst konnte nicht in seinen neuen Ordner verschoben werden und läuft möglicherweise nicht. Schalten Sie ihn unter Einstellungen > Verlauf aus und wieder ein.%n%n%1
english.ServiceRestartFailed=Setup stopped the History service but could not start it again. Turn it off and on again in Settings > History after installing Nax-TaskManager.
german.ServiceRestartFailed=Setup hat den Verlaufsdienst angehalten, konnte ihn aber nicht wieder starten. Schalten Sie ihn nach der Installation von Nax-TaskManager unter Einstellungen > Verlauf aus und wieder ein.
english.PerUserUpgradeNeedsStandard=Restart Setup without administrator privileges to upgrade the per-user installation.
german.PerUserUpgradeNeedsStandard=Starten Sie Setup ohne Administratorrechte neu, um die Benutzerinstallation zu aktualisieren.
english.UpgradeWelcomeTitle=Upgrade Nax-TaskManager
german.UpgradeWelcomeTitle=Nax-TaskManager aktualisieren
english.UpgradeWelcomeText=Nax-TaskManager %1 is already installed in:%n%2%n%nSetup can upgrade this installation to %3 while keeping your settings, history, rules, and Windows Task Manager setting.
german.UpgradeWelcomeText=Nax-TaskManager %1 ist bereits installiert unter:%n%2%n%nSetup kann diese Installation auf %3 aktualisieren und dabei Ihre Einstellungen, den Verlauf, die Regeln sowie die Task-Manager-Einstellung beibehalten.
english.ReinstallWelcomeTitle=Reinstall or update Nax-TaskManager
german.ReinstallWelcomeTitle=Nax-TaskManager erneut installieren
english.ReinstallWelcomeText=Nax-TaskManager %1 is already installed in:%n%2%n%nSetup can reinstall this version in place while keeping your settings, history, rules, and Windows Task Manager setting.
german.ReinstallWelcomeText=Nax-TaskManager %1 ist bereits installiert unter:%n%2%n%nSetup kann diese Version an derselben Stelle erneut installieren und dabei Ihre Einstellungen, den Verlauf, die Regeln sowie die Task-Manager-Einstellung beibehalten.
english.UpgradePageTitle=Existing installation detected
german.UpgradePageTitle=Vorhandene Installation erkannt
english.UpgradePageDesc=Choose how Setup should proceed.
german.UpgradePageDesc=Wählen Sie, wie Setup fortfahren soll.
english.UpgradePageSubCaption=An existing installation of Nax-TaskManager (%1) was found in:%n%2%n%nYour settings, history, rules, and Windows Task Manager setting will be kept.
german.UpgradePageSubCaption=Eine vorhandene Installation von Nax-TaskManager (%1) wurde gefunden unter:%n%2%n%nIhre Einstellungen, der Verlauf, die Regeln sowie die Task-Manager-Einstellung bleiben erhalten.
english.UpgradeOptionQuick=Upgrade existing installation (%1 to %2) and keep current folder and options
german.UpgradeOptionQuick=Vorhandene Installation aktualisieren (%1 auf %2) und Ordner sowie Optionen beibehalten
english.ReinstallOptionQuick=Reinstall existing installation (%1) and keep current folder and options
german.ReinstallOptionQuick=Vorhandene Installation erneut installieren (%1) und Ordner sowie Optionen beibehalten
english.UpgradeOptionCustom=Change installation folder or options
german.UpgradeOptionCustom=Installationsordner oder Optionen ändern
english.ReadyToUpgradeTitle=Ready to Upgrade
german.ReadyToUpgradeTitle=Bereit zum Aktualisieren
english.ReadyToUpgradeDesc=Setup is ready to upgrade Nax-TaskManager from %1 to %2.
german.ReadyToUpgradeDesc=Setup ist bereit, Nax-TaskManager von %1 auf %2 zu aktualisieren.
english.ReadyToReinstallTitle=Ready to Reinstall
german.ReadyToReinstallTitle=Bereit zur Neuinstallation
english.ReadyToReinstallDesc=Setup is ready to reinstall Nax-TaskManager %1.
german.ReadyToReinstallDesc=Setup ist bereit, Nax-TaskManager %1 erneut zu installieren.
english.UpgradeButton=&Upgrade
german.UpgradeButton=&Aktualisieren
english.ReinstallButton=&Reinstall
german.ReinstallButton=&Neu installieren
english.ReadyMemoUpgradeHeader=Upgrade:
german.ReadyMemoUpgradeHeader=Aktualisierung:
english.ReadyMemoUpgradeFromTo=From Nax-TaskManager %1 to %2
german.ReadyMemoUpgradeFromTo=Von Nax-TaskManager %1 auf %2
english.ReadyMemoReinstall=Reinstalling Nax-TaskManager %1 in place
german.ReadyMemoReinstall=Neuinstallation von Nax-TaskManager %1 am vorhandenen Ort
english.ReadyMemoPreserved=Settings, history, rules, and Windows Task Manager setting will be kept.
german.ReadyMemoPreserved=Einstellungen, Verlauf, Regeln und Task-Manager-Einstellung bleiben erhalten.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchApplication}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

; "Replace Windows Task Manager" still pointing at the pre-rename exe: point it at the new one (UAC prompt).
Filename: "{app}\{#AppExeName}"; Parameters: "--replace-taskmanager-on ""{app}\{#AppExeName}"""; WorkingDir: "{app}"; Flags: shellexec waituntilterminated; Verb: "runas"; Check: ShouldMoveTaskManagerReplacement

[Code]
const
  UninstallRegistryKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#UninstallRegistryId}_is1';

var
  PreviousVersionRemoved: Boolean;
  ServiceStopped: Boolean;
  ServiceMoveTried: Boolean;
  UserDataRemoved: Boolean;
  ExistingInstallFound: Boolean;
  ExistingVersion: String;
  ExistingInstallDir: String;
  InitialUpgradeDir: String;
  InitialUpgradeGroup: String;
  InitialNoIcons: Boolean;
  InitialDesktopTask: Boolean;
  IsSameVersionInstall: Boolean;
  UpgradeOptionPage: TInputOptionWizardPage;

function ExecutableFromCommand(const CommandLine: String): String;
var
  ClosingQuote: Integer;
  Separator: Integer;
  Value: String;
begin
  Value := Trim(CommandLine);
  Result := '';
  if Value = '' then
    Exit;

  if Value[1] = '"' then
  begin
    ClosingQuote := Pos('"', Copy(Value, 2, Length(Value) - 1));
    if ClosingQuote > 0 then
      Result := Copy(Value, 2, ClosingQuote - 1);
  end
  else
  begin
    Separator := Pos(' ', Value);
    if Separator > 0 then
      Result := Copy(Value, 1, Separator - 1)
    else
      Result := Value;
  end;
end;

function QueryExistingUninstaller(var Uninstaller: String; var RegistrationFound: Boolean): Boolean;
var
  CommandLine: String;
begin
  Result := False;
  RegistrationFound := False;
  Uninstaller := '';

  if IsAdminInstallMode() then
  begin
    RegistrationFound := RegQueryStringValue(HKLM64, UninstallRegistryKey, 'UninstallString', CommandLine);
    if not RegistrationFound then
      RegistrationFound := RegQueryStringValue(HKLM32, UninstallRegistryKey, 'UninstallString', CommandLine);
  end
  else
    RegistrationFound := RegQueryStringValue(HKCU, UninstallRegistryKey, 'UninstallString', CommandLine);

  if RegistrationFound then
    Uninstaller := ExecutableFromCommand(CommandLine);

  Result := RegistrationFound and (Uninstaller <> '') and FileExists(Uninstaller);
end;

function QueryExistingMetadata(var Version: String; var InstallDir: String): Boolean;
var
  RootKey: Integer;
begin
  Result := False;
  Version := '';
  InstallDir := '';

  if IsAdminInstallMode() then
  begin
    if RegKeyExists(HKLM64, UninstallRegistryKey) then
      RootKey := HKLM64
    else if RegKeyExists(HKLM32, UninstallRegistryKey) then
      RootKey := HKLM32
    else
      Exit;
  end
  else
  begin
    if RegKeyExists(HKCU, UninstallRegistryKey) then
      RootKey := HKCU
    else
      Exit;
  end;

  RegQueryStringValue(RootKey, UninstallRegistryKey, 'DisplayVersion', Version);
  if not RegQueryStringValue(RootKey, UninstallRegistryKey, 'Inno Setup: App Path', InstallDir) then
    RegQueryStringValue(RootKey, UninstallRegistryKey, 'InstallLocation', InstallDir);
  InstallDir := RemoveBackslashUnlessRoot(Trim(InstallDir));
  Result := True;
end;

function IsQuickUpgradeSelected(): Boolean;
begin
  Result := ExistingInstallFound and ((UpgradeOptionPage = nil) or (UpgradeOptionPage.SelectedValueIndex = 0));
end;

procedure InitializeWizard();
var
  Uninstaller: String;
  RegistrationFound: Boolean;
  VersionLabel: String;
begin
  ExistingInstallFound := QueryExistingUninstaller(Uninstaller, RegistrationFound);
  if ExistingInstallFound then
  begin
    QueryExistingMetadata(ExistingVersion, ExistingInstallDir);
    if ExistingInstallDir = '' then
      ExistingInstallDir := RemoveBackslashUnlessRoot(ExtractFileDir(Uninstaller));
    VersionLabel := ExistingVersion;
    if VersionLabel = '' then
      VersionLabel := 'existing';
    IsSameVersionInstall := CompareText(ExistingVersion, '{#AppVersion}') = 0;
    InitialUpgradeDir := WizardForm.DirEdit.Text;
    InitialUpgradeGroup := WizardForm.GroupEdit.Text;
    InitialNoIcons := WizardForm.NoIconsCheck.Checked;
    InitialDesktopTask := (WizardForm.TasksList.Items.Count > 0) and WizardForm.TasksList.Checked[0];

    if IsSameVersionInstall then
    begin
      WizardForm.WelcomeLabel1.Caption := CustomMessage('ReinstallWelcomeTitle');
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('ReinstallWelcomeText'), [VersionLabel, ExistingInstallDir]);
    end
    else
    begin
      WizardForm.WelcomeLabel1.Caption := CustomMessage('UpgradeWelcomeTitle');
      WizardForm.WelcomeLabel2.Caption := FmtMessage(CustomMessage('UpgradeWelcomeText'), [VersionLabel, ExistingInstallDir, '{#AppVersion}']);
    end;

    UpgradeOptionPage := CreateInputOptionPage(
      wpWelcome,
      CustomMessage('UpgradePageTitle'),
      CustomMessage('UpgradePageDesc'),
      FmtMessage(CustomMessage('UpgradePageSubCaption'), [VersionLabel, ExistingInstallDir]),
      True,
      False);
    if IsSameVersionInstall then
      UpgradeOptionPage.Add(FmtMessage(CustomMessage('ReinstallOptionQuick'), [VersionLabel]))
    else
      UpgradeOptionPage.Add(FmtMessage(CustomMessage('UpgradeOptionQuick'), [VersionLabel, '{#AppVersion}']));
    UpgradeOptionPage.Add(CustomMessage('UpgradeOptionCustom'));
    UpgradeOptionPage.SelectedValueIndex := 0;
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if not ExistingInstallFound then
    Exit;
  if IsQuickUpgradeSelected() then
  begin
    if (PageID = wpLicense) or (PageID = wpSelectDir) or (PageID = wpSelectProgramGroup) or (PageID = wpSelectTasks) then
      Result := True;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if ExistingInstallFound and (UpgradeOptionPage <> nil) and (CurPageID = UpgradeOptionPage.ID) and IsQuickUpgradeSelected() then
  begin
    WizardForm.DirEdit.Text := InitialUpgradeDir;
    WizardForm.GroupEdit.Text := InitialUpgradeGroup;
    WizardForm.NoIconsCheck.Checked := InitialNoIcons;
    if WizardForm.TasksList.Items.Count > 0 then
      WizardForm.TasksList.Checked[0] := InitialDesktopTask;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
var
  VersionLabel: String;
begin
  if (CurPageID = wpReady) and ExistingInstallFound then
  begin
    VersionLabel := ExistingVersion;
    if VersionLabel = '' then
      VersionLabel := 'existing';
    if IsSameVersionInstall then
    begin
      WizardForm.PageNameLabel.Caption := CustomMessage('ReadyToReinstallTitle');
      WizardForm.PageDescriptionLabel.Caption := FmtMessage(CustomMessage('ReadyToReinstallDesc'), [VersionLabel]);
      WizardForm.NextButton.Caption := CustomMessage('ReinstallButton');
    end
    else
    begin
      WizardForm.PageNameLabel.Caption := CustomMessage('ReadyToUpgradeTitle');
      WizardForm.PageDescriptionLabel.Caption := FmtMessage(CustomMessage('ReadyToUpgradeDesc'), [VersionLabel, '{#AppVersion}']);
      WizardForm.NextButton.Caption := CustomMessage('UpgradeButton');
    end;
  end;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  UpgradeBlock: String;
  VersionLabel: String;
begin
  Result := '';
  if ExistingInstallFound then
  begin
    VersionLabel := ExistingVersion;
    if VersionLabel = '' then
      VersionLabel := 'existing';
    UpgradeBlock := CustomMessage('ReadyMemoUpgradeHeader') + NewLine;
    if IsSameVersionInstall then
      UpgradeBlock := UpgradeBlock + Space + FmtMessage(CustomMessage('ReadyMemoReinstall'), [VersionLabel]) + NewLine
    else
      UpgradeBlock := UpgradeBlock + Space + FmtMessage(CustomMessage('ReadyMemoUpgradeFromTo'), [VersionLabel, '{#AppVersion}']) + NewLine;
    UpgradeBlock := UpgradeBlock + Space + CustomMessage('ReadyMemoPreserved');
    Result := UpgradeBlock;
  end;

  if MemoDirInfo <> '' then
  begin
    if Result <> '' then
      Result := Result + NewLine + NewLine;
    Result := Result + MemoDirInfo;
  end;
  if MemoGroupInfo <> '' then
  begin
    if Result <> '' then
      Result := Result + NewLine + NewLine;
    Result := Result + MemoGroupInfo;
  end;
  if MemoTasksInfo <> '' then
  begin
    if Result <> '' then
      Result := Result + NewLine + NewLine;
    Result := Result + MemoTasksInfo;
  end;
end;

function ExistingRegistrationRemains(): Boolean;
begin
  if IsAdminInstallMode() then
    Result := RegKeyExists(HKLM64, UninstallRegistryKey) or RegKeyExists(HKLM32, UninstallRegistryKey)
  else
    Result := RegKeyExists(HKCU, UninstallRegistryKey);
end;

function WaitForUninstallerRemoval(const Uninstaller: String): Boolean;
var
  Attempt: Integer;
begin
  for Attempt := 1 to 100 do
  begin
    if not FileExists(Uninstaller) then
    begin
      Result := True;
      Exit;
    end;
    Sleep(100);
  end;
  Result := not FileExists(Uninstaller);
end;

// Windows Task Manager still opens this app (the redirect points into this installation).
function TaskManagerStillOurs(): Boolean;
var
  Value: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe', 'Debugger', Value) then
    Result := Pos(Lowercase(ExpandConstant('{app}\{#AppExeName}')), Lowercase(Value)) > 0;
end;

// A newer setup runs this uninstaller with /NAXUPGRADE before installing itself.
function IsUpgradeUninstall(): Boolean;
var
  Index: Integer;
begin
  Result := False;
  for Index := 1 to ParamCount do
    if CompareText(ParamStr(Index), '/NAXUPGRADE') = 0 then
      Result := True;
end;

function ShouldMoveTaskManagerReplacement(): Boolean;
var
  Value: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\taskmgr.exe', 'Debugger', Value) then
    Result := Pos(Lowercase(ExpandConstant('{app}\{#LegacyExeName}')), Lowercase(Value)) > 0;
end;

// The History service is registered with a program inside this installation folder.
function ServiceRunsFromApp(): Boolean;
var
  ImagePath: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM64, 'SYSTEM\CurrentControlSet\Services\NaxTaskManagerHistory', 'ImagePath', ImagePath) then
    Result := Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(ImagePath)) > 0;
end;

// The elevated helpers only create a new "nax" file in the temporary folder and never write over one, so each run
// needs a name of its own: the time plus a random number.
function NewResultFile(const Prefix: String): String;
begin
  Result := AddBackslash(ExpandConstant('{tmp}')) + Prefix + GetDateTimeString('yyyymmddhhnnss', '-', '-') + '-' + IntToStr(Random(1000000000)) + '.txt';
end;

// The files are in place: move the stopped History service to its own folder and start it again. An install for all
// users already runs elevated.
procedure MoveHistoryService();
var
  ResultFile: String;
  ResultCode: Integer;
  Details: AnsiString;
begin
  ServiceMoveTried := True;
  ResultFile := NewResultFile('nax-setup-service-');
  if not Exec(ExpandConstant('{app}\{#AppExeName}'), '--install-history-service "' + ResultFile + '"', ExpandConstant('{app}'),
      SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    ResultCode := -1;
  Log('Moving the History service exited with code ' + IntToStr(ResultCode));
  if not LoadStringFromFile(ResultFile, Details) then
    Details := '';
  DeleteFile(ResultFile);
  if ResultCode = 0 then
    Exit;
  Log('History service details: ' + String(Details));
  if not WizardSilent() then
    MsgBox(FmtMessage(CustomMessage('ServiceMoveFailed'), [String(Details)]), mbError, MB_OK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and ServiceStopped then
    MoveHistoryService();
end;

// Setup stopped the service but never got as far as moving it (the old uninstaller failed, the copy failed or the
// user cancelled): start it again from where it was.
procedure DeinitializeSetup();
var
  ResultCode: Integer;
begin
  if ServiceStopped and (not ServiceMoveTried) then
  begin
    Exec(ExpandConstant('{sys}\net.exe'), 'start NaxTaskManagerHistory', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Log('Started the History service again, exit code ' + IntToStr(ResultCode));
    if (ResultCode <> 0) and (not WizardSilent()) then
      MsgBox(CustomMessage('ServiceRestartFailed'), mbError, MB_OK);
  end;
end;

// Closes the open windows of the app in the given folder (politely, then by force after ten seconds), matched by their
// full path so another install is left alone. Without this the old uninstaller would run while its files are in use, and
// files it can only delete at the next restart would take the new install's files with them. A process that is not
// elevated cannot close an elevated window, which then keeps its files as before. The program name of versions
// before the rename is matched too.
procedure CloseAppWindows(const Folder: String);
var
  ResultCode: Integer;
  Script: String;
  Dir: String;
begin
  // The folder goes into a single-quoted PowerShell string, where an apostrophe (C:\Users\O'Brien\...) is doubled.
  Dir := AddBackslash(Folder);
  StringChangeEx(Dir, '''', '''''', True);
  Script := '$dir = ''' + Dir + '''; ' +
    'Get-Process -Name ''Nax-TaskManager'',''NaxTaskManager'' -ErrorAction SilentlyContinue | ' +
    'Where-Object { $_.Path -and $_.Path.StartsWith($dir, [StringComparison]::OrdinalIgnoreCase) } | ' +
    'ForEach-Object { [void]$_.CloseMainWindow(); if (-not $_.WaitForExit(10000)) { Stop-Process -Id $_.Id -Force } }';
  Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "' + Script + '"',
    ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Log('Closed open app windows in ' + Folder + ', exit code ' + IntToStr(ResultCode));
end;

// sc.exe prints the state names in English on every Windows language. Both tools are called by full path from the
// system folder, which is also the working folder, so nothing in the folder setup was started from can stand in.
function ServiceIsStopped(): Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(ExpandConstant('{cmd}'),
    ExpandConstant('/c ""{sys}\sc.exe" query NaxTaskManagerHistory | "{sys}\find.exe" "STOPPED" >nul"'),
    ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Uninstaller: String;
  RegistrationFound: Boolean;
  ResultCode: Integer;
  Attempt: Integer;
begin
  Result := '';
  // Versions up to 2.0.0-alpha.41 ran the History service from {app}\HistoryService. Its running files cannot be
  // replaced, so it is stopped here and moved to its own folder after the files are copied.
  // Only a service this setup stops is moved and started again. One that was already stopped (perhaps on purpose)
  // holds no files open and stays as it is.
  if IsAdminInstallMode() and (not ServiceStopped) and ServiceRunsFromApp() and (not ServiceIsStopped()) then
  begin
    Exec(ExpandConstant('{sys}\net.exe'), 'stop NaxTaskManagerHistory', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Log('Stopped the History service before copying files, exit code ' + IntToStr(ResultCode));
    // net stop gives up waiting after a while although the service may still be stopping.
    for Attempt := 1 to 60 do
    begin
      if ServiceIsStopped() then
        Break;
      Sleep(500);
    end;
    ServiceStopped := True;
  end;
  if PreviousVersionRemoved then
    Exit;

  if not QueryExistingUninstaller(Uninstaller, RegistrationFound) then
  begin
    if RegistrationFound then
      Result := CustomMessage('PreviousUninstallerMissing');
    Exit;
  end;

  // Starting Setup elevated in per-user mode does not give it an unelevated token.
  if IsAdmin and (not IsAdminInstallMode()) then
  begin
    Result := CustomMessage('PerUserUpgradeNeedsStandard');
    Exit;
  end;

  Log('Existing installation detected. Running previous uninstaller: ' + Uninstaller);
  CloseAppWindows(ExtractFileDir(Uninstaller));
  WizardForm.StatusLabel.Caption := CustomMessage('RemovingPreviousVersion');
  // /NAXUPGRADE tells the old uninstaller this is an upgrade: keep the service, blocks and Task Manager choice.
  if (not ShellExec('', Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /NAXUPGRADE', '',
      SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
  begin
    Result := CustomMessage('PreviousUninstallFailed') + ' ' + IntToStr(ResultCode);
    Exit;
  end;

  if ExistingRegistrationRemains() or (not WaitForUninstallerRemoval(Uninstaller)) then
  begin
    Result := CustomMessage('PreviousUninstallFailed') + ' ' + IntToStr(ResultCode);
    Exit;
  end;

  PreviousVersionRemoved := True;
  Log('Previous installation removed successfully before installing the new version.');
end;

// A real uninstall (not the removal a newer setup does before upgrading) undoes everything outside the app folder in
// one elevated step: Windows Task Manager is restored if it opens this app, every block is removed (otherwise blocked
// programs would stay blocked with nothing left to unblock them) and the History service goes. It runs from
// CurUninstallStepChanged(usUninstall), after the user confirmed the uninstall and before any file is removed, so
// nothing is undone for an uninstall that is then cancelled, and a failure can still stop it.
function UninstallCleanupAllowed(): Boolean;
var
  ResultCode: Integer;
  ResultFile: String;
  Details: AnsiString;
  RemoveData: String;
begin
  Result := True;
  if IsUpgradeUninstall() then
    Exit;
  // Open windows of this install could make new blocks or rules after the cleanup removed them, and their files could
  // not be deleted. Windows that are not elevated are closed here, so this also works when the cleanup below does not
  // run (approval declined). The elevated cleanup then closes elevated ones. If it does not run, an elevated window
  // can stay open, and the CleanupFailed question below lets the user decide.
  CloseAppWindows(ExpandConstant('{app}'));
  ResultFile := NewResultFile('nax-uninstall-');
  // Only an interactive uninstall asks. A silent one (winget, scripts) keeps the history.
  RemoveData := '';
  if (not UninstallSilent()) and (MsgBox(CustomMessage('RemoveDataQuestion'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    RemoveData := ' --remove-data';
  if not ShellExec('runas', ExpandConstant('{app}\{#AppExeName}'),
      '--uninstall-cleanup "' + ExpandConstant('{app}\{#AppExeName}') + '" "' + ResultFile + '"' + RemoveData,
      ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    ResultCode := -1;
  Log('Uninstall cleanup exited with code ' + IntToStr(ResultCode));
  // The settings in the user's profile go only together with the data folder: not after a declined approval, a
  // failed service removal or memory restore (which keep the data folder) or a data folder that could not be deleted.
  UserDataRemoved := (RemoveData <> '') and (ResultCode >= 0) and ((ResultCode and (4 or 8 or 16)) = 0);
  if not LoadStringFromFile(ResultFile, Details) then
    Details := '';
  DeleteFile(ResultFile);
  if Details <> '' then
    Log('Uninstall cleanup details: ' + String(Details));
  if ResultCode = 0 then
    Exit;
  // Bits 16 (the data folder the user asked to delete could not be deleted) and 32 (an unreadable memory settings
  // record was dropped, so nothing is left to retry) leave no change to Windows that a later attempt could undo, so
  // they are only reported.
  if (ResultCode > 0) and ((ResultCode and 15) = 0) then
  begin
    if not UninstallSilent() then
      MsgBox(FmtMessage(CustomMessage('CleanupPartly'), [String(Details)]), mbInformation, MB_OK);
    Exit;
  end;
  // Removing the program now would leave Windows Task Manager pointing at a deleted file.
  if TaskManagerStillOurs() then
  begin
    if UninstallSilent() then
      Result := False
    else
      Result := MsgBox(CustomMessage('TaskManagerRestoreFailed'), mbError, MB_YESNO or MB_DEFBUTTON2) = IDYES;
    Exit;
  end;
  // A silent uninstall (winget, scripts) cannot ask, so it stops. Removing the files now would leave the service,
  // blocks, rules or changed memory settings behind with nothing left to undo them.
  if UninstallSilent() then
    Result := False
  // Only the memory settings failed (bit 8, perhaps with 16). Their record stays in the data folder, so a later
  // uninstall can still restore them.
  else if (ResultCode > 0) and ((ResultCode and 7) = 0) then
    Result := MsgBox(FmtMessage(CustomMessage('MemoryRestoreFailed'), [String(Details)]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES
  else
    Result := MsgBox(FmtMessage(CustomMessage('CleanupFailed'), [String(Details)]), mbConfirmation, MB_YESNO) = IDYES;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usUninstall) and (not UninstallCleanupAllowed()) then
    Abort;
  // The settings and the crash log live in the user's own profile, which the elevated cleanup may not see. When
  // another administrator account runs the uninstall of an install for all users, this is that account's profile,
  // and the user's own settings stay. They hold no history (see README).
  if (CurUninstallStep = usPostUninstall) and UserDataRemoved then
  begin
    DelTree(ExpandConstant('{localappdata}\NaxTaskManager'), True, True, True);
  end;
end;
