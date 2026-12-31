; ADR-MDA-007: installer of Windows. Built by build.ps1, which passes the version and the folders.
#ifndef AppVersion
  #error Pass /DAppVersion, /DSourceDir, /DOutputDir and /DLicenseFile.
#endif

[Setup]
; Never change AppId: it is what makes a new version replace the installed one.
AppId={{7C1B2E64-5F0A-4B9C-9B0E-2D8A6B1F4C53}
AppName=My Data Administrator
AppVersion={#AppVersion}
AppVerName=My Data Administrator {#AppVersion}
AppPublisher=My Data Administrator project
AppPublisherURL=https://mydataadministrator.aplicativoia.online
AppSupportURL=https://github.com/DiegoMendesRodrigues/My-Data-Administrator/issues
DefaultDirName={autopf}\My Data Administrator
DefaultGroupName=My Data Administrator
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile={#LicenseFile}
OutputDir={#OutputDir}
OutputBaseFilename=MyDataAdministrator-{#AppVersion}-win-x64-setup
SetupIconFile=..\..\..\src\Presentation\Presentation.Controls\Assets\Logo\app-icon.ico
UninstallDisplayIcon={app}\MyDataAdministrator.exe
Compression=lzma2/max
SolidCompression=yes
CloseApplications=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "ptpt"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\My Data Administrator"; Filename: "{app}\MyDataAdministrator.exe"
Name: "{autodesktop}\My Data Administrator"; Filename: "{app}\MyDataAdministrator.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\MyDataAdministrator.exe"; Description: "{cm:LaunchProgram,My Data Administrator}"; Flags: nowait postinstall skipifsilent

; The data folder and the passwords of the system secret store are the user's: uninstalling leaves them.
