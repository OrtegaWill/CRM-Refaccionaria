<#
IT-931 (SPEC-INS-001 §4 y §5.1; DEC-214, DEC-276): prueba de humo después de instalar la sucursal en Windows. Una línea por comprobación
(PASA / AVISO / FALLA con la causa) y código de salida 1 si algo falla. No escribe datos, no usa credenciales y no imprime llaves,
contraseñas ni cuerpos de respuesta (DEC-276).
Uso: .\humo-posinstalacion.ps1 [-Carpeta C:\Plataforma] [-Servicio plataforma-sucursal] [-Url https://127.0.0.1:443] -Huella AA:BB:..
       [-VersionEsperada V] [-DireccionExterna IP] [-PuertosCerrados 3306,3307] [-Respaldo RUTA] [-RutasProtegidas /api/v1/...]
#>
param(
    [string]$Carpeta = 'C:\Plataforma', [string]$Servicio = 'plataforma-sucursal', [string]$Url = 'https://127.0.0.1:443',
    [string]$Huella = '', [string]$VersionEsperada = '', [string]$DireccionExterna = '', [int[]]$PuertosCerrados = @(),
    [string]$Respaldo = '', [string[]]$RutasProtegidas = @('/api/v1/core/respaldos/estado')
)
$ErrorActionPreference = 'Stop'
$Url = $Url.TrimEnd('/'); $script:Fallas = 0
$CA = Join-Path $Carpeta 'pki\autoridad-local.crt'
function Pasa([string]$t) { Write-Host "PASA   $t" }
function Aviso([string]$t) { Write-Host "AVISO  $t" }
function Falla([string]$t) { Write-Host "FALLA  $t"; $script:Fallas++ }
function Normalizar([string]$h) { return ($h -replace '[:\s]', '').ToUpperInvariant() }

# Pide una ruta confiando solo en la autoridad local y devuelve código, cuerpo (solo para leer campos) y el certificado presentado; sin credenciales.
function Pedir([string]$Ruta) {
    $manejador = New-Object System.Net.Http.HttpClientHandler
    $autoridad = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $CA
    $script:presentado = $null; $script:cadenaOk = $false
    $manejador.ServerCertificateCustomValidationCallback = {
        param($m, $cert, $cadena, $errores)
        $script:presentado = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $cert
        $c = New-Object System.Security.Cryptography.X509Certificates.X509Chain
        $c.ChainPolicy.TrustMode = [System.Security.Cryptography.X509Certificates.X509ChainTrustMode]::CustomRootTrust
        $c.ChainPolicy.CustomTrustStore.Add($autoridad) | Out-Null
        $c.ChainPolicy.RevocationMode = [System.Security.Cryptography.X509Certificates.X509RevocationMode]::NoCheck
        $c.ChainPolicy.VerificationFlags = [System.Security.Cryptography.X509Certificates.X509VerificationFlags]::IgnoreNotTimeValid
        $script:cadenaOk = $c.Build($script:presentado)
        return $true   # la vigencia se juzga abajo para poder nombrarla
    }
    $cliente = New-Object System.Net.Http.HttpClient -ArgumentList $manejador
    $cliente.Timeout = [TimeSpan]::FromSeconds(10)
    try { $r = $cliente.GetAsync($Url + $Ruta).GetAwaiter().GetResult(); return @{ Codigo = [int]$r.StatusCode; Cuerpo = $r.Content.ReadAsStringAsync().GetAwaiter().GetResult() } }
    catch { return @{ Codigo = 0; Cuerpo = '' } }
    finally { $cliente.Dispose(); $manejador.Dispose() }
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

# 5. Puertos cerrados al exterior
if ($PuertosCerrados.Count -eq 0) { $PuertosCerrados = @(3306) }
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
if (-not $Respaldo) { $Respaldo = Join-Path $Carpeta 'respaldos' }
$prueba = Join-Path $Respaldo (".humo." + [Guid]::NewGuid().ToString('N'))
try { [IO.File]::WriteAllText($prueba, ''); Remove-Item -LiteralPath $prueba -Force; Pasa "ruta de respaldo escribible ($Respaldo)" }
catch { Falla "ruta de respaldo no escribible ($Respaldo)" }

# 7. Rutas protegidas: sin credencial deben responder 401
foreach ($r in $RutasProtegidas) {
    $x = if (Test-Path -LiteralPath $CA) { Pedir $r } else { @{ Codigo = 0 } }
    if ($x.Codigo -eq 401) { Pasa "ruta protegida $r responde 401 sin credencial" } else { Falla "ruta protegida $r respondió $($x.Codigo) sin credencial (debía ser 401)" }
}

if ($script:Fallas -eq 0) { Write-Host 'RESULTADO: PASA'; exit 0 }
Write-Host "RESULTADO: FALLA ($($script:Fallas) comprobaciones)"; exit 1
