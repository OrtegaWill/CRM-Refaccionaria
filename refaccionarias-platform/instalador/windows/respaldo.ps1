<#
.SYNOPSIS
Respaldo programado del servidor de sucursal en Windows (SPEC-INS-001 §2.1, DEC-121). Lo corre el Programador de tareas cada día
(cuenta SYSTEM); también a mano, como administrador:
  powershell -File <carpeta>\respaldo.ps1                         hace un respaldo ahora
  powershell -File <carpeta>\respaldo.ps1 -Verificar ARCHIVO      comprueba un respaldo (clave en PLATAFORMA_CLAVE_RECUPERACION o -ClaveArchivo)

.DESCRIPTION
Contenido: base de datos, archivos adjuntos (carpeta archivos\), configuración y secretos (descifrados de DPAPI dentro del respaldo, que
va cifrado y autenticado con la clave de recuperación: ver lib\cifrado.ps1). El respaldo solo cuenta como correcto si, ya escrito en el
destino, se descifra y está completo. El resultado se informa al servidor con "registrar-respaldo", que alimenta el semáforo.
Equivale a respaldo.sh de Linux. Compatible con Windows PowerShell 5.1.
#>
[CmdletBinding()]
param(
    [string]$Verificar = '',
    [string]$ClaveArchivo = ''
)
$ErrorActionPreference = 'Stop'
$Carpeta = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $Carpeta 'lib\comun.ps1')
. (Join-Path $Carpeta 'lib\cifrado.ps1')
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { Write-Host 'ERROR: se necesitan permisos de administrador.'; exit 1 }

