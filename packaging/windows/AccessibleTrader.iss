; Accessible Trader, the Windows installer. Built by packaging/windows/package.ps1 with Inno Setup 6
; (preinstalled on GitHub's Windows runners), from the same staged folder the portable zip is made
; from:
;
;     Accessible Trader.exe   the launcher (AccessibleTrader.Launcher)
;     README.txt
;     app\                    the published desktop app
;
; Per-user: it installs to %LocalAppData%\Programs\Accessible Trader and never asks for admin.
; The app is framework-dependent (SelfContained=false in the BlazorClient csproj): it needs
; Microsoft's .NET 10 Desktop Runtime, which installs machine-wide and needs admin, so this setup
; does not carry it. It checks for it and offers the download page instead ([Code] below).
; The app writes nothing into its install folder (settings, workspaces and logs are under
; %LocalAppData%\AccessibleTrader), so installing, upgrading and uninstalling leave them alone.
;
; Passed in by package.ps1:
;   AppVersion      the full version, e.g. 2.13.1 or 2.13.1-rc1
;   NumericVersion  the same without a pre-release suffix (Windows' file version is numbers only)
;   SourceDir       the staged folder above
;   OutputBaseName  AccessibleTrader-<version>-Windows-Setup
;   SetupIcon       optional, the app's .ico
;   MinRuntime      the Desktop Runtime the app's runtimeconfig.json asks for, e.g. 10.0.15
;   SetupMarker     update-package.json saying windows-setup, installed in place of the zip's

#ifndef AppVersion
  #error Pass /DAppVersion=<version>
#endif
#ifndef MinRuntime
  #error Pass /DMinRuntime=<10.0.patch from the app's runtimeconfig.json>
#endif
#ifndef NumericVersion
  #define NumericVersion AppVersion
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<staged folder>
#endif
#ifndef SetupMarker
  #error Pass /DSetupMarker=<update-package.json for the installer>
#endif
#ifndef OutputBaseName
  #define OutputBaseName "AccessibleTrader-" + AppVersion + "-Windows-Setup"
#endif

#define AppExe "app\AccessibleTrader.BlazorClient.exe"

[Setup]
; Never change AppId: it is how a newer setup finds the older install to replace.
AppId={{F054B804-E08E-4B45-8974-8BB9F73F101E}
AppName=Accessible Trader
AppVersion={#AppVersion}
AppVerName=Accessible Trader {#AppVersion}
AppPublisher=Cody Hurst
AppPublisherURL=https://accessibletrader.com
AppSupportURL=https://github.com/churst90/accessible-trade-terminal/issues
AppUpdatesURL=https://accessibletrader.com/download.php
VersionInfoVersion={#NumericVersion}
VersionInfoProductName=Accessible Trader
VersionInfoDescription=Accessible Trader setup
PrivilegesRequired=lowest
DefaultDirName={autopf}\Accessible Trader
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 1809, the app's own minimum (TargetPlatformMinVersion in the BlazorClient csproj).
MinVersion=10.0.17763
OutputBaseFilename={#OutputBaseName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=Accessible Trader
UninstallDisplayIcon={app}\{#AppExe}
SetupLogging=yes
; A running copy is closed (with the user's say) before its files are replaced.
CloseApplications=yes
#ifdef SetupIcon
SetupIconFile={#SetupIcon}
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; An upgrade starts from an empty app folder, so no file of the older version is left beside the
; new one. A leftover plugin DLL would be refused by the plugin trust check at every start.
Type: filesandordirs; Name: "{app}\app"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "\app\update-package.json"; Flags: ignoreversion recursesubdirs createallsubdirs
; The updater's marker: an installed copy updates by running the next setup (docs/UPDATER_DESIGN.md).
Source: "{#SetupMarker}"; DestDir: "{app}\app"; DestName: "update-package.json"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Accessible Trader"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}\app"
Name: "{autodesktop}\Accessible Trader"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}\app"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; WorkingDir: "{app}\app"; Description: "{cm:LaunchProgram,Accessible Trader}"; Flags: nowait postinstall skipifsilent
; The in-app updater runs this setup with /VERYSILENT /RELAUNCH after the app has closed, and the
; app opens again once the files are in. A silent install without /RELAUNCH opens nothing.
Filename: "{app}\{#AppExe}"; WorkingDir: "{app}\app"; Flags: nowait runasoriginaluser; Check: WizardSilent and RelaunchAsked

[UninstallDelete]
; Files the app made in its own folder after install (none expected; the Strategies folder is
; created empty at start-up). Your settings under %LocalAppData%\AccessibleTrader stay.
Type: filesandordirs; Name: "{app}\app"

[Code]
// The patch number of a "10.0.<patch>" folder name, or -1 for anything else (a preview, say).
function RuntimePatch(Name: String): Integer;
begin
  Result := -1;
  if Copy(Name, 1, 5) = '10.0.' then
    Result := StrToIntDef(Copy(Name, 6, Length(Name) - 5), -1);
end;

// The runtime's own installer puts each version in a folder of this name. The app asks for
// {#MinRuntime} or a later 10.0 patch (its runtimeconfig.json), so an older one counts as missing.
// A false "missing" only costs a message; the app's exe would say the same when started.
function DesktopRuntimeInstalled(): Boolean;
var
  F: TFindRec;
  Need: Integer;
begin
  Result := False;
  Need := RuntimePatch('{#MinRuntime}');
  if FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.0.*'), F) then
    try
      repeat
        if RuntimePatch(F.Name) >= Need then
          Result := True;
      until Result or not FindNext(F);
    finally
      FindClose(F);
    end;
end;

// The in-app updater passes /RELAUNCH (docs/UPDATER_DESIGN.md section 5).
function RelaunchAsked(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/RELAUNCH') = 0 then
      Result := True;
end;

function InitializeSetup(): Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  // Silent installs (/SUPPRESSMSGBOXES) take No: nothing opens on its own.
  if not DesktopRuntimeInstalled() then
    if SuppressibleMsgBox(
         'Accessible Trader needs Microsoft''s .NET Desktop Runtime {#MinRuntime} or later for Windows '
         + 'x64. This computer does not have it, or has an older version.' + #13#10#13#10
         + 'Setup will go on and install Accessible Trader, but it will not start until the runtime is '
         + 'installed.' + #13#10#13#10
         + 'Open Microsoft''s download page now? On it, choose .NET Desktop Runtime 10, Windows, x64.',
         mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL,
        ewNoWait, ErrorCode);
end;
