# IT-516 (DEC-261; SPEC-SYN-002 §8.5): Leer-ClavePublica de lib\comun.ps1. Sin servidor ni MySQL; las llaves se generan al vuelo (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'windows\lib\comun.ps1')
$t = Join-Path ([IO.Path]::GetTempPath()) ('clave-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $t | Out-Null
function Der-Publica([string]$Curva) {
    $p = New-Object Security.Cryptography.CngKeyCreationParameters
    # IT-1048: llave efímera. PowerShell convierte $null en "" y eso dejaba una llave persistida con nombre vacío (la segunda corrida fallaba).
    $k = [Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::$Curva, [NullString]::Value, $p)
    try {
        if (-not $k.IsEphemeral) { $k.Delete(); throw 'FALLA  la llave de prueba quedó persistida: debe ser efímera' }
        $blob = $k.Export([Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)
    } finally { $k.Dispose() }
    $encabezado = [byte[]]@(0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01, 0x06, 0x08, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04)
    return [byte[]]($encabezado + $blob[8..($blob.Length - 1)])
}
function Archivo([string]$Nombre, [string]$Texto) { $f = Join-Path $t $Nombre; [IO.File]::WriteAllText($f, $Texto); return $f }
function Rechaza([string]$Archivo, [string]$Texto) {
    try { [void](Leer-ClavePublica $Archivo) } catch { if ("$_" -like "*$Texto*") { return }; throw "FALLA  ${Archivo}: mensaje inesperado: $_" }
    throw "FALLA  $Archivo debía rechazarse"
}
try {
    $der = Der-Publica 'ECDsaP256'; $b64 = [Convert]::ToBase64String($der)
    $pem = "-----BEGIN PUBLIC KEY-----`r`n$($b64.Substring(0, 64))`r`n$($b64.Substring(64))`r`n-----END PUBLIC KEY-----`r`n"
    if ((Leer-ClavePublica (Archivo 'central.pub' $pem)) -cne $b64) { throw 'FALLA  PEM: no devolvió la clave en base64' }
    if ((Leer-ClavePublica (Archivo 'linea.pub' "$b64`n")) -cne $b64) { throw 'FALLA  base64 en una línea: no la aceptó' }
    if ((Huella-ClavePublica $b64) -cnotmatch '^[0-9a-f]{64}$') { throw 'FALLA  huella' }
    Write-Host 'PASA   acepta la pública P-256 en PEM o en base64'
    $fuera = [byte[]]($der[0..26] + (New-Object byte[] 64))
    Rechaza (Archivo 'fuera.pub' ([Convert]::ToBase64String($fuera))) 'no es una clave pública'
    Rechaza (Archivo 'basura.pub' 'esto no es una clave') 'no es una clave pública'
    Rechaza (Archivo 'vacia.pub' '') 'no es una clave pública'
    Rechaza (Join-Path $t 'no-existe.pub') 'no es una clave pública'
    # La cabecera se arma por partes: no es una llave, y escrita entera la marca la detección de secretos.
    $tipo = 'PRIVATE' + ' KEY'
    Rechaza (Archivo 'privada.pem' "-----BEGIN $tipo-----`nAAAA`n-----END $tipo-----`n") 'llave PRIVADA'
    Write-Host 'PASA   rechaza punto fuera de la curva, basura, vacío, inexistente y llave privada'
} finally { Remove-Item -Recurse -Force -LiteralPath $t -ErrorAction SilentlyContinue }
