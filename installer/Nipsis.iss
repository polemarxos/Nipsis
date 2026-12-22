; Inno Setup script for Nipsis (works with Inno Setup 6 and 7)
; The build workflow publishes the app into ..\publish first, then runs: ISCC /DAppVersion=x.y.z installer\Nipsis.iss

#define AppName "Nipsis"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppExe "Nipsis.exe"

[Setup]
AppId={{5E3C9A71-2B8D-4F6E-A1C4-7D90B3E2F815}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://github.com/polemarxos/Nipsis
DefaultDirName={autopf}\Nipsis
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\installer-output
OutputBaseFilename=Nipsis-Setup-{#AppVersion}
SetupIconFile=..\Nipsis\app.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#if Ver >= 0x07000000
; Inno Setup 7 builds 32-bit installers by default; this app is 64-bit only
SetupArchitecture=x64
#endif
; the app holds this mutex while it is running; Setup asks you to close it first
AppMutex=Nipsis_SingleInstance
ShowLanguageDialog=auto

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
; Greek.isl: Inno Setup's Greek translation (jrsoftware/issrc, Files/Languages/Unofficial)
Name: "greek"; MessagesFile: "Greek.isl"

[CustomMessages]
english.DesktopIcon=Create a &desktop shortcut
english.ShortcutsGroup=Shortcuts:
english.LaunchApp=Launch {#AppName}
greek.DesktopIcon=Δημιουργία συντόμευσης στην &επιφάνεια εργασίας
greek.ShortcutsGroup=Συντομεύσεις:
greek.LaunchApp=Εκκίνηση του {#AppName}

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; GroupDescription: "{cm:ShortcutsGroup}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Dirs]
; tools Nipsis downloads are always kept here, next to Nipsis.exe
Name: "{app}\tools"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Windows caches program icons; refresh it so a new icon shows up after an update
Filename: "{sys}\ie4uinit.exe"; Parameters: "-show"; Flags: runhidden nowait skipifdoesntexist
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall shellexec skipifsilent
; started by the in-app updater (it passes /UPDATE=1): open the new version again
Filename: "{app}\{#AppExe}"; Flags: nowait shellexec; Check: IsUpdateRun

[UninstallDelete]
; downloaded tools and the update folder are removed with the app (settings in %AppData%\Nipsis stay)
Type: filesandordirs; Name: "{app}\tools"
; the previous exe kept by an in-app update
Type: files; Name: "{app}\Nipsis.old*.exe"
Type: files; Name: "{app}\Nipsis.new.exe"
Type: filesandordirs; Name: "{commonappdata}\Nipsis"

[Code]
function IsUpdateRun: Boolean;
begin
  Result := ExpandConstant('{param:update|0}') = '1';
end;
