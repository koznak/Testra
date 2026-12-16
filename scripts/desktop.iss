[Setup]
AppId=koznak.Testra
AppName=Testra
AppVersion={#Version}
DefaultDirName={localappdata}\Programs\Testra
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\Testra.exe
OutputDir={#Destination}
OutputBaseFilename=Testra-{#Version}-win-x64-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Testra"; Filename: "{app}\Testra.exe"
