# Cifrado y verificación de los respaldos en Windows (SPEC-INS-001 §2.1; NFR-PRO-03). Se carga con ". lib\cifrado.ps1"; no se ejecuta solo.
# Solo .NET (ya presente en Windows PowerShell 5.1 y PowerShell 7). Mismo formato que linux/lib/cifrado.sh:
#   "Salted__" + sal de 8 bytes + AES-256-CBC (llave e IV con PBKDF2-HMAC-SHA256 de 1 vuelta: la clave de recuperación es una llave
#   aleatoria de 256 bits, no una contraseña de persona) + etiqueta HMAC-SHA256 de 32 bytes sobre todo lo anterior (cifrar y luego autenticar).
# La clave de recuperación son 64 hexadecimales. Todo ocurre dentro del proceso: ninguna clave pasa como argumento de otro programa.

$script:Enc = [System.Text.Encoding]::ASCII

function Hex-ABytes([string]$Hex) {
    $b = New-Object byte[] ($Hex.Length / 2)
    for ($i = 0; $i -lt $b.Length; $i++) { $b[$i] = [Convert]::ToByte($Hex.Substring(2 * $i, 2), 16) }
    return ,$b
}
function Bytes-AHex([byte[]]$Bytes) { return (($Bytes | ForEach-Object { $_.ToString('x2') }) -join '') }

function Clave-Nueva {
    $b = New-Object byte[] 32
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($b); $rng.Dispose()
    return (Bytes-AHex $b)
}
function Clave-Normalizar([string]$Texto) { return (($Texto -replace '[\s-]', '').ToLowerInvariant()) }
function Clave-Valida([string]$Clave) { return [bool]($Clave -cmatch '^[0-9a-f]{64}$') }
function Clave-ParaMostrar([string]$Clave) {
    $g = for ($i = 0; $i -lt 64; $i += 8) { $Clave.Substring($i, 8).ToUpperInvariant() }
    return ($g -join '-')
}

function Hmac-Bytes([byte[]]$Llave, [byte[]]$Datos) {
    $h = [System.Security.Cryptography.HMACSHA256]::new($Llave)
    try { return ,$h.ComputeHash($Datos) } finally { $h.Dispose() }
}
# Llave de la etiqueta: HMAC(clave, "plataforma-respaldo-etiqueta-v1"); la clave son los 32 bytes de los 64 hexadecimales.
function Llave-Etiqueta([string]$Clave) { return ,(Hmac-Bytes (Hex-ABytes $Clave) ($script:Enc.GetBytes('plataforma-respaldo-etiqueta-v1'))) }

# Llave (32 bytes) e IV (16) de AES: PBKDF2-HMAC-SHA256 con 1 vuelta sobre el texto de la clave y la sal; con una vuelta es
# T1 = HMAC(clave, sal || 00000001) y T2 = HMAC(clave, sal || 00000002), los primeros 48 bytes.
function Llave-Aes([string]$Clave, [byte[]]$Sal) {
    $p = $script:Enc.GetBytes($Clave)
    $t = New-Object System.Collections.Generic.List[byte]
    foreach ($n in 1, 2) {
        $dato = New-Object byte[] ($Sal.Length + 4)
        [Array]::Copy($Sal, $dato, $Sal.Length); $dato[$dato.Length - 1] = [byte]$n
        $t.AddRange([byte[]](Hmac-Bytes $p $dato))
    }
    $todo = $t.ToArray()
    $llave = New-Object byte[] 32; $iv = New-Object byte[] 16
    [Array]::Copy($todo, 0, $llave, 0, 32); [Array]::Copy($todo, 32, $iv, 0, 16)
    return New-Object psobject -Property @{ Llave = $llave; Iv = $iv }
}

function Etiqueta-Archivo([string]$Ruta, [long]$Largo, [byte[]]$Llave) {
    $h = [System.Security.Cryptography.HMACSHA256]::new($Llave)
    $fs = [IO.File]::OpenRead($Ruta)
    try {
        $buf = New-Object byte[] 1048576; $resta = $Largo
        while ($resta -gt 0) {
            $n = $fs.Read($buf, 0, [int][Math]::Min($buf.Length, $resta))
            if ($n -le 0) { throw 'Lectura incompleta del respaldo.' }
            [void]$h.TransformBlock($buf, 0, $n, $null, 0); $resta -= $n
        }
        [void]$h.TransformFinalBlock((New-Object byte[] 0), 0, 0)
        return ,$h.Hash
    } finally { $fs.Dispose(); $h.Dispose() }
}

