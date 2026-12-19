<#
Prueba de punta a punta del respaldo programado y la restauración en Windows (IT-025; SPEC-INS-001 §2.1; criterios 1 a 6).
Instala de verdad con un paquete, respalda, borra la instalación y restaura en un equipo limpio. Úsela solo en un equipo de prueba (la
integración continua usa el ejecutor windows-latest). Ninguna llave ni contraseña es literal: todas se generan al correr.
Uso (como administrador): .\probar-respaldo-windows.ps1 -Paquete plataforma-X-win-x64.zip -RaizDestinos D:\prueba-respaldos [-Puerto 8444] [-MysqlPuerto 3398]
#>
param(
    [Parameter(Mandatory)][string]$Paquete,
    [Parameter(Mandatory)][string]$RaizDestinos,   # carpeta en OTRA unidad que la de -Carpeta: ahí van los "discos" de respaldo
    [int]$Puerto = 8444,
    [int]$MysqlPuerto = 3398,
    [string]$Carpeta = 'C:\PruebaRespaldo',
    [string]$Servicio = 'PruebaRespaldo',
    [string]$PaqueteMysql = ''
)
$ErrorActionPreference = 'Stop'
$base = 'prueba_respaldo'
$T = Join-Path ([IO.Path]::GetTempPath()) ("prueba-resp-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
function Pasa([string]$t) { Write-Host "PASA   $t" }
function Falla([string]$t) { throw "FALLA  $t" }
function Afirmar([bool]$condicion, [string]$t) { if (-not $condicion) { Falla $t } else { Pasa $t } }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path $Paquete).Path, (Join-Path $T 'v1'))
$V1 = (Get-ChildItem (Join-Path $T 'v1') -Directory | Select-Object -First 1).FullName
. (Join-Path $V1 'lib\comun.ps1')
. (Join-Path $V1 'lib\cifrado.ps1')
$ca = Join-Path $Carpeta 'pki\autoridad-local.crt'
if (Mismo-Volumen $RaizDestinos $Carpeta) { Falla "-RaizDestinos ($RaizDestinos) está en la misma unidad que -Carpeta ($Carpeta): se necesitan dos unidades." }

$D1 = Join-Path $RaizDestinos 'disco-respaldos'; $DRet = Join-Path $RaizDestinos 'disco-retencion'; $DNo = Join-Path $RaizDestinos 'disco-que-desaparece'; $DSalto = Join-Path $RaizDestinos 'disco-salto'
foreach ($d in @($D1, $DRet, $DNo, $DSalto)) { if (Test-Path $d) { Remove-Item -Recurse -Force $d }; New-Item -ItemType Directory $d | Out-Null }
$vhd = Join-Path $T 'pequeno.vhd'; $letraPequena = $null

$args1 = @{
    SucursalNombre = 'Sucursal de respaldo'; SucursalCodigo = 'S1'; Direccion = 'localhost'; Puerto = $Puerto; Carpeta = $Carpeta; NombreServicio = $Servicio
    BaseDatos = $base; Organizacion = 'Organizacion de prueba'; RazonSocial = 'Empresa de prueba SA'; IdentificadorFiscal = 'XAXX010101000'; Moneda = 'MXN'
    AdminNombreAcceso = 'admin'; AdminNombre = 'Administrador de prueba'; ZonaHoraria = 'America/Mexico_City'; PreciosConImpuesto = 'si'
    PrimeraPcNombre = 'Caja de prueba'; PrimeraPcTipo = 'caja'; Mysql = 'instalar'; MysqlPuerto = $MysqlPuerto; ModoInstalacion = '2'
}
if ($PaqueteMysql) { $args1['PaqueteMysql'] = $PaqueteMysql }
$restaurarExtra = @{ MysqlPuerto = $MysqlPuerto; Puerto = $Puerto; Mysql = 'instalar' }
if ($PaqueteMysql) { $restaurarExtra['PaqueteMysql'] = $PaqueteMysql }

function Instalar([hashtable]$Extra = @{}) {
    $p = $args1.Clone(); foreach ($k in $Extra.Keys) { $p[$k] = $Extra[$k] }
    $salida = & (Join-Path $V1 'instalar.ps1') @p *>&1 | ForEach-Object { Write-Host "$_"; "$_" }
    $script:UltimaSalida = ($salida | Out-String)
}
function Cnf-App {
    $cnf = Join-Path $T 'q.cnf'
    [IO.File]::WriteAllText($cnf, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=plataforma_mig`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-migracion.clave.dpapi'))`n")
    return $cnf
}
function Consulta([string]$Sql) {
    $f = Join-Path $T 'q.sql'; [IO.File]::WriteAllText($f, $Sql, (New-Object Text.UTF8Encoding($false)))
    $r = Invoke-Nativo (Join-Path $Carpeta 'mysql\bin\mysql.exe') @("--defaults-extra-file=$(Cnf-App)", '-N', $base, '-e', ('source ' + $f.Replace('\', '/')))
    if ($r.Codigo -ne 0) { throw "consulta falló: $($r.Salida)" }
    return $r.Salida
}
function Volcado-Tablas([string[]]$Tablas) {
    $o = Join-Path $T 'volcado.sql'
    $r = Invoke-Nativo (Join-Path $Carpeta 'mysql\bin\mysqldump.exe') (@("--defaults-extra-file=$(Cnf-App)", '--skip-comments', '--skip-extended-insert', '--no-tablespaces', '--set-gtid-purged=OFF', "--result-file=$o", $base) + $Tablas)
    if ($r.Codigo -ne 0) { throw "volcado falló: $($r.Salida)" }
    return (Get-FileHash $o -Algorithm SHA256).Hash
}
function Salud { try { return ((Obtener-Https 'localhost' $Puerto '/api/v1/core/salud' $ca) -match '"estado":"ok"') } catch { return $false } }
function Respaldar { return (Invoke-Nativo 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Carpeta 'respaldo.ps1'))) }
function Verificar([string]$Archivo, [string]$Clave) {
    $env:PLATAFORMA_CLAVE_RECUPERACION = $Clave
    try { return (Invoke-Nativo 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Carpeta 'respaldo.ps1'), '-Verificar', $Archivo)) }
    finally { Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue }
}
function Respaldos([string]$Dir) { return @(Get-ChildItem -LiteralPath $Dir -File -Filter "plataforma-$Servicio-*.respaldo" -ErrorAction SilentlyContinue | Sort-Object Name) }
function Poner-Destino([string]$Dir) {
    $ruta = Join-Path $Carpeta 'configuracion\respaldo.conf'
    $nuevo = ([IO.File]::ReadAllLines($ruta) | ForEach-Object { if ($_ -like 'Destino=*') { "Destino=$Dir" } else { $_ } }) -join "`n"
    [IO.File]::WriteAllText($ruta, $nuevo + "`n")
}
function Nombre-Viejo([int]$Dias, [int]$Horas, [string]$Sucursal = (Sucursal-ParaArchivo 'S1'), [string]$Serv = $Servicio) { return ('plataforma-{0}-{1}-{2}.respaldo' -f $Serv, $Sucursal, [DateTime]::UtcNow.AddDays(-$Dias).AddHours(-$Horas).ToString('yyyyMMdd-HHmmss')) }
# Las muestras las escribe otro proceso mientras se leen: se abren con permiso de lectura y escritura compartidos.
function Leer-Muestras { $fs = [IO.File]::Open($muestras, 'Open', 'Read', 'ReadWrite'); try { return ([IO.StreamReader]::new($fs).ReadToEnd() -split "`r?`n") } finally { $fs.Dispose() } }
function Esperar-Muestra([string]$Patron, [int]$Segundos) {
    $fin = [DateTime]::UtcNow.AddSeconds($Segundos)
    do {
        # Un choque pasajero con la escritura del observador no es una falla: se vuelve a leer hasta agotar el tiempo.
        try { if ((Test-Path $muestras) -and @(Leer-Muestras | Where-Object { $_ -like $Patron }).Count -gt 0) { return $true } } catch { }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $fin)
    return $false
}
function Diskpart([string]$Guion) { $f = Join-Path $T 'dp.txt'; Set-Content -LiteralPath $f -Value $Guion -Encoding ASCII; $r = Invoke-Nativo 'diskpart.exe' @('/s', $f); return $r }


