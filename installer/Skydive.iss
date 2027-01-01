[Setup]
AppId=Skydive.Local.Public.2
AppName=Skydive Local
AppVersion=3.5.10
AppPublisher=Skydive Local
DefaultDirName={localappdata}\SkydiveLocal\Sky
DefaultGroupName=Skydive Local
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=yes
SetupLogging=yes
Uninstallable=StandardInstall
CreateUninstallRegKey=StandardInstall
UsePreviousTasks=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=..\Skydive\Sky.ico
UninstallDisplayIcon={app}\Skydive.exe
WizardStyle=modern
OutputDir=..\dist\3.5.10
OutputBaseFilename=Skydive Setup
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
ExtraDiskSpaceRequired=32000000
ShowLanguageDialog=no
DisableWelcomePage=no

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать или обновить ярлык Skydive Local"; GroupDescription: "Ярлыки"
Name: "startmenu"; Description: "Добавить в меню «Пуск»"; GroupDescription: "Ярлыки"
Name: "models"; Description: "Диалог и зрение (Ollama и Qwen, до 7 ГБ, если ещё не установлены)"; GroupDescription: "Дополнительно · требуется интернет"; Flags: unchecked
Name: "media"; Description: "Фото и видео · FFmpeg 9.1 (114 МБ)"; GroupDescription: "Дополнительно · требуется интернет"; Flags: unchecked
Name: "illustrator"; Description: "Рисование Z-Image Turbo (6,8 ГБ, видеокарта Vulkan)"; GroupDescription: "Дополнительно · требуется интернет"; Flags: unchecked
Name: "webview"; Description: "WebView2 для встроенных сайтов, если его нет"; GroupDescription: "Дополнительно · требуется интернет"; Flags: unchecked
Name: "startup"; Description: "Запускать Skydive при входе в Windows"; GroupDescription: "Фоновый режим"; Flags: unchecked

[Dirs]
Name: "{app}\Models"
[Files]
Source: "..\work\MicrosoftEdgeWebview2Setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Tasks: webview; Check: NeedWebView
Source: "..\dist\3.5.10\app\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "guide.txt"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{userdesktop}\Skydive Local"; Filename: "{app}\Skydive.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Skydive.exe"; Tasks: desktopicon; Check: StandardInstall
Name: "{userprograms}\Skydive Local"; Filename: "{app}\Skydive.exe"; WorkingDir: "{app}"; Tasks: startmenu; Check: StandardInstall
Name: "{userprograms}\Sky — диагностика"; Filename: "{app}\Skydive.exe"; Parameters: "--safe"; WorkingDir: "{app}"; Tasks: startmenu; Check: StandardInstall
Name: "{userdesktop}\Sky Link"; Filename: "{app}\Skydive.exe"; Parameters: "--settings"; WorkingDir: "{app}"; Check: HasSkyLink
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Skydive Local"; ValueData: """{app}\Skydive.exe"" --startup"; Flags: uninsdeletevalue; Tasks: startup; Check: StandardInstall
[Run]
Filename: "{tmp}\MicrosoftEdgeWebview2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Устанавливаю Microsoft WebView2 для магазинов…"; Tasks: webview; Check: NeedWebView; Flags: runhidden waituntilterminated
Filename: "{tmp}\OllamaSetup.exe"; Parameters: "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES"; StatusMsg: "Устанавливаю Ollama…"; Tasks: models; Check: FetchOllama; Flags: skipifdoesntexist waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--prepare-models"; StatusMsg: "Проверяю локальные модели Qwen…"; Tasks: models; Check: HaveOllama; Flags: waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--prepare-media"; StatusMsg: "Настраиваю редактор фото и видео…"; Tasks: media; Check: InteractiveInstall; Flags: waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--prepare-art"; StatusMsg: "Настраиваю рисование…"; Tasks: illustrator; Check: InteractiveInstall; Flags: waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--installed"; WorkingDir: "{app}"; Description: "Запустить Skydive Local"; Check: StandardInstall; Flags: nowait postinstall skipifsilent
[UninstallRun]
Filename: "{app}\Skydive.exe"; Parameters: "--disable-sky-link"; Flags: runhidden waituntilterminated skipifdoesntexist
Filename: "{app}\Skydive.exe"; Parameters: "--exit"; Flags: runhidden waituntilterminated skipifdoesntexist

[Code]
var
  OldLink, StableLink: String;
  OldLinkOwned: Boolean;

function StandardInstall: Boolean;
begin
  Result := ExpandConstant('{param:PORTABLE|0}') <> '1';
end;

function InteractiveInstall: Boolean;
begin
  Result := StandardInstall and not WizardSilent;
end;

