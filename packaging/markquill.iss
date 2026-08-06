#ifndef AppVersion
  #define AppVersion "0.5.0"
#endif

#ifndef SourceDir
  #define SourceDir "..\\artifacts\\publish\\markquill-win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\\artifacts\\installer"
#endif

[Setup]
AppId={{E7B1BE5D-B0B8-4B4D-AB66-C3A00E993D9B}
AppName=markquill
AppVersion={#AppVersion}
AppPublisher=markquill contributors
AppPublisherURL=https://github.com/rwrife/markquill
DefaultDirName={autopf}\markquill
DefaultGroupName=markquill
UninstallDisplayIcon={app}\markquill.exe
OutputDir={#OutputDir}
OutputBaseFilename=markquill-setup-{#AppVersion}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop icon"; GroupDescription: "Additional icons:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\markquill"; Filename: "{app}\markquill.exe"
Name: "{autodesktop}\markquill"; Filename: "{app}\markquill.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\markquill.exe"; Description: "Launch markquill"; Flags: nowait postinstall skipifsilent
