<#
Prueba de punta a punta del instalador de Windows (SPEC-INS-001 §7; criterios 1 a 5 y 7 de IT-022). Instala de verdad y confía en la
autoridad en el almacén de la máquina: úsela en un equipo de prueba (la integración continua usa el ejecutor windows-latest).
Uso (como administrador): .\probar-windows.ps1 -Paquete plataforma-X-win-x64.zip [-Puerto 8443] [-MysqlPuerto 3399]
#>
param(
    [Parameter(Mandatory)][string]$Paquete,
    [int]$Puerto = 8443,
    [int]$MysqlPuerto = 3399,
    [string]$Carpeta = 'C:\PruebaPlataforma',
    [string]$Servicio = 'PruebaPlataforma',
    [string]$PaqueteMysql = ''
)
$ErrorActionPreference = 'Stop'
$base = 'prueba_plataforma'
$aqui = Split-Path -Parent $MyInvocation.MyCommand.Path
$T = Join-Path ([IO.Path]::GetTempPath()) ("prueba-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
function Pasa([string]$t) { Write-Host "PASA   $t" }
function Falla([string]$t) { throw "FALLA  $t" }
function Afirmar([bool]$condicion, [string]$t) { if (-not $condicion) { Falla $t } else { Pasa $t } }
# IT-739: un guion hijo que falla (excepción o salida distinta de 0) falla este guion y el paso de CI: antes un error de un hijo cortaba el resto sin dar rojo.
function Correr-Hijo([string]$Guion, [hashtable]$Parametros) {
    $global:LASTEXITCODE = 0
    try { & (Join-Path $PSScriptRoot $Guion) @Parametros } catch { Write-Host "$_"; Falla "$Guion falló: $_" }
    if ($global:LASTEXITCODE -ne 0) { Falla "$Guion terminó con código $global:LASTEXITCODE" }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path $Paquete).Path, (Join-Path $T 'v1'))
$V1 = (Get-ChildItem (Join-Path $T 'v1') -Directory | Select-Object -First 1).FullName
. (Join-Path $V1 'lib\comun.ps1')
$ver1 = (Get-Content (Join-Path $V1 'VERSION') -Raw).Trim()
$ca = Join-Path $Carpeta 'pki\autoridad-local.crt'
$huellaCa = $null

function Variante([string]$Origen, [string]$Version, [string]$Salida, [hashtable]$Migraciones) {
    Copy-Item -Recurse $Origen $Salida
    [IO.File]::WriteAllText((Join-Path $Salida 'VERSION'), "$Version`n")
    foreach ($k in $Migraciones.Keys) { [IO.File]::WriteAllText((Join-Path $Salida "migraciones\core\$k"), $Migraciones[$k] + "`n") }
    [IO.File]::WriteAllText((Join-Path $Salida 'HUELLA'), (Huella-Carpeta $Salida) + "`n")
}
Variante $V1 "$ver1-b" (Join-Path $T 'v2') @{ '9001_prueba_instalador.sql' = 'CREATE TABLE core_prueba_instalador (id INT PRIMARY KEY) ENGINE=InnoDB;' }
# Desde v2 el paquete lleva catálogos del SAT: aquí, un ZIP inventado con los 17 y un renglón cada uno (SPEC-FIS-001 §6.1 punto 15). El real lo produce herramientas-ci/catalogos-sat.
$piezas = Join-Path $T 'catalogos'; New-Item -ItemType Directory $piezas | Out-Null
$lista = foreach ($n in 'FormaPago MetodoPago TipoDeComprobante Exportacion RegimenFiscal UsoCFDI ClaveProdServ ClaveUnidad ObjetoImp Impuesto TipoFactor TasaOCuota TipoRelacion Periodicidad Meses Moneda CodigoPostal'.Split(' ')) {
    $archivoCsv = Join-Path $piezas "c_$n.csv"
    [IO.File]::WriteAllText($archivoCsv, "clave,descripcion,vigente_desde,vigente_hasta`nX-1,Valor inventado,,`n")
    @{ catalogo = "c_$n"; archivo = "c_$n.csv"; filas = 1; sha256 = (Get-FileHash $archivoCsv -Algorithm SHA256).Hash }
}
$manifiesto = @{ archivoOriginal = 'inventado.xls'; sha256 = ('ab' * 32); publicadoEn = '2026-12-05'; catalogos = @($lista) } | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path $piezas 'manifiesto.json'), $manifiesto)
# El paquete v2 ya trae catalogos\ con el ZIP real (viene del paquete v1): se sustituye por el inventado, de fecha posterior.
New-Item -ItemType Directory -Force (Join-Path $T 'v2\catalogos') | Out-Null
Compress-Archive -Force -Path (Join-Path $piezas '*') -DestinationPath (Join-Path $T 'v2\catalogos\catalogos-sat.zip')
[IO.File]::WriteAllText((Join-Path $T 'v2\HUELLA'), (Huella-Carpeta (Join-Path $T 'v2')) + "`n")
Variante (Join-Path $T 'v2') "$ver1-c" (Join-Path $T 'v3') @{ '9002_prueba_antes_de_fallar.sql' = 'CREATE TABLE core_prueba_antes (id INT PRIMARY KEY) ENGINE=InnoDB;'; '9003_prueba_falla.sql' = 'ESTO NO ES SQL;' }

# v4: la migración es buena (migrar termina y limita la cuenta de operar) pero la aplicación web no responde, así que la verificación falla y se restaura.
# v5: una actualización correcta desde v2.
Variante (Join-Path $T 'v2') "$ver1-d" (Join-Path $T 'v4') @{ '9004_prueba_migra_bien.sql' = 'CREATE TABLE core_prueba_migra (id INT PRIMARY KEY) ENGINE=InnoDB;' }
Get-ChildItem (Join-Path $T 'v4\wwwroot') -Recurse -Filter '*.html' | ForEach-Object { [IO.File]::WriteAllText($_.FullName, 'sin web') }
[IO.File]::WriteAllText((Join-Path $T 'v4\HUELLA'), (Huella-Carpeta (Join-Path $T 'v4')) + "`n")
Variante (Join-Path $T 'v2') "$ver1-e" (Join-Path $T 'v5') @{ '9005_prueba_buena.sql' = 'CREATE TABLE core_prueba_buena (id INT PRIMARY KEY) ENGINE=InnoDB;' }

$args1 = @{
    SucursalNombre = 'Sucursal de prueba'; SucursalCodigo = 'S1'; Direccion = 'localhost'; Puerto = $Puerto; Carpeta = $Carpeta; NombreServicio = $Servicio
    BaseDatos = $base; Organizacion = 'Organizacion de prueba'; RazonSocial = 'Empresa de prueba SA'; IdentificadorFiscal = 'XAXX010101000'; Moneda = 'MXN'; AdminNombreAcceso = 'admin'; AdminNombre = 'Administrador de prueba'
    ZonaHoraria = 'America/Mexico_City'; PreciosConImpuesto = 'si'; PrimeraPcNombre = 'Caja de prueba'; PrimeraPcTipo = 'caja'; Mysql = 'instalar'; MysqlPuerto = $MysqlPuerto; ModoInstalacion = '2'
}
if ($PaqueteMysql) { $args1['PaqueteMysql'] = $PaqueteMysql }

