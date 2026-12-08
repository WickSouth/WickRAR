# WickRAR - gera o instalador
# Copyright (c) 2026 WickSouth - MIT License
#
# Uso:  powershell -ExecutionPolicy Bypass -File build-installer.ps1
# Resultado: dist\WickRAR-<versao>-Setup.exe
#
# Requisitos: .NET SDK 10, Inno Setup 6 (winget install JRSoftware.InnoSetup),
#             Visual Studio/Build Tools com C++ e Windows SDK (para o menu do Windows 11),
#             e o certificado criado uma vez com tools\criar-certificado.ps1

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

# 2) Menu do botao direito do Windows 11: DLL em C++ + pacote "sparse" assinado
$shell = Join-Path $root 'shell'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
if (-not $vs) { throw 'Visual Studio (ou Build Tools) com C++ nao encontrado' }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
$obj = Join-Path $build 'shell-obj'
New-Item -ItemType Directory $obj | Out-Null
cmd /c "`"$vcvars`" >nul 2>nul && cl /nologo /O2 /MT /EHsc /std:c++17 /utf-8 /W4 /WX /DUNICODE /D_UNICODE /LD `"$shell\WickRARShell.cpp`" /Fo`"$obj\\`" /Fe`"$obj\WickRARShell.dll`" /link /DEF:`"$shell\WickRARShell.def`""
if ($LASTEXITCODE) { throw 'compilacao da WickRARShell.dll falhou' }
Copy-Item (Join-Path $obj 'WickRARShell.dll') (Join-Path $build 'app')

$makeappx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\10.*\x64\makeappx.exe" | Sort-Object FullName | Select-Object -Last 1
if (-not $makeappx) { throw 'Windows SDK (makeappx/signtool) nao encontrado' }
$signtool = Join-Path $makeappx.DirectoryName 'signtool.exe'
$pkg = Join-Path $build 'package'
Copy-Item (Join-Path $shell 'package') $pkg -Recurse
$manifest = Join-Path $pkg 'AppxManifest.xml'
[IO.File]::WriteAllText($manifest, [IO.File]::ReadAllText($manifest).Replace('{VERSION}', "$version.0"), (New-Object System.Text.UTF8Encoding $false))
$msix = Join-Path $build 'app\WickRAR.msix'
& $makeappx.FullName pack /d $pkg /p $msix /nv /o | Out-Null
if ($LASTEXITCODE) { throw 'makeappx falhou' }

$cert = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq 'CN=WickSouth' -and $_.HasPrivateKey -and ($_.EnhancedKeyUsageList.ObjectId -contains '1.3.6.1.5.5.7.3.3') } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) { throw 'Certificado de assinatura nao encontrado. Rode antes: tools\criar-certificado.ps1' }
& $signtool sign /q /fd SHA256 /sha1 $cert.Thumbprint /s My $msix
if ($LASTEXITCODE) { throw 'signtool falhou' }
Copy-Item (Join-Path $shell 'WickRAR.cer') (Join-Path $build 'app')

# 3) Licenca e avisos de terceiros (UTF-8 com BOM para o Inno mostrar os acentos)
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

# 4) Instalador
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
          "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
          "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 nao encontrado. Instale com: winget install JRSoftware.InnoSetup' }
& $iscc "/DAppVersion=$version" "/DCertThumb=$($cert.Thumbprint)" $iss
if ($LASTEXITCODE) { throw 'ISCC falhou' }

$setup = Join-Path $root "dist\WickRAR-$version-Setup.exe"
Write-Host "`nPronto: $setup ($([math]::Round((Get-Item $setup).Length / 1MB, 1)) MB)"
