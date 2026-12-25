<#
.SYNOPSIS
Fase 0, modo "preparar" (necesita administrador): instala la confianza en el servidor de prueba y escribe
la política AutoSelectCertificateForUrls de Edge y Chrome con filtro O=Plataforma-Equipos.
No crea certificados de equipo. No borra entradas de política que ya existan.
.EXAMPLE
.\preparar.ps1 -Servidor 192.168.1.50 -Direcciones 192.168.1.50,servidor-prueba
.\preparar.ps1 -Servidor 192.168.1.50 -SoloConfianza     # sin políticas (para la prueba "sin política")
.\preparar.ps1 -Servidor 192.168.1.50 -SoloPolitica
.\preparar.ps1 -Quitar                                   # quita políticas y confianza de esta prueba
#>
[CmdletBinding()]
param(
    [string]$Servidor = '',
    [string[]]$Direcciones = @(),
    [int]$Puerto = 8443,
    [int]$PuertoHttp = 8080,
    [switch]$SoloConfianza,
    [switch]$SoloPolitica,
    [switch]$Si,
    [switch]$Quitar,
    [switch]$Pausa
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'comun.ps1')
$script:Pausa = $Pausa.IsPresent

if (-not (Test-EsAdmin)) {
    # Se relanza a sí mismo con permiso de administrador; Windows pide aprobarlo (puede ser otra cuenta).
    $a = @()
    foreach ($k in @($PSBoundParameters.Keys | Where-Object { $_ -ne 'Pausa' })) {
        $v = $PSBoundParameters[$k]
        if ($v -is [switch]) { if ($v.IsPresent) { $a += "-$k" } }
        elseif ($v -is [array]) { $a += "-$k"; $a += ($v -join ',') }
        else { $a += "-$k"; $a += "$v" }
    }
    $codigo = Invoke-ComoAdmin 'preparar.ps1' $a
    Write-Host "Modo preparar terminado (código $codigo)."
    exit $codigo
}

$claves = @(
    'HKLM:\SOFTWARE\Policies\Microsoft\Edge\AutoSelectCertificateForUrls',
    'HKLM:\SOFTWARE\Policies\Google\Chrome\AutoSelectCertificateForUrls'
)
$orgServidor = 'Plataforma-Fase0'  # O= de la autoridad y del servidor de prueba

function Get-EntradasNuestras([string]$Clave) {
    if (-not (Test-Path $Clave)) { return @() }
    $p = Get-Item $Clave
    $p.GetValueNames() | Where-Object { $_ -match '^\d+$' -and ($p.GetValue($_) -like "*$($script:OrgEquipos)*") -and ($p.GetValue($_) -like '*"SUBJECT"*') }
}

if ($Quitar) {
    foreach ($c in $claves) {
        foreach ($n in (Get-EntradasNuestras $c)) {
            Write-Host "Quito $c\$n = $((Get-Item $c).GetValue($n))"
            Remove-ItemProperty -Path $c -Name $n
        }
    }
    $almacen = New-Object System.Security.Cryptography.X509Certificates.X509Store('Root', 'LocalMachine')
    $almacen.Open('ReadWrite')
    try {
        foreach ($cert in @($almacen.Certificates | Where-Object { $_.Subject -match "O=$orgServidor(,|$)" })) {
            Write-Host "Quito la confianza: $($cert.Subject)  $(Get-HuellaSha256 $cert)"
            $almacen.Remove($cert)
        }
    } finally { $almacen.Close() }
    Write-Host 'Listo: políticas y confianza de la prueba quitadas. Lo demás no se tocó.' -ForegroundColor Green
    Terminar 0
}

if (-not $Servidor) { Fallar 'Falta -Servidor (IP o nombre del servidor de prueba).' }
if ($Direcciones.Count -eq 0) { $Direcciones = @($Servidor) }
$Direcciones = @($Direcciones | ForEach-Object { $_ -split ',' } | Where-Object { $_ } | ForEach-Object { $_.Trim() })

if (-not $SoloPolitica) {
    $url = "http://${Servidor}:$PuertoHttp/confianza/certificado.cer"
    Write-Host "Descargo el certificado PÚBLICO de confianza de $url"
    $bytes = (New-Object Net.WebClient).DownloadData($url)
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(, $bytes)
    if ($cert.Subject -notmatch "O=$orgServidor(,|$)") { Fallar "No es el certificado del servidor de prueba: $($cert.Subject)" }
    Write-Host "  Sujeto: $($cert.Subject)"
    Write-Host "  Vence:  $($cert.NotAfter.ToString('yyyy-MM-dd'))"
    Write-Host "  Huella SHA-256: $(Get-HuellaSha256 $cert)" -ForegroundColor Cyan
    if (-not $Si) {
        $r = Read-Host '¿Es la misma huella que muestra la ventana del servidor? (si/no)'
        if ($r -ne 'si') { Write-Host 'Cancelado. No se instaló nada.'; Terminar 1 }
    }
    $almacen = New-Object System.Security.Cryptography.X509Certificates.X509Store('Root', 'LocalMachine')
    $almacen.Open('ReadWrite')
    try { $almacen.Add($cert) } finally { $almacen.Close() }
    Write-Host 'Confianza instalada (Equipo local, Entidades de certificación raíz de confianza).' -ForegroundColor Green
}

if (-not $SoloConfianza) {
    foreach ($c in $claves) {
        if (-not (Test-Path $c)) { New-Item -Path $c -Force | Out-Null }
        $p = Get-Item $c
        $existentes = @{}
        foreach ($n in $p.GetValueNames()) { $existentes[$n] = [string]$p.GetValue($n) }
        foreach ($d in $Direcciones) {
            $json = '{"pattern":"https://' + $d + ':' + $Puerto + '","filter":{"SUBJECT":{"O":"' + $script:OrgEquipos + '"}}}'
            if ($existentes.Values -contains $json) { Write-Host "Ya estaba: $c  $json"; continue }
            $i = 1; while ($existentes.ContainsKey("$i")) { $i++ }
            New-ItemProperty -Path $c -Name "$i" -Value $json -PropertyType String | Out-Null
            $existentes["$i"] = $json
            Write-Host "Política escrita: $c\$i = $json"
        }
    }
    Write-Host 'Cierra TODAS las ventanas de Edge y Chrome. Para comprobar la política: edge://policy y chrome://policy' -ForegroundColor Green
}
Terminar 0
