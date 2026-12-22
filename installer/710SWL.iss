; Inno Setup 6 script for 710 SWL (per-user, self-contained .NET 10 LTS)
; Build via: ISCC.exe /DAppVersion=1.3.0 /DSourceDir=..\bin\Release\net10.0-windows\win-x64\publish /DOutputDir=..\dist installer\710SWL.iss

#ifndef AppVersion
  #define AppVersion "1.3.2"
#endif

#ifndef SourceDir
  #define SourceDir "..\bin\Release\net10.0-windows\win-x64\publish"
#endif

#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
AppId={{A710F710-5B3E-4D8C-9F21-710500000001}
AppName=710 SWL
AppVersion={#AppVersion}
AppVerName=710 SWL v{#AppVersion}
AppPublisher=William Everette (WS4ASE)
AppPublisherURL=https://ws4ase.com
AppSupportURL=https://github.com/WS4ASE/710-SWL/issues
AppUpdatesURL=https://github.com/WS4ASE/710-SWL/releases
DefaultDirName={autopf}\710 SWL
DefaultGroupName=710 SWL
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
SetupIconFile=..\Assets\710SWL.ico
OutputDir={#OutputDir}
OutputBaseFilename=710SWL-v{#AppVersion}-win-x64-Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=710SWL.exe
RestartApplications=no
UninstallDisplayIcon={app}\710SWL.exe
UninstallDisplayName=710 SWL

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\710SWL.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LibFT4222-64.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\ftd2xx.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\HELP.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\710 SWL"; Filename: "{app}\710SWL.exe"
Name: "{autodesktop}\710 SWL"; Filename: "{app}\710SWL.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\710SWL.exe"; Description: "{cm:LaunchProgram,710 SWL}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\710SWL.exe"; Flags: nowait skipifnotsilent; Check: ShouldRelaunchAfterSilentUpdate

[Code]
function ShouldRelaunchAfterSilentUpdate: Boolean;
begin
  Result := ExpandConstant('{param:relaunch|0}') = '1';
end;