function IsSkyShortcut(const Filename: String): Boolean;
var Wsh, Link: Variant; Target, TrialExe: String;
begin
  Result := False;
  if not FileExists(Filename) then Exit;
  try
    Wsh := CreateOleObject('WScript.Shell');
    Link := Wsh.CreateShortcut(Filename);
    Target := Link.TargetPath;
    TrialExe := ExpandConstant('{localappdata}\SkydiveLocal\Sky35\app\Skydive.exe');
    Result := (CompareText(Target, TrialExe) = 0) or
              (CompareText(Target, ExpandConstant('{app}\Skydive.exe')) = 0) or
              (CompareText(Target, ExpandConstant('{localappdata}\SkydiveLocal\Sky\Skydive.exe')) = 0);
  except
    Log('Could not inspect a shortcut. Keeping it unchanged.');
  end;
end;

function HasSkyLink: Boolean;
begin
  Result := StandardInstall and (IsSkyShortcut(StableLink) or
            (OldLinkOwned and not FileExists(StableLink)));
end;

function NeedWebView: Boolean;
var Ver: String;
begin
  Result := InteractiveInstall and
            not (RegQueryStringValue(HKLM32, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Ver) and (Ver <> '') and (Ver <> '0.0.0.0')) and
            not (RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Ver) and (Ver <> '') and (Ver <> '0.0.0.0'));
end;

function HaveOllama: Boolean;
begin
  Result := InteractiveInstall and (FileExists(ExpandConstant('{localappdata}\Programs\Ollama\ollama.exe')) or
            FileExists(ExpandConstant('{commonpf}\Ollama\ollama.exe')));
end;

function FetchOllama: Boolean;
var Page: TDownloadWizardPage;
begin
  Result := False;
  if not InteractiveInstall or not WizardIsTaskSelected('models') or HaveOllama then Exit;
  Page := CreateDownloadPage('Дополнительные модели', 'Загрузка Ollama. Можно пропустить, Sky уже установлен.', nil);
  Page.Add('https://github.com/ollama/ollama/releases/download/v0.40.25/OllamaSetup.exe',
    'OllamaSetup.exe', '60604424688d1f4faf091db6fc83b7c995124f2f5880ef49385108cd8fad2489');
  Page.Show;
  try
    try
      Page.Download;
      Result := True;
    except
      Log('Optional Ollama: ' + GetExceptionMessage);
      if not Page.AbortedByUser then
        MsgBox('Sky установлен. Не удалось загрузить Ollama. Повторить можно через установщик.', mbInformation, MB_OK);
    end;
  finally
    Page.Hide;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer; Exe: String; Found: TFindRec;
begin
  Result := '';
  Exe := ExpandConstant('{app}\Skydive.exe');
  if not StandardInstall then begin
    if (ExpandConstant('{param:DIR|}') = '') then
      Result := 'Для автономной копии укажи пустую папку через /DIR.'
    else if FindFirst(ExpandConstant('{app}\*'), Found) then begin
      try
        repeat
          if (Found.Name <> '.') and (Found.Name <> '..') then begin
            Result := 'Выбери пустую папку для автономной копии.';
            Break;
          end;
        until not FindNext(Found);
      finally
        FindClose(Found);
      end;
    end;
    Exit;
  end;
  if FileExists(ExpandConstant('{app}\trial.flag')) then begin
    Result := 'Пробная копия Sky находится в этой папке. Выбери папку основной установки.';
    Exit;
  end;
  OldLink := ExpandConstant('{userdesktop}\Sky Link 3.5.lnk');
  StableLink := ExpandConstant('{userdesktop}\Sky Link.lnk');
  OldLinkOwned := IsSkyShortcut(OldLink);
  if FileExists(Exe) and CheckForMutexes('Local\Skydive.Local.v2') then
    if not Exec(Exe,'--exit','',SW_HIDE,ewWaitUntilTerminated,Code) or (Code <> 0) then
      Result := 'Закрой Skydive через меню в трее и повтори установку.';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var CheckCode: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  CheckCode := -1;
  if not Exec(ExpandConstant('{app}\Skydive.exe'), '--check-install', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, CheckCode) or (CheckCode <> 0) then begin
    Log(Format('Sky startup check failed: %d', [CheckCode]));
    RaiseException(Format('Windows не смогла выполнить проверку Sky (код %d). Проверь целостность файла или используй пакет MSI. Журнал: %s', [CheckCode, ExpandConstant('{log}')]));
  end;
  Log('Sky runtime and installed files verified');
  if not StandardInstall then begin
    if not SaveStringToFile(ExpandConstant('{app}\trial.flag'), '{#SetupSetting("AppVersion")}', False) then
      RaiseException('Не удалось создать профиль пробной версии.');
  end else if OldLinkOwned and IsSkyShortcut(OldLink) and IsSkyShortcut(StableLink) then
    DeleteFile(OldLink);
end;
