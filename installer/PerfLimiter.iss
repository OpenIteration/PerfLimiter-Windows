; Installs for one person, without administrator rights. Built by check.ps1 -Package with Inno Setup 6.
#ifndef Version
  #error Run check.ps1 -Package
#endif
[Setup]
AppId={{8C0F0B5B-6B1C-4E0B-9C1E-3B7E2F1D5A64}
AppName=PerfLimiter
AppVersion={#Version}
AppVerName=PerfLimiter {#Version}
AppPublisher=OpenIteration
AppPublisherURL=https://github.com/OpenIteration/PerfLimiter-Windows
AppSupportURL=https://github.com/OpenIteration/PerfLimiter-Windows/issues
DefaultDirName={localappdata}\Programs\PerfLimiter
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.18362
LicenseFile=..\LICENSE
SetupIconFile=..\PerfLimiter.ico
UninstallDisplayIcon={app}\PerfLimiter.exe
UninstallDisplayName=PerfLimiter
OutputDir=..\out\dist
OutputBaseFilename=PerfLimiter-Windows-{#Version}-x64-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=no

[Files]
Source: "..\out\PerfLimiter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\PerfLimiter"; Filename: "{app}\PerfLimiter.exe"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "PerfLimiter"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\PerfLimiter.exe"; Description: "Open PerfLimiter"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{app}\PerfLimiter.exe"; Parameters: "--quit"; RunOnceId: "PutEverythingBack"; Flags: runhidden waituntilterminated

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\PerfLimiter"

[Code]
// A running copy first puts the Windows settings back, then ends. If that fails, the record of the earlier
// values is still needed, so nothing is removed unless the person says so. This step comes after the person has
// confirmed the uninstall and before anything is removed; Abort ends it there.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Code: Integer;
begin
  if CurUninstallStep <> usUninstall then exit;
  if FileExists(ExpandConstant('{app}\PerfLimiter.exe')) then
    if not Exec(ExpandConstant('{app}\PerfLimiter.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
      if SuppressibleMsgBox('PerfLimiter could not put every Windows setting back, or is still running.' + #13#10#13#10 + 'Remove it anyway? The record of the earlier settings is deleted with it. Choose No to keep it, then open PerfLimiter and choose Release everything.', mbError, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then Abort;
end;

function InitializeSetup(): Boolean;
var Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 528040);
  if not Result then SuppressibleMsgBox('PerfLimiter needs .NET Framework 4.8. It is part of current Windows 10 and 11: install the pending Windows updates first.', mbError, MB_OK, IDOK);
end;

// A running copy first puts the Windows settings back, then ends. 3: no copy is running, but a power setting could not
// be put back. Its record and the entry for the next sign-in stay, so the new version can go on with it.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if FileExists(ExpandConstant('{app}\PerfLimiter.exe')) then
    if not Exec(ExpandConstant('{app}\PerfLimiter.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) or ((Code <> 0) and (Code <> 3)) then
      Result := 'PerfLimiter is still running. Quit it from the icon next to the clock and try again.'
    else if Code = 3 then
      SuppressibleMsgBox('A Windows power setting could not be put back yet. The earlier value stays on record, and PerfLimiter tries again when it starts and at your next sign-in. The update continues.', mbInformation, MB_OK, IDOK);
end;
