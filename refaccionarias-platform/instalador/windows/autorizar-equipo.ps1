<#
.SYNOPSIS
Autoriza esta PC con Windows para entrar a la aplicación (IT-849; DEC-314, ADR-018; enmienda de SPEC-SYN-001 §6.1).
La llave de la PC nace aquí, no es exportable y, si se puede, queda en el TPM; el servidor solo guarda la huella.
Se corre con la cuenta de Windows de siempre, SIN "Ejecutar como administrador". Pide permiso de administrador una sola vez.
.EXAMPLE
.\autorizar-equipo.ps1 -Direccion https://sucursal.local:8443 -Codigo 12345678
.\autorizar-equipo.ps1 -Direccion https://sucursal.local:8443 -Codigo 12345678 -Autoridad .\autoridad-local.crt -Huella "AA:BB:..."
Códigos de salida: 0 listo; 1 datos mal escritos; 2 cuenta equivocada; 3 permiso cancelado; 4 la PC no confía en el servidor;
5 el servidor rechazó el código; 6 no se pudo crear la identidad; 7 falló la preparación.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Direccion,
    [string]$Codigo = '',
    [string]$Autoridad = '',
    [string]$Huella = '',
    [string]$Nombre = '',
    [switch]$Preparar,
    [string]$RaizPolitica = 'HKLM:\SOFTWARE\Policies'
)
$ErrorActionPreference = 'Stop'
$carpeta = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $carpeta 'lib\comun.ps1')
. (Join-Path $carpeta 'lib\equipo.ps1')
try {
    if ($Preparar) { $salida = Invoke-Preparar $carpeta $Direccion $Autoridad $Huella $RaizPolitica }
    else { $salida = Invoke-AutorizarEquipo $MyInvocation.MyCommand.Path $Direccion $Codigo $Autoridad $Huella $Nombre $RaizPolitica }
} catch {
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
    $salida = if ($Preparar) { 7 } else { 1 }
}
exit [int]@($salida)[-1]
