; Instalador do WickRAR — gerado com Inno Setup 6
; Copyright (c) 2026 WickSouth — Licença MIT
; Para gerar: execute build-installer.ps1 na pasta raiz do projeto.

#ifndef AppVersion
  #define AppVersion "1.2.0"
#endif
#ifndef CertThumb
  #define CertThumb ""
#endif
#define AppName "WickRAR"
#define AppPublisher "WickSouth"
#define AppExe "WickRAR.exe"
#define BuildDir "..\build"
#define PackageName "WickSouth.WickRAR"

[Setup]
AppId={{D56256EF-FE6D-4C3B-97AB-C7CA631821E9}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppCopyright=Copyright (c) 2026 WickSouth
AppComments=Compactador de arquivos criado por WickSouth
VersionInfoVersion={#AppVersion}
VersionInfoCompany={#AppPublisher}
VersionInfoDescription=Instalador do {#AppName}
VersionInfoCopyright=Copyright (c) 2026 WickSouth
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
LicenseFile={#BuildDir}\LICENSE.txt
OutputDir=..\dist
OutputBaseFilename=WickRAR-{#AppVersion}-Setup
SetupIconFile=..\src\WickRAR\Assets\WickRAR.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName} {#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; Instala só para o usuário atual (sem pedir administrador), com opção de instalar para todos.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
ChangesAssociations=yes
; Sempre mostra as opções de integração marcadas, mesmo ao atualizar.
UsePreviousTasks=no

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "win11menu"; Description: "Mostrar o WickRAR direto no menu do botão direito do Windows 11 (pede permissão de administrador uma vez)"; GroupDescription: "Integração com o Windows:"; Check: IsWindows11
Name: "integrate"; Description: "Adicionar ao menu clássico (""Mostrar mais opções"")"; GroupDescription: "Integração com o Windows:"
Name: "sendto"; Description: "Adicionar em ""Enviar para"" (compactar vários itens de uma vez)"; GroupDescription: "Integração com o Windows:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#BuildDir}\app\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\app\WickRARShell.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\app\WickRAR.msix"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\app\WickRAR.cer"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Compactador de arquivos"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{usersendto}\{#AppName}"; Filename: "{app}\{#AppExe}"; Parameters: "--add"; Comment: "Compactar com o WickRAR"; Tasks: sendto

[Run]
; 1) Confia no certificado do WickRAR (só a parte pública) — precisa de administrador, só na primeira vez.
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Import-Certificate -FilePath '{app}\WickRAR.cer' -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null"""; Verb: "runas"; StatusMsg: "Autorizando o menu do Windows 11..."; Flags: shellexec runhidden waituntilterminated; Tasks: win11menu; Check: not CertTrusted
; 2) Registra o pacote do menu do Windows 11 para o usuário.
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""try {{ Add-AppxPackage -Path '{app}\WickRAR.msix' -ExternalLocation '{app}' -ForceUpdateFromAnyVersion -ErrorAction Stop } catch {{ $_ | Out-File -FilePath ($env:TEMP + '\WickRAR-menu-win11.log'); exit 1 }"""; StatusMsg: "Adicionando o WickRAR ao menu do Windows 11..."; Flags: runhidden waituntilterminated runasoriginaluser; Tasks: win11menu
; 3) Menu clássico.
Filename: "{app}\{#AppExe}"; Parameters: "--integrate"; StatusMsg: "Integrando ao Windows..."; Flags: runasoriginaluser waituntilterminated; Tasks: integrate
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""{code:CleanupCommand}"""; Flags: runhidden waituntilterminated; RunOnceId: "RemoverMenuWin11"
Filename: "{app}\{#AppExe}"; Parameters: "--unintegrate"; Flags: runhidden waituntilterminated; RunOnceId: "RemoverIntegracao"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\WickRAR"

[Code]
function IsWindows11: Boolean;
var
  Version: TWindowsVersion;
begin
  GetWindowsVersionEx(Version);
  Result := Version.Build >= 22000;
end;

function CertTrusted: Boolean;
var
  Code: Integer;
begin
  Result := False;
  if '{#CertThumb}' = '' then exit;
  if Exec('powershell.exe', '-NoProfile -Command "if (Test-Path Cert:\LocalMachine\TrustedPeople\{#CertThumb}) { exit 0 } else { exit 1 }"',
          '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := Code = 0;
end;

{ Remove o pacote do menu e fecha o processo do Explorer que segura a DLL (o Windows o reabre quando precisar). }
function CleanupCommand(Param: String): String;
begin
  Result := 'Get-AppxPackage {#PackageName} | Remove-AppxPackage -ErrorAction SilentlyContinue; ' +
            'Get-Process dllhost -ErrorAction SilentlyContinue | Where-Object { $_.Modules.FileName -like ''*\WickRARShell.dll'' } | Stop-Process -Force';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  { Ao atualizar: libera a WickRARShell.dll antiga para poder substituí-la. }
  Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -Command "' + CleanupCommand('') + '"',
       '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;