# Cifra Entrada en Salida (cifrado y etiqueta). Lanza error si algo falla (por ejemplo, el disco lleno).
function Cifrar-Archivo([string]$Entrada, [string]$Salida, [string]$Clave) {
    $sal = New-Object byte[] 8
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($sal); $rng.Dispose()
    $k = Llave-Aes $Clave $sal
    $aes = [System.Security.Cryptography.Aes]::Create()
    $aes.KeySize = 256; $aes.Mode = 'CBC'; $aes.Padding = 'PKCS7'; $aes.Key = $k.Llave; $aes.IV = $k.Iv
    $ent = [IO.File]::OpenRead($Entrada); $sal2 = [IO.File]::Create($Salida)
    try {
        $cab = $script:Enc.GetBytes('Salted__'); $sal2.Write($cab, 0, 8); $sal2.Write($sal, 0, 8)
        $cs = New-Object System.Security.Cryptography.CryptoStream($sal2, $aes.CreateEncryptor(), 'Write')
        $ent.CopyTo($cs); $cs.FlushFinalBlock()
        $sal2.Flush()
    } finally { $ent.Dispose(); $sal2.Dispose(); $aes.Dispose() }
    $largo = (Get-Item -LiteralPath $Salida).Length
    $etiqueta = Etiqueta-Archivo $Salida $largo (Llave-Etiqueta $Clave)
    $fs = [IO.File]::Open($Salida, 'Append', 'Write')
    try { $fs.Write($etiqueta, 0, 32) } finally { $fs.Dispose() }
}

# Descifra Entrada en Salida. Lanza error (y no deja Salida) si el archivo está truncado, alterado o la clave no es la suya.
function Descifrar-Archivo([string]$Entrada, [string]$Salida, [string]$Clave) {
    if (-not (Clave-Valida $Clave)) { throw 'La clave de recuperación no tiene el formato esperado (64 caracteres hexadecimales).' }
    $largo = (Get-Item -LiteralPath $Entrada).Length
    if ($largo -lt 64) { throw 'El respaldo está incompleto: es demasiado corto.' }
    # La etiqueta cubre TODO lo anterior (encabezado, sal y texto): se comprueba antes de leer cualquier otra cosa del archivo.
    $fs = [IO.File]::OpenRead($Entrada)
    try { $guardada = New-Object byte[] 32; [void]$fs.Seek(-32, 'End'); [void]$fs.Read($guardada, 0, 32) } finally { $fs.Dispose() }
    $calculada = Etiqueta-Archivo $Entrada ($largo - 32) (Llave-Etiqueta $Clave)
    if ((Bytes-AHex $guardada) -cne (Bytes-AHex $calculada)) {
        throw 'El respaldo está alterado o truncado, o la clave de recuperación no es la suya (la etiqueta de autenticación no coincide).'
    }
    $fs = [IO.File]::OpenRead($Entrada)
    try {
        $cab = New-Object byte[] 16; [void]$fs.Read($cab, 0, 16)
        if ($script:Enc.GetString($cab, 0, 8) -cne 'Salted__') { throw 'El archivo no es un respaldo de la plataforma.' }
        $sal = New-Object byte[] 8; [Array]::Copy($cab, 8, $sal, 0, 8)
    } finally { $fs.Dispose() }
    $k = Llave-Aes $Clave $sal
    $aes = [System.Security.Cryptography.Aes]::Create()
    $aes.KeySize = 256; $aes.Mode = 'CBC'; $aes.Padding = 'PKCS7'; $aes.Key = $k.Llave; $aes.IV = $k.Iv
    $ent = [IO.File]::OpenRead($Entrada); $sal2 = [IO.File]::Create($Salida)
    $ok = $false
    try {
        [void]$ent.Seek(16, 'Begin')
        $cs = New-Object System.Security.Cryptography.CryptoStream($sal2, $aes.CreateDecryptor(), 'Write')
        $buf = New-Object byte[] 1048576; $resta = $largo - 48
        while ($resta -gt 0) {
            $n = $ent.Read($buf, 0, [int][Math]::Min($buf.Length, $resta))
            if ($n -le 0) { throw 'Lectura incompleta del respaldo.' }
            $cs.Write($buf, 0, $n); $resta -= $n
        }
        $cs.FlushFinalBlock(); $ok = $true
    } catch { throw "No se pudo descifrar el respaldo: $($_.Exception.Message)" }
    finally { $ent.Dispose(); $sal2.Dispose(); $aes.Dispose(); if (-not $ok -and (Test-Path -LiteralPath $Salida)) { Remove-Item -LiteralPath $Salida -Force } }
}

