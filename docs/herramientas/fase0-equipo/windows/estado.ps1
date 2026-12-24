<#
.SYNOPSIS
Fase 0: informa el estado de esta PC (TPM, dominio, versión de Windows, navegadores, certificados y políticas
de la prueba). Solo lee; no cambia nada. Con administrador muestra además Get-Tpm.
.EXAMPLE
.\estado.ps1
.\estado.ps1 > estado-pc1.txt     # para guardar el resultado y pegarlo en RESULTADOS.md
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'comun.ps1')

function T([string]$t) { Write-Host ''; Write-Host "== $t ==" -ForegroundColor Cyan }

T 'Equipo'
$os = Get-CimInstance Win32_OperatingSystem
$cs = Get-CimInstance Win32_ComputerSystem
Write-Host "Windows:        $($os.Caption) $($os.Version) (compilación $($os.BuildNumber))"
Write-Host "PowerShell:     $($PSVersionTable.PSVersion) ($($PSVersionTable.PSEdition))"
Write-Host "Cuenta actual:  $([Security.Principal.WindowsIdentity]::GetCurrent().Name)   administrador: $(Test-EsAdmin)"
Write-Host "En dominio:     $($cs.PartOfDomain)   ($(if ($cs.PartOfDomain) { $cs.Domain } else { 'grupo de trabajo' }))"
try {
    $mv = Get-CimInstance Win32_ComputerSystem | Select-Object -ExpandProperty Model
    Write-Host "Modelo:         $mv   (si dice Virtual, VMware o VirtualBox: es máquina virtual, la prueba es ORIENTATIVA)"
} catch { Write-Host 'Modelo: (no se pudo leer)' }

T 'TPM'
if (Test-EsAdmin) {
    try { Get-Tpm | Format-List TpmPresent, TpmReady, TpmEnabled, ManufacturerIdTxt, ManufacturerVersion }
    catch { Write-Host "Get-Tpm falló: $($_.Exception.Message)" }
} else {
    Write-Host 'Get-Tpm necesita administrador; uso tpmtool (no lo necesita):'
}
$tt = & tpmtool.exe getdeviceinformation 2>&1
if ($LASTEXITCODE -eq 0) { $tt | Select-Object -First 8 | ForEach-Object { Write-Host "  $_" } } else { Write-Host '  tpmtool no disponible o sin TPM.' }

T 'Navegadores'
foreach ($n in @('msedge.exe', 'chrome.exe', 'firefox.exe')) {
    $ruta = $null
    foreach ($raiz in @('HKLM:', 'HKCU:')) {
        $k = "$raiz\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$n"
        if (Test-Path $k) { $ruta = (Get-ItemProperty $k).'(default)'; break }
    }
    if ($ruta -and (Test-Path $ruta)) { Write-Host "$n  $((Get-Item $ruta).VersionInfo.ProductVersion)  $ruta" }
    else { Write-Host "$n  no instalado" }
}

T 'Certificados de la prueba en esta cuenta (CurrentUser\My)'
$cs2 = @(Get-CertificadosFase0)
if ($cs2.Count -eq 0) { Write-Host 'Ninguno.' }
foreach ($c in $cs2) {
    $h = Get-HuellaSha256 $c
    Write-Host "$($c.Subject)  vence $($c.NotAfter.ToString('yyyy-MM-dd'))"
    Write-Host "   huella $h"
    Write-Host "   primeros 8: $(($h -replace ':', '').Substring(0, 8))   proveedor: $(Get-ProveedorDeLlave $c)"
}
$otros = @(Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.HasPrivateKey } | Where-Object { $cs2 -notcontains $_ })
Write-Host "Otros certificados con llave en esta cuenta (no son de la prueba): $($otros.Count)"

T 'Confianza instalada (Equipo local, raíz)'
$raiz = @(Get-ChildItem Cert:\LocalMachine\Root | Where-Object { $_.Subject -match 'O=Plataforma-Fase0(,|$)' })
if ($raiz.Count -eq 0) { Write-Host 'Ninguna de la prueba.' }
foreach ($c in $raiz) { Write-Host "$($c.Subject)  vence $($c.NotAfter.ToString('yyyy-MM-dd'))  $(Get-HuellaSha256 $c)" }

T 'Políticas AutoSelectCertificateForUrls'
foreach ($c in @('HKLM:\SOFTWARE\Policies\Microsoft\Edge\AutoSelectCertificateForUrls',
                 'HKLM:\SOFTWARE\Policies\Google\Chrome\AutoSelectCertificateForUrls')) {
    Write-Host $c
    if (Test-Path $c) { $p = Get-Item $c; foreach ($n in $p.GetValueNames()) { Write-Host "   $n = $($p.GetValue($n))" } }
    else { Write-Host '   (no existe)' }
}
Write-Host ''
