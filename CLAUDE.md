# CLAUDE.md — contexto do projeto WickRAR

Leia isto antes de mexer no projeto. Escrito para o próximo chat/agente entender o que já foi feito.

## O que é

**WickRAR** é um compactador de arquivos para Windows (estilo WinRAR), **feito do zero** por WickSouth
(com ajuda do Claude). Código aberto, licença **MIT**, Copyright (c) 2026 WickSouth.

- Repositório público: https://github.com/WickSouth/WickRAR (branch `main`)
- Releases com instalador: https://github.com/WickSouth/WickRAR/releases
- Versão atual: **1.2.0** (`<Version>` em `src/WickRAR/WickRAR.csproj`)
- Idioma da interface, do código (comentários) e da documentação: **português do Brasil**.
- O usuário (WickSouth) conversa em português e não é desenvolvedor experiente: explique de forma simples.

### Regras importantes (decididas com o usuário)
- **Nunca** fazer engenharia reversa do WinRAR nem copiar código/visual dele (o usuário pediu "clonar com REA"
  no começo e isso foi recusado). O WickRAR é original; só a *ideia* de uso é parecida.
- O formato RAR é proprietário: o WickRAR só **cria** `.rar` chamando o `Rar.exe` do WinRAR **já instalado** pelo
  usuário (nunca redistribuir Rar.exe). Abrir/extrair RAR não precisa do WinRAR.
- Commits usam o e-mail anônimo `166731737+WickSouth@users.noreply.github.com` (configurado só neste repositório,
  `git config user.email`). **Não** use o Gmail pessoal do usuário.
- Nada de dados pessoais em capturas de tela publicadas (já aconteceu de uma captura pegar o Explorer do usuário).
- **Não automatizar mouse/teclado na área de trabalho do usuário**: um clique simulado caiu no terminal dele e colou
  a área de transferência no prompt. Para testar UI, peça ao usuário ou capture só a janela do WickRAR já em primeiro plano.
- Publicar no GitHub (push/release) é ação externa: confirme com o usuário antes. Force push foi bloqueado pelas
  regras de segurança (o 1º commit tem um BOM invisível no título — só estético, deixado assim).

## Estrutura

```
src/WickRAR/                 App WPF (.NET 10, net10.0-windows)
  App.xaml(.cs)              estilos globais (cores roxas, botões) + linha de comando
  MainWindow.xaml(.cs)       janela principal: barra de ferramentas, lista, navegação, extrair/testar/ver/info
  CreateArchiveWindow.*      tela "Nome e parâmetros do arquivo" (formato, compressão, volumes, senha, opções)
  PasswordWindow.*           pedido de senha
  ArchiveService.cs          MOTOR: ler/extrair/testar/criar; FormatInfo (o que cada formato suporta); CreateOptions
  SevenZipBackend.cs         ponte com 7z.exe (listar -slt, extrair, testar, criar .7z/.zip com senha)
  RarBackend.cs              ponte com Rar.exe (criar .rar)
  ExternalTools.cs           localiza Rar.exe/7z.exe (registro + Program Files) e executa lendo o progresso (%)
  ShellIntegration.cs        menu CLÁSSICO do botão direito (HKCU\Software\Classes), "Enviar para", Menu Iniciar
  Settings.cs                preferências em %APPDATA%\WickRAR\settings.json (último formato etc.)
  ArchiveItem.cs             linha da lista (ícone, tamanho formatado)
  Assets/WickRAR.ico|png     ícone (gerado por script; quadrado roxo, "W" branco, zíper dourado)
shell/                       MENU DO WINDOWS 11 (menu novo, sem "Mostrar mais opções")
  WickRARShell.cpp/.def      DLL C++ (WRL) com IExplorerCommand: item "WickRAR ▸" + submenu
  package/AppxManifest.xml   pacote "sparse" (identidade) que registra a DLL; {VERSION} preenchido no build
  package/Assets/            logos exigidos pelo pacote
  WickRAR.cer                parte PÚBLICA do certificado CN=WickSouth (vai no instalador)
installer/WickRAR.iss        instalador Inno Setup 6 (pt-BR)
tools/criar-certificado.ps1  cria o certificado de assinatura (uma vez por máquina de build)
tests/EngineTests/           testes do motor (console; pula RAR/7z se a ferramenta não estiver instalada)
docs/                        imagens do README + ROADMAP.md
build-installer.ps1          gera tudo: app autossuficiente + DLL + pacote assinado + instalador em dist\
```

