# Funciones comunes de los guiones de Windows (SPEC-INS-001). Se carga con ". lib\comun.ps1"; no se ejecuta solo.
# Compatible con Windows PowerShell 5.1 y PowerShell 7: sin operadores nuevos (?:, ??) y sin clases.

$script:ArchivoRegistro = $null

function Escribir-Registro([string]$Texto) {
    if ($script:ArchivoRegistro -and (Test-Path (Split-Path $script:ArchivoRegistro))) {
        Add-Content -LiteralPath $script:ArchivoRegistro -Value ("{0} {1}" -f [DateTime]::UtcNow.ToString('o'), $Texto)
    }
}
function Info([string]$Texto) { Write-Host $Texto; Escribir-Registro $Texto }
function Fallar([string]$Texto) { Escribir-Registro "ERROR: $Texto"; throw "ERROR: $Texto" }

# Corre un programa nativo sin que su salida de error aborte el guion (Windows PowerShell 5.1 convierte stderr en error).
# Devuelve un objeto con Codigo y Salida (texto).
function Invoke-Nativo([string]$Exe, [string[]]$Argumentos) {
    $anterior = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $salida = & $Exe @Argumentos 2>&1 | ForEach-Object { "$_" }
        $codigo = $LASTEXITCODE
    } finally { $ErrorActionPreference = $anterior }
    return New-Object psobject -Property @{ Codigo = $codigo; Salida = (($salida | Out-String).Trim()) }
}

function Nuevo-Aleatorio([int]$Largo) {
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $texto = ''
    while ($texto.Length -lt $Largo) {
        $b = New-Object byte[] 96; $rng.GetBytes($b)
        $texto += ([Convert]::ToBase64String($b) -replace '[^A-Za-z0-9]', '')
    }
    return $texto.Substring(0, $Largo)
}

