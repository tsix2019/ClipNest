; Inno Setup script for the ClipNest .exe installer (per-user, no admin rights).
; Built by CI:  iscc /DAppVersion=0.0.1 /DArch=x64 /DSourceDir=..\publish\win-x64 /DOutputDir=..\dist installer\ClipNest.iss

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-" + Arch
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif
#if Arch == "arm64"
  #define ArchId "arm64"
#else
  #define ArchId "x64compatible"
#endif

[Setup]
AppId={{D1E53A75-D973-492F-AED1-187265E8BC9C}
AppName=ClipNest
AppVersion={#AppVersion}
AppVerName=ClipNest {#AppVersion}
AppPublisher=ClipNest contributors
AppPublisherURL=https://github.com/tsix2019/ClipNest
AppSupportURL=https://github.com/tsix2019/ClipNest/issues
DefaultDirName={localappdata}\Programs\ClipNest
DefaultGroupName=ClipNest
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed={#ArchId}
ArchitecturesInstallIn64BitMode={#ArchId}
MinVersion=10.0.17763
OutputDir={#OutputDir}
OutputBaseFilename=ClipNest-Setup-win-{#Arch}
SetupIconFile=..\src\ClipNest.App\Assets\ClipNest.ico
UninstallDisplayIcon={app}\ClipNest.exe
UninstallDisplayName=ClipNest
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
LicenseFile=..\LICENSE

[Languages]
; The privacy notice is shown before installing (required for SignPath Foundation signing).
Name: "en"; MessagesFile: "compiler:Default.isl"; InfoBeforeFile: "privacy-en.txt"
#if FileExists(CompilerPath + "Languages\ChineseSimplified.isl")
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"; InfoBeforeFile: "privacy-zh.txt"
#endif

[CustomMessages]
en.OptionsGroup=Options (can be changed later in Settings):
en.TaskStartup=Start ClipNest when I sign in to Windows
en.TaskLinkTitles=Fetch titles of copied links (visits the copied web address)
#if FileExists(CompilerPath + "Languages\ChineseSimplified.isl")
zh.OptionsGroup=选项（以后可在设置中修改）：
zh.TaskStartup=登录 Windows 时自动启动 ClipNest
zh.TaskLinkTitles=获取复制的链接的网页标题（会访问所复制的网址）
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "{cm:TaskStartup}"; GroupDescription: "{cm:OptionsGroup}"
Name: "linktitles"; Description: "{cm:TaskLinkTitles}"; GroupDescription: "{cm:OptionsGroup}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{autoprograms}\ClipNest"; Filename: "{app}\ClipNest.exe"
Name: "{autodesktop}\ClipNest"; Filename: "{app}\ClipNest.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ClipNest.exe"; Description: "{cm:LaunchProgram,ClipNest}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im ClipNest.exe"; Flags: runhidden; RunOnceId: "StopClipNest"

[Registry]
; "Launch at startup" is written by the app itself; remove it together with the app.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "ClipNest"; Flags: uninsdeletevalue dontcreatekey

[Code]
// On a fresh install, store the choices above as the app's initial settings. An existing settings.json (upgrade or
// reinstall) is left alone so the user's own settings win.
function JsonBool(Value: Boolean): String;
begin
  if Value then Result := 'true' else Result := 'false';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Dir, Path: String;
begin
  if CurStep <> ssPostInstall then Exit;
  Dir := ExpandConstant('{localappdata}\ClipNest');
  Path := Dir + '\settings.json';
  if FileExists(Path) then Exit;
  ForceDirectories(Dir);
  SaveStringToFile(Path, '{ "LaunchAtStartup": ' + JsonBool(WizardIsTaskSelected('startup')) +
    ', "FetchLinkTitles": ' + JsonBool(WizardIsTaskSelected('linktitles')) + ' }', False);
end;
