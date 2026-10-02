; Inno Setup script for the LogicLab Windows installer.
;
; Build (after publishing the app to publish\win-x64):
;   iscc /DAppVersion=1.0.0 /DFileVersion=1.0.0 installer\LogicLab.iss
;
; Installs per user by default (no admin prompt) into %LOCALAPPDATA%\Programs\LogicLab.
; Pass /ALLUSERS (or choose in the dialog) to install for everyone under Program Files.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef FileVersion
  ; Numeric part only (1.2.0-beta -> 1.2.0); Windows version resources reject suffixes.
  #define FileVersion AppVersion
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\publish"
#endif

[Setup]
; Never change AppId: it is how upgrades find and replace an existing install.
AppId={{B2CF102E-8E7D-4BA9-94F9-C33B4065C823}
AppName=LogicLab
AppVersion={#AppVersion}
AppVerName=LogicLab {#AppVersion}
AppPublisher=Stephen McCulloch
AppPublisherURL=https://github.com/Smcculloch/LogicLab
AppSupportURL=https://github.com/Smcculloch/LogicLab/issues
AppUpdatesURL=https://github.com/Smcculloch/LogicLab/releases
DefaultDirName={autopf}\LogicLab
DefaultGroupName=LogicLab
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
ChangesAssociations=yes
OutputDir={#OutputDir}
OutputBaseFilename=LogicLab-{#AppVersion}-win-x64-setup
SetupIconFile=..\src\LogicLab.App\Assets\LogicLab.ico
LicenseFile=..\LICENSE
UninstallDisplayIcon={app}\LogicLab.exe
UninstallDisplayName=LogicLab
VersionInfoVersion={#FileVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "fileassoc"; Description: "Open .logic circuit files with LogicLab"; GroupDescription: "File associations:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"

[Icons]
Name: "{autoprograms}\LogicLab"; Filename: "{app}\LogicLab.exe"
Name: "{autodesktop}\LogicLab"; Filename: "{app}\LogicLab.exe"; Tasks: desktopicon

[Registry]
; HKA = HKCU for per-user installs, HKLM for all-users installs.
Root: HKA; Subkey: "Software\Classes\.logic"; ValueType: string; ValueName: ""; ValueData: "LogicLab.Circuit"; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\.logic\OpenWithProgids"; ValueType: string; ValueName: "LogicLab.Circuit"; ValueData: ""; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\LogicLab.Circuit"; ValueType: string; ValueName: ""; ValueData: "LogicLab circuit"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\LogicLab.Circuit\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\LogicLab.exe,0"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\LogicLab.Circuit\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\LogicLab.exe"" ""%1"""; Tasks: fileassoc

[Run]
Filename: "{app}\LogicLab.exe"; Description: "{cm:LaunchProgram,LogicLab}"; Flags: nowait postinstall skipifsilent
