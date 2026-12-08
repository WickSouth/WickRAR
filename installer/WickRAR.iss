; Instalador do WickRAR — gerado com Inno Setup 6
; Copyright (c) 2026 WickSouth — Licença MIT
; Para gerar: execute build-installer.ps1 na pasta raiz do projeto.

#ifndef AppVersion
  #define AppVersion "1.1.0"
#endif
#define AppName "WickRAR"
#define AppPublisher "WickSouth"
#define AppExe "WickRAR.exe"
#define BuildDir "..\build"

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

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "integrate"; Description: "Adicionar ao menu do botão direito (Extrair aqui, Extrair para pasta, Adicionar ao WickRAR...)"; GroupDescription: "Integração com o Windows:"
Name: "sendto"; Description: "Adicionar em ""Enviar para"" (compactar vários itens de uma vez)"; GroupDescription: "Integração com o Windows:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#BuildDir}\app\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Compactador de arquivos"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{usersendto}\{#AppName}"; Filename: "{app}\{#AppExe}"; Parameters: "--add"; Comment: "Compactar com o WickRAR"; Tasks: sendto

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "--integrate"; StatusMsg: "Integrando ao Windows..."; Flags: runasoriginaluser waituntilterminated; Tasks: integrate
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--unintegrate"; Flags: runhidden waituntilterminated; RunOnceId: "RemoverIntegracao"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\WickRAR"
