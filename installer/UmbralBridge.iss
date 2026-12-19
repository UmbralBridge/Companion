#ifndef MyAppVersion
#define MyAppVersion "1.0.0-beta.3"
#endif

; The file version resource takes numbers only: a pre-release ("10.9.0-beta.1") keeps its
; suffix everywhere else, and loses it here.
#if Pos("-", MyAppVersion) > 0
  #define MyAppNumericVersion Copy(MyAppVersion, 1, Pos("-", MyAppVersion) - 1)
#else
  #define MyAppNumericVersion MyAppVersion
#endif

#define MyAppName "UmbralBridge"
#define MyAppExeName "UmbralBridge.exe"
#define MyAppPublisher "UmbralBridge"

[Setup]
AppId={{0E5C3ECC-F4D0-42A5-A715-4BC826F69F6F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppNumericVersion}
VersionInfoTextVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir=..\artifacts\installer
OutputBaseFilename=UmbralBridge-Setup-{#MyAppVersion}
SetupIconFile=..\src\UmbralBridge\Assets\umbralbridge.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern dynamic
WizardSmallImageFile=light-icon.png
WizardSmallImageFileDynamicDark=dark-icon.png
WizardImageFile=light-logo.png
WizardImageFileDynamicDark=dark-logo.png
WizardSizePercent=115,115
WizardResizable=yes
LanguageDetectionMethod=uilanguage
UsePreviousLanguage=no
ShowLanguageDialog=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no
; Signed builds come from build-exe.ps1 -Tag, which defines SignSetup and hands
; over the "release" sign tool command on the ISCC command line. Without it
; (CI, plain local builds) the installer is produced unsigned.
#ifdef SignSetup
SignTool=release
SignedUninstaller=yes
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "hungarian"; MessagesFile: "compiler:Languages\Hungarian.isl"

[CustomMessages]
english.TaskGroupPower=Physical PC
spanish.TaskGroupPower=Equipo físico
hungarian.TaskGroupPower=Fizikai számítógép
english.TaskPower=Install the power service and pair this PC with Home Assistant
english.PowerInfo=The service reports PC power before sign-in. Personal activity requires separate, optional pairing in the app.
english.PowerPending=Pairing is pending. The power service was not installed. Run Setup again and select the power service under Physical PC. You can still pair your personal session separately.
english.ReplacePower=Replace the current power service pairing (leave unchecked to keep it)
english.PowerError=Could not configure the power service. Use the default Program Files folder and retry.
hungarian.TaskPower=Az energiafigyelő szolgáltatás telepítése és a gép párosítása a Home Assistanttal
hungarian.PowerInfo=A szolgáltatás bejelentkezés előtt is jelzi a gép állapotát. A személyes tevékenységhez külön, választható párosítás kell az alkalmazásban.
hungarian.PowerPending=A párosítás elmaradt. Az energiafigyelő szolgáltatás nem települt. Futtasd újra a telepítőt, és válaszd a szolgáltatást a Fizikai számítógép résznél. A személyes munkamenetet külön párosíthatod.
hungarian.ReplacePower=A meglévő párosítás cseréje (a megtartásához hagyd üresen)
hungarian.PowerError=Az energiafigyelő szolgáltatás beállítása sikertelen. Használd az alapértelmezett Program Files mappát.
spanish.TaskPower=Instalar el servicio de energía y vincular este PC con Home Assistant
spanish.PowerInfo=El servicio informa del estado del PC antes de iniciar sesión. Compartir actividad personal es opcional y requiere vincular la sesión por separado en la aplicación.
spanish.PowerPending=La vinculación del equipo quedó pendiente. El servicio de energía no se instaló. Para retomarla, ejecuta el instalador y selecciona el servicio en «Equipo físico». Puedes vincular tu sesión personal por separado.
spanish.ReplacePower=Reemplazar la vinculación actual del servicio (deja sin marcar para conservarla)
spanish.PowerError=No se pudo configurar el servicio de energía. Usa la carpeta predeterminada de Archivos de programa y vuelve a intentarlo.
spanish.TaskAutostart=Iniciar automáticamente al abrir sesión
spanish.TaskGroupStartup=Inicio
spanish.PrivateServiceConflict=Desinstala el servicio anterior de UmbralBridge antes de instalar el cliente privado.
spanish.TaskCleanInstall=Instalación limpia (eliminar ajustes anteriores, clave de API y registros)
spanish.TaskGroupAdvanced=Opciones avanzadas
spanish.StatusFirewall=Configurando el firewall…
spanish.TaskGroupAccess=¿Quién puede usar la configuración compartida anterior de UmbralBridge?
spanish.TaskAccessMe=Solo yo
spanish.TaskAccessAll=Todos los usuarios de este PC
spanish.UninstallSettings=¿Quieres eliminar también la configuración anterior?%n%nPuede incluir el token de Home Assistant, la contraseña de MQTT y la clave de API. Consérvala solo si vas a reinstalar UmbralBridge.
spanish.AccessUserUnknown=No se pudo identificar al usuario que inició la instalación. Solo %1 tendrá acceso a la configuración compartida anterior.
spanish.AccessFailed=No se pudo limitar el acceso a la configuración anterior. Todos los usuarios del PC pueden acceder a ella.
spanish.SettingsFolderNotSafe=Otro usuario mantiene abierta la carpeta de configuración de ProgramData. Por seguridad no se iniciaron la aplicación ni el servicio. Cierra las demás sesiones o reinicia el PC y vuelve a ejecutar el instalador.
spanish.KioskTaskNotDisabled=No se pudo pausar el modo quiosco para actualizar los archivos. Desactívalo y vuelve a intentarlo.
spanish.KioskTaskNotEnabled=No se pudo reactivar el modo quiosco. Actívalo en el Programador de tareas.
english.TaskAutostart=Start automatically on login
english.TaskGroupStartup=Startup:
english.PrivateServiceConflict=Remove the previous UmbralBridge system service before installing the private client.
english.TaskCleanInstall=Clean install (remove existing settings, API key, and log files)
english.TaskGroupAdvanced=Advanced:
english.StatusFirewall=Configuring firewall...
english.TaskGroupAccess=Who will use UmbralBridge on this PC? (its settings hold the Home Assistant token)
english.TaskAccessMe=Only me
english.TaskAccessAll=Every user of this PC
english.UninstallSettings=Remove the settings too?%n%nThey hold the Home Assistant token, the MQTT password and the API key. Keep them only if you will install UmbralBridge again.
english.AccessUserUnknown=Setup could not find out which user started it, so UmbralBridge was limited to %1 only.%n%nIf that is not you, an administrator can add you in UmbralBridge: Service, Users of this PC.
english.AccessFailed=UmbralBridge could not be limited to the chosen users; every user of this PC can use it for now.%n%nIt can be set in UmbralBridge: Service, Users of this PC.
english.SettingsFolderNotSafe=The files of UmbralBridge are installed, but its settings folder (in ProgramData) could not be made safe to use: another user of this PC made it and has it open. UmbralBridge was not started, and its service was not installed or started.%n%nSign the other users out, or restart the PC, and run this Setup again.
english.KioskTaskNotDisabled=The kiosk mode task (UmbralBridge\Kiosk) could not be paused, so the files cannot be replaced safely. Nothing was changed. Try again, or turn kiosk mode off first.
english.KioskTaskNotEnabled=The kiosk mode task (UmbralBridge\Kiosk) could not be turned back on. Until it is, the app does not come back for the kiosk users when it is closed.%n%nTurn it on in Task Scheduler, or save kiosk mode again in UmbralBridge: Service, Kiosk mode.

hungarian.TaskAutostart=Automatikus indítás bejelentkezéskor
hungarian.TaskGroupStartup=Indítás:
hungarian.PrivateServiceConflict=A privát kliens telepítése előtt távolítsa el a korábbi UmbralBridge rendszerszolgáltatást.
hungarian.TaskCleanInstall=Tiszta telepítés (meglévő beállítások, API kulcs és naplófájlok törlése)
hungarian.TaskGroupAdvanced=Haladó:
hungarian.StatusFirewall=Tűzfal beállítása...
hungarian.TaskGroupAccess=Ki fogja használni a UmbralBridgeet ezen a gépen? (a beállításai a Home Assistant tokent is tartalmazzák)
hungarian.TaskAccessMe=Csak én
hungarian.TaskAccessAll=A gép minden felhasználója
hungarian.UninstallSettings=A beállításokat is törlöd?%n%nBennük van a Home Assistant token, az MQTT jelszó és az API kulcs. Csak akkor tartsd meg őket, ha újra telepíted a UmbralBridge-et.
hungarian.AccessUserUnknown=A telepítő nem tudta megállapítani, melyik felhasználó indította, ezért a UmbralBridge csak %1 számára lett korlátozva.%n%nHa ez nem te vagy, egy rendszergazda felvehet a UmbralBridgeben: Szolgáltatás, A gép felhasználói.
hungarian.AccessFailed=A UmbralBridge-et nem sikerült a választott felhasználókra korlátozni; egyelőre a gép minden felhasználója használhatja.%n%nA UmbralBridgeben beállítható: Szolgáltatás, A gép felhasználói.
hungarian.SettingsFolderNotSafe=A UmbralBridge fájljai települtek, de a beállításmappáját (a ProgramData alatt) nem sikerült biztonságosan használhatóvá tenni: a gép egy másik felhasználója hozta létre, és nyitva tartja. A UmbralBridge nem indult el, a szolgáltatása pedig nem lett telepítve, illetve elindítva.%n%nJelentkeztesd ki a többi felhasználót, vagy indítsd újra a gépet, és futtasd újra ezt a telepítőt.
hungarian.KioskTaskNotDisabled=A kioszk mód feladatát (UmbralBridge\Kiosk) nem sikerült szüneteltetni, ezért a fájlokat nem lehet biztonságosan lecserélni. Nem változott semmi. Próbáld újra, vagy előbb kapcsold ki a kioszk módot.
hungarian.KioskTaskNotEnabled=A kioszk mód feladatát (UmbralBridge\Kiosk) nem sikerült visszakapcsolni. Amíg nincs bekapcsolva, a kioszk-felhasználóknál bezárás után nem jön vissza az alkalmazás.%n%nKapcsold be a Feladatütemezőben, vagy mentsd el újra a kioszk módot a UmbralBridgeben: Szolgáltatás, Kioszk mód.

[Tasks]
Name: "powerfirst"; Description: "{cm:TaskPower}"; GroupDescription: "{cm:TaskGroupPower}"; Flags: checkedonce; Check: OfferPowerByDefault
Name: "powerpair"; Description: "{code:PowerTaskDescription}"; GroupDescription: "{cm:TaskGroupPower}"; Flags: unchecked checkedonce; Check: not OfferPowerByDefault
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "{cm:TaskAutostart}"; GroupDescription: "{cm:TaskGroupStartup}"
; checkedonce: Setup remembers task selections across runs (UsePreviousTasks),
; so one past clean install would silently repeat on every later update.
; This keeps the task available but never pre-ticked on an upgrade.
Name: "cleaninstall"; Description: "{cm:TaskCleanInstall}"; GroupDescription: "{cm:TaskGroupAdvanced}"; Flags: unchecked checkedonce
Name: "accessme"; Description: "{cm:TaskAccessMe}"; GroupDescription: "{cm:TaskGroupAccess}"; Flags: exclusive; Check: IsFirstInstall
Name: "accessall"; Description: "{cm:TaskAccessAll}"; GroupDescription: "{cm:TaskGroupAccess}"; Flags: exclusive unchecked; Check: IsFirstInstall

[Files]
Source: "..\artifacts\UmbralBridge\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Dirs]
Name: "{commonappdata}\UmbralBridge"

[Icons]
Name: "{autoprograms}\UmbralBridge WinUI 3"; Filename: "{app}\WinUI\UmbralBridge.WinUI.exe"; WorkingDir: "{app}\WinUI"
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "UmbralBridge"; ValueData: """{app}\{#MyAppExeName}"" --private-login"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#MyAppName} Local API"""; Flags: runhidden waituntilterminated; StatusMsg: "{cm:StatusFirewall}"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#MyAppName} Sendspin"""; Flags: runhidden waituntilterminated; StatusMsg: "{cm:StatusFirewall}"

[UninstallRun]
; Removes the kiosk task and group, and gives the kiosk users their write access back.
Filename: "{app}\{#MyAppExeName}"; Parameters: "--kiosk off --quiet"; Flags: runhidden waituntilterminated skipifdoesntexist
; The task goes either way: an off that failed keeps it, and it would run a program that is gone.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""UmbralBridge\Kiosk"" /F"; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--stop-service --quiet"; Flags: runhidden waituntilterminated skipifdoesntexist
Filename: "{app}\{#MyAppExeName}"; Parameters: "--uninstall-service --quiet"; Flags: runhidden waituntilterminated skipifdoesntexist
Filename: "{app}\{#MyAppExeName}"; Parameters: "--unregister-notifications"; Flags: runhidden waituntilterminated skipifdoesntexist
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#MyAppName} Local API"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#MyAppName} Sendspin"""; Flags: runhidden waituntilterminated

[UninstallDelete]
; Written by the app as administrator (what the Windows service may run), not by Setup.
Type: files; Name: "{app}\service-policy.json"

[Code]
var
  ExistingServiceInstalled: Boolean;
  TrayWasRunning: Boolean;
  PreviousVersion: string;
  KioskTaskDisabled: Boolean;
  PowerStopped: Boolean;

procedure InitializeWizard();
begin
  WizardForm.SelectTasksLabel.Caption := CustomMessage('PowerInfo');
  WizardForm.SelectTasksLabel.AdjustHeight;
  WizardForm.TasksList.Top := WizardForm.SelectTasksLabel.Top + WizardForm.SelectTasksLabel.Height + ScaleY(8);
  WizardForm.TasksList.Height := WizardForm.SelectTasksPage.ClientHeight - WizardForm.TasksList.Top;
  { Themed checkboxes and radio buttons can exceed the legacy bitmap width
    used by the task list. Reserve space inside each row before measurement. }
  with WizardForm.TasksList do
  begin
    if Offset < ScaleX(9) then Offset := ScaleX(9);
    if MinItemHeight < ScaleY(24) then MinItemHeight := ScaleY(24);
  end;
end;

{ The version this setup replaces, from its own uninstall entry. The agent reports a
  finished update to Home Assistant ("updated from X to Y"); when nobody is logged in the
  service does that, and it cannot know X on its own if the version it replaces predates
  its bookkeeping. The installer always knows, whatever was installed before. }
function ReadPreviousVersion(): string;
begin
  Result := '';
  RegQueryStringValue(
    HKLM64,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{0E5C3ECC-F4D0-42A5-A715-4BC826F69F6F}_is1',
    'DisplayVersion',
    Result);
end;

{ No UmbralBridge installed yet: the question about who uses it is asked. }
function IsFirstInstall(): Boolean;
begin
  Result := ReadPreviousVersion() = '';
end;

{ Secur32's GetUserNameEx: the account of this process's own token, as DOMAIN\name
  (NameSamCompatible = 2), in Unicode. }
function GetUserNameExW(NameFormat: Integer; NameBuffer: String; var Size: DWORD): Boolean;
  external 'GetUserNameExW@secur32.dll stdcall';

{ The account Setup runs as, as DOMAIN\name: the user, or an administrator whose password
  was typed in. From Setup's own token, so the domain and the name are the same account's
  (the environment may still be the user's after an elevation with other credentials), and
  an accent in the name survives; whoami's redirected output would be in the OEM code page. }
function SetupUserName(): string;
var
  Buffer: String;
  Size: DWORD;
begin
  Size := 512;
  SetLength(Buffer, Size);
  if GetUserNameExW(2, Buffer, Size) and (Size > 0) then
    Result := Copy(Buffer, 1, Size)
  else
    Result := ExpandConstant('{username}');
end;

{ The user logged on to the PC who started Setup, as DOMAIN\name. Written by that user into
  ProgramData, where every user may create a file (Setup's own temp folder is the elevated
  account's, where another user cannot write, which is exactly the case this is for), under a
  name made up for this run, so nobody can put a file of that name there first; read only when
  the user's own write succeeded. PowerShell writes it in the ANSI code page, which is what
  LoadStringsFromFile reads, so an accent in the name survives. }
function OriginalUserName(): string;
var
  NameFile: string;
  Lines: TArrayOfString;
  ResultCode: Integer;
begin
  Result := '';
  NameFile := ExpandConstant('{commonappdata}\hass-agent-setup-user-')
    + GetDateTimeString('yyyymmddhhnnsszzz', #0, #0) + '-' + IntToStr(Random(2147483647)) + '.txt';
  DeleteFile(NameFile);
  if ExecAsOriginalUser(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -Command "[IO.File]::WriteAllText(''' + NameFile + ''', $env:USERDOMAIN + ''\'' + $env:USERNAME, '
      + '[Text.Encoding]::GetEncoding([Globalization.CultureInfo]::CurrentCulture.TextInfo.ANSICodePage))"',
      '', SW_HIDE, ewWaitUntilTerminated, ResultCode)
    and (ResultCode = 0) and LoadStringsFromFile(NameFile, Lines) and (GetArrayLength(Lines) > 0) then
    Result := Trim(Lines[0]);
  DeleteFile(NameFile);
end;

function RunHidden(FileName: string; Parameters: string): Boolean;
var
  ResultCode: Integer;
begin
  Result := Exec(FileName, Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

const
  { The app's exit code when the settings folder could not be made safe to use. }
  SettingsFolderNotSafe = 2;

{ The installed app with these parameters, hidden: its exit code, or -1 when it did not start. }
function RunApp(Parameters: string): Integer;
var
  ResultCode: Integer;
begin
  if Exec(ExpandConstant('{app}\{#MyAppExeName}'), Parameters, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := ResultCode
  else
    Result := -1;
end;

{ True when the setup was started by the UmbralBridge silent self-update.
  In that case the installer runs as SYSTEM (session 0), so launching the
  tray app here would make it invisible — a watchdog in the user session
  restarts it instead. }
function IsSilentUpdate(): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/SILENTUPDATE') = 0 then
    begin
      Result := True;
      exit;
    end;
end;

function IsServiceInstalled(): Boolean;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\sc.exe'), 'query "UmbralBridge.Service"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := ResultCode = 0;
end;

function IsTrayRunning(): Boolean;
var
  ResultCode: Integer;
begin
  Exec(
    ExpandConstant('{sys}\cmd.exe'),
    '/C tasklist /FI "IMAGENAME eq {#MyAppExeName}" /NH | find /I "{#MyAppExeName}" >NUL',
    '',
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode);
  Result := ResultCode = 0;
end;

{ Who may use the shared settings. A first install asks (only the user who installs, or
  every user, as every version before 10.9.1 had it); an update, including a silent one from
  Home Assistant that runs as SYSTEM, keeps what the PC has. The app does the work. A settings
  folder that is there already, made by a user who is no administrator, is not used: the app
  puts it aside and makes a new one.
  False when the app could not make the folder safe to use (its exit code 2: such a folder,
  held open by whoever made it): the install then makes and starts no service and starts no
  app over it. Any other failure is logged and the install goes on, as before. }
function EnsureConfigDirectoryPermissions(): Boolean;
var
  Users: string;
  Elevated: string;
  Original: string;
  Code: Integer;
begin
  { PreviousVersion, read before the files went in: by now this setup is registered itself.
    "Only me" needs a person who chose it: a silent install (winget, a deployment tool, an
    install as SYSTEM) keeps the folder open to every user, as before; the app asks later. }
  if (PreviousVersion = '') and WizardIsTaskSelected('accessme') and (not WizardSilent())
    and (CompareText(ExpandConstant('{username}'), 'SYSTEM') <> 0)
    and (Copy(ExpandConstant('{username}'), Length(ExpandConstant('{username}')), 1) <> '$') then
  begin
    Elevated := SetupUserName();
    Users := '"' + Elevated + '"';
    Original := OriginalUserName();
    if (Original <> '') and (CompareText(Original, Elevated) <> 0) then
      Users := Users + ' "' + Original + '"';
    Code := RunApp('--settings-access only ' + Users + ' --quiet');
    if Code = SettingsFolderNotSafe then
    begin
      { Said by the caller, as in every other mode. }
    end
    else if Code <> 0 then
    begin
      Log('Limiting the settings to ' + Users + ' failed.');
      MsgBox(CustomMessage('AccessFailed'), mbError, MB_OK);
    end
    else if Original = '' then
    begin
      { "Only me" with nobody known to be me but the account Setup runs as: said, not left to be found out. }
      Log('The user who started Setup could not be determined; limited to ' + Elevated + '.');
      MsgBox(FmtMessage(CustomMessage('AccessUserUnknown'), [Elevated]), mbInformation, MB_OK);
    end;
  end
  else if (PreviousVersion = '') and WizardIsTaskSelected('accessall') and (not WizardSilent()) then
    Code := RunApp('--settings-access everyone --quiet')
  else if PreviousVersion = '' then
    { Nobody chose: open as before, without recording a choice, so the app asks when its
      window is opened on a PC with a user who is not an administrator. }
    Code := RunApp('--settings-access open --quiet')
  else
    Code := RunApp('--settings-access keep --quiet');

  if Code <> 0 then
    Log('The settings step ended with exit code ' + IntToStr(Code) + '.');
  Result := Code <> SettingsFolderNotSafe;
end;

const
  KioskTask = 'UmbralBridge\Kiosk';

{ Text as UTF-16 little endian, the way Task Scheduler keeps its task files. }
function Utf16(Text: AnsiString): AnsiString;
var
  I: Integer;
begin
  Result := '';
  for I := 1 to Length(Text) do
    Result := Result + Text[I] + #0;
end;

{ The kiosk task: 0 not there, 1 on, 2 turned off, -1 there but its state not known. Both
  from its file under System32\Tasks, which Task Scheduler keeps for every task: no
  PowerShell, and the same in every language of Windows. A task turned off has
  <Enabled>false</Enabled> in its settings; one that is on has true there, or nothing. }
function KioskTaskState(): Integer;
var
  TaskFile: string;
  Xml: AnsiString;
  Settings: AnsiString;
  First, Last: Integer;
begin
  TaskFile := ExpandConstant('{sys}\Tasks\') + KioskTask;
  if not FileExists(TaskFile) then
  begin
    Result := 0;
    exit;
  end;

  Result := -1;
  if not LoadStringFromFile(TaskFile, Xml) then
    exit;
  First := Pos(Utf16('<Settings>'), Xml);
  Last := Pos(Utf16('</Settings>'), Xml);
  if (First = 0) or (Last <= First) then
    exit;
  Settings := Copy(Xml, First, Last - First);
  if Pos(Utf16('<Enabled>false</Enabled>'), Settings) > 0 then
    Result := 2
  else
    Result := 1;
end;

{ /DISABLE or /ENABLE on the kiosk task, tried three times a second apart. }
function ChangeKioskTask(Switch: string): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to 3 do
  begin
    if RunHidden(ExpandConstant('{sys}\schtasks.exe'), '/Change /TN "' + KioskTask + '" ' + Switch) then
    begin
      Result := True;
      exit;
    end;
    Sleep(1000);
  end;
end;

{ In kiosk mode a closed tray app is started again at once: not while the files are replaced,
  or the old program would be running again. With no task, or one an administrator turned
  off, there is nothing to do, and it is left as it is. A task that is on and cannot be
  paused, or whose file cannot be read, stops Setup before anything is changed.
  DeinitializeSetup turns back on only what was paused here, also when the install failed. }
function PowerInstalled(): Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\UmbralBridge.Power');
end;

function OfferPowerByDefault(): Boolean;
begin
  Result := IsFirstInstall() and not PowerInstalled();
end;

function PowerTaskDescription(Param: String): String;
begin
  if PowerInstalled() then
    Result := CustomMessage('ReplacePower')
  else
    Result := CustomMessage('TaskPower');
end;

function PowerPairRequested(): Boolean;
begin
  Result := (not WizardSilent()) and (not IsSilentUpdate()) and
    (WizardIsTaskSelected('powerfirst') or WizardIsTaskSelected('powerpair'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if (PowerInstalled() or PowerPairRequested()) and
     (CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\{#MyAppName}')) <> 0) then
  begin
    Result := CustomMessage('PowerError');
    Exit;
  end;
  if IsServiceInstalled() then
  begin
    Result := CustomMessage('PrivateServiceConflict');
    Exit;
  end;
  case KioskTaskState() of
    1:
      begin
        KioskTaskDisabled := ChangeKioskTask('/DISABLE');
        if not KioskTaskDisabled then
        begin
          Log('The kiosk task could not be paused; Setup stops before changing anything.');
          Result := CustomMessage('KioskTaskNotDisabled');
        end;
      end;
    -1:
      begin
        Log('The kiosk task''s file could not be read; Setup stops before changing anything.');
        Result := CustomMessage('KioskTaskNotDisabled');
      end;
  end;
end;

procedure StopInstalledService();
begin
  RunHidden(ExpandConstant('{sys}\sc.exe'), 'stop "UmbralBridge.Service"');
end;

procedure StopRunningTrayApp();
begin
  if FileExists(ExpandConstant('{app}\{#MyAppExeName}')) then
  begin
    RunHidden(ExpandConstant('{app}\{#MyAppExeName}'), '--exit --quiet');
    Sleep(2000);
    if IsTrayRunning() then
    begin
      { The app alone: a program a custom command started for the user is not ours to end. }
      RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/IM "{#MyAppExeName}" /F');
    end;
  end;
end;

{ The service first: it runs the same executable, so the kill that ends a tray app that
  stayed would end the service too, without its shutdown (the offline announcement). }
procedure StopRunningApps(ServiceInstalled: Boolean);
begin
  if ServiceInstalled then
  begin
    StopInstalledService();
    Sleep(2000);
  end;
  StopRunningTrayApp();
end;

procedure RestorePower();
begin
  if not PowerStopped then Exit;
  if RunHidden(ExpandConstant('{sys}\sc.exe'), 'start "UmbralBridge.Power"') then
    PowerStopped := False
  else
  begin
    Log('Power service could not be restarted.');
    if not WizardSilent() then MsgBox(CustomMessage('PowerError'), mbError, MB_OK);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
  SettingsFolderSafe: Boolean;
begin
  if CurStep = ssInstall then
  begin
    PreviousVersion := ReadPreviousVersion();
    if PowerInstalled() then
    begin
      if RunApp('--stop-power') <> 0 then RaiseException(CustomMessage('PowerError'));
      PowerStopped := True;
    end;
    ExistingServiceInstalled := IsServiceInstalled();
    TrayWasRunning := IsTrayRunning();
    StopRunningApps(ExistingServiceInstalled);

    { Destructive, so never in silent mode: unattended updates (from Home
      Assistant or in-app) must not wipe settings under any circumstances. }
    if WizardIsTaskSelected('cleaninstall') and (not WizardSilent()) then
    begin
      DelTree(ExpandConstant('{commonappdata}\UmbralBridge'), True, True, True);
    end;
  end;

  if CurStep = ssPostInstall then
  begin
    { A settings folder that could not be made safe is another user's still: no service is
      made or started over it, which would write there as SYSTEM, and no app is started, which
      would run that user's settings. Said in every mode with someone to read it; the app
      itself refuses such a folder too (the service's start, the tray app's, --install-service). }
    SettingsFolderSafe := EnsureConfigDirectoryPermissions();
    if not SettingsFolderSafe then
    begin
      Log('The settings folder could not be made safe to use: no service is installed or started, and the app is not started.');
      if not WizardSilent() then
        MsgBox(CustomMessage('SettingsFolderNotSafe'), mbError, MB_OK);
    end;

    { Setup never sees the secret. The elevated pairing dialog creates the
      service only after obtaining its own machine-only credential. }
    if SettingsFolderSafe and PowerPairRequested() then
    begin
      if not Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--pair-power', '',
          SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode) or ((ResultCode <> 0) and (ResultCode <> 3)) then
        MsgBox(CustomMessage('PowerError'), mbError, MB_OK)
      else if ResultCode = 0 then
        PowerStopped := False
      else if not PowerInstalled() then
        MsgBox(CustomMessage('PowerPending'), mbInformation, MB_OK);
    end;
    RestorePower();
    { Launch the private client as the original user. }
    if SettingsFolderSafe and (not IsSilentUpdate()) then
      ExecAsOriginalUser(ExpandConstant('{app}\{#MyAppExeName}'), '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
  end;
end;

procedure DeinitializeSetup();
begin
  RestorePower();
  { Whatever became of the install, the kiosk users get their app back from the task; when
    the task cannot be turned on again, that is said, not left to be found out. Once on, it
    is run right away: Setup ended the kiosk users' apps, which leaves nothing in the event
    log for the task to start them on, and the kiosk users would wait for its next minute. }
  if KioskTaskDisabled then
  begin
    if not ChangeKioskTask('/ENABLE') then
    begin
      Log('The kiosk task could not be turned back on.');
      if not WizardSilent() then
        MsgBox(CustomMessage('KioskTaskNotEnabled'), mbError, MB_OK);
    end
    else if not RunHidden(ExpandConstant('{sys}\schtasks.exe'), '/Run /TN "' + KioskTask + '"') then
      Log('The kiosk task could not be run now; it starts the kiosk users'' apps within a minute.');
  end;
end;

{ The settings stay after an uninstall unless the person asks otherwise: a reinstall finds
  them again. Asked, not assumed, since they hold the tokens; never in a silent uninstall. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  { Right after the person confirmed the uninstall (usAppMutexCheck is the first step after
    the question; InitializeUninstall would come before it, and a No would find the app
    stopped): the same as before an install. The uninstaller closes nothing by itself, so the
    running tray app kept its files, and in kiosk mode the task would start it again at once:
    the task is deleted here, before the apps are stopped (--kiosk off in [UninstallRun] does
    not mind a task that is gone), or paused when it cannot be deleted. An uninstall cannot be
    stopped from here; what is left is logged. The kill reaches the app in every session, a
    kiosk user's too, since the uninstaller runs as administrator. }
  if CurUninstallStep = usAppMutexCheck then
  begin
    if PowerInstalled() and (RunApp('--remove-power') <> 0) then
    begin
      Log('Failed to remove power service.');
      if not UninstallSilent() then MsgBox(CustomMessage('PowerError'), mbError, MB_OK);
    end;
    if KioskTaskState() <> 0 then
    begin
      if not RunHidden(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "' + KioskTask + '" /F') then
      begin
        if ChangeKioskTask('/DISABLE') then
          Log('The kiosk task could not be deleted; paused instead.')
        else
          Log('The kiosk task could be neither deleted nor paused; it may start the app again before the files are removed.');
      end;
    end;
    StopRunningApps(IsServiceInstalled());
  end;

  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent()) then
  begin
    if MsgBox(CustomMessage('UninstallSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{commonappdata}\UmbralBridge'), True, True, True);
      { The version that last ran (made by the app, which every user may write) goes with the
        settings: kept with them, a reinstall reports the update from the right version. }
      RegDeleteKeyIncludingSubkeys(HKLM64, 'SOFTWARE\UmbralBridge');
      { The group that said who may use the settings (SettingsAccess) is about those settings:
        with them gone it would only name users of a program that is not there. Kept with the
        settings otherwise, so a reinstall finds the same users allowed. The program is gone
        by now, so Windows' own tool does it; a group that is not there is no error. }
      RunHidden(ExpandConstant('{sys}\net.exe'), 'localgroup "UmbralBridge Users" /delete');
    end;
  end;
end;
