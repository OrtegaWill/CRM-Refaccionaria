<#
.SYNOPSIS
Fase 0: borra todo lo que crearon estos guiones en esta PC.
 1. Los certificados de la prueba de ESTA cuenta (O=Plataforma-Equipos, O=Prueba-Ajena o nombre "fase0-equipo").
 2. Con permiso de administrador: las políticas de la prueba y la confianza del servidor de prueba (preparar.ps1 -Quitar).
No toca otros certificados ni otras entradas de política. Se corre en cada cuenta donde se crearon certificados.
.EXAMPLE
.\limpiar.ps1
.\limpiar.ps1 -SoloCuenta      # solo los certificados de esta cuenta, sin pedir administrador
#>
[CmdletBinding()]
param([switch]$SoloCuenta)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'comun.ps1')

$lista = @(Get-CertificadosFase0)
if ($lista.Count -eq 0) { Write-Host 'No hay certificados de la prueba en esta cuenta.' }
foreach ($c in $lista) {
    Write-Host "Borro $($c.Subject)  $(Get-HuellaSha256 $c)"
    # Remove-Item en Cert:\ borra también la llave (en TPM o software) con -DeleteKey.
    Remove-Item -Path "Cert:\CurrentUser\My\$($c.Thumbprint)" -DeleteKey
}

if (-not $SoloCuenta) {
    if (Test-EsAdmin) { & (Join-Path $PSScriptRoot 'preparar.ps1') -Quitar }
    else { $null = Invoke-ComoAdmin 'preparar.ps1' @('-Quitar') }
}
Write-Host 'Limpieza terminada. Abre edge://policy y chrome://policy y pulsa "Volver a cargar directivas" para confirmar.' -ForegroundColor Green
