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

# ---- Clave pública de versiones del central (IT-516, DEC-261; SPEC-SYN-002 §8.5). La sucursal solo activa versiones firmadas con su pareja privada.
# Devuelve la clave en base64 (SubjectPublicKeyInfo, una línea) de un PEM «PUBLIC KEY» o de ese mismo base64; falla si no es una pública ECDSA P-256.
function Leer-ClavePublica([string]$Archivo) {
    $mal = "-ClavePublicaVersiones: '$Archivo' no existe o no es una clave pública ECDSA P-256 (PEM). No se cambió nada."
    if (-not $Archivo -or -not (Test-Path -LiteralPath $Archivo -PathType Leaf) -or (Get-Item -LiteralPath $Archivo).Length -gt 4096) { Fallar $mal }
    $texto = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Archivo).ProviderPath)
    if ($texto.Contains('PRIVATE KEY')) { Fallar "-ClavePublicaVersiones: $Archivo trae una llave PRIVADA. Esa se queda en el central; aquí va solo la pública. No se cambió nada." }
    if ($texto -match '(?s)-----BEGIN PUBLIC KEY-----(.*?)-----END PUBLIC KEY-----') { $texto = $Matches[1] }
    $b64 = $texto -replace '\s', ''
    try {
        $der = [Convert]::FromBase64String($b64)
        # P-256 sin comprimir: 91 bytes con este encabezado fijo; al importarla, Windows comprueba que el punto esté en la curva.
        if ($der.Length -ne 91 -or (($der[0..26] | ForEach-Object { $_.ToString('x2') }) -join '') -ne '3059301306072a8648ce3d020106082a8648ce3d03010703420004') { throw 'encabezado' }
        $blob = [byte[]](@(0x45, 0x43, 0x53, 0x31, 32, 0, 0, 0) + $der[27..90])
        ([Security.Cryptography.CngKey]::Import($blob, [Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)).Dispose()
    } catch { Fallar $mal }
    return [Convert]::ToBase64String($der)
}
# SHA-256 de la clave, para compararla con la del central.
function Huella-ClavePublica([string]$Base64) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return (($sha.ComputeHash([Convert]::FromBase64String($Base64)) | ForEach-Object { $_.ToString('x2') }) -join '') } finally { $sha.Dispose() }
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

