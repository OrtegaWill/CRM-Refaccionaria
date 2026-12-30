<#
.SYNOPSIS
Hace que el servidor de esta sucursal confíe en la autoridad de un central en red local, SOLO para el enlace (SPEC-INS-001 §2, DEC-342, IT-1265).
La guarda en <carpeta>\pki\autoridad-central.crt; nunca toca el almacén de certificados de Windows. Equivale a confiar-central.sh de Linux.

.DESCRIPTION
-Archivo A -Huella H -Nombre N [-IpCertificado I] [-IpCentral I] [-Puerto P]   comprueba la autoridad, la guarda, escribe hosts, reinicia el servicio y prueba
-Probar -Url https://NOMBRE[:PUERTO]   no cambia nada: dice PASA o FALLA en cuatro pasos. Sirve también con un central público
-Quitar H                              retira la autoridad con esa huella; si no queda ninguna, también la línea de hosts
-Carpeta C                             carpeta de la instalación (C:\Plataforma por omisión)

-Huella es la SHA-256 completa que muestra el central. Es obligatoria y debe llegar por OTRO medio que el archivo (en papel o por teléfono). Se ignoran
espacios, dos puntos, mayúsculas y el prefijo SHA256:. -IpCertificado es la IP que el central incluyó con --ip, si la incluyó. -IpCentral es la IPv4
por la que ESTA sucursal llega al central (local, de la VPN o del router). Repetir con otra autoridad la agrega sin quitar la primera (dos como máximo).
Códigos de salida: 0 correcto; 1 guardada, pero la prueba de salud falló (en -Probar: algún paso falló); 2 uso; 3 se niega sin cambiar nada.
Compatible con Windows PowerShell 5.1 y PowerShell 7. Se corre como administrador.
.EXAMPLE
.\confiar-central.ps1 -Archivo .\autoridad-central.crt -Huella "AA:BB:..." -Nombre central.ejemplo.test -IpCentral 192.168.1.20
.\confiar-central.ps1 -Probar -Url https://central.ejemplo.test
#>
[CmdletBinding()]
param(
    [string]$Archivo = '',
    [string]$Huella = '',
    [string]$Nombre = '',
    [string]$IpCertificado = '',
    [string]$IpCentral = '',
    [string]$Puerto = '443',
    [switch]$Probar,
    [string]$Url = '',
    [string]$Quitar = '',
    [string]$Carpeta = 'C:\Plataforma',
    [Parameter(ValueFromRemainingArguments)][string[]]$Sobra = @()
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'lib\comun.ps1')
$dados = @($PSBoundParameters.Keys)
function Uso([string]$Texto) { [Console]::Error.WriteLine("ERROR: $Texto (vea Get-Help .\confiar-central.ps1)"); exit 2 }
function Niega([string]$Texto) { Escribir-Registro "confiar-central SE NIEGA: $Texto"; [Console]::Error.WriteLine("ERROR: $Texto No se cambió nada."); exit 3 }
function Termina-ConError([string]$Texto) { Escribir-Registro "ERROR: $Texto"; [Console]::Error.WriteLine("ERROR: $Texto"); exit 1 }

