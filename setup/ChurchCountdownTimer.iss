; Church Countdown Timer setup. Built by BuildAndDeploy.bat; needs Inno Setup 6 (https://jrsoftware.org/isinfo.php).
; Standard Windows setup for the current user: no administrator password, listed in Settings > Apps, and removable there.
; /DTest builds a copy that can be installed and removed on a computer in use without touching the real app.

#define AppName "Church Countdown Timer"
#define AppExe "ChurchCountdownTimer.exe"
#define AppVersion GetVersionNumbersString("..\publish\ChurchCountdownTimer.exe")
#define AppVersion Copy(AppVersion, 1, RPos(".", AppVersion) - 1)

[Setup]
#ifdef Test
AppId=mrvutter.ChurchCountdownTimer.Test
AppName={#AppName} Test
OutputBaseFilename=Test Setup
#else
AppId=mrvutter.ChurchCountdownTimer
AppName={#AppName}
; The app holds this name while it is open, so setup asks for it to be closed instead of closing it during a service.
AppMutex=ChurchCountdownTimer.SingleInstance
OutputBaseFilename=ChurchCountdownTimer-Setup
#endif
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Vutter Limited
AppPublisherURL=https://github.com/mrvutter/Church-and-Event-countdown
AppSupportURL=https://github.com/mrvutter/Church-and-Event-countdown/issues
AppCopyright=Copyright (C) 2026 Vutter Limited
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup
VersionInfoProductName={#AppName}
#ifdef Test
DefaultDirName={localappdata}\Temp\SetupTest\{#AppName}
#else
DefaultDirName={localappdata}\Programs\{#AppName}
#endif
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.14393
DisableWelcomePage=no
DisableProgramGroupPage=yes
WizardStyle=modern dark
WizardBackColor=#141414
WizardImageBackColor=#141414
WizardSmallImageBackColor=#141414
WizardImageFile=wizard.png
WizardSmallImageFile=wizard-small.png
SetupIconFile=..\ChurchCountdownTimer\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\dist
Compression=lzma2/max
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
#ifdef Test
Name: "{app}\..\Desktop\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{app}\..\Start\{#AppName}"; Filename: "{app}\{#AppExe}"
#else
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Registry]
; Versions before this one listed themselves; remove that line so the app is not listed twice.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\ChurchCountdownTimer"; Flags: deletekey dontcreatekey
#endif

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
