<#
.SYNOPSIS
Hace que esta PC confíe en la autoridad local de la sucursal (SPEC-INS-001 §2), para abrir la aplicación por HTTPS sin advertencias.
Instala SOLO el certificado público de la autoridad (autoridad-local.crt), nunca una llave. Se corre como administrador.
.EXAMPLE
.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Huella "AA:BB:..."
.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Si    # sin pedir confirmación (la huella se muestra igual)
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archivo,
    [string]$Huella = '',
    [switch]$Si
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'lib\comun.ps1')
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { Fallar 'Se necesitan permisos de administrador: abra PowerShell con "Ejecutar como administrador".' }
if (-not (Test-Path -LiteralPath $Archivo)) { Fallar "No existe $Archivo" }
$cert = Certificado-DePem $Archivo
$ext = $cert.Extensions | Where-Object { $_ -is [System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension] } | Select-Object -First 1
if (-not $ext -or -not $ext.CertificateAuthority) { Fallar 'El certificado no es una autoridad; no se instala.' }
$h = Huella-Formato $cert
Write-Host "Autoridad: $($cert.Subject)"; Write-Host "Huella SHA-256: $h"
if ($Huella) {
    $esperada = ($Huella -replace '^SHA256:', '' -replace '[\s:]', '').ToUpperInvariant()
    if ($esperada -ne ($h -replace ':', '')) { Fallar 'La huella no coincide con la esperada; no se instala.' }
} elseif (-not $Si) {
    $r = Read-Host '¿Es la misma huella que mostró el instalador del servidor? (si/no)'
    if ($r -ne 'si') { Write-Host 'Cancelado.'; exit 1 }
}
$almacen = New-Object System.Security.Cryptography.X509Certificates.X509Store('Root', 'LocalMachine')
$almacen.Open('ReadWrite')
try { $almacen.Add($cert) } finally { $almacen.Close() }
Write-Host 'Listo: esta PC confía en la autoridad local de la sucursal.'
Write-Host 'Firefox usa su propio almacén: ver LEEME.md, apartado Confianza en las PCs.'