# Identificador UUID versión 7 en 32 hexadecimales (ADR-004), para BINARY(16).
function Nuevo-Uuid7 {
    $ms = [int64]([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds())
    $r = New-Object byte[] 10; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($r)
    $hex = ($r | ForEach-Object { $_.ToString('x2') }) -join ''
    $variante = ('{0:x}' -f (([Convert]::ToInt32($hex.Substring(3, 1), 16) -band 3) -bor 8))
    return ('{0:x12}7{1}{2}{3}' -f $ms, $hex.Substring(0, 3), $variante, $hex.Substring(4, 15))
}

function Texto-Sql([string]$Valor) {
    if ($Valor -match '[\x00-\x1f]') { Fallar 'Un valor tiene caracteres de control: no se acepta.' }
    return "'" + ($Valor.Replace('\', '\\').Replace("'", "''")) + "'"
}

function Es-Ip([string]$Texto) { $ip = $null; return [System.Net.IPAddress]::TryParse($Texto, [ref]$ip) }

# Lista de acceso: solo SYSTEM y Administradores (y, si se pide, lectura/modificación para otras cuentas por SID).
function Proteger-Ruta([string]$Ruta, [string[]]$ExtraSid, [string]$Permiso) {
    $banderas = '(OI)(CI)'
    if (Test-Path -LiteralPath $Ruta -PathType Leaf) { $banderas = '' }
    $args2 = @($Ruta, '/inheritance:r', '/grant:r', "*S-1-5-18:${banderas}F", "*S-1-5-32-544:${banderas}F")
    foreach ($sid in $ExtraSid) { $args2 += @('/grant:r', "*${sid}:${banderas}$Permiso") }
    $r = Invoke-Nativo 'icacls.exe' $args2
    if ($r.Codigo -ne 0) { Fallar "No se pudieron fijar los permisos de $Ruta`: $($r.Salida)" }
}

# DPAPI en el ámbito de la máquina: el archivo solo se puede abrir en este servidor.
function Guardar-Protegido([string]$Ruta, [string]$Texto) {
    Add-Type -AssemblyName System.Security
    $bytes = [System.Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::UTF8.GetBytes($Texto), $null, 'LocalMachine')
    [IO.File]::WriteAllText($Ruta, [Convert]::ToBase64String($bytes))
}
function Leer-Protegido([string]$Ruta) {
    Add-Type -AssemblyName System.Security
    $bytes = [System.Security.Cryptography.ProtectedData]::Unprotect([Convert]::FromBase64String([IO.File]::ReadAllText($Ruta).Trim()), $null, 'LocalMachine')
    return [Text.Encoding]::UTF8.GetString($bytes)
}
# Un secreto: se genera la primera vez y se lee las siguientes.
function Obtener-Secreto([string]$Carpeta, [string]$Nombre, [int]$Largo) {
    $ruta = Join-Path $Carpeta "$Nombre.dpapi"
    if (-not (Test-Path $ruta)) { Guardar-Protegido $ruta (Nuevo-Aleatorio $Largo) }
    return (Leer-Protegido $ruta)
}

function Escribir-SiCambia([string]$Ruta, [string]$Contenido) {
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    if ((Test-Path $Ruta) -and ([IO.File]::ReadAllText($Ruta, $utf8) -ceq $Contenido)) { return $false }
    [IO.File]::WriteAllText($Ruta, $Contenido, $utf8)
    return $true
}

function Huella-Carpeta([string]$Carpeta) {
    # Misma regla que comun/huella.sh: SHA-256 de la lista "suma  ./ruta" ordenada por bytes de la ruta, sin HUELLA ni MANIFIESTO.sha256.
    $raiz = (Resolve-Path $Carpeta).Path.TrimEnd('\')
    $mapa = @{}
    Get-ChildItem -LiteralPath $raiz -Recurse -File | Where-Object { $_.Name -ne 'HUELLA' -and $_.Name -ne 'MANIFIESTO.sha256' } | ForEach-Object {
        $mapa['./' + $_.FullName.Substring($raiz.Length + 1).Replace('\', '/')] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLower()
    }
    $rutas = [string[]]@($mapa.Keys)
    [Array]::Sort($rutas, [StringComparer]::Ordinal)
    $texto = (($rutas | ForEach-Object { $mapa[$_] + '  ' + $_ }) -join "`n") + "`n"
    $sha = [System.Security.Cryptography.SHA256]::Create()
    return (($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($texto)) | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Verificar-Suma([string]$Archivo, [string]$Esperada) {
    $real = (Get-FileHash -LiteralPath $Archivo -Algorithm SHA256).Hash.ToLower()
    if ($real -ne $Esperada.ToLower()) { Fallar "La suma SHA-256 de $(Split-Path $Archivo -Leaf) no coincide con la esperada; no se usa." }
}
function Leer-Descarga([string]$Lista, [string]$Clave) {
    $linea = Get-Content -LiteralPath $Lista | Where-Object { $_ -like "$Clave|*" } | Select-Object -First 1
    $p = $linea.Split('|')
    return New-Object psobject -Property @{ Archivo = $p[1]; Url = $p[2]; Suma = $p[3] }
}

function Puerto-Ocupado([int]$Puerto) {
    return [bool](Get-NetTCPConnection -State Listen -LocalPort $Puerto -ErrorAction SilentlyContinue)
}

function Certificado-DePem([string]$Ruta) {
    $t = [IO.File]::ReadAllText($Ruta)
    if ($t -match 'PRIVATE KEY') { Fallar 'El archivo contiene una llave privada. Copie solo el certificado público.' }
    $m = [regex]::Match($t, '-----BEGIN CERTIFICATE-----(?<b>[^-]+)-----END CERTIFICATE-----')
    if (-not $m.Success) { Fallar 'El archivo no es un certificado válido en formato PEM.' }
    $bytes = [Convert]::FromBase64String(($m.Groups['b'].Value -replace '\s', ''))
    return (New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(,$bytes))
}
function Certificado-APem($Certificado) {
    $b64 = [Convert]::ToBase64String($Certificado.RawData, 'InsertLineBreaks') -replace "`r`n", "`n"
    return "-----BEGIN CERTIFICATE-----`n$b64`n-----END CERTIFICATE-----`n"
}
function Huella-Formato($Certificado) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    return (($sha.ComputeHash($Certificado.RawData) | ForEach-Object { $_.ToString('X2') }) -join ':')
}

# Cliente HTTPS que confía SOLO en la autoridad dada y comprueba el nombre del certificado (para verificar la instalación sin
# depender del almacén de la máquina). Se conecta a 127.0.0.1 y valida contra el nombre pedido, como lo haría una PC de la red.
if (-not ('Plataforma.VerificadorHttps' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
namespace Plataforma {
    public static class VerificadorHttps {
        public static string Obtener(string nombre, int puerto, string ruta, X509Certificate2 ca) {
            using (TcpClient tcp = new TcpClient("127.0.0.1", puerto)) {
                tcp.ReceiveTimeout = 15000; tcp.SendTimeout = 15000;
                RemoteCertificateValidationCallback validar = delegate(object s, X509Certificate cert, X509Chain cadena, SslPolicyErrors errores) {
                    if ((errores & SslPolicyErrors.RemoteCertificateNameMismatch) != 0) return false;
                    X509Chain propia = new X509Chain();
                    propia.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                    propia.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
                    propia.ChainPolicy.ExtraStore.Add(ca);
                    propia.Build(cadena.ChainElements[0].Certificate);
                    X509ChainElement ultimo = propia.ChainElements[propia.ChainElements.Count - 1];
                    return ultimo.Certificate.Thumbprint == ca.Thumbprint;
                };
                using (SslStream ssl = new SslStream(tcp.GetStream(), false, validar)) {
                    ssl.AuthenticateAsClient(nombre, null, System.Security.Authentication.SslProtocols.Tls12, false);
                    byte[] pet = Encoding.ASCII.GetBytes("GET " + ruta + " HTTP/1.1\r\nHost: " + nombre + "\r\nConnection: close\r\n\r\n");
                    ssl.Write(pet, 0, pet.Length); ssl.Flush();
                    using (StreamReader lector = new StreamReader(ssl, Encoding.UTF8)) { return lector.ReadToEnd(); }
                }
            }
        }
    }
}
"@
}
function Obtener-Https([string]$Nombre, [int]$Puerto, [string]$Ruta, [string]$ArchivoAutoridad) {
    $ca = Certificado-DePem $ArchivoAutoridad
    return [Plataforma.VerificadorHttps]::Obtener($Nombre, $Puerto, $Ruta, $ca)
}

# ---- Respaldos (SPEC-INS-001 §2.1): lo que comparten el respaldo previo a una actualización y el respaldo programado.
# Volcado completo (con rutinas, disparadores y eventos) comprimido en Destino (.sql.gz). Credenciales por archivo CNF. Devuelve $true si salió bien.
function Volcar-Base([string]$Cnf, [string]$Mysqldump, [string]$Base, [string]$Destino) {
    $sql = [IO.Path]::ChangeExtension($Destino, $null).TrimEnd('.') + '.parcial.sql'
    $r = Invoke-Nativo $Mysqldump @("--defaults-extra-file=$Cnf", '--single-transaction', '--routines', '--triggers', '--events', '--no-tablespaces', '--set-gtid-purged=OFF', "--result-file=$sql", $Base)
    if ($r.Codigo -ne 0 -or -not (Test-Path -LiteralPath $sql) -or (Get-Item -LiteralPath $sql).Length -eq 0) {
        if (Test-Path -LiteralPath $sql) { Remove-Item -LiteralPath $sql -Force }
        return $false
    }
    $ent = [IO.File]::OpenRead($sql); $sal = [IO.File]::Create($Destino)
    try {
        $z = New-Object IO.Compression.GZipStream($sal, [IO.Compression.CompressionMode]::Compress); $ent.CopyTo($z); $z.Close()
    } finally { $ent.Dispose(); $sal.Dispose(); Remove-Item -LiteralPath $sql -Force }
    return $true
}
# Recrea la base vacía y carga el volcado .sql.gz. Credenciales por archivo CNF; Temporal es una carpeta protegida para el SQL descomprimido.
function Cargar-Base([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Gz, [string]$Temporal) {
    $sql = Join-Path $Temporal ('carga-' + [Guid]::NewGuid().ToString('N') + '.sql')
    $ent = [IO.File]::OpenRead($Gz); $sal = [IO.File]::Create($sql)
    try { $z = New-Object IO.Compression.GZipStream($ent, [IO.Compression.CompressionMode]::Decompress); $z.CopyTo($sal); $z.Close() }
    finally { $sal.Dispose(); $ent.Dispose() }
    try {
        $r = Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '--default-character-set=utf8mb4', '-e', "DROP DATABASE IF EXISTS ``$Base``; CREATE DATABASE ``$Base`` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;")
        if ($r.Codigo -ne 0) { return $false }
        $r = Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '--default-character-set=utf8mb4', $Base, '-e', ('source ' + $sql.Replace('\', '/')))
        return ($r.Codigo -eq 0)
    } finally { Remove-Item -LiteralPath $sql -Force -ErrorAction SilentlyContinue }
}
# $true si las dos rutas están en el mismo volumen (la misma letra de unidad); un recurso de red (\\servidor\recurso) es siempre otro volumen.
function Mismo-Volumen([string]$A, [string]$B) {
    if ($A.StartsWith('\\') -or $B.StartsWith('\\')) { return $false }
    return ([IO.Path]::GetPathRoot($A).TrimEnd('\') -ieq [IO.Path]::GetPathRoot($B).TrimEnd('\'))
}
