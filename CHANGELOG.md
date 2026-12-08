# Histórico de versões

## 1.2.0 — 2026-12-07
- **Novo:** WickRAR no menu do botão direito do **Windows 11** (sem precisar de "Mostrar mais opções"), com
  submenu: Abrir com WickRAR, Extrair aqui, Extrair para pasta com o nome do arquivo, Adicionar ao arquivo...
  Funciona com vários itens selecionados de uma vez.
- O instalador ganhou a opção do menu do Windows 11 (pede permissão de administrador uma vez para confiar no
  certificado do WickRAR) e agora sempre mostra as opções de integração marcadas, inclusive ao atualizar.
- Testes do motor pulam automaticamente o que depende do WinRAR ou do 7-Zip quando eles não estão instalados.

## 1.1.0 — 2026-12-07
- Criar **RAR** (usando o WinRAR instalado), **7Z** e **ZIP com senha AES-256** (usando o 7-Zip), além de ZIP,
  TAR.GZ, TAR.BZ2, TAR.LZ e TAR.
- Senha com opção de esconder os nomes, divisão em volumes, arquivo sólido e registro de recuperação.
- Abre formatos extras via 7-Zip: ISO, CAB, WIM, ARJ, LZH, volumes `.001` e outros.
- Instalador (Inno Setup) em português, licença MIT (c) WickSouth, avisos de terceiros.
- Correção: nomes com acentos em arquivos ZIP.

## 1.0.0
- Primeira versão (uso local): abrir, extrair, testar e navegar em RAR, ZIP, 7Z e TAR; criar ZIP e TAR;
  arrastar e soltar; integração com o menu clássico do Windows.