# ---------------------------------------------------------------- comprobar un respaldo, sin tocar nada más
if ($Verificar) {
    $clave = $env:PLATAFORMA_CLAVE_RECUPERACION
    if ($ClaveArchivo) { $clave = (Get-Content -LiteralPath $ClaveArchivo -Raw) }
    $clave = Clave-Normalizar $clave
    if (-not (Test-Path -LiteralPath $Verificar)) { Write-Host "No existe $Verificar"; exit 1 }
    $v = Join-Path ([IO.Path]::GetTempPath()) ('verificar-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $v | Out-Null; Proteger-Ruta $v @() 'F'
    try { Abrir-Respaldo $Verificar $clave $v }
    catch { Write-Host "RESPALDO NO VÁLIDO: $Verificar ($($_.Exception.Message))"; exit 1 }
    finally { Remove-Item -LiteralPath $v -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Host "Respaldo válido: se descifra y está completo ($Verificar)."
    exit 0
}

# ---------------------------------------------------------------- configuración
$conf = @{}
foreach ($l in [IO.File]::ReadAllLines((Join-Path $Carpeta 'configuracion\respaldo.conf'))) { $i = $l.IndexOf('='); if ($i -gt 0) { $conf[$l.Substring(0, $i)] = $l.Substring($i + 1) } }
$servicio = $conf['Servicio']; $sucursal = Sucursal-ParaArchivo $conf['Sucursal']; $base = $conf['Base']; $destino = $conf['Destino']; $dias = [int]$conf['Dias']
$sec = Join-Path $Carpeta 'secretos'
$script:ArchivoRegistro = Join-Path $Carpeta 'registro\respaldo.log'
$utc = { [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ') }
$inicio = & $utc

# Un solo respaldo a la vez; el instalador toma este mismo candado para actualizar. Espera acotada (30 min): no se salta el respaldo del día.
$mutex = New-Object System.Threading.Mutex($false, "Global\plataforma-respaldo-$servicio")
$tomado = $false
try { $tomado = $mutex.WaitOne([TimeSpan]::FromMinutes(30)) } catch [System.Threading.AbandonedMutexException] { $tomado = $true }   # quien lo tenía murió: ahora es nuestro
if (-not $tomado) { Write-Host 'ERROR: otro respaldo o una actualización lleva más de 30 minutos en curso.'; exit 1 }
# Con el candado tomado nadie más trabaja: lo que quede en claro de un corte de luz o de un fallo se borra (copias de los secretos y de la base).
# IT-728: sin Remove-Item -Recurse (entra en las uniones que LocalService puede plantar en "datos"). Los de "datos" son de versiones anteriores; los actuales viven en la raíz (respaldo-tmp-*).
foreach ($carpetaResto in @((Join-Path $Carpeta 'datos'), $Carpeta)) {
    $patronResto = 'respaldo-*'; if ($carpetaResto -eq $Carpeta) { $patronResto = 'respaldo-tmp-*' }
    foreach ($resto in @(Get-ChildItem -LiteralPath $carpetaResto -Directory -Force -Filter $patronResto -ErrorAction SilentlyContinue)) {
        # En "datos" el servicio sí escribe: solo se borra lo que creó este guion (ACL protegida, sin LocalService). Una unión se quita sin entrar; lo demás no se toca.
        $esDatos = ($carpetaResto -ne $Carpeta)
        try {
            if (Es-PuntoDeReanalisis $resto.FullName) { Quitar-Enlace $resto.FullName }
            elseif ($esDatos -and -not (Resto-EsDeConfianza $resto.FullName)) { Escribir-Registro "Se dejó sin tocar $($resto.Name) en datos: no es de confianza (su lista de acceso no es la de un resto de este respaldo); revíselo a mano." }
            else { Borrar-SinSeguirEnlaces $resto.FullName }
        } catch { Escribir-Registro "No se pudo borrar un resto de respaldo anterior ($($resto.Name)): $($_.Exception.Message)" }
    }
}

$pendiente = Join-Path $Carpeta 'registro\respaldo-pendiente.txt'
# Informa al servidor. Si no se puede (servidor sin esa orden, base caída), queda pendiente y se reintenta en el siguiente respaldo.
function Informar([string]$Resultado, [string]$Ini, [string]$Fin, [string]$Detalle) {
    $r = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('registrar-respaldo', '--resultado', $Resultado, '--inicio', $Ini, '--fin', $Fin, '--detalle', $Detalle)
    if ($r.Codigo -ne 0) {
        Escribir-Registro "No se pudo informar el resultado al servidor (código $($r.Codigo)); queda pendiente."
        [IO.File]::WriteAllText($pendiente, ("{0}`t{1}`t{2}`t{3}`n" -f $Resultado, $Ini, $Fin, $Detalle))
        return $false
    }
    if (Test-Path $pendiente) { Remove-Item $pendiente -Force }
    return $true
}
if (Test-Path $pendiente) {
    $p = ([IO.File]::ReadAllText($pendiente).TrimEnd("`n")) -split "`t"
    if ($p.Count -ge 4) { [void](Informar $p[0] $p[1] $p[2] $p[3]) }
}

$temporal = $null; $parcial = $null
function Limpiar {
    if ($parcial -and (Test-Path -LiteralPath $parcial)) { Remove-Item -LiteralPath $parcial -Force -ErrorAction SilentlyContinue }
    if ($temporal -and (Existe-Ruta $temporal)) { try { Borrar-SinSeguirEnlaces $temporal } catch { } }
    $mutex.ReleaseMutex()
}
# Lo registra, lo informa al servidor, limpia y termina con error sin borrar nada.
function Fallar-Respaldo([string]$Motivo) {
    $Motivo = ($Motivo -replace '\s+', ' ').Trim()   # una sola línea: lo lee el semáforo y el registro
    Write-Host "RESPALDO FALLIDO: $Motivo"
    Escribir-Registro "FALLIDO: $Motivo"
    [void](Informar 'fallido' $inicio (& $utc) $Motivo)
    Limpiar
    exit 1
}

try {
    # H3 (IT-300): con una actualización sin resolver la base puede estar a medias: no se vuelca, no cuenta como correcto y no se depura nada.
    $marca = Join-Path $Carpeta 'actualizacion-en-curso'
    if (Test-Path -LiteralPath $marca) { Fallar-Respaldo "H3: hay una actualización sin resolver ($marca); no se respalda ni se borra ningún respaldo. Vuelva a correr el instalador (ver LEEME, sección Recuperación)." }

    # ------------------------------------------------------------ destino
    if (-not (Test-Path -LiteralPath $destino -PathType Container)) { Fallar-Respaldo 'El destino del respaldo no está disponible (¿se desconectó el disco o el recurso de red?).' }
    $prueba = Join-Path $destino ('.escritura-' + [Guid]::NewGuid().ToString('N'))
    try { [IO.File]::WriteAllText($prueba, 'x'); Remove-Item -LiteralPath $prueba -Force } catch { Fallar-Respaldo 'No se puede escribir en el destino del respaldo.' }
    if (Mismo-Volumen $destino $Carpeta) { Fallar-Respaldo 'El destino del respaldo está en el mismo volumen que los datos. No se respalda ahí.' }
    $archivoClave = Join-Path $sec 'respaldo.clave.dpapi'
    $clave = ''
    if (Test-Path $archivoClave) { $clave = Leer-Protegido $archivoClave }
    if (-not (Clave-Valida $clave)) { Fallar-Respaldo 'Falta la clave de recuperación del servidor (secretos\respaldo.clave).' }

    # IT-728: la temporal (recibe los secretos en claro) cuelga de la raíz, donde LocalService solo tiene RX (no puede borrarla ni sustituirla), y nace ya con
    # SYSTEM y Administradores únicamente: la lista de acceso va en la propia creación, así que no hay un instante con la herencia de "datos".
    $temporal = Join-Path $Carpeta ('respaldo-tmp-' + [Guid]::NewGuid().ToString('N'))
    Nueva-CarpetaProtegida $temporal
    Escribir-Registro 'Respaldo: inicio'

    # ------------------------------------------------------------ contenido
    $cont = Join-Path $temporal 'contenido'; New-Item -ItemType Directory $cont | Out-Null
    $cnf = Join-Path $temporal 'aplicacion.cnf'
    [IO.File]::WriteAllText($cnf, ("[client]`nhost={0}`nport={1}`nuser=plataforma_mig`npassword={2}`n" -f $conf['MysqlAnfitrion'], $conf['MysqlPuerto'], (Leer-Protegido (Join-Path $sec 'mysql-migracion.clave.dpapi'))))
    $dump = Join-Path $Carpeta 'mysql\bin\mysqldump.exe'
    if (-not (Test-Path $dump)) { $c = Get-Command mysqldump.exe -ErrorAction SilentlyContinue; if ($c) { $dump = $c.Source } else { Fallar-Respaldo 'Falta mysqldump.' } }
    if (-not (Volcar-Base $cnf $dump $base (Join-Path $cont 'base.sql.gz'))) { Fallar-Respaldo 'No se pudo volcar la base de datos.' }
    # Secretos: DPAPI solo se abre en este equipo, así que dentro del respaldo (cifrado) van en claro; restaurar.ps1 los vuelve a proteger.
    $dsec = Join-Path $cont 'secretos'; New-Item -ItemType Directory $dsec | Out-Null
    Get-ChildItem -LiteralPath $sec -File | ForEach-Object {
        if ($_.Name -eq 'respaldo.clave.dpapi') { return }   # la clave de recuperación no viaja en el respaldo
        if ($_.Extension -eq '.dpapi') { [IO.File]::WriteAllText((Join-Path $dsec ($_.BaseName)), (Leer-Protegido $_.FullName)) }
        else { Copy-Item -LiteralPath $_.FullName -Destination $dsec }
    }
    Copy-Item -LiteralPath (Join-Path $Carpeta 'pki') -Destination (Join-Path $cont 'pki') -Recurse
    Copy-Item -LiteralPath (Join-Path $Carpeta 'configuracion') -Destination (Join-Path $cont 'configuracion') -Recurse
    # IT-728: "archivos" es escribible por LocalService: los enlaces y archivos con varios nombres no se copian, se anotan en el registro y el respaldo sigue.
    if (Test-Path (Join-Path $Carpeta 'archivos')) {
        $omitidos = Copiar-SinSeguirEnlaces (Join-Path $Carpeta 'archivos') (Join-Path $cont 'archivos')
        if ($omitidos -gt 0) { Escribir-Registro "Respaldo: $omitidos elemento(s) de archivos\ no se copiaron (enlaces o archivos con varios nombres); revíselos a mano." }
    }
    Copy-Item -LiteralPath (Join-Path $Carpeta 'VERSION') -Destination $cont
    Escribir-Manifiesto $cont
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $temporal 'contenido.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($cont, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    Remove-Item -LiteralPath $cont -Recurse -Force

    # ------------------------------------------------------------ escribir en el destino, verificar y solo entonces dar por bueno
    $nombre = 'plataforma-{0}-{1}-{2}.respaldo' -f $servicio, $sucursal, [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
    Get-ChildItem -LiteralPath $destino -File -Filter "plataforma-$servicio-$sucursal-*.respaldo.parcial" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue   # restos de un corte anterior
    $parcial = Join-Path $destino "$nombre.parcial"
    try { Cifrar-Archivo $zip $parcial $clave } catch { Fallar-Respaldo "No se pudo escribir el respaldo cifrado en el destino (¿falta espacio?): $($_.Exception.Message)" }
    Remove-Item -LiteralPath $zip -Force
    $ver = Join-Path $temporal 'verificacion'; New-Item -ItemType Directory $ver | Out-Null
    try { Abrir-Respaldo $parcial $clave $ver } catch { Fallar-Respaldo "El respaldo escrito no pasó la verificación: $($_.Exception.Message)" }
    Move-Item -LiteralPath $parcial -Destination (Join-Path $destino $nombre) -Force; $parcial = $null
    Escribir-Registro ("Respaldo correcto: $nombre ({0} bytes)" -f (Get-Item -LiteralPath (Join-Path $destino $nombre)).Length)

    # ------------------------------------------------------------ conservación: solo después de un respaldo correcto
    # Se borran los de más de $dias días (por la fecha de su nombre), de este servicio y esta sucursal, salvo los $script:MinimoRespaldos más recientes.
    $borrados = Aplicar-Conservacion $destino $servicio $sucursal $dias $script:MinimoRespaldos
    if ($borrados -gt 0) { Escribir-Registro "Conservación: $borrados respaldo(s) de más de $dias días borrados." }

    [void](Informar 'correcto' $inicio (& $utc) $nombre)
    Write-Host "Respaldo correcto: $(Join-Path $destino $nombre)"
    Limpiar
    exit 0
} catch {
    Fallar-Respaldo "Error inesperado: $($_.Exception.Message)"
}