# ---- IT-728: borrar y copiar sin seguir uniones ni enlaces simbólicos ----
# LocalService (y MySQL, que corre como LocalService) puede plantar uniones y enlaces dentro de "datos" y "archivos"; quien borra o copia es
# SYSTEM o un administrador. En Windows PowerShell 5.1 Remove-Item -Recurse y Copy-Item -Recurse ENTRAN en las uniones, así que aquí se
# recorre con .NET: un punto de reanálisis (unión, enlace simbólico de carpeta o de archivo) se trata como un objeto más y nunca se abre.
$script:EnlacesCs = @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class PlataformaEnlaces {
    [StructLayout(LayoutKind.Sequential)] public struct Ft { public uint Bajo; public uint Alto; }
    [StructLayout(LayoutKind.Sequential)] public struct Info {
        public uint Atributos; public Ft Creacion; public Ft Acceso; public Ft Escritura;
        public uint Serie; public uint TamAlto; public uint TamBajo; public uint Enlaces; public uint IndiceAlto; public uint IndiceBajo;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);
    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string nombre, uint acceso, uint compartir, IntPtr seguridad, uint creacion, uint banderas, IntPtr plantilla);
    // OPEN_EXISTING; FILE_FLAG_OPEN_REPARSE_POINT (0x200000) abre el enlace mismo y no su destino; FILE_FLAG_BACKUP_SEMANTICS (0x2000000) permite abrir carpetas.
    static SafeFileHandle Abrir(string ruta, uint acceso, uint compartir, uint banderas) {
        SafeFileHandle h = CreateFile(ruta, acceso, compartir, IntPtr.Zero, 3, banderas, IntPtr.Zero);
        if (h.IsInvalid) { int e = Marshal.GetLastWin32Error(); h.Dispose(); throw new IOException("No se pudo abrir una ruta sin seguir enlaces (error de Windows " + e + ")."); }
        return h;
    }
    static Info Leer(SafeFileHandle h) {
        Info i;
        if (!GetFileInformationByHandle(h, out i)) { throw new IOException("No se pudo leer la información de una ruta."); }
        return i;
    }
    // Abre una carpeta SIN seguir enlaces y SIN FILE_SHARE_DELETE: mientras el manejador siga abierto, nadie puede renombrar ni borrar esa carpeta ni las de arriba
    // (no se puede cambiar por una unión entre la comprobación y el uso). Devuelve null si la ruta es un punto de reanálisis (unión o enlace); lanza si no se puede abrir.
    public static SafeFileHandle AbrirCarpeta(string ruta) {
        // Acceso 0x81 (FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES), no solo 0x80: el modo compartido solo cuenta si la apertura pide datos, lista, escritura o DELETE;
        // con solo FILE_READ_ATTRIBUTES Windows no lo registra y otro proceso podría abrir la carpeta con DELETE y cambiarla por una unión.
        SafeFileHandle h = Abrir(ruta, 0x81, 3, 0x02200000);
        try {
            Info i = Leer(h);
            if ((i.Atributos & 0x400) != 0) { h.Dispose(); return null; }
            if ((i.Atributos & 0x10) == 0) { throw new IOException("Se esperaba una carpeta."); }
            return h;
        } catch { h.Dispose(); throw; }
    }
    // Cuántos nombres tiene un archivo (sin seguir enlaces); -1 si la ruta es un enlace.
    public static int NumeroDeEnlaces(string ruta) {
        using (SafeFileHandle h = Abrir(ruta, 0x80, 7, 0x00200000)) {
            Info i = Leer(h);
            if ((i.Atributos & 0x400) != 0) { return -1; }
            return (int)i.Enlaces;
        }
    }
    // Copia un archivo. Devuelve 1 si lo copió; -1 si el origen es un enlace (no se copia); más de 1 = cuántos nombres tiene (no se copia).
    // El origen se abre sin seguir enlaces; en el destino se quita el nombre que hubiera (un enlace duro existente no se escribe) y se crea de nuevo.
    public static int Copiar(string origen, string destino) {
        using (SafeFileHandle h = Abrir(origen, 0x81, 7, 0x00200000)) {
            Info i = Leer(h);
            if ((i.Atributos & 0x400) != 0) { return -1; }
            if (i.Enlaces > 1) { return (int)i.Enlaces; }
            using (FileStream o = new FileStream(h, FileAccess.Read)) {
                File.Delete(destino);
                using (FileStream d = new FileStream(destino, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { o.CopyTo(d); }
            }
            long ft = ((long)i.Escritura.Alto << 32) | (long)i.Escritura.Bajo;
            File.SetLastWriteTimeUtc(destino, DateTime.FromFileTimeUtc(ft));
            return 1;
        }
    }
}
'@
if (-not ('PlataformaEnlaces' -as [type])) { Add-Type -TypeDefinition $script:EnlacesCs }

# Atributos de la ruta SIN seguir el enlace (GetAttributes mira el enlace mismo). Un enlace roto también cuenta como existente.
function Existe-Ruta([string]$Ruta) {
    try { [void][IO.File]::GetAttributes($Ruta); return $true } catch { return $false }
}
function Es-PuntoDeReanalisis([string]$Ruta) {
    try { $a = [IO.File]::GetAttributes($Ruta) } catch { return $false }
    return (([int]$a -band [int][IO.FileAttributes]::ReparsePoint) -ne 0)
}
# Quita el enlace mismo: RemoveDirectory sobre una unión o un enlace de carpeta la quita sin entrar (no es recursivo); File.Delete hace lo propio con el de archivo.
function Quitar-Enlace([string]$Ruta) {
    $a = [IO.File]::GetAttributes($Ruta)
    if (([int]$a -band [int][IO.FileAttributes]::Directory) -ne 0) { [IO.Directory]::Delete($Ruta, $false) }
    else { [IO.File]::Delete($Ruta) }
}
function Negar-SiEsEnlace([string]$Ruta) {
    if (Es-PuntoDeReanalisis $Ruta) { Fallar "$Ruta es un enlace o unión, no una carpeta o archivo normal. No se tocó nada; revísela a mano." }
}
# Borra un archivo normal. Quitar el atributo de solo lectura de un archivo con varios nombres cambiaría el archivo compartido: solo se hace con un único nombre.
function Borrar-Archivo([string]$Ruta) {
    if (Es-PuntoDeReanalisis $Ruta) { Quitar-Enlace $Ruta; return }
    $a = [IO.File]::GetAttributes($Ruta)
    if (([int]$a -band [int][IO.FileAttributes]::ReadOnly) -ne 0) {
        if ([PlataformaEnlaces]::NumeroDeEnlaces($Ruta) -eq 1) { [IO.File]::SetAttributes($Ruta, [IO.FileAttributes]::Normal) }
    }
    [IO.File]::Delete($Ruta)
}
# Vacía y quita una carpeta. Se abre sin seguir enlaces y sin FILE_SHARE_DELETE y el manejador sigue abierto mientras se procesan sus entradas: nadie (el servicio
# sí escribe en "datos") puede cambiarla por una unión entre la comprobación y el borrado de lo que contiene. Si la ruta resulta ser un enlace, solo se quita el enlace.
function Borrar-Carpeta-Abierta([string]$Ruta) {
    $h = [PlataformaEnlaces]::AbrirCarpeta($Ruta)
    if ($null -eq $h) { Quitar-Enlace $Ruta; return }
    try {
        $di = New-Object System.IO.DirectoryInfo($Ruta)
        foreach ($e in $di.GetFileSystemInfos()) {
            if (([int]$e.Attributes -band [int][IO.FileAttributes]::ReparsePoint) -ne 0) { Quitar-Enlace $e.FullName }
            elseif ($e -is [System.IO.DirectoryInfo]) { Borrar-Carpeta-Abierta $e.FullName }
            else { Borrar-Archivo $e.FullName }
        }
    } finally { $h.Dispose() }
    [IO.Directory]::Delete($Ruta, $false)
}
# Borra un archivo, una carpeta o un enlace sin entrar nunca en un destino de enlace. Si una carpeta no se puede abrir de esa forma, falla (no sigue).
function Borrar-SinSeguirEnlaces([string]$Ruta) {
    if (-not (Existe-Ruta $Ruta)) { return }
    if (Es-PuntoDeReanalisis $Ruta) { Quitar-Enlace $Ruta; return }
    if (([int][IO.File]::GetAttributes($Ruta) -band [int][IO.FileAttributes]::Directory) -eq 0) { Borrar-Archivo $Ruta; return }
    Borrar-Carpeta-Abierta $Ruta
}
function Copiar-Carpeta-Abierta([string]$Origen, [string]$Destino, [string]$Rel, $Cuenta) {
    $ho = [PlataformaEnlaces]::AbrirCarpeta($Origen)
    if ($null -eq $ho) { Escribir-Registro "Copia: se omitió el enlace '$Rel' (no se copia su contenido)."; $Cuenta.N = $Cuenta.N + 1; return }
    try {
        if ((Existe-Ruta $Destino) -and (Es-PuntoDeReanalisis $Destino)) { Quitar-Enlace $Destino }
        [void][IO.Directory]::CreateDirectory($Destino)
        $hd = [PlataformaEnlaces]::AbrirCarpeta($Destino)
        if ($null -eq $hd) { Fallar "Copia: el destino '$Rel' cambió a un enlace mientras se copiaba; no se siguió." }
        try {
            $di = New-Object System.IO.DirectoryInfo($Origen)
            foreach ($e in $di.GetFileSystemInfos()) {
                $r = $e.Name; if ($Rel) { $r = "$Rel\$($e.Name)" }
                $dd = Join-Path $Destino $e.Name
                if (([int]$e.Attributes -band [int][IO.FileAttributes]::ReparsePoint) -ne 0) {
                    Escribir-Registro "Copia: se omitió el enlace '$r' (no se copia su contenido)."; $Cuenta.N = $Cuenta.N + 1
                } elseif ($e -is [System.IO.DirectoryInfo]) {
                    Copiar-Carpeta-Abierta $e.FullName $dd $r $Cuenta
                } else {
                    if ((Existe-Ruta $dd) -and (Es-PuntoDeReanalisis $dd)) { Quitar-Enlace $dd }
                    $n = [PlataformaEnlaces]::Copiar($e.FullName, $dd)
                    if ($n -lt 0) { Escribir-Registro "Copia: se omitió el enlace '$r' (no se copia su contenido)."; $Cuenta.N = $Cuenta.N + 1 }
                    elseif ($n -gt 1) { Escribir-Registro "Copia: se omitió '$r' (el archivo tiene $n nombres)."; $Cuenta.N = $Cuenta.N + 1 }
                }
            }
        } finally { $hd.Dispose() }
    } finally { $ho.Dispose() }
}
# Copia un árbol con las carpetas de origen y destino abiertas (sin seguir enlaces y sin permitir que las cambien) mientras se copian sus entradas. Un enlace o un
# archivo con más de un nombre NO se copia: se anota su ruta relativa en el registro, sin el contenido, y la copia sigue (un enlace plantado no puede impedir el
# respaldo). Si en el destino hay un enlace donde iría algo, se quita sin seguirlo. Devuelve cuántos omitió.
function Copiar-SinSeguirEnlaces([string]$Origen, [string]$Destino) {
    $cuenta = @{ N = 0 }
    Copiar-Carpeta-Abierta $Origen $Destino '' $cuenta
    return $cuenta.N
}
# Un resto de respaldo en "datos" solo es de confianza si lo creó este guion (SYSTEM): lista de acceso protegida, sin entradas de LocalService y sin dueño LocalService.
function Resto-EsDeConfianza([string]$Ruta) {
    try {
        if (Es-PuntoDeReanalisis $Ruta) { return $false }
        $acl = Get-Acl -LiteralPath $Ruta
        if (-not $acl.AreAccessRulesProtected) { return $false }
        foreach ($r in $acl.Access) {
            if ($r.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value -eq 'S-1-5-19') { return $false }
        }
        if ($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -eq 'S-1-5-19') { return $false }
        return $true
    } catch { return $false }
}
# Carpeta nueva que nace SOLO con SYSTEM y Administradores (sin herencia): la lista de acceso va en la propia creación, sin ventana en la que otra cuenta
# pueda entrar. El padre no debe permitir escritura a LocalService (si no, podría borrarla y sustituirla antes de que se use).
function Nueva-CarpetaProtegida([string]$Ruta) {
    $seg = New-Object System.Security.AccessControl.DirectorySecurity
    $seg.SetAccessRuleProtection($true, $false)
    foreach ($sid in @('S-1-5-18', 'S-1-5-32-544')) {
        $id = New-Object System.Security.Principal.SecurityIdentifier($sid)
        $seg.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($id, 'FullControl', 'ContainerInherit,ObjectInherit', 'None', 'Allow')))
    }
    if ($PSVersionTable.PSVersion.Major -ge 6) { [void][IO.FileSystemAclExtensions]::Create((New-Object System.IO.DirectoryInfo($Ruta)), $seg) }
    else { [void][IO.Directory]::CreateDirectory($Ruta, $seg) }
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
    # H1 (IT-300): se comprime en Destino.parcial y solo un archivo completo y bajado al disco toma el nombre final.
    $parcial = "$Destino.parcial"
    try {
        $ent = [IO.File]::OpenRead($sql)
        try {
            $sal = [IO.File]::Create($parcial)
            try {
                $z = New-Object IO.Compression.GZipStream($sal, [IO.Compression.CompressionMode]::Compress, $true)
                try { $ent.CopyTo($z) } finally { $z.Dispose() }
                $sal.Flush($true)
            } finally { $sal.Dispose() }
        } finally { $ent.Dispose() }
        Move-Item -LiteralPath $parcial -Destination $Destino -Force
    } finally {
        foreach ($f in @($sql, $parcial)) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
    }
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
# ---- Mismo volumen (SPEC-INS-001 §2.1): se compara el volumen REAL, no la letra. Resuelve uniones (junction), vínculos simbólicos, "subst",
# carpetas montadas (un disco montado en C:\datos), unidades de red que en realidad apuntan a este equipo y rutas como \\localhost\c$.
if (-not ('Plataforma.Volumenes' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
namespace Plataforma {
    public static class Volumenes {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string nombre, uint acceso, uint compartir, IntPtr seguridad, uint disposicion, uint banderas, IntPtr plantilla);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder sb, uint largo, uint banderas);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumePathName(string archivo, StringBuilder sb, uint largo);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumeNameForVolumeMountPoint(string puntoMontaje, StringBuilder sb, uint largo);

        // Ruta final real de una carpeta existente (sin uniones, vínculos ni subst), sin el prefijo \\?\ .
        public static string RutaFinal(string ruta) {
            using (SafeFileHandle h = CreateFile(ruta, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) {
                if (h.IsInvalid) throw new IOException("No se pudo abrir " + ruta + " (error " + Marshal.GetLastWin32Error() + ")");
                StringBuilder sb = new StringBuilder(2048);
                uint n = GetFinalPathNameByHandle(h, sb, 2048, 0);
                if (n == 0 || n > 2048) throw new IOException("No se pudo resolver " + ruta);
                string r = sb.ToString();
                if (r.StartsWith(@"\\?\UNC\")) return @"\\" + r.Substring(8);
                if (r.StartsWith(@"\\?\")) return r.Substring(4);
                return r;
            }
        }
        // Identidad del volumen que contiene una ruta local ya resuelta: su GUID de volumen (o el punto de montaje si no lo tiene).
        public static string Volumen(string rutaFinal) {
            StringBuilder punto = new StringBuilder(2048);
            if (!GetVolumePathName(rutaFinal, punto, 2048)) throw new IOException("No se pudo ubicar el volumen de " + rutaFinal);
            StringBuilder guid = new StringBuilder(64);
            string mp = punto.ToString();
            if (!mp.EndsWith(@"\")) mp += @"\";
            if (GetVolumeNameForVolumeMountPoint(mp, guid, 64)) return "volumen:" + guid.ToString().ToLowerInvariant();
            return "punto:" + mp.ToLowerInvariant();
        }
    }
}
"@
}
# Una ruta \\equipo\recurso\... que en realidad es de ESTE equipo se convierte en su ruta local (C$ y demás recursos compartidos locales).
function Ruta-DeEsteEquipo([string]$Ruta) {
    $m = [regex]::Match($Ruta, '^\\\\(?<h>[^\\]+)\\(?<s>[^\\]+)(?<r>(\\.*)?)$')
    if (-not $m.Success) { return $Ruta }
    $h = $m.Groups['h'].Value.ToLowerInvariant(); $local = @('localhost', '127.0.0.1', '::1', '[::1]', $env:COMPUTERNAME.ToLowerInvariant(), [Net.Dns]::GetHostName().ToLowerInvariant())
    $esLocal = $local -contains $h
    if (-not $esLocal) {
        try { $ips = [Net.Dns]::GetHostAddresses([Net.Dns]::GetHostName()) | ForEach-Object { $_.ToString().ToLowerInvariant() }; $esLocal = $ips -contains $h } catch { $esLocal = $false }
    }
    if (-not $esLocal) { return $Ruta }
    $recurso = $m.Groups['s'].Value
    if ($recurso -match '^[A-Za-z]\$$') { return ($recurso.Substring(0, 1) + ':' + $m.Groups['r'].Value + '\') }
    $c = Get-CimInstance Win32_Share -Filter ("Name='" + $recurso.Replace("'", "''") + "'") -ErrorAction SilentlyContinue
    if ($c -and $c.Path) { return ($c.Path.TrimEnd('\') + $m.Groups['r'].Value + '\') }
    return $Ruta
}
# Identidad del volumen real de una ruta (existente o con un ancestro existente).
function Identidad-Volumen([string]$Ruta) {
    $p = $Ruta
    while ($p -and -not (Test-Path -LiteralPath $p)) { $p = Split-Path -Parent $p }
    if (-not $p) { throw "No existe ninguna parte de la ruta $Ruta" }
    for ($i = 0; $i -lt 6; $i++) {
        $p = Ruta-DeEsteEquipo $p
        $final = [Plataforma.Volumenes]::RutaFinal($p)
        $traducida = Ruta-DeEsteEquipo $final
        if ($traducida -ne $final) { $p = $traducida; continue }
        if ($final.StartsWith('\\')) {   # un recurso de red de verdad: la identidad es \\servidor\recurso
            $partes = $final.TrimStart('\').Split('\')
            return ('red:\\' + $partes[0] + '\' + $partes[1]).ToLowerInvariant()
        }
        return [Plataforma.Volumenes]::Volumen($final)
    }
    throw "No se pudo resolver el volumen de $Ruta"
}
# $true si las dos rutas están en el mismo volumen real. Si no se puede resolver alguna, se responde $true (se niega lo dudoso).
function Mismo-Volumen([string]$A, [string]$B) {
    try { return ((Identidad-Volumen $A) -ceq (Identidad-Volumen $B)) } catch { return $true }
}

# Código de sucursal para un nombre de archivo: la parte legible (letras y números; lo demás, un _) más los 8 primeros hexadecimales del SHA-256 del código
# exacto. Así S-1, S.1 y S_1 dan nombres distintos, también con acentos o mayúsculas, e iguales en Linux y Windows.
# ---- Nombres y conservación de los respaldos: plataforma-<servicio>-<sucursal>-AAAAMMDD-HHMMSS.respaldo; todo se calcula por servicio y sucursal.
$script:MinimoRespaldos = 7   # la conservación deja siempre al menos estos respaldos recientes, pasen o no de los días: protege de un salto del reloj
function Sucursal-ParaArchivo([string]$Codigo) {
    $legible = [regex]::Replace($Codigo, '[^A-Za-z0-9]+', '_')
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $hash = ((($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Codigo))) | ForEach-Object { $_.ToString('x2') }) -join '').Substring(0, 8)
    return "${legible}_$hash"
}
# Respaldos válidos de ese servicio y sucursal, del más viejo al más reciente. El nombre se ancla con el servicio y la sucursal ESCAPADOS.
function Listar-Respaldos([string]$Destino, [string]$Servicio, [string]$Sucursal) {
    $patron = '^' + [regex]::Escape("plataforma-$Servicio-$Sucursal-") + '\d{8}-\d{6}\.respaldo$'
    return @(Get-ChildItem -LiteralPath $Destino -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -cmatch $patron } | Sort-Object { $_.Name })
}
# Borra los de más de Dias días (por la fecha del nombre) que no estén entre los Minimo más recientes; devuelve cuántos borró.
function Aplicar-Conservacion([string]$Destino, [string]$Servicio, [string]$Sucursal, [int]$Dias, [int]$Minimo) {
    $limite = [DateTime]::UtcNow.AddDays(-$Dias).ToString('yyyyMMdd-HHmmss')
    $todos = Listar-Respaldos $Destino $Servicio $Sucursal
    $borrados = 0
    for ($i = 0; $i -lt $todos.Count - $Minimo; $i++) {
        $nombre = $todos[$i].Name
        $marca = $nombre.Substring($nombre.Length - 24, 15)
        if ([string]::CompareOrdinal($marca, $limite) -lt 0) { Remove-Item -LiteralPath $todos[$i].FullName -Force; $borrados++ }
    }
    return $borrados
}
# $true si la versión A es estrictamente menor que B (orden natural de números y letras; "1.0" < "1.0-ci.1").
function Version-Menor([string]$A, [string]$B) {
    if ($A -ceq $B) { return $false }
    $ta = @([regex]::Matches($A, '\d+|\D+') | ForEach-Object { $_.Value }); $tb = @([regex]::Matches($B, '\d+|\D+') | ForEach-Object { $_.Value })
    for ($i = 0; $i -lt [Math]::Min($ta.Count, $tb.Count); $i++) {
        if ($ta[$i] -ceq $tb[$i]) { continue }
        if ($ta[$i] -match '^\d+$' -and $tb[$i] -match '^\d+$') { return ([decimal]$ta[$i] -lt [decimal]$tb[$i]) }
        return ([string]::CompareOrdinal($ta[$i], $tb[$i]) -lt 0)
    }
    return ($ta.Count -lt $tb.Count)
}

# ---- Bases de datos (SPEC-INS-001 §2.1): una base es "vacía" solo si no tiene NADA, y solo una base vacía recibe una restauración.
# Devuelve 0 si no tiene tablas, vistas, rutinas, eventos ni disparadores; 1 si tiene algo; 2 si no se pudo comprobar.
function Base-Vacia([string]$Cnf, [string]$Mysql, [string]$Base) {
    $q = "SELECT (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$Base') + (SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema='$Base') + (SELECT COUNT(*) FROM information_schema.events WHERE event_schema='$Base') + (SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema='$Base')"
    $r = Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '-N', '-e', $q)
    if ($r.Codigo -ne 0 -or $r.Salida.Trim() -notmatch '^\d+$') { return 2 }
    if ([int]$r.Salida.Trim() -eq 0) { return 0 }
    return 1
}
# Deja la base recién creada y sin nada.
function Vaciar-Base([string]$Cnf, [string]$Mysql, [string]$Base) {
    $r = Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '-e', "DROP DATABASE IF EXISTS ``$Base``; CREATE DATABASE ``$Base`` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;")
    return ($r.Codigo -eq 0)
}

# ---- Instalación inicial incompleta (IT-1300; en Linux, IT-1279). Una migración inicial puede fallar a medias: MySQL no deshace el DDL y el reintento
# chocaría con «Table … already exists». Al CREAR la base, el instalador deja una MARCA («anfitrión:puerto:base») y la quita solo cuando todas las
# migraciones terminaron. REGLA: ante la duda, NO se borra. Una base que ya existía no recibe marca y no se recrea nunca.
function Identidad-Base([string]$Anfitrion, [int]$PuertoMysql, [string]$Base) { return "${Anfitrion}:${PuertoMysql}:$Base" }
# Una sola lectura: 'propia' (de este anfitrión, puerto y base), 'ninguna' (no está o es de otro destino) o 'ilegible' (está y no se puede leer).
function Leer-MarcaIncompleta([string]$Marca, [string]$Identidad) {
    try { $texto = [IO.File]::ReadAllText($Marca) }
    catch [System.IO.FileNotFoundException] { return 'ninguna' }
    catch [System.IO.DirectoryNotFoundException] { return 'ninguna' }
    catch { return 'ilegible' }
    if ($texto.TrimEnd("`r", "`n") -ceq $Identidad) { return 'propia' }
    return 'ninguna'
}
function Es-MarcaIncompleta([string]$Marca, [string]$Identidad) { return ((Leer-MarcaIncompleta $Marca $Identidad) -ceq 'propia') }
# Archivo nuevo, bajado al disco, reemplazo y lectura de vuelta. $false si algo de eso no se pudo.
function Poner-MarcaIncompleta([string]$Marca, [string]$Identidad) {
    try {
        $b = (New-Object Text.UTF8Encoding($false)).GetBytes("$Identidad`n")
        $fs = New-Object IO.FileStream("$Marca.nueva", [IO.FileMode]::Create, [IO.FileAccess]::Write)
        try { $fs.Write($b, 0, $b.Length); $fs.Flush($true) } finally { $fs.Dispose() }
        Move-Item -LiteralPath "$Marca.nueva" -Destination $Marca -Force -ErrorAction Stop
    } catch { Write-Host "$_"; return $false }
    return (Es-MarcaIncompleta $Marca $Identidad)
}
function Quitar-MarcaIncompleta([string]$Marca) {
    if (-not (Test-Path -LiteralPath $Marca -PathType Leaf)) { return }
    try { Remove-Item -LiteralPath $Marca -Force -ErrorAction Stop } catch { Write-Warning "IT-1300: no se pudo quitar la marca $Marca; bórrela a mano: $_" }
}
# Crea la base SIN «IF NOT EXISTS»: solo un CREATE que termina bien demuestra que la creó esta instalación, y solo entonces pone la marca.
# $false (sin marca) si ya existía o no se pudo crear; quien llama sigue como siempre. La sentencia va en -e (no con «source») para que el código
# de salida sea el de la propia sentencia, como en Vaciar-Base.
function Crear-BaseConMarca([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Marca, [string]$Identidad) {
    $r = Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '-e', "CREATE DATABASE ``$Base`` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;")
    if ($r.Codigo -ne 0) { return $false }
    if (-not (Poner-MarcaIncompleta $Marca $Identidad)) { Fallar "IT-1300: se creó la base '$Base' (vacía) pero no se pudo escribir la marca $Marca; no se migró nada. Repetir no basta: la base ya existe y, sin marca, el instalador no la recreará si la migración falla. Corrija la causa (disco o permisos de la carpeta), borre la base vacía (DROP DATABASE) y vuelva a correr el instalador." }
    return $true
}
# Con la marca de ESTA base, la base tiene que estar vacía: devuelve $true (la creó esta instalación). Sin marca propia devuelve $false y no mira nada.
# Si tiene algo (corrida cortada o datos cargados a mano), no se puede comprobar o la marca no se puede leer, se aborta antes de respaldar, migrar o borrar.
function Comprobar-MarcaIncompleta([string]$Marca, [string]$Identidad, [string]$Cnf, [string]$Mysql, [string]$Base, [string]$Codigo, [string]$Fiscal, [string]$Temporal) {
    $lectura = Leer-MarcaIncompleta $Marca $Identidad
    if ($lectura -ceq 'ninguna') { return $false }
    if ($lectura -cne 'propia') { Fallar "IT-1300: está el archivo $Marca pero no se pudo leer. No se tocó la base '$Base': no se migró ni se borró nada. Corrija la causa (permisos u otro programa que lo tiene abierto) y vuelva a correr el instalador." }
    if ((Clasificar-Base $Cnf $Mysql $Base $Codigo $Fiscal $Temporal) -ceq 'vacia') { return $true }
    Fallar "IT-1300: la base '$Base' es de una instalación inicial que no terminó, pero ya tiene contenido (una corrida cortada o datos cargados a mano) o no se pudo comprobar. No se tocó la base: no se migró ni se borró nada. Si es la base correcta y quiere conservarla, borre el archivo $Marca y vuelva a correr el instalador; si no tiene nada que conservar, bórrela (DROP DATABASE) y repita."
}
# El mismo nombre de candado que usa el comando «migrar».
function Nombre-CandadoMigracion([string]$Base) { return "plataforma_migraciones:$($Base.ToLowerInvariant())" }
# $true solo si ahora mismo nadie lo tiene; un error es $false. No espera: verlo ocupado una vez basta para no borrar.
function Candado-MigracionLibre([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Temporal) {
    $r = Consultar-Sql $Cnf $Mysql "SELECT IS_FREE_LOCK('$(Nombre-CandadoMigracion $Base)');" $Temporal
    return ($r.Codigo -eq 0 -and "$($r.Salida)".Trim() -ceq '1')
}
# Recrea la base vacía con el candado de migraciones tomado en la MISMA sesión que el DROP (GET_LOCK sin espera): si otro lo tiene, no se borra nada y un
# «migrar» que llegue después espera hasta que termine. Devuelve 'recreada', 'ocupada' o 'fallo'.
function Recrear-ConCandado([string]$Cnf, [string]$Mysql, [string]$Base) {
    $sql = "SET @libre = GET_LOCK('$(Nombre-CandadoMigracion $Base)', 0); " +
        "SET @orden = IF(@libre = 1, 'DROP DATABASE ``$Base``', 'DO 0'); PREPARE s FROM @orden; EXECUTE s; DEALLOCATE PREPARE s; " +
        "SET @orden = IF(@libre = 1, 'CREATE DATABASE ``$Base`` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci', 'DO 0'); PREPARE s FROM @orden; EXECUTE s; DEALLOCATE PREPARE s; " +
        "SELECT IF(@libre = 1, 'recreada', 'ocupada');"
    $r = Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '-N', '-e', $sql)
    if ($r.Codigo -eq 0 -and @('recreada', 'ocupada') -ccontains "$($r.Salida)".Trim()) { return "$($r.Salida)".Trim() }
    return 'fallo'
}
# Vuelca la base en $Destino y devuelve el SQL sin su línea de cierre (lleva la hora), para comparar dos volcados. $null, y sin dejar el archivo, si no se
# pudo volcar o el volcado no termina con «-- Dump completed» (está cortado).
function Volcar-Completo([string]$Cnf, [string]$Mysqldump, [string]$Base, [string]$Destino) {
    $sql = $null
    try {
        if (Volcar-Base $Cnf $Mysqldump $Base $Destino) {
            $entrada = [IO.File]::OpenRead($Destino)
            try {
                $lector = New-Object IO.StreamReader((New-Object IO.Compression.GZipStream($entrada, [IO.Compression.CompressionMode]::Decompress)))
                try { $texto = $lector.ReadToEnd() } finally { $lector.Dispose() }
            } finally { $entrada.Dispose() }
            $cierre = [regex]::Match($texto, '(?m)^-- Dump completed[^\r\n]*\s*\z')
            if ($cierre.Success) { $sql = $texto.Substring(0, $cierre.Index) }
        }
    } catch { Write-Host "$_" }
    if ($null -eq $sql) { Remove-Item -LiteralPath $Destino -Force -ErrorAction SilentlyContinue }
    return $sql
}
# Migra una base que no tenía datos. $Migrar es el comando de migrar y devuelve $true (terminó bien) o $false (terminó con error). Si falla, la base se
# recrea vacía SOLO si: tiene la marca (la creó esta instalación), estaba vacía justo antes, «migrar» devolvió error en esta corrida (una excepción no da
# permiso), el candado de migraciones no se vio ocupado ni una vez, quedó volcada entera en $Respaldos y, justo antes de borrar, sigue sin sucursales y
# con el mismo contenido que se volcó. En cualquier otro caso no se borra nada. Siempre termina con error si las migraciones no terminaron.
function Migrar-ConMarca {
    param([string]$Marca, [string]$Identidad, [string]$Cnf, [string]$Mysql, [string]$Mysqldump, [string]$Base, [string]$Codigo, [string]$Fiscal,
          [string]$Temporal, [string]$Respaldos, [scriptblock]$Migrar)
    $creada = Comprobar-MarcaIncompleta $Marca $Identidad $Cnf $Mysql $Base $Codigo $Fiscal $Temporal
    $vistoOcupado = $creada -and -not (Candado-MigracionLibre $Cnf $Mysql $Base $Temporal)
    $salida = @(& $Migrar)
    if ($salida.Count -eq 0 -or $salida[-1] -isnot [bool]) { Fallar "Las migraciones fallaron o no se pudo saber cómo terminaron. No se tocó la base '$Base'. Revise el registro antes de repetir." }
    if ($salida[-1]) { Quitar-MarcaIncompleta $Marca; return }

    $fallaron = 'Las migraciones fallaron'
    $sinTocar = "No se tocó la base '$Base':"
    $aMano = 'Puede haber quedado a medias y repetir puede fallar con «already exists»: si no tiene nada que conservar, borre la base (DROP DATABASE) y vuelva a correr el instalador, que la crea de nuevo.'
    # Solo estos dos estados (sin ninguna sucursal) se pueden borrar.
    $borrables = @('ajena', 'sin_sucursal')
    $estado = Clasificar-Base $Cnf $Mysql $Base $Codigo $Fiscal $Temporal
    if ($estado -ceq 'vacia') { Fallar "$fallaron y la base '$Base' sigue vacía. Corrija la causa y vuelva a correr el instalador." }
    if (-not $creada) { Fallar "$fallaron. $sinTocar esta instalación no la creó (ya existía), así que no la recrea. Corrija la causa. $aMano" }
    # Con sucursales o sin poder ver qué tiene, alguien pudo escribir datos: no se borra.
    $conDatos = "$fallaron. $sinTocar no se pudo comprobar su contenido o ya tiene sucursales. Corrija la causa. $aMano"
    if ($borrables -cnotcontains $estado) { Fallar $conDatos }
    $ocupado = "$fallaron. $sinTocar otro proceso tuvo el candado de migraciones (la estaba migrando). Espere a que termine. $aMano"
    if ($vistoOcupado -or -not (Candado-MigracionLibre $Cnf $Mysql $Base $Temporal)) { Fallar $ocupado }
    $destino = Join-Path $Respaldos ("{0}-{1}-antes-de-recrear.sql.gz" -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'), $PID)
    $volcado = Volcar-Completo $Cnf $Mysqldump $Base $destino
    if ($null -eq $volcado) { Fallar "$fallaron. $sinTocar no se pudo volcar entera antes de borrarla. Corrija la causa (espacio en $Respaldos, permisos de la cuenta de migrar). $aMano" }
    # El volcado tarda: justo antes de borrar se mira otra vez que el contenido sea el volcado y que siga sin sucursales.
    $revision = Volcar-Completo $Cnf $Mysqldump $Base (Join-Path $Temporal 'revision.sql.gz')
    if ($null -eq $revision -or $revision -cne $volcado) { Fallar "$fallaron. $sinTocar su contenido cambió mientras se volcaba, o no se pudo volver a comprobar (volcado en $destino). $aMano" }
    if ($borrables -cnotcontains (Clasificar-Base $Cnf $Mysql $Base $Codigo $Fiscal $Temporal)) { Fallar $conDatos }
    $recreada = Recrear-ConCandado $Cnf $Mysql $Base
    if ($recreada -ceq 'ocupada') { Fallar $ocupado }
    if ($recreada -cne 'recreada' -or (Clasificar-Base $Cnf $Mysql $Base $Codigo $Fiscal $Temporal) -cne 'vacia') {
        Fallar "$fallaron y no se pudo recrear la base '$Base' vacía (lo que tenía quedó en $destino). Si no tiene nada que conservar, borre la base (DROP DATABASE) y vuelva a correr el instalador, que la crea de nuevo."
    }
    Escribir-Registro "IT-1300: base '$Base' recreada vacía; volcado previo en $destino"
    Fallar "$fallaron. La base '$Base', creada por esta instalación, se recreó vacía (lo que tenía quedó en $destino). Corrija la causa y vuelva a correr el instalador (es repetible)."
}

# Comprueba que la base está vacía ANTES de tocarla (1: tiene algo; 2: no se pudo comprobar; en ambos casos no se toca) y solo entonces marca
# $script:baseCargada (el instalador la vaciará si algo falla después) y carga el volcado. 3: no se pudo cargar. 0: cargada.
function Cargar-EnBaseVacia([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Gz, [string]$Temporal) {
    $rc = Base-Vacia $Cnf $Mysql $Base
    if ($rc -ne 0) { return $rc }
    $script:baseCargada = $true
    if (-not (Cargar-Base $Cnf $Mysql $Base $Gz $Temporal)) { return 3 }
    return 0
}

# ---- Base elegida en una instalación nueva (SPEC-INS-001 §5.1, D-23). Nada de esto cambia la base ni las cuentas.
# SQL desde un archivo UTF-8 sin BOM (los valores pueden llevar acentos o comillas); Temporal es una carpeta protegida.
function Consultar-Sql([string]$Cnf, [string]$Mysql, [string]$Sql, [string]$Temporal) {
    $archivo = Join-Path $Temporal ('c' + [Guid]::NewGuid().ToString('N') + '.sql')
    [IO.File]::WriteAllText($archivo, $Sql, (New-Object System.Text.UTF8Encoding($false)))
    try { return (Invoke-Nativo $Mysql @("--defaults-extra-file=$Cnf", '--default-character-set=utf8mb4', '-N', '-B', '-e', ('source ' + $archivo.Replace('\', '/')))) }
    finally { Remove-Item -LiteralPath $archivo -Force -ErrorAction SilentlyContinue }
}
# IN-5: en GRANT y REVOKE ... ON `base`.*, "_" es un comodín (daría también las bases parecidas) salvo que se escape. Con partial_revokes=ON el
# nombre ya es literal y escaparlo nombraría otra base. Devuelve el nombre tal como va en esas sentencias, o $null si no se puede saber.
function Base-EnPermisos([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Temporal) {
    $r = Consultar-Sql $Cnf $Mysql 'SELECT @@GLOBAL.partial_revokes;' $Temporal
    if ($r.Codigo -ne 0) { return $null }
    switch ("$($r.Salida)".Trim()) { '0' { return $Base.Replace('_', '\_') } '1' { return $Base } default { return $null } }
}
# Lo que la cuenta de $Cnf (que ve sus propios privilegios) tiene concedido sobre el nombre sin escapar, separado por comas; '' si no tiene y $null si no se puede saber.
function Permisos-SinEscapar([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Temporal) {
    $r = Consultar-Sql $Cnf $Mysql "SELECT IFNULL(GROUP_CONCAT(DISTINCT PRIVILEGE_TYPE SEPARATOR ', '), '') FROM information_schema.schema_privileges WHERE TABLE_SCHEMA = $(Texto-Sql $Base);" $Temporal
    if ($r.Codigo -ne 0) { return $null }
    return "$($r.Salida)".Trim()
}
# La condición SQL de «la misma sucursal» (D-P4): mismo código Y mismo identificador fiscal, sin distinguir mayúsculas.
function Condicion-MismaSucursal([string]$Codigo, [string]$Fiscal) {
    return "s.codigo COLLATE utf8mb4_0900_as_ci = $(Texto-Sql $Codigo) AND e.identificador_fiscal COLLATE utf8mb4_0900_as_ci = $(Texto-Sql $Fiscal)"
}
# Devuelve vacia (o no existe), ajena (datos de otra aplicación), sin_sucursal (estructura de la plataforma sin ninguna sucursal), otra_sucursal,
# misma_sucursal o indeterminada (error, o una cuenta que no alcanza a ver todo lo que la base puede tener).
function Clasificar-Base([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Codigo, [string]$Fiscal, [string]$Temporal) {
    try {
        # Sin estos privilegios information_schema calla objetos y una base con datos parecería vacía.
        $yo = "CONCAT('''', REPLACE(CURRENT_USER(), '@', '''@'''), '''')"
        $r = Consultar-Sql $Cnf $Mysql "SELECT COUNT(DISTINCT p.t) FROM (SELECT PRIVILEGE_TYPE t FROM information_schema.user_privileges WHERE GRANTEE = $yo UNION ALL SELECT PRIVILEGE_TYPE FROM information_schema.schema_privileges WHERE GRANTEE = $yo AND '$Base' LIKE TABLE_SCHEMA) p WHERE p.t IN ('SELECT','EXECUTE','EVENT','TRIGGER');" $Temporal
        if ($r.Codigo -ne 0 -or $r.Salida.Trim() -ne '4') { return 'indeterminada' }
        $vacia = Base-Vacia $Cnf $Mysql $Base
        if ($vacia -eq 0) { return 'vacia' }
        if ($vacia -ne 1) { return 'indeterminada' }
        $r = Consultar-Sql $Cnf $Mysql "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = '$Base' AND table_type = 'BASE TABLE' AND table_name IN ('core_migracion','core_empresa','core_sucursal');" $Temporal
        if ($r.Codigo -ne 0 -or $r.Salida.Trim() -notmatch '^\d+$') { return 'indeterminada' }
        if ([int]$r.Salida.Trim() -ne 3) { return 'ajena' }
        $condicion = Condicion-MismaSucursal $Codigo $Fiscal
        $r = Consultar-Sql $Cnf $Mysql "SELECT CONCAT(COUNT(*), ' ', COALESCE(SUM($condicion), 0)) FROM ``$Base``.core_sucursal s LEFT JOIN ``$Base``.core_empresa e ON e.id = s.empresa_id;" $Temporal
        if ($r.Codigo -ne 0 -or $r.Salida.Trim() -notmatch '^(\d+) (\d+)$') { return 'indeterminada' }
        $total = [int]$Matches[1]; $propias = [int]$Matches[2]
        if ($total -eq 0) { return 'sin_sucursal' }
        if ($propias -gt 0) { return 'misma_sucursal' }
        return 'otra_sucursal'
    } catch { return 'indeterminada' }
}
# Nombre de la organización de esa sucursal en la base ('' si no está); $null si no se pudo leer. Viaja en hexadecimal para no perder acentos.
function Organizacion-DeLaSucursal([string]$Cnf, [string]$Mysql, [string]$Base, [string]$Codigo, [string]$Fiscal, [string]$Temporal) {
    $condicion = Condicion-MismaSucursal $Codigo $Fiscal
    $r = Consultar-Sql $Cnf $Mysql "SELECT HEX(o.nombre) FROM ``$Base``.core_sucursal s JOIN ``$Base``.core_empresa e ON e.id = s.empresa_id JOIN ``$Base``.core_organizacion o ON o.id = e.organizacion_id WHERE $condicion ORDER BY s.creado_en LIMIT 1;" $Temporal
    if ($r.Codigo -ne 0) { return $null }
    $hex = $r.Salida.Trim()
    if (-not $hex) { return '' }
    if ($hex -notmatch '^([0-9A-Fa-f]{2})+$') { return $null }
    $bytes = New-Object byte[] ($hex.Length / 2)
    for ($i = 0; $i -lt $bytes.Length; $i++) { $bytes[$i] = [Convert]::ToByte($hex.Substring($i * 2, 2), 16) }
    return [Text.Encoding]::UTF8.GetString($bytes)
}
# D-P5: «instalación nueva» es la que no tiene en esta carpeta la configuración guardada de esa misma base.
function Leer-Guardados([string]$Archivo) {
    $g = @{}
    if (Test-Path -LiteralPath $Archivo) { foreach ($l in [IO.File]::ReadAllLines($Archivo)) { $i = $l.IndexOf('='); if ($i -gt 0) { $g[$l.Substring(0, $i)] = $l.Substring($i + 1) } } }
    return $g
}
function Destino-Guardado($Guardados, [string]$Base, [string]$Modo, [string]$Anfitrion, [int]$PuertoMysql) {
    return ($Guardados['BASE'] -eq $Base -and $Guardados['MYSQL_MODO'] -eq $Modo -and $Guardados['MYSQL_ANF'] -eq $Anfitrion -and $Guardados['MYSQL_PUERTO'] -eq "$PuertoMysql")
}
function Sucursal-Guardada($Guardados, [string]$Codigo, [string]$Fiscal) {
    return ($Guardados['SUC_CODIGO'] -eq $Codigo -and $Guardados['FISCAL'] -ceq $Fiscal)
}

# ---- DEC-209, R5: al actualizar (o reinstalar sobre una instalación) el puerto y las opciones de respaldo omitidos son los instalados, nunca los de omisión.
# Devuelve el valor guardado, o $null si no se puede leer (sin la clave o con un valor no válido).
function Leer-Opcion($Guardados, [string]$Clave, [string]$Patron) {
    if (-not $Guardados.ContainsKey($Clave)) { return $null }
    $v = [string]$Guardados[$Clave]
    if ($v -cnotmatch $Patron -or $v.Contains('..')) { return $null }
    return $v
}
# $Dados: los parámetros que sí se dieron ($PSBoundParameters). $Omision: los valores que el guion trae para lo demás. Devuelve Puerto, Destino, Hora y
# Dias a usar: lo dado manda; lo omitido sale de $Archivo. Lo omitido que no se pueda leer queda en Faltan. La hora y los días solo hacen falta si hay
# (o puede haber) destino.
function Conservar-Opciones([string]$Archivo, $Dados, $Omision) {
    $g = @{}
    try { $g = Leer-Guardados $Archivo } catch { $g = @{} }
    $r = @{ Puerto = $Omision.Puerto; Destino = $Omision.Destino; Hora = $Omision.Hora; Dias = $Omision.Dias }
    $faltan = New-Object System.Collections.Generic.List[string]; $destinoIlegible = $false
    if (-not $Dados.ContainsKey('Puerto')) {
        $v = Leer-Opcion $g 'PUERTO' '^[1-9][0-9]{0,4}$'
        if ($null -ne $v -and [int]$v -le 65535) { $r.Puerto = [int]$v } else { $faltan.Add('-Puerto') }
    }
    if (-not $Dados.ContainsKey('RespaldoDestino')) {
        $v = Leer-Opcion $g 'RESP_DESTINO' '^(([A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)[^''"`$;&|<>]*)?$'
        if ($null -ne $v) { $r.Destino = $v } else { $destinoIlegible = $true; $faltan.Add('-RespaldoDestino') }
    }
    if (-not $Dados.ContainsKey('RespaldoHora')) {
        $v = Leer-Opcion $g 'RESP_HORA' '^([01][0-9]|2[0-3]):[0-5][0-9]$'
        if ($null -ne $v) { $r.Hora = $v } elseif ($destinoIlegible -or $r.Destino) { $faltan.Add('-RespaldoHora') }
    }
    if (-not $Dados.ContainsKey('RespaldoDias')) {
        $v = Leer-Opcion $g 'RESP_DIAS' '^[1-9][0-9]{0,3}$'
        if ($null -ne $v -and [int]$v -le 3650) { $r.Dias = [int]$v } elseif ($destinoIlegible -or $r.Destino) { $faltan.Add('-RespaldoDias') }
    }
    $r.Faltan = ($faltan -join ' ')
    $r.Nota = ''; if ($destinoIlegible) { $r.Nota = " (-RespaldoDestino '' si esta instalación no tiene respaldo programado)" }
    return $r
}

# ---- DEC-209, R6: respaldos previos a una actualización (AAAAMMDD-HHMMSS-v<versión>.sql.gz). Los «antes-de-recuperar» y lo demás no se tocan.
$script:RespaldosPrevios = 3
# Deja el recién hecho (nunca se borra, diga lo que diga el reloj) y los más recientes por su nombre, hasta $script:RespaldosPrevios en total;
# devuelve cuántos borró. Si el recién hecho no está, no borra nada y falla.
function Conservar-Previos([string]$Directorio, [string]$Recien) {
    if (-not (Test-Path -LiteralPath $Recien -PathType Leaf)) { throw "No está el respaldo previo recién hecho: $Recien" }
    $nombre = Split-Path -Leaf $Recien
    $otros = @(Get-ChildItem -LiteralPath $Directorio -File | Where-Object { $_.Name -match '^\d{8}-\d{6}-v.+\.sql\.gz$' -and $_.Name -ne $nombre } | Sort-Object { $_.Name })
    # H1 (IT-300): los parciales que dejó un apagón no son respaldos; se quitan aquí, con una actualización ya terminada.
    Get-ChildItem -LiteralPath $Directorio -File | Where-Object { $_.Name -match '\.(sql\.gz\.parcial|parcial\.sql)$' } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
    $borrados = 0
    for ($i = 0; $i -lt $otros.Count - ($script:RespaldosPrevios - 1); $i++) { Remove-Item -LiteralPath $otros[$i].FullName -Force; $borrados++ }
    return $borrados
}

# ---- Autoridad local con nombres limitados (DEC-212, N-03; ADR-016 §10). Las PC confían en ella solo para los nombres dados en -Direccion,
# localhost, las IP de los rangos locales y las IP dadas fuera de ellos. La lista se guarda junto a la autoridad (pki\autoridad-local.nombres) con
# el mismo formato que en Linux: «DNS:nombre» o «IP:dirección/prefijo», una por línea y ordenadas (orden ordinal).
$script:RangosLocales = @('10.0.0.0/8', '127.0.0.0/8', '172.16.0.0/12', '192.168.0.0/16', '::1/128')
function Ipv4-Local([string]$Ip) {
    $b = ([Net.IPAddress]::Parse($Ip)).GetAddressBytes()
    return ($b[0] -eq 10 -or $b[0] -eq 127 -or ($b[0] -eq 172 -and $b[1] -ge 16 -and $b[1] -le 31) -or ($b[0] -eq 192 -and $b[1] -eq 168))
}
# Las restricciones que necesita una autoridad para esas direcciones (y siempre localhost y los rangos locales).
function Nombres-Autoridad([string[]]$Direcciones) {
    $l = New-Object System.Collections.Generic.List[string]
    foreach ($r in $script:RangosLocales) { $l.Add("IP:$r") }
    $l.Add('DNS:localhost')
    foreach ($d in $Direcciones) {
        $d = $d.ToLowerInvariant()
        if ($d.Contains(':')) { if ($d -ne '::1') { $l.Add("IP:$d/128") } }
        elseif ($d -match '^(\d{1,3}\.){3}\d{1,3}$') { if (-not (Ipv4-Local $d)) { $l.Add("IP:$d/32") } }
        else { $l.Add("DNS:$d") }
    }
    $u = [string[]]@($l | Select-Object -Unique)
    [Array]::Sort($u, [StringComparer]::Ordinal)
    return $u
}
# Las direcciones que la autoridad de $Archivo NO admite (vacío si las admite todas).
function Autoridad-NoAdmite([string]$Archivo, [string[]]$Direcciones) {
    $tiene = @([IO.File]::ReadAllLines($Archivo) | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    return @(Nombres-Autoridad $Direcciones | Where-Object { $tiene -cnotcontains $_ })
}
# Extensión nameConstraints (2.5.29.30, crítica) con esas restricciones como subárboles permitidos, codificada en DER a mano: .NET no la construye.
function Der-Tlv([int]$Etiqueta, [byte[]]$Valor) {
    $n = $Valor.Length; $largo = New-Object System.Collections.Generic.List[byte]
    if ($n -lt 128) { $largo.Add([byte]$n) }
    else { $partes = @(); while ($n -gt 0) { $partes = @([byte]($n -band 0xFF)) + $partes; $n = $n -shr 8 }; $largo.Add([byte](0x80 -bor $partes.Count)); foreach ($p in $partes) { $largo.Add($p) } }
    return [byte[]](@([byte]$Etiqueta) + $largo.ToArray() + $Valor)
}
function Extension-NombresAutoridad([string[]]$Restricciones) {
    $subarboles = New-Object System.Collections.Generic.List[byte]
    foreach ($r in $Restricciones) {
        if ($r.StartsWith('DNS:')) { $nombre = Der-Tlv 0x82 ([Text.Encoding]::ASCII.GetBytes($r.Substring(4))) }
        else {
            $partes = $r.Substring(3).Split('/'); $ip = ([Net.IPAddress]::Parse($partes[0])).GetAddressBytes(); $prefijo = [int]$partes[1]
            $mascara = New-Object byte[] $ip.Length
            for ($i = 0; $i -lt $ip.Length; $i++) { $bits = [Math]::Max(0, [Math]::Min(8, $prefijo - 8 * $i)); $mascara[$i] = [byte]((0xFF -shl (8 - $bits)) -band 0xFF) }
            $nombre = Der-Tlv 0x87 ([byte[]]($ip + $mascara))
        }
        $subarboles.AddRange([byte[]](Der-Tlv 0x30 $nombre))
    }
    $valor = Der-Tlv 0x30 (Der-Tlv 0xA0 $subarboles.ToArray())
    return (New-Object System.Security.Cryptography.X509Certificates.X509Extension -ArgumentList '2.5.29.30', ([byte[]]$valor), $true)
}

# IT-589 (DEC-269, DEC-270): banderas.json junto a index.html. Solo la instalación marcada demo lo tiene; los permisos los sigue aplicando el servidor.
# Cualquier otra marca, también vacía o ilegible, lo quita. Taller va encendido en lo compilado (DEC-336): el archivo de la demo solo hace falta para
# facturación (fis); se conserva taller en true por redundancia.
function Banderas-Demo([string]$Carpeta, [string]$Tipo) {
    $archivo = Join-Path $Carpeta 'wwwroot\banderas.json'
    if ($Tipo -cne 'demo') { if (Test-Path -LiteralPath $archivo) { Remove-Item -LiteralPath $archivo -Force }; return }
    [IO.File]::WriteAllText($archivo, '{"banderas":{"taller":true,"fis":true}}' + "`n")
}

# IT-591 (DEC-271): solo la instalación marcada demo configura el adaptador de CFDI Express, y solo en el ambiente «test» del proveedor (sandbox).
# Las variables van en el valor Environment de la clave del servicio, junto a las demás; la instalación normal no las tiene. Sin llave: la llave
# sk_test_ la captura el dueño en Configuración fiscal → Proveedor y el servidor la guarda cifrada en su base.
$FiscalDemoVariables = [string[]]@(
    'Plataforma__Fiscal__CfdiExpress__Activo=true',
    'Plataforma__Fiscal__CfdiExpress__Ambiente=test',
    'Plataforma__Fiscal__CfdiExpress__UrlBase=https://api.cfdi.express',
    'Plataforma__Fiscal__CfdiExpress__VigenciaClaveHoras=72')
function Fiscal-Demo([string]$ClaveServicio, [string]$Tipo) {  # $true si cambió (hay que reiniciar el servicio)
    $p = Get-ItemProperty -Path $ClaveServicio -Name Environment -ErrorAction SilentlyContinue
    $actual = [string[]]@(); if ($p) { $actual = [string[]]@($p.Environment) }
    $sin = [string[]]@($actual | Where-Object { -not $_.StartsWith('Plataforma__Fiscal__CfdiExpress__', [StringComparison]::Ordinal) })
    $nuevo = $sin; if ($Tipo -ceq 'demo') { $nuevo = [string[]]@($sin + $FiscalDemoVariables) }
    if (($actual -join "`n") -ceq ($nuevo -join "`n")) { return $false }
    if (-not $p) { return $false }   # sin servicio configurado no hay nada que ajustar
    Set-ItemProperty -Path $ClaveServicio -Name Environment -Value $nuevo -Type MultiString
    return $true
}

# Reemplazo atómico de un archivo (DEC-314): [IO.File]::Replace sustituye el destino de una sola operación del sistema; si falla, el destino queda como estaba.
# Move-Item -Force en Windows PowerShell 5.1 borra el destino y luego mueve: un fallo entre las dos dejaría sin el archivo vigente.
function Reemplazar-Archivo([string]$Nuevo, [string]$Destino) {
    if (Test-Path -LiteralPath $Destino) { [IO.File]::Replace($Nuevo, $Destino, [NullString]::Value) }
    else { [IO.File]::Move($Nuevo, $Destino) }
}

# DEC-314, ADR-018 decisión 9: emisión del certificado del servidor. La usan el instalador y la tarea diaria de renovación, para que no haya
# dos copias que diverjan. Emite con la autoridad local ya cargada ($Autoridad, con su llave) un certificado de $Dias días (730 de omisión)
# para los nombres de $SanTexto ("DNS:a,DNS:b,IP:x", el formato de pki\servidor.san). Escribe servidor.pfx, servidor.crt y servidor.san con un
# temporal en la misma carpeta y un renombrado encima: quien los lea (el servicio web) nunca ve un archivo a medias, y si algo falla no se toca ninguno.
# Primero se renombra el .pfx y al final el .crt: si algo se corta entre los dos, el .crt sigue viejo y la tarea lo vuelve a intentar.
# Los temporales nacen dentro de pki y heredan sus permisos (el servicio solo lee: Proteger-Ruta $pki ... 'RX'). Devuelve el certificado nuevo.
function Emitir-CertificadoServidor($Autoridad, [string]$Pki, [string]$SanTexto, [string]$Cn, [string]$PfxClave, [int]$Dias = 730) {
    Add-Type -AssemblyName System.Security
    $X = 'System.Security.Cryptography.X509Certificates'
    $dns = New-Object System.Collections.Generic.List[string]; $ipsSan = New-Object System.Collections.Generic.List[string]
    foreach ($e in ($SanTexto -split ',')) {
        $e = $e.Trim()
        if ($e.StartsWith('DNS:')) { $dns.Add($e.Substring(4)) } elseif ($e.StartsWith('IP:')) { $ipsSan.Add($e.Substring(3)) }
    }
    if ($dns.Count + $ipsSan.Count -eq 0) { Fallar 'La lista de nombres del certificado del servidor está vacía.' }
    $pfxNuevo = Join-Path $Pki '.servidor.pfx.nuevo'; $crtNuevo = Join-Path $Pki '.servidor.crt.nuevo'; $sanNuevo = Join-Path $Pki '.servidor.san.nuevo'
    try {
        $rsa = [Security.Cryptography.RSA]::Create(2048)
        $req = New-Object "$X.CertificateRequest" -ArgumentList "CN=$Cn", $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
        [void]$req.CertificateExtensions.Add((New-Object "$X.X509BasicConstraintsExtension" -ArgumentList $false, $false, 0, $true))
        [void]$req.CertificateExtensions.Add((New-Object "$X.X509KeyUsageExtension" -ArgumentList ([Security.Cryptography.X509Certificates.X509KeyUsageFlags]'DigitalSignature, KeyEncipherment'), $true))
        $oids = New-Object Security.Cryptography.OidCollection; [void]$oids.Add((New-Object Security.Cryptography.Oid '1.3.6.1.5.5.7.3.1'))
        [void]$req.CertificateExtensions.Add((New-Object "$X.X509EnhancedKeyUsageExtension" -ArgumentList $oids, $false))
        [void]$req.CertificateExtensions.Add((New-Object "$X.X509SubjectKeyIdentifierExtension" -ArgumentList $req.PublicKey, $false))
        $sab = New-Object "$X.SubjectAlternativeNameBuilder"
        foreach ($n in ($dns | Sort-Object -Unique)) { $sab.AddDnsName($n) }
        foreach ($i in ($ipsSan | Sort-Object -Unique)) { $sab.AddIpAddress([Net.IPAddress]::Parse($i)) }
        [void]$req.CertificateExtensions.Add($sab.Build())
        if ($Autoridad.NotAfter.ToUniversalTime() -lt [DateTime]::UtcNow.AddDays($Dias)) {
            Fallar "La autoridad local vence el $($Autoridad.NotAfter.ToUniversalTime().ToString('yyyy-MM-dd')), antes de los $Dias días del certificado del servidor: no se puede emitir. Renueve la autoridad con -RenovarAutoridad (y repita confiar-pc.ps1 en cada PC)."
        }
        $serie = New-Object byte[] 8; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($serie); $serie[0] = $serie[0] -band 0x7F
        $hoja = $req.Create($Autoridad, [DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddDays($Dias), $serie)
        $conLlave = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::CopyWithPrivateKey($hoja, $rsa)
        [IO.File]::WriteAllBytes($pfxNuevo, $conLlave.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $PfxClave))
        [IO.File]::WriteAllText($crtNuevo, (Certificado-APem $hoja))
        [IO.File]::WriteAllText($sanNuevo, $SanTexto + "`n")
        Reemplazar-Archivo $pfxNuevo (Join-Path $Pki 'servidor.pfx')
        Reemplazar-Archivo $crtNuevo (Join-Path $Pki 'servidor.crt')
        Reemplazar-Archivo $sanNuevo (Join-Path $Pki 'servidor.san')
    } finally {
        foreach ($t in @($pfxNuevo, $crtNuevo, $sanNuevo)) { if (Test-Path -LiteralPath $t) { Remove-Item -LiteralPath $t -Force -ErrorAction SilentlyContinue } }
    }
    return $hoja
}
