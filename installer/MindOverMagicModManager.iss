; Installer for the Mind Over Magic Mod Manager (Inno Setup 6).
; Built by tools\package.ps1: ISCC /DAppVersion=<version> /DSourceExe=<exe> /DOutputDir=<dir>

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\publish\MindOverMagicModManager.exe"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "Mind Over Magic Mod Manager"
#define ExeName "MindOverMagicModManager.exe"

[Setup]
AppId={{4C0BEE1E-75B1-4AA7-8CA1-E9A002D52D63}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Alcar
AppPublisherURL=https://github.com/Alcar-s-Mods
AppSupportURL=https://github.com/Alcar-s-Mods
VersionInfoVersion={#AppVersion}
VersionInfoCompany=Alcar
VersionInfoDescription={#AppName} Setup
AppCopyright=Copyright (c) 2026 Alcar
; Per-user install: no administrator prompt, and self-update can replace the exe.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableReadyPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupIconFile=..\src\ModManager.App\Assets\mod-manager.ico
UninstallDisplayIcon={app}\{#ExeName}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename=MindOverMagicModManager-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#ExeName}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ExeName}"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; The copy left by a self-update.
Type: files; Name: "{app}\{#ExeName}.old"