# Contenido ya extraído en Carpeta: cada archivo coincide con MANIFIESTO.sha256, el volcado se descomprime entero y termina con la
# marca de mysqldump ("Dump completed"). Lanza error con la causa si no.
function Verificar-Contenido([string]$Carpeta) {
    $manifiesto = Join-Path $Carpeta 'MANIFIESTO.sha256'; $volcado = Join-Path $Carpeta 'base.sql.gz'
    if (-not (Test-Path -LiteralPath $manifiesto) -or -not (Test-Path -LiteralPath $volcado)) { throw 'Al respaldo le faltan partes (manifiesto o base de datos).' }
    $raiz = (Resolve-Path -LiteralPath $Carpeta).Path.TrimEnd('\', '/')
    foreach ($linea in [IO.File]::ReadAllLines($manifiesto)) {
        if (-not $linea) { continue }
        $suma = $linea.Substring(0, 64); $rel = $linea.Substring(66)
        if ($rel.StartsWith('./')) { $rel = $rel.Substring(2) }
        $ruta = Join-Path $raiz ($rel -replace '/', [IO.Path]::DirectorySeparatorChar)
        if (-not (Test-Path -LiteralPath $ruta) -or (Get-FileHash -LiteralPath $ruta -Algorithm SHA256).Hash.ToLowerInvariant() -ne $suma) {
            throw 'El contenido del respaldo no coincide con su manifiesto.'
        }
    }
    $ent = [IO.File]::OpenRead($volcado)
    $cola = New-Object byte[] 4096; $llenos = 0
    try {
        $gz = New-Object IO.Compression.GZipStream($ent, [IO.Compression.CompressionMode]::Decompress)
        $buf = New-Object byte[] 1048576
        while (($n = $gz.Read($buf, 0, $buf.Length)) -gt 0) {
            if ($n -ge $cola.Length) { [Array]::Copy($buf, $n - $cola.Length, $cola, 0, $cola.Length); $llenos = $cola.Length }
            else {
                $mover = [Math]::Min($llenos, $cola.Length - $n)
                [Array]::Copy($cola, $llenos - $mover, $cola, 0, $mover); [Array]::Copy($buf, 0, $cola, $mover, $n); $llenos = $mover + $n
            }
        }
    } catch { throw 'El volcado de la base de datos está dañado.' }
    finally { $ent.Dispose() }
    if (-not ([Text.Encoding]::UTF8.GetString($cola, 0, $llenos) -match 'Dump completed')) { throw 'El volcado de la base de datos está incompleto.' }
}

# Descifra, extrae en Carpeta (vacía) y verifica. Lanza error si el respaldo no se puede restaurar.
function Abrir-Respaldo([string]$Archivo, [string]$Clave, [string]$Carpeta) {
    $zip = Join-Path $Carpeta ('.descifrado-' + [Guid]::NewGuid().ToString('N') + '.zip')
    try {
        Descifrar-Archivo $Archivo $zip $Clave
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        try { [IO.Compression.ZipFile]::ExtractToDirectory($zip, $Carpeta) }
        catch { throw 'El respaldo descifrado no se pudo abrir (está dañado o es de otro sistema operativo).' }
    } finally { if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force } }
    Verificar-Contenido $Carpeta
}

# Manifiesto "suma  ./ruta" de todos los archivos de Carpeta (menos el propio manifiesto), con la misma forma que el de Linux.
function Escribir-Manifiesto([string]$Carpeta) {
    $raiz = (Resolve-Path -LiteralPath $Carpeta).Path.TrimEnd('\', '/')
    $lineas = New-Object System.Collections.Generic.List[string]
    Get-ChildItem -LiteralPath $raiz -Recurse -File | Where-Object { $_.Name -ne 'MANIFIESTO.sha256' } | ForEach-Object {
        $rel = $_.FullName.Substring($raiz.Length + 1).Replace('\', '/')
        $lineas.Add(((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ./' + $rel))
    }
    [IO.File]::WriteAllText((Join-Path $raiz 'MANIFIESTO.sha256'), (($lineas -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
}