function Instalar([string]$Dir, [hashtable]$Extra = @{}) {
    $p = $args1.Clone(); foreach ($k in $Extra.Keys) { $p[$k] = $Extra[$k] }
    $salida = & (Join-Path $Dir 'instalar.ps1') @p *>&1 | ForEach-Object { Write-Host "$_"; "$_" }
    $script:UltimaSalida = ($salida | Out-String)
}
function Consulta([string]$Sql) {
    $cnf = Join-Path $T 'q.cnf'
    [IO.File]::WriteAllText($cnf, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=plataforma_mig`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-migracion.clave.dpapi'))`n")
    $f = Join-Path $T 'q.sql'; [IO.File]::WriteAllText($f, $Sql, (New-Object Text.UTF8Encoding($false)))
    $r = Invoke-Nativo (Join-Path $Carpeta 'mysql\bin\mysql.exe') @("--defaults-extra-file=$cnf", '-N', $base, '-e', ('source ' + $f.Replace('\', '/')))
    if ($r.Codigo -ne 0) { throw "consulta falló: $($r.Salida)" }
    return $r.Salida
}
# Corre una sentencia con la cuenta de operar (la del servicio) y devuelve código y salida, sin lanzar excepción: sirve para comprobar lo que debe negarse.
function ConsultaApp([string]$Sql) {
    $cnf = Join-Path $T 'qa.cnf'
    [IO.File]::WriteAllText($cnf, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=plataforma_app`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-aplicacion.clave.dpapi'))`n")
    $f = Join-Path $T 'qa.sql'; [IO.File]::WriteAllText($f, $Sql, (New-Object Text.UTF8Encoding($false)))
    return (Invoke-Nativo (Join-Path $Carpeta 'mysql\bin\mysql.exe') @("--defaults-extra-file=$cnf", '-N', $base, '-e', ('source ' + $f.Replace('\', '/'))))
}
# Privilegios limitados de la cuenta de operar: lectura permitida; escribir en bitácora, editar movimientos y crear tablas, negados; a nivel de base solo LOCK TABLES.
function Verificar-Limitada([string]$Cuando) {
    Afirmar ((ConsultaApp 'SELECT COUNT(*) FROM core_bitacora').Codigo -eq 0) "${Cuando}: la cuenta de operar lee la bitácora"
    Afirmar ((ConsultaApp 'DELETE FROM core_bitacora WHERE 1 = 0').Codigo -ne 0) "${Cuando}: DELETE en la bitácora negado"
    Afirmar ((ConsultaApp 'UPDATE inv_movimiento SET id = id WHERE 1 = 0').Codigo -ne 0) "${Cuando}: UPDATE en movimientos negado"
    Afirmar ((ConsultaApp 'CREATE TABLE tabla_ajena (id INT)').Codigo -ne 0) "${Cuando}: CREATE TABLE negado"
    # IN-5: el nombre va escapado; se compara sin las barras.
    $g = (ConsultaApp 'SHOW GRANTS').Salida -split "`r?`n" | ForEach-Object { $_.Replace('\', '') } | Where-Object { $_ -match ('ON `' + $base + '`\.\*') -and $_ -notmatch '^GRANT LOCK TABLES ON' }
    Afirmar (-not $g) "${Cuando}: sin privilegios a nivel de base salvo LOCK TABLES"
}
function Salud { try { return ((Obtener-Https 'localhost' $Puerto '/api/v1/core/salud' $ca) -match '"estado":"ok"') } catch { return $false } }
function Instantanea {
    $arch = Get-ChildItem $Carpeta -Recurse -File | Where-Object { $_.FullName -notmatch '\\(registro|datos|respaldos|mysql|descargas)\\' }
    $h = ($arch | Sort-Object FullName | ForEach-Object { "$($_.FullName) $((Get-FileHash $_.FullName).Hash)" }) -join "`n"
    $p = (Get-Process -Name 'Plataforma.Anfitrion.Sucursal' -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id) $($_.StartTime.Ticks)" }) -join ','
    return "$h`n$p`n" + (Consulta 'SELECT (SELECT COUNT(*) FROM core_organizacion), (SELECT COUNT(*) FROM core_empresa), (SELECT COUNT(*) FROM core_sucursal)')
}

# ---- Actualización cortada (IT-155; IT-168)
function Existe-Tabla([string]$Tabla) { return "$(Consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$base' AND table_name='$Tabla'")".Trim() }
function Leer-Gz([string]$Ruta) {
    $e = [IO.File]::OpenRead($Ruta)
    try {
        $z = New-Object IO.Compression.GZipStream($e, [IO.Compression.CompressionMode]::Decompress)
        $lector = New-Object IO.StreamReader($z)
        try { return $lector.ReadToEnd() } finally { $lector.Dispose() }
    } finally { $e.Dispose() }
}
# Corre el instalador en otro proceso del mismo intérprete y, cuando la migración de prueba ya creó su tabla y está esperando, mata el árbol
# completo (instalador y "migrar"). La espera está acotada: si la migración no empieza, la prueba falla en lugar de colgarse.
function Cortar-Actualizacion([string]$Dir) {
    $lanzador = Join-Path $T 'lanzar.ps1'; $argumentos = Join-Path $T 'argumentos.xml'
    [IO.File]::WriteAllText($lanzador, "param([string]`$Guion, [string]`$Argumentos)`n`$ErrorActionPreference = 'Stop'`n`$p = Import-Clixml -LiteralPath `$Argumentos`n& `$Guion @p`n")
    $args1 | Export-Clixml -LiteralPath $argumentos
    $registro = Join-Path $T ('cortada-' + [Guid]::NewGuid().ToString('N'))
    $linea = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{0}" "{1}" "{2}"' -f $lanzador, (Join-Path $Dir 'instalar.ps1'), $argumentos
    Set-Location $T
    $proceso = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList $linea -PassThru -NoNewWindow -RedirectStandardOutput "$registro.out" -RedirectStandardError "$registro.err"
    $empezo = $false
    try {
        $limite = (Get-Date).AddMinutes(5)
        while (-not $empezo -and -not $proceso.HasExited -and (Get-Date) -lt $limite) {
            try { $empezo = ((Existe-Tabla 'core_prueba_cortada') -eq '1') } catch { Write-Host "$_" }
            if (-not $empezo) { Start-Sleep -Milliseconds 500 }
        }
    } finally {
        if (-not $proceso.HasExited) { [void](Invoke-Nativo 'taskkill.exe' @('/T', '/F', '/PID', "$($proceso.Id)")) }
        # Por si el árbol no lo alcanzó: el "migrar" de esta instalación de prueba, por su ejecutable y su orden.
        Get-CimInstance Win32_Process -Filter "Name='Plataforma.Anfitrion.Sucursal.exe'" |
            Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith("$Carpeta\", [StringComparison]::OrdinalIgnoreCase) -and $_.CommandLine -match '\smigrar' } |
            ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
        [void]$proceso.WaitForExit(30000)
        Start-Sleep -Seconds 2
    }
    if (-not $empezo) {
        Get-Content -Path "$registro.out", "$registro.err" -ErrorAction SilentlyContinue | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
        Falla 'la migración de la actualización a cortar no empezó (el instalador terminó antes o pasaron 5 minutos)'
    }
}
# Cambia el ejecutable de una variante por uno que corre los comandos (migrar) con el verdadero pero que sin argumentos, como lo arranca el
# administrador de servicios, termina enseguida: Start-Service lanza una excepción. Se compila con el csc de .NET Framework, que trae Windows.
function Impedir-Arranque([string]$Dir) {
    $exe = Join-Path $Dir 'servidor\Plataforma.Anfitrion.Sucursal.exe'
    Move-Item -LiteralPath $exe -Destination (Join-Path $Dir 'servidor\servidor-real.exe')
    $fuente = Join-Path $T 'no-arranca.cs'
    [IO.File]::WriteAllText($fuente, @'
using System;
using System.Diagnostics;
using System.IO;
static class Programa {
    static int Main(string[] args) {
        if (args.Length == 0) return 1;
        var real = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "servidor-real.exe");
        var inicio = new ProcessStartInfo(real, "\"" + string.Join("\" \"", args) + "\"");
        inicio.UseShellExecute = false;
        using (var p = Process.Start(inicio)) { p.WaitForExit(); return p.ExitCode; }
    }
}
'@)
    $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $r = Invoke-Nativo $csc @('/nologo', '/target:exe', "/out:$exe", $fuente)
    if ($r.Codigo -ne 0 -or -not (Test-Path -LiteralPath $exe)) { Falla "no se pudo compilar el ejecutable que no arranca: $($r.Salida)" }
    [IO.File]::WriteAllText((Join-Path $Dir 'HUELLA'), (Huella-Carpeta $Dir) + "`n")
}
# Una recuperación, o una actualización que restaura, terminan con error: se guardan la salida y el mensaje.
function Instalar-QueRecupera([string]$Dir) {
    $lineas = New-Object System.Collections.Generic.List[string]; $mensaje = ''
    try { & (Join-Path $Dir 'instalar.ps1') @args1 *>&1 | ForEach-Object { Write-Host "$_"; $lineas.Add("$_") } }
    catch { $mensaje = "$_"; Write-Host $mensaje }
    return New-Object psobject -Property @{ Salida = ($lineas -join "`n"); Mensaje = $mensaje }
}

# ---- Cortafuegos de Windows (SPEC-INS-001 §6): se abre solo el puerto elegido y desinstalar quita la regla (IT-1132)
# Sin -ErrorAction: si la consulta falla, la prueba falla; nunca se toma por «no hay regla».
function Reglas-Cortafuegos { return @(Get-NetFirewallRule | Where-Object { $_.DisplayName -like "$Servicio HTTPS *" }) }
function Perfiles-Cortafuegos { return (@(Get-NetFirewallProfile | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Enabled)" }) -join ',') }
function Afirmar-SoloPuerto([int]$Elegido, [string]$Momento) {
    $reglas = @(Reglas-Cortafuegos)
    Afirmar ($reglas.Count -eq 1) "IT-1132 ${Momento}: hay exactamente una regla '$Servicio HTTPS *' ($($reglas.Count))"
    $filtro = $reglas[0] | Get-NetFirewallPortFilter
    $puertos = @($filtro.LocalPort)
    Afirmar ("$($filtro.Protocol)" -eq 'TCP' -and $puertos.Count -eq 1 -and "$($puertos[0])" -ceq "$Elegido") "IT-1132 ${Momento}: la regla abre solo TCP $Elegido (abre $($filtro.Protocol) $($puertos -join ','))"
    Afirmar ("$($reglas[0].Direction)" -eq 'Inbound' -and "$($reglas[0].Action)" -eq 'Allow') "IT-1132 ${Momento}: la regla es de entrada y permite"
}
function Afirmar-SinRegla([string]$Momento) {
    $reglas = @(Reglas-Cortafuegos)
    Afirmar ($reglas.Count -eq 0) "IT-1132 ${Momento}: no queda ninguna regla '$Servicio HTTPS *' ($(($reglas | ForEach-Object { $_.DisplayName }) -join ', '))"
}
# Cambio de puerto: la regla nueva tiene que estar; si además queda cualquier otra abierta, es el defecto.
function Afirmar-PuertoCambiado([int]$Nuevo) {
    $puertos = @(Reglas-Cortafuegos | ForEach-Object { @(($_ | Get-NetFirewallPortFilter).LocalPort) } | ForEach-Object { "$_" })
    Afirmar ($puertos -ccontains "$Nuevo") "IT-1132 cambio de puerto: el puerto nuevo $Nuevo queda abierto"
    if (@($puertos | Where-Object { $_ -cne "$Nuevo" }).Count -gt 0) { Falla "DEFECTO IT-1132: queda abierto el puerto anterior (reglas abiertas: $($puertos -join ', '); elegido: $Nuevo)" }
    Afirmar-SoloPuerto $Nuevo 'tras cambiar de puerto'
}
function Quitar-ReglasDePrueba { $reglas = @(Reglas-Cortafuegos); if ($reglas.Count -gt 0) { $reglas | Remove-NetFirewallRule } }
$perfilesOriginales = $null

try {
    Write-Host '== Validaciones previas (SPEC-INS-001 5)'
    $oyente = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Any, ($Puerto + 1)); $oyente.Start()
    $msg = ''
    try { Instalar $V1 @{ Puerto = ($Puerto + 1) } } catch { $msg = "$_" }
    $oyente.Stop()
    Afirmar ($msg -match 'ocupado') 'se niega si el puerto está ocupado'
    Afirmar (-not (Test-Path (Join-Path $Carpeta 'VERSION'))) 'una validación fallida no deja una instalación'

    Write-Host '== Opciones conservadas y respaldos previos (DEC-209, R5 y R6)'
    $r5 = Join-Path $T 'r5.env'
    $omision = @{ Puerto = 443; Destino = ''; Hora = '02:00'; Dias = 14 }
    function Guardar-R5([string[]]$Lineas) { [IO.File]::WriteAllText($r5, ((@('BASE=plataforma') + $Lineas) -join "`n") + "`n") }
    function Resumen($o) { return "$($o.Puerto)|$($o.Destino)|$($o.Hora)|$($o.Dias)|$($o.Faltan)" }
    Guardar-R5 'PUERTO=8443', 'RESP_DESTINO=E:\disco de respaldos', 'RESP_HORA=03:15', 'RESP_DIAS=30'
    Afirmar ((Resumen (Conservar-Opciones $r5 @{} $omision)) -ceq '8443|E:\disco de respaldos|03:15|30|') 'R5: lo omitido sale de la configuración instalada'
    $dado = @{ Puerto = 9443; Destino = ''; Hora = '02:00'; Dias = 7 }
    Afirmar ((Resumen (Conservar-Opciones $r5 @{ Puerto = 9443; RespaldoDias = 7 } $dado)) -ceq '9443|E:\disco de respaldos|03:15|7|') 'R5: lo dado manda sobre lo guardado'
    Guardar-R5 'PUERTO=8443', 'RESP_DESTINO=', 'RESP_HORA=02:00', 'RESP_DIAS=14'
    Afirmar ((Resumen (Conservar-Opciones $r5 @{} $omision)) -ceq '8443||02:00|14|') 'R5: instalación sin respaldo programado'
    Afirmar ((Conservar-Opciones (Join-Path $T 'r5-no-existe.env') @{} $omision).Faltan -ceq '-Puerto -RespaldoDestino -RespaldoHora -RespaldoDias') 'R5: sin configuración guardada se piden las cuatro opciones'
    Afirmar (-not (Conservar-Opciones (Join-Path $T 'r5-no-existe.env') @{ Puerto = 9443; RespaldoDestino = '' } $omision).Faltan) 'R5: con puerto y destino vacío dados no falta nada'
    foreach ($malo in 'PUERTO=abc', 'PUERTO=0', 'PUERTO=70000', 'PUERTO=') {
        Guardar-R5 $malo, 'RESP_DESTINO=', 'RESP_HORA=02:00', 'RESP_DIAS=14'
        Afirmar ((Conservar-Opciones $r5 @{} $omision).Faltan -ceq '-Puerto') "R5: con '$malo' guardado se pide el puerto"
    }
    Guardar-R5 'PUERTO=8443', 'RESP_DESTINO=E:\x', 'RESP_HORA=25:00', 'RESP_DIAS=0'
    Afirmar ((Conservar-Opciones $r5 @{} $omision).Faltan -ceq '-RespaldoHora -RespaldoDias') 'R5: hora y días guardados no válidos se piden'
    $r6 = Join-Path $T 'r6'
    function Preparar-R6([string[]]$Nombres) {
        if (Test-Path $r6) { Remove-Item -Recurse -Force $r6 }
        New-Item -ItemType Directory $r6 | Out-Null
        foreach ($n in $Nombres) { [IO.File]::WriteAllText((Join-Path $r6 $n), 'x') }
    }
    function Quedan { return (@(Get-ChildItem -LiteralPath $r6 -File | ForEach-Object { $_.Name } | Sort-Object) -join ' ') }
    Preparar-R6 '20260101-000000-v1.sql.gz', '20260102-000000-v2.sql.gz', '20260103-000000-v3.sql.gz', '20260104-000000-v4.sql.gz', '20260105-000000-v5.sql.gz', '20200101-000000-7-antes-de-recuperar.sql.gz', 'notas.txt'
    Afirmar ((Conservar-Previos $r6 (Join-Path $r6 '20260105-000000-v5.sql.gz')) -eq 2) 'R6: con 5 respaldos previos borra 2'
    Afirmar ((Quedan) -ceq '20200101-000000-7-antes-de-recuperar.sql.gz 20260103-000000-v3.sql.gz 20260104-000000-v4.sql.gz 20260105-000000-v5.sql.gz notas.txt') "R6: quedan los 3 más recientes y no se toca lo demás ($(Quedan))"
    Preparar-R6 '20260101-000000-v1.sql.gz', '20260102-000000-v2.sql.gz', '20260103-000000-v3.sql.gz', '20250101-000000-v4.sql.gz'
    [void](Conservar-Previos $r6 (Join-Path $r6 '20250101-000000-v4.sql.gz'))
    Afirmar ((Quedan) -ceq '20250101-000000-v4.sql.gz 20260102-000000-v2.sql.gz 20260103-000000-v3.sql.gz') "R6: con el reloj atrasado nunca se borra el recién hecho ($(Quedan))"
    Preparar-R6 '20260101-000000-v1.sql.gz', '20260102-000000-v2.sql.gz', '20260103-000000-v3.sql.gz', '20260104-000000-v4.sql.gz'
    $fallo = $false; try { [void](Conservar-Previos $r6 (Join-Path $r6 '20260109-000000-v9.sql.gz')) } catch { $fallo = $true }
    Afirmar ($fallo -and @(Get-ChildItem -LiteralPath $r6).Count -eq 4) 'R6: si el recién hecho no está, no borra nada'

    Write-Host '== Inicialización de MySQL cortada (IN-4)'
    Correr-Hijo 'probar-inicializacion-windows.ps1' @{ Instalador = (Join-Path $V1 'instalar.ps1') }

    Write-Host '== Hallazgos H1, H2 y H4 (IT-300)'
    Correr-Hijo 'probar-hallazgos-windows.ps1' @{ Guiones = $V1 }

    Write-Host '== Pruebas con sustitutos (probar-sust-*, IT-1191)'
    $sustitutos = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'probar-sust-*-windows.ps1' -File | Sort-Object Name)
    if (-not $sustitutos.Count) { Falla 'no hay ningún probar-sust-*-windows.ps1' }
    foreach ($s in $sustitutos) { Correr-Hijo $s.Name @{ Guiones = $V1 } }

    # IT-1132: con los perfiles apagados en el equipo de prueba no se vería si el instalador apaga el cortafuegos: se encienden y al final se devuelven.
    $perfilesOriginales = @(Get-NetFirewallProfile | ForEach-Object { New-Object psobject -Property @{ Nombre = "$($_.Name)"; Activo = "$($_.Enabled)" } })
    Set-NetFirewallProfile -Name @($perfilesOriginales | ForEach-Object { $_.Nombre }) -Enabled True
    $perfilesAntes = Perfiles-Cortafuegos

    Write-Host "== Instalación limpia"
    Instalar $V1
    Afirmar ($script:UltimaSalida -match 'Contraseña temporal: \S{8}') 'la instalación mostró la contraseña temporal del primer administrador'
    Afirmar-SoloPuerto $Puerto 'tras instalar'
    Afirmar ((Perfiles-Cortafuegos) -ceq $perfilesAntes) "IT-1132: instalar no cambia el estado de los perfiles del cortafuegos (antes $perfilesAntes; después $(Perfiles-Cortafuegos))"
    $temporal = [regex]::Match($script:UltimaSalida, 'temporal: (\S{8})').Groups[1].Value
    Afirmar ($script:UltimaSalida -match 'Código de activación: \d{8}') 'AC4: la instalación mostró el código de activación'
    $codigo = [regex]::Match($script:UltimaSalida, 'activación: (\d{8})').Groups[1].Value
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq $ver1) 'AC1: instalación limpia (servicio de Windows + MySQL)'
    # IT-454 (DEC-252): el paquete sin -catalogos trae el ZIP del SAT versionado (AC-454-1) y la instalación lo carga completo (AC-454-3).
    $satZip = Join-Path (Split-Path -Parent $PSScriptRoot) 'catalogos\catalogos-sat.zip'
    Afirmar ((Get-FileHash (Join-Path $V1 'catalogos\catalogos-sat.zip') -Algorithm SHA256).Hash -eq (Get-FileHash $satZip -Algorithm SHA256).Hash) 'AC-454-1: el paquete trae el ZIP de catálogos del SAT idéntico al versionado'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zipSat = [System.IO.Compression.ZipFile]::OpenRead($satZip)
    try { $lector = New-Object System.IO.StreamReader(($zipSat.GetEntry('manifiesto.json')).Open()); $manSat = $lector.ReadToEnd() | ConvertFrom-Json; $lector.Dispose() } finally { $zipSat.Dispose() }
    $esperadoSat = (@($manSat.catalogos | ForEach-Object { "$($_.catalogo)|$($_.filas)" }) | Sort-Object { ($_ -split '\|')[0] }) -join ';'
    $totalSat = ($manSat.catalogos | Measure-Object -Property filas -Sum).Sum
    Afirmar ($manSat.catalogos.Count -eq 17) 'AC-454-3: el manifiesto del ZIP versionado tiene 17 catálogos'
    $realSat = (@((Consulta 'SELECT CONCAT(catalogo, CHAR(124), COUNT(*)) FROM fis_catalogo_valor GROUP BY catalogo') -split "`r?`n" | Where-Object { $_ }) | Sort-Object { ($_ -split '\|')[0] }) -join ';'
    Afirmar ($realSat -ceq $esperadoSat) 'AC-454-3: tras instalar, los 17 catálogos del SAT traen las filas del manifiesto'
    Afirmar ((Consulta "SELECT filas FROM fis_catalogo_version WHERE estado = 'vigente'") -eq "$totalSat") 'AC-454-3: una versión vigente con el total de filas del manifiesto'
    Afirmar ((Consulta 'SELECT COUNT(*) FROM fis_catalogo_version') -eq '1') 'AC-454-3: una sola versión de catálogos'
    Afirmar (((Consulta 'SELECT COUNT(*) FROM fis_comprobante') -eq '0') -and ((Consulta 'SELECT COUNT(*) FROM fis_cola') -eq '0')) 'AC-454-5: cargar catálogos no crea comprobantes ni cola fiscal'
    Afirmar ((Consulta "SELECT COUNT(*) FROM core_sucursal WHERE codigo='S1' AND nombre='Sucursal de prueba'") -eq '1') 'organización, empresa y sucursal desde parámetros'
    Afirmar ((Consulta "SELECT COUNT(*) FROM core_serie_folio WHERE prefijo REGEXP '^S1[A-Z]-$' AND siguiente = 1 AND longitud = 6") -eq '20') 'primera-configuracion: las 20 series de folio, con prefijo S1 + letra + guion'
    Afirmar ((Consulta "SELECT COUNT(*) FROM core_usuario WHERE nombre_acceso='admin' AND debe_cambiar_contrasena=1") -eq '1') 'primer administrador con contraseña temporal'
    $entorno = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$Servicio" -Name Environment).Environment
    Afirmar ($entorno -contains 'Plataforma__Migraciones__EjecutarAlArrancar=false') 'en operación normal el servidor solo verifica (ADR-014 D5)'
    $svc = Get-CimInstance Win32_Service -Filter "Name='$Servicio'"
    Afirmar ($svc.StartMode -eq 'Auto' -and $svc.State -eq 'Running') 'el servicio queda en inicio automático y ejecutándose'

    Write-Host '== Humo posinstalación sobre la instalación real (IT-1247, AC-1126-1)'
    # Con los valores por omisión con que lo usa quien instala (sin -PuertosCerrados ni -Respaldo). La huella es la que IMPRIMIÓ el instalador:
    # calcularla del archivo haría la comprobación circular. Antes de mostrar la salida se comprueba que no lleve secretos (DEC-276).
    function Humo-Real([string]$SalidaInstalador, [string]$Version) {
        $m = [regex]::Matches($SalidaInstalador, 'Huella SHA-256 de la autoridad[^\r\n]*?((?:[0-9A-F]{2}:){31}[0-9A-F]{2})')
        if (-not $m.Count) { Falla 'AC-1247-3: el instalador no imprimió la línea «Huella SHA-256 de la autoridad …»; el humo no se corre con una huella calculada del archivo' }
        $huellaImpresa = $m[$m.Count - 1].Groups[1].Value
        $secretos = @($temporal, $codigo) + @(Get-ChildItem -LiteralPath (Join-Path $Carpeta 'secretos') -Filter 'mysql-*.clave.dpapi' | ForEach-Object { Leer-Protegido $_.FullName })
        if ($secretos.Count -lt 4) { Falla 'AC-1247-5: no se encontraron las contraseñas de MySQL de la instalación, así que la salida del humo no se puede comprobar' }
        if ($env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA) { $secretos += $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA }
        $lineas = New-Object System.Collections.Generic.List[string]; $interrupcion = ''
        $global:LASTEXITCODE = 0
        try { & (Join-Path $PSScriptRoot 'humo-posinstalacion.ps1') -Carpeta $Carpeta -Servicio $Servicio -Url "https://127.0.0.1:$Puerto" -Huella $huellaImpresa -VersionEsperada $Version *>&1 | ForEach-Object { $lineas.Add("$_") } }
        catch { $interrupcion = "$_" }
        $codigoHumo = $global:LASTEXITCODE; $global:LASTEXITCODE = 0
        $todo = ($lineas -join "`n") + "`n" + $interrupcion
        foreach ($s in $secretos) {
            if (-not $s) { Falla 'AC-1247-5: no se pudo leer un secreto de la instalación, así que la salida del humo no se puede comprobar' }
            if ($todo.Contains($s)) { Falla 'AC-1247-5: la salida del humo contiene un secreto de la instalación (DEC-276); no se muestra' }
        }
        $lineas | ForEach-Object { Write-Host $_ }
        if ($interrupcion -or $codigoHumo -ne 0 -or $lineas -cnotcontains 'RESULTADO: PASA') { Falla "AC-1247-2: el humo sobre la instalación real (versión $Version) salió con código $codigoHumo $interrupcion" }
        Pasa "AC-1247-2: humo en verde sobre la instalación real (versión $Version), con la huella que imprimió el instalador y sin secretos en su salida"
    }
    Humo-Real $script:UltimaSalida $ver1

    Write-Host '== HTTPS y certificado (AC2)'
    $sinConfianza = $false; try { Invoke-WebRequest "https://localhost:$Puerto/api/v1/core/salud" -UseBasicParsing | Out-Null } catch { $sinConfianza = $true }
    Afirmar $sinConfianza 'sin la autoridad, el navegador advertiría (la petición se rechaza)'
    Afirmar (Salud) 'GET /core/salud por HTTPS con la autoridad local'
    $cert = New-Object Security.Cryptography.X509Certificates.X509Certificate2 (Join-Path $Carpeta 'pki\servidor.pfx'), (Leer-Protegido (Join-Path $Carpeta 'secretos\certificado.clave.dpapi'))
    $san = ($cert.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' }).Format($true)
    Afirmar ($san -match 'localhost' -and $san -match '127\.0\.0\.1') 'el certificado lleva el nombre y la IP'
    Afirmar ((Obtener-Https 'localhost' $Puerto '/inventario/lista' $ca) -match '(?i)<html') 'la aplicación web responde por HTTPS (respaldo a index.html)'
    & (Join-Path $V1 'confiar-pc.ps1') -Archivo $ca -Si | Out-Null
    $r = Invoke-WebRequest "https://localhost:$Puerto/api/v1/core/salud" -UseBasicParsing
    Afirmar ($r.Content -match '"estado":"ok"') 'confiar-pc.ps1: HTTPS sin advertencias (almacén de la máquina)'
    $llave = Join-Path $T 'llave.pem'; # La llave se arma en la prueba (nunca literal en el repositorio): solo importa la marca PEM de llave privada.
    ('-----BEGIN ' + 'PRIVATE KEY-----') + "`n" + [Convert]::ToBase64String((New-Object byte[] 32)) + "`n" + ('-----END ' + 'PRIVATE KEY-----') | Set-Content $llave
    $rechazo = $false; try { & (Join-Path $V1 'confiar-pc.ps1') -Archivo $llave -Si | Out-Null } catch { $rechazo = $true }
    Afirmar $rechazo 'confiar-pc.ps1 rechaza un archivo con llave privada'

    Write-Host '== Autoridad local con nombres limitados y vencimiento (DEC-212, N-03 y N-04)'
    $venceCert = (Certificado-DePem (Join-Path $Carpeta 'pki\servidor.crt')).NotAfter.ToUniversalTime().ToString('yyyy-MM-dd')
    Afirmar ($script:UltimaSalida -match "Certificado del servidor vigente hasta el $venceCert") 'N-04: la instalación dice hasta cuándo vale el certificado y cómo renovarlo'
    # Literales propios (L4): lo que debe admitir la autoridad para -Direccion localhost.
    $nombresEsperados = 'DNS:localhost|IP:10.0.0.0/8|IP:127.0.0.0/8|IP:172.16.0.0/12|IP:192.168.0.0/16|IP:::1/128'
    $nombresCa = Join-Path $Carpeta 'pki\autoridad-local.nombres'
    Afirmar ((([IO.File]::ReadAllLines($nombresCa) | Where-Object { $_ }) -join '|') -ceq $nombresEsperados) 'N-03: la autoridad guarda la lista de nombres que admite'
    $extNc = (Certificado-DePem $ca).Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.30' }
    Afirmar ($extNc -and $extNc.Critical) 'N-03: la autoridad lleva la restricción de nombres, crítica'
    $caConLlave = New-Object Security.Cryptography.X509Certificates.X509Certificate2 (Join-Path $Carpeta 'secretos\autoridad-local.pfx'), (Leer-Protegido (Join-Path $Carpeta 'secretos\autoridad-local.clave.dpapi'))
    function Hoja-Valida([string]$Nombre) {  # firma con la autoridad instalada un certificado para $Nombre y dice si la cadena valida (la autoridad ya es de confianza)
        $rsaHoja = [Security.Cryptography.RSA]::Create(2048)
        $req = New-Object Security.Cryptography.X509Certificates.CertificateRequest -ArgumentList "CN=$Nombre", $rsaHoja, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $sab = New-Object Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder; $sab.AddDnsName($Nombre); $req.CertificateExtensions.Add($sab.Build())
        $serie = New-Object byte[] 8; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($serie); $serie[0] = $serie[0] -band 0x7F
        $hoja = $req.Create($caConLlave, [DateTimeOffset]::UtcNow.AddMinutes(-5), [DateTimeOffset]::UtcNow.AddDays(1), $serie)
        $cadena = New-Object Security.Cryptography.X509Certificates.X509Chain
        $cadena.ChainPolicy.RevocationMode = [Security.Cryptography.X509Certificates.X509RevocationMode]::NoCheck
        $bien = $cadena.Build($hoja)
        Write-Host "   cadena de ${Nombre}: $(($cadena.ChainStatus | ForEach-Object { $_.Status }) -join ', ')"
        return $bien
    }
    Afirmar (Hoja-Valida 'localhost') 'N-03: un certificado para un nombre admitido valida en el almacén de Windows'
    Afirmar (-not (Hoja-Valida 'www.ejemplo.com')) 'N-03: un certificado para un sitio ajeno, firmado por la autoridad, NO valida'
    $pkiAntes = (Get-ChildItem (Join-Path $Carpeta 'pki'), (Join-Path $Carpeta 'secretos') -File | Where-Object { $_.Name -match 'autoridad|servidor' } | ForEach-Object { (Get-FileHash $_.FullName).Hash }) -join ','
    $mensaje = ''; try { Instalar $V1 @{ Direccion = 'otro-nombre.prueba' } } catch { $mensaje = "$_" }
    Set-Location $T
    Afirmar ($mensaje -match 'N-03' -and $mensaje -match 'RenovarAutoridad') "N-03: una dirección que la autoridad no admite se niega y dice cómo renovarla ($mensaje)"
    $pkiDespues = (Get-ChildItem (Join-Path $Carpeta 'pki'), (Join-Path $Carpeta 'secretos') -File | Where-Object { $_.Name -match 'autoridad|servidor' } | ForEach-Object { (Get-FileHash $_.FullName).Hash }) -join ','
    Afirmar ($pkiAntes -ceq $pkiDespues) 'N-03: la negativa no cambia la autoridad ni el certificado'
    # Una autoridad sin límite de nombres (como las de antes de DEC-212): se conserva y se avisa; solo -RenovarAutoridad la reemplaza.
    $rsaVieja = [Security.Cryptography.RSA]::Create(3072)
    $reqVieja = New-Object Security.Cryptography.X509Certificates.CertificateRequest -ArgumentList 'CN=Autoridad local - Sucursal de prueba', $rsaVieja, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $reqVieja.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509BasicConstraintsExtension -ArgumentList $true, $true, 0, $true))
    $reqVieja.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509KeyUsageExtension -ArgumentList ([Security.Cryptography.X509Certificates.X509KeyUsageFlags]'KeyCertSign, CrlSign'), $true))
    $reqVieja.CertificateExtensions.Add((New-Object Security.Cryptography.X509Certificates.X509SubjectKeyIdentifierExtension -ArgumentList $reqVieja.PublicKey, $false))
    $vieja = $reqVieja.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(10))
    [IO.File]::WriteAllBytes((Join-Path $Carpeta 'secretos\autoridad-local.pfx'), $vieja.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, (Leer-Protegido (Join-Path $Carpeta 'secretos\autoridad-local.clave.dpapi'))))
    [IO.File]::WriteAllText($ca, (Certificado-APem $vieja))
    Remove-Item -LiteralPath $nombresCa, (Join-Path $Carpeta 'pki\servidor.pfx') -Force
    $huellaVieja = Huella-Formato (Certificado-DePem $ca)
    Instalar $V1
    Set-Location $T
    Afirmar ($script:UltimaSalida -match 'sin límite de nombres' -and (Huella-Formato (Certificado-DePem $ca)) -eq $huellaVieja -and -not (Test-Path -LiteralPath $nombresCa)) 'N-03: una autoridad anterior sin límite se conserva y se avisa (no se reemplaza en silencio)'
    Instalar $V1 @{ RenovarAutoridad = $true }
    Set-Location $T
    $nueva = Certificado-DePem $ca
    Afirmar ($script:UltimaSalida -match 'la autoridad local es NUEVA' -and (Huella-Formato $nueva) -ne $huellaVieja -and ($nueva.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.30' -and $_.Critical })) 'N-03: -RenovarAutoridad crea una autoridad limitada y avisa que hay que repetir confiar-pc'
    Afirmar (Salud) 'N-03: el servidor responde con la autoridad renovada'
    & (Join-Path $V1 'confiar-pc.ps1') -Archivo $ca -Si | Out-Null
    $r = Invoke-WebRequest "https://localhost:$Puerto/api/v1/core/salud" -UseBasicParsing
    Afirmar ($r.Content -match '"estado":"ok"') 'N-03: con la autoridad renovada y limitada, Windows abre la aplicación sin advertencias'

    Write-Host '== Secretos (AC3)'
    $tipos = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $Paquete).Path).Entries.FullName | Where-Object { $_ -match '\.(pfx|key|pem|env)$|appsettings\.' }
    Afirmar (-not $tipos) 'el paquete no lleva archivos de secretos'
    $clave = Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-aplicacion.clave.dpapi')
    $claveMig = Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-migracion.clave.dpapi')
    $enPaquete = Get-ChildItem $V1 -Recurse -File | Where-Object { $_.Length -lt 5MB } | Select-String -SimpleMatch -Pattern $clave -List -ErrorAction SilentlyContinue
    Afirmar (-not $enPaquete) 'la contraseña de MySQL no aparece en el paquete'
    $entornoDelServicio = (Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$Servicio" -Name Environment).Environment -join "`n"
    Afirmar (-not $entornoDelServicio.Contains($claveMig)) 'el servicio no lleva la contraseña de migrar (IT-055): solo la cargan migrar y primera-configuracion'
    $reg = Get-ChildItem (Join-Path $Carpeta 'registro') -Recurse -File | Select-String -SimpleMatch -Pattern $clave, $claveMig, $codigo, $temporal -List -ErrorAction SilentlyContinue
    Afirmar (-not $reg) 'ni la contraseña de MySQL ni el código de activación quedaron en el registro'
    $acl = (Get-Acl (Join-Path $Carpeta 'secretos')).Access | ForEach-Object { $_.IdentityReference.Value }
    Afirmar (-not ($acl | Where-Object { $_ -match 'Users|Everyone|Authenticated' })) 'la carpeta de secretos solo la abren SYSTEM y Administradores'
    # DEC-212 (N-02): la raíz corta la herencia de la unidad; programas, base y registro solo los abren SYSTEM, Administradores y la cuenta del servicio.
    $aclRaiz = Get-Acl $Carpeta
    $quienesRaiz = @($aclRaiz.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique)
    Afirmar ($aclRaiz.AreAccessRulesProtected -and ($quienesRaiz -join ',') -eq 'S-1-5-18,S-1-5-19,S-1-5-32-544') "N-02: la carpeta raíz no hereda permisos y solo la abren SYSTEM, Administradores y la cuenta del servicio ($($quienesRaiz -join ','))"
    foreach ($sub in @('servidor', 'mysql', 'datos', 'registro', 'migraciones', 'wwwroot')) {
        $quienesSub = @((Get-Acl (Join-Path $Carpeta $sub)).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique)
        Afirmar (-not ($quienesSub | Where-Object { $_ -notin @('S-1-5-18', 'S-1-5-19', 'S-1-5-32-544') })) "N-02: $sub solo lo abren SYSTEM, Administradores y la cuenta del servicio ($($quienesSub -join ','))"
    }
    Afirmar ((Get-ChildItem (Join-Path $Carpeta 'secretos') -Filter '*.dpapi').Count -ge 3) 'las contraseñas generadas están protegidas con DPAPI'

    Write-Host '== Llave maestra de los secretos (SPEC-FIS-001 6.1 punto 14, C3)'
    $maestra = Join-Path $Carpeta 'secretos\datos-protegidos.clave.dpapi'
    Afirmar ([Convert]::FromBase64String((Leer-Protegido $maestra)).Length -eq 32) 'la llave maestra son 32 bytes protegidos con DPAPI'
    $quienes = @((Get-Acl $maestra).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique)
    Afirmar (($quienes -join ',') -eq 'S-1-5-18,S-1-5-19,S-1-5-32-544') "la llave maestra solo la abren SYSTEM, Administradores y la cuenta del servicio ($($quienes -join ','))"
    Afirmar ($entornoDelServicio.Contains("Plataforma__Secretos__ArchivoDeLlave=$maestra")) 'el servicio sabe dónde está la llave maestra'
    $huellaMaestra = (Get-FileHash $maestra -Algorithm SHA256).Hash

    Write-Host '== Llave del enlace con el central (IT-725, A-1 y A-3)'
    $enlaceLlave = Join-Path $Carpeta 'enlace\enlace-central.key'
    Afirmar ($entornoDelServicio.Contains("Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace=$enlaceLlave")) 'A-3: el servicio declara la llave del enlace con ruta absoluta'
    Afirmar (-not $enlaceLlave.StartsWith((Join-Path $Carpeta 'servidor') + '\')) 'A-3: la llave del enlace queda fuera de servidor'
    $quienesEnlace = @((Get-Acl (Join-Path $Carpeta 'enlace')).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique)
    Afirmar (($quienesEnlace -join ',') -eq 'S-1-5-18,S-1-5-19,S-1-5-32-544') "A-3: la carpeta de la llave del enlace solo la abren SYSTEM, Administradores y la cuenta del servicio ($($quienesEnlace -join ','))"
    $reglasEnlace = @((Get-Acl (Join-Path $Carpeta 'enlace')).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | Where-Object { $_.IdentityReference.Value -eq 'S-1-5-19' -and $_.AccessControlType -eq 'Allow' })
    Afirmar ($reglasEnlace.Count -gt 0 -and -not ($reglasEnlace | Where-Object { $_.FileSystemRights -band ([Security.AccessControl.FileSystemRights]::WriteData -bor [Security.AccessControl.FileSystemRights]::CreateFiles -bor [Security.AccessControl.FileSystemRights]::Delete -bor [Security.AccessControl.FileSystemRights]::DeleteSubdirectoriesAndFiles -bor [Security.AccessControl.FileSystemRights]::AppendData) })) 'IT-725: LocalService no tiene escritura ni borrado en la carpeta de la llave del enlace (solo lectura)'
    [IO.File]::WriteAllText($enlaceLlave, 'llave-de-prueba')
    $reglasLlave = @((Get-Acl $enlaceLlave).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | Where-Object { $_.IdentityReference.Value -eq 'S-1-5-19' -and ($_.FileSystemRights -band [Security.AccessControl.FileSystemRights]::ReadData) })
    Afirmar ($reglasLlave.Count -gt 0) 'IT-725: LocalService puede leer la llave del enlace (la hereda de la carpeta)'
    $huellaEnlace = (Get-FileHash $enlaceLlave -Algorithm SHA256).Hash

    Write-Host '== Dos cuentas de base de datos (IT-055)'
    Verificar-Limitada 'tras instalar'
    # IN-5: las dos cuentas reciben la base con el guion bajo escapado (como comodín alcanzaría a las bases parecidas).
    $basePermisos = $base.Replace('_', '\_')
    foreach ($g in @((ConsultaApp 'SHOW GRANTS').Salida, "$(Consulta 'SHOW GRANTS')")) {
        Afirmar ($g -match ('ON `' + ($base -replace '_', '\\+_') + '`\.\*')) 'IN-5: la base va con el guion bajo escapado'
        Afirmar (-not $g.Contains('ON `' + $base + '`.*')) 'IN-5: la base no va con el guion bajo sin escapar'
    }
    # Una instalación de una sola cuenta le dio todo a nivel de base: migrar la deja tabla por tabla.
    $cuentaApp = (ConsultaApp 'SELECT CURRENT_USER()').Salida.Trim()
    $cuentaSql = $cuentaApp -replace '^(.*)@(.*)$', "'`$1'@'`$2'"
    [void](Consulta ('GRANT ALL PRIVILEGES ON `' + $basePermisos + '`.* TO ' + $cuentaSql))
    $m = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('migrar')
    Afirmar ($m.Codigo -eq 0) 'migrar convierte una cuenta con todo a nivel de base'
    Verificar-Limitada 'tras convertir desde una sola cuenta'

    Write-Host '== IN-5: traslado de permisos de una sola cuenta a dos (revisión de IT-242)'
    # Como una instalación de una sola cuenta: la de migrar no existe y la de operar tiene todo sobre el nombre SIN escapar, que con el guion bajo
    # como comodín alcanza a una base parecida. Preparar-Base debe pasar lo que tiene al nombre escapado y quitarle el amplio.
    $cnfRaizIn5 = Join-Path $T 'raiz-in5.cnf'
    [IO.File]::WriteAllText($cnfRaizIn5, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=root`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-administrador.clave.dpapi'))`n")
    $mysqlIn5 = Join-Path $Carpeta 'mysql\bin\mysql.exe'
    function Raiz-In5([string]$Sql) { $r = Consultar-Sql $cnfRaizIn5 $mysqlIn5 $Sql $T; if ($r.Codigo -ne 0) { throw "raíz falló: $($r.Salida)" }; return $r.Salida }
    $vecina = $base.Replace('_', 'a')
    [void](Raiz-In5 ("CREATE DATABASE IF NOT EXISTS ``$vecina``; DROP USER IF EXISTS 'plataforma_mig'@'localhost', 'plataforma_mig'@'127.0.0.1';" + `
        " GRANT ALL PRIVILEGES ON ``$base``.* TO 'plataforma_app'@'localhost', 'plataforma_app'@'127.0.0.1';"))
    Afirmar ((ConsultaApp "CREATE TABLE ``$vecina``.antes (id INT)").Codigo -eq 0) 'IN-5: el caso de partida reproduce el permiso demasiado amplio'
    Instalar $V1
    Set-Location $T
    Afirmar ($script:UltimaSalida -match "Creando la base '$base'") 'IN-5: con la cuenta de migrar ausente, el instalador prepara las dos cuentas'
    Afirmar ((ConsultaApp "CREATE TABLE ``$vecina``.intrusa (id INT)").Codigo -ne 0) 'IN-5: tras el traslado la cuenta de operar no alcanza la base parecida'
    $sinEscapar = (Raiz-In5 "SELECT COUNT(*) FROM mysql.db WHERE User = 'plataforma_app' AND Db = '$base'").Trim()
    Afirmar ($sinEscapar -eq '0') 'IN-5: la cuenta de operar ya no tiene permisos sobre el nombre sin escapar'
    Afirmar ((ConsultaApp 'SELECT COUNT(*) FROM core_bitacora').Codigo -eq 0) 'IN-5: la cuenta de operar conserva su acceso a la base'
    $m = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('migrar')
    Afirmar ($m.Codigo -eq 0) 'IN-5: migrar converge tras el traslado'
    Verificar-Limitada 'tras el traslado de una sola cuenta'
    [void](Raiz-In5 "DROP DATABASE IF EXISTS ``$vecina``;")

    Write-Host '== Renovación diaria del certificado del servidor (DEC-314, ADR-018 decisión 9)'
    $tareaRenovar = "$Servicio-renovar-certificado"
    $logRenovar = Join-Path $Carpeta 'registro\renovar-certificado.log'
    $pkiRenovar = Join-Path $Carpeta 'pki'
    function Cert-DeDias([int]$Dias) {  # reemplaza pki\servidor.{crt,pfx} por uno de la autoridad instalada que vence en N días, con los mismos nombres (literales propios, no la emisión del instalador)
        $xx = 'System.Security.Cryptography.X509Certificates'
        $caP = New-Object "$xx.X509Certificate2" -ArgumentList (Join-Path $Carpeta 'secretos\autoridad-local.pfx'), (Leer-Protegido (Join-Path $Carpeta 'secretos\autoridad-local.clave.dpapi')), ([Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable)
        $rsaP = [Security.Cryptography.RSA]::Create(2048)
        $reqP = New-Object "$xx.CertificateRequest" -ArgumentList 'CN=servidor-prueba.local', $rsaP, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $sabP = New-Object "$xx.SubjectAlternativeNameBuilder"
        foreach ($e in (([IO.File]::ReadAllText((Join-Path $pkiRenovar 'servidor.san'))).Trim() -split ',')) {
            if ($e.StartsWith('DNS:')) { $sabP.AddDnsName($e.Substring(4)) } elseif ($e.StartsWith('IP:')) { $sabP.AddIpAddress([Net.IPAddress]::Parse($e.Substring(3))) }
        }
        [void]$reqP.CertificateExtensions.Add($sabP.Build())
        $serieP = New-Object byte[] 8; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($serieP); $serieP[0] = $serieP[0] -band 0x7F
        $hojaP = $reqP.Create($caP, [DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddDays($Dias), $serieP)
        $conP = [Security.Cryptography.X509Certificates.RSACertificateExtensions]::CopyWithPrivateKey($hojaP, $rsaP)
        [IO.File]::WriteAllBytes((Join-Path $pkiRenovar 'servidor.pfx'), $conP.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, (Leer-Protegido (Join-Path $Carpeta 'secretos\certificado.clave.dpapi'))))
        [IO.File]::WriteAllText((Join-Path $pkiRenovar 'servidor.crt'), (Certificado-APem $hojaP))
    }
    function Dias-Restantes { return [int][Math]::Floor(((Certificado-DePem (Join-Path $pkiRenovar 'servidor.crt')).NotAfter.ToUniversalTime() - [DateTime]::UtcNow).TotalDays) }
    function Estado-Cert { return ((@('servidor.crt', 'servidor.pfx', 'servidor.san') | ForEach-Object { (Get-FileHash (Join-Path $pkiRenovar $_) -Algorithm SHA256).Hash }) -join ',') }
    function Correr-Tarea([string]$Nombre) {  # devuelve el código de salida de la tarea (0 = bien); si no es 0, muestra el final de su registro
        $antes = (Get-ScheduledTaskInfo -TaskName $Nombre).LastRunTime
        # LastRunTime tiene resolución de segundo: si se arranca en el mismo segundo de la corrida anterior, la espera de abajo no terminaría.
        while ((Get-Date) -lt $antes.AddSeconds(2)) { Start-Sleep -Milliseconds 200 }
        Start-ScheduledTask -TaskName $Nombre
        $limite = (Get-Date).AddSeconds(240)
        do {
            Start-Sleep -Milliseconds 500
            $estado = (Get-ScheduledTask -TaskName $Nombre).State   # primero el estado y después los datos: con la tarea terminada, el resultado ya es el final
            $info = Get-ScheduledTaskInfo -TaskName $Nombre
            $enCurso = ($estado -eq 'Running') -or ($info.LastRunTime -eq $antes) -or (@(267009, 267011) -contains [int]$info.LastTaskResult)
        } while ($enCurso -and (Get-Date) -lt $limite)
        if ($enCurso) { Falla "CA-314-12: la tarea $Nombre no terminó en 4 minutos" }
        if ($info.LastTaskResult -ne 0 -and (Test-Path -LiteralPath $logRenovar)) { Write-Host "   código de la tarea: $($info.LastTaskResult); registro:"; Get-Content -LiteralPath $logRenovar -Tail 5 | ForEach-Object { Write-Host "   $_" } }
        return [int]$info.LastTaskResult
    }
    function Pid-Servicio { return [int](Get-CimInstance Win32_Service -Filter "Name='$Servicio'").ProcessId }
    # Criterio 4: la tarea es diaria y corre como SYSTEM; la cuenta del servicio no abre la carpeta de la llave de la autoridad.
    $tarea = Get-ScheduledTask -TaskName $tareaRenovar -ErrorAction SilentlyContinue
    Afirmar ($null -ne $tarea -and @($tarea).Count -eq 1) 'CA-314-12: existe una sola tarea de renovación'
    Afirmar ($tarea.Principal.UserId -eq 'SYSTEM' -and $tarea.Principal.LogonType -eq 'ServiceAccount') 'CA-314-12: la tarea de renovación corre como SYSTEM'
    Afirmar (@($tarea.Triggers).Count -eq 1 -and $tarea.Triggers[0].CimClass.CimClassName -eq 'MSFT_TaskDailyTrigger') 'CA-314-12: la tarea de renovación es diaria'
    Afirmar ($tarea.Settings.StartWhenAvailable -and "$($tarea.Settings.MultipleInstances)" -eq 'IgnoreNew') 'CA-314-12: la tarea recupera la corrida perdida y no se duplica'
    $quienesSec = @((Get-Acl (Join-Path $Carpeta 'secretos')).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique)
    Afirmar (-not ($quienesSec | Where-Object { $_ -notin @('S-1-5-18', 'S-1-5-32-544') })) 'CA-314-12: la cuenta del servicio (LocalService) no puede leer la carpeta de secretos, con la llave de la autoridad'
    # Criterio 1: a 59 días renueva, con la misma autoridad y los mismos nombres.
    Cert-DeDias 59
    Afirmar ((Dias-Restantes) -le 59) 'CA-314-12 (preparación): el certificado de prueba vence en 59 días'
    $sanAntes = ((Certificado-DePem (Join-Path $pkiRenovar 'servidor.crt')).Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' }).Format($true)
    $huellaCaAntes = (Get-FileHash $ca -Algorithm SHA256).Hash
    $pidAntes = Pid-Servicio
    Afirmar ($pidAntes -gt 0) 'CA-314-12: el servicio está activo antes de renovar'
    $estado59 = Estado-Cert
    $codigo59 = Correr-Tarea $tareaRenovar
    Afirmar ($codigo59 -eq 0) "CA-314-12: la tarea de renovación terminó con código 0 con 59 días (código $codigo59)"
    $dr = Dias-Restantes
    Afirmar ($dr -ge 729 -and $dr -le 730) "CA-314-12: con 59 días queda un certificado de 730 días (±1): $dr"
    Afirmar ((Estado-Cert) -ne $estado59) 'CA-314-12: con 59 días cambió el certificado'
    $nuevoCert = Certificado-DePem (Join-Path $pkiRenovar 'servidor.crt')
    Afirmar ((Get-FileHash $ca -Algorithm SHA256).Hash -eq $huellaCaAntes) 'CA-314-12: la renovación no cambió la autoridad'
    $cadenaR = New-Object Security.Cryptography.X509Certificates.X509Chain
    $cadenaR.ChainPolicy.RevocationMode = [Security.Cryptography.X509Certificates.X509RevocationMode]::NoCheck
    $cadenaR.ChainPolicy.ExtraStore.Add((Certificado-DePem $ca)) | Out-Null
    $cadenaR.ChainPolicy.VerificationFlags = [Security.Cryptography.X509Certificates.X509VerificationFlags]::AllowUnknownCertificateAuthority
    [void]$cadenaR.Build($nuevoCert)
    Afirmar ($cadenaR.ChainElements.Count -ge 2 -and $cadenaR.ChainElements[1].Certificate.Thumbprint -eq (Certificado-DePem $ca).Thumbprint) 'CA-314-12: el certificado renovado lo emitió la misma autoridad (mismo emisor)'
    Afirmar ((($nuevoCert.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' }).Format($true)) -eq $sanAntes) 'CA-314-12: la renovación conserva los mismos nombres'
    $pfxRenovado = New-Object Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList (Join-Path $pkiRenovar 'servidor.pfx'), (Leer-Protegido (Join-Path $Carpeta 'secretos\certificado.clave.dpapi'))
    Afirmar ($pfxRenovado.Thumbprint -eq $nuevoCert.Thumbprint) 'CA-314-12: el .pfx renovado lleva el mismo certificado que el .crt'
    Afirmar (-not (Get-ChildItem $pkiRenovar -Force -File | Where-Object { $_.Name -like '.*' })) 'CA-314-12: la renovación no dejó temporales en pki'
    Afirmar (Salud) 'CA-314-12: tras renovar, el HTTPS con la misma autoridad responde sin advertencia'
    Afirmar ((Get-Content -LiteralPath $logRenovar -Raw) -match 'renovado; vigente hasta el') 'CA-314-12: la corrida quedó en el registro'
    # Criterio 3: sin reinicio.
    Afirmar ((Pid-Servicio) -eq $pidAntes) 'CA-314-12 (sin reinicio): el id del proceso del servicio es el mismo antes y después de renovar'
    # Criterio 2: a 61 días no cambia nada.
    Cert-DeDias 61
    $estado61 = Estado-Cert; $lineas61 = @(Get-Content -LiteralPath $logRenovar).Count
    Afirmar ((Correr-Tarea $tareaRenovar) -eq 0) 'CA-314-12: la tarea terminó con código 0 con 61 días'
    Afirmar ((Estado-Cert) -ceq $estado61) 'CA-314-12 (61 días): la tarea no cambia nada (mismo SHA-256 de los archivos)'
    $lineasLog = @(Get-Content -LiteralPath $logRenovar)
    Afirmar ($lineasLog.Count -gt $lineas61 -and $lineasLog[-1] -match 'no se cambi.{1,3} nada') 'CA-314-12 (61 días): lo deja en el registro'
    Afirmar ((Pid-Servicio) -eq $pidAntes) 'CA-314-12: la tarea no reinició el servicio con 61 días'
    # Criterio 6: sin la llave de la autoridad, falla con código distinto de 0 y el certificado vigente queda intacto.
    Cert-DeDias 59
    $estadoFallo = Estado-Cert
    $caPfxRuta = Join-Path $Carpeta 'secretos\autoridad-local.pfx'
    Rename-Item -LiteralPath $caPfxRuta -NewName 'autoridad-local.pfx.oculta'
    try { $codigoFallo = Correr-Tarea $tareaRenovar } finally { Rename-Item -LiteralPath "$caPfxRuta.oculta" -NewName 'autoridad-local.pfx' }
    Afirmar ($codigoFallo -ne 0) "CA-314-12 (fallo): sin la llave de la autoridad la tarea sale con código distinto de 0 ($codigoFallo)"
    Afirmar ((Estado-Cert) -ceq $estadoFallo) 'CA-314-12 (fallo): el certificado vigente queda intacto'
    Afirmar (-not (Get-ChildItem $pkiRenovar -Force -File | Where-Object { $_.Name -like '.*' })) 'CA-314-12 (fallo): no quedan temporales en pki'
    Afirmar ((@(Get-Content -LiteralPath $logRenovar)[-1]) -match 'ERROR') 'CA-314-12 (fallo): el error quedó en el registro'
    Afirmar ((Pid-Servicio) -eq $pidAntes -and (Salud)) 'CA-314-12 (fallo): el servicio sigue igual'
    Afirmar ((Correr-Tarea $tareaRenovar) -eq 0) 'CA-314-12: devuelta la llave, la tarea renueva'
    $dr = Dias-Restantes
    Afirmar ($dr -ge 729 -and $dr -le 730) "CA-314-12: devuelta la llave, el certificado queda de 730 días: $dr"
    # Reemplazo atómico: un fallo a medias deja el archivo vigente (Move-Item -Force en 5.1 borra el destino y luego mueve).
    $dirReemplazo = Join-Path $T 'reemplazo'; New-Item -ItemType Directory $dirReemplazo | Out-Null
    $vigenteR = Join-Path $dirReemplazo 'servidor.pfx'; $nuevoR = Join-Path $dirReemplazo '.servidor.pfx.nuevo'
    [IO.File]::WriteAllText($vigenteR, 'vigente'); [IO.File]::WriteAllText($nuevoR, 'nuevo')
    $bloqueoR = [IO.File]::Open($nuevoR, 'Open', 'Read', 'None')   # el origen no se puede abrir: el reemplazo falla
    $falloR = $false
    try { Reemplazar-Archivo $nuevoR $vigenteR } catch { $falloR = $true } finally { $bloqueoR.Dispose() }
    Afirmar ($falloR) 'CA-314-12: un reemplazo que falla lanza el error'
    Afirmar ((Test-Path -LiteralPath $vigenteR) -and ([IO.File]::ReadAllText($vigenteR) -ceq 'vigente')) 'CA-314-12 (fallo entre medias): el archivo vigente sigue ahí, intacto'
    Reemplazar-Archivo $nuevoR $vigenteR
    Afirmar (([IO.File]::ReadAllText($vigenteR) -ceq 'nuevo') -and -not (Test-Path -LiteralPath $nuevoR)) 'CA-314-12: sin fallo, el reemplazo deja el archivo nuevo'
    # [espera IT-847] CA-314-12 criterio 7: con IT-847 en la rama de integración, aquí se agrega que GET /core/respaldos/estado publica la fecha nueva y el apretón de manos entrega el certificado nuevo, sin reiniciar.

    Write-Host '== Reinstalación idempotente (AC1)'
    $antes = Instantanea
    Instalar $V1
    $despues = Instantanea
    Afirmar ($antes -ceq $despues) 'reinstalar la misma versión no cambia archivos, proceso, certificado ni datos'
    Afirmar-SoloPuerto $Puerto 'tras reinstalar la misma versión'
    Afirmar (@(Get-ScheduledTask | Where-Object { $_.TaskName -eq $tareaRenovar }).Count -eq 1) 'CA-314-12: reinstalar no duplica la tarea de renovación'
    Afirmar (((Consulta 'SELECT COUNT(*) FROM fis_catalogo_version') -eq '1') -and ((Consulta "SELECT COUNT(*) FROM fis_catalogo_version WHERE estado = 'vigente'") -eq '1')) 'AC-454-4: reinstalar con el mismo ZIP no crea otra versión de catálogos'
    Afirmar ($script:UltimaSalida -match 'no se cambian archivos' -and $script:UltimaSalida -notmatch 'Código de activación|Contraseña temporal') 'la reinstalación avisa que no cambia nada y no emite otro código'

    Write-Host '== Registro del servicio cortado a medias (IT-300, H4)'
    $claveSvc = "HKLM:\SYSTEM\CurrentControlSet\Services\$servicio"
    [void](Invoke-Nativo 'sc.exe' @('config', $servicio, 'obj=', 'LocalSystem'))
    [void](Invoke-Nativo 'sc.exe' @('failure', $servicio, 'reset=', '3600', 'actions=', 'run/60000'))
    $acl = Get-Acl -Path $claveSvc; $acl.SetAccessRuleProtection($false, $false); Set-Acl -Path $claveSvc -AclObject $acl
    Instalar $V1
    Afirmar ((Get-CimInstance Win32_Service -Filter "Name='$servicio'").StartName -eq 'NT AUTHORITY\LocalService') 'H4: repetir repone la cuenta del servicio'
    Afirmar ((Invoke-Nativo 'sc.exe' @('qfailure', $servicio)).Salida -match 'RESTART') 'H4: repetir repone la recuperación del servicio'
    Afirmar ((Get-Acl -Path $claveSvc).AreAccessRulesProtected) 'H4: repetir vuelve a proteger la clave del servicio'
    Afirmar (Salud) 'H4: el servicio responde tras la reparación'

    Write-Host '== Privilegios de los servicios sin SeImpersonatePrivilege (IT-739)'
    function Privilegios-De([string]$Svc) { return (@([regex]::Matches((Invoke-Nativo 'sc.exe' @('qprivs', $Svc)).Salida, 'Se\w+Privilege') | ForEach-Object { $_.Value } | Sort-Object) -join ',') }
    function Inicio-De([string]$Proceso) { $p = Get-Process -Name $Proceso -ErrorAction SilentlyContinue | Sort-Object StartTime | Select-Object -First 1; if ($p) { return $p.StartTime } else { return $null } }
    $esperadoPriv = 'SeChangeNotifyPrivilege,SeCreateGlobalPrivilege'
    $servicios739 = @($servicio, "$servicio-mysql")
    foreach ($svc739 in $servicios739) {
        Afirmar ((Privilegios-De $svc739) -ceq $esperadoPriv) "IT-739: $svc739 tiene exactamente la lista fijada"
        Afirmar ((Privilegios-De $svc739) -notmatch 'SeImpersonatePrivilege') "IT-739: $svc739 no tiene SeImpersonatePrivilege"
    }
    # Se vuelve a poner SeImpersonatePrivilege (en lugar de vaciar la lista: un argumento vacío se pierde en Windows PowerShell 5.1) y se afirma que quedó.
    foreach ($svc739 in $servicios739) {
        $r739 = Invoke-Nativo 'sc.exe' @('privs', $svc739, "$($esperadoPriv.Replace(',', '/'))/SeImpersonatePrivilege")
        Afirmar ($r739.Codigo -eq 0) "IT-739: se alteró la lista de $svc739 para la prueba"
        Afirmar ((Privilegios-De $svc739) -match 'SeImpersonatePrivilege') "IT-739: la lista alterada de $svc739 trae SeImpersonatePrivilege antes de reinstalar"
    }
    # Mutación 3: un sc.exe que falla ante "privs" (sale con 5) y delega lo demás al verdadero, al frente del PATH: la instalación debe fallar.
    $dirFalso = Join-Path $T 'sc-falso'; New-Item -ItemType Directory -Path $dirFalso -Force | Out-Null
    $fuenteSc = Join-Path $T 'sc-falso.cs'
    [IO.File]::WriteAllText($fuenteSc, @'
using System;
using System.Diagnostics;
using System.IO;
static class Programa {
    static int Main(string[] args) {
        if (args.Length > 0 && args[0].ToLowerInvariant() == "privs") { Console.Error.WriteLine("ACCESO DENEGADO simulado"); return 5; }
        var real = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot"), "System32", "sc.exe");
        var inicio = new ProcessStartInfo(real, "\"" + string.Join("\" \"", args) + "\"");
        inicio.UseShellExecute = false;
        using (var p = Process.Start(inicio)) { p.WaitForExit(); return p.ExitCode; }
    }
}
'@)
    $cscSc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $rc739 = Invoke-Nativo $cscSc @('/nologo', '/target:exe', "/out:$(Join-Path $dirFalso 'sc.exe')", $fuenteSc)
    Afirmar ($rc739.Codigo -eq 0 -and (Test-Path -LiteralPath (Join-Path $dirFalso 'sc.exe'))) 'IT-739: se compiló el sc.exe falso'
    $pathOriginal = $env:PATH; $msg739 = ''
    try { $env:PATH = "$dirFalso;$pathOriginal"; try { Instalar $V1 } catch { $msg739 = "$_" } } finally { $env:PATH = $pathOriginal }
    Afirmar ($msg739 -match 'No se pudo fijar la lista de privilegios') 'IT-739: si sc.exe privs falla, la instalación falla con mensaje claro'
    $inicioApp = Inicio-De 'Plataforma.Anfitrion.Sucursal'; $inicioMysql = Inicio-De 'mysqld'
    Start-Sleep -Seconds 2
    Instalar $V1
    foreach ($svc739 in $servicios739) {
        Afirmar ((Privilegios-De $svc739) -ceq $esperadoPriv) "IT-739: repetir la instalación repone la lista de $svc739"
        Afirmar ((Get-Service -Name $svc739).Status -eq 'Running') "IT-739: $svc739 en ejecución"
    }
    # El token de un proceso en marcha no cambia: la lista corregida solo vale si el servicio se reinició. No hay forma fiable en la CI de leer el token de un
    # proceso de LocalService, así que se comprueba el reinicio (el proceso es nuevo) y la lista; el token queda como pendiente anotado en la ficha.
    Afirmar ($inicioApp -and (Inicio-De 'Plataforma.Anfitrion.Sucursal') -gt $inicioApp) 'IT-739: el servicio de la plataforma se reinició al corregir la lista'
    Afirmar ($inicioMysql -and (Inicio-De 'mysqld') -gt $inicioMysql) 'IT-739: MySQL se reinició al corregir la lista'
    Afirmar (Salud) 'IT-739: la salud sigue en verde con la lista mínima de privilegios'

    Write-Host '== Reinicio del proceso'
    Get-Process -Name 'Plataforma.Anfitrion.Sucursal' | Stop-Process -Force
    $volvio = $false; for ($i = 0; $i -lt 60 -and -not $volvio; $i++) { Start-Sleep -Seconds 1; $volvio = Salud }
    Afirmar $volvio 'el servicio vuelve solo tras caerse'

    Write-Host '== Parámetro omitido al actualizar (IT-155, A6)'
    $p = $args1.Clone(); $p.Remove('BaseDatos')
    $fallo = $false; $mensaje = ''
    try { & (Join-Path (Join-Path $T 'v2') 'instalar.ps1') @p *>&1 | ForEach-Object { Write-Host "$_" } } catch { $fallo = $true; $mensaje = "$_" }
    Afirmar $fallo 'IT-155 A6: la actualización sin -BaseDatos (otra base) se niega'
    Afirmar ($mensaje -match "BaseDatos vale 'plataforma'") 'IT-155 A6: el mensaje dice el valor guardado'
    Afirmar (((Get-Content -LiteralPath (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq $ver1) -and -not (Test-Path -LiteralPath (Join-Path $Carpeta 'actualizacion-en-curso'))) 'IT-155 A6: la negativa no cambió la instalación'
    Afirmar (Salud) 'IT-155 A6: tras la negativa el servicio responde'

    Write-Host '== Puerto omitido al actualizar (DEC-209, R5)'
    $sinPuerto = $args1.Clone(); $sinPuerto.Remove('Puerto')
    $guardadosR5 = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
    Move-Item -LiteralPath $guardadosR5 -Destination (Join-Path $T 'parametros.r5')
    $mensaje = ''
    try { & (Join-Path (Join-Path $T 'v2') 'instalar.ps1') @sinPuerto *>&1 | ForEach-Object { Write-Host "$_" } } catch { $mensaje = "$_" }
    Set-Location $T
    # La carpeta "configuracion" está protegida: se devuelve el mismo archivo.
    Move-Item -LiteralPath (Join-Path $T 'parametros.r5') -Destination $guardadosR5
    Afirmar ($mensaje -match 'R5.*-Puerto -RespaldoDestino -RespaldoHora -RespaldoDias') "R5: sin configuración guardada y sin -Puerto la actualización se detiene y las pide ($mensaje)"
    Afirmar (((Get-Content -LiteralPath (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq $ver1) -and -not (Test-Path -LiteralPath (Join-Path $Carpeta 'actualizacion-en-curso')) -and (Salud)) 'R5: la negativa no cambió la instalación'

    Write-Host '== Actualización con respaldo previo (AC1)'
    & (Join-Path (Join-Path $T 'v2') 'instalar.ps1') @sinPuerto *>&1 | ForEach-Object { Write-Host "$_" }
    Set-Location $T
    Afirmar ([IO.File]::ReadAllLines($guardadosR5) -ccontains "PUERTO=$Puerto") 'R5: al actualizar sin -Puerto se conserva el puerto instalado'
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq "$ver1-b") 'la versión cambió'
    $resp = Get-ChildItem (Join-Path $Carpeta 'respaldos') -Filter "*-v$ver1.sql.gz"
    Afirmar ($resp -and $resp[0].Length -gt 0) 'hay respaldo previo y no está vacío'
    Afirmar ((Consulta 'SELECT COUNT(*) FROM core_prueba_instalador') -eq '0') 'la migración nueva se aplicó'
    Afirmar ((Consulta "SELECT filas FROM fis_catalogo_version WHERE estado = 'vigente'") -eq '17') 'la actualización carga los catálogos del SAT que viajan con la versión'
    Afirmar (((Consulta "SELECT COUNT(*) FROM fis_catalogo_version WHERE estado = 'reemplazada'") -eq '1') -and ((Consulta 'SELECT COUNT(*) FROM fis_catalogo_version') -eq '2')) 'AC-454-4: con un ZIP nuevo, la versión anterior queda reemplazada'
    Afirmar ((Consulta 'SELECT COUNT(*) FROM core_sucursal') -eq '1') 'los datos siguen'
    Afirmar (Salud) 'salud tras actualizar'
    $verificacion = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('verificar-datos')
    if ($verificacion.Codigo -ne 0) { Falla "PI-PLA-07, tras actualizar: la verificación de datos no pasó: $(($verificacion.Salida -split "`r?`n" | Select-Object -Last 8) -join "`n")" }
    Afirmar ($verificacion.Salida -cmatch 'Resultado: PASA') 'PI-PLA-07, tras actualizar: saldos, folios y referencias huérfanas verificados (verificar-datos)'

    Write-Host '== Actualización cuya migración falla (AC5)'
    [void](Consulta 'INSERT INTO core_prueba_instalador VALUES (7)')
    $fallo = $false; try { Instalar (Join-Path $T 'v3') } catch { $fallo = $true; Write-Host "$_" }
    Afirmar $fallo 'la actualización con migración rota termina con error'
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq "$ver1-b") 'la versión volvió a la anterior'
    Afirmar ((Consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$base' AND table_name='core_prueba_antes'") -eq '0') 'la base no conserva lo que la migración fallida alcanzó a hacer'
    Afirmar ((Consulta 'SELECT id FROM core_prueba_instalador') -eq '7') 'la base restaurada conserva los datos'
    Afirmar (Salud) 'AC5: tras restaurar el servicio responde con la versión anterior'
    Verificar-Limitada 'tras restaurar con dos cuentas'

    Write-Host '== Restauración desde una instalación de una sola cuenta (IT-055)'
    # Se simula una versión de una sola cuenta: sin migrar.env y con todo a nivel de base. La restauración debe devolverle ese estado.
    [void](Consulta ('GRANT ALL PRIVILEGES ON `' + $basePermisos + '`.* TO ' + $cuentaSql))
    Move-Item (Join-Path $Carpeta 'secretos\migrar.env') (Join-Path $T 'migrar.env.guardado') -Force
    $fallo = $false; try { Instalar (Join-Path $T 'v3') } catch { $fallo = $true; Write-Host "$_" }
    Afirmar $fallo 'desde una sola cuenta, la actualización con migración rota termina con error'
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq "$ver1-b") 'desde una sola cuenta, la versión volvió a la anterior'
    Afirmar ((ConsultaApp 'DELETE FROM core_bitacora WHERE 1 = 0').Codigo -eq 0) 'desde una sola cuenta, la restauración devolvió los privilegios de esa versión'
    $volvio = $false; for ($i = 0; $i -lt 60 -and -not $volvio; $i++) { $volvio = Salud; if (-not $volvio) { Start-Sleep -Seconds 1 } }
    Afirmar $volvio 'desde una sola cuenta, el servicio responde tras restaurar'
    $marca = Join-Path $Carpeta 'secretos\una-cuenta'
    Afirmar (Test-Path -LiteralPath $marca) 'tras la primera actualización fallida desde una sola cuenta quedó la marca una-cuenta'
    # Segunda actualización rota seguida: migrar SÍ termina y limita la cuenta; la verificación falla. Ya existe migrar.env, pero la versión restaurada es de una sola cuenta.
    $fallo = $false; try { Instalar (Join-Path $T 'v4') } catch { $fallo = $true; Write-Host "$_" }
    Afirmar $fallo 'la actualización con aplicación web rota termina con error'
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq "$ver1-b") 'la segunda actualización rota volvió a la versión anterior'
    Afirmar ((Consulta "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$base' AND table_name='core_prueba_migra'") -eq '0') 'la base no conserva la migración de la actualización restaurada'
    Afirmar ((ConsultaApp 'DELETE FROM core_bitacora WHERE 1 = 0').Codigo -eq 0) 'tras la segunda actualización rota la versión de una sola cuenta puede escribir'
    $volvio = $false; for ($i = 0; $i -lt 60 -and -not $volvio; $i++) { $volvio = Salud; if (-not $volvio) { Start-Sleep -Seconds 1 } }
    Afirmar $volvio 'tras la segunda actualización rota el servicio responde'
    Afirmar (Test-Path -LiteralPath $marca) 'la marca una-cuenta sobrevivió a la segunda actualización rota'
    # Una actualización correcta deja la cuenta limitada y sin marca.
    function Previos { return @(Get-ChildItem -LiteralPath (Join-Path $Carpeta 'respaldos') -File | Where-Object { $_.Name -match '^\d{8}-\d{6}-v.+\.sql\.gz$' }).Count }
    Afirmar ((Previos) -gt 3) "R6: hay más de 3 respaldos previos antes de la actualización correcta ($(Previos))"
    Instalar (Join-Path $T 'v5')
    $recien = [regex]::Match($script:UltimaSalida, 'Respaldo previo: (\S+\.sql\.gz)').Groups[1].Value
    Afirmar (((Previos) -eq 3) -and $recien -and (Test-Path -LiteralPath $recien)) "R6: tras actualizar quedan 3 respaldos previos, con el recién hecho ($(Previos))"
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq "$ver1-e") 'la actualización correcta cambió la versión'
    Afirmar (-not (Test-Path -LiteralPath $marca)) 'la actualización correcta borró la marca una-cuenta'
    Verificar-Limitada 'tras la actualización correcta'
    Humo-Real $script:UltimaSalida "$ver1-e"

    Afirmar ((Get-FileHash $maestra -Algorithm SHA256).Hash -eq $huellaMaestra) 'la llave maestra es la misma tras reinstalar y actualizar'
    Afirmar ((Get-FileHash $enlaceLlave -Algorithm SHA256).Hash -eq $huellaEnlace) 'A-2: la llave del enlace es la misma tras actualizar y volver atrás'
    Afirmar (-not (Test-Path -LiteralPath (Join-Path $Carpeta 'previa\servidor\datos\enlace-central.key'))) 'A-2: la llave del enlace no quedó en previa'
    $viejaDir = Join-Path $Carpeta 'servidor\datos'; New-Item -ItemType Directory -Force $viejaDir | Out-Null
    Move-Item -LiteralPath $enlaceLlave -Destination (Join-Path $viejaDir 'enlace-central.key') -Force
    Instalar (Join-Path $T 'v5')   # misma versión: el instalador corre el movimiento de la llave de la ruta vieja
    Afirmar ((-not (Test-Path -LiteralPath (Join-Path $viejaDir 'enlace-central.key'))) -and ((Get-FileHash $enlaceLlave -Algorithm SHA256).Hash -eq $huellaEnlace)) 'A-2: una llave en la ruta vieja pasa a la nueva y no queda en la vieja'
    # IT-725: una unión en <carpeta>\enlace (a una carpeta inocua) hace que el instalador se niegue sin seguirla.
    $blanco = Join-Path $T 'blanco-de-la-union'; New-Item -ItemType Directory -Force $blanco | Out-Null
    $copiaEnlace = Join-Path $T 'enlace-copia'; Move-Item -LiteralPath (Join-Path $Carpeta 'enlace') -Destination $copiaEnlace
    New-Item -ItemType Junction -Path (Join-Path $Carpeta 'enlace') -Target $blanco | Out-Null
    try {
        try { Instalar (Join-Path $T 'v5') } catch { $script:UltimaSalida = "$_" }
        Afirmar ($script:UltimaSalida -match 'es un enlace o unión') 'IT-725: con una unión en enlace, el instalador se niega (Negar-SiEsEnlace)'
        Afirmar (@(Get-ChildItem -LiteralPath $blanco -Force).Count -eq 0) 'IT-725: el instalador no escribió en el destino de la unión'
    } finally {
        cmd /c rmdir "$(Join-Path $Carpeta 'enlace')" | Out-Null   # quita la unión sin seguirla
        Move-Item -LiteralPath $copiaEnlace -Destination (Join-Path $Carpeta 'enlace')
    }

    # IT-726 (A-1): uniones y enlaces simbólicos plantados dentro de datos y archivos no reciben la concesión de LocalService al reinstalar.
    Write-Host '== icacls sin seguir uniones ni enlaces (IT-726, A-1)'
    $blanco2 = Join-Path $T 'blanco-726'; New-Item -ItemType Directory -Force $blanco2 | Out-Null
    $archBlanco = Join-Path $blanco2 'intacto.txt'; [IO.File]::WriteAllText($archBlanco, 'x')
    $sddlAntes = @((Get-Acl -LiteralPath $blanco2).Sddl, (Get-Acl -LiteralPath $archBlanco).Sddl)
    $trampaDatos = Join-Path $Carpeta 'datos\trampa'
    $hondo = Join-Path $Carpeta 'archivos\x\y'; $trampaHonda = Join-Path $hondo 'trampa'
    $enlaceArch = Join-Path $Carpeta 'archivos\enlace-archivo.txt'
    $simbolico = $false
    try {
        New-Item -ItemType Junction -Path $trampaDatos -Target $blanco2 | Out-Null
        New-Item -ItemType Directory -Force $hondo | Out-Null
        New-Item -ItemType Junction -Path $trampaHonda -Target $blanco2 | Out-Null
        # P-3 FALLA si no se puede crear el enlace simbólico (los runners son administradores); solo se omite con IT726_OMITIR_SIMBOLICO=1.
        try { New-Item -ItemType SymbolicLink -Path $enlaceArch -Target $archBlanco -ErrorAction Stop | Out-Null; $simbolico = $true }
        catch { if ($env:IT726_OMITIR_SIMBOLICO -eq '1') { Write-Host "P-3 omitida por IT726_OMITIR_SIMBOLICO ($_)" } else { Afirmar $false "IT-726 P-3: no se pudo crear el enlace simbólico ($_)" } }
        $script:UltimaSalida = ''; $falloReinstalar = $null
        try { Instalar (Join-Path $T 'v5') } catch { $falloReinstalar = "$_"; $script:UltimaSalida = "$_" }
        Afirmar ((-not $falloReinstalar) -and ($script:UltimaSalida -notmatch 'ERROR')) "IT-726: la reinstalación terminó sin error ($falloReinstalar)"
        Afirmar ((Test-Path -LiteralPath $trampaDatos) -and (Test-Path -LiteralPath $trampaHonda) -and ((Get-Item -LiteralPath $trampaDatos -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and ((Get-Item -LiteralPath $trampaHonda -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) 'IT-726 P-1/P-2: las uniones plantadas siguen siendo uniones (el instalador no las siguió ni las borró)'
        if ($simbolico) { Afirmar ((Test-Path -LiteralPath $enlaceArch) -and ((Get-Item -LiteralPath $enlaceArch -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) 'IT-726 P-3: el enlace simbólico plantado sigue existiendo' }
        $sddlDespues = @((Get-Acl -LiteralPath $blanco2).Sddl, (Get-Acl -LiteralPath $archBlanco).Sddl)
        Afirmar ($sddlAntes[0] -eq $sddlDespues[0]) 'IT-726 P-1/P-2: la ACL de la carpeta destino de las uniones no cambió'
        Afirmar ($sddlAntes[1] -eq $sddlDespues[1]) 'IT-726 P-1/P-2: la ACL del archivo destino de las uniones no cambió'
        Afirmar (($sddlDespues[0] -notmatch ';;;LS\)') -and ($sddlDespues[1] -notmatch ';;;LS\)') -and ($sddlDespues[0] -notmatch 'S-1-5-19') -and ($sddlDespues[1] -notmatch 'S-1-5-19')) 'IT-726 P-1/P-2: LocalService no ganó ninguna entrada en el destino'
        if ($simbolico) { Afirmar ($sddlAntes[1] -eq $sddlDespues[1]) 'IT-726 P-3: la ACL del archivo destino del enlace simbólico no cambió' }
        Afirmar (Salud) 'IT-726: la instalación terminó y el servicio responde'
    } finally {
        foreach ($u in @($trampaDatos, $trampaHonda)) { if (Test-Path -LiteralPath $u) { cmd /c rmdir "$u" | Out-Null } }   # quita la unión sin seguirla
        if (Test-Path -LiteralPath $enlaceArch) { cmd /c del /f /q "$enlaceArch" | Out-Null }   # quita el enlace sin seguirlo
        if (Test-Path -LiteralPath (Join-Path $Carpeta 'archivos\x')) { Remove-Item -LiteralPath (Join-Path $Carpeta 'archivos\x') -Recurse -Force }
        if (Test-Path -LiteralPath $blanco2) { Remove-Item -LiteralPath $blanco2 -Recurse -Force }
    }

    # IT-728 P-5: IN-4 no sigue una unión en datos\mysql, con y sin la marca datos\mysql-sin-proteger: se niega y el destino de la unión queda intacto.
    Write-Host '== IN-4 sin seguir uniones (IT-728, P-5)'
    $blanco5 = Join-Path $T 'blanco-728-5'; New-Item -ItemType Directory $blanco5 | Out-Null; Proteger-Ruta $blanco5 @() 'F'
    [IO.File]::WriteAllText((Join-Path $blanco5 'canario.txt'), 'canario-in4')
    function Foto5 {
        $lista = (@(Get-ChildItem -LiteralPath $blanco5 -Force -Recurse | ForEach-Object { $_.FullName.Substring($blanco5.Length) }) | Sort-Object) -join ','
        return ('{0}|{1}|{2}|{3}' -f $lista, [IO.File]::ReadAllText((Join-Path $blanco5 'canario.txt')), (Get-Acl -LiteralPath (Join-Path $blanco5 'canario.txt')).Sddl, (Get-Acl -LiteralPath $blanco5).Sddl)
    }
    $antes5 = Foto5
    $mysqlDatos = Join-Path $Carpeta 'datos\mysql'; $apartado5 = Join-Path $Carpeta 'datos\mysql-apartado-728'
    $marca5 = Join-Path $Carpeta 'datos\mysql-sin-proteger'
    Stop-Service -Name $Servicio -Force; Stop-Service -Name "$Servicio-mysql" -Force
    Move-Item -LiteralPath $mysqlDatos -Destination $apartado5
    try {
        New-Item -ItemType Junction -Path $mysqlDatos -Target $blanco5 | Out-Null
        foreach ($conMarca in @($false, $true)) {
            if ($conMarca) { [IO.File]::WriteAllText($marca5, "1`n") } elseif (Test-Path -LiteralPath $marca5) { Remove-Item -LiteralPath $marca5 -Force }
            $script:UltimaSalida = ''
            try { Instalar (Join-Path $T 'v5') } catch { $script:UltimaSalida = "$_" }
            $txt = if ($conMarca) { 'con la marca' } else { 'sin la marca' }
            Afirmar ($script:UltimaSalida -match 'es un enlace o unión') "IT-728 P-5: $txt, el instalador se niega ante una unión en datos\mysql"
            Afirmar ((Foto5) -ceq $antes5) "IT-728 P-5: $txt, el destino de la unión quedó intacto (contenido, lista y ACL)"
            Afirmar ((Test-Path -LiteralPath $mysqlDatos) -and ((Get-Item -LiteralPath $mysqlDatos -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) "IT-728 P-5: $txt, la unión plantada sigue existiendo"
        }
    } finally {
        if (Test-Path -LiteralPath $mysqlDatos) { cmd /c rmdir "$mysqlDatos" | Out-Null }   # quita la unión sin seguirla
        if (Test-Path -LiteralPath $marca5) { Remove-Item -LiteralPath $marca5 -Force }
        if (Test-Path -LiteralPath $apartado5) { Move-Item -LiteralPath $apartado5 -Destination $mysqlDatos }
        Start-Service -Name "$Servicio-mysql"; Start-Service -Name $Servicio
        $fin5 = [DateTime]::UtcNow.AddSeconds(90); while (-not (Salud) -and [DateTime]::UtcNow -lt $fin5) { Start-Sleep -Seconds 2 }
        Remove-Item -LiteralPath $blanco5 -Recurse -Force -ErrorAction SilentlyContinue
    }
    Afirmar (Salud) 'IT-728 P-5: devuelto datos\mysql, el servicio vuelve a responder'

    Write-Host '== Actualización cuyo servicio no arranca (IT-155, A3; IT-196)'
    # La migración es buena y "migrar" la termina; lo que falla es Start-Service, que lanza una excepción: debe restaurarse igual.
    Variante (Join-Path $T 'v5') "$ver1-g" (Join-Path $T 'v7') @{ '9008_prueba_no_arranca.sql' = 'CREATE TABLE core_prueba_no_arranca (id INT PRIMARY KEY) ENGINE=InnoDB;' }
    Impedir-Arranque (Join-Path $T 'v7')
    $r = Instalar-QueRecupera (Join-Path $T 'v7')
    Afirmar ($r.Salida -match 'El servicio no arrancó:') 'A3: el arranque del servicio de la versión nueva lanzó una excepción'
    Afirmar ($r.Mensaje -match 'se restauró la versión') "A3: la actualización termina con error avisando que restauró ($($r.Mensaje))"
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq "$ver1-e") 'A3: volvió la versión anterior'
    Afirmar (-not (Test-Path -LiteralPath (Join-Path $Carpeta 'servidor\servidor-real.exe'))) 'A3: volvieron los archivos del servidor anterior'
    Afirmar ((Existe-Tabla 'core_prueba_no_arranca') -eq '0') 'A3: la base no conserva la migración de la versión que no arrancó'
    Afirmar ((Existe-Tabla 'core_prueba_buena') -eq '1') 'A3: sigue la migración de la versión anterior'
    Afirmar (-not (Test-Path -LiteralPath (Join-Path $Carpeta 'actualizacion-en-curso'))) 'A3: no queda la marca de actualización en curso'
    Afirmar (Salud) 'A3: tras restaurar el servicio responde con la versión anterior'
    Verificar-Limitada 'tras restaurar una versión que no arranca'
    # IT-255 (IN-6): antes de restaurar encima, la base que dejó la versión nueva (con su migración y lo que se haya capturado) se conserva y se anuncia.
    $conservadaIn6 = [regex]::Match($r.Salida, 'La base actual se conservó antes de volver a la versión anterior en: (\S+-antes-de-volver-atras\.sql\.gz)').Groups[1].Value
    Afirmar ($conservadaIn6 -and $conservadaIn6.StartsWith((Join-Path $Carpeta 'respaldos\'), [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $conservadaIn6)) "IN-6: la vuelta atrás conservó la base actual en respaldos ($conservadaIn6)"
    Afirmar ((Leer-Gz $conservadaIn6).Contains('core_prueba_no_arranca')) 'IN-6: el volcado conservado tiene lo que la versión nueva dejó en la base'
    Afirmar ($r.Mensaje.Contains("quedó en $conservadaIn6")) 'IN-6: el mensaje final dice dónde quedó la base conservada'

    Write-Host '== Actualización cortada a medias (IT-155, A1; IT-168)'
    # v6 crea una tabla y se queda esperando en la migración siguiente: se mata el instalador y su "migrar" (como un apagón) a media migración.
    Variante (Join-Path $T 'v5') "$ver1-f" (Join-Path $T 'v6') @{ '9006_prueba_cortada.sql' = 'CREATE TABLE core_prueba_cortada (id INT PRIMARY KEY) ENGINE=InnoDB;'; '9007_prueba_espera.sql' = 'DO SLEEP(30);' }
    $marcaCorte = Join-Path $Carpeta 'actualizacion-en-curso'
    $resp = Join-Path $Carpeta 'respaldos'
    Cortar-Actualizacion (Join-Path $T 'v6')
    Afirmar (Test-Path -LiteralPath $marcaCorte) 'la actualización cortada dejó la marca actualizacion-en-curso'
    $fv = Join-Path $Carpeta 'VERSION'
    Afirmar (-not (Test-Path -LiteralPath $fv) -or (Get-Content -LiteralPath $fv -Raw).Trim() -ne "$ver1-f") 'la actualización cortada no anotó la versión nueva'
    # Datos escritos después del corte: la recuperación restaura el respaldo previo, pero antes debe conservarlos en un volcado.
    [void](Consulta "CREATE TABLE core_prueba_despues_corte (marca VARCHAR(40)); INSERT INTO core_prueba_despues_corte VALUES ('escrito-despues-del-corte')")
    Afirmar (@(Get-ChildItem -LiteralPath $resp -Filter '*-antes-de-recuperar.sql.gz').Count -eq 0) 'antes de recuperar no hay ningún volcado de recuperación'
    $r = Instalar-QueRecupera (Join-Path $T 'v6')
    Afirmar ($r.Salida -match 'cortada') 'la corrida tras el corte la reconoce como actualización cortada'
    Afirmar ($r.Mensaje -match 'Se recuperó la versión') "la corrida tras el corte recupera y termina avisando ($($r.Mensaje))"
    $conservadas = @(Get-ChildItem -LiteralPath $resp -Filter '*-antes-de-recuperar.sql.gz')
    Afirmar ($conservadas.Count -eq 1) 'la recuperación conservó un volcado de la base actual'
    Afirmar ((Leer-Gz $conservadas[0].FullName).Contains('escrito-despues-del-corte')) 'el volcado conservado tiene lo escrito después del corte'
    Afirmar ($r.Salida.Contains($conservadas[0].FullName)) 'la recuperación anunció la ruta del volcado conservado'
    Afirmar ((Existe-Tabla 'core_prueba_despues_corte') -eq '0') 'la recuperación restauró el respaldo previo'
    Afirmar ((Get-Content -LiteralPath $fv -Raw).Trim() -eq "$ver1-e") 'tras el corte volvió la versión anterior'
    Afirmar ((Existe-Tabla 'core_prueba_cortada') -eq '0') 'tras el corte la base no conserva la migración a medias'
    Afirmar ((Existe-Tabla 'core_prueba_buena') -eq '1') 'tras el corte sigue la migración de la versión anterior'
    Afirmar (-not (Test-Path -LiteralPath $marcaCorte)) 'la recuperación quitó la marca'
    Afirmar (Salud) 'tras recuperar el corte el servicio responde'

    Write-Host '== Desinstalar con una actualización cortada (IT-155; IT-168)'
    Cortar-Actualizacion (Join-Path $T 'v6')
    Afirmar (Test-Path -LiteralPath $marcaCorte) 'el segundo corte dejó la marca'
    $textoMarca = [IO.File]::ReadAllText($marcaCorte)
    $respaldosAntes = (@(Get-ChildItem -LiteralPath $resp -File | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Length)" }) -join "`n")
    # Lo que haya en la carpeta tras el corte y la recuperación necesita; ninguno se puede perder al desinstalar sin borrar.
    $necesarios = @('actualizacion-en-curso', 'previa\servidor', 'previa\wwwroot', 'previa\migraciones', 'previa\VERSION', 'previa\HUELLA', 'servidor', 'wwwroot', 'migraciones',
        'comando.ps1', 'datos\mysql\mysql', "datos\mysql\$base", 'secretos\mysql-aplicacion.clave.dpapi', 'secretos\mysql-migracion.clave.dpapi', 'secretos\datos-protegidos.clave.dpapi', 'pki\autoridad-local.crt')
    $faltan = @($necesarios | Where-Object { -not (Test-Path -LiteralPath (Join-Path $Carpeta $_)) })
    Afirmar ($faltan.Count -eq 0) "antes de desinstalar está todo lo que la recuperación necesita ($($faltan -join ', '))"
    Set-Location $T   # el instalador deja esta sesión dentro de la carpeta de instalación
    $salidaDes = (& (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio *>&1 | ForEach-Object { Write-Host "$_"; "$_" } | Out-String)
    Afirmar ($salidaDes -match 'actualización cortada') 'desinstalar avisa que hay una actualización cortada'
    Afirmar (-not (Get-Service -Name $Servicio -ErrorAction SilentlyContinue)) 'con la marca, desinstalar quita el servicio'
    $faltan = @($necesarios | Where-Object { -not (Test-Path -LiteralPath (Join-Path $Carpeta $_)) })
    Afirmar ($faltan.Count -eq 0) "con la marca, desinstalar no borra datos ni archivos ($($faltan -join ', '))"
    Afirmar ([IO.File]::ReadAllText($marcaCorte) -ceq $textoMarca) 'con la marca, desinstalar la deja como estaba'
    Afirmar ((@(Get-ChildItem -LiteralPath $resp -File | Sort-Object Name | ForEach-Object { "$($_.Name) $($_.Length)" }) -join "`n") -ceq $respaldosAntes) 'con la marca, desinstalar no borra ni cambia respaldos'
    $r = Instalar-QueRecupera (Join-Path $T 'v6')
    Afirmar ($r.Mensaje -match 'Se recuperó la versión') "reinstalar tras desinstalar con la marca recupera ($($r.Mensaje))"
    Afirmar ((Get-Content -LiteralPath $fv -Raw).Trim() -eq "$ver1-e" -and -not (Test-Path -LiteralPath $marcaCorte)) 'la reinstalación deja la versión anterior sin marca'
    Instalar (Join-Path $T 'v5')
    Afirmar (Salud) 'tras recuperar, el instalador vuelve a correr y el servicio responde'
    Afirmar ((Consulta 'SELECT COUNT(*) FROM core_sucursal') -eq '1') 'los datos siguen tras desinstalar con la marca y reinstalar'

    Write-Host '== Volcado fallido al volver atrás (DEC-214)'
    # La migración de esta variante deja una vista sin su tabla (mysqldump no puede volcarla) y después falla: la actualización va a volver atrás y no puede volcar.
    Variante (Join-Path $T 'v5') "$ver1-dec214" (Join-Path $T 'v214') @{ '9010_prueba_base.sql' = 'CREATE TABLE core_prueba_sin_volcado (id INT PRIMARY KEY) ENGINE=InnoDB;'
        '9011_prueba_vista.sql' = 'CREATE VIEW core_prueba_vista_rota AS SELECT id FROM core_prueba_sin_volcado;'; '9012_prueba_rompe.sql' = 'DROP TABLE core_prueba_sin_volcado;'; '9013_prueba_falla.sql' = 'ESTO NO ES SQL;' }
    function Afirmar-Detenido($r, [string]$Momento) {
        Afirmar ($r.Mensaje.Contains("No se pudo volcar la base actual antes de $Momento")) "DEC-214: avisa que falló el volcado antes de $Momento ($($r.Mensaje))"
        Afirmar ($r.Mensaje -match 'quedó DETENIDO' -and $r.Mensaje -match 'Remedio:.*vuelva a correr el instalador') 'DEC-214: el aviso dice que el servicio quedó detenido y el remedio'
        Start-Sleep -Seconds 6
        $s = Get-Service -Name $Servicio
        Afirmar ($s.Status -eq 'Stopped') "DEC-214: el servicio queda detenido tras el volcado fallido antes de $Momento ($($s.Status))"
        Afirmar ($s.StartType -eq 'Manual') "DEC-214: el servicio no arranca solo al reiniciar ($($s.StartType))"
        Afirmar (-not (Salud)) 'DEC-214: nada responde tras el volcado fallido'
        Afirmar ((Test-Path -LiteralPath $marcaCorte) -and (Test-Path -LiteralPath (Join-Path $Carpeta 'previa'))) 'DEC-214: siguen la marca y los archivos anteriores'
        $previo = [regex]::Match([IO.File]::ReadAllText($marcaCorte), '(?m)^RESPALDO=(.+?)\r?$').Groups[1].Value
        Afirmar ($previo -and (Test-Path -LiteralPath $previo)) 'DEC-214: sigue el respaldo previo'
        Afirmar ("$(Consulta "SELECT COUNT(*) FROM information_schema.views WHERE table_schema='$base' AND table_name='core_prueba_vista_rota'")".Trim() -eq '1') 'DEC-214: no se tocó la base sin haberla guardado'
    }
    Afirmar-Detenido (Instalar-QueRecupera (Join-Path $T 'v214')) 'volver a la versión anterior'
    Afirmar-Detenido (Instalar-QueRecupera (Join-Path $T 'v214')) 'recuperar'
    [void](Consulta 'DROP VIEW core_prueba_vista_rota')
    [void](Consulta "CREATE TABLE core_prueba_capturado (marca VARCHAR(40)); INSERT INTO core_prueba_capturado VALUES ('capturado-por-recapturar')")
    $r = Instalar-QueRecupera (Join-Path $T 'v214')
    Afirmar ($r.Mensaje -match 'Se recuperó la versión') "DEC-214: corregida la causa se recupera ($($r.Mensaje))"
    $s = Get-Service -Name $Servicio
    Afirmar ($s.Status -eq 'Running' -and $s.StartType -eq 'Automatic') 'DEC-214: tras recuperar el servicio queda arrancado y en inicio automático'
    $conservada214 = [regex]::Match($r.Salida, 'La base actual se conservó antes de recuperar en: (\S+-antes-de-recuperar\.sql\.gz)').Groups[1].Value
    Afirmar ($conservada214 -and (Leer-Gz $conservada214).Contains('capturado-por-recapturar')) 'DEC-214: el volcado conservado tiene lo capturado'
    Afirmar ((Existe-Tabla 'core_prueba_capturado') -eq '0') 'DEC-214: lo capturado no se mezcla con la base restaurada'
    Instalar (Join-Path $T 'v5')
    Afirmar ((Test-Path -LiteralPath $conservada214) -and (Test-Path -LiteralPath $conservadaIn6)) 'DEC-214: los volcados conservados no se borran'
    Afirmar (Salud) 'DEC-214: tras recuperar, el instalador vuelve a correr y el servicio responde'

    Write-Host '== Borrar todo en una carpeta que no es una instalación (IT-255, IN-8)'
    $carpetaIn8 = "$Carpeta-in8"
    New-Item -ItemType Directory -Force -Path (Join-Path $carpetaIn8 'algo') | Out-Null
    [IO.File]::WriteAllText((Join-Path $carpetaIn8 'algo\archivo.txt'), 'dato')
    Set-Location $T
    $msgIn8 = ''; try { & (Join-Path $V1 'desinstalar.ps1') -Carpeta $carpetaIn8 -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo *> $null } catch { $msgIn8 = "$_" }
    Afirmar ($msgIn8 -match 'IN-8') "IN-8: -BorrarTodo se niega en una carpeta sin señales de instalación ($msgIn8)"
    Afirmar (Test-Path -LiteralPath (Join-Path $carpetaIn8 'algo\archivo.txt')) 'IN-8: la negativa no borró la carpeta'
    Afirmar ((Get-Service -Name $Servicio -ErrorAction SilentlyContinue) -and (Salud)) 'IN-8: la negativa no detuvo ni quitó el servicio instalado'
    Remove-Item -Recurse -Force -LiteralPath $carpetaIn8

    Write-Host '== Desinstalación conserva los datos'
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio | Out-Null
    Afirmar (-not (Get-Service -Name $Servicio -ErrorAction SilentlyContinue)) 'el servicio ya no existe'
    Afirmar-SinRegla 'tras desinstalar sin borrar todo'
    Afirmar (-not (Get-ScheduledTask -TaskName $tareaRenovar -ErrorAction SilentlyContinue)) 'CA-314-12: desinstalar quita la tarea de renovación'
    Afirmar ((Test-Path (Join-Path $Carpeta 'respaldos')) -and (Test-Path (Join-Path $Carpeta 'secretos\mysql-aplicacion.clave.dpapi')) -and (Test-Path $ca)) 'se conservan respaldos, secretos y autoridad'
    Write-Host '== Base con datos (SPEC-INS-001 5.1, D-23)'
    $ajena = 'prueba_ajena'; $media = 'prueba_media'
    $cnfRaiz = Join-Path $T 'raiz.cnf'
    [IO.File]::WriteAllText($cnfRaiz, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=root`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-administrador.clave.dpapi'))`n")
    $mysqlExe = Join-Path $Carpeta 'mysql\bin\mysql.exe'; $dumpExe = Join-Path $Carpeta 'mysql\bin\mysqldump.exe'
    function Administrar([string]$Sql) {
        $r = Consultar-Sql $cnfRaiz $mysqlExe $Sql $T
        if ($r.Codigo -ne 0) { throw "administrar falló: $($r.Salida)" }
        return $r.Salida
    }
    function Foto-Mysql {  # bases y cuentas, con sus privilegios
        $destino = Join-Path $T 'foto.sql'
        $r = Invoke-Nativo $dumpExe @("--defaults-extra-file=$cnfRaiz", '--skip-dump-date', '--single-transaction', '--routines', '--triggers', '--events', '--no-tablespaces', '--set-gtid-purged=OFF', "--result-file=$destino", '--databases', $base, $ajena)
        if ($r.Codigo -ne 0) { throw "mysqldump falló: $($r.Salida)" }
        return ([IO.File]::ReadAllText($destino) + (Administrar 'SELECT User, Host, authentication_string FROM mysql.user ORDER BY 1, 2; SELECT * FROM mysql.db ORDER BY Db, User, Host; SELECT Db, User, Host, Table_name, Table_priv FROM mysql.tables_priv ORDER BY 1, 2, 3, 4;'))
    }
    function Conteos { return "$(Consulta "SELECT CONCAT_WS(' ', (SELECT COUNT(*) FROM core_organizacion), (SELECT COUNT(*) FROM core_empresa), (SELECT COUNT(*) FROM core_sucursal))")".Trim() }
    function Negar-Base([string]$Texto, [hashtable]$Extra) {
        $mensaje = ''
        try { Instalar (Join-Path $T 'v5') $Extra } catch { $mensaje = "$_" }
        Set-Location $T
        Afirmar ($mensaje.Contains($Texto)) "5.1: se niega y dice «$Texto» ($mensaje)"
    }
    Set-Location $T
    Instalar (Join-Path $T 'v5')
    Set-Location $T
    Afirmar ($script:UltimaSalida -notmatch 'ya tiene datos de esta sucursal') 'D-P5: reinstalar tras desinstalar, con la configuración guardada, sigue sin confirmación'
    $conteos = Conteos
    Write-Host '== Instalación inicial incompleta: marca y recreación de la base (IT-1300)'
    Correr-Hijo 'probar-base-incompleta-windows.ps1' @{ Guiones = $V1; Mysql = $mysqlExe; Cnf = $cnfRaiz }
    [void](Administrar "CREATE DATABASE $ajena; CREATE TABLE $ajena.pedidos (id INT PRIMARY KEY); INSERT INTO $ajena.pedidos VALUES (1);")
    Stop-Service -Name $Servicio -Force
    $antes = Foto-Mysql
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio | Out-Null
    $parametros = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
    $textoParametros = [IO.File]::ReadAllText($parametros)
    Negar-Base 'otra aplicación' @{ BaseDatos = $ajena }
    Negar-Base 'otra aplicación' @{ BaseDatos = $ajena; ConfirmoBaseConDatos = $true }
    Negar-Base 'otra sucursal' @{ SucursalCodigo = 'S2'; ConfirmoBaseConDatos = $true }
    Negar-Base 'otra sucursal' @{ IdentificadorFiscal = 'XEXX010101000'; ConfirmoBaseConDatos = $true }
    Afirmar ([IO.File]::ReadAllText($parametros) -ceq $textoParametros) '5.1: las negativas no cambian la configuración guardada'
    Remove-Item -LiteralPath $parametros -Force
    Negar-Base '-ConfirmoBaseConDatos' @{}
    # MySQL existente (el propio, que quedó corriendo): se comprueba antes de crear la carpeta; sin poder comprobar, se niega.
    $otraCarpeta = "$Carpeta-d23"
    $existente = @{ Carpeta = $otraCarpeta; Mysql = 'existente'; MysqlBin = (Join-Path $Carpeta 'mysql\bin'); MysqlAdminUsuario = 'root' }
    $claveAnterior = $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA
    try {
        $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA = Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-administrador.clave.dpapi')
        Negar-Base '-ConfirmoBaseConDatos' $existente
        $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA = 'incorrecta-de-prueba'
        $confirmada = $existente.Clone(); $confirmada['ConfirmoBaseConDatos'] = $true
        Negar-Base 'no se pudo comprobar' $confirmada
    } finally { $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA = $claveAnterior }
    Afirmar (-not (Test-Path -LiteralPath $otraCarpeta)) 'D-P1: las negativas no crean la carpeta'
    Afirmar ((Foto-Mysql) -ceq $antes) '5.1: ninguna negativa cambió las bases ni las cuentas'
    Instalar (Join-Path $T 'v5') @{ ConfirmoBaseConDatos = $true; Organizacion = 'Otro nombre de organizacion' }
    Set-Location $T
    Afirmar ($script:UltimaSalida -match 'AVISO: la base') '5.1: con confirmación avisa y sigue'
    Afirmar ((Conteos) -eq $conteos) '5.1: instalar sobre la misma sucursal no duplica organización, empresa ni sucursal'
    Afirmar (Salud) '5.1: tras confirmar el servicio responde'
    [void](Consulta 'INSERT INTO core_prueba_buena VALUES (11)')
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio | Out-Null
    Write-Host '== Instalación nueva sobre una base con datos: respaldo antes de migrar (DEC-212, N-01)'
    Variante (Join-Path $T 'v5') "$ver1-n01" (Join-Path $T 'v9') @{ '9006_prueba_n01_antes.sql' = 'CREATE TABLE core_prueba_n01 (id INT PRIMARY KEY) ENGINE=InnoDB;'; '9007_prueba_falla.sql' = 'ESTO NO ES SQL;' }
    $previosN01 = @(Get-ChildItem (Join-Path $Carpeta 'respaldos') -Filter '*-antes-de-instalar.sql.gz' | ForEach-Object { $_.FullName })
    # Si el instalador termina con error, Instalar no alcanza a guardar su salida: el mensaje viene de la excepción y el respaldo se busca en la carpeta.
    $mensaje = ''; try { Instalar (Join-Path $T 'v9') @{ ConfirmoBaseConDatos = $true } } catch { $mensaje = "$_" }
    Set-Location $T
    Afirmar ($mensaje -match "Las migraciones fallaron; la base '$base' se devolvió") "N-01: al fallar la migración, devolvió la base ($mensaje)"
    $nuevosN01 = @(Get-ChildItem (Join-Path $Carpeta 'respaldos') -Filter '*-antes-de-instalar.sql.gz' | Where-Object { $previosN01 -notcontains $_.FullName })
    Afirmar ($nuevosN01.Count -eq 1 -and (Leer-Gz $nuevosN01[0].FullName).Contains('core_prueba_buena')) 'N-01: respaldó la base, con sus datos, antes de migrar'
    Afirmar ($mensaje.Contains($nuevosN01[0].FullName)) 'N-01: el error dice dónde quedó el respaldo'
    Afirmar ((Existe-Tabla 'core_prueba_n01') -eq '0') 'N-01: la base no quedó a medias con lo que alcanzó la migración fallida'
    Afirmar ((Consulta 'SELECT id FROM core_prueba_buena').Trim() -eq '11' -and (Conteos) -eq $conteos) 'N-01: la base devuelta conserva sus datos'
    Instalar (Join-Path $T 'v5')
    Set-Location $T
    Afirmar ((Salud) -and (Consulta 'SELECT id FROM core_prueba_buena').Trim() -eq '11') 'N-01: tras devolver la base, repetir con una versión buena funciona sin perder datos'
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio | Out-Null
    # IT-1300: el guion crea una tabla y después falla (MySQL no deshace el DDL). El reintento con v5 crea la misma tabla: solo termina bien si la base se recreó.
    Variante (Join-Path $T 'v5') "$ver1-h" (Join-Path $T 'v8') @{ '9005_prueba_buena.sql' = "CREATE TABLE core_prueba_buena (id INT PRIMARY KEY) ENGINE=InnoDB;`nESTO NO ES SQL;" }
    $mensaje = ''; try { Instalar (Join-Path $T 'v8') @{ BaseDatos = $media } } catch { $mensaje = "$_" }
    Set-Location $T
    Afirmar ($mensaje -match 'Las migraciones fallaron') "la instalación limpia con migración rota falla al migrar ($mensaje)"
    $marcaIncompleta = Join-Path $Carpeta 'instalacion-incompleta'
    $objetosMedia = "SELECT (SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$media') + (SELECT COUNT(*) FROM information_schema.routines WHERE routine_schema='$media') + (SELECT COUNT(*) FROM information_schema.events WHERE event_schema='$media') + (SELECT COUNT(*) FROM information_schema.triggers WHERE trigger_schema='$media')"
    Afirmar ("$(Administrar $objetosMedia)".Trim() -eq '0') 'AC-1300-1: tras el fallo la base creada por esta instalación quedó recreada y vacía'
    Afirmar ((Test-Path -LiteralPath $marcaIncompleta -PathType Leaf) -and [IO.File]::ReadAllText($marcaIncompleta).Trim() -ceq "127.0.0.1:${MysqlPuerto}:$media") 'AC-1300-1: tras el fallo sigue la marca, con anfitrión, puerto y base'
    Instalar (Join-Path $T 'v5') @{ BaseDatos = $media }
    Set-Location $T
    Afirmar (Salud) 'D-P5: una instalación limpia que falló a medias se repite sin confirmación'
    Afirmar (-not (Test-Path -LiteralPath $marcaIncompleta)) 'AC-1300-1: al terminar bien no queda la marca'

    Write-Host '== Cortafuegos de Windows al cambiar de puerto (SPEC-INS-001 §6, IT-1132)'
    $puertoAnterior = $Puerto; $otroPuerto = $Puerto + 2
    while ($otroPuerto -eq $MysqlPuerto -or (Puerto-Ocupado $otroPuerto)) { $otroPuerto++ }
    Afirmar-SoloPuerto $puertoAnterior 'antes de cambiar de puerto'
    $Puerto = $otroPuerto   # Salud pregunta en el puerto de la instalación
    Instalar (Join-Path $T 'v5') @{ BaseDatos = $media; Puerto = $otroPuerto }
    Set-Location $T
    Afirmar (Salud) "IT-1132: el servidor responde en el puerto nuevo $otroPuerto"
    Afirmar-PuertoCambiado $otroPuerto

    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio | Out-Null
    Pasa 'IT-739: el guion llegó al final (cierre de la prueba de punta a punta)'
    Write-Host 'RESULTADO: todo pasa'
} catch {
    Write-Host "$_"; Write-Host "FALLA  $($_.InvocationInfo.PositionMessage)"; $script:fallo739 = $true
} finally {
    $ErrorActionPreference = 'Continue'
    try { & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo *> $null } catch { Write-Host "Limpieza: $_" }
    # IT-1132: la limpieza no depende de desinstalar.ps1; quita la regla (también la del puerto alterno) y devuelve los perfiles como estaban.
    try { Quitar-ReglasDePrueba } catch { Write-Host "Limpieza: $_" }
    try { foreach ($perfil in $perfilesOriginales) { Set-NetFirewallProfile -Name $perfil.Nombre -Enabled $perfil.Activo } } catch { Write-Host "Limpieza: $_" }
    Get-ChildItem Cert:\LocalMachine\Root | Where-Object { $_.Subject -like 'CN=Autoridad local - Sucursal de prueba*' } | Remove-Item -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force $T -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force "$Carpeta-in8" -ErrorAction SilentlyContinue
}
if ($script:fallo739) { exit 1 }
