# WickRAR - gera o instalador
# Copyright (c) 2026 WickSouth - MIT License
#
# Uso:  powershell -ExecutionPolicy Bypass -File build-installer.ps1
# Resultado: dist\WickRAR-<versao>-Setup.exe
#
# Requisitos: .NET SDK 10 e Inno Setup 6 (winget install JRSoftware.InnoSetup)

$ErrorActionPreference = 'Stop'
$root  = $PSScriptRoot
$proj  = Join-Path $root 'src\WickRAR\WickRAR.csproj'
$build = Join-Path $root 'build'
$iss   = Join-Path $root 'installer\WickRAR.iss'

[xml]$csproj = Get-Content $proj
$version = @($csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })[0]
Write-Host "== WickRAR $version"

# 1) Programa autossuficiente (inclui o .NET, roda em qualquer Windows 10/11 x64)
if (Test-Path $build) { Remove-Item $build -Recurse -Force }
dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -o (Join-Path $build 'app')
if ($LASTEXITCODE) { throw 'dotnet publish falhou' }

# 2) Licenca e avisos de terceiros (UTF-8 com BOM para o Inno mostrar os acentos)
$bom = New-Object System.Text.UTF8Encoding $true
$license = [IO.File]::ReadAllText((Join-Path $root 'LICENSE.txt')) + "`r`n" + ('-' * 79) + "`r`n`r`n" +
           [IO.File]::ReadAllText((Join-Path $root 'LICENCA-pt-BR.txt'))
[IO.File]::WriteAllText((Join-Path $build 'LICENSE.txt'), $license, $bom)
$notices = [IO.File]::ReadAllText((Join-Path $root 'THIRD-PARTY-NOTICES.txt'))
$dotnetNotices = Get-ChildItem "$env:USERPROFILE\.nuget\packages\system.io.hashing\*\THIRD-PARTY-NOTICES.TXT" -ErrorAction SilentlyContinue |
    Sort-Object FullName | Select-Object -Last 1
if ($dotnetNotices) { $notices += "`r`n" + [IO.File]::ReadAllText($dotnetNotices.FullName) }
[IO.File]::WriteAllText((Join-Path $build 'THIRD-PARTY-NOTICES.txt'), $notices, $bom)
[IO.File]::WriteAllText($iss, [IO.File]::ReadAllText($iss), $bom)

# 3) Instalador
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
          "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
          "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 nao encontrado. Instale com: winget install JRSoftware.InnoSetup' }
& $iscc "/DAppVersion=$version" $iss
if ($LASTEXITCODE) { throw 'ISCC falhou' }

$setup = Join-Path $root "dist\WickRAR-$version-Setup.exe"
Write-Host "`nPronto: $setup ($([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB)"