## Como o app funciona (resumo técnico)

- **Leitura**: `ArchiveService.Read` → se o 7-Zip existe e a extensão está em `SevenZipFirst` (.rar, .7z, .iso, .001...)
  usa `SevenZipBackend.List`; senão SharpCompress (`ReadNative`); se SharpCompress falhar (sem ser senha) tenta o 7-Zip.
  `ArchiveSummary.ViaSevenZip` diz quem leu — extração e teste usam o mesmo backend.
- **tar.gz/.tgz/.tar.bz2/...** são lidos sequencialmente (`ReaderFactory`), nunca pelo 7-Zip.
- **Extração interna**: `TargetPath` sanitiza nomes e bloqueia "../" (zip slip). Arquivos sólidos/7z são lidos em ordem.
- **Extração via 7-Zip**: extrai para pasta temporária `.wickrar-xxxx` dentro do destino e depois move (permite
  "pular existentes" e extrair a partir de uma subpasta). Seleção via `-i@listfile` + `-scsUTF-8`.
- **Criação**: `ArchiveService.Create(CreateOptions)` → RAR → `RarBackend`; 7Z ou ZIP com senha/volumes → `SevenZipBackend`;
  resto (ZIP, TAR, TAR.GZ, TAR.BZ2, TAR.LZ) → SharpCompress (`CreateNative`, grava em `.wickrar-tmp` e renomeia).
  Retorna o 1º volume. `ExistingOutputs` lista o que seria sobrescrito (inclui volumes antigos).
- **Senha**: erros de senha são detectados por `ArchiveService.IsPasswordProblem` (tipos CryptographicException ou
  mensagem com password/encrypt). A UI pergunta e tenta de novo.
- **Linha de comando** (App.xaml.cs): `arquivo`, `--add itens...`, `--extract-here arq`, `--extract-folder arq`,
  `--integrate` / `--unintegrate` (sem janela; usados pelo instalador).

### Menu do Windows 11
- `WickRARShell.dll` (C++/WRL, CRT estático `/MT`, sem dependências extras). CLSID `CB2CCBB2-5AE0-4D5B-B31A-040AACD072C4`.
- O item raiz guarda a seleção em `GetState` e monta o submenu em `EnumSubCommands`: Abrir (1 arquivo compactado),
  Extrair aqui / Extrair para pasta (se houver compactados), Adicionar ao arquivo... (sempre). Cada ação só executa
  `WickRAR.exe` (mesma pasta da DLL) com a linha de comando acima.
- Pacote sparse `WickSouth.WickRAR`, Publisher `CN=WickSouth`, registrado com
  `Add-AppxPackage -Path WickRAR.msix -ExternalLocation <pasta do app>`.
- Assinatura: certificado autoassinado `CN=WickSouth` no repositório **Cert:\CurrentUser\My** da máquina do usuário
  (thumbprint `23EE026E27CDA6B7A803FE12D06FDB173C38A6B4`, válido 10 anos). A chave privada **nunca** vai para o Git
  (`*.pfx` no .gitignore). Se for preciso um certificado novo, mantenha o mesmo subject e reexporte `shell/WickRAR.cer`.
- O instalador confia no `.cer` em `Cert:\LocalMachine\TrustedPeople` (pede UAC uma vez) e registra o pacote.
  Na desinstalação/atualização remove o pacote e encerra o `dllhost` que segura a DLL.

## Compilar, testar, gerar instalador

Requisitos na máquina de build: .NET SDK 10, Inno Setup 6 (`%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe`),
Visual Studio com C++ (achado via vswhere), Windows SDK (makeappx/signtool), certificado (tools/criar-certificado.ps1).
Opcionais para testes completos: 7-Zip (`C:\Program Files\7-Zip`) e WinRAR.

