# WickRAR - cria o certificado que assina o pacote do menu do Windows 11
# Copyright (c) 2026 WickSouth - MIT License
#
# Roda UMA vez no computador que gera o instalador.
#  * A chave privada fica no repositorio de certificados do usuario (Cert:\CurrentUser\My)
#    e NUNCA deve ir para o GitHub.
#  * A parte publica e exportada para shell\WickRAR.cer, que vai junto no instalador para que
#    o Windows de quem instala confie no pacote.
#
# Uso: powershell -ExecutionPolicy Bypass -File tools\criar-certificado.ps1

$ErrorActionPreference = 'Stop'
$subject = 'CN=WickSouth'
$cerPath = Join-Path $PSScriptRoot '..\shell\WickRAR.cer'

$cert = Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq $subject -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddDays(30) -and
                   ($_.EnhancedKeyUsageList.ObjectId -contains '1.3.6.1.5.5.7.3.3') } |
    Sort-Object NotAfter -Descending | Select-Object -First 1

if ($cert) {
    Write-Host "Certificado ja existe: $($cert.Thumbprint) (valido ate $($cert.NotAfter.ToShortDateString()))"
} else {
    $cert = New-SelfSignedCertificate -Type Custom -Subject $subject `
        -FriendlyName 'WickRAR - assinatura de pacote' `
        -KeyUsage DigitalSignature -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
        -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(10) `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
    Write-Host "Certificado criado: $($cert.Thumbprint)"
}

Export-Certificate -Cert $cert -FilePath $cerPath -Type CERT | Out-Null
Write-Host "Parte publica exportada para: $((Resolve-Path $cerPath).Path)"
