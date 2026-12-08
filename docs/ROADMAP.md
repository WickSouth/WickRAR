# WickRAR — Roadmap de features

Lista de ideias para as próximas versões, com **onde mexer** em cada uma. Marque com `[x]` ao concluir e registre no
`CHANGELOG.md`. Prioridade sugerida: ⭐ = alta, ◽ = média, · = baixa.

## Arquivos e compactação

- [ ] ⭐ **Adicionar arquivos a um arquivo existente** (arrastar para dentro do arquivo aberto, como no WinRAR)
  - ZIP: SharpCompress `ZipArchive.OpenArchive(...)` + `AddEntry` + `SaveTo` (gravar em temporário e trocar).
  - 7Z/RAR: `7z a arquivo.7z itens` / `Rar.exe a arquivo.rar itens` (as ferramentas já acrescentam por padrão).
  - UI: `MainWindow.Window_Drop` hoje cria um arquivo novo; quando houver arquivo aberto, perguntar "adicionar a este?".
- [ ] ⭐ **Excluir itens de dentro do arquivo** (botão "Excluir" + tecla Delete)
  - 7Z/ZIP: `7z d arquivo -i@lista`; RAR: `Rar.exe d`; TAR: recriar sem os itens.
  - Novo método em `SevenZipBackend`/`RarBackend` + `ArchiveService.Delete`.
- [ ] ◽ **Renomear item dentro do arquivo** — `7z rn arquivo antigo novo` (ZIP/7Z); RAR: `Rar.exe rn`.
- [ ] ◽ **Testar após compactar** e **excluir originais após compactar** (checkboxes em `CreateArchiveWindow`;
  excluir só se o teste passar; pedir confirmação).
- [ ] ◽ **Arquivo autoextraível (SFX .exe)** — 7-Zip: `7z a -sfx7z.sfx`; RAR: `Rar.exe a -sfx`.
  Novo formato em `FormatInfo.All` (extensão `.exe`).
- [ ] ◽ **Comentário do arquivo** (ZIP: `ZipWriterOptions.ArchiveComment`; RAR: `Rar.exe c`) e mostrar no "Info".
- [ ] · **Reparar arquivo RAR** — `Rar.exe r` (só com registro de recuperação). Botão "Reparar" no menu Opções.
- [ ] · **Converter formato** (ex.: RAR → 7Z): extrair para temporário + criar com `ArchiveService.Create`.
- [ ] · Criar **TAR.XZ / TAR.ZST** via 7-Zip (`7z a -ttar` para stdout | `7z a -txz -si`).

## Interface

- [ ] ⭐ **Tema escuro** automático (seguir o Windows). Cores estão centralizadas em `App.xaml` (`*Brush`);
  criar um segundo ResourceDictionary e trocar conforme
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`.
- [ ] ⭐ **Associar arquivos** (.rar/.zip/.7z abrem no WickRAR com duplo clique) — opção desmarcada no instalador
  (`[Registry]` em `installer/WickRAR.iss` com ProgID `WickRAR.Archive`) + opção em Opções.
- [ ] ◽ **Instância única**: abrir vários arquivos pelo Explorer na mesma janela/abas (Mutex + named pipe em `App.xaml.cs`).
- [ ] ◽ **Pesquisar dentro do arquivo** (caixa de busca filtrando `_summary.Entries` em `MainWindow.Refresh`).
- [ ] ◽ **Pré-visualização** de texto/imagem num painel lateral (extrair o item para memória/temporário).
- [ ] · **Arrastar itens do WickRAR para o Explorer** (extrair para temporário + `DataObject` com `FileDrop`).
- [ ] · Histórico de arquivos recentes (guardar em `Settings`).
- [ ] · Interface em inglês (mover textos para `.resx`).

## Menu do botão direito (Windows 11)

- [ ] ⭐ **"Adicionar a \"nome.zip\""** direto, sem abrir a tela (nova `Action` em `shell/WickRARShell.cpp` +
  nova opção de linha de comando, ex.: `--add-quick zip itens...`, tratada em `App.xaml.cs`).
- [ ] ◽ **"Extrair para..."** (escolher pasta) e **"Testar"** no submenu.
- [ ] · Ícones nos subitens (`SubCommand::GetIcon` — hoje só o item raiz tem ícone).
- Lembrete: qualquer mudança na DLL exige rodar `build-installer.ps1` (recompila, empacota e assina) e reinstalar.

## Distribuição e qualidade

- [ ] ⭐ **Verificar atualizações** ao abrir (GitHub API `repos/WickSouth/WickRAR/releases/latest`, comparar com
  `Assembly.GetName().Version`, mostrar aviso com link). Sem baixar nada automaticamente.
- [ ] ◽ **GitHub Actions**: compilar e rodar `tests/EngineTests` a cada push (runner `windows-latest`; instalar 7-Zip
  com `choco`/`winget`). Gerar o instalador no CI exigiria o certificado como *secret* — avaliar com o usuário.
- [ ] ◽ **Assinatura de código real** (certificado comprado ou Azure Trusted Signing) para tirar o aviso do
  SmartScreen e não precisar confiar no certificado autoassinado.
- [ ] · Publicar no **winget** (`winget-pkgs`) depois de ter assinatura.
- [ ] · Testes de UI / testes unitários com xUnit para `ArchiveService` (hoje os testes são um console).

## Feito
- [x] 1.0 — abrir/extrair/testar RAR, ZIP, 7Z, TAR; criar ZIP/TAR; interface; integração clássica.
- [x] 1.1 — criar RAR (via WinRAR) e 7Z/ZIP com senha (via 7-Zip); volumes; sólido; recuperação; instalador; licença MIT.
- [x] 1.2 — menu do botão direito do Windows 11 (DLL + pacote assinado).