```powershell
dotnet build src/WickRAR -c Release                    # compila o app
dotnet run --project tests/EngineTests                 # testes do motor ("TUDO OK" no final)
powershell -ExecutionPolicy Bypass -File build-installer.ps1   # gera dist\WickRAR-<versão>-Setup.exe
```

### Publicar uma versão nova (já feito para 1.1.0 e 1.2.0)
1. Subir `<Version>` no `.csproj` (o `.iss` recebe a versão do script) e atualizar `CHANGELOG.md`.
2. Rodar os testes e o `build-installer.ps1`.
3. Commit (mensagem via arquivo SEM BOM — veja armadilhas) + `git push origin main`.
4. `gh release create vX.Y.Z dist\WickRAR-X.Y.Z-Setup.exe --title "WickRAR X.Y.Z" --notes-file <notas.md>`
   (incluir SHA-256 do Setup nas notas: `Get-FileHash -Algorithm SHA256`).

## Armadilhas já descobertas (não repita)

- **SharpCompress 0.50**: API usa `ArchiveFactory.OpenArchive`, `ReaderFactory.OpenReader`, `WriterFactory.OpenWriter`.
  `CryptographicException` é ambíguo (SharpCompress.Common × System.Security.Cryptography) — qualifique.
  Tar só escreve GZip/BZip2/LZip (não Xz/Zstd). Falha com RAR **criptografado em vários volumes** → por isso RAR vai
  primeiro para o 7-Zip quando ele existe.
- **ZIP e acentos**: é preciso `ArchiveEncoding = new ArchiveEncoding { Default = UTF8, Forced = UTF8 }` no
  `ZipWriterOptions`, senão o flag UTF-8 não é gravado e o Windows mostra "Ã§".
- **WPF + ImplicitUsings** não importa `System.IO` → há `<Using Include="System.IO" />` no csproj.
- **Rar.exe (WinRAR 7)**: NÃO usar `-p-` (vira a senha "-"). Não usar `-r` (arquivos soltos viram máscara recursiva);
  pastas já são recursivas sem `-r`. `-v<n>b` = volumes em bytes. Exit 0/1 = ok.
- **7z.exe**: sempre passar uma senha (usamos `-pWICKRAR-SEM-SENHA` quando não há) para ele nunca travar pedindo
  senha; stdin é fechado. Saída em UTF-8 com `-sccUTF-8`. "Wrong password" na saída = senha errada.
- **Inno Setup**: só `{` precisa ser dobrado (`{{`); `}` não. O `.iss` precisa de BOM UTF-8 (o build-installer.ps1
  regrava com BOM). `UsePreviousTasks=no` para as opções de integração voltarem marcadas.
- **PowerShell 5.1**: `Set-Content -Encoding utf8` grava BOM; `git commit -F -` com here-string não funciona —
  grave a mensagem num arquivo com `UTF8Encoding($false)` e use `git commit -F arquivo`. Evite caracteres
  acentuados dentro de comandos inline do PowerShell (quebra o parser); use `[char]0x00E7` etc.
- **XML**: comentários não podem conter `--` (quebrou um .csproj).
- Existe um repositório git na raiz `C:\` (dono TrustedInstaller) — não mexer; o WickRAR tem `.git` próprio.

## Estado do ambiente do usuário (dez/2026)
- Windows 11 Pro. WickRAR 1.2.0 instalado em `%LOCALAPPDATA%\Programs\WickRAR` com menu do Windows 11 funcionando
  (confirmado pelo usuário), menu clássico e "Enviar para".
- 7-Zip 26.06 e Inno Setup 6.7 instalados via winget. **WinRAR foi desinstalado** pelo usuário (criar RAR fica
  desativado até reinstalar). Visual Studio Community 2022/2026 com C++ e Windows SDK 10.0.26100 presentes.

## Próximos passos
Veja `docs/ROADMAP.md` (lista de features com onde implementar cada uma).
