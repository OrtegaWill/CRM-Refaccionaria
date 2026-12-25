<#
.SYNOPSIS
Fase 0: órdenes al servidor de prueba. Se corre EN LA COMPUTADORA DEL SERVIDOR (solo responde a 127.0.0.1).
.EXAMPLE
.\servidor-admin.ps1 estado
.\servidor-admin.ps1 movil -Plataforma ios        # emite el .p12 de prueba de un iPhone (contraseña en pantalla)
.\servidor-admin.ps1 movil -Plataforma android
.\servidor-admin.ps1 revocar -Huella AB12...      # 64 caracteres
.\servidor-admin.ps1 reactivar                    # vacía la lista de revocadas
.\servidor-admin.ps1 renovar                      # nuevo certificado del servidor, sin reiniciar
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)][ValidateSet('estado', 'movil', 'revocar', 'reactivar', 'renovar')][string]$Orden,
    [ValidateSet('ios', 'android')][string]$Plataforma = 'android',
    [string]$Huella = '',
    [int]$PuertoHttp = 8080
)
$ErrorActionPreference = 'Stop'
$base = "http://127.0.0.1:$PuertoHttp/api/admin"
switch ($Orden) {
    'estado'    { Invoke-RestMethod "$base/estado" | ConvertTo-Json -Depth 5 }
    'revocar'   { Invoke-RestMethod -Method Post "$base/revocar?huella=$Huella" | ConvertTo-Json }
    'reactivar' { Invoke-RestMethod -Method Post "$base/reactivar?huella=$(if ($Huella) { $Huella } else { 'todas' })" | ConvertTo-Json }
    'renovar'   { Invoke-RestMethod -Method Post "$base/renovar" | ConvertTo-Json -Depth 5 }
    'movil' {
        $r = Invoke-RestMethod -Method Post "$base/movil?plataforma=$Plataforma"
        Write-Host ''
        Write-Host "Certificado de prueba para $Plataforma creado EN MEMORIA del servidor (no se guardó en disco)." -ForegroundColor Green
        Write-Host 'Abre UNA de estas direcciones en el teléfono (Safari en iPhone, Chrome en Android), antes de 5 minutos:'
        $r.direcciones | ForEach-Object { Write-Host "   $_" -ForegroundColor Cyan }
        Write-Host ''
        Write-Host "CONTRASEÑA (escríbela en el teléfono; no se guarda en ningún lado):  $($r.contrasena)" -ForegroundColor Yellow
        Write-Host "Primeros 8 de la huella del certificado del teléfono: $($r.huella.Substring(0, 8))"
        Write-Host 'La descarga sirve UNA vez. Si falla, vuelve a ejecutar esta orden.'
    }
}
