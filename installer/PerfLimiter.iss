; PerfLimiter-Setup.exe: one file for 64-bit Intel, AMD and ARM64 Windows. Offline, for one person, without administrator rights.
; Built by check.ps1 -Package with Inno Setup 6.4 or later; dark mode and the pictures need 6.6, the app's own background 6.7.
; (GitHub's windows-2022 and windows-2025 images had 6.7.1 in December 2026, an older Windows 11 ARM64 image 6.6.1.)
;
; How it can end:  0 installed    1 this Windows can't run PerfLimiter, nothing changed    2 cancelled before the installation
;                  5 cancelled, a file could not be copied, or the new version failed its check: the earlier version is back
;                  7 could not begin (still running, folder, space, a newer version is there): nothing changed.   3, 4, 8: see Inno Setup's own list.
#ifndef Version
  #error Run check.ps1 -Package
#endif
#if Ver < EncodeVer(6, 4, 0)
  #error Inno Setup 6.4 or later is needed
#endif
; The checks build faulty installers with these, to see that the earlier version comes back.
#ifndef X64
  #define X64 AddBackslash(SourcePath) + "..\out\x64\PerfLimiter.exe"
#endif
#ifndef Arm64
  #define Arm64 AddBackslash(SourcePath) + "..\out\arm64\PerfLimiter.exe"
#endif
#ifndef Sha256X64
  #define Sha256X64 GetSHA256OfFile(X64)
#endif
#ifndef Sha256Arm64
  #define Sha256Arm64 GetSHA256OfFile(Arm64)
#endif
#ifndef Output
  #define Output "PerfLimiter-Setup"
#endif
#define Numbers Pos("-", Version) > 0 ? Copy(Version, 1, Pos("-", Version) - 1) : Version

[Setup]
AppId={{8C0F0B5B-6B1C-4E0B-9C1E-3B7E2F1D5A64}
AppName=PerfLimiter
AppVersion={#Version}
AppVerName=PerfLimiter {#Version}
AppPublisher=OpenIteration
AppPublisherURL=https://github.com/OpenIteration/PerfLimiter-Windows
AppSupportURL=https://github.com/OpenIteration/PerfLimiter-Windows/issues
VersionInfoVersion={#Numbers}
VersionInfoDescription=PerfLimiter Setup
DefaultDirName={localappdata}\Programs\PerfLimiter
DisableWelcomePage=no
DisableProgramGroupPage=yes
; Always in the person's own programs folder, or where it already is. /DIR= names another one.
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible or arm64
ArchitecturesInstallIn64BitMode=x64compatible or arm64
MinVersion=10.0.18362
; What is ticked at the start is what is true now, not what was chosen the last time: see [Tasks].
UsePreviousTasks=no
SetupIconFile=..\PerfLimiter.ico
UninstallDisplayIcon={app}\PerfLimiter.exe
UninstallDisplayName=PerfLimiter
OutputDir=..\out\dist
OutputBaseFilename={#Output}
Compression=lzma2
SolidCompression=yes
CloseApplications=no
SetupMutex=PerfLimiter.Setup.v1
SetupLogging=yes
#if Ver >= EncodeVer(6, 6, 0)
WizardStyle=modern dynamic
WizardImageFile=images\side-202.png,images\side-269.png,images\side-336.png,images\side-403.png,images\side-430.png
WizardImageFileDynamicDark=images\side-dark-202.png,images\side-dark-269.png,images\side-dark-336.png,images\side-dark-403.png,images\side-dark-430.png
WizardSmallImageFile=images\small-58.png,images\small-77.png,images\small-97.png,images\small-116.png,images\small-124.png
WizardSmallImageFileDynamicDark=images\small-58.png,images\small-77.png,images\small-97.png,images\small-116.png,images\small-124.png
#else
WizardStyle=modern
#endif
#if Ver >= EncodeVer(6, 7, 0)
; The background of the app's own window, light and dark.
WizardBackColor=#f3f3f3
WizardBackColorDynamicDark=#202020
WizardSmallImageBackColor=none
WizardSmallImageBackColorDynamicDark=none
#endif

[Messages]
WindowsVersionNotSupported=PerfLimiter needs 64-bit Windows 11, or 64-bit Windows 10 version 1903 or later. Nothing was changed on this PC.
WelcomeLabel1=PerfLimiter
WelcomeLabel2=See what your PC is doing, limit one app or the whole processor, and put everything back with one click.%n%nThis installs [name/ver] for you only. It needs no administrator rights and no internet connection.%n%nIf PerfLimiter is open, it puts every Windows setting back and closes.
SelectTasksLabel2=Both can be changed later. Neither is needed.
FinishedHeadingLabel=PerfLimiter is ready
FinishedLabel=PerfLimiter lives next to the clock. You also find it in the Start menu.%n%nYou can remove it in the Windows settings, under Apps. It puts every setting back first.

[Tasks]
; Each stands here twice: ticked if it is already so on this PC, empty if not. A choice made earlier is kept that way.
Name: "startup"; Description: "&Start PerfLimiter with Windows, as an icon next to the clock"; Check: StartsWithWindows
Name: "startup"; Description: "&Start PerfLimiter with Windows, as an icon next to the clock"; Flags: unchecked; Check: not StartsWithWindows
Name: "desktopicon"; Description: "Put a shortcut on the &desktop"; Check: OnDesktop
Name: "desktopicon"; Description: "Put a shortcut on the &desktop"; Flags: unchecked; Check: not OnDesktop

[Files]
; Taken away again at the end. If it is still there at the next start, that installation was cut off.
Source: "unfinished.txt"; DestDir: "{app}"; DestName: "setup-unfinished.txt"; Flags: ignoreversion overwritereadonly
Source: "{#X64}"; DestDir: "{app}"; DestName: "PerfLimiter.exe"; Flags: ignoreversion overwritereadonly; Check: not UseArm64
Source: "{#Arm64}"; DestDir: "{app}"; DestName: "PerfLimiter.exe"; Flags: ignoreversion overwritereadonly; Check: UseArm64
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion overwritereadonly

[Icons]
; CheckedProgram is where the new version has to prove itself: after the files and before anything else is changed.
; It ends the installation if it doesn't. Inno Setup lets that happen from here, but not from AfterInstall.
Name: "{userprograms}\PerfLimiter"; Filename: "{code:CheckedProgram}"
Name: "{userdesktop}\PerfLimiter"; Filename: "{app}\PerfLimiter.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "PerfLimiter"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\PerfLimiter.exe"; Description: "Open PerfLimiter"; Flags: postinstall nowait skipifsilent
Filename: "{log}"; Description: "Show the log of this installation"; Flags: postinstall shellexec nowait skipifsilent unchecked

[UninstallRun]
Filename: "{app}\PerfLimiter.exe"; Parameters: "--quit"; RunOnceId: "PutEverythingBack"; Flags: runhidden waituntilterminated skipifdoesntexist

[UninstallDelete]
Type: files; Name: "{app}\PerfLimiter.exe.previous"
Type: files; Name: "{app}\setup-unfinished.txt"
Type: filesandordirs; Name: "{localappdata}\PerfLimiter"
; What an installation that was cut off left behind
Type: files; Name: "{app}\is-*.tmp"
; The folder may be there from an installation that was cut off. Then it is not on the list of things to remove.
Type: dirifempty; Name: "{app}"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ApprovedKey = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8C0F0B5B-6B1C-4E0B-9C1E-3B7E2F1D5A64}_is1';
  WindowsKey = 'SOFTWARE\Microsoft\Windows NT\CurrentVersion';
  Megabyte = 1048576;
  NeededMegabytes = 50;

var
  NetRelease: Cardinal;
  HadStart, HadDesktop: Boolean;     // what was so before this installation
  StartCommand: String;
  Folder: String;                    // where this installation works, without a backslash at the end
  Kept, Checked: Boolean;            // the earlier program is kept beside the new one; the new one has passed
  LeftInOrder: Boolean;              // the earlier program was asked to end every running copy, and none is left
  CheckPage: TWizardPage;
  Summary: TNewStaticText;
  Names, Values: array[0..7] of TNewStaticText;

// ---- What is on this PC

function UseArm64: Boolean;
begin
  Result := IsArm64 and (NetRelease >= 533320);     // only .NET Framework 4.8.1 runs ARM64 programs
end;

function StartsWithWindows: Boolean;
begin
  Result := HadStart;
end;

function OnDesktop: Boolean;
begin
  Result := HadDesktop;
end;

// The entry that the app itself writes, unless it is switched off in Task Manager or in the Windows settings.
procedure ReadChoices;
var
  State: AnsiString;
begin
  StartCommand := '';
  HadStart := RegQueryStringValue(HKCU, RunKey, 'PerfLimiter', StartCommand) and (StartCommand <> '');
  if HadStart and RegQueryBinaryValue(HKCU, ApprovedKey, 'PerfLimiter', State) then
    if Length(State) > 0 then
      if (Ord(State[1]) and 1) = 1 then HadStart := False;
  HadDesktop := FileExists(ExpandConstant('{userdesktop}\PerfLimiter.lnk'));
end;

function InitializeSetup: Boolean;
begin
  Result := False;
  if not RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', NetRelease) then NetRelease := 0;
  if NetRelease < 528040 then
    SuppressibleMsgBox('PerfLimiter needs .NET Framework 4.8. It is part of current Windows 10 and 11: install the pending Windows updates first. Nothing was changed on this PC.', mbError, MB_OK, IDOK)
  else if IsArm64 and not UseArm64 and not IsX64Compatible then
    SuppressibleMsgBox('On a PC with an ARM processor, PerfLimiter needs Windows 11 or .NET Framework 4.8.1. Nothing was changed on this PC.', mbError, MB_OK, IDOK)
  else begin
    ReadChoices;
    Result := True;
  end;
end;

// The folder itself, or the nearest one above it that exists. Empty if there is none, as on a drive that is not there.
function NearestFolder(const Dir: String): String;
var
  Above: String;
begin
  Result := RemoveBackslashUnlessRoot(Dir);
  while (Result <> '') and not DirExists(Result) do begin
    Above := ExtractFileDir(Result);
    if Above = Result then Above := '';
    Result := Above;
  end;
end;

function FreeMegabytes(const Dir: String; var Free: Int64): Boolean;
var
  Near: String;
  Total: Int64;
begin
  Near := NearestFolder(Dir);
  Result := False;
  if Near <> '' then Result := GetSpaceOnDisk64(Near, Free, Total);
  if Result then Free := Free div Megabyte;
end;

function CanWrite(const Dir: String): Boolean;
var
  Near, Probe: String;
begin
  Result := False;
  Near := NearestFolder(Dir);
  if Near = '' then exit;
  Probe := GenerateUniqueName(Near, '.tmp');
  Result := CreateDir(Probe);
  if Result then RemoveDir(Probe);
end;

function WasCutOff(const Dir: String): Boolean;
begin
  Result := FileExists(Dir + '\setup-unfinished.txt') or (FileExists(Dir + '\PerfLimiter.exe.previous') and not FileExists(Dir + '\PerfLimiter.exe'));
end;

// Where Windows has PerfLimiter on its list of installed apps. Empty if it isn't there.
function ListedFolder: String;
begin
  Result := '';
  if not RegQueryStringValue(HKCU, UninstallKey, 'InstallLocation', Result) then Result := '';
  Result := RemoveBackslashUnlessRoot(Result);
end;

function WindowsText: String;
var
  V: TWindowsVersion;
  S: String;
  Revision: Cardinal;
begin
  GetWindowsVersionEx(V);
  Result := 'Windows 10';
  if V.Build >= 22000 then Result := 'Windows 11';      // Windows 11 still calls itself Windows 10 in the registry
  if (V.ProductType <> VER_NT_WORKSTATION) and RegQueryStringValue(HKLM, WindowsKey, 'ProductName', S) then Result := S;
  if RegQueryStringValue(HKLM, WindowsKey, 'DisplayVersion', S) or RegQueryStringValue(HKLM, WindowsKey, 'ReleaseId', S) then Result := Result + ', version ' + S;
  Result := Result + ', build ' + IntToStr(V.Build);
  if RegQueryDWordValue(HKLM, WindowsKey, 'UBR', Revision) then Result := Result + '.' + IntToStr(Revision);
end;

function ProcessorText: String;
begin
  Result := '';
  if not RegQueryStringValue(HKLM, 'HARDWARE\DESCRIPTION\System\CentralProcessor\0', 'ProcessorNameString', Result) then Result := '';
  Result := Trim(Result);
  if Result = '' then Result := 'Windows gives no name';
end;

function ArchitectureText: String;
begin
  if IsArm64 then Result := '64-bit ARM (ARM64)' else Result := '64-bit Intel or AMD (x64)';
end;

function ChosenText: String;
begin
  if UseArm64 then Result := 'ARM64'
  else if IsArm64 then Result := 'x64, translated by Windows (ARM64 needs .NET 4.8.1)'
  else Result := 'x64';
end;

function NetText: String;
begin
  if NetRelease >= 533320 then Result := '4.8.1' else Result := '4.8';
  Result := Result + ' (' + IntToStr(NetRelease) + '), as needed';
end;

function SpaceText: String;
var
  Free: Int64;
begin
  if not FreeMegabytes(WizardDirValue, Free) then Result := 'Windows gives no number'
  else if Free < NeededMegabytes then Result := IntToStr(Free) + ' MB. ' + IntToStr(NeededMegabytes) + ' MB are needed'
  else if Free < 10240 then Result := IntToStr(Free) + ' MB, enough'
  else Result := IntToStr(Free div 1024) + ' GB, enough';
end;

function RestartText: String;
begin
  Result := 'None';
  if RegKeyExists(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending')
    or RegKeyExists(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') then
    Result := 'Windows waits for one. You can install all the same';
end;

// Three numbers, then the number of the preview. A version without one comes after all its previews.
function ReadVersion(const S: String; var Value: Int64): Boolean;
var
  Dash: Integer;
begin
  Dash := Pos('-preview.', S);
  if Dash > 0 then Result := StrToVersion(Copy(S, 1, Dash - 1) + '.' + Copy(S, Dash + 9, Length(S)), Value)
  else Result := StrToVersion(S + '.65535', Value);
end;

// False too if one of them can't be read as a version.
function IsNewer(const This, Other: String): Boolean;
var
  A, B: Int64;
begin
  Result := False;
  if ReadVersion(This, A) and ReadVersion(Other, B) then Result := ComparePackedVersion(A, B) > 0;
end;

// The version on Windows' list of installed apps. Empty if there is none.
function ListedVersion: String;
begin
  if not RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', Result) then Result := '';
end;

function EarlierText: String;
var
  Dir, Number: String;
begin
  Dir := ListedFolder;
  if Dir = '' then Dir := RemoveBackslashUnlessRoot(WizardDirValue);
  Number := ListedVersion;
  if IsNewer(Number, '{#Version}') then Result := Number + '. It is newer than this installer. Going on puts the older {#Version} in its place'
  else if WasCutOff(Dir) then Result := 'An installation that did not finish. It is repaired'
  else if Number = '' then Result := 'None'
  else if NearestFolder(Dir) = '' then Result := Number + ', on a drive that is not there'
  else if not FileExists(Dir + '\PerfLimiter.exe') then Result := Number + ', but its program file is gone. It is repaired'
  else if Number = '{#Version}' then Result := Number + '. It is installed again over it'
  else if IsNewer('{#Version}', Number) then Result := Number + '. It is updated, your settings stay'
  else Result := Number + '. It is replaced by {#Version}, your settings stay';
end;

// ---- The page that shows it

procedure AddRow(const Row: Integer; const Name: String);
begin
  Names[Row] := TNewStaticText.Create(CheckPage);
  Names[Row].Parent := CheckPage.Surface;
  Names[Row].Caption := Name;
  Names[Row].Font.Style := [fsBold];
  Values[Row] := TNewStaticText.Create(CheckPage);
  Values[Row].Parent := CheckPage.Surface;
  Values[Row].ShowAccelChar := False;       // a name may contain an ampersand
  Values[Row].AutoSize := False;
  Values[Row].WordWrap := True;
  Values[Row].Left := ScaleX(140);
  Values[Row].Width := CheckPage.SurfaceWidth - ScaleX(140);
end;

// One below the other; a long name takes two lines.
procedure Arrange;
var
  Row, Y: Integer;
begin
  Summary.AdjustHeight;
  Y := Summary.Top + Summary.Height + ScaleY(12);
  for Row := 0 to 7 do begin
    Values[Row].AdjustHeight;
    Names[Row].Top := Y;
    Values[Row].Top := Y;
    Y := Y + Values[Row].Height + ScaleY(8);
  end;
end;

procedure InitializeWizard;
begin
  CheckPage := CreateCustomPage(wpWelcome, 'This PC', 'Setup only looked. Nothing has been changed yet.');
  Summary := TNewStaticText.Create(CheckPage);
  Summary.Parent := CheckPage.Surface;
  Summary.AutoSize := False;
  Summary.WordWrap := True;
  Summary.Width := CheckPage.SurfaceWidth;
  AddRow(0, 'Windows');
  AddRow(1, 'Processor');
  AddRow(2, 'Kind of Windows');
  AddRow(3, 'Installs');
  AddRow(4, '.NET Framework');
  AddRow(5, 'Free space');
  AddRow(6, 'Restart');
  AddRow(7, 'Already installed');
  // There is no page for the folder, so this is the only way out when that drive never comes back.
  if not WizardSilent and (ListedFolder <> '') and (NearestFolder(ListedFolder) = '') and (CompareText(RemoveBackslashUnlessRoot(WizardDirValue), ListedFolder) = 0) then
    if MsgBox('PerfLimiter was installed in ' + ListedFolder + ', but that drive is not there. Install it in your own programs folder instead? Choose No if you can connect the drive again.', mbConfirmation, MB_YESNO) = IDYES then
      WizardForm.DirEdit.Text := ExpandConstant('{localappdata}\Programs\PerfLimiter');
end;

procedure Fill(const Row: Integer; const What, Value: String);
begin
  Values[Row].Caption := Value;
  Log('This PC: ' + What + ': ' + Value);
end;

// Also on a silent installation: Inno Setup goes through the pages without showing them, and so the log has it.
procedure CurPageChanged(CurPageID: Integer);
var
  Free: Int64;
begin
  if CurPageID <> CheckPage.ID then exit;
  Fill(0, 'Windows', WindowsText);
  Fill(1, 'processor', ProcessorText);
  Fill(2, 'architecture', ArchitectureText);
  Fill(3, 'build', ChosenText);
  Fill(4, '.NET Framework', NetText);
  Fill(5, 'free space', SpaceText);
  Fill(6, 'pending restart', RestartText);
  Fill(7, 'earlier version', EarlierText);
  if NearestFolder(WizardDirValue) = '' then
    Summary.Caption := 'The drive of the folder ' + WizardDirValue + ' is not there. Connect it, then start this installer again.'
  else if not FreeMegabytes(WizardDirValue, Free) or (Free >= NeededMegabytes) then
    Summary.Caption := 'PerfLimiter can be installed. Everything it needs is already part of this Windows.'
  else if ListedFolder = '' then
    Summary.Caption := 'There is not enough free space on this drive. Free some, then start this installer again.'
  else
    Summary.Caption := 'There is not enough free space on this drive. Free some, then start this installer again. The installed version stays as it is.';
  Arrange;
end;

function FolderProblem(const Dir: String): String;
var
  Listed: String;
  Free: Int64;
begin
  Result := '';
  Listed := ListedFolder;
  // Two copies with one entry in the list of installed apps: one of them could never be removed.
  if (Listed <> '') and (CompareText(Listed, Dir) <> 0) and FileExists(Listed + '\PerfLimiter.exe') then
    Result := 'PerfLimiter is already installed in ' + Listed + '. Install it there, or uninstall it first.'
  else if NearestFolder(Dir) = '' then
    Result := 'The drive of the folder ' + Dir + ' is not there. Connect it and start this installer again, or start it with /DIR="another folder". Nothing was changed.'
  else if not CanWrite(Dir) and (CompareText(Listed, Dir) = 0) then
    Result := 'You can''t write to the folder ' + Dir + ', where PerfLimiter is installed. Nothing was changed.'
  else if not CanWrite(Dir) then
    Result := 'You can''t write to the folder ' + Dir + '. PerfLimiter never asks for administrator rights.'
  else if FreeMegabytes(Dir, Free) and (Free < NeededMegabytes) then
    Result := 'There is not enough free space in ' + Dir + ': ' + IntToStr(Free) + ' MB. PerfLimiter needs ' + IntToStr(NeededMegabytes) + ' MB.';
end;

// ---- Keep the earlier program, and put it back

function LogHint: String;
begin
  Result := #13#10#13#10 + 'The log of this installation: ' + ExpandConstant('{log}');
end;

// Moved, not copied: that needs no free space, and a full disk may be why it is needed. If it is cut off between the two
// steps, the program is missing and the good one lies beside its place: WasCutOff knows that.
function MoveBack(const Dir: String): Boolean;
var
  Attempt: Integer;
begin
  Result := False;
  for Attempt := 1 to 10 do begin
    if not FileExists(Dir + '\PerfLimiter.exe') or DeleteFile(Dir + '\PerfLimiter.exe') then
      Result := RenameFile(Dir + '\PerfLimiter.exe.previous', Dir + '\PerfLimiter.exe');
    if Result then break;
    Sleep(500);      // a program that has just ended, or a scanner, may still hold the file
  end;
end;

// The same patience for a program that is only to go away.
function RemoveProgram(const Dir: String): Boolean;
var
  Attempt: Integer;
begin
  Result := False;
  for Attempt := 1 to 10 do begin
    DeleteFile(Dir + '\PerfLimiter.exe');
    Result := not FileExists(Dir + '\PerfLimiter.exe');
    if Result then break;
    Sleep(500);
  end;
end;

function PutBack: Boolean;
var
  Shortcut: String;
begin
  Result := MoveBack(Folder);
  if not Result then begin
    Log('The earlier program could not be put back. It is kept as ' + Folder + '\PerfLimiter.exe.previous');
    // The mark stays with it, so that the next installation knows which of the two is the good one.
    SaveStringToFile(Folder + '\setup-unfinished.txt', 'PerfLimiter.exe.previous is the version that worked. Start PerfLimiter-Setup.exe again: it repairs this.' + #13#10, False);
    exit;
  end;
  Kept := False;
  DeleteFile(Folder + '\setup-unfinished.txt');
  Log('The earlier program is back in its place.');
  // Inno Setup takes away what it wrote before the end, also where there was something before.
  Shortcut := ExpandConstant('{userprograms}\PerfLimiter.lnk');
  try
    if not FileExists(Shortcut) then CreateShellLink(Shortcut, '', Folder + '\PerfLimiter.exe', '', Folder, '', 0, SW_SHOWNORMAL);
    Shortcut := ExpandConstant('{userdesktop}\PerfLimiter.lnk');
    if HadDesktop and not FileExists(Shortcut) then CreateShellLink(Shortcut, '', Folder + '\PerfLimiter.exe', '', Folder, '', 0, SW_SHOWNORMAL);
  except
    Log('A shortcut could not be put back: ' + GetExceptionMessage);
  end;
  if HadStart and not RegValueExists(HKCU, RunKey, 'PerfLimiter') then RegWriteStringValue(HKCU, RunKey, 'PerfLimiter', StartCommand);
end;

procedure SayNotPutBack;
begin
  SuppressibleMsgBox('A Windows power setting could not be put back yet. The earlier value stays on record, and PerfLimiter tries again when it starts and at your next sign-in. The installation continues.', mbInformation, MB_OK, IDOK);
end;

// Windows lets nobody write to the file of a running program. (It lets everybody rename it, so that would show nothing.)
function InUse(const FileName: String): Boolean;
var
  Found: TFindRec;
  Stream: TFileStream;
  Attempt: Integer;
begin
  Result := False;
  if not FindFirst(FileName, Found) then exit;
  FindClose(Found);
  if (Found.Attributes and 1) <> 0 then exit;      // read-only: it can't be opened for writing either way, so this shows nothing
  for Attempt := 1 to 10 do begin
    try
      Stream := TFileStream.Create(FileName, $42);      // read and write, others may do both; nothing is written
      Stream.Free;
      Result := False;
    except
      Result := True;
    end;
    if not Result then break;
    Sleep(300);      // a scanner may hold it for a moment
  end;
end;

// A running copy first puts the Windows settings back, then ends. 1: it goes on running. 3: no copy is running, but a power
// setting could not be put back. Its record and the entry for the next sign-in stay, so the new version can go on with it.
// Anything else, or no start at all: a program up to 0.3.0 that may not talk to the running copy, as when that one runs as
// administrator. Its file is in use then. If it is not, the program is damaged: that is what a repair is for.
function EndRunning: String;
var
  Code: Integer;
  Started: Boolean;
begin
  Result := '';
  if not FileExists(Folder + '\PerfLimiter.exe') then exit;
  Started := Exec(Folder + '\PerfLimiter.exe', '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  LeftInOrder := Started and ((Code = 0) or (Code = 3));
  if LeftInOrder then begin
    if Code = 3 then SayNotPutBack;
  end
  else if (Started and (Code = 1)) or InUse(Folder + '\PerfLimiter.exe') then
    Result := 'PerfLimiter is still running. Quit it from the icon next to the clock and try again.'
  else if not Started then
    Log('The installed program does not start: ' + SysErrorMessage(Code) + ' It is replaced.')
  else
    Log('The installed program ended with ' + IntToStr(Code) + ' instead of leaving in order. It is replaced.');
end;

// A portable copy may be running where nothing was installed yet. It would answer when the new program is opened.
procedure EndPortable;
var
  Code: Integer;
begin
  if LeftInOrder then exit;
  if not Exec(Folder + '\PerfLimiter.exe', '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Log('Other copies could not be asked to end: ' + SysErrorMessage(Code))
  else if Code = 1 then
    SuppressibleMsgBox('Another copy of PerfLimiter is still running. Quit it from the icon next to the clock, then open PerfLimiter.', mbInformation, MB_OK, IDOK)
  else if Code = 3 then
    SayNotPutBack
  else
    Log('Other copies were asked to end: ' + IntToStr(Code));
end;

// A log of 0 bytes and the uninstaller beside it are from an installation that was cut off. Inno Setup starts new ones and
// would never remove these. The log of a finished installation is never empty.
procedure RemoveEmptyLogs;
var
  Found: TFindRec;
  Name: String;
begin
  if not FindFirst(Folder + '\unins???.dat', Found) then exit;
  try
    repeat
      Name := Folder + '\' + Copy(Found.Name, 1, Length(Found.Name) - 4);
      if (Found.SizeHigh = 0) and (Found.SizeLow = 0) then
        if DeleteFile(Name + '.dat') then DeleteFile(Name + '.exe');
    until not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

// An old download is easy to start by mistake. A silent installation answers No.
function RefusesOlder: Boolean;
var
  Number: String;
begin
  Number := ListedVersion;
  Result := False;
  if IsNewer(Number, '{#Version}') then
    Result := SuppressibleMsgBox('PerfLimiter ' + Number + ' is installed and is newer than {#Version}. Replace it with the older version?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Folder := RemoveBackslashUnlessRoot(ExpandConstant('{app}'));
  Result := FolderProblem(Folder);
  if (Result = '') and RefusesOlder then Result := 'A newer version is installed. Nothing was changed.';
  if Result = '' then Result := EndRunning;
  if Result = '' then begin
    // Cut off in the middle: the program that lies there was never checked. The one beside it is the last that worked.
    if WasCutOff(Folder) then begin
      Log('An earlier installation did not finish. This one repairs it.');
      if FileExists(Folder + '\PerfLimiter.exe.previous') then begin
        if not MoveBack(Folder) then Result := 'An earlier installation did not finish, and its files are in use. Close PerfLimiter or restart Windows, then try again.';
      end
      else if (ListedVersion = '') or (CompareText(ListedFolder, Folder) <> 0) then begin
        // It was the first installation in this folder, so there is no version that worked: nothing to keep and to come back to.
        if RemoveProgram(Folder) then DeleteFile(Folder + '\LICENSE.txt')
        else Result := 'An earlier installation did not finish, and its files are in use. Close PerfLimiter or restart Windows, then try again.';
      end;
      // From here on the program in its place is the one to keep, until the new one is copied and the mark comes back with it.
      if Result = '' then DeleteFile(Folder + '\setup-unfinished.txt');
    end;
  end;
  if (Result = '') and FileExists(Folder + '\PerfLimiter.exe') then begin
    Kept := CopyFile(Folder + '\PerfLimiter.exe', Folder + '\PerfLimiter.exe.previous', False);
    if not Kept then begin
      DeleteFile(Folder + '\PerfLimiter.exe.previous');
      Result := 'The installed version could not be kept in case something goes wrong, so nothing was replaced. Try again in a moment.';
    end;
  end;
  if Result = '' then RemoveEmptyLogs
  else Result := Result + LogHint;
end;

// ---- The new version has to prove itself

procedure StartCheckSays(const S: String; const Error, FirstLine: Boolean);
begin
  Log('Start check: ' + S);
end;

function WhatIsWrong: String;
var
  Wanted, Got: String;
  Code: Integer;
  Started: Boolean;
begin
  Result := '';
  if UseArm64 then Wanted := '{#Sha256Arm64}' else Wanted := '{#Sha256X64}';
  try
    Got := GetSHA256OfFile(Folder + '\PerfLimiter.exe');
  except
    Got := GetExceptionMessage;
  end;
  Log('SHA-256 of the installed program: ' + Got + ', built in: ' + Wanted);
  if CompareText(Got, Wanted) <> 0 then begin
    Result := 'The program on the disk is not the one from this installer. A damaged download, a full disk or another program can be the reason.';
    exit;
  end;
  try
    Started := ExecAndLogOutput(Folder + '\PerfLimiter.exe', '--check-start', '', SW_HIDE, ewWaitUntilTerminated, Code, @StartCheckSays);
  except
    // Only the way to its words is missing. Whether it starts is what counts.
    Log(GetExceptionMessage);
    Started := Exec(Folder + '\PerfLimiter.exe', '--check-start', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
  if not Started then
    Result := 'Windows could not start the new version: ' + SysErrorMessage(Code)
  else if Code <> 0 then
    Result := 'The new version could not start on this PC (' + IntToStr(Code) + ').'
  else
    Log('The new version has passed its start check.');
end;

function CheckedProgram(Param: String): String;
var
  Problem: String;
begin
  Result := Folder + '\PerfLimiter.exe';
  if Checked then exit;
  WizardForm.StatusLabel.Caption := 'Checking that the new version starts. This can take a minute on a slow PC...';
  WizardForm.StatusLabel.Update;
  Problem := WhatIsWrong;
  if Problem = '' then begin
    Checked := True;
    DeleteFile(Folder + '\setup-unfinished.txt');      // the mark means: the program lying here was not checked
    exit;
  end;
  Log('Ended by Setup, not by the person: ' + Problem);
  if not Kept then Problem := Problem + #13#10#13#10 + 'PerfLimiter was not installed.'
  else if PutBack then Problem := Problem + #13#10#13#10 + 'The version you had is back, with its settings.'
  else Problem := Problem + #13#10#13#10 + 'The version you had could not be put back yet. Restart Windows, make sure that ' + IntToStr(NeededMegabytes) + ' MB are free on the drive, and start this installer again: it repairs it.';
  SuppressibleMsgBox(Problem + LogHint, mbCriticalError, MB_OK, IDOK);
  Abort;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then exit;
  // From here on Inno Setup takes nothing back any more, so the earlier program is not needed either.
  Kept := False;
  DeleteFile(Folder + '\setup-unfinished.txt');
  DeleteFile(Folder + '\PerfLimiter.exe.previous');
  if WizardIsTaskSelected('startup') then begin
    if not RegWriteStringValue(HKCU, RunKey, 'PerfLimiter', '"' + Folder + '\PerfLimiter.exe" --tray') then Log('Starting with Windows could not be switched on.');
    if not HadStart then RegDeleteValue(HKCU, ApprovedKey, 'PerfLimiter');
  end
  else if HadStart then RegDeleteValue(HKCU, RunKey, 'PerfLimiter');
  if HadDesktop and not WizardIsTaskSelected('desktopicon') then DeleteFile(ExpandConstant('{userdesktop}\PerfLimiter.lnk'));
  EndPortable;
end;

// Cancelled, or a file could not be copied: Inno Setup has removed what is new, and the earlier program comes back here.
procedure DeinitializeSetup;
begin
  if Kept then PutBack;
end;

// ---- Uninstall

// A running copy first puts the Windows settings back, then ends. If that fails, or the program is gone or damaged while a
// power setting still has to go back, the record of the earlier values is still needed, so nothing is removed unless the person
// says so. This step comes after the person has confirmed the uninstall and before anything is removed; Abort ends it there.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Started: Boolean;
  Exe, Problem: String;
begin
  // The program and its record are gone now, so its entry for the next sign-in can do nothing.
  if CurUninstallStep = usPostUninstall then RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\RunOnce', 'PerfLimiter.Restore');
  if CurUninstallStep <> usUninstall then exit;
  Exe := ExpandConstant('{app}\PerfLimiter.exe');
  Problem := '';
  if not FileExists(Exe) then begin
    if FileExists(ExpandConstant('{localappdata}\PerfLimiter\restore.txt')) then
      Problem := 'The program file is missing, so a changed Windows power setting can''t be put back.' + #13#10#13#10 + 'Remove PerfLimiter anyway? The record of the earlier settings is deleted with it. Choose No to keep it, start PerfLimiter-Setup.exe to repair PerfLimiter, then uninstall.';
  end
  else begin
    Started := Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
    if Started and ((Code = 1) or (Code = 3)) then
      Problem := 'PerfLimiter could not put every Windows setting back, or is still running.' + #13#10#13#10 + 'Remove it anyway? The record of the earlier settings is deleted with it. Choose No to keep it, then open PerfLimiter and choose Release everything.'
    else if (not Started or (Code <> 0)) and FileExists(ExpandConstant('{localappdata}\PerfLimiter\restore.txt')) then
      Problem := 'The program does not start, so a changed Windows power setting can''t be put back.' + #13#10#13#10 + 'Remove PerfLimiter anyway? The record of the earlier settings is deleted with it. Choose No to keep it, start PerfLimiter-Setup.exe to repair PerfLimiter, then uninstall.';
  end;
  if Problem <> '' then
    if SuppressibleMsgBox(Problem, mbError, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then Abort;
end;
