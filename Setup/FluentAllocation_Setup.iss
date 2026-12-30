; installer for Fluent Allocation, the WinUI version
; release.yml passes the version from FluentAllocation.csproj via /DMyAppVersion; a manual compile falls back to the
; version below and expects an existing publish through the win-x64 profile

#define MyAppName "Fluent Allocation"
#ifndef MyAppVersion
  #define MyAppVersion "2.0.0"
#endif
#define MyAppPublisher "Daniel Čech"
#define MyAppExeName "FluentAllocation.exe"
; the file type of a project; one ProgID, removed again on uninstall
#define ProjectExtension ".allocation"
#define ProjectProgId "FluentAllocation.Project"
; must stay in sync with PublishDir in FluentAllocation/Properties/PublishProfiles/win-x64.pubxml
#define PublishDir "..\FluentAllocation\bin\x64\Release\net10.0-windows10.0.19041.0\publish\win-x64"

[Setup]
; NOTE: The value of AppId uniquely identifies this application. Do not use the same AppId value in installers for other applications.
; its own id, so it installs next to the WPF version 1, which keeps {0C4F2DBF-A60A-457F-854D-DA02BCC3C42E}
AppId={{64B4A4A1-2428-4039-BD3B-9CCA83613EF0}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
VersionInfoVersion={#MyAppVersion}.0
DefaultDirName={autopf}\{#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
; the app is published self-contained for win-x64, so setup refuses to run anywhere else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE.txt
; installs into Program Files and therefore asks for elevation; the app itself never needs it, its settings live in
; the users %LocalAppData%\FluentAllocation
OutputDir=.\Output
OutputBaseFilename=FluentAllocation_Installer
SetupIconFile=..\FluentAllocation\Assets\Icon\Icon.ico
SolidCompression=yes
WizardStyle=modern dynamic
; tells Explorer about the file type below, so project files show the app icon at once
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Excludes keeps a local portable marker and its Persistence folder out, so no installed build writes into
; Program Files
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "\portable.txt,\Persistence"

[Registry]
; a project file opens in the app: Explorer starts it with the path, and a running app takes it over as a tab; the
; extension only points to the ProgID, so another app that owns it keeps it and the app is offered under Open with
Root: HKA; Subkey: "Software\Classes\{#ProjectExtension}\OpenWithProgids"; ValueType: string; ValueName: "{#ProjectProgId}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\{#ProjectExtension}"; ValueType: string; ValueName: ""; ValueData: "{#ProjectProgId}"; Flags: uninsdeletevalue createvalueifdoesntexist
Root: HKA; Subkey: "Software\Classes\{#ProjectProgId}"; ValueType: string; ValueName: ""; ValueData: "Fluent Allocation Project"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#ProjectProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\{#ProjectProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: "{#ProjectExtension}"; ValueData: ""; Flags: uninsdeletekey

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
