<#
IT-931 (SPEC-INS-001 §4 y §5.1; DEC-214, DEC-276): prueba de humo después de instalar la sucursal en Windows. Una línea por comprobación
(PASA / AVISO / FALLA con la causa) y código de salida 1 si algo falla. No escribe datos, no usa credenciales y no imprime llaves,
contraseñas ni cuerpos de respuesta (DEC-276).
Uso: .\humo-posinstalacion.ps1 [-Carpeta C:\Plataforma] [-Servicio plataforma-sucursal] [-Url https://127.0.0.1:443] -Huella AA:BB:..
       [-VersionEsperada V] [-DireccionExterna IP] [-PuertosCerrados 3306,3307] [-Respaldo RUTA] [-RutasProtegidas /api/v1/...]
       [-Tipo normal|demo]   (la marca de la instalación; por omisión normal)
#>
param(
    [string]$Carpeta = 'C:\Plataforma', [string]$Servicio = 'PlataformaSucursal', [string]$Url = 'https://127.0.0.1:443',
    [string]$Huella = '', [string]$VersionEsperada = '', [string]$DireccionExterna = '', [int[]]$PuertosCerrados = @(),
    [string]$Respaldo = '', [string[]]$RutasProtegidas = @('/api/v1/core/respaldos/estado'),
    [ValidateSet('normal', 'demo')][string]$Tipo = 'normal'
)
$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/'); $script:Fallas = 0
$CA = Join-Path $Carpeta 'pki\autoridad-local.crt'
function Pasa([string]$t) { Write-Host "PASA   $t" }
function Aviso([string]$t) { Write-Host "AVISO  $t" }
function Falla([string]$t) { Write-Host "FALLA  $t"; $script:Fallas++ }
function Normalizar([string]$h) { return ($h -replace '[:\s]', '').ToUpperInvariant() }

# Cliente HTTPS compilado (compatible con Windows PowerShell 5.1 y PowerShell 7): el validador es un delegado .NET, no un ScriptBlock, y la cadena se
# comprueba a mano contra la autoridad local (sin CustomRootTrust, que no existe en .NET Framework). Solo HttpWebRequest: no necesita System.Net.Http.
if (-not ('HumoTls' -as [type])) {
    # Sin -ReferencedAssemblies: en PowerShell 7 reemplaza las referencias por omisión; -IgnoreWarnings por las API marcadas obsoletas en .NET.
    Add-Type -IgnoreWarnings -TypeDefinition @'
using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
public sealed class HumoTls {
    public int Codigo; public string Cuerpo = ""; public X509Certificate2 Presentado; public bool CadenaOk;
    public static HumoTls Pedir(string url, byte[] autoridad) {
        var r = new HumoTls(); var ca = new X509Certificate2(autoridad);
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.Timeout = 10000; q.AllowAutoRedirect = false; q.KeepAlive = false;
        q.ServerCertificateValidationCallback = delegate (object o, X509Certificate cert, X509Chain cadena, SslPolicyErrors e) {
            if (cert == null) return false;
            r.Presentado = new X509Certificate2(cert);
            var c = new X509Chain();
            c.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            c.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority | X509VerificationFlags.IgnoreNotTimeValid;
            c.ChainPolicy.ExtraStore.Add(ca);
            c.Build(r.Presentado);
            bool ok = false;
            if (c.ChainElements.Count > 0) ok = c.ChainElements[c.ChainElements.Count - 1].Certificate.Thumbprint == ca.Thumbprint;
            r.CadenaOk = ok;
            return true; // la vigencia y la cadena se juzgan aparte para poder nombrarlas
        };
        try {
            using (var p = (HttpWebResponse)q.GetResponse()) { r.Codigo = (int)p.StatusCode; r.Cuerpo = Leer(p); }
        } catch (WebException ex) {
            var p = ex.Response as HttpWebResponse;
            if (p != null) { r.Codigo = (int)p.StatusCode; r.Cuerpo = Leer(p); p.Close(); }
        } catch (Exception) { }
        return r;
    }
    static string Leer(HttpWebResponse p) { using (var l = new StreamReader(p.GetResponseStream())) return l.ReadToEnd(); }
}
'@
}
# Pide una ruta confiando solo en la autoridad local; sin credenciales. Deja el certificado presentado y si su cadena llega a la autoridad.
function Pedir([string]$Ruta) {
    $x = [HumoTls]::Pedir($Url + $Ruta, [IO.File]::ReadAllBytes($CA))
    $script:presentado = $x.Presentado; $script:cadenaOk = $x.CadenaOk
    return @{ Codigo = $x.Codigo; Cuerpo = $x.Cuerpo }
}

# 1. Servicio activo
$s = Get-Service -Name $Servicio -ErrorAction SilentlyContinue
if ($s -and "$($s.Status)" -eq 'Running') { Pasa "servicio activo ($Servicio)" } else { Falla "servicio inactivo ($Servicio)" }

# 2. Salud y base de datos
if (-not (Test-Path -LiteralPath $CA)) { Falla "certificado: no existe la autoridad local ($CA)"; $salud = @{ Codigo = 0; Cuerpo = '' } }
else { $salud = Pedir '/api/v1/core/salud' }
if ($salud.Codigo -eq 200 -and $salud.Cuerpo -match '"estado"\s*:\s*"ok"') { Pasa 'salud ok' } else { Falla 'salud no responde ok' }
if ($salud.Cuerpo -match '"baseDatos"\s*:\s*"ok"') { Pasa 'migraciones aplicadas: el servidor llegó a la base de datos' } else { Falla 'migraciones: la base de datos no responde ok' }
$mig = Join-Path $Carpeta 'migraciones'
if ((Test-Path -LiteralPath $mig) -and (Get-ChildItem -LiteralPath $mig -Force | Select-Object -First 1)) { Pasa 'carpeta de migraciones presente' } else { Falla 'carpeta de migraciones vacía o ausente' }

# 3. Versión instalada
$archivoVersion = Join-Path $Carpeta 'VERSION'
$version = if (Test-Path -LiteralPath $archivoVersion) { (Get-Content -LiteralPath $archivoVersion -Raw).Trim() } else { '' }
if (-not $version) { Falla 'versión: no hay VERSION en la carpeta' }
elseif ($VersionEsperada -and $version -ne $VersionEsperada) { Falla "versión instalada $version distinta de la esperada $VersionEsperada" }
else { Pasa "versión instalada $version" }

# 4. Certificado del servidor y huella de la autoridad
if (Test-Path -LiteralPath $CA) {
    if (-not $script:presentado) { Falla 'certificado: el servidor no presentó certificado' }
    else {
        $ahora = Get-Date
        if ($script:presentado.NotAfter -lt $ahora -or $script:presentado.NotBefore -gt $ahora) { Falla 'certificado vencido' }
        elseif ($script:presentado.NotAfter -lt $ahora.AddDays(30)) { Aviso 'certificado vigente pero vence en 30 días o menos (DEC-214)' }
        else { Pasa 'certificado vigente' }
        if ($script:cadenaOk) { Pasa 'certificado firmado por la autoridad local' } else { Falla 'certificado no verifica contra la autoridad local' }
    }
    $autoridad = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $CA
    $real = (Get-FileHash -InputStream ([IO.MemoryStream]::new($autoridad.RawData)) -Algorithm SHA256).Hash
    if (-not $Huella) { Falla 'huella: falta -Huella (la que mostró el instalador)' }
    elseif ((Normalizar $Huella) -eq $real) { Pasa 'huella de la autoridad igual a la del instalador' }
    else { Falla "huella distinta: la autoridad instalada es $real" }
}

# 5. Puertos cerrados al exterior (por omisión el de MySQL de la instalación)
function Parametro([string]$Clave) {
    $f = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
    if (-not (Test-Path -LiteralPath $f)) { return '' }
    return "$(Get-Content -LiteralPath $f | Where-Object { $_ -like "$Clave=*" } | Select-Object -First 1)" -replace "^$Clave=", ''
}
if ($PuertosCerrados.Count -eq 0) { $p = Parametro 'MYSQL_PUERTO'; $PuertosCerrados = @($(if ($p) { [int]$p } else { 3306 })) }
if (-not $DireccionExterna) {
    $DireccionExterna = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | Select-Object -First 1 -ExpandProperty IPAddress)
}
if (-not $DireccionExterna) { Aviso 'puertos: no hay dirección externa que probar (use -DireccionExterna)' }
else {
    foreach ($p in $PuertosCerrados) {
        $tcp = New-Object System.Net.Sockets.TcpClient
        try { $abierto = $tcp.ConnectAsync($DireccionExterna, $p).Wait(2000) -and $tcp.Connected } catch { $abierto = $false } finally { $tcp.Dispose() }
        if ($abierto) { Falla "puerto $p abierto en $DireccionExterna" } else { Pasa "puerto $p cerrado al exterior" }
    }
}

