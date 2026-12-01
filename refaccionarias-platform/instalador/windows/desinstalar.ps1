<#
.SYNOPSIS
Desinstala el servidor de sucursal (SPEC-INS-001 §2). Por omisión CONSERVA los datos: la base, los respaldos, los secretos y la autoridad local.
Solo con -BorrarTodo y -ConfirmoBorrarTodo se borra la carpeta entera (incluida la base que instaló este guion).
#>
[CmdletBinding()]
param(
    [string]$Carpeta = 'C:\Plataforma',
    [string]$NombreServicio = 'PlataformaSucursal',
    [switch]$BorrarTodo,
    [switch]$ConfirmoBorrarTodo
)
$ErrorActionPreference = 'Stop'
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { throw 'ERROR: se necesitan permisos de administrador.' }
if ($BorrarTodo -and -not $ConfirmoBorrarTodo) { throw 'ERROR: -BorrarTodo borra la base y los respaldos; confírmelo con -ConfirmoBorrarTodo.' }
if ($Carpeta -notmatch '^[A-Za-z]:\\[A-Za-z0-9_.\\-]+$') { throw 'ERROR: -Carpeta debe ser una ruta absoluta sin espacios.' }
$Carpeta = $Carpeta.TrimEnd('\')

$exe = Join-Path $Carpeta "servicio\$NombreServicio.exe"
if (Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue) {
    Stop-Service -Name $NombreServicio -Force -ErrorAction SilentlyContinue
    if (Test-Path $exe) { & $exe uninstall | Out-Null } else { & sc.exe delete $NombreServicio | Out-Null }
}
$mysqlSvc = "$NombreServicio-mysql"
if (Get-Service -Name $mysqlSvc -ErrorAction SilentlyContinue) {
    Stop-Service -Name $mysqlSvc -Force -ErrorAction SilentlyContinue
    & sc.exe delete $mysqlSvc | Out-Null
}
$regla = Get-NetFirewallRule -DisplayName "$NombreServicio HTTPS *" -ErrorAction SilentlyContinue
if ($regla) { $regla | Remove-NetFirewallRule }
Start-Sleep -Seconds 2
if ($BorrarTodo) {
    Remove-Item -Recurse -Force $Carpeta
    Write-Host "Se borró todo: $Carpeta."
} else {
    foreach ($x in @('servidor', 'wwwroot', 'migraciones', 'previa', 'servicio')) { $r = Join-Path $Carpeta $x; if (Test-Path $r) { Remove-Item -Recurse -Force $r } }
    foreach ($x in @('comando.ps1', 'VERSION', 'HUELLA')) { $r = Join-Path $Carpeta $x; if (Test-Path $r) { Remove-Item -Force $r } }
    Write-Host "Servicios y regla de cortafuegos quitados. Se conservan los datos, los respaldos, los secretos y la autoridad local en $Carpeta."
    Write-Host 'Para volver a instalar, corra instalar.ps1 con la misma carpeta.'
}
