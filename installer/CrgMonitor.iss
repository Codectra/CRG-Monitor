; Build: build.ps1 in the parent folder, or ISCC installer\CrgMonitor.iss after publishing both projects into artifacts.
; The version is only in Directory.Build.props. Windows adds a fourth number, which is removed here.
#define AppVersion RemoveFileExt(GetVersionNumbersString("..\artifacts\app\CrgMonitor.exe"))
#define Service "CrgMonitorTemp"
; The driver is downloaded from its author and not included, its setup program has no licence that would allow that.
#define PawnIoVersion "2.2.0"
#define PawnIoUrl "https://github.com/namazso/PawnIO.Setup/releases/download/" + PawnIoVersion + "/PawnIO_setup.exe"
#define PawnIoHash "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032"

[Setup]
AppId={{6E0B6C0E-6B0B-4B57-9C39-6B8E2F0C51D7}
AppName=CRG Monitor
AppVersion={#AppVersion}
AppPublisher=Codectra
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\CRG Monitor
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 21H2, the newest Windows 10 that .NET 11 supports.
MinVersion=10.0.19044
OutputDir=..\artifacts
OutputBaseFilename=CrgMonitorSetup
SetupIconFile=..\src\CrgMonitor\app.ico
WizardSmallImageFile=icon.png
WizardSmallImageFileDynamicDark=icon.png
UninstallDisplayIcon={app}\CrgMonitor.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern dynamic
; English is offered first on every computer, the same as in the menu of the app.
ShowLanguageDialog=yes
LanguageDetectionMethod=none
; The strip and the service are closed by the code below.
CloseApplications=no
; The strip belongs to the person who installs it, so its settings and autostart are per user.
UsedUserAreasWarning=no

; The names are the language codes that the app uses in its settings.
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "sk"; MessagesFile: "compiler:Languages\Slovak.isl"
Name: "cs"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "hu"; MessagesFile: "compiler:Languages\Hungarian.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
en.PawnIoMissing=CPU, memory and motherboard temperatures need the free PawnIO driver, which is not installed on this computer. Everything else works without it.%n%nOpen the pawnio.eu website?
sk.PawnIoMissing=Teploty procesora, pamäte a dosky potrebujú bezplatný ovládač PawnIO, ktorý v tomto počítači nie je. Všetko ostatné funguje aj bez neho.%n%nOtvoriť stránku pawnio.eu?
cs.PawnIoMissing=Teploty procesoru, paměti a desky potřebují bezplatný ovladač PawnIO, který v tomto počítači není. Vše ostatní funguje i bez něj.%n%nOtevřít stránku pawnio.eu?
pl.PawnIoMissing=Temperatury procesora, pamięci i płyty głównej wymagają bezpłatnego sterownika PawnIO, którego nie ma na tym komputerze. Wszystko inne działa bez niego.%n%nOtworzyć stronę pawnio.eu?
hu.PawnIoMissing=A processzor, a memória és az alaplap hőmérsékletéhez az ingyenes PawnIO illesztőprogram szükséges, amely nincs telepítve ezen a számítógépen. Minden más nélküle is működik.%n%nMegnyitja a pawnio.eu webhelyet?
de.PawnIoMissing=Die Temperaturen von Prozessor, Arbeitsspeicher und Mainboard benötigen den kostenlosen Treiber PawnIO, der auf diesem Computer nicht installiert ist. Alles andere funktioniert auch ohne ihn.%n%nDie Website pawnio.eu öffnen?
uk.PawnIoMissing=Для температури процесора, пам'яті та материнської плати потрібен безкоштовний драйвер PawnIO, якого немає на цьому комп'ютері. Усе інше працює і без нього.%n%nВідкрити сайт pawnio.eu?
es.PawnIoMissing=Las temperaturas del procesador, la memoria y la placa base necesitan el controlador gratuito PawnIO, que no está instalado en este equipo. Todo lo demás funciona sin él.%n%n¿Abrir el sitio web pawnio.eu?
fr.PawnIoMissing=Les températures du processeur, de la mémoire et de la carte mère nécessitent le pilote gratuit PawnIO, qui n'est pas installé sur cet ordinateur. Tout le reste fonctionne sans lui.%n%nOuvrir le site pawnio.eu ?
it.PawnIoMissing=Le temperature di processore, memoria e scheda madre richiedono il driver gratuito PawnIO, che non è installato in questo computer. Tutto il resto funziona anche senza.%n%nAprire il sito pawnio.eu?
pt.PawnIoMissing=As temperaturas do processador, da memória e da placa-mãe precisam do driver gratuito PawnIO, que não está instalado neste computador. Todo o resto funciona sem ele.%n%nAbrir o site pawnio.eu?
ru.PawnIoMissing=Для температуры процессора, памяти и материнской платы нужен бесплатный драйвер PawnIO, которого нет на этом компьютере. Всё остальное работает и без него.%n%nОткрыть сайт pawnio.eu?
ja.PawnIoMissing=CPU、メモリ、マザーボードの温度を表示するには、無料の PawnIO ドライバーが必要ですが、このコンピューターにはインストールされていません。その他の機能はそのまま使えます。%n%npawnio.eu のサイトを開きますか?

en.PawnIoTask=Download and install the PawnIO driver (needed for CPU, memory and motherboard temperatures)
sk.PawnIoTask=Stiahnuť a nainštalovať ovládač PawnIO (potrebný na teploty procesora, pamäte a dosky)
cs.PawnIoTask=Stáhnout a nainstalovat ovladač PawnIO (potřebný pro teploty procesoru, paměti a desky)
pl.PawnIoTask=Pobierz i zainstaluj sterownik PawnIO (potrzebny do temperatur procesora, pamięci i płyty głównej)
hu.PawnIoTask=A PawnIO illesztőprogram letöltése és telepítése (a processzor, a memória és az alaplap hőmérsékletéhez szükséges)
de.PawnIoTask=Treiber PawnIO herunterladen und installieren (nötig für die Temperaturen von Prozessor, Arbeitsspeicher und Mainboard)
uk.PawnIoTask=Завантажити та встановити драйвер PawnIO (потрібен для температури процесора, пам'яті та материнської плати)
es.PawnIoTask=Descargar e instalar el controlador PawnIO (necesario para las temperaturas del procesador, la memoria y la placa base)
fr.PawnIoTask=Télécharger et installer le pilote PawnIO (nécessaire pour les températures du processeur, de la mémoire et de la carte mère)
it.PawnIoTask=Scarica e installa il driver PawnIO (necessario per le temperature di processore, memoria e scheda madre)
pt.PawnIoTask=Baixar e instalar o driver PawnIO (necessário para as temperaturas do processador, da memória e da placa-mãe)
ru.PawnIoTask=Скачать и установить драйвер PawnIO (нужен для температуры процессора, памяти и материнской платы)
ja.PawnIoTask=PawnIO ドライバーをダウンロードしてインストールする (CPU、メモリ、マザーボードの温度に必要)

en.RemovePawnIo=CRG Monitor installed the PawnIO driver, which reads the temperatures. Other programs, for example FanControl, may use it too.%n%nRemove PawnIO as well?
sk.RemovePawnIo=CRG Monitor nainštaloval ovládač PawnIO, ktorý číta teploty. Môžu ho používať aj iné programy, napríklad FanControl.%n%nOdstrániť aj PawnIO?
cs.RemovePawnIo=CRG Monitor nainstaloval ovladač PawnIO, který čte teploty. Mohou ho používat i jiné programy, například FanControl.%n%nOdebrat i PawnIO?
pl.RemovePawnIo=CRG Monitor zainstalował sterownik PawnIO, który odczytuje temperatury. Mogą z niego korzystać także inne programy, na przykład FanControl.%n%nUsunąć również PawnIO?
hu.RemovePawnIo=A CRG Monitor telepítette a PawnIO illesztőprogramot, amely a hőmérsékleteket olvassa. Más programok, például a FanControl is használhatják.%n%nA PawnIO-t is eltávolítja?
de.RemovePawnIo=CRG Monitor hat den Treiber PawnIO installiert, der die Temperaturen liest. Auch andere Programme, zum Beispiel FanControl, können ihn verwenden.%n%nPawnIO ebenfalls entfernen?
uk.RemovePawnIo=CRG Monitor встановив драйвер PawnIO, який зчитує температури. Його можуть використовувати й інші програми, наприклад FanControl.%n%nВидалити також PawnIO?
es.RemovePawnIo=CRG Monitor instaló el controlador PawnIO, que lee las temperaturas. Otros programas, por ejemplo FanControl, también pueden usarlo.%n%n¿Quitar también PawnIO?
fr.RemovePawnIo=CRG Monitor a installé le pilote PawnIO, qui lit les températures. D'autres programmes, par exemple FanControl, peuvent aussi l'utiliser.%n%nSupprimer aussi PawnIO ?
it.RemovePawnIo=CRG Monitor ha installato il driver PawnIO, che legge le temperature. Anche altri programmi, per esempio FanControl, possono usarlo.%n%nRimuovere anche PawnIO?
pt.RemovePawnIo=O CRG Monitor instalou o driver PawnIO, que lê as temperaturas. Outros programas, por exemplo o FanControl, também podem usá-lo.%n%nRemover também o PawnIO?
ru.RemovePawnIo=CRG Monitor установил драйвер PawnIO, который считывает температуры. Его могут использовать и другие программы, например FanControl.%n%nУдалить также PawnIO?
ja.RemovePawnIo=CRG Monitor は温度を読み取る PawnIO ドライバーをインストールしました。FanControl など、ほかのプログラムも使っている可能性があります。%n%nPawnIO も削除しますか?

en.PawnIoFailed=The PawnIO driver could not be installed: %1
sk.PawnIoFailed=Ovládač PawnIO sa nepodarilo nainštalovať: %1
cs.PawnIoFailed=Ovladač PawnIO se nepodařilo nainstalovat: %1
pl.PawnIoFailed=Nie udało się zainstalować sterownika PawnIO: %1
hu.PawnIoFailed=A PawnIO illesztőprogramot nem sikerült telepíteni: %1
de.PawnIoFailed=Der Treiber PawnIO konnte nicht installiert werden: %1
uk.PawnIoFailed=Не вдалося встановити драйвер PawnIO: %1
es.PawnIoFailed=No se pudo instalar el controlador PawnIO: %1
fr.PawnIoFailed=Impossible d'installer le pilote PawnIO : %1
it.PawnIoFailed=Impossibile installare il driver PawnIO: %1
pt.PawnIoFailed=Não foi possível instalar o driver PawnIO: %1
ru.PawnIoFailed=Не удалось установить драйвер PawnIO: %1
ja.PawnIoFailed=PawnIO ドライバーをインストールできませんでした: %1

en.ServiceFailed=The temperature service could not be started (error %1). CPU, memory and motherboard temperatures will be missing, everything else works.
sk.ServiceFailed=Službu na teploty sa nepodarilo spustiť (chyba %1). Teploty procesora, pamäte a dosky budú chýbať, všetko ostatné funguje.
cs.ServiceFailed=Službu pro teploty se nepodařilo spustit (chyba %1). Teploty procesoru, paměti a desky budou chybět, vše ostatní funguje.
pl.ServiceFailed=Nie udało się uruchomić usługi temperatur (błąd %1). Zabraknie temperatur procesora, pamięci i płyty głównej, wszystko inne działa.
hu.ServiceFailed=A hőmérsékleti szolgáltatást nem sikerült elindítani (hiba: %1). A processzor, a memória és az alaplap hőmérséklete hiányozni fog, minden más működik.
de.ServiceFailed=Der Temperaturdienst konnte nicht gestartet werden (Fehler %1). Die Temperaturen von Prozessor, Arbeitsspeicher und Mainboard fehlen, alles andere funktioniert.
uk.ServiceFailed=Не вдалося запустити службу температур (помилка %1). Не буде температури процесора, пам'яті та материнської плати, усе інше працює.
es.ServiceFailed=No se pudo iniciar el servicio de temperaturas (error %1). Faltarán las temperaturas del procesador, la memoria y la placa base; todo lo demás funciona.
fr.ServiceFailed=Impossible de démarrer le service de températures (erreur %1). Les températures du processeur, de la mémoire et de la carte mère seront absentes, tout le reste fonctionne.
it.ServiceFailed=Impossibile avviare il servizio delle temperature (errore %1). Mancheranno le temperature di processore, memoria e scheda madre, tutto il resto funziona.
pt.ServiceFailed=Não foi possível iniciar o serviço de temperaturas (erro %1). Faltarão as temperaturas do processador, da memória e da placa-mãe, todo o resto funciona.
ru.ServiceFailed=Не удалось запустить службу температур (ошибка %1). Не будет температуры процессора, памяти и материнской платы, всё остальное работает.
ja.ServiceFailed=温度サービスを開始できませんでした (エラー %1)。CPU、メモリ、マザーボードの温度は表示されませんが、その他の機能は使えます。

[Tasks]
Name: "pawnio"; Description: "{cm:PawnIoTask}"; Check: not PawnIoInstalled

[Files]
Source: "..\artifacts\app\CrgMonitor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\service\CrgMonitorTemp.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\service\*.bin"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\third_party\pawnio\README.md"; DestDir: "{app}"; DestName: "PawnIO-modules.txt"; Flags: ignoreversion
Source: "..\third_party\pawnio\COPYING.LGPL-2.1.txt"; DestDir: "{app}"; DestName: "PawnIO-modules-LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\CRG Monitor"; Filename: "{app}\CrgMonitor.exe"

[Run]
Filename: "{app}\CrgMonitor.exe"; Parameters: "--installed language={language}"; Flags: nowait runasoriginaluser; Check: not IsUpdate
; After an update the strip only comes back, with whatever its user has set.
Filename: "{app}\CrgMonitor.exe"; Flags: nowait runasoriginaluser; Check: IsUpdate

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\CrgMonitor"

[Code]
const
  WM_CLOSE = 16;
  ErrorServiceExists = 1073;
  ErrorServiceRunning = 1056;
  ErrorRestartRequired = 3010;
  ErrorSharingViolation = 32;
  // Remembers that PawnIO came with CRG Monitor, so that the uninstaller can offer to remove it. Updates keep it.
  OurKey = 'Software\Codectra\CRG Monitor';

var
  DownloadPage: TDownloadWizardPage;
  PawnIoProblem: String;
  RestartWanted, RemovePawnIo: Boolean;
  StoppedStrip: String; // Set while the old version is stopped and the new one is not there yet.

// The strip starts Setup with this after a click on Update.
function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:update|no}') = 'yes';
end;

function PawnIoInstalled: Boolean;
begin
  Result := FileExists(ExpandConstant('{commonpf64}\PawnIO\PawnIOLib.dll'));
end;

procedure InitializeWizard;
begin
  // The service has the rights of the system. In a folder given by /DIR anybody could be able to replace its program.
  WizardForm.DirEdit.Text := ExpandConstant('{commonpf64}\CRG Monitor');
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
end;

// Downloads PawnIO from its author. A file with another checksum is refused. A failure never stops the installation.
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or not WizardIsTaskSelected('pawnio') then Exit;
  PawnIoProblem := '';
  DownloadPage.Clear;
  DownloadPage.Add('{#PawnIoUrl}', 'PawnIO_setup.exe', '{#PawnIoHash}');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
    except
      if DownloadPage.AbortedByUser then Log('PawnIO: download cancelled by the user') else PawnIoProblem := GetExceptionMessage;
    end;
  finally
    DownloadPage.Hide;
  end;
end;

procedure InstallPawnIo;
var
  FileName: String;
  Code: Integer;
begin
  FileName := ExpandConstant('{tmp}\PawnIO_setup.exe');
  if (PawnIoProblem <> '') or not FileExists(FileName) then Exit;
  WizardForm.StatusLabel.Caption := 'PawnIO {#PawnIoVersion}';
  if not Exec(FileName, '-install -silent', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    PawnIoProblem := SysErrorMessage(Code)
  else if Code = ErrorRestartRequired then
    RestartWanted := True
  else if Code <> 0 then
    PawnIoProblem := Format('%s (%d)', [SysErrorMessage(Code), Code]);
  Log(Format('PawnIO setup: %d %s', [Code, PawnIoProblem]));
  if PawnIoProblem = '' then RegWriteStringValue(HKLM64, OurKey, 'PawnIO', 'installed');
end;

function NeedRestart: Boolean;
begin
  Result := RestartWanted;
end;

function RunHidden(const FileName, Parameters: String): Integer;
begin
  if not Exec(ExpandConstant('{sys}\') + FileName, Parameters, '', SW_HIDE, ewWaitUntilTerminated, Result) then Result := -1;
  Log(Format('%s %s: %d', [FileName, Parameters, Result]));
end;

// Closes the running strip, also one that was started from another folder.
procedure CloseStrip;
var
  Window: HWND;
  Attempt: Integer;
begin
  for Attempt := 1 to 20 do
  begin
    Window := FindWindowByClassName('CrgMonitorController');
    if Window = 0 then Break;
    PostMessage(Window, WM_CLOSE, 0, 0);
    Sleep(250);
  end;
  if Attempt > 1 then Sleep(500); // The window is gone a moment before the process.
  // Windows of other signed-in users cannot be found from here, but their strips would keep the file locked.
  RunHidden('taskkill.exe', '/F /IM CrgMonitor.exe');
end;

// Frees the files before they are replaced by a newer version. Unlike sc, net waits until the service has really stopped.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StoppedStrip := ExpandConstant('{app}\CrgMonitor.exe');
  CloseStrip;
  RunHidden('net.exe', 'stop {#Service}');
  Result := '';
end;

function InstallService: Integer;
var
  Settings: String;
begin
  Settings := ' {#Service} binPath= "\"' + ExpandConstant('{app}') + '\CrgMonitorTemp.exe\"" start= auto DisplayName= "CRG Monitor temperatures"';
  Result := RunHidden('sc.exe', 'create' + Settings);
  if Result = ErrorServiceExists then Result := RunHidden('sc.exe', 'config' + Settings);
  if Result <> 0 then Exit;
  RunHidden('sc.exe', 'description {#Service} "Reads CPU, memory and motherboard temperatures for the CRG Monitor strip on the taskbar."');
  RunHidden('sc.exe', 'failure {#Service} reset= 86400 actions= restart/5000/restart/30000/restart/60000');
  RunHidden('sc.exe', 'failureflag {#Service} 1');
  Result := RunHidden('sc.exe', 'start {#Service}');
  if Result = ErrorServiceRunning then Result := 0;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Error: Integer;
begin
  if CurStep = ssInstall then InstallPawnIo; // Not later, Setup asks NeedRestart before ssPostInstall.
  if CurStep <> ssPostInstall then Exit;
  StoppedStrip := '';
  Error := InstallService;
  if Error <> 0 then
    SuppressibleMsgBox(FmtMessage(CustomMessage('ServiceFailed'), [IntToStr(Error)]), mbError, MB_OK, IDOK);
  if PawnIoProblem <> '' then
    if SuppressibleMsgBox(FmtMessage(CustomMessage('PawnIoFailed'), [PawnIoProblem]) + #13#10#13#10 + CustomMessage('PawnIoMissing'), mbError, MB_YESNO, IDNO) = IDYES then
      ShellExecAsOriginalUser('open', 'https://pawnio.eu/', '', '', SW_SHOWNORMAL, ewNoWait, Error);
end;

// An installation that was cancelled or failed must not leave the computer without the version that worked before.
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if (StoppedStrip = '') or not FileExists(StoppedStrip) then Exit;
  Log('Not finished, starting the previous version again');
  RunHidden('net.exe', 'start {#Service}');
  ExecAsOriginalUser(StoppedStrip, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

// The person who confirms the removal as an administrator does not have to be the one who uses the strip.
procedure RemoveAutostart;
var
  Users: TArrayOfString;
  I: Integer;
begin
  if RegGetSubkeyNames(HKEY_USERS, '', Users) then
    for I := 0 to GetArrayLength(Users) - 1 do
      RegDeleteValue(HKEY_USERS, Users[I] + '\Software\Microsoft\Windows\CurrentVersion\Run', 'CrgMonitor');
end;

// Other programs, for example FanControl, may use PawnIO too. So only a PawnIO that came with CRG Monitor is offered,
// only a person is asked and the answer is No unless chosen. /REMOVEPAWNIO removes it without asking.
function PawnIoToRemove: Boolean;
var
  Value: String;
  I: Integer;
begin
  Result := False;
  if not RegQueryStringValue(HKLM64, OurKey, 'PawnIO', Value) or (Value <> 'installed') or not PawnIoInstalled then Exit;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/REMOVEPAWNIO') = 0 then Result := True;
  if not Result and not UninstallSilent then
    Result := MsgBox(CustomMessage('RemovePawnIo'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

// Right after the service has stopped, a file of PawnIO can be in use for a few more seconds. Its uninstaller then ends
// with a sharing violation and changes nothing, so it is tried again.
procedure UninstallPawnIo;
var
  Code, Attempt: Integer;
begin
  for Attempt := 1 to 10 do
  begin
    if not Exec(ExpandConstant('{commonpf64}\PawnIO\uninstall.exe'), '-uninstall -silent', '', SW_HIDE, ewWaitUntilTerminated, Code) then Code := -1;
    Log(Format('PawnIO uninstall, attempt %d: %d', [Attempt, Code]));
    if Code <> ErrorSharingViolation then Break;
    Sleep(2000);
  end;
  if Code = ErrorRestartRequired then RestartWanted := True;
end;

function UninstallNeedRestart: Boolean;
begin
  Result := RestartWanted;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    RemovePawnIo := PawnIoToRemove;
    Log(Format('PawnIO came with CRG Monitor: %d, remove it: %d', [Ord(RegValueExists(HKLM64, OurKey, 'PawnIO')), Ord(RemovePawnIo)]));
    Exec(ExpandConstant('{app}\CrgMonitor.exe'), '--uninstall', '', SW_HIDE, ewWaitUntilTerminated, Code); // turns off autostart
    CloseStrip;
    RemoveAutostart;
    RunHidden('net.exe', 'stop {#Service}');
    RunHidden('sc.exe', 'delete {#Service}');
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    // The service that used PawnIO is gone by now.
    if RemovePawnIo then UninstallPawnIo;
    RegDeleteKeyIncludingSubkeys(HKLM64, OurKey);
    RegDeleteKeyIfEmpty(HKLM64, 'Software\Codectra');
  end;
end;