# 6. Ruta de respaldo escribible
if (-not $Respaldo) { $Respaldo = Parametro 'RESP_DESTINO' }
if (-not $Respaldo) { $Respaldo = Join-Path $Carpeta 'respaldos' }
$prueba = Join-Path $Respaldo (".humo." + [Guid]::NewGuid().ToString('N'))
try { [IO.File]::WriteAllText($prueba, ''); Remove-Item -LiteralPath $prueba -Force; Pasa "ruta de respaldo escribible ($Respaldo)" }
catch { Falla "ruta de respaldo no escribible ($Respaldo)" }

# 7. Rutas protegidas: sin credencial deben rechazar con 401 o 403, y solo con esos (IT-1250). El canal comprueba primero la PC (403, no autorizada)
# y después la sesión (401); desde una PC sin autorizar no se llega al 401.
foreach ($r in $RutasProtegidas) {
    $x = if (Test-Path -LiteralPath $CA) { Pedir $r } else { @{ Codigo = 0 } }
    if ($x.Codigo -eq 401 -or $x.Codigo -eq 403) { Pasa "ruta protegida $r responde $($x.Codigo) sin credencial" }
    else { Falla "ruta protegida $r respondió $($x.Codigo) sin credencial (debía ser 401 o 403)" }
}

# 8. Web servida (IT-1126; DEC-336): Taller encendido en lo compilado y, fuera de la demo, sin banderas.json. El servidor contesta el índice (200) a
# lo que no es de la API ni un archivo (ServidorWeb.UsarAplicacionWeb): «no hay banderas.json» es un 404 o el mismo cuerpo que el índice.
function Pedir-Web([string]$Ruta) { if (Test-Path -LiteralPath $CA) { return Pedir $Ruta } else { return @{ Codigo = 0; Cuerpo = '' } } }
$indice = Pedir-Web '/index.html'
$principal = ''
if ($indice.Codigo -eq 200 -and $indice.Cuerpo -cmatch 'src="(main-[A-Za-z0-9_-]+\.js)"') { $principal = $Matches[1] }
if (-not $principal) { Falla 'web: el índice no responde o no enlaza el paquete principal (main-*.js)' }
else {
    # «banderas:{…taller:!0…}» es como el `ng build` de producción minifica `banderas: { …, taller: true }` de entorno.ts (apagado: taller:!1).
    $x = Pedir-Web "/$principal"
    if ($x.Codigo -eq 200 -and $x.Cuerpo -cmatch 'banderas:\{[^{}]*taller:!0[,}]') { Pasa "web compilada con Taller encendido ($principal)" }
    else { Falla "web sin Taller encendido en lo compilado ($principal)" }
}
$x = Pedir-Web '/banderas.json'
if ($x.Codigo -ne 200 -and $x.Codigo -ne 404) { Falla "banderas.json: el servidor respondió $($x.Codigo)" }
elseif ($Tipo -eq 'demo') {
    if ($x.Cuerpo -cmatch '"taller"\s*:\s*false') { Falla 'banderas.json de la demo apaga Taller' } else { Pasa 'banderas.json no apaga Taller (demo)' }
}
elseif ($x.Codigo -eq 404 -or $x.Cuerpo -ceq $indice.Cuerpo) { Pasa 'sin banderas.json (instalación normal)' }
else { Falla 'existe banderas.json en una instalación normal (si es la demo, use -Tipo demo)' }

if ($script:Fallas -eq 0) { Write-Host 'RESULTADO: PASA'; exit 0 }
Write-Host "RESULTADO: FALLA ($($script:Fallas) comprobaciones)"; exit 1