# IT-728: ayudas para plantar uniones y comprobar que nada ajeno cambió. Todo lo que crea la prueba fija su ACL explícita (las carpetas del runner heredan otra por omisión).
function Nuevo-Blanco([string]$Nombre, [string]$Texto) {
    $b = Join-Path $T $Nombre; New-Item -ItemType Directory $b | Out-Null; Proteger-Ruta $b @() 'F'
    [IO.File]::WriteAllText((Join-Path $b 'canario.txt'), $Texto)
    return $b
}
function Foto-Blanco([string]$Dir) {
    $f = Join-Path $Dir 'canario.txt'
    $lista = (@(Get-ChildItem -LiteralPath $Dir -Force -Recurse | ForEach-Object { $_.FullName.Substring($Dir.Length) }) | Sort-Object) -join ','
    return ('{0}|{1}|{2}|{3}' -f [IO.File]::ReadAllText($f), (Get-Acl -LiteralPath $f).Sddl, (Get-Acl -LiteralPath $Dir).Sddl, $lista)
}
function Es-Enlace([string]$Ruta) {
    $i = Get-Item -LiteralPath $Ruta -Force -ErrorAction SilentlyContinue
    return [bool]($i -and ($i.Attributes -band [IO.FileAttributes]::ReparsePoint))
}
function Plantar-Union([string]$Enlace, [string]$Destino) { New-Item -ItemType Junction -Path $Enlace -Target $Destino | Out-Null }
function Quitar-Plantado([string]$Ruta) {   # quita la unión o el enlace sin seguirlo; nunca Remove-Item -Recurse sobre un enlace
    if (-not (Es-Enlace $Ruta)) { return }
    if ((Get-Item -LiteralPath $Ruta -Force).PSIsContainer) { cmd /c rmdir "$Ruta" | Out-Null } else { cmd /c del /f /q "$Ruta" | Out-Null }
}
function Plantar-Simbolico([string]$Enlace, [string]$Destino, [string]$Etiqueta) {
    # Falla si no se puede crear (los runners son administradores); solo se omite con IT728_OMITIR_SIMBOLICO=1.
    try { New-Item -ItemType SymbolicLink -Path $Enlace -Target $Destino -ErrorAction Stop | Out-Null; return $true }
    catch { if ($env:IT728_OMITIR_SIMBOLICO -eq '1') { Write-Host "$Etiqueta omitida por IT728_OMITIR_SIMBOLICO ($_)"; return $false } else { Afirmar $false "$Etiqueta`: no se pudo crear el enlace simbólico ($_)" } }
}

