#ifndef AppVersion
  #define AppVersion "0.8.6"
#endif

#ifndef PublishDir
  #define PublishDir "..\dist\DeskRealm"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts\release"
#endif

#define AppName "DeskRealm"
#define AppId "{{5F73E8A6-3A8E-4E31-9D8F-5A9F6A2B0C7E}}"

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher="Ayahua (original author); maintained by AmirhoseiNx4"
AppPublisherURL=https://github.com/AmirhoseiNx4/DeskRealm
AppSupportURL=https://github.com/AmirhoseiNx4/DeskRealm/issues
AppUpdatesURL=https://github.com/AmirhoseiNx4/DeskRealm/releases
DefaultDirName={localappdata}\Programs\DeskRealm
DefaultGroupName=DeskRealm
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=DeskRealm-Setup
SetupIconFile=..\src\DeskRealm.App\Assets\DeskRealm.ico
UninstallDisplayIcon={app}\DeskRealm.App.exe
UninstallDisplayName=DeskRealm

Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=DeskRealm.App.exe
RestartApplications=no
AppMutex=DeskRealm.App.SingleInstance.v0.1
Uninstallable=yes
VersionInfoCompany="DeskRealm (original author Ayahua; fork maintained by AmirhoseiNx4)"
VersionInfoDescription=DeskRealm Windows virtual desktop workspaces
VersionInfoProductName=DeskRealm
VersionInfoProductVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
VersionInfoCopyright="Copyright (c) 2026 Ayahua; fork modifications Copyright (c) 2026 AmirhoseiNx4"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\DeskRealm\DeskRealm"; Filename: "{app}\DeskRealm.App.exe"; WorkingDir: "{app}"; IconFilename: "{app}\DeskRealm.App.exe"

[Run]
Filename: "{app}\DeskRealm.App.exe"; Description: "Launch DeskRealm"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{sys}\reg.exe"; Parameters: "delete ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v ""DeskRealm"" /f"; Flags: runhidden; Check: IsDeskRealmStartupEntry

[Code]
function IsDeskRealmStartupEntry: Boolean;
var
  StartupCommand: string;
begin
  Result := False;
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'DeskRealm', StartupCommand) then
    Result := Pos(Lowercase(ExpandConstant('{app}\DeskRealm.App.exe')), Lowercase(StartupCommand)) > 0;
end;

[executed on device: AmirhoseiN (889bf381-c08d-4ecd-a0d0-b6a352211e72)]