<#
IT-931: prueba de humo-posinstalacion.ps1 contra un servidor TLS simulado (TcpListener + SslStream) y un Get-Service simulado. No instala nada
y todo es ficticio (certificados efímeros). Cubre AC-931-1 a AC-931-5
AC-1126-2 (web servida: Taller y banderas.json)
y AC-1250-1 y AC-1250-2 (ruta protegida sin credencial: solo 401 o 403). Uso: .\probar-humo-windows.ps1 [-Humo ruta de humo-posinstalacion.ps1]
#>
param([string]$Humo)
$ErrorActionPreference = 'Stop'
if (-not $Humo) { $Humo = Join-Path $PSScriptRoot 'humo-posinstalacion.ps1' }
$Sentinela = 'CLAVE-FICTICIA-DE-PRUEBA-931'
$script:fallo = $false
function Fallar([string]$t) { Write-Host "FALLA  $t"; $script:fallo = $true }
function Pasar([string]$t) { Write-Host "PASA   $t" }
$T = Join-Path ([IO.Path]::GetTempPath()) ('it931-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
$script:servidor = $null
try {
    # ---- Certificados: autoridad y tres hojas (vigente, por vencer en 10 días, vencida)
    $rsaCA = [Security.Cryptography.RSA]::Create(2048)
    $reqCA = New-Object Security.Cryptography.X509Certificates.CertificateRequest 'CN=Autoridad ficticia', $rsaCA, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $reqCA.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509BasicConstraintsExtension $true, $false, 0, $true))
    $ca = $reqCA.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-400), [DateTimeOffset]::UtcNow.AddDays(400))
    function Nueva-Hoja([int]$desde, [int]$hasta) {
        $rsa = [Security.Cryptography.RSA]::Create(2048)
        $r = New-Object Security.Cryptography.X509Certificates.CertificateRequest 'CN=127.0.0.1', $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $san = New-Object Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder; $san.AddIpAddress([Net.IPAddress]::Loopback)
        $r.CertificateExtensions.Add($san.Build())
        $serie = [byte[]](1..8 | ForEach-Object { Get-Random -Maximum 255 }); $serie[0] = 1
        $c = $r.Create($ca, [DateTimeOffset]::UtcNow.AddDays($desde), [DateTimeOffset]::UtcNow.AddDays($hasta), $serie)
        $c = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::CopyWithPrivateKey($c, $rsa)
        return [Security.Cryptography.X509Certificates.X509Certificate2]::new([byte[]]$c.Export('Pfx', 'x'), 'x')
    }
    $hojas = @{ vigente = (Nueva-Hoja -1 399); porvencer = (Nueva-Hoja -300 10); vencida = (Nueva-Hoja -300 -2) }

    # ---- Carpeta de instalación ficticia
    $C = Join-Path $T 'inst'
    foreach ($d in 'pki', 'migraciones', 'respaldos') { New-Item -ItemType Directory (Join-Path $C $d) | Out-Null }
    [IO.File]::WriteAllBytes((Join-Path $C 'pki\autoridad-local.crt'), $ca.Export('Cert'))
    Set-Content (Join-Path $C 'VERSION') '1.2.3'; Set-Content (Join-Path $C 'migraciones\0001.sql') ''
    $HuellaOk = ((Get-FileHash -InputStream ([IO.MemoryStream]::new($ca.RawData)) -Algorithm SHA256).Hash)

    # ---- Web ficticia: índice y paquete principal con las banderas tal como las minifica el `ng build` de producción
    $Web = Join-Path $T 'web'; New-Item -ItemType Directory $Web | Out-Null
    Set-Content (Join-Path $Web 'index.html') '<!doctype html><html><body><app-root></app-root><script src="main-PRUEBA00.js" type="module"></script></body></html>'
    function Web-ConTaller { Set-Content (Join-Path $Web 'main-PRUEBA00.js') 'var e={banderas:{inv:!0,fis:!1,anticipos:!0,taller:!0}};' }
    # Apagado, con un señuelo «taller:!0» fuera de las banderas: el humo no debe conformarse con él.
    function Web-SinTaller { Set-Content (Join-Path $Web 'main-PRUEBA00.js') 'var m={taller:!0},e={banderas:{inv:!0,fis:!1,anticipos:!0,taller:!1}};' }
    Web-ConTaller

    # ---- Servidor simulado en un hilo propio
    function Arrancar([string]$hoja, [string]$modo) {
        if ($script:servidor) { $script:servidor.Detener.Invoke() }
        $l = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), 0; $l.Start()
        $ps = [powershell]::Create()
        $ps.AddScript({
            param($l, $cert, $modo, $sentinela, $web)
            while ($true) {
                try { $cli = $l.AcceptTcpClient() } catch { break }
                try {
                    $ssl = New-Object Net.Security.SslStream $cli.GetStream(); $ssl.AuthenticateAsServer($cert)
                    $buf = New-Object byte[] 4096; $n = $ssl.Read($buf, 0, 4096); $ruta = ([Text.Encoding]::ASCII.GetString($buf, 0, $n) -split ' ')[1]
                    if ($ruta -eq '/api/v1/core/salud') { $c = 200; $cuerpo = '{"baseDatos":"ok","estado":"ok","servidor":"ok"}' }
                    elseif ($ruta -notlike '/api/*') {
                        # Como ServidorWeb: el archivo si existe y, si no, el índice con 200 (o 404 si está la marca «sin-respaldo»).
                        $c = 200; $f = Join-Path $web $ruta.TrimStart('/')
                        if (-not [IO.File]::Exists($f)) {
                            if ([IO.File]::Exists((Join-Path $web 'sin-respaldo'))) { $c = 404; $f = $null } else { $f = Join-Path $web 'index.html' }
                        }
                        $cuerpo = ''; if ($f) { $cuerpo = [IO.File]::ReadAllText($f) }
                    }
                    else { $c = [int]$modo; $cuerpo = '{"llave":"' + $sentinela + '"}' }   # $modo: código de la ruta protegida
                    $largo = [Text.Encoding]::UTF8.GetByteCount($cuerpo)
                    $resp = [Text.Encoding]::UTF8.GetBytes("HTTP/1.1 $c X`r`nContent-Type: application/json`r`nContent-Length: $largo`r`nConnection: close`r`n`r`n$cuerpo")
                    $ssl.Write($resp, 0, $resp.Length); $ssl.Flush(); $ssl.Close()
                } catch { } finally { $cli.Close() }
            }
        }).AddArgument($l).AddArgument($hojas[$hoja]).AddArgument($modo).AddArgument($Sentinela).AddArgument($Web) | Out-Null
        $h = $ps.BeginInvoke()
        $script:servidor = @{ Puerto = $l.LocalEndpoint.Port; Detener = { $l.Stop(); $ps.Dispose() }.GetNewClosure() }
    }
    # Sin «script:»: el humo llama a Get-Service desde su propio guion y ahí «script:» sería el suyo. Solo existe el servicio con el nombre del instalador.
    $EstadoSimulado = 'Running'
    function Get-Service { param($Name, $ErrorAction) if ($Name -eq 'PlataformaSucursal') { [pscustomobject]@{ Status = $EstadoSimulado } } }
    $libre = (New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), 0); $libre.Start(); $puertoLibre = $libre.LocalEndpoint.Port; $libre.Stop()
    function Correr([hashtable]$extra = @{}) {
        $args1 = @{ Carpeta = $C; Url = "https://127.0.0.1:$($script:servidor.Puerto)"; Huella = $HuellaOk; DireccionExterna = '127.0.0.1'; PuertosCerrados = @($puertoLibre) }
        foreach ($k in $extra.Keys) { $args1[$k] = $extra[$k] }
        $sal = & $Humo @args1 6>&1 | Out-String
        return @{ Codigo = $LASTEXITCODE; Salida = $sal }
    }
    function Esperar([string]$etiqueta, $r, [string]$texto) { if ($r.Salida -notmatch [regex]::Escape($texto)) { Fallar "${etiqueta}: se esperaba «$texto» y salió: $($r.Salida)" } }

    Arrancar 'vigente' '401'; $r = Correr
    if ($r.Codigo -ne 0 -or $r.Salida -notmatch 'RESULTADO: PASA' -or $r.Salida -match 'FALLA ') { Fallar "AC-931-1: la instalación sana debía pasar: $($r.Salida)" } else { Pasar 'AC-931-1: instalación sana, todo PASA y código 0' }
    if ($r.Salida -match $Sentinela) { Fallar 'AC-931-5: la salida contiene la clave' }

    $EstadoSimulado = 'Stopped'; $r = Correr
    if ($r.Codigo -eq 0) { Fallar 'AC-931-2: con el servicio detenido debía fallar' }
    Esperar 'AC-931-2' $r 'FALLA  servicio inactivo'; $EstadoSimulado = 'Running'; Pasar 'AC-931-2: servicio detenido, FALLA con «servicio inactivo»'

    Arrancar 'vencida' '401'; $r = Correr
    if ($r.Codigo -eq 0) { Fallar 'AC-931-3: el certificado vencido debía fallar' }
    Esperar 'AC-931-3' $r 'FALLA  certificado vencido'; Pasar 'AC-931-3: certificado vencido, FALLA nombrándolo'
    Arrancar 'porvencer' '401'; $r = Correr
    if ($r.Codigo -ne 0 -or $r.Salida -notmatch 'AVISO  certificado vigente pero vence') { Fallar "DEC-214: a 10 días debía avisar sin fallar: $($r.Salida)" } else { Pasar 'DEC-214: certificado por vencer, AVISO sin fallar' }

    Arrancar 'vigente' '401'; $r = Correr @{ Huella = 'AA:BB:CC' }
    if ($r.Codigo -eq 0) { Fallar 'AC-931-3: la huella distinta debía fallar' }
    Esperar 'AC-931-3' $r 'FALLA  huella distinta'; Pasar 'AC-931-3: huella distinta, FALLA nombrándola'

    # ---- IT-1250 (y AC-931-4): sin credencial, 401 (sin sesión) y 403 (PC no autorizada) son rechazo; cualquier otro código es FALLA.
    function Linea([string]$etiqueta, $r, [string]$texto) {
        if (@($r.Salida -split "`r?`n") -cnotcontains $texto) { Fallar "${etiqueta}: se esperaba la línea «$texto» y salió: $($r.Salida)" }
    }
    function Sin-Llave($r) { if ($r.Salida -match $Sentinela) { Fallar 'AC-931-5 y AC-1250-4: la salida contiene la llave del cuerpo de respuesta' } }
    foreach ($codigo in '401', '403') {
        $antes = $script:fallo; $script:fallo = $false
        Arrancar 'vigente' $codigo; $r = Correr
        if ($r.Codigo -ne 0 -or $r.Salida -cmatch 'FALLA ') { Fallar "AC-1250-1: con $codigo debía pasar con código 0: $($r.Salida)" }
        Linea 'AC-1250-1' $r "PASA   ruta protegida /api/v1/core/respaldos/estado responde $codigo sin credencial"
        Linea 'AC-1250-1' $r 'RESULTADO: PASA'
        Sin-Llave $r
        if (-not $script:fallo) { Pasar "AC-1250-1: ruta protegida con $codigo, PASA" }
        if ($antes) { $script:fallo = $true }
    }
    foreach ($codigo in '200', '404', '500') {
        $antes = $script:fallo; $script:fallo = $false
        Arrancar 'vigente' $codigo; $r = Correr
        if ($r.Codigo -eq 0) { Fallar "AC-1250-2: una ruta protegida con $codigo debía fallar" }
        Linea 'AC-1250-2' $r "FALLA  ruta protegida /api/v1/core/respaldos/estado respondió $codigo sin credencial (debía ser 401 o 403)"
        if (@($r.Salida -split "`n" | Where-Object { $_ -like 'FALLA *' }).Count -ne 1) { Fallar "AC-1250-2: con $codigo debía haber una sola comprobación en FALLA: $($r.Salida)" }
        Sin-Llave $r
        if (-not $script:fallo) { Pasar "AC-931-4 y AC-1250-2: ruta protegida con $codigo, FALLA y la salida no contiene la llave" }
        if ($antes) { $script:fallo = $true }
    }

    $r = Correr @{ PuertosCerrados = @($script:servidor.Puerto) }; Esperar 'puertos' $r 'FALLA  puerto'
    $r = Correr @{ Respaldo = (Join-Path $T 'no-existe') }; Esperar 'respaldo' $r 'FALLA  ruta de respaldo no escribible'
    Pasar 'puerto abierto y respaldo no escribible: FALLA'

    # ---- IT-1126: la web servida (AC-1126-2). Cada instalación falsa debe fallar solo por su causa.
    function Solo-Falla([string]$etiqueta, $r, [string]$texto) {
        if ($r.Codigo -eq 0) { Fallar "${etiqueta}: debía fallar" }
        Esperar $etiqueta $r $texto
        if (@($r.Salida -split "`n" | Where-Object { $_ -like 'FALLA *' }).Count -ne 1) { Fallar "${etiqueta}: debía haber una sola comprobación en FALLA: $($r.Salida)" }
    }
    function Sana([string]$etiqueta, $r, [string]$texto) {
        if ($r.Codigo -ne 0) { Fallar "${etiqueta}: debía pasar con código 0: $($r.Salida)" }
        Esperar $etiqueta $r $texto
    }
    $banderas = Join-Path $Web 'banderas.json'; $sinRespaldo = Join-Path $Web 'sin-respaldo'
    Arrancar 'vigente' '401'; $r = Correr
    Sana 'AC-1126-2' $r 'PASA   web compilada con Taller encendido'; Esperar 'AC-1126-2' $r 'PASA   sin banderas.json'
    Set-Content $sinRespaldo ''; Sana 'AC-1126-2 (404)' (Correr) 'PASA   sin banderas.json'; Remove-Item $sinRespaldo
    Set-Content $banderas '{"banderas":{"taller":true,"fis":true}}'
    Solo-Falla 'AC-1126-2' (Correr) 'FALLA  existe banderas.json'; Pasar 'AC-1126-2: banderas.json en la instalación normal, FALLA'
    Sana 'AC-1126-2' (Correr @{ Tipo = 'demo' }) 'PASA   banderas.json no apaga Taller'
    Set-Content $banderas '{"banderas": {"taller": false, "fis": true}}'
    Solo-Falla 'AC-1126-2' (Correr @{ Tipo = 'demo' }) 'FALLA  banderas.json de la demo apaga Taller'; Pasar 'AC-1126-2: banderas.json de la demo con Taller apagado, FALLA'
    Remove-Item $banderas; Sana 'AC-1126-2' (Correr @{ Tipo = 'demo' }) 'PASA   banderas.json no apaga Taller'
    Web-SinTaller
    Solo-Falla 'AC-1126-2' (Correr) 'FALLA  web sin Taller encendido'; Pasar 'AC-1126-2: paquete con Taller apagado, FALLA'
}
finally { if ($script:servidor) { $script:servidor.Detener.Invoke() }; Remove-Item -Recurse -Force $T -ErrorAction SilentlyContinue }
if ($script:fallo) { Write-Host 'FALLA  probar-humo-windows.ps1'; exit 1 }
Write-Host 'PASA   probar-humo-windows.ps1'
exit 0   # sin esto queda el código del último humo, que falla a propósito (la CI lo tomaría como falla)