# ---------------------------------------------------------------- parámetros
function Solo-Con([string]$Modo, [string[]]$Admitidos) { foreach ($d in $dados) { if ($Admitidos -notcontains $d) { Uso "-$d no va con $Modo" } } }
function Normalizar-Huella([string]$Texto) {  # 64 hexadecimales en mayúsculas, o vacío
    $h = (($Texto -replace '\s', '').ToUpperInvariant() -replace '^SHA256:', '') -replace ':', ''
    if ($h -cmatch '\A[0-9A-F]{64}\z') { return $h }
    return ''
}
function Es-Ipv4([string]$Texto) {
    if ($Texto -notmatch '\A(0|[1-9][0-9]{0,2})(\.(0|[1-9][0-9]{0,2})){3}\z') { return $false }
    foreach ($p in $Texto.Split('.')) { if ([int]$p -gt 255) { return $false } }
    return $true
}
function Es-Nombre([string]$Texto) {
    return ($Texto.Length -le 253 -and $Texto -cmatch '\A[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)*\z' -and $Texto -notmatch '\A[0-9.]+\z')
}
if ($Sobra.Count) { Uso "Opción desconocida: $($Sobra[0])" }
if ($Carpeta -notmatch '\A[A-Za-z]:\\[A-Za-z0-9_.\\-]+\z' -or $Carpeta -match '\.\.') { Uso '-Carpeta debe ser una ruta absoluta sin espacios.' }
$Carpeta = $Carpeta.TrimEnd('\')
$huellaDada = ''
if ($Probar) {
    Solo-Con '-Probar' @('Probar', 'Url', 'Carpeta')
    if (-not $Url) { Uso 'Falta -Url' }
    if ($Url -notmatch '\A(?i:https)://(?<n>[^/:]+)(:(?<p>[^/]+))?/?\z') { Uso '-Url debe ser https://NOMBRE[:PUERTO]' }
    $Nombre = $Matches['n'].ToLowerInvariant(); if ($Matches['p']) { $Puerto = $Matches['p'] }
    if (-not (Es-Nombre $Nombre) -and -not (Es-Ipv4 $Nombre)) { Uso '-Url debe ser https://NOMBRE[:PUERTO]' }
} elseif ($dados -contains 'Quitar') {
    Solo-Con '-Quitar' @('Quitar', 'Carpeta')
    $huellaDada = Normalizar-Huella $Quitar
    if (-not $huellaDada) { Uso '-Quitar pide la huella completa: 64 dígitos hexadecimales' }
} else {
    Solo-Con '-Archivo' @('Archivo', 'Huella', 'Nombre', 'IpCertificado', 'IpCentral', 'Puerto', 'Carpeta')
    if (-not $Archivo) { Uso 'Falta -Archivo' }
    if (-not $Huella) { Uso 'Falta -Huella: pídala a quien administra el central, por otro medio que el archivo. No hay forma de omitirla' }
    if (-not $Nombre) { Uso 'Falta -Nombre' }
    $huellaDada = Normalizar-Huella $Huella
    if (-not $huellaDada) { Uso '-Huella debe traer la huella completa: 64 dígitos hexadecimales' }
    $Nombre = $Nombre.ToLowerInvariant()
    if (-not (Es-Nombre $Nombre)) { Uso '-Nombre no es un nombre de equipo válido (para una IP use -IpCertificado)' }
    if ($IpCertificado -and -not (Es-Ipv4 $IpCertificado)) { Uso '-IpCertificado no es una IPv4' }
    if ($IpCentral -and -not (Es-Ipv4 $IpCentral)) { Uso '-IpCentral no es una IPv4' }
    if (-not (Test-Path -LiteralPath $Archivo -PathType Leaf)) { Uso "No existe el archivo $Archivo" }
}
if ($Puerto -notmatch '\A[1-9][0-9]{0,4}\z' -or [int]$Puerto -gt 65535) { Uso 'El puerto debe ser un número de 1 a 65535' }
$puertoN = [int]$Puerto

$pki = Join-Path $Carpeta 'pki'; $guardado = Join-Path $pki 'autoridad-central.crt'
$hosts = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'; $marca = "# plataforma confiar-central $Carpeta"
$bytesDeTexto = [Text.Encoding]::GetEncoding(28591)   # hosts y PEM se leen byte por byte: lo ajeno no cambia

# ---------------------------------------------------------------- lectura de la restricción de nombres (sobre sus bytes)
# Leer-Tlv BYTES POSICION FIN: etiqueta, dónde empieza y termina el contenido; lanza si el DER no es válido.
function Leer-Tlv([byte[]]$B, [int]$Pos, [int]$Fin) {
    if ($Pos + 2 -gt $Fin) { throw 'DER no válido' }
    $etiqueta = $B[$Pos]; $n = [int]$B[$Pos + 1]; $p = $Pos + 2
    if ($n -ge 128) {
        $cuantos = $n - 128; if ($cuantos -lt 1 -or $cuantos -gt 3 -or $p + $cuantos -gt $Fin) { throw 'DER no válido' }
        $n = 0; for ($i = 0; $i -lt $cuantos; $i++) { $n = $n * 256 + $B[$p]; $p++ }
    }
    if ($p + $n -gt $Fin) { throw 'DER no válido' }
    return New-Object psobject -Property @{ Etiqueta = $etiqueta; Desde = $p; Hasta = $p + $n }
}
# Una línea por subárbol: «admite|excluye dns|ip HEX». Lanza con cualquier otra cosa.
function Restricciones([byte[]]$B) {
    $r = New-Object System.Collections.Generic.List[string]
    $todo = Leer-Tlv $B 0 $B.Length
    if ($todo.Etiqueta -ne 0x30 -or $todo.Hasta -ne $B.Length) { throw 'DER no válido' }
    $p = $todo.Desde
    while ($p -lt $todo.Hasta) {
        $lado = Leer-Tlv $B $p $todo.Hasta; $p = $lado.Hasta
        if ($lado.Etiqueta -eq 0xA0) { $que = 'admite' } elseif ($lado.Etiqueta -eq 0xA1) { $que = 'excluye' } else { throw 'DER no esperado' }
        $q = $lado.Desde
        while ($q -lt $lado.Hasta) {
            $sub = Leer-Tlv $B $q $lado.Hasta; $q = $sub.Hasta
            if ($sub.Etiqueta -ne 0x30) { throw 'DER no esperado' }
            $base = Leer-Tlv $B $sub.Desde $sub.Hasta
            if ($base.Hasta -ne $sub.Hasta) { throw 'DER no esperado' }
            if ($base.Etiqueta -eq 0x82) { $tipo = 'dns' } elseif ($base.Etiqueta -eq 0x87) { $tipo = 'ip' } else { throw 'Restricción de otro tipo' }
            $hex = ''; for ($i = $base.Desde; $i -lt $base.Hasta; $i++) { $hex += $B[$i].ToString('x2') }
            $r.Add("$que $tipo $hex")
        }
    }
    $r.Sort([StringComparer]::Ordinal)
    return ($r -join "`n")
}
function Describir([string]$Texto) {  # las restricciones obtenidas, legibles y sin caracteres de control
    $partes = foreach ($l in $Texto.Split("`n")) {
        $c = $l.Split(' '); $v = $c[2]
        $b = [byte[]]@(for ($i = 0; $i -lt $v.Length; $i += 2) { [Convert]::ToByte($v.Substring($i, 2), 16) })
        if ($c[1] -eq 'dns') { $v = $bytesDeTexto.GetString($b) -replace '[^A-Za-z0-9._*-]', '?' }
        elseif ($b.Length -eq 8) { $v = ($b[0..3] -join '.') + '/' + ($b[4..7] -join '.') }
        "$($c[0]) $($c[1]) $v"
    }
    return ($partes -join '; ')
}
function Huella-Simple($Certificado) { return ((Huella-Formato $Certificado) -replace ':', '') }

# Devuelve el certificado comprobado; se niega si algo no es exacto.
function Comprobar-Autoridad([string]$Ruta) {
    if ((Get-Item -LiteralPath $Ruta).Length -gt 65536) { Niega 'El archivo es demasiado grande para ser un certificado.' }
    $texto = $bytesDeTexto.GetString([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Ruta).ProviderPath))
    if ($texto -match 'PRIVATE KEY') { Niega 'El archivo trae una llave privada. Pida solo el certificado público de la autoridad, y avise al central: esa llave ya no es segura.' }
    $m = [regex]::Matches($texto, '-----BEGIN CERTIFICATE-----(?<b>[^-]+)-----END CERTIFICATE-----')
    if ($m.Count -ne 1 -or [regex]::Matches($texto, '-----BEGIN ').Count -ne 1) { Niega 'El archivo debe traer un solo certificado en formato PEM, y nada más.' }
    try { $c = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(, [Convert]::FromBase64String(($m[0].Groups['b'].Value -replace '\s', ''))) }
    catch { Niega 'El archivo no es un certificado válido en formato PEM.' }
    $real = Huella-Simple $c
    if ($real -cne $huellaDada) { Niega "La huella no coincide. La del archivo es $(Huella-Formato $c). No use este archivo: confirme los dos con el central." }
    $basicas = @($c.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.19' })
    if ($basicas.Count -ne 1 -or -not ([System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]$basicas[0]).CertificateAuthority) { Niega 'El certificado no es una autoridad.' }
    $ahora = [DateTime]::UtcNow; $desde = $c.NotBefore.ToUniversalTime(); $hasta = $c.NotAfter.ToUniversalTime()
    if ($ahora -lt $desde -or $ahora -ge $hasta) {
        Niega ("La autoridad no está vigente: vale del {0:yyyy-MM-dd HH:mm:ss} al {1:yyyy-MM-dd HH:mm:ss} UTC, y este equipo dice que es {2:yyyy-MM-dd HH:mm:ss} UTC. Si la fecha del equipo está mal, corríjala." -f $desde, $hasta, $ahora)
    }
    # Raíz de verdad: la cadena es ella sola y lo único que le falta es estar en el almacén.
    $cadena = New-Object System.Security.Cryptography.X509Certificates.X509Chain
    $cadena.ChainPolicy.RevocationMode = 'NoCheck'; $cadena.ChainPolicy.VerificationFlags = 'AllowUnknownCertificateAuthority'
    $bien = $cadena.Build($c)
    if (-not $bien -or $cadena.ChainElements.Count -ne 1 -or $c.Subject -cne $c.Issuer -or @($cadena.ChainStatus | Where-Object { $_.Status -ne 'UntrustedRoot' -and $_.Status -ne 'NoError' }).Count) {
        Niega 'El certificado no es una autoridad raíz válida (no está firmado por sí mismo).'
    }
    $nc = @($c.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.30' })
    if (-not $nc.Count) { Niega 'La autoridad no limita los nombres: serviría para suplantar cualquier sitio.' }
    $obtenidas = ''; if ($nc.Count -eq 1) { try { $obtenidas = Restricciones $nc[0].RawData } catch { $obtenidas = '' } }
    if (-not $obtenidas) { Niega 'No se entiende la restricción de nombres de la autoridad.' }
    if (-not $nc[0].Critical) { Niega 'La restricción de nombres de la autoridad no es crítica: un programa podría ignorarla.' }
    $nombreHex = (([Text.Encoding]::ASCII.GetBytes($Nombre) | ForEach-Object { $_.ToString('x2') }) -join '')
    # IT-1335: lo que emite el central (aut_restricciones, en central/lib/autoridad-central.sh) y nada más, ya ordenado. Admitir un nombre admite también
    # sus subdominios: «excluye dns .nombre» los quita.
    $sinSubdominios = "excluye dns 2e$nombreHex"; $descripcionIp = 'ninguna'
    if ($IpCertificado) {
        $ipHex = (($IpCertificado.Split('.') | ForEach-Object { ([int]$_).ToString('x2') }) -join '')
        $esperadas = "admite dns $nombreHex`nadmite ip ${ipHex}ffffffff`n$sinSubdominios"; $descripcionIp = $IpCertificado
    } else { $esperadas = "admite dns $nombreHex`n$sinSubdominios`nexcluye ip " + ('0' * 16) }
    $esperadas += "`nexcluye ip " + ('0' * 64)
    if ($obtenidas -cne $esperadas) {
        Niega "La autoridad no está limitada exactamente a lo dado (nombre $Nombre, sin sus subdominios; IP: $descripcionIp, con las demás IPv4 e IPv6 excluidas). Trae: $(Describir $obtenidas). Revise -Nombre e -IpCertificado con el central."
    }
    return $c
}
# Las autoridades guardadas (0 a 2), o $null si el archivo no es exactamente lo que este guion escribe: el servidor tampoco lo aceptaría.
function Leer-Guardadas {
    $lista = New-Object System.Collections.ArrayList
    if (-not (Test-Path -LiteralPath $guardado)) { return , $lista }
    try {
        $texto = $bytesDeTexto.GetString([IO.File]::ReadAllBytes($guardado)); $exacto = ''
        foreach ($m in [regex]::Matches($texto, '-----BEGIN CERTIFICATE-----(?<b>[^-]+)-----END CERTIFICATE-----')) {
            $c = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(, [Convert]::FromBase64String(($m.Groups['b'].Value -replace '\s', '')))
            [void]$lista.Add($c); $exacto += (Certificado-APem $c)
        }
    } catch { return $null }
    if ($lista.Count -lt 1 -or $lista.Count -gt 2 -or $exacto -cne $texto) { return $null }
    return , $lista
}

# ---------------------------------------------------------------- resolución de nombres
function Resolver([string]$N) {
    try { return @([Net.Dns]::GetHostAddresses($N) | ForEach-Object { $_.ToString() } | Sort-Object -Unique) } catch { return @() }
}
function Leer-Hosts { if (Test-Path -LiteralPath $hosts) { return $bytesDeTexto.GetString([IO.File]::ReadAllBytes($hosts)) }; return '' }
function Es-LineaPropia([string]$Linea) { return $Linea.TrimEnd("`r").EndsWith($marca, [StringComparison]::Ordinal) }
function Linea-Propia { return @(((Leer-Hosts) -split '\r\n|\r|\n') | Where-Object { Es-LineaPropia $_ }) }
# A qué IP resuelve el nombre sin contar la línea que escribió este guion.
function Otras-Ips([string]$N) {
    $propia = @(Linea-Propia)
    if (-not $propia.Count) { return @(Resolver $N) }
    $r = @()
    foreach ($l in ((Leer-Hosts) -split '\r\n|\r|\n')) {
        if (Es-LineaPropia $l) { continue }
        $c = @(($l -replace '#.*', '').Trim() -split '\s+')
        if ($c.Count -gt 1 -and @($c[1..($c.Count - 1)]) -contains $N) { $r += $c[0] }
    }
    try { $r += @(Resolve-DnsName -Name $N -DnsOnly -NoHostsFile -ErrorAction Stop | Where-Object { $_.Type -eq 'A' -or $_.Type -eq 'AAAA' } | ForEach-Object { $_.IPAddress }) } catch { }
    return @($r | Sort-Object -Unique)
}
# hosts se reescribe en el mismo archivo (conserva propietario y ACL) y sin truncarlo antes: si la escritura falla, no queda vacío.
function Poner-Bytes([string]$Ruta, [byte[]]$Datos) {
    $f = New-Object IO.FileStream($Ruta, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::Write, [IO.FileShare]::Read, 1)   # sin búfer: el fallo sale en Write
    try {
        $largo = $f.Length
        if ($Datos.Length -gt $largo) { $f.SetLength($Datos.Length) }   # sin sitio en el disco, falla aquí, antes de pisar nada
        try { $f.Write($Datos, 0, $Datos.Length) } catch { $f.SetLength($largo); throw }
        $f.SetLength($Datos.Length)
    } finally { $f.Dispose() }
}
# Con copia en disco mientras dura: si falla, repone lo de antes; si tampoco puede, conserva la copia y dice dónde. Siempre lanza al fallar.
function Escribir-SinVaciar([string]$Ruta, [byte[]]$Datos) {
    $antes = New-Object byte[] 0; if (Test-Path -LiteralPath $Ruta) { $antes = [IO.File]::ReadAllBytes($Ruta) }
    $copia = Join-Path ([IO.Path]::GetTempPath()) ('hosts-antes-' + [Guid]::NewGuid().ToString('N'))
    [IO.File]::WriteAllBytes($copia, $antes)   # si no se puede guardar la copia, no se toca nada
    try { Poner-Bytes $Ruta $Datos }
    catch {
        $causa = $_.Exception.Message
        try { Poner-Bytes $Ruta $antes } catch { }
        $igual = $false; try { $igual = [Convert]::ToBase64String([IO.File]::ReadAllBytes($Ruta)) -ceq [Convert]::ToBase64String($antes) } catch { }
        if (-not $igual) { throw "$Ruta puede haber quedado incompleto; cópiele encima $copia. $causa" }
        Remove-Item -LiteralPath $copia -Force -ErrorAction SilentlyContinue
        throw "$Ruta sigue como estaba. $causa"
    }
    Remove-Item -LiteralPath $copia -Force -ErrorAction SilentlyContinue
}
function Escribir-Hosts([string]$Linea) {  # quita la propia y, si se da, agrega la nueva; lo demás queda byte por byte
    $t = Leer-Hosts; $sin = New-Object Text.StringBuilder
    foreach ($m in [regex]::Matches($t, '[^\r\n]*(?:\r\n|\r|\n)|[^\r\n]+\z')) { if (-not (Es-LineaPropia $m.Value.TrimEnd("`r", "`n"))) { [void]$sin.Append($m.Value) } }
    $t = $sin.ToString()
    if ($Linea) { if ($t -and -not $t.EndsWith("`n")) { $t += "`r`n" }; $t += "$Linea`r`n" }
    Escribir-SinVaciar $hosts ($bytesDeTexto.GetBytes($t))
    try { Clear-DnsClientCache } catch { }
}

# ---------------------------------------------------------------- los cuatro pasos (propuesta §5.4)
# Cliente de la prueba: confía SOLO en las autoridades dadas o, sin ellas, en el almacén de Windows; y siempre comprueba el nombre.
if (-not ('Plataforma.PruebaDelCentral' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
namespace Plataforma {
    public static class PruebaDelCentral {
        const string UsoDeServidor = "1.3.6.1.5.5.7.3.1";
        [StructLayout(LayoutKind.Sequential)] struct ConfiguracionDelMotor {
            public uint Tam; public IntPtr Raices; public IntPtr Confianza; public IntPtr Otros; public uint Adicionales; public IntPtr ListaAdicionales;
            public uint Banderas; public uint Espera; public uint EnCache; public uint Ciclos; public IntPtr RaicesExclusivas; public IntPtr PersonasExclusivas; public uint BanderasExclusivas;
        }
        [StructLayout(LayoutKind.Sequential)] struct Usos { public uint Cuantos; public IntPtr Lista; }
        [StructLayout(LayoutKind.Sequential)] struct UsoPedido { public uint Tipo; public Usos Usos; }
        [StructLayout(LayoutKind.Sequential)] struct Parametros { public uint Tam; public UsoPedido Uso; }
        [DllImport("crypt32.dll", SetLastError = true)] static extern IntPtr CertOpenStore(IntPtr proveedor, uint codificacion, IntPtr criptografia, uint banderas, IntPtr extra);
        [DllImport("crypt32.dll", SetLastError = true)] static extern bool CertCloseStore(IntPtr almacen, uint banderas);
        [DllImport("crypt32.dll", SetLastError = true)] static extern bool CertAddCertificateContextToStore(IntPtr almacen, IntPtr certificado, uint modo, IntPtr nuevo);
        [DllImport("crypt32.dll", SetLastError = true)] static extern bool CertCreateCertificateChainEngine(ref ConfiguracionDelMotor c, out IntPtr motor);
        [DllImport("crypt32.dll")] static extern void CertFreeCertificateChainEngine(IntPtr motor);
        [DllImport("crypt32.dll", SetLastError = true)] static extern bool CertGetCertificateChain(IntPtr motor, IntPtr certificado, IntPtr hora, IntPtr adicional, ref Parametros p, uint banderas, IntPtr reservado, out IntPtr cadena);
        [DllImport("crypt32.dll")] static extern void CertFreeCertificateChain(IntPtr cadena);
        static IntPtr EnMemoria(System.Collections.Generic.IEnumerable<X509Certificate2> certificados) {
            IntPtr a = CertOpenStore((IntPtr)2, 0, IntPtr.Zero, 0x2000, IntPtr.Zero);   // CERT_STORE_PROV_MEMORY: no toca ningun almacen del sistema
            if (a == IntPtr.Zero) throw new InvalidOperationException("CertOpenStore");
            foreach (X509Certificate2 c in certificados) { if (!CertAddCertificateContextToStore(a, c.Handle, 4, IntPtr.Zero)) throw new InvalidOperationException("CertAddCertificateContextToStore"); }
            return a;
        }
        // La cadena con esas raices como unicas (hExclusiveRoot), que es lo que hace el servidor con CustomRootTrust. No basta X509Chain con
        // AllowUnknownCertificateAuthority: con una raiz que no es de confianza, Windows no aplica su restriccion de nombres (medido en IT-1265).
        static X509Chain CadenaSoloCon(X509Certificate2 hoja, X509Chain recibida, X509Certificate2[] autoridades) {
            IntPtr raices = IntPtr.Zero, otros = IntPtr.Zero, motor = IntPtr.Zero, cadena = IntPtr.Zero, uso = IntPtr.Zero, usos = IntPtr.Zero;
            try {
                System.Collections.Generic.List<X509Certificate2> intermedios = new System.Collections.Generic.List<X509Certificate2>();
                foreach (X509ChainElement e in recibida.ChainElements) { intermedios.Add(e.Certificate); }
                raices = EnMemoria(autoridades); otros = EnMemoria(intermedios);
                ConfiguracionDelMotor c = new ConfiguracionDelMotor(); c.Tam = (uint)Marshal.SizeOf(typeof(ConfiguracionDelMotor)); c.RaicesExclusivas = raices;
                if (!CertCreateCertificateChainEngine(ref c, out motor)) throw new InvalidOperationException("CertCreateCertificateChainEngine");
                uso = Marshal.StringToHGlobalAnsi(UsoDeServidor); usos = Marshal.AllocHGlobal(IntPtr.Size); Marshal.WriteIntPtr(usos, uso);
                Parametros p = new Parametros(); p.Tam = (uint)Marshal.SizeOf(typeof(Parametros)); p.Uso.Usos.Cuantos = 1; p.Uso.Usos.Lista = usos;
                if (!CertGetCertificateChain(motor, hoja.Handle, IntPtr.Zero, otros, ref p, 0x2000, IntPtr.Zero, out cadena)) throw new InvalidOperationException("CertGetCertificateChain");   // 0x2000: sin bajar intermedios
                return new X509Chain(cadena);   // copia el contexto
            } finally {
                GC.KeepAlive(hoja); GC.KeepAlive(autoridades); GC.KeepAlive(recibida);
                if (cadena != IntPtr.Zero) CertFreeCertificateChain(cadena);
                if (motor != IntPtr.Zero) CertFreeCertificateChainEngine(motor);
                if (otros != IntPtr.Zero) CertCloseStore(otros, 0);
                if (raices != IntPtr.Zero) CertCloseStore(raices, 0);
                if (usos != IntPtr.Zero) Marshal.FreeHGlobal(usos);
                if (uso != IntPtr.Zero) Marshal.FreeHGlobal(uso);
            }
        }
        public static bool Abre(string nombre, int puerto) {
            using (TcpClient tcp = new TcpClient()) {
                try { return tcp.ConnectAsync(nombre, puerto).Wait(10000) && tcp.Connected; } catch (AggregateException) { return false; }
            }
        }
        // Devuelve { motivo, vencimiento, respuesta }; motivo vacio si el certificado vale.
        public static string[] Pedir(string nombre, int puerto, X509Certificate2[] autoridades) {
            string motivo = "", vence = "", respuesta = ""; bool autenticado = false;
            RemoteCertificateValidationCallback validar = delegate(object s, X509Certificate cert, X509Chain cadena, SslPolicyErrors errores) {
                if (cert == null) { motivo = "sin-certificado"; return false; }
                X509Certificate2 hoja = new X509Certificate2(cert);
                vence = hoja.NotAfter.ToUniversalTime().ToString("yyyy-MM-dd");
                X509Chain propia; bool vale;
                if (autoridades.Length > 0) { propia = CadenaSoloCon(hoja, cadena, autoridades); vale = propia.ChainStatus.Length == 0; }
                else {
                    propia = new X509Chain();
                    propia.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                    propia.ChainPolicy.ApplicationPolicy.Add(new System.Security.Cryptography.Oid(UsoDeServidor));
                    foreach (X509ChainElement e in cadena.ChainElements) { propia.ChainPolicy.ExtraStore.Add(e.Certificate); }
                    vale = propia.Build(hoja);
                }
                X509ChainStatusFlags estado = X509ChainStatusFlags.NoError;
                foreach (X509ChainStatus e in propia.ChainStatus) { estado |= e.Status; }
                X509ChainStatusFlags nombres = X509ChainStatusFlags.HasNotPermittedNameConstraint | X509ChainStatusFlags.HasExcludedNameConstraint
                    | X509ChainStatusFlags.HasNotDefinedNameConstraint | X509ChainStatusFlags.HasNotSupportedNameConstraint | X509ChainStatusFlags.InvalidNameConstraints;
                if (autoridades.Length > 0) {
                    byte[] raiz = propia.ChainElements[propia.ChainElements.Count - 1].Certificate.RawData; bool esta = false;
                    foreach (X509Certificate2 a in autoridades) { if (Convert.ToBase64String(a.RawData) == Convert.ToBase64String(raiz)) esta = true; }
                    // Con la firma mala tambien es otra: una autoridad nueva con el mismo nombre (el central se reinstalo).
                    if (!esta || (estado & X509ChainStatusFlags.NotSignatureValid) != 0) { motivo = "otra-autoridad"; return false; }
                }
                if ((estado & nombres) != 0) motivo = "no-puede-emitir";
                else if ((estado & X509ChainStatusFlags.NotTimeValid) != 0) motivo = "vigencia";
                else if ((estado & (X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != 0 && autoridades.Length == 0) motivo = "otra-autoridad";
                else if (!vale) motivo = estado.ToString();
                else if ((errores & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0) motivo = "otro-nombre";
                else if (autoridades.Length == 0 && errores != SslPolicyErrors.None) motivo = errores.ToString();
                return motivo == "";
            };
            try {
                using (TcpClient tcp = new TcpClient()) {
                    if (!tcp.ConnectAsync(nombre, puerto).Wait(10000)) return new string[] { "tls", vence, "" };
                    tcp.ReceiveTimeout = 20000; tcp.SendTimeout = 20000;
                    using (SslStream ssl = new SslStream(tcp.GetStream(), false, validar)) {
                        ssl.AuthenticateAsClient(nombre, null, System.Security.Authentication.SslProtocols.Tls12, false);
                        autenticado = true;
                        byte[] pet = Encoding.ASCII.GetBytes("GET /api/v1/salud HTTP/1.1\r\nHost: " + nombre + "\r\nConnection: close\r\n\r\n");
                        ssl.Write(pet, 0, pet.Length); ssl.Flush();
                        byte[] b = new byte[4096]; int n; MemoryStream m = new MemoryStream();
                        try { while (m.Length < 65536 && (n = ssl.Read(b, 0, b.Length)) > 0) m.Write(b, 0, n); } catch (IOException) { }
                        respuesta = Encoding.UTF8.GetString(m.ToArray());
                    }
                }
            // Si crypt32 falla dentro de la comprobacion, el vencimiento ya se leyo: sin motivo, el paso 3 diria PASA.
            } catch (Exception ex) { if (motivo == "" && !autenticado) motivo = vence == "" ? "tls" : "sin-comprobar: " + ex.Message; }
            return new string[] { motivo, vence, respuesta };
        }
    }
}
"@
}
function Paso([string]$Resultado, [int]$N, [string]$Texto) { Write-Host ('{0,-6} {1}. {2}' -f $Resultado, $N, $Texto) }
function Faltantes([int]$Desde) { for ($i = $Desde; $i -le 4; $i++) { Paso 'FALLA' $i 'No se pudo comprobar: falló un paso anterior.' } }
function Probar-Central([string]$N, [int]$P, $Autoridades) {  # $true si los cuatro pasos pasan
    $ips = @(Resolver $N) -join ' '
    if (-not $ips) { Paso 'FALLA' 1 "$N no resuelve. Falta un registro en el DNS o -IpCentral."; Faltantes 2; return $false }
    Paso 'PASA' 1 "$N resuelve a $ips"
    if (-not [Plataforma.PruebaDelCentral]::Abre($N, $P)) { Paso 'FALLA' 2 "El puerto $P de $N ($ips) no responde. Revise VPN, ruta, reenvío o cortafuegos."; Faltantes 3; return $false }
    Paso 'PASA' 2 "El puerto $P responde"
    $quien = 'el almacén de Windows'; if ($Autoridades.Count) { $quien = 'la autoridad guardada, y solo ella' }
    $r = [Plataforma.PruebaDelCentral]::Pedir($N, $P, [System.Security.Cryptography.X509Certificates.X509Certificate2[]]@($Autoridades))
    if ($r[0]) {
        $hora = [DateTime]::UtcNow.ToString('yyyy-MM-dd HH:mm:ss')
        switch ($r[0]) {
            'otra-autoridad' { if ($Autoridades.Count) { $e = 'lo firmó otra autoridad, no la guardada.' } else { $e = 'lo firmó una autoridad en la que este equipo no confía. Si el central está en red local, falta confiar-central.' } }
            'no-puede-emitir' { $e = "la autoridad no puede emitir certificados para $N." }
            'vigencia' { $e = "el certificado está vencido o todavía no es válido, o el reloj de este equipo está mal ($hora UTC)." }
            'otro-nombre' { $e = 'el certificado es de otro nombre o de otra IP.' }
            'tls' { $e = 'no se completó la conexión TLS.' }
            { $_ -like 'sin-comprobar:*' } { $e = "no se pudo comprobar (falló $($r[0].Substring(15)))." }
            default { $e = "error $($r[0])." }
        }
        Paso 'FALLA' 3 "Certificado de $N contra ${quien}: $e"; Faltantes 4; return $false
    }
    Paso 'PASA' 3 "Certificado válido según $quien; vence el $($r[1])"
    $codigo = '000'; if ($r[2] -match '\AHTTP/1\.[01] (?<c>[0-9]{3})') { $codigo = $Matches['c'] }
    if (-not $r[2].Contains('"modo":"central"')) { Paso 'FALLA' 4 "La salud no responde modo=central (código $codigo): contesta otro servidor. Revise el reenvío o la dirección."; return $false }
    if ($codigo -ne '200') { Paso 'FALLA' 4 "El central contesta, pero no está sano (código $codigo). Revíselo en el central."; return $false }
    Paso 'PASA' 4 'La salud responde modo=central'
    return $true
}

$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
# ---------------------------------------------------------------- -Probar
if ($Probar) {
    # Sin permiso, Test-Path respondería «no existe» y se probaría contra el almacén de Windows: se comprueba leyendo la carpeta.
    if (Test-Path -LiteralPath $Carpeta) { try { [void]@(Get-ChildItem -LiteralPath $Carpeta -Force); if (Test-Path -LiteralPath $pki) { [void]@(Get-ChildItem -LiteralPath $pki -Force) } } catch { Termina-ConError 'use PowerShell como administrador: sin él no se puede ver qué autoridad está guardada.' } }
    $guardadas = Leer-Guardadas
    if ($null -eq $guardadas) { Paso 'FALLA' 3 "El archivo $guardado está dañado: el enlace está detenido. Apártelo y repita confiar-central con -Archivo."; exit 1 }
    if (Probar-Central $Nombre $puertoN $guardadas) { exit 0 } else { exit 1 }
}

# ---------------------------------------------------------------- comprobar todo, antes de cambiar nada
$autoridad = $null; if (-not $Quitar) { $autoridad = Comprobar-Autoridad $Archivo }
if (-not $esAdmin) { Niega 'Se necesitan permisos de administrador: abra PowerShell con "Ejecutar como administrador".' }
$parametros = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
if (-not (Test-Path -LiteralPath $parametros) -or -not (Test-Path -LiteralPath $pki)) { Niega "$Carpeta no es una instalación de sucursal (¿falta -Carpeta?)." }
$script:ArchivoRegistro = Join-Path $Carpeta 'registro\confiar-central.log'
$servicio = [string](Leer-Guardados $parametros)['SERVICIO']
if ($servicio -notmatch '\A[A-Za-z][A-Za-z0-9]{1,24}\z') { Niega 'La configuración guardada de la instalación está incompleta.' }
if (Test-Path -LiteralPath (Join-Path $Carpeta 'actualizacion-en-curso')) { Niega 'Hay una actualización sin resolver.' }
$entorno = Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$servicio" -Name Environment -ErrorAction SilentlyContinue
if (-not $entorno -or @($entorno.Environment) -cnotcontains "Plataforma__Sincronizacion__AutoridadDelCentral=$guardado") { Niega 'La versión instalada todavía no sabe usar la autoridad del central. Actualice la sucursal y repita.' }
$guardadas = Leer-Guardadas
if ($null -eq $guardadas) { Niega "El archivo $guardado está dañado: el enlace está detenido. Apártelo (Move-Item) y repita." }

function Reiniciar {  # solo si está en marcha: no arranca un servicio que alguien dejó detenido
    $s = Get-Service -Name $servicio
    if ($s.Status -ne 'Running') { Info "El servicio $servicio está detenido; tomará el cambio al arrancar."; return $true }
    Info "Reiniciando $servicio (corte de segundos)..."
    try { Restart-Service -Name $servicio -Force; (Get-Service -Name $servicio).WaitForStatus('Running', [TimeSpan]::FromSeconds(60)); return $true } catch { Write-Host "$_"; return $false }
}
function Guardar($Lista) {  # con un temporal en la misma carpeta (hereda sus permisos) y un renombrado: el servicio nunca lee un archivo a medias
    $tmp = Join-Path $pki ('.autoridad-central.' + [Guid]::NewGuid().ToString('N'))
    try {
        [IO.File]::WriteAllText($tmp, ((@($Lista) | ForEach-Object { Certificado-APem $_ }) -join ''), (New-Object Text.UTF8Encoding($false)))
        Reemplazar-Archivo $tmp $guardado
    } finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force } }
}

if ($Quitar) {
    $quedan = @($guardadas | Where-Object { (Huella-Simple $_) -cne $huellaDada })
    if ($quedan.Count -eq $guardadas.Count) { Niega 'No está guardada ninguna autoridad con esa huella.' }
    try {
        if ($quedan.Count) { Guardar $quedan; Info 'Se retiró la autoridad; queda la otra.' }
        else {
            Remove-Item -LiteralPath $guardado -Force; if (@(Linea-Propia).Count) { Escribir-Hosts '' }
            Info 'Se retiró la autoridad del central. El enlace valida ahora como Windows: solo sirve con un central público.'
        }
    } catch { Termina-ConError "No se pudo terminar de retirar la autoridad: $($_.Exception.Message)" }
    if (-not (Reiniciar)) { Termina-ConError "La autoridad se retiró, pero el servicio $servicio no se pudo reiniciar: hágalo a mano para que deje de usarla." }
    exit 0
}

$yaEsta = @($guardadas | Where-Object { (Huella-Simple $_) -ceq $huellaDada }).Count -gt 0
if (-not $yaEsta -and $guardadas.Count -ge 2) { Niega 'Ya hay dos autoridades guardadas. Retire primero la anterior con -Quitar <huella>.' }
$lineaHosts = ''
if ($IpCentral) {
    $otras = @(Otras-Ips $Nombre); $ajenas = @($otras | Where-Object { $_ -ne $IpCentral })
    if ($ajenas.Count) { Niega "$Nombre ya resuelve a otra IP ($($ajenas -join ' ')), no a $IpCentral. Corrija el DNS o esa línea de $hosts y repita." }
    if (-not $otras.Count -or @(Linea-Propia).Count) { $lineaHosts = "$IpCentral $Nombre $marca" }
}

# ---------------------------------------------------------------- guardar, hosts, reiniciar y probar
$limite = $Nombre; if ($IpCertificado) { $limite += " y $IpCertificado" }
Info "Autoridad del central: $(Huella-Formato $autoridad); limitada a $limite; vence el $($autoridad.NotAfter.ToUniversalTime().ToString('yyyy-MM-dd'))"
if ($yaEsta) { Info 'Ya estaba guardada.' }
else {
    $lista = @($guardadas) + @($autoridad)
    try { Guardar $lista } catch { Termina-ConError "No se pudo escribir ${guardado}: $($_.Exception.Message)" }
    Info "Guardada en $guardado, solo para el enlace."
}
if ($lineaHosts) {
    try { Escribir-Hosts $lineaHosts } catch { Termina-ConError "Se guardó la autoridad, pero no se pudo escribir ${hosts}: $($_.Exception.Message)" }
    Info "${hosts}: $IpCentral $Nombre"
} elseif ($IpCentral) { Info "$Nombre ya resuelve a $IpCentral; $hosts no se cambió." }
if (-not (Reiniciar)) { Termina-ConError "Se guardó la autoridad, pero el servicio $servicio no se pudo reiniciar. Revise el Visor de eventos." }
$destino = $Nombre
if ($IpCertificado -and -not @(Resolver $Nombre).Count) { $destino = $IpCertificado; Info "$Nombre no resuelve aquí: se prueba por la IP del certificado." }
if (Probar-Central $destino $puertoN (Leer-Guardadas)) {
    $sufijo = ''; if ($puertoN -ne 443) { $sufijo = ":$puertoN" }
    Info "Listo. Para enlazar: $Carpeta\comando.ps1 enlazar-central --url https://$destino$sufijo --codigo <código>"
    exit 0
}
Info "La autoridad quedó guardada, pero la prueba falló (vea arriba). Corrija y repita con: -Probar -Url https://${destino}:$puertoN"
exit 1
