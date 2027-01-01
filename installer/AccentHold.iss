; Installs AccentHold to Program Files and starts it at sign-in; built by scripts\build-installer.ps1, which defines AppVersion and PublishDir.
#ifndef AppVersion
  #error Build with scripts\build-installer.ps1
#endif

#define AppName "AccentHold"
#define AppPublisher "Adrien Masanet"
#define AppExe "AccentHold.exe"
#define AppUrl "https://github.com/AdrienMasanet/AccentHold"

[Setup]
AppId={{7C80ECFE-C67C-4B2F-AAFF-8FDF7F95AA08}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppSupportURL={#AppUrl}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=yes
UninstallDisplayIcon={app}\{#AppExe}
LicenseFile=..\LICENSE
OutputDir=..\out
OutputBaseFilename=AccentHold-Setup-{#AppVersion}
SetupIconFile=..\src\AccentHold\Assets\icon.ico
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
PrivilegesRequired=admin

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"

[Tasks]
Name: "startup"; Description: "Start {#AppName} automatically when I sign in"
Name: "startup\admin"; Description: "Run with administrator privileges (recommended, so accents also work in apps running as admin)"

[Registry]
; Shows in the startup apps of Windows; starting elevated takes a scheduled task instead, created below.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Tasks: startup and not startup\admin; Flags: uninsdeletevalue

[Code]
function Run(const Name, Params: string): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\') + Name, Params, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure KillRunning;
begin
  Run('taskkill.exe', '/IM {#AppExe} /F');
end;

procedure RemoveAutostart;
begin
  Run('schtasks.exe', '/Delete /TN "{#AppName}" /F');
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}');
end;

// Registers a task that starts the application elevated at sign-in, without storing any password.
function CreateLogonTask: Boolean;
var
  User, Xml, Path: string;
begin
  User := GetEnv('USERDOMAIN') + '\' + GetEnv('USERNAME');
  StringChangeEx(User, '&', '&amp;', True);
  // Every key typed goes through the application, so it runs at normal priority (4) and not at that of background tasks (7).
  Xml :=
    '<?xml version="1.0" encoding="UTF-16"?>' +
    '<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">' +
    '<RegistrationInfo><Description>Starts {#AppName} at sign-in.</Description></RegistrationInfo>' +
    '<Triggers><LogonTrigger><UserId>' + User + '</UserId></LogonTrigger></Triggers>' +
    '<Principals><Principal id="Author"><UserId>' + User + '</UserId>' +
    '<LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>' +
    '<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>' +
    '<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>' +
    '<StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>' +
    '<Actions Context="Author"><Exec><Command>' + ExpandConstant('{app}\{#AppExe}') + '</Command></Exec></Actions>' +
    '</Task>';
  Path := ExpandConstant('{tmp}\task.xml');
  Result := SaveStringToFile(Path, Xml, False) and Run('schtasks.exe', '/Create /TN "{#AppName}" /XML "' + Path + '" /F');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssInstall then
  begin
    KillRunning;
    // The previous installation may have been set up differently.
    RemoveAutostart;
  end
  else if CurStep = ssPostInstall then
  begin
    if not (WizardIsTaskSelected('startup\admin') and CreateLogonTask and Run('schtasks.exe', '/Run /TN "{#AppName}"')) then
      ExecAsOriginalUser(ExpandConstant('{app}\{#AppExe}'), '', '', SW_SHOW, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    KillRunning;
    RemoveAutostart;
  end;
end;
