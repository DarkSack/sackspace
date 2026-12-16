; Wizard de instalación de SackSpace (Inno Setup 6). Lo compila publish.ps1:
;   ISCC.exe installer\SackSpace.iss   ->  dist\SackSpace-Setup-<versión>.exe
; Por usuario y sin admin, en la misma carpeta que ya usaba la instalación a mano,
; así que instalar encima actualiza y conserva los datos (%LOCALAPPDATA%\SackSpace).

#define AppExe "SackSpace.exe"
#define SourceExe AddBackslash(SourcePath) + "..\dist\exe\" + AppExe
#define FullVersion GetVersionNumbersString(SourceExe)
#define AppVersion Copy(FullVersion, 1, RPos(".", FullVersion) - 1)

[Setup]
AppId=SackSpace
AppName=SackSpace
AppVersion={#AppVersion}
AppPublisher=Sackito
VersionInfoVersion={#AppVersion}
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\SackSpace
DefaultGroupName=SackSpace
DisableProgramGroupPage=yes
DisableWelcomePage=no
; Condiciones de uso y privacidad: hay que aceptarlas para seguir.
LicenseFile=LICENCIA.txt
WizardStyle=modern
; Solo pregunta el idioma si Windows no está en español ni en inglés.
ShowLanguageDialog=auto
SetupIconFile=..\src\SackSpace\Assets\sackspace.ico
UninstallDisplayName=SackSpace
UninstallDisplayIcon={app}\{#AppExe}
OutputDir=..\dist
OutputBaseFilename=SackSpace-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Cierra SackSpace si está abierto antes de reemplazar el exe; al final se vuelve a abrir desde [Run].
CloseApplications=force
RestartApplications=no

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[CustomMessages]
es.Autostart=Iniciar SackSpace con Windows
en.Autostart=Start SackSpace with Windows
pt.Autostart=Iniciar o SackSpace com o Windows
es.Options=Opciones:
en.Options=Options:
pt.Options=Opções:
es.DeleteData=¿Borrar también tus espacios, paneles, notas y ajustes de SackSpace?%n%nSi dices que no, se quedan en %1 y vuelven si lo instalas otra vez.
en.DeleteData=Also delete your SackSpace workspaces, panels, notes and settings?%n%nIf you say no, they stay in %1 and come back if you install it again.
pt.DeleteData=Apagar também seus espaços, painéis, notas e configurações do SackSpace?%n%nSe disser que não, ficam em %1 e voltam se você instalar de novo.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "{cm:Autostart}"; GroupDescription: "{cm:Options}"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\SackSpace"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\SackSpace"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; El mismo valor que escribe Ajustes › General de la app (Services/Autostart.cs).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SackSpace"; ValueData: """{app}\{#AppExe}"" --autostart"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,SackSpace}"; Flags: nowait postinstall skipifsilent

[Code]
// Al desinstalar Windows no cierra la app como al instalar, y con el exe abierto no se puede borrar.
function InitializeUninstall(): Boolean;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
  Result := True;
end;

// The app can turn on starting with Windows by itself (Personalizar > General), outside the wizard's task:
// the value goes whatever way it got there. The data is only deleted if the user says so.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'SackSpace');
  RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, 'Software\Classes\AppUserModelId\DarkSack.SackSpace'); // Shell/Toasts.cs
  Data := ExpandConstant('{localappdata}\SackSpace');
  if DirExists(Data) and not UninstallSilent and
     (MsgBox(FmtMessage(CustomMessage('DeleteData'), [Data]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    DelTree(Data, True, True, True);
end;
