<#
.SYNOPSIS
Fase 0: crea el certificado de equipo de prueba en la cuenta de Windows actual (Cert:\CurrentUser\My).
La llave nace en esta PC, NO es exportable y, si se pide, queda en el TPM. No se guarda nada en archivos.
Se corre en la cuenta de siempre, SIN "Ejecutar como administrador".
.EXAMPLE
.\crear-certificado-equipo.ps1                       # TPM si se puede; si falla, software
.\crear-certificado-equipo.ps1 -Proteccion TPM       # solo TPM (si falla, se detiene)
.\crear-certificado-equipo.ps1 -Proteccion Software  # sin TPM
.\crear-certificado-equipo.ps1 -Ajeno                # certificado de OTRA organización (prueba extra)
#>
[CmdletBinding()]
param(
    [ValidateSet('Auto', 'TPM', 'Software')][string]$Proteccion = 'Auto',
    [switch]$Ajeno
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'comun.ps1')

# New-SelfSignedCertificate es del módulo PKI de Windows PowerShell 5.1. En PowerShell 7 se relanza con 5.1.
if ($PSVersionTable.PSEdition -eq 'Core') {
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath, '-Proteccion', $Proteccion)
    if ($Ajeno) { $a += '-Ajeno' }
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" @a
    exit $LASTEXITCODE
}

Assert-CuentaDelEscritorio
if (Test-EsAdmin) {
    Write-Host 'Aviso: esta cuenta es administradora. Está bien si es la cuenta de siempre de esta PC.' -ForegroundColor Yellow
}

$corto = -join ((1..6) | ForEach-Object { '{0:X}' -f (Get-Random -Maximum 16) })
$org = if ($Ajeno) { $script:OrgAjena } else { $script:OrgEquipos }
$sujeto = if ($Ajeno) { "CN=Otro-$corto, O=$org" } else { "CN=Equipo-$corto, O=$org" }

function Nuevo([string]$Proveedor) {
    New-SelfSignedCertificate -Type Custom `
        -Subject $sujeto `
        -FriendlyName $script:MarcaFase0 `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -Provider $Proveedor `
        -KeyAlgorithm ECDSA_nistP256 -CurveExport CurveName `
        -KeyUsage DigitalSignature -KeyExportPolicy NonExportable `
        -NotAfter ([datetime]'9999-12-30') `
        -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.2')
}

$tpm = 'Microsoft Platform Crypto Provider'
$soft = 'Microsoft Software Key Storage Provider'
$cert = $null; $usado = ''
if ($Proteccion -in @('Auto', 'TPM')) {
    try { $cert = Nuevo $tpm; $usado = 'tpm' }
    catch {
        Write-Host "No se pudo crear la llave en el TPM: $($_.Exception.Message)" -ForegroundColor Yellow
        if ($Proteccion -eq 'TPM') { Fallar 'Se pidió solo TPM. Anota este mensaje en RESULTADOS.md.' }
    }
}
if (-not $cert) { $cert = Nuevo $soft; $usado = 'software' }

Write-Host ''
Write-Host 'Certificado de equipo creado en la cuenta actual.' -ForegroundColor Green
Write-Host "  Cuenta:      $([Security.Principal.WindowsIdentity]::GetCurrent().Name)"
Write-Host "  Sujeto:      $($cert.Subject)"
Write-Host "  Protección:  $usado   (proveedor: $(Get-ProveedorDeLlave $cert))"
Write-Host "  Vence:       $($cert.NotAfter.ToString('yyyy-MM-dd'))"
Write-Host "  Huella SHA-256 (compárala con la página de prueba):"
$h = Get-HuellaSha256 $cert
Write-Host "    $h"
Write-Host "  Primeros 8:  $(($h -replace ':', '').Substring(0, 8))" -ForegroundColor Cyan
Write-Host ''
Write-Host 'Cierra TODAS las ventanas de Edge y Chrome antes de abrir la página de prueba.'
