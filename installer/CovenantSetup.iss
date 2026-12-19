; Inno Setup 6 Script for CovenantSetup.exe
; Packages a standalone Windows installer with PC port selection and bundled music.

#define MyAppName "Covenant"
#define MyAppVersion "1.0.0"
#define MyAppExeName "Covenant.exe"

[Setup]
AppId={{8F6C2B9E-4A31-4E5A-9D1C-COVENANT0001}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
OutputDir=..\dist
OutputBaseFilename=CovenantSetup
SetupIconFile=..\src\Assets\covenant.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "port_bogdy"; Description: "Victory / Bogdy"; GroupDescription: "Automatically apply to selected PC ports (optional):"
Name: "port_vodka"; Description: "VODKA"; GroupDescription: "Automatically apply to selected PC ports (optional):"
Name: "port_larp_amd"; Description: "LARP AMD"; GroupDescription: "Automatically apply to selected PC ports (optional):"
Name: "port_larp_city"; Description: "LARP / LarpCity"; GroupDescription: "Automatically apply to selected PC ports (optional):"

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\scripts\Install-Covenant.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\config\*"; DestDir: "{app}\config"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\plugin\*"; DestDir: "{app}\plugin"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\payload\*"; DestDir: "{app}\payload"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Install-Covenant.ps1"" -PayloadDir ""{app}\payload"" -ConfigDir ""{app}\config"" -PluginDir ""{app}\plugin"" -OnlyPortIds ""victory-bogdy"" -Silent"; Flags: runhidden waituntilterminated skipifsilent; Tasks: port_bogdy
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Install-Covenant.ps1"" -PayloadDir ""{app}\payload"" -ConfigDir ""{app}\config"" -PluginDir ""{app}\plugin"" -OnlyPortIds ""vodka"" -Silent"; Flags: runhidden waituntilterminated skipifsilent; Tasks: port_vodka
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Install-Covenant.ps1"" -PayloadDir ""{app}\payload"" -ConfigDir ""{app}\config"" -PluginDir ""{app}\plugin"" -OnlyPortIds ""larp-amd"" -Silent"; Flags: runhidden waituntilterminated skipifsilent; Tasks: port_larp_amd
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Install-Covenant.ps1"" -PayloadDir ""{app}\payload"" -ConfigDir ""{app}\config"" -PluginDir ""{app}\plugin"" -OnlyPortIds ""larp-city"" -Silent"; Flags: runhidden waituntilterminated skipifsilent; Tasks: port_larp_city
Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent
