<#
.SYNOPSIS
Renovación diaria del certificado del servidor en Windows (DEC-314, ADR-018 decisión 9). Lo corre el Programador de tareas cada día
(cuenta SYSTEM); también a mano, como administrador:
  powershell -File <carpeta>\renovar-certificado.ps1

.DESCRIPTION
Si al certificado vigente (pki\servidor.crt) le quedan MENOS de 60 días, emite uno nuevo de 730 días con la misma autoridad local y los
mismos nombres (pki\servidor.san), con la emisión común del instalador (lib\comun.ps1). Si no, no toca nada. NO reinicia el servicio:
el servicio web toma el archivo nuevo por su cuenta (IT-847). Solo este guion (SYSTEM) lee la llave de la autoridad; el servicio web nunca.
Cada corrida deja una línea en registro\renovar-certificado.log. Si falla, sale con código 1 y el certificado vigente queda intacto.
Equivale a renovar-certificado.sh de Linux. Compatible con Windows PowerShell 5.1 y PowerShell 7.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$Carpeta = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $Carpeta 'lib\comun.ps1')
$script:ArchivoRegistro = Join-Path $Carpeta 'registro\renovar-certificado.log'
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { Write-Host 'ERROR: se necesitan permisos de administrador.'; exit 1 }
$UmbralDias = 60
$SID_LOCALSERVICE = 'S-1-5-19'
$sec = Join-Path $Carpeta 'secretos'; $pki = Join-Path $Carpeta 'pki'
$crt = Join-Path $pki 'servidor.crt'; $pfx = Join-Path $pki 'servidor.pfx'; $sanArchivo = Join-Path $pki 'servidor.san'
$caPfx = Join-Path $sec 'autoridad-local.pfx'; $caCrt = Join-Path $pki 'autoridad-local.crt'

try {
    Add-Type -AssemblyName System.Security
    foreach ($f in @($crt, $pfx, $sanArchivo)) {
        if (-not (Test-Path -LiteralPath $f)) { Fallar "Falta $f; corra el instalador. No se tocó nada." }
    }
    $actual = Certificado-DePem $crt
    $quedan = [int][Math]::Floor(($actual.NotAfter.ToUniversalTime() - [DateTime]::UtcNow).TotalDays)
    if ($actual.NotAfter.ToUniversalTime() -ge [DateTime]::UtcNow.AddDays($UmbralDias)) {
        Info "renovar-certificado: quedan $quedan días (umbral $UmbralDias); no se cambió nada."
        exit 0
    }
    foreach ($f in @($caPfx, $caCrt, (Join-Path $sec 'autoridad-local.clave.dpapi'), (Join-Path $sec 'certificado.clave.dpapi'))) {
        if (-not (Test-Path -LiteralPath $f)) { Fallar "No se puede renovar: falta $f (quedan $quedan días). El certificado vigente no se tocó." }
    }
    $san = (Get-Content -LiteralPath $sanArchivo -Raw).Trim()
    $cn = $actual.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
    if (-not $san -or -not $cn) { Fallar "No se pudieron leer los nombres del certificado vigente (quedan $quedan días). No se tocó nada." }
    Escribir-Registro "renovar-certificado: quedan $quedan días (umbral $UmbralDias); se emite uno nuevo para $san"
    $caClave = Leer-Protegido (Join-Path $sec 'autoridad-local.clave.dpapi')
    $pfxClave = Leer-Protegido (Join-Path $sec 'certificado.clave.dpapi')
    $ca = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $caPfx, $caClave, ([Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable)
    $nuevo = Emitir-CertificadoServidor $ca $pki $san $cn $pfxClave 730
    Proteger-Ruta $pki @($SID_LOCALSERVICE) 'RX'   # el servicio solo lee pki, como lo deja el instalador
    $vence = $nuevo.NotAfter.ToUniversalTime().ToString('yyyy-MM-dd')
    Info "renovar-certificado: renovado; vigente hasta el $vence."
    exit 0
} catch {
    $mensaje = $_.Exception.Message
    if ($mensaje -notlike 'ERROR:*') { Escribir-Registro "ERROR: $mensaje" }
    Write-Host $mensaje
    exit 1
}
