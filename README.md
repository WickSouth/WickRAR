<p align="center">
  <img src="docs/icone.png" width="96" alt="Ícone do WickRAR">
</p>

<h1 align="center">WickRAR</h1>

<p align="center">
  Compactador de arquivos para Windows, simples e gratuito — criado por <b>WickSouth</b>.<br>
  Abre RAR, ZIP, 7Z, ISO e muitos outros. Cria RAR, 7Z, ZIP e TAR, com senha e divisão em partes.
</p>

<p align="center">
  <a href="https://github.com/WickSouth/WickRAR/releases/latest"><b>⬇️ Baixar o instalador</b></a>
</p>

![WickRAR com um arquivo RAR aberto](docs/arquivo-aberto.png)

## Recursos

- **Abre e extrai:** RAR (inclusive RAR5, com senha e em várias partes), ZIP, 7Z, TAR, GZ, BZ2, XZ, LZ, ISO, CAB, WIM, ARJ, LZH, volumes `.001` e outros.
- **Cria:** RAR, 7Z, ZIP, TAR.GZ, TAR.BZ2, TAR.LZ e TAR.
- **Senha:** AES-256, com opção de esconder também os nomes dos arquivos (RAR e 7Z).
- **Divisão em volumes:** 100 MB, 700 MB (CD), 4 GB (FAT32), DVD ou tamanho personalizado.
- **Arquivo sólido** e **registro de recuperação** (RAR).
- **Testar arquivo:** verifica a integridade (CRC) de tudo que está dentro.
- **Navegação:** entre nas pastas do arquivo, abra um item com duplo clique e extraia só o que estiver selecionado.
- **Arrastar e soltar:** solte um arquivo compactado para abrir, ou arquivos e pastas para compactar.
- **Integração com o Windows:** "Extrair aqui", "Extrair para pasta", "Abrir com WickRAR" e "Adicionar ao WickRAR..." no botão direito, além de "Enviar para → WickRAR".
- **Seguro:** bloqueia arquivos maliciosos que tentam gravar fora da pasta escolhida ("zip slip") e pergunta antes de substituir arquivos que já existem.

| Tela inicial | Criar arquivo |
|---|---|
| ![Tela inicial](docs/tela-inicial.png) | ![Nome e parâmetros do arquivo](docs/novo-arquivo.png) |

## Instalação

1. Baixe o `WickRAR-x.y.z-Setup.exe` na página de [Releases](https://github.com/WickSouth/WickRAR/releases/latest).
2. Execute e siga os passos. Não precisa de administrador e não precisa instalar o .NET, que já vem junto.

> **Aviso do Windows SmartScreen:** o instalador ainda não tem assinatura digital, então o Windows pode
> mostrar "O Windows protegeu o computador". Clique em **Mais informações → Executar assim mesmo**.
> Se quiser conferir que o arquivo é o original, compare o SHA-256 com o que está publicado na Release.

**Requisitos:** Windows 10 ou 11 (64 bits).

**Opcional:**
- [7-Zip](https://7-zip.org) (gratuito) — para **criar** `.7z` e ZIP com senha, e para abrir ISO, CAB, WIM e outros formatos extras.
- [WinRAR](https://www.win-rar.com) — para **criar** `.rar`. O formato RAR é proprietário e só o WinRAR pode
  criá-lo; o WickRAR usa o WinRAR que já estiver instalado. O WinRAR tem licença própria (é pago após o período de avaliação).
  **Abrir/extrair** RAR não precisa do WinRAR.

O WickRAR detecta essas ferramentas sozinho; formatos indisponíveis aparecem desativados.

## Compilar a partir do código

Requisitos: [.NET SDK 10](https://dotnet.microsoft.com/download) e, para o instalador, [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
# rodar o programa
dotnet run --project src/WickRAR

# testes do motor (usa WinRAR e 7-Zip, se instalados)
dotnet run --project tests/EngineTests

# gerar o instalador em dist\
powershell -ExecutionPolicy Bypass -File build-installer.ps1
```

### Estrutura

```
src/WickRAR/            aplicativo (WPF / .NET 10)
  ArchiveService.cs     ler, extrair, testar e criar arquivos
  SevenZipBackend.cs    ponte com o 7-Zip (formatos extras, .7z, ZIP com senha)
  RarBackend.cs         ponte com o WinRAR (criar .rar)
  ShellIntegration.cs   menu do botão direito do Windows
tests/EngineTests/      testes do motor
installer/WickRAR.iss   instalador (Inno Setup)
```

### Linha de comando

```
WickRAR.exe arquivo.rar               abre o arquivo
WickRAR.exe --add itens...            abre a tela "criar arquivo" com esses itens
WickRAR.exe --extract-here arquivo    extrai na mesma pasta
WickRAR.exe --extract-folder arquivo  extrai para a pasta "nome\"
```

## Licença

[MIT](LICENSE.txt) — Copyright (c) 2026 **WickSouth** ([tradução em português](LICENCA-pt-BR.txt)).
Componentes de terceiros e suas licenças estão em [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

O WickRAR é um projeto independente. Ele **não é afiliado** ao WinRAR, à RARLAB/win.rar GmbH nem ao 7-Zip, e não
contém código desses programas. RAR e WinRAR são marcas registradas de seus respectivos donos.
