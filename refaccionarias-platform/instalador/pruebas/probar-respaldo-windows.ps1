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

$D1 = Join-Path $RaizDestinos 'disco-respaldos'; $DRet = Join-Path $RaizDestinos 'disco-retencion'; $DNo = Join-Path $RaizDestinos 'disco-que-desaparece'
foreach ($d in @($D1, $DRet, $DNo)) { if (Test-Path $d) { Remove-Item -Recurse -Force $d }; New-Item -ItemType Directory $d | Out-Null }
$vhd = Join-Path $T 'pequeno.vhd'; $letraPequena = $null

$args1 = @{
    SucursalNombre = 'Sucursal de respaldo'; SucursalCodigo = 'S1'; Direccion = 'localhost'; Puerto = $Puerto; Carpeta = $Carpeta; NombreServicio = $Servicio
    BaseDatos = $base; Organizacion = 'Organizacion de prueba'; RazonSocial = 'Empresa de prueba SA'; IdentificadorFiscal = 'XAXX010101000'; Moneda = 'MXN'
    AdminNombreAcceso = 'admin'; AdminNombre = 'Administrador de prueba'; ZonaHoraria = 'America/Mexico_City'; PreciosConImpuesto = 'si'
    PrimeraPcNombre = 'Caja de prueba'; PrimeraPcTipo = 'caja'; Mysql = 'instalar'; MysqlPuerto = $MysqlPuerto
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
    [IO.File]::WriteAllText($cnf, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=plataforma_app`npassword=$(Leer-Protegido (Join-Path $Carpeta 'secretos\mysql-aplicacion.clave.dpapi'))`n")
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
function Nombre-Viejo([int]$Dias, [int]$Horas) { return ('plataforma-{0}-{1}.respaldo' -f $Servicio, [DateTime]::UtcNow.AddDays(-$Dias).AddHours(-$Horas).ToString('yyyyMMdd-HHmmss')) }
function Diskpart([string]$Guion) { $f = Join-Path $T 'dp.txt'; Set-Content -LiteralPath $f -Value $Guion -Encoding ASCII; $r = Invoke-Nativo 'diskpart.exe' @('/s', $f); return $r }

$muestras = Join-Path $T 'procesos.txt'; $observador = $null
try {
    Write-Host '== Observador de procesos'
    $observador = Start-Job -ArgumentList $muestras -ScriptBlock {
        param($f)
        while ($true) { Get-CimInstance Win32_Process | ForEach-Object { $_.CommandLine } | Add-Content -LiteralPath $f; Start-Sleep -Milliseconds 30 }
    }
    Start-Process cmd.exe -ArgumentList '/c ping -n 4 127.0.0.1 > nul & rem control-observador-de-procesos' -WindowStyle Hidden
    Start-Sleep -Seconds 3
    Afirmar ((Test-Path $muestras) -and (Select-String -LiteralPath $muestras -SimpleMatch 'control-observador-de-procesos' -Quiet)) 'el observador de procesos ve los argumentos de un proceso corto (control positivo)'

    Write-Host '== Validaciones del destino (criterio 4)'
    $msg = ''; try { Instalar @{ RespaldoDestino = (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') } } catch { $msg = "$_" }
    Afirmar ($msg -match 'no existe') 'un destino que no existe se rechaza'
    New-Item -ItemType Directory (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') | Out-Null
    $msg = ''; try { Instalar @{ RespaldoDestino = (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') } } catch { $msg = "$_" }
    Remove-Item (Join-Path (Split-Path $Carpeta) 'disco-mismo-volumen') -Force
    Afirmar ($msg -match 'mismo volumen') 'el destino en el mismo volumen que los datos se rechaza'
    Afirmar (-not (Test-Path (Join-Path $Carpeta 'VERSION'))) 'el rechazo no deja una instalación'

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

    Write-Host '== Cifrado y clave (criterio 2)'
    $primero = (Respaldos $D1)[0].FullName
    $claveEnTexto = (Get-ChildItem $D1, (Join-Path $Carpeta 'registro') -Recurse -File | Select-String -SimpleMatch -Pattern $clave, (Clave-ParaMostrar $clave) -List -ErrorAction SilentlyContinue)
    Afirmar (-not $claveEnTexto) 'la clave de recuperación no queda en el destino ni en los registros'
    $contenido = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($primero))
    Afirmar ($contenido -notmatch 'CREATE TABLE|plataforma_app|PRIVATE KEY|core_sucursal') 'el respaldo no contiene texto legible'
    $otra = Clave-Nueva
    Afirmar ((Verificar $primero $otra).Codigo -ne 0) 'criterio 2: con otra clave el respaldo no se abre'
    Afirmar ((Verificar $primero $clave).Codigo -eq 0) 'criterio 2: con su clave el respaldo se verifica'

    Write-Host '== Respaldo manual y contrato registrar-respaldo'
    $antesDatos = Volcado-Tablas @('core_usuario', 'core_asignacion_rol', 'core_sucursal', 'core_empresa', 'core_organizacion', 'core_prueba_respaldo')
    $r = Respaldar; Write-Host $r.Salida
    Afirmar ($r.Codigo -eq 0 -and (Respaldos $D1).Count -eq 2) 'el respaldo manual quedó en el destino'
    $paraRestaurar = Join-Path $T 'para-restaurar.respaldo'; Copy-Item (Respaldos $D1)[-1].FullName $paraRestaurar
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
    # Un disco que se llena a media escritura: se informa como fallido, no deja parciales y no borra respaldos viejos (nunca el último correcto).
    $letraPequena = [char[]]'RSTUVWXYZ' | Where-Object { -not (Test-Path "${_}:\") } | Select-Object -First 1
    [void](Diskpart "create vdisk file=`"$vhd`" maximum=8 type=fixed`nselect vdisk file=`"$vhd`"`nattach vdisk`ncreate partition primary`nformat fs=ntfs quick label=PEQ`nassign letter=$letraPequena")
    $peq = "${letraPequena}:\"
    Afirmar (Test-Path $peq) 'disco pequeño de prueba creado (VHD de 8 MB en otra unidad)'
    foreach ($v in 100, 50) { [IO.File]::WriteAllText((Join-Path $peq (Nombre-Viejo $v 0)), 'x') }
    $libre = ([IO.DriveInfo]$peq).AvailableFreeSpace
    & fsutil.exe file createnew (Join-Path $peq 'relleno.bin') ($libre - 40000) | Out-Null
    Poner-Destino $peq
    $r = Respaldar
    Afirmar ($r.Codigo -ne 0) 'el respaldo en un disco lleno termina con error'
    Afirmar ((Get-Content $llamadas | Where-Object { $_ -like 'registrar-respaldo*' } | Select-Object -Last 1) -match '--resultado fallido') 'criterio 3: el respaldo incompleto se registra como fallido'
    Afirmar ((Respaldos $peq).Count -eq 2 -and -not (Get-ChildItem $peq -Filter '*.parcial')) 'criterio 3 y 5: no deja parciales y no borra el último correcto aunque sea más viejo que la conservación'

    Write-Host '== Conservación de 14 días (criterio 5)'
    # Los nombres se calculan una sola vez: la hora cambia entre una comprobación y la siguiente.
    $viejo = @{}
    foreach ($v in 40, 20, 15) { $viejo[$v] = Nombre-Viejo $v 0; [IO.File]::WriteAllText((Join-Path $DRet $viejo[$v]), 'x') }
    foreach ($v in 13, 5, 1) { $viejo[$v] = Nombre-Viejo $v 1; [IO.File]::WriteAllText((Join-Path $DRet $viejo[$v]), 'x') }
    [IO.File]::WriteAllText((Join-Path $DRet 'otro-archivo-del-usuario.txt'), 'x')
    Poner-Destino $DRet
    $r = Respaldar
    Afirmar ($r.Codigo -eq 0 -and (Respaldos $DRet).Count -eq 4) 'la conservación deja 3 recientes y el nuevo'
    Afirmar (-not ((40, 20, 15) | Where-Object { Test-Path (Join-Path $DRet $viejo[$_]) })) 'criterio 5: se borran los de más de 14 días'
    Afirmar (-not ((13, 5, 1) | Where-Object { -not (Test-Path (Join-Path $DRet $viejo[$_])) })) 'criterio 5: se conservan los de menos de 14 días'
    Afirmar (Test-Path (Join-Path $DRet 'otro-archivo-del-usuario.txt')) 'un archivo que no es respaldo no se toca'
    Poner-Destino $D1

    Write-Host '== Restauración en un equipo limpio (criterio 1)'
    Copy-Item (Join-Path $T 'comando.real.ps1') $comando -Force
    [void](Diskpart "select vdisk file=`"$vhd`"`ndetach vdisk"); $letraPequena = $null
    Set-Location $T   # el instalador deja esta sesión dentro de la carpeta de instalación y Windows no borra una carpeta en uso
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo | Out-Null
    Afirmar (-not (Test-Path $Carpeta) -and -not (Get-Service -Name $Servicio -ErrorAction SilentlyContinue) -and -not (Get-ScheduledTask -TaskName "$Servicio-respaldo" -ErrorAction SilentlyContinue)) 'equipo limpio: sin carpeta, sin servicios y sin tarea programada'
    $falloClave = $false; $env:PLATAFORMA_CLAVE_RECUPERACION = $otra
    try { & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta | Out-Null } catch { $falloClave = $true }
    Afirmar ($falloClave -and -not (Test-Path (Join-Path $Carpeta 'VERSION')) -and -not (Test-Path (Join-Path $Carpeta 'secretos'))) 'criterio 2: sin la clave correcta no se restaura y no queda nada'
    $env:PLATAFORMA_CLAVE_RECUPERACION = $clave; $falloAlt = $false
    try { & (Join-Path $V1 'restaurar.ps1') -Respaldo (Join-Path $T 'alterado.respaldo') -Carpeta $Carpeta | Out-Null } catch { $falloAlt = $true }
    Afirmar ($falloAlt -and -not (Test-Path (Join-Path $Carpeta 'VERSION'))) 'criterio 3: restaurar un respaldo alterado se niega'

    $env:PLATAFORMA_CLAVE_RECUPERACION = (Clave-ParaMostrar $clave)
    try { $salidaRestaurar = & (Join-Path $V1 'restaurar.ps1') -Respaldo $paraRestaurar -Carpeta $Carpeta -RespaldoDestino $D1 @restaurarExtra *>&1 | ForEach-Object { Write-Host "$_"; "$_" } | Out-String }
    finally { Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue }
    $esperada = $false; for ($i = 0; $i -lt 60 -and -not $esperada; $i++) { $esperada = Salud; if (-not $esperada) { Start-Sleep -Seconds 1 } }
    Afirmar $esperada 'tras restaurar el servicio responde por HTTPS'
    $viejaCa = Certificado-DePem (Join-Path $T 'ca-original.crt')
    Afirmar ((Huella-Formato (Certificado-DePem $ca)) -eq $huellaCaAntes -and (Huella-Formato $viejaCa) -eq $huellaCaAntes) 'la autoridad local es la misma (las PCs siguen confiando)'
    Afirmar ((Volcado-Tablas @('core_usuario', 'core_asignacion_rol', 'core_sucursal', 'core_empresa', 'core_organizacion', 'core_prueba_respaldo')) -eq $antesDatos) 'criterio 1: los mismos datos (usuarios, sucursal, empresa y la tabla de prueba son idénticos, fila por fila)'
    Afirmar ((Get-FileHash (Join-Path $Carpeta 'archivos\adjuntos\factura.bin') -Algorithm SHA256).Hash -eq $sumaAdjunto) 'criterio 1: los archivos adjuntos volvieron idénticos'
    Afirmar ((Consulta "SELECT COUNT(*) FROM core_usuario WHERE nombre_acceso='admin' AND debe_cambiar_contrasena=1") -eq '1') 'criterio 1: el inicio de sesión: el administrador vuelve con el mismo resumen de contraseña (la tabla de usuarios es idéntica)'
    Afirmar ($salidaRestaurar -notmatch 'Contraseña temporal|Código de activación' -and (Consulta 'SELECT COUNT(*) FROM core_sucursal') -eq '1') 'la restauración no crea otra configuración inicial, ni otro administrador, ni otro código'
    $tarea = Get-ScheduledTask -TaskName "$Servicio-respaldo" -ErrorAction SilentlyContinue
    Afirmar ($null -ne $tarea -and (Respaldos $D1).Count -ge 3) 'el equipo restaurado vuelve a programar su respaldo y lo hace'
    Afirmar ((Verificar (Respaldos $D1)[-1].FullName $clave).Codigo -eq 0) 'los respaldos del equipo restaurado se abren con la misma clave de recuperación'

    Write-Host '== Ninguna contraseña en la lista de procesos (criterio 6)'
    Start-Sleep -Seconds 2; Stop-Job $observador; Remove-Job $observador -Force; $observador = $null
    $lineas = @(Get-Content $muestras)
    Afirmar ($lineas.Count -gt 200) "el observador vio procesos ($($lineas.Count) líneas)"
    $secretos = @()
    foreach ($s in (Get-ChildItem (Join-Path $Carpeta 'secretos') -Filter '*.dpapi')) { if ($s.Name -ne 'respaldo.clave.dpapi') { $secretos += (Leer-Protegido $s.FullName) } }
    $secretos += $clave, (Clave-ParaMostrar $clave)
    $visto = $secretos | Where-Object { $v = $_; $lineas | Where-Object { $_ -and $_.Contains($v) } | Select-Object -First 1 }
    Afirmar (-not $visto) "criterio 6: en $($lineas.Count) líneas observadas (instalación, respaldos, restauración) no aparece ninguna contraseña ni la clave de recuperación"
    Write-Host 'RESULTADO: todo pasa'
} finally {
    $ErrorActionPreference = 'Continue'
    if ($observador) { Stop-Job $observador -ErrorAction SilentlyContinue; Remove-Job $observador -Force -ErrorAction SilentlyContinue }
    Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue
    Set-Location $env:SystemDrive\
    if (Test-Path $vhd) { [void](Diskpart "select vdisk file=`"$vhd`"`ndetach vdisk") }
    try { & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo *> $null } catch { Write-Host "Limpieza: $_" }
    foreach ($d in @($D1, $DRet, $DNo)) { Remove-Item -Recurse -Force $d -ErrorAction SilentlyContinue }
    Remove-Item -Recurse -Force $T -ErrorAction SilentlyContinue
}