$muestras = Join-Path $T 'procesos.txt'; $observador = $null
try {
    Write-Host '== Nombres de respaldo por código de sucursal (IT-027)'
    # Valores calculados con otra implementación (Python): la parte legible más 8 hexadecimales del SHA-256 del código exacto; son los mismos en Linux.
    $esperado = [ordered]@{ 'S-1' = 'S_1_6636c92b'; 'S.1' = 'S_1_dee438fb'; 'S_1' = 'S_1_7f37d047'; 'S1' = 'S1_3696ad59'; 'S10' = 'S10_3d16e901'; ([string][char]0xC1 + 'vila 2') = '_vila_2_557c35e2'; ([string][char]0xD1 + 'and' + [char]0xFA + '-3') = '_and_3_efd0ff60' }
    foreach ($codigo in $esperado.Keys) { Afirmar ((Sucursal-ParaArchivo $codigo) -ceq $esperado[$codigo]) "el código '$codigo' da '$($esperado[$codigo])'" }
    Afirmar (((Sucursal-ParaArchivo 'S-1'), (Sucursal-ParaArchivo 'S.1'), (Sucursal-ParaArchivo 'S_1') | Select-Object -Unique).Count -eq 3) 'S-1, S.1 y S_1 dan nombres distintos, también con acentos, y son los mismos valores que en Linux'

    Write-Host '== Observador de procesos'
    $observador = Start-Job -ArgumentList $muestras -ScriptBlock {
        param($f)
        while ($true) { Get-CimInstance Win32_Process | ForEach-Object { $_.CommandLine } | Add-Content -LiteralPath $f; Start-Sleep -Milliseconds 30 }
    }
    # El trabajo tarda en arrancar (es otro proceso de PowerShell): el control se lanza solo cuando ya está muestreando.
    Afirmar (Esperar-Muestra '?*' 60) 'el observador de procesos escribió su primera muestra'
    Start-Process cmd.exe -ArgumentList '/c ping -n 4 127.0.0.1 > nul & rem control-observador-de-procesos' -WindowStyle Hidden
    Afirmar (Esperar-Muestra '*control-observador-de-procesos*' 30) 'el observador de procesos ve los argumentos de un proceso corto (control positivo)'

    Write-Host '== Validaciones del destino (criterio 4)'
    $msg = ''; try { Instalar @{ RespaldoDestino = (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') } } catch { $msg = "$_" }
    Afirmar ($msg -match 'no existe') 'un destino que no existe se rechaza'
    New-Item -ItemType Directory (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') | Out-Null
    $msg = ''; try { Instalar @{ RespaldoDestino = (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') } } catch { $msg = "$_" }
    Remove-Item (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') -Force
    Afirmar ($msg -match 'mismo volumen') 'el destino en el mismo volumen que los datos se rechaza'
    Afirmar (-not (Test-Path (Join-Path $Carpeta 'VERSION'))) 'el rechazo no deja una instalación'

    Write-Host '== Mismo volumen real (uniones, subst, \\localhost\c$)'
    $objetivo = Join-Path (Split-Path $Carpeta) 'PruebaVolumenObjetivo'; New-Item -ItemType Directory $objetivo -Force | Out-Null
    $union = Join-Path $RaizDestinos 'union-hacia-c'; if (Test-Path $union) { Remove-Item $union -Force }
    New-Item -ItemType Junction -Path $union -Target $objetivo | Out-Null
    Afirmar (Mismo-Volumen $union $Carpeta) 'una unión (junction) en otra unidad que apunta a la unidad de los datos cuenta como el mismo volumen'
    Remove-Item $union -Force
    $letraSubst = [char[]]'JKLMNOPQ' | Where-Object { -not (Test-Path "${_}:\") } | Select-Object -First 1
    & subst.exe "${letraSubst}:" $objetivo | Out-Null
    try { Afirmar (Mismo-Volumen "${letraSubst}:\" $Carpeta) 'una unidad creada con subst hacia la unidad de los datos cuenta como el mismo volumen' }
    finally { & subst.exe "${letraSubst}:" /d | Out-Null }
    if (Test-Path "\\localhost\c$\PruebaVolumenObjetivo") { Afirmar (Mismo-Volumen '\\localhost\c$\PruebaVolumenObjetivo' $Carpeta) '\\localhost\c$ cuenta como el mismo volumen que C:' }
    else { Write-Host 'PENDIENTE (no verificado): \\localhost\c$ no es accesible en este equipo.' }
    Remove-Item $objetivo -Force
    Afirmar (-not (Mismo-Volumen $RaizDestinos $Carpeta)) 'dos unidades distintas no son el mismo volumen'

    Write-Host '== Instalación sin respaldo y luego se agrega (instalación existente)'
    Instalar
    Afirmar (-not (Get-ScheduledTask -TaskName "$Servicio-respaldo" -ErrorAction SilentlyContinue)) 'una instalación sin -RespaldoDestino no programa respaldo'
    [void](Consulta 'CREATE TABLE core_prueba_respaldo (id INT PRIMARY KEY, texto VARCHAR(40)); INSERT INTO core_prueba_respaldo VALUES (1, ''dato del mostrador'')')
    New-Item -ItemType Directory (Join-Path $Carpeta 'archivos\adjuntos') -Force | Out-Null
    $bytes = New-Object byte[] 200000; (New-Object Random).NextBytes($bytes)
    $adjunto = Join-Path $Carpeta 'archivos\adjuntos\factura.bin'; [IO.File]::WriteAllBytes($adjunto, $bytes)
    $sumaAdjunto = (Get-FileHash $adjunto -Algorithm SHA256).Hash
    $huellaCaAntes = Huella-Formato (Certificado-DePem $ca); Copy-Item $ca (Join-Path $T 'ca-original.crt')

    Instalar @{ RespaldoDestino = $D1; RespaldoHora = '03:15'; RespaldoDias = 14 }
    $tarea = Get-ScheduledTask -TaskName "$Servicio-respaldo" -ErrorAction SilentlyContinue
    Afirmar ($null -ne $tarea -and $tarea.Principal.UserId -eq 'SYSTEM' -and $tarea.Triggers[0].StartBoundary -match 'T03:15:00') 'criterio 1 (Windows): el instalador agrega el respaldo diario (Programador de tareas, SYSTEM, 03:15) a una instalación existente'
    Afirmar ((Respaldos $D1).Count -eq 1) 'el primer respaldo quedó en el destino y pasó su verificación'
    $m = [regex]::Match($script:UltimaSalida, 'RECUPERACI.N DE LOS RESPALDOS[^\r\n]*\r?\n\s+([0-9A-F-]{71})')
    Afirmar $m.Success 'el instalador mostró la clave de recuperación'
    $clave = Clave-Normalizar $m.Groups[1].Value
    Afirmar (Clave-Valida $clave) 'la clave de recuperación tiene el formato esperado'
    $acl = (Get-Acl (Join-Path $Carpeta 'respaldo.ps1')).Access | ForEach-Object { $_.IdentityReference.Value }
    Afirmar (-not ($acl | Where-Object { $_ -match 'Users|Everyone|Authenticated' })) 'lo que corre como SYSTEM solo lo cambian SYSTEM y Administradores'

    Write-Host '== Reinstalar no repite la clave ni el respaldo'
    Instalar @{ RespaldoDestino = $D1; RespaldoHora = '03:15'; RespaldoDias = 14 }
    Afirmar ($script:UltimaSalida -notmatch 'RECUPERACI.N DE LOS RESPALDOS' -and (Respaldos $D1).Count -eq 1) 'una reinstalación idéntica no vuelve a mostrar la clave ni respalda otra vez'
    Instalar
    $parametros = [IO.File]::ReadAllLines((Join-Path $Carpeta 'configuracion\parametros-instalacion.env'))
    Afirmar (($parametros -ccontains "RESP_DESTINO=$D1") -and ($parametros -ccontains 'RESP_HORA=03:15') -and ($parametros -ccontains 'RESP_DIAS=14') -and $script:UltimaSalida -notmatch 'Sin -RespaldoDestino|RECUPERACI.N DE LOS RESPALDOS') 'R5 (DEC-209): al omitir las opciones de respaldo se conservan las instaladas'

    Write-Host '== Cifrado y clave (criterio 2)'
    $primero = (Respaldos $D1)[0].FullName
    $claveEnTexto = (Get-ChildItem $D1, (Join-Path $Carpeta 'registro') -Recurse -File | Select-String -SimpleMatch -Pattern $clave, (Clave-ParaMostrar $clave) -List -ErrorAction SilentlyContinue)
    Afirmar (-not $claveEnTexto) 'la clave de recuperación no queda en el destino ni en los registros'
    $contenido = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($primero))
    Afirmar ($contenido -notmatch 'CREATE TABLE|plataforma_(app|mig)|PRIVATE KEY|core_sucursal') 'el respaldo no contiene texto legible'
    $otra = Clave-Nueva
    Afirmar ((Verificar $primero $otra).Codigo -ne 0) 'criterio 2: con otra clave el respaldo no se abre'
    Afirmar ((Verificar $primero $clave).Codigo -eq 0) 'criterio 2: con su clave el respaldo se verifica'

    Write-Host '== Respaldo manual y contrato registrar-respaldo'
    $antesDatos = Volcado-Tablas @('core_usuario', 'core_asignacion_rol', 'core_sucursal', 'core_empresa', 'core_organizacion', 'core_prueba_respaldo')
    $r = Respaldar; Write-Host $r.Salida
    Afirmar ($r.Codigo -eq 0 -and (Respaldos $D1).Count -eq 2) 'el respaldo manual quedó en el destino'
    $paraRestaurar = Join-Path $T 'para-restaurar.respaldo'; Copy-Item (Respaldos $D1)[-1].FullName $paraRestaurar
    $maestraAntes = Leer-Protegido (Join-Path $Carpeta 'secretos\datos-protegidos.clave.dpapi')
    Afirmar ((Get-Content (Join-Path $Carpeta 'registro\respaldo.log') -Raw) -match 'Respaldo correcto') 'el registro anota el respaldo correcto'
    $real = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('registrar-respaldo', '--resultado', 'correcto', '--inicio', '2026-01-01T00:00:00Z', '--fin', '2026-01-01T00:01:00Z', '--detalle', 'prueba del contrato')
# Un servidor sin la orden la trata como arranque del anfitrión: choca con el servicio en marcha o la reconoce como desconocida.
    if ($real.Salida -match 'Comando desconocido' -or ($real.Codigo -ne 0 -and $real.Salida -match 'Migraciones verificadas|Address already in use|ya est')) {
        Write-Host "PENDIENTE (no verificado): el servidor de esta rama no trae 'registrar-respaldo' (lo agrega IT-023); la integración con el servidor real queda por verificar."
        Afirmar (Test-Path (Join-Path $Carpeta 'registro\respaldo-pendiente.txt')) 'si el servidor no registra el resultado, el respaldo sigue siendo correcto y el resultado queda pendiente para reintentar'
    } else {
        Afirmar ($real.Codigo -eq 0) 'el servidor real aceptó registrar-respaldo y salió con 0'
        Afirmar ([int](Consulta "SELECT COUNT(*) FROM core_tarea_ejecucion WHERE tarea='respaldo'") -ge 1) 'el servidor real guardó la ejecución de la tarea respaldo'
    }
    # Doble declarado del comando del servidor, para comprobar el contrato de argumentos.
    $comando = Join-Path $Carpeta 'comando.ps1'; Copy-Item $comando (Join-Path $T 'comando.real.ps1')
    $llamadas = Join-Path $T 'llamadas.txt'
    Set-Content -LiteralPath $comando -Value "Add-Content -LiteralPath '$llamadas' -Value (`$args -join ' ')`nexit 0"
    $r = Respaldar
    $ultima = (Get-Content $llamadas | Where-Object { $_ -like 'registrar-respaldo*' } | Select-Object -Last 1)
    Afirmar ($ultima -match '^registrar-respaldo --resultado correcto --inicio \d{4}-\d{2}-\d{2}T[\d:]{8}Z --fin \d{4}-\d{2}-\d{2}T[\d:]{8}Z --detalle ') "el respaldo informa 'registrar-respaldo --resultado correcto --inicio <ISO> --fin <ISO> --detalle …'"
    Afirmar (-not (Test-Path (Join-Path $Carpeta 'registro\respaldo-pendiente.txt'))) 'lo pendiente se reintenta cuando hay servidor'
    $total = (Respaldos $D1).Count

    Write-Host '== Respaldo con una actualización sin resolver (IT-300, H3)'
    $marca = Join-Path $Carpeta 'actualizacion-en-curso'; [IO.File]::WriteAllText($marca, 'prueba')
    $r = Respaldar
    Remove-Item -LiteralPath $marca -Force
    Afirmar ($r.Codigo -ne 0 -and $r.Salida -match 'H3: ' -and (Respaldos $D1).Count -eq $total) 'H3: con una actualización sin resolver el respaldo falla y no escribe ni borra'
    Afirmar ((Get-Content $llamadas | Where-Object { $_ -like 'registrar-respaldo*' } | Select-Object -Last 1) -match '--resultado fallido') 'H3: se informa como fallido'

    Write-Host '== Destino no disponible (criterio 4)'
    Poner-Destino $DNo; Remove-Item -Recurse -Force $DNo
    $r = Respaldar
    Afirmar ($r.Codigo -ne 0 -and $r.Salida -match 'no está disponible') 'criterio 4: el destino no disponible se niega'
    Afirmar ((Get-Content $llamadas | Where-Object { $_ -like 'registrar-respaldo*' } | Select-Object -Last 1) -match '--resultado fallido') 'criterio 4: el destino no disponible se registra como fallido'
    Poner-Destino (Join-Path (Split-Path $Carpeta) 'carpeta-del-mismo-disco'); New-Item -ItemType Directory (Join-Path (Split-Path $Carpeta) 'carpeta-del-mismo-disco') | Out-Null
    $r = Respaldar
    Afirmar ($r.Codigo -ne 0 -and $r.Salida -match 'mismo volumen' -and -not (Get-ChildItem (Join-Path (Split-Path $Carpeta) 'carpeta-del-mismo-disco'))) 'criterio 4: si el destino queda en el mismo volumen que los datos, la ejecución programada se niega y no escribe'
    Remove-Item -Recurse -Force (Join-Path (Split-Path $Carpeta) 'carpeta-del-mismo-disco')
    Poner-Destino $D1
    Afirmar ((Respaldos $D1).Count -eq $total) 'un respaldo fallido no cambia los respaldos del destino'

    Write-Host '== Respaldo alterado o truncado (criterio 3)'
    $b = [IO.File]::ReadAllBytes($paraRestaurar)
    [IO.File]::WriteAllBytes((Join-Path $T 'truncado.respaldo'), [byte[]]($b[0..([int]($b.Length / 2))]))
    [IO.File]::WriteAllBytes((Join-Path $T 'truncado1.respaldo'), [byte[]]($b[0..($b.Length - 2)]))
    $c = [byte[]]$b.Clone(); $c[[int]($b.Length / 2)] = [byte]($c[[int]($b.Length / 2)] -bxor 0x5a); [IO.File]::WriteAllBytes((Join-Path $T 'alterado.respaldo'), $c)
    $c = [byte[]]$b.Clone(); $c[$b.Length - 5] = [byte]($c[$b.Length - 5] -bxor 0x5a); [IO.File]::WriteAllBytes((Join-Path $T 'alterado-etiqueta.respaldo'), $c)
    foreach ($malo in 'truncado', 'truncado1', 'alterado', 'alterado-etiqueta') {
        Afirmar ((Verificar (Join-Path $T "$malo.respaldo") $clave).Codigo -ne 0) "criterio 3: el respaldo $malo no pasa la verificación"
    }
    # La etiqueta cubre encabezado, sal y texto: alterar cada parte por separado debe fallar EN LA ETIQUETA, con su mensaje, no después al descifrar.
    foreach ($parte in @(@('encabezado', 3), @('sal', 10), @('texto', [int]($b.Length / 2)))) {
        $c = [byte[]]$b.Clone(); $c[$parte[1]] = [byte]($c[$parte[1]] -bxor 0x5a); $f = Join-Path $T ("alt-" + $parte[0] + '.respaldo'); [IO.File]::WriteAllBytes($f, $c)
        $v = Verificar $f $clave
        Afirmar ($v.Codigo -ne 0 -and $v.Salida -match 'etiqueta de autenticaci') "criterio 3: alterar el $($parte[0]) falla en la etiqueta de autenticación, con su mensaje"
    }
    # Vector fijo con entradas ficticias, calculado con otra implementación (PBKDF2, HMAC y AES de Python y OpenSSL con llave e IV explícitos): fija el
    # formato y la separación de llaves. La clave se deriva de un texto evidente; no hay ningún secreto literal.
    $vector = '53616c7465645f5f01020304050607087ff08acd6b99578dc1db1a7bcbeaad068d1ba3eac96491aa553acb64dad9cb8ed5518e15efd47286dcfa96b84faf16e5f9087a775f23671c47c610da0df0627a74bac1c20ca1be64e13d1cfcf10098f1'
    $claveVector = ((New-Object Security.Cryptography.SHA256Managed).ComputeHash([Text.Encoding]::UTF8.GetBytes('clave-ficticia-solo-para-el-vector-de-prueba')) | ForEach-Object { $_.ToString('x2') }) -join ''
    [IO.File]::WriteAllBytes((Join-Path $T 'vector.respaldo'), (Hex-ABytes $vector))
    Descifrar-Archivo (Join-Path $T 'vector.respaldo') (Join-Path $T 'vector.txt') $claveVector
    Afirmar (([IO.File]::ReadAllText((Join-Path $T 'vector.txt'))).Trim() -eq 'contenido ficticio del vector de prueba') 'criterio 2: el vector fijo calculado con otra implementación se descifra con el formato esperado'
    Afirmar ((Bytes-AHex (Llave-Etiqueta $claveVector)) -ne $claveVector) 'la llave de la etiqueta es distinta de la clave de recuperación'
    # Un disco que se llena a media escritura: se informa como fallido, no deja parciales y no borra respaldos viejos (nunca el último correcto).
    $letraPequena = [char[]]'RSTUVWXYZ' | Where-Object { -not (Test-Path "${_}:\") } | Select-Object -First 1
    [void](Diskpart "create vdisk file=`"$vhd`" maximum=8 type=fixed`nselect vdisk file=`"$vhd`"`nattach vdisk`ncreate partition primary`nformat fs=ntfs quick label=PEQ`nassign letter=$letraPequena")
    $peq = "${letraPequena}:\"
    Afirmar (Test-Path $peq) 'disco pequeño de prueba creado (VHD de 8 MB en otra unidad)'
    $montaje = Join-Path (Split-Path $Carpeta) 'PruebaMontaje'; New-Item -ItemType Directory $montaje -Force | Out-Null
    [void](Diskpart "select vdisk file=`"$vhd`"`nselect partition 1`nassign mount=`"$montaje`"")
    Afirmar ((-not (Mismo-Volumen $montaje $Carpeta)) -and (Mismo-Volumen $montaje $peq)) 'una carpeta donde está montado otro disco no cuenta como el volumen de la unidad que la contiene'
    foreach ($v in 100, 50) { [IO.File]::WriteAllText((Join-Path $peq (Nombre-Viejo $v 0)), 'x') }
    $libre = ([IO.DriveInfo]$peq).AvailableFreeSpace
    & fsutil.exe file createnew (Join-Path $peq 'relleno.bin') ($libre - 40000) | Out-Null
    Poner-Destino $peq
    $r = Respaldar
    Afirmar ($r.Codigo -ne 0) 'el respaldo en un disco lleno termina con error'
    Afirmar ((Get-Content $llamadas | Where-Object { $_ -like 'registrar-respaldo*' } | Select-Object -Last 1) -match '--resultado fallido') 'criterio 3: el respaldo incompleto se registra como fallido'
    Afirmar ((Respaldos $peq).Count -eq 2 -and -not (Get-ChildItem $peq -Filter '*.parcial')) 'criterio 3 y 5: no deja parciales y no borra el último correcto aunque sea más viejo que la conservación'

    Write-Host '== Conservación de 14 días, mínimo de 7, por servicio y sucursal (criterio 5)'
    # Los nombres se calculan una sola vez: la hora cambia entre una comprobación y la siguiente.
    $viejo = @{}
    foreach ($v in 40, 35, 30, 20, 15) { $viejo[$v] = Nombre-Viejo $v 0; [IO.File]::WriteAllText((Join-Path $DRet $viejo[$v]), 'x') }
    foreach ($v in 13, 5, 1) { $viejo[$v] = Nombre-Viejo $v 1; [IO.File]::WriteAllText((Join-Path $DRet $viejo[$v]), 'x') }
    # Ajenos que comparten destino y NO se tocan: otra sucursal con un código que empieza igual (S10), otro servicio de nombre que empieza igual y un archivo cualquiera.
    $ajenos = @()
    foreach ($v in 60, 50, 45) { $ajenos += (Nombre-Viejo $v 0 (Sucursal-ParaArchivo 'S10')); $ajenos += (Nombre-Viejo $v 0 (Sucursal-ParaArchivo 'S1') "$Servicio-norte") }
    foreach ($f in $ajenos) { [IO.File]::WriteAllText((Join-Path $DRet $f), 'x') }
    [IO.File]::WriteAllText((Join-Path $DRet 'otro-archivo-del-usuario.txt'), 'x')
    Poner-Destino $DRet
    $r = Respaldar
    Afirmar ($r.Codigo -eq 0 -and (Listar-Respaldos $DRet $Servicio (Sucursal-ParaArchivo 'S1')).Count -eq 7) 'la conservación deja exactamente los 7 más recientes de S1'
    Afirmar (-not ((40, 35) | Where-Object { Test-Path (Join-Path $DRet $viejo[$_]) })) 'criterio 5: se borran los de más de 14 días que no están entre los 7 más recientes'
    Afirmar (-not ((30, 20, 15, 13, 5, 1) | Where-Object { -not (Test-Path (Join-Path $DRet $viejo[$_])) })) 'criterio 5: se conservan los 7 más recientes aunque pasen de 14 días'
    Afirmar (-not (($ajenos + 'otro-archivo-del-usuario.txt') | Where-Object { -not (Test-Path (Join-Path $DRet $_)) })) 'S10, otro servicio de nombre parecido y los archivos ajenos no se tocan'
    # Salto del reloj hacia adelante: todos los respaldos parecen viejos; aun así quedan los 7 más recientes.
    foreach ($v in 29, 28, 27, 26, 25, 24, 23, 22, 21, 20) { [IO.File]::WriteAllText((Join-Path $DSalto (Nombre-Viejo $v 0)), 'x') }
    Poner-Destino $DSalto
    $r = Respaldar
    Afirmar ($r.Codigo -eq 0 -and (Respaldos $DSalto).Count -eq 7) 'criterio 5: aunque todos pasen de 14 días (salto del reloj), quedan siempre los 7 más recientes'
    Poner-Destino $D1

    Write-Host '== Actualizar con el respaldo en curso, guiones nuevos y restos en claro'
    New-Item -ItemType Directory (Join-Path $Carpeta 'datos\respaldo-restos-de-un-corte') | Out-Null
    Proteger-Ruta (Join-Path $Carpeta 'datos\respaldo-restos-de-un-corte') @() 'F'   # IT-728: así los crea el respaldo (los que no tienen esta ACL no se tocan)
    [IO.File]::WriteAllText((Join-Path $Carpeta 'datos\respaldo-restos-de-un-corte\clave.txt'), 'secreto-de-prueba')
    $r = Respaldar
    Afirmar ($r.Codigo -eq 0 -and -not (Test-Path (Join-Path $Carpeta 'datos\respaldo-restos-de-un-corte'))) 'al iniciar, el respaldo borra los temporales en claro que dejó un corte (con el candado tomado)'
    Write-Host '== Respaldo sin seguir uniones ni enlaces (IT-728: P-1, P-2, P-3, P-7)'
    Poner-Destino $DSalto
    $b1 = Nuevo-Blanco 'blanco-728-1' 'canario-uno'; $b2 = Nuevo-Blanco 'blanco-728-2' 'canario-dos'
    $textoUnico = 'CANARIO-728-' + [Guid]::NewGuid().ToString('N')
    $b3 = Nuevo-Blanco 'blanco-728-3' $textoUnico
    $foto1 = Foto-Blanco $b1; $foto2 = Foto-Blanco $b2; $foto3 = Foto-Blanco $b3
    $datosC = Join-Path $Carpeta 'datos'; $archC = Join-Path $Carpeta 'archivos'
    $p1 = Join-Path $datosC 'respaldo-trampa'
    $p2dir = Join-Path $datosC 'respaldo-x'; $p2 = Join-Path $p2dir 'sub\trampa'
    $p2ydir = Join-Path $datosC 'respaldo-y'; $p2y = Join-Path $p2ydir 'sub\trampa'
    $b2y = Nuevo-Blanco 'blanco-728-2y' 'canario-dos-y'; $foto2y = Foto-Blanco $b2y
    $p3dir = Join-Path $archC 'x'; $p3 = Join-Path $p3dir 'trampa'; $p3s = Join-Path $p3dir 'enlace.txt'
    $simb = $false
    try {
        Plantar-Union $p1 $b1
        New-Item -ItemType Directory -Force (Split-Path $p2) | Out-Null; Plantar-Union $p2 $b2
        # P-2: un resto legítimo (ACL protegida, como los crea el respaldo) con una unión hondo: se borra sin entrar en la unión.
        New-Item -ItemType Directory $p2ydir | Out-Null; Proteger-Ruta $p2ydir @() 'F'; New-Item -ItemType Directory (Split-Path $p2y) | Out-Null; Plantar-Union $p2y $b2y
        New-Item -ItemType Directory -Force $p3dir | Out-Null; Plantar-Union $p3 $b3
        $simb = Plantar-Simbolico $p3s (Join-Path $b3 'canario.txt') 'IT-728 P-3'
        $r = Respaldar; Write-Host $r.Salida
        Afirmar ($r.Codigo -eq 0) 'IT-728: con uniones plantadas en datos y archivos el respaldo termina bien (código 0)'
        Afirmar ((Foto-Blanco $b1) -ceq $foto1) 'IT-728 P-1: la unión datos\respaldo-trampa no hizo que el respaldo tocara su destino (contenido, lista y ACL intactos)'
        Afirmar ((-not (Test-Path -LiteralPath $p1)) -or (Es-Enlace $p1)) 'IT-728 P-1: datos\respaldo-trampa ya no está o sigue siendo unión'
        Afirmar ((Foto-Blanco $b2) -ceq $foto2) 'IT-728 P-2: la unión anidada datos\respaldo-x\sub\trampa no hizo que el respaldo tocara su destino'
        Afirmar (((Foto-Blanco $b2y) -ceq $foto2y) -and -not (Test-Path -LiteralPath $p2ydir)) 'IT-728 P-2: un resto de confianza (ACL protegida) con una unión hondo se borró sin tocar el destino de la unión'
        # P-9 (B1): un resto que NO es de confianza (hereda LocalService) no se toca: el servicio podría estar cambiándolo por una unión justo ahora.
        Afirmar ((Test-Path -LiteralPath $p2dir) -and (Es-Enlace $p2)) 'IT-728 P-9: un resto de datos sin la ACL del respaldo no se toca (la unión que contiene sigue ahí)'
        Afirmar ((Get-Content -LiteralPath (Join-Path $Carpeta 'registro\respaldo.log') -Raw) -match 'Se dej.{1,2} sin tocar respaldo-x') 'IT-728 P-9: el registro anota el resto que no se tocó'
        Afirmar ((Foto-Blanco $b3) -ceq $foto3) 'IT-728 P-3: el destino de la unión plantada en archivos no cambió'
        Afirmar ((Es-Enlace $p3) -and (Test-Path -LiteralPath (Join-Path $b3 'canario.txt'))) 'IT-728 P-3: la unión plantada en archivos sigue existiendo (el respaldo no la quitó)'
        if ($simb) { Afirmar (Es-Enlace $p3s) 'IT-728 P-3: el enlace simbólico de archivo plantado sigue existiendo' }
        $ultimo = (Respaldos $DSalto)[-1].FullName
        $abierto = Join-Path $T 'abierto-728'; New-Item -ItemType Directory $abierto | Out-Null; Proteger-Ruta $abierto @() 'F'
        Abrir-Respaldo $ultimo $clave $abierto
        $hallado = @(Get-ChildItem -LiteralPath $abierto -Recurse -File -Force | Select-String -SimpleMatch -Pattern $textoUnico, 'canario-uno', 'canario-dos' -List)
        Afirmar ($hallado.Count -eq 0) 'IT-728 P-3: el respaldo abierto no contiene el contenido de ninguna unión ni enlace plantado'
        # El registro lo escribe powershell.exe 5.1 (ANSI): en pwsh 7 un acento se lee distinto, por eso los patrones usan . en lugar de la vocal acentuada.
        $logResp = Get-Content -LiteralPath (Join-Path $Carpeta 'registro\respaldo.log') -Raw
        Afirmar ($logResp -match "omiti.{1,2} el enlace 'x\\trampa'") 'IT-728 P-3/A-3: el registro anota la omisión con la ruta relativa'
        if ($simb) { Afirmar ($logResp -match "omiti.{1,2} el enlace 'x\\enlace\.txt'") 'IT-728 P-3: el registro anota el enlace simbólico de archivo omitido' }
        Afirmar ($logResp -notmatch [regex]::Escape($textoUnico)) 'IT-728 P-3: el registro no trae el contenido omitido'
        Afirmar ((Test-Path -LiteralPath (Join-Path $abierto 'contenido\archivos\adjuntos\factura.bin')) -or @(Get-ChildItem -LiteralPath $abierto -Recurse -File -Filter 'factura.bin').Count -eq 1) 'IT-728: los archivos normales de archivos\ sí van en el respaldo'
        Afirmar (@(Get-ChildItem -LiteralPath $Carpeta -Directory -Force -Filter 'respaldo-tmp-*').Count -eq 0 -and @(Get-ChildItem -LiteralPath $datosC -Directory -Force -Filter 'respaldo-*' | Where-Object { $_.Name -ne 'respaldo-x' }).Count -eq 0) 'IT-728: no quedan carpetas temporales del respaldo ni en la raíz ni en datos (salvo respaldo-x, el resto sin ACL de confianza que plantó la prueba y que el respaldo no debe tocar)'
        # P-7: la temporal vive fuera de datos y nace ya sin LocalService ni herencia.
        $fuente = [IO.File]::ReadAllText((Join-Path $Carpeta 'respaldo.ps1'))
        Afirmar (($fuente -match 'Nueva-CarpetaProtegida \$temporal') -and ($fuente -match 'respaldo-tmp-') -and ($fuente -notmatch 'datos\\respaldo-')) 'IT-728 P-7: respaldo.ps1 crea la temporal en la raíz de la instalación con la ACL en la creación, no en datos'
        $t7 = Join-Path $T 'p7-nueva'; Nueva-CarpetaProtegida $t7
        $acl7 = Get-Acl -LiteralPath $t7
        $reglas7 = @($acl7.Access)
        Afirmar ($acl7.AreAccessRulesProtected -and $reglas7.Count -ge 1 -and @($reglas7 | Where-Object { $_.IsInherited }).Count -eq 0) 'IT-728 P-7: la carpeta nueva nace sin herencia'
        $sids7 = @($reglas7 | ForEach-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value })
        Afirmar (($acl7.Sddl -notmatch 'S-1-5-19') -and ($acl7.Sddl -notmatch ';;;LS\)') -and (@($sids7 | Where-Object { $_ -ne 'S-1-5-18' -and $_ -ne 'S-1-5-32-544' }).Count -eq 0)) 'IT-728 P-7: la carpeta nueva solo da acceso a SYSTEM y Administradores (ninguna entrada de LocalService)'
        New-Item -ItemType Directory (Join-Path $t7 'hijo') | Out-Null
        Afirmar (@((Get-Acl -LiteralPath (Join-Path $t7 'hijo')).Access | Where-Object { $_.IdentityReference.Value -match 'LOCAL SERVICE|S-1-5-19' }).Count -eq 0) 'IT-728 P-7: lo que se crea dentro tampoco da acceso a LocalService'
    } finally {
        foreach ($u in @($p1, $p2, $p2y, $p3, $p3s)) { Quitar-Plantado $u }
        foreach ($u in @($p2dir, $p2ydir, $p3dir)) { if ((Test-Path -LiteralPath $u) -and -not (Es-Enlace $u)) { Remove-Item -LiteralPath $u -Recurse -Force -ErrorAction SilentlyContinue } }
        Poner-Destino $D1
    }

    Write-Host '== Copiar y borrar sin seguir enlaces, sobre un destino con uniones (IT-728: P-4)'
    $b4 = Nuevo-Blanco 'blanco-728-4' 'canario-cuatro'; $foto4 = Foto-Blanco $b4
    $orig4 = Join-Path $T 'orig-728'; New-Item -ItemType Directory (Join-Path $orig4 'x') -Force | Out-Null; New-Item -ItemType Directory (Join-Path $orig4 'vacia') | Out-Null
    [IO.File]::WriteAllText((Join-Path $orig4 'x\nuevo.txt'), 'contenido-del-respaldo'); [IO.File]::WriteAllText((Join-Path $orig4 'raiz.txt'), 'raiz')
    $dest4 = Join-Path $T 'archivos-728'; New-Item -ItemType Directory $dest4 | Out-Null
    $q1 = Join-Path $dest4 'x'; $q2 = Join-Path $dest4 'raiz.txt'
    $simb4 = $false
    try {
        Plantar-Union $q1 $b4
        $simb4 = Plantar-Simbolico $q2 (Join-Path $b4 'canario.txt') 'IT-728 P-4'
        $om4 = Copiar-SinSeguirEnlaces $orig4 $dest4
        Afirmar ((Foto-Blanco $b4) -ceq $foto4) 'IT-728 P-4: copiar sobre un destino con una unión plantada no escribió en el destino de la unión'
        Afirmar ((-not (Es-Enlace $q1)) -and ([IO.File]::ReadAllText((Join-Path $dest4 'x\nuevo.txt')) -ceq 'contenido-del-respaldo')) 'IT-728 P-4: la unión plantada se quitó (sin seguirla) y en su lugar quedó la carpeta del respaldo'
        if ($simb4) { Afirmar ((-not (Es-Enlace $q2)) -and ([IO.File]::ReadAllText($q2) -ceq 'raiz') -and ([IO.File]::ReadAllText((Join-Path $b4 'canario.txt')) -ceq 'canario-cuatro')) 'IT-728 P-4: el enlace simbólico de archivo plantado en el destino se quitó y no se escribió a través de él' }
        Afirmar ((Test-Path -LiteralPath (Join-Path $dest4 'vacia') -PathType Container) -and $om4 -eq 0) 'IT-728: una carpeta vacía se copia y un árbol normal no omite nada'
        # Origen con enlaces: no se copian, se cuentan.
        $b5 = Nuevo-Blanco 'blanco-728-5' ('CANARIO-5-' + [Guid]::NewGuid().ToString('N'))
        Plantar-Union (Join-Path $orig4 'trampa') $b5
        $dest5 = Join-Path $T 'copia-728-5'
        $om5 = Copiar-SinSeguirEnlaces $orig4 $dest5
        Afirmar (($om5 -eq 1) -and -not (Test-Path -LiteralPath (Join-Path $dest5 'trampa')) -and (Test-Path -LiteralPath (Join-Path $dest5 'x\nuevo.txt'))) 'IT-728: una unión en el origen no se copia, se cuenta como omitida y lo demás sí se copia'
        # Archivo con dos nombres (enlace duro): no se copia.
        $duro = Join-Path $orig4 'duro-a.txt'; [IO.File]::WriteAllText($duro, 'duro')
        cmd /c mklink /h "$(Join-Path $orig4 'duro-b.txt')" "$duro" | Out-Null
        $dest6 = Join-Path $T 'copia-728-6'
        $om6 = Copiar-SinSeguirEnlaces $orig4 $dest6
        Afirmar (($om6 -eq 3) -and -not (Test-Path -LiteralPath (Join-Path $dest6 'duro-a.txt')) -and -not (Test-Path -LiteralPath (Join-Path $dest6 'duro-b.txt'))) 'IT-728: un archivo con más de un nombre no se copia (ni uno ni otro) y se cuenta'
        # P-9 (B1, determinista): una carpeta abierta por Borrar/Copiar no se puede renombrar mientras se procesa, y una unión no se abre (devuelve null).
        $viva = Join-Path $T 'viva-728'; New-Item -ItemType Directory $viva | Out-Null
        $unionViva = Join-Path $T 'union-viva-728'; Plantar-Union $unionViva $b4
        $hv = [PlataformaEnlaces]::AbrirCarpeta($viva)
        $renombrado = $true
        try { Rename-Item -LiteralPath $viva -NewName 'viva-728-otra' -ErrorAction Stop } catch { $renombrado = $false }
        $hv.Dispose()
        Afirmar ((-not $renombrado) -and (Test-Path -LiteralPath $viva)) 'IT-728 P-9: mientras la carpeta está abierta sin FILE_SHARE_DELETE no se puede renombrar (no se cambia por una unión)'
        Afirmar ($null -eq [PlataformaEnlaces]::AbrirCarpeta($unionViva)) 'IT-728 P-9: AbrirCarpeta no abre una unión (devuelve null, no sigue el destino)'
        Quitar-Plantado $unionViva; Remove-Item -LiteralPath $viva -Force
        # Archivo con dos nombres y solo lectura: borrar uno no cambia el atributo del otro.
        $ha = Join-Path $T 'dura-a-728.txt'; $hb = Join-Path $T 'dura-b-728.txt'; [IO.File]::WriteAllText($ha, 'x'); cmd /c mklink /h "$hb" "$ha" | Out-Null
        Set-ItemProperty -LiteralPath $ha -Name IsReadOnly -Value $true
        try { Borrar-SinSeguirEnlaces $ha } catch { }
        Afirmar ((Test-Path -LiteralPath $hb) -and (Get-Item -LiteralPath $hb).IsReadOnly) 'IT-728 M3: con dos nombres no se quita el atributo de solo lectura del archivo compartido'
        Set-ItemProperty -LiteralPath $hb -Name IsReadOnly -Value $false; Remove-Item -LiteralPath $hb -Force; Remove-Item -LiteralPath $ha -Force -ErrorAction SilentlyContinue
        # Borrar: la unión anidada se quita sin tocar su destino.
        $arbol = Join-Path $T 'arbol-728'; New-Item -ItemType Directory (Join-Path $arbol 'a\b') -Force | Out-Null
        [IO.File]::WriteAllText((Join-Path $arbol 'a\b\f.txt'), 'f'); Plantar-Union (Join-Path $arbol 'a\b\trampa') $b4
        Borrar-SinSeguirEnlaces $arbol
        Afirmar ((-not (Test-Path -LiteralPath $arbol)) -and ((Foto-Blanco $b4) -ceq $foto4)) 'IT-728 (M-2): Borrar-SinSeguirEnlaces quita un árbol con una unión anidada hondo sin tocar su destino'
        $solo = Join-Path $T 'solo-union-728'; Plantar-Union $solo $b4
        Borrar-SinSeguirEnlaces $solo
        Afirmar ((-not (Test-Path -LiteralPath $solo)) -and ((Foto-Blanco $b4) -ceq $foto4)) 'IT-728: borrar una ruta que es una unión la quita sin tocar su destino'
        # P-8: restablecer-limpia.ps1 (que necesita una base demo real y no corre aquí) usa la misma función que ya se probó arriba; no quedan copias recursivas ni borrados recursivos de datos o archivos.
        foreach ($g in @('respaldo.ps1', 'restablecer-limpia.ps1', 'restaurar.ps1')) {
            $txtG = [IO.File]::ReadAllText((Join-Path $V1 $g))
            Afirmar (($txtG -match 'Copiar-SinSeguirEnlaces') -and ($txtG -notmatch "Copy-Item[^\r\n]*'archivos'[^\r\n]*-Recurse")) "IT-728 P-8: $g copia archivos con Copiar-SinSeguirEnlaces y no con Copy-Item -Recurse"
        }
        Afirmar (([IO.File]::ReadAllText((Join-Path $V1 'desinstalar.ps1')) -match 'Borrar-SinSeguirEnlaces \$Carpeta') -and ([IO.File]::ReadAllText((Join-Path $V1 'respaldo.ps1')) -notmatch 'Remove-Item -Recurse -Force -ErrorAction SilentlyContinue')) 'IT-728: desinstalar.ps1 y la limpieza de respaldo.ps1 usan Borrar-SinSeguirEnlaces'
        Afirmar ((Select-String -LiteralPath (Join-Path $V1 'restaurar.ps1') -SimpleMatch 'Copiar-SinSeguirEnlaces (Join-Path $tmp ''archivos'')' -Quiet) -and -not (Select-String -LiteralPath (Join-Path $V1 'restaurar.ps1') -Pattern 'Copy-Item.*archivos' -Quiet)) 'IT-728 P-4: restaurar.ps1 copia archivos con Copiar-SinSeguirEnlaces'
    } finally {
        foreach ($u in @($q1, $q2, (Join-Path $orig4 'trampa'), (Join-Path $arbol 'a\b\trampa'), $solo)) { if ($u) { Quitar-Plantado $u } }
    }

    Add-Content -LiteralPath (Join-Path $Carpeta 'respaldo.ps1') -Value '# marca de prueba'
    $nombreCandado = "Global\plataforma-respaldo-$Servicio"
    $sujeta = Start-Process powershell.exe -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', "`$m = New-Object System.Threading.Mutex(`$false, '$nombreCandado'); [void]`$m.WaitOne(); Start-Sleep -Seconds 12; `$m.ReleaseMutex()"
    Start-Sleep -Seconds 4
    $t0 = Get-Date
    Instalar @{ RespaldoDestino = $D1; RespaldoHora = '03:15'; RespaldoDias = 14 }
    $espera = ((Get-Date) - $t0).TotalSeconds
    $sujeta.WaitForExit()
    Afirmar ($espera -ge 5) "actualizar espera a que termine el respaldo en curso (esperó $([int]$espera) s) en lugar de pisarlo"
    Afirmar (-not (Select-String -LiteralPath (Join-Path $Carpeta 'respaldo.ps1') -SimpleMatch 'marca de prueba' -Quiet)) 'los guiones del respaldo se reemplazaron por los del paquete'

    Write-Host '== Bases con datos previos (IT-027)'
    # En Windows la CI no tiene un MySQL existente aparte: el camino completo con -Mysql existente solo se prueba en Linux. Aquí se prueban, contra el MySQL propio
    # de la instalación, las mismas funciones que usan el instalador y la restauración.
    $mysqlExe = Join-Path $Carpeta 'mysql\bin\mysql.exe'; $cnfAdmin = Join-Path $T 'admin.cnf'
    [IO.File]::WriteAllText($cnfAdmin, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=root`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-administrador.clave.dpapi'))`n")
    function Admin([string]$Sql) { $r = Invoke-Nativo $mysqlExe @("--defaults-extra-file=$cnfAdmin", '-N', '-e', $Sql); if ($r.Codigo -ne 0) { throw "admin falló: $($r.Salida)" }; return $r.Salida }
    $gz = Join-Path $T 'vivo.sql.gz'; Afirmar (Volcar-Base (Cnf-App) (Join-Path $Carpeta 'mysql\bin\mysqldump.exe') $base $gz) 'volcado de prueba'
    [void](Admin 'DROP DATABASE IF EXISTS previa_vacia; DROP DATABASE IF EXISTS previa_rutina; DROP DATABASE IF EXISTS previa_evento; DROP DATABASE IF EXISTS previa_tablas; CREATE DATABASE previa_vacia; CREATE DATABASE previa_rutina; CREATE DATABASE previa_evento; CREATE DATABASE previa_tablas')
    [void](Admin 'CREATE PROCEDURE previa_rutina.rutina_previa() SELECT 1; CREATE EVENT previa_evento.evento_previo ON SCHEDULE EVERY 1 YEAR DO SELECT 1; CREATE TABLE previa_tablas.datos_previos (id INT PRIMARY KEY); INSERT INTO previa_tablas.datos_previos VALUES (1)')
    Afirmar ((Base-Vacia $cnfAdmin $mysqlExe 'previa_vacia') -eq 0) 'una base sin nada es vacía'
    foreach ($b2 in 'previa_rutina', 'previa_evento', 'previa_tablas', $base) { Afirmar ((Base-Vacia $cnfAdmin $mysqlExe $b2) -eq 1) "la base $b2 (con una rutina, un evento, tablas o datos) no es vacía" }
    Afirmar ((Base-Vacia $cnfAdmin $mysqlExe 'no_existe_nunca') -eq 0) 'una base que no existe no tiene nada'
    $antesRutina = Admin "SELECT ROUTINE_DEFINITION FROM information_schema.routines WHERE routine_schema='previa_rutina'"
    foreach ($b2 in 'previa_rutina', 'previa_evento', 'previa_tablas') {
        Afirmar ((Cargar-EnBaseVacia $cnfAdmin $mysqlExe $b2 $gz $T) -eq 1) "cargar el respaldo encima de $b2 se niega"
    }
    Afirmar (((Admin "SELECT ROUTINE_DEFINITION FROM information_schema.routines WHERE routine_schema='previa_rutina'") -eq $antesRutina) -and ((Admin 'SELECT COUNT(*) FROM previa_tablas.datos_previos') -eq '1') -and ((Admin "SELECT COUNT(*) FROM information_schema.events WHERE event_schema='previa_evento'") -eq '1')) 'las bases con rutina, evento o datos previos quedaron intactas tras la negativa'
    $script:baseCargada = $false
    Afirmar ((Cargar-EnBaseVacia $cnfAdmin $mysqlExe 'previa_vacia' $gz $T) -eq 0 -and $script:baseCargada -and [int](Admin "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='previa_vacia'") -gt 5) 'una base vacía recibe la carga y queda marcada como cargada'
    Afirmar ((Vaciar-Base $cnfAdmin $mysqlExe 'previa_vacia') -and (Base-Vacia $cnfAdmin $mysqlExe 'previa_vacia') -eq 0) 'vaciar la base cargada la deja sin nada (el camino que se usa si algo falla después de cargarla)'
    [void](Admin 'DROP DATABASE previa_vacia; DROP DATABASE previa_rutina; DROP DATABASE previa_evento; DROP DATABASE previa_tablas')

    Write-Host '== Restauración en un equipo limpio (criterio 1)'
    Copy-Item (Join-Path $T 'comando.real.ps1') $comando -Force
    [void](Diskpart "select vdisk file=`"$vhd`"`ndetach vdisk"); $letraPequena = $null
    Set-Location $T   # el instalador deja esta sesión dentro de la carpeta de instalación y Windows no borra una carpeta en uso
    # IT-728 P-6: uniones plantadas en datos y archivos no se siguen al desinstalar con -BorrarTodo.
    $b6 = Nuevo-Blanco 'blanco-728-6' 'canario-seis'; $foto6 = Foto-Blanco $b6
    $u1 = Join-Path $Carpeta 'datos\trampa'; $u2dir = Join-Path $Carpeta 'archivos\a'; $u2 = Join-Path $u2dir 'trampa'; $u3 = Join-Path $u2dir 'enlace.txt'
    $simb6 = $false
    try {
        Plantar-Union $u1 $b6
        New-Item -ItemType Directory -Force $u2dir | Out-Null; Plantar-Union $u2 $b6
        $simb6 = Plantar-Simbolico $u3 (Join-Path $b6 'canario.txt') 'IT-728 P-6'
        & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo | Out-Null
        Afirmar (-not (Test-Path -LiteralPath $Carpeta)) 'IT-728 P-6: -BorrarTodo con uniones plantadas en datos y archivos borra la carpeta de instalación'
        Afirmar ((Foto-Blanco $b6) -ceq $foto6) 'IT-728 P-6: el destino de las uniones y del enlace simbólico plantados quedó intacto (contenido, lista y ACL)'
    } finally {
        foreach ($u in @($u1, $u2, $u3)) { Quitar-Plantado $u }
    }
    Afirmar (-not (Test-Path $Carpeta) -and -not (Get-Service -Name $Servicio -ErrorAction SilentlyContinue) -and -not (Get-ScheduledTask -TaskName "$Servicio-respaldo" -ErrorAction SilentlyContinue)) 'equipo limpio: sin carpeta, sin servicios y sin tarea programada'
    $falloClave = $false; $env:PLATAFORMA_CLAVE_RECUPERACION = $otra
    try { & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta | Out-Null } catch { $falloClave = $true }
    Afirmar ($falloClave -and -not (Test-Path (Join-Path $Carpeta 'VERSION')) -and -not (Test-Path (Join-Path $Carpeta 'secretos'))) 'criterio 2: sin la clave correcta no se restaura y no queda nada'
    $env:PLATAFORMA_CLAVE_RECUPERACION = $clave; $falloAlt = $false
    try { & (Join-Path $V1 'restaurar.ps1') -Respaldo (Join-Path $T 'alterado.respaldo') -Carpeta $Carpeta | Out-Null } catch { $falloAlt = $true }
    Afirmar ($falloAlt -and -not (Test-Path (Join-Path $Carpeta 'VERSION'))) 'criterio 3: restaurar un respaldo alterado se niega'

    # Un paquete más viejo que el respaldo se niega antes de tocar nada.
    Copy-Item -Recurse $V1 (Join-Path $T 'paquete-viejo'); [IO.File]::WriteAllText((Join-Path $T 'paquete-viejo\VERSION'), "0.0.0`n")
    [IO.File]::WriteAllText((Join-Path $T 'paquete-viejo\HUELLA'), (Huella-Carpeta (Join-Path $T 'paquete-viejo')) + "`n")
    $env:PLATAFORMA_CLAVE_RECUPERACION = $clave; $msgVieja = ''
    try { & (Join-Path $T 'paquete-viejo\restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta | Out-Null } catch { $msgVieja = "$_" }
    Afirmar ($msgVieja -match 'm.s vieja' -and -not (Test-Path $Carpeta)) 'restaurar con un paquete más viejo que el respaldo se niega, antes de tocar nada'
    # Nunca toca una instalación previa.
    New-Item -ItemType Directory $Carpeta | Out-Null; [IO.File]::WriteAllText((Join-Path $Carpeta 'marca-previa.txt'), 'previa'); [IO.File]::WriteAllText((Join-Path $Carpeta 'VERSION'), "9.9.9`n")
    $rechazada = $false; try { & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta | Out-Null } catch { $rechazada = $true }
    Afirmar ($rechazada -and (Get-Content (Join-Path $Carpeta 'marca-previa.txt') -Raw) -eq 'previa' -and @(Get-ChildItem $Carpeta).Count -eq 2) 'una carpeta con contenido (instalación previa) se niega y queda intacta'
    Remove-Item -Recurse -Force $Carpeta
    # Una restauración que falla a la mitad (puerto ocupado) limpia lo que creó y se puede repetir.
    $oyente = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Any, $Puerto); $oyente.Start(); $msgMedias = ''
    try { & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta -RespaldoDestino $D1 @restaurarExtra | Out-Null } catch { $msgMedias = "$_" }
    $oyente.Stop()
    Afirmar ($msgMedias -match 'ocupado' -and -not (Test-Path $Carpeta) -and -not (Get-Service -Name $Servicio -ErrorAction SilentlyContinue)) 'una restauración que falla a la mitad limpia lo que creó; se repite en seguida'
    # Una falla DESPUÉS de cargar la base (una migración rota): la carpeta queda limpia y la restauración se repite con éxito.
    function Variante-Rota([string]$Destino, [string]$Version, [string]$Archivo, [string]$Sql) {
        Copy-Item -Recurse $V1 $Destino; [IO.File]::WriteAllText((Join-Path $Destino 'VERSION'), "$Version`n"); [IO.File]::WriteAllText((Join-Path $Destino "migraciones\core\$Archivo"), "$Sql`n")
        [IO.File]::WriteAllText((Join-Path $Destino 'HUELLA'), (Huella-Carpeta $Destino) + "`n")
    }
    $verRespaldo = (Get-Content (Join-Path $V1 'VERSION') -Raw).Trim()
    Variante-Rota (Join-Path $T 'paquete-roto') "$verRespaldo-c" '9003_prueba_falla.sql' 'ESTO NO ES SQL;'
    $env:PLATAFORMA_CLAVE_RECUPERACION = $clave; $msgRoto = ''
    try { & (Join-Path $T 'paquete-roto\restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta -RespaldoDestino $D1 @restaurarExtra | Out-Null } catch { $msgRoto = "$_" }
    Afirmar ($msgRoto -match 'migraci' -and -not (Test-Path $Carpeta) -and -not (Get-Service -Name $Servicio -ErrorAction SilentlyContinue)) 'una falla después de cargar la base limpia la carpeta y deja repetir'
    # Falla en la comprobación final: el mensaje dice qué quedó en la base y cómo seguir; seguirlo funciona.
    Variante-Rota (Join-Path $T 'paquete-sin-sucursal') "$verRespaldo-d" '9004_vacia_sucursales.sql' 'SET FOREIGN_KEY_CHECKS=0; DELETE FROM core_sucursal;'
    $msgFinal = ''
    try { & (Join-Path $T 'paquete-sin-sucursal\restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta -RespaldoDestino $D1 @restaurarExtra | Out-Null } catch { $msgFinal = "$_" }
    Afirmar ($msgFinal -match 'no tiene sucursales' -and $msgFinal -match 'Nada se borró por su cuenta' -and $msgFinal -match 'desinstalar\.ps1') 'si falla la comprobación final el mensaje dice qué quedó en la base y cómo seguir'
    Set-Location $T
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo | Out-Null
    Afirmar (-not (Test-Path $Carpeta)) 'se siguen los pasos del mensaje (desinstalar) y queda el equipo limpio para repetir'
    $env:PLATAFORMA_CLAVE_RECUPERACION = (Clave-ParaMostrar $clave)
    try { $salidaRestaurar = & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta -RespaldoDestino $D1 @restaurarExtra *>&1 | ForEach-Object { Write-Host "$_"; "$_" } | Out-String }
    finally { Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue }
    $esperada = $false; for ($i = 0; $i -lt 60 -and -not $esperada; $i++) { $esperada = Salud; if (-not $esperada) { Start-Sleep -Seconds 1 } }
    Afirmar $esperada 'tras restaurar el servicio responde por HTTPS'
    # IT-618 (SPEC-SYN-002 §8.9): nueva-epoca corre antes de arrancar el servicio; esta sucursal no tiene enlace con el central, así que no cambia nada.
    Afirmar ($salidaRestaurar -match 'antes de arrancar el servicio' -and $salidaRestaurar -match 'Sin enlace con el central') 'IT-618: la restauración sube la época de sincronización antes de arrancar el servicio (sin enlace: no cambia nada)'
    Afirmar ((Leer-Protegido (Join-Path $Carpeta 'secretos\datos-protegidos.clave.dpapi')) -ceq $maestraAntes) 'la llave maestra vuelve del respaldo cifrado y es la misma'
    $viejaCa = Certificado-DePem (Join-Path $T 'ca-original.crt')
    Afirmar ((Huella-Formato (Certificado-DePem $ca)) -eq $huellaCaAntes -and (Huella-Formato $viejaCa) -eq $huellaCaAntes) 'la autoridad local es la misma (las PCs siguen confiando)'
    Afirmar ((Volcado-Tablas @('core_usuario', 'core_asignacion_rol', 'core_sucursal', 'core_empresa', 'core_organizacion', 'core_prueba_respaldo')) -eq $antesDatos) 'criterio 1: los mismos datos (usuarios, sucursal, empresa y la tabla de prueba son idénticos, fila por fila)'
    Afirmar ((Get-FileHash (Join-Path $Carpeta 'archivos\adjuntos\factura.bin') -Algorithm SHA256).Hash -eq $sumaAdjunto) 'criterio 1: los archivos adjuntos volvieron idénticos'
    Afirmar ((Consulta "SELECT COUNT(*) FROM core_usuario WHERE nombre_acceso='admin' AND debe_cambiar_contrasena=1") -eq '1') 'criterio 1: el inicio de sesión: el administrador vuelve con el mismo resumen de contraseña (la tabla de usuarios es idéntica)'
    $verificacion = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('verificar-datos')
    if ($verificacion.Codigo -ne 0) { Falla "PI-PLA-06, tras restaurar: la verificación de datos no pasó: $(($verificacion.Salida -split "`r?`n" | Select-Object -Last 8) -join "`n")" }
    Afirmar ($verificacion.Salida -cmatch 'Resultado: PASA') 'PI-PLA-06, tras restaurar: saldos, folios y referencias huérfanas verificados (verificar-datos)'
    Afirmar ($salidaRestaurar -notmatch 'Contraseña temporal|Código de activación' -and (Consulta 'SELECT COUNT(*) FROM core_sucursal') -eq '1') 'la restauración no crea otra configuración inicial, ni otro administrador, ni otro código'
    $tarea = Get-ScheduledTask -TaskName "$Servicio-respaldo" -ErrorAction SilentlyContinue
    Afirmar ($null -ne $tarea -and (Respaldos $D1).Count -ge 3) 'el equipo restaurado vuelve a programar su respaldo y lo hace'
    Afirmar ((Verificar (Respaldos $D1)[-1].FullName $clave).Codigo -eq 0) 'los respaldos del equipo restaurado se abren con la misma clave de recuperación'

    Write-Host '== Ninguna contraseña en la lista de procesos (criterio 6)'
    Start-Sleep -Seconds 2; Stop-Job $observador; Remove-Job $observador -Force; $observador = $null
    $lineas = @(Leer-Muestras)
    Afirmar ($lineas.Count -gt 200) "el observador vio procesos ($($lineas.Count) líneas)"
    $secretos = @()
    foreach ($s in (Get-ChildItem (Join-Path $Carpeta 'secretos') -Filter '*.dpapi')) { if ($s.Name -ne 'respaldo.clave.dpapi') { $secretos += (Leer-Protegido $s.FullName) } }
    $secretos += $clave, (Clave-ParaMostrar $clave)
    $visto = $secretos | Where-Object { $v = $_; $lineas | Where-Object { $_ -and $_.Contains($v) } | Select-Object -First 1 }
    Afirmar (-not $visto) "criterio 6: en $($lineas.Count) líneas observadas (instalación, respaldos, restauración) no aparece ninguna contraseña ni la clave de recuperación"

    Write-Host '== Restaurar una sucursal con código largo (IT-155, A4; DEC-143; IT-168)'
    # Una instalación anterior a la regla de 7 letras o números conserva su código. Se simula: se cambia en la base y se vuelve a correr el instalador
    # con la misma versión, que lo guarda en sus parámetros y en el respaldo.
    $largo = 'SUCURSAL-ANTERIOR-01'
    [void](Consulta "UPDATE core_sucursal SET codigo='$largo' WHERE codigo='S1'")
    Instalar @{ SucursalCodigo = $largo; RespaldoDestino = $D1; RespaldoHora = '03:15'; RespaldoDias = 14 }
    $deLargo = @(Listar-Respaldos $D1 $Servicio (Sucursal-ParaArchivo $largo))
    Afirmar ($deLargo.Count -ge 1) 'la instalación con código largo respalda con ese código en el nombre'
    $paraLargo = Join-Path $T 'para-restaurar-largo.respaldo'; Copy-Item -LiteralPath $deLargo[-1].FullName -Destination $paraLargo
    Set-Location $T
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo | Out-Null
    Afirmar (-not (Test-Path $Carpeta)) 'equipo limpio antes de restaurar la sucursal de código largo'
    $env:PLATAFORMA_CLAVE_RECUPERACION = $clave
    try { & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraLargo -Carpeta $Carpeta -RespaldoDestino $D1 @restaurarExtra }
    finally { Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue }
    Afirmar ("$(Consulta 'SELECT codigo FROM core_sucursal')".Trim() -ceq $largo) 'la restauración acepta el código largo y la base lo conserva completo'
    $parametros = [IO.File]::ReadAllLines((Join-Path $Carpeta 'configuracion\parametros-instalacion.env'))
    Afirmar ($parametros -ccontains "SUC_CODIGO=$largo") 'los parámetros de la instalación restaurada llevan el código completo, sin truncar'
    Afirmar ([IO.File]::ReadAllLines((Join-Path $Carpeta 'configuracion\respaldo.conf')) -ccontains "Sucursal=$largo") 'el respaldo programado restaurado lleva el código completo'
    Afirmar (@(Listar-Respaldos $D1 $Servicio (Sucursal-ParaArchivo $largo)).Count -gt $deLargo.Count) 'el equipo restaurado respalda con el mismo código completo'
    $esperada = $false; for ($i = 0; $i -lt 60 -and -not $esperada; $i++) { $esperada = Salud; if (-not $esperada) { Start-Sleep -Seconds 1 } }
    Afirmar $esperada 'tras restaurar la sucursal de código largo el servicio responde'

    Write-Host 'RESULTADO: todo pasa'
} finally {
    $ErrorActionPreference = 'Continue'
    if ($observador) { Stop-Job $observador -ErrorAction SilentlyContinue; Remove-Job $observador -Force -ErrorAction SilentlyContinue }
    Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue
    Set-Location $env:SystemDrive\
    if (Test-Path $vhd) { [void](Diskpart "select vdisk file=`"$vhd`"`ndetach vdisk") }
    try { & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo *> $null } catch { Write-Host "Limpieza: $_" }
    Remove-Item (Join-Path (Split-Path $Carpeta) 'PruebaMontaje') -Force -ErrorAction SilentlyContinue
    foreach ($d in @($D1, $DRet, $DNo, $DSalto)) { Remove-Item -Recurse -Force $d -ErrorAction SilentlyContinue }
    Remove-Item -Recurse -Force $T -ErrorAction SilentlyContinue
}
