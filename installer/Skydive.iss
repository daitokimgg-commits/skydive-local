#define Base "https://github.com/k2-fsa/sherpa-onnx/releases/download/"
#define Giga "sherpa-onnx-nemo-ctc-punct-giga-am-v3-russian-2025-12-16"
[Setup]
AppId=Skydive.Local.Public.2
AppName=Skydive Local
AppVersion=3.5.0
AppPublisher=Skydive Local
DefaultDirName={localappdata}\SkydiveLocal\Sky
DefaultGroupName=Skydive Local
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=no
UsePreviousTasks=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupIconFile=..\Skydive\Sky.ico
UninstallDisplayIcon={app}\Skydive.exe
WizardStyle=modern
OutputDir=..\dist\3.5.0
OutputBaseFilename=Skydive Setup
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
ExtraDiskSpaceRequired=310000000
ShowLanguageDialog=no
DisableWelcomePage=no
InfoBeforeFile=guide.txt
[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык Skydive Local на рабочем столе"; GroupDescription: "Ярлыки"
Name: "startmenu"; Description: "Добавить в меню «Пуск»"; GroupDescription: "Ярлыки"
Name: "models"; Description: "Диалог и зрение (Ollama и Qwen, до 7 ГБ, если ещё не установлены)"; GroupDescription: "Локальный ИИ"
Name: "media"; Description: "Фото и видео · FFmpeg 9.1 (114 МБ)"; GroupDescription: "Редакторы"
Name: "illustrator"; Description: "Рисование Z-Image Turbo (6,8 ГБ, видеокарта Vulkan)"; GroupDescription: "Локальный ИИ"
Name: "startup"; Description: "Запускать Skydive при входе в Windows"; GroupDescription: "Фоновый режим"; Flags: unchecked

[Dirs]
Name: "{app}\Models"
[Files]
Source: "..\work\MicrosoftEdgeWebview2Setup.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedWebView
Source: "..\dist\3.5.0\app\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "guide.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "https://github.com/ollama/ollama/releases/download/v0.40.25/OllamaSetup.exe"; DestDir: "{tmp}"; DestName: "OllamaSetup.exe"; ExternalSize: 2108669680; Hash: "60604424688d1f4faf091db6fc83b7c995124f2f5880ef49385108cd8fad2489"; Flags: external download ignoreversion deleteafterinstall; Tasks: models; Check: NeedOllama
Source: "{#Base}asr-models/{#Giga}.tar.bz2"; DestDir: "{tmp}"; DestName: "giga.tar.bz2"; ExternalSize: 163282594; Hash: "20e41e160efa6f2460a7ef6554cdbbb9e8fffb2b92e6bc708e9406bd8b9256ea"; Flags: external download ignoreversion deleteafterinstall; Check: NeedGiga; AfterInstall: UnpackGiga
Source: "{#Base}asr-models/silero_vad_v5.onnx"; DestDir: "{app}\Models"; DestName: "silero.onnx"; ExternalSize: 2313101; Hash: "6b99cbfd39246b6706f98ec13c7c50c6b299181f2474fa05cbc8046acc274396"; Flags: external download ignoreversion; Check: NeedSilero
Source: "{#Base}speaker-recongition-models/wespeaker_en_voxceleb_resnet34_LM.onnx"; DestDir: "{app}\Models"; DestName: "speaker.onnx"; ExternalSize: 26530589; Hash: "ce2c5db3fb2c438f1d58de35577c951bc27ea0d41ef74968de4a480a1a59e39b"; Flags: external download ignoreversion; Check: NeedSpeaker
[Icons]
Name: "{userdesktop}\Skydive Local"; Filename: "{app}\Skydive.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Skydive.exe"; Tasks: desktopicon
Name: "{userprograms}\Skydive Local"; Filename: "{app}\Skydive.exe"; WorkingDir: "{app}"; Tasks: startmenu
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Skydive Local"; ValueData: """{app}\Skydive.exe"" --startup"; Flags: uninsdeletevalue; Tasks: startup
[Run]
Filename: "{tmp}\MicrosoftEdgeWebview2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Устанавливаю Microsoft WebView2 для магазинов…"; Check: NeedWebView; Flags: runhidden waituntilterminated
Filename: "{tmp}\OllamaSetup.exe"; Parameters: "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES"; StatusMsg: "Устанавливаю Ollama…"; Tasks: models; Check: NeedOllama; Flags: skipifdoesntexist waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--prepare-models"; StatusMsg: "Проверяю локальные модели Qwen…"; Tasks: models; Flags: waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--prepare-media"; StatusMsg: "Настраиваю редактор фото и видео…"; Tasks: media; Flags: waituntilterminated
Filename: "{app}\Skydive.exe"; Parameters: "--prepare-art"; StatusMsg: "Настраиваю рисование…"; Tasks: illustrator; Flags: waituntilterminated
Filename: "{app}\Skydive.exe"; Description: "Запустить Skydive Local"; Flags: nowait postinstall skipifsilent
[UninstallRun]
Filename: "{app}\Skydive.exe"; Parameters: "--disable-sky-link"; Flags: runhidden waituntilterminated skipifdoesntexist
Filename: "{app}\Skydive.exe"; Parameters: "--exit"; Flags: runhidden waituntilterminated skipifdoesntexist
[UninstallDelete]
Type: files; Name: "{app}\Models\model.int8.onnx"
Type: files; Name: "{app}\Models\tokens.txt"
Type: files; Name: "{app}\Models\silero.onnx"
Type: files; Name: "{app}\Models\speaker.onnx"
Type: dirifempty; Name: "{app}\Models"

[Code]
function NeedWebView: Boolean;
var Ver: String;
begin
  Result := not (RegQueryStringValue(HKLM32, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Ver) and (Ver <> '') and (Ver <> '0.0.0.0')) and
            not (RegQueryStringValue(HKCU, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Ver) and (Ver <> '') and (Ver <> '0.0.0.0'));
end;
function NeedOllama: Boolean;
begin
  Result := not FileExists(ExpandConstant('{localappdata}\Programs\Ollama\ollama.exe')) and
            not FileExists(ExpandConstant('{commonpf}\Ollama\ollama.exe'));
end;
function ModelValid(Name, Digest: String): Boolean;
var P: String;
begin
  P := ExpandConstant('{app}\Models\') + Name;
  Result := FileExists(P);
  if Result then Result := CompareText(GetSHA256OfFile(P),Digest)=0;
end;
function NeedGiga: Boolean;
begin
  Result := (not ModelValid('model.int8.onnx','d5fea8df94263c285e54b21e5774b707c707192d3bdbeffd7b1eb07fb6743b35')) or
            (not ModelValid('tokens.txt','142de7570b3de5b3035ce111a89c228e80e6085273731d944093ddf24fa539cd'));
end;
function NeedSilero: Boolean;
begin
  Result := not ModelValid('silero.onnx','6b99cbfd39246b6706f98ec13c7c50c6b299181f2474fa05cbc8046acc274396');
end;
function NeedSpeaker: Boolean;
begin
  Result := not ModelValid('speaker.onnx','ce2c5db3fb2c438f1d58de35577c951bc27ea0d41ef74968de4a480a1a59e39b');
end;
procedure UnpackGiga();
var Code: Integer;
begin
  WizardForm.StatusLabel.Caption := 'Распаковываю GigaAM v3…';
  ForceDirectories(ExpandConstant('{app}\Models'));
  if not Exec(ExpandConstant('{sys}\tar.exe'),'-xjf "giga.tar.bz2" --strip-components 1 "{#Giga}/model.int8.onnx" "{#Giga}/tokens.txt"',ExpandConstant('{tmp}'),SW_HIDE,ewWaitUntilTerminated,Code) then
    RaiseException('Не удалось запустить tar.exe из Windows.');
  if Code = 0 then begin
    FileCopy(ExpandConstant('{tmp}\model.int8.onnx'),ExpandConstant('{app}\Models\model.int8.onnx'),False);
    FileCopy(ExpandConstant('{tmp}\tokens.txt'),ExpandConstant('{app}\Models\tokens.txt'),False);
  end;
  if (Code <> 0) or NeedGiga then RaiseException('Голосовая модель не прошла проверку. Повтори установку.');
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer; Exe: String;
begin
  Result := '';
  Exe := ExpandConstant('{app}\Skydive.exe');
  if FileExists(Exe) then
    if not Exec(Exe,'--exit','',SW_HIDE,ewWaitUntilTerminated,Code) then
      Result := 'Закрой Skydive через меню в трее и повтори установку.';
end;
