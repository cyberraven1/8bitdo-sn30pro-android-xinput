; Inno Setup script for SN30ProXInput. Built by tools\build-release.ps1:
;   ISCC /DAppVersion=2.5.0 /DSourceDir=..\release\SN30ProXInput installer\SN30ProXInput.iss
;
; Installs for the current user only (no admin prompt): %LOCALAPPDATA%\Programs\SN30ProXInput,
; with a Start Menu entry and an uninstaller. Drivers are installed by the app itself on first run.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\release\SN30ProXInput"
#endif

[Setup]
AppId={{6D3A1B52-7C0E-4E53-9B55-5A0F0C8B2D41}
AppName=SN30ProXInput
AppVersion={#AppVersion}
AppPublisher=cyberraven1
AppPublisherURL=https://github.com/cyberraven1/8bitdo-sn30pro-android-xinput
AppSupportURL=https://github.com/cyberraven1/8bitdo-sn30pro-android-xinput/issues
AppUpdatesURL=https://github.com/cyberraven1/8bitdo-sn30pro-android-xinput/releases/latest
DefaultDirName={localappdata}\Programs\SN30ProXInput
DefaultGroupName=SN30ProXInput
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
OutputDir=..\release
OutputBaseFilename=SN30ProXInput-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=SN30ProXInput
UninstallDisplayIcon={app}\SN30ProXInput.exe
CloseApplications=no

[Tasks]
Name: "startup"; Description: "Start SN30ProXInput when I sign in to Windows"; GroupDescription: "Options:"
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Options:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\SN30ProXInput"; Filename: "{app}\SN30ProXInput.exe"
Name: "{autodesktop}\SN30ProXInput"; Filename: "{app}\SN30ProXInput.exe"; Tasks: desktopicon
; same name and arguments as the app's own "Start with Windows" setting, so that setting stays in sync
Name: "{userstartup}\SN30ProXInput"; Filename: "{app}\SN30ProXInput.exe"; Parameters: "--tray"; WorkingDir: "{app}"; Tasks: startup

[Run]
Filename: "{app}\SN30ProXInput.exe"; Description: "Start SN30ProXInput"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{userstartup}\SN30ProXInput.lnk"

[Code]
// The app runs in the tray, so close it before replacing or removing its files.
procedure CloseRunningApp();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM SN30ProXInput.exe /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseRunningApp();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseRunningApp();
  Result := True;
end;
