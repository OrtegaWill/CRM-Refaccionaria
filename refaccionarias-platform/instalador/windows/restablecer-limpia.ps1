<#
.SYNOPSIS
Restablecer a limpia (IT-487, DEC-257), Windows. Convierte una instalación DEMO en una base productiva limpia: respalda (cifrado, verificado), BORRA la base y la
recrea con migraciones y catálogos del SAT. Solo opera sobre una base marcada demo. Equivale a restablecer-limpia.sh. Corre desde la carpeta del paquete,
como administrador.

.DESCRIPTION
Códigos de salida: 0 correcto; 1 falló un paso (si ya se borró, queda recuperable: ver el mensaje); 2 uso; 3 se niega sin cambiar nada; 4 restablecida con aviso
(catálogos del SAT pendientes). Se niega si la marca no es demo, si no se escribe exactamente RESTABLECER (con consola se pide; sin consola va en -Palabra) o
si el respaldo previo, en <carpeta>\respaldos-previos\, no se puede verificar (no borra nada). La base es solo la configurada en la instalación.
Con los datos del negocio corre la primera configuración; sin ellos imprime el comando.
#>
[CmdletBinding()]
param(
    [string]$Carpeta = 'C:\Plataforma',
    [string]$Palabra = '',
    [string]$Organizacion = '', [string]$RazonSocial = '', [string]$IdentificadorFiscal = '', [string]$SucursalCodigo = '', [string]$SucursalNombre = '',
    [string]$ZonaHoraria = '', [string]$PreciosConImpuesto = '', [string]$AdminNombreAcceso = '', [string]$AdminNombre = '', [string]$Moneda = ''
)
$ErrorActionPreference = 'Stop'
$Paquete = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $Paquete 'lib\comun.ps1')
. (Join-Path $Paquete 'lib\cifrado.ps1')
$palabraDada = $PSBoundParameters.ContainsKey('Palabra')
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { [Console]::Error.WriteLine('ERROR: se necesitan permisos de administrador.'); exit 1 }
$Carpeta = $Carpeta.TrimEnd('\')
$parametros = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
$comando = Join-Path $Carpeta 'comando.ps1'
if (-not (Test-Path -LiteralPath $parametros) -or -not (Test-Path -LiteralPath $comando)) { [Console]::Error.WriteLine("ERROR: $Carpeta no es una instalación. No se cambió nada."); exit 3 }
$script:ArchivoRegistro = Join-Path $Carpeta 'registro\restablecer.log'
function Niega([string]$Texto) { if ($script:tmp -and (Test-Path -LiteralPath $script:tmp)) { Remove-Item -LiteralPath $script:tmp -Recurse -Force -ErrorAction SilentlyContinue }; Escribir-Registro "SE NIEGA: $Texto"; [Console]::Error.WriteLine("ERROR: $Texto No se cambió nada."); exit 3 }

# La base, el servicio y el MySQL salen SOLO de la configuración guardada.
$g = Leer-Guardados $parametros
$base = [string]$g['BASE']; $servicio = [string]$g['SERVICIO']; $anf = [string]$g['MYSQL_ANF']; $mysqlPuerto = [string]$g['MYSQL_PUERTO']; $puerto = [string]$g['PUERTO']
if (-not $base -or -not $servicio -or -not $anf -or -not $mysqlPuerto) { Niega 'La configuración guardada de la instalación está incompleta.' }
if ($base -notmatch '^[A-Za-z][A-Za-z0-9_]{0,40}$') { Niega 'El nombre de la base guardado no es válido.' }
$sec = Join-Path $Carpeta 'secretos'; $previos = Join-Path $Carpeta 'respaldos-previos'; $enCurso = Join-Path $Carpeta 'restablecer-en-curso'
if (Test-Path -LiteralPath (Join-Path $Carpeta 'actualizacion-en-curso')) { Niega 'Hay una actualización sin resolver.' }

# Barrera 1: la marca se lee SIEMPRE (también si hay un restablecimiento sin terminar). Primera línea 'tipo=' exacta, sin recortes (igual que el .sh).
$tipo = ''
try {
    $r = Invoke-Nativo $comando @('marca-instalacion', 'leer')
    if ($r.Codigo -eq 0) { foreach ($l in ($r.Salida -split "`r?`n")) { if ($l.StartsWith('tipo=')) { $tipo = $l.Substring(5); break } } }
} catch { $tipo = '' }   # una excepción de comando.ps1 es "ilegible": se niega con 3
$reanuda = $false; $respaldo = ''
if ((Test-Path -LiteralPath $enCurso) -and $tipo -ceq 'productiva') {
    # Un archivo viejo no puede autorizar el borrado de una base productiva.
    Move-Item -LiteralPath $enCurso -Destination "$enCurso.obsoleto" -Force -ErrorAction SilentlyContinue
    Niega "Había una marca de restablecimiento sin terminar, pero la base ya es productiva: se apartó como $enCurso.obsoleto y NO se borró nada."
}
if ($tipo -ceq 'demo') {
    # Base demo: un restablecimiento sin terminar (falló antes de borrar) se ignora: se hace un respaldo NUEVO y verificado antes de borrar.
    if (Test-Path -LiteralPath $enCurso) { Move-Item -LiteralPath $enCurso -Destination "$enCurso.obsoleto" -Force -ErrorAction SilentlyContinue }
} elseif (Test-Path -LiteralPath $enCurso) {
    # Sin marca: solo es la reanudación de un restablecimiento cortado DESPUÉS de borrar (se comprueba más abajo que la base no tiene sucursales).
    $respaldo = [string](Leer-Guardados $enCurso)['RESPALDO']
    if (-not $respaldo -or -not (Test-Path -LiteralPath $respaldo)) { Niega "Hay un restablecimiento sin terminar y su respaldo previo ($respaldo) no está." }
    $reanuda = $true
} else {
    $mostrado = $tipo; if (-not $mostrado) { $mostrado = 'ilegible o ausente' }
    Niega "Solo se restablece una base marcada demo (la marca es '$mostrado')."
}
# Barrera 2: la palabra exacta.
if (-not $palabraDada) {
    if ([Environment]::UserInteractive -and -not [Console]::IsInputRedirected) {
        Write-Host "Se va a BORRAR la base '$base' (demostración) y a crearla de nuevo, vacía y productiva. Antes se hace un respaldo cifrado."
        $Palabra = Read-Host 'Escriba exactamente RESTABLECER para continuar'
        if ($null -eq $Palabra) { Niega 'Entrada cerrada.' }
    } else { Niega 'Sin consola, la palabra va en -Palabra RESTABLECER.' }
}
if ($Palabra -cne 'RESTABLECER') { Niega 'La palabra no es exactamente RESTABLECER.' }

$cliente = Join-Path $Carpeta 'mysql\bin\mysql.exe'; if (-not (Test-Path $cliente)) { $c = Get-Command mysql.exe -ErrorAction SilentlyContinue; if ($c) { $cliente = $c.Source } else { $cliente = $null } }
$dump = Join-Path $Carpeta 'mysql\bin\mysqldump.exe'; if (-not (Test-Path $dump)) { $c = Get-Command mysqldump.exe -ErrorAction SilentlyContinue; if ($c) { $dump = $c.Source } else { $dump = $null } }
if (-not $cliente -or -not $dump) { [Console]::Error.WriteLine('ERROR: faltan mysql.exe y mysqldump.exe. No se cambió nada.'); exit 1 }
$archivoMig = Join-Path $sec 'mysql-migracion.clave.dpapi'
if (-not (Test-Path -LiteralPath $archivoMig)) { [Console]::Error.WriteLine('ERROR: falta la clave de la cuenta de migrar. No se cambió nada.'); exit 1 }
$tmp = Join-Path $Carpeta ('restablecer-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $tmp | Out-Null; Proteger-Ruta $tmp @() 'F'
$salida = 0
function Terminar([int]$Codigo) { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }; exit $Codigo }
function Recuperable([string]$Texto) {
    [Console]::Error.WriteLine("ERROR: $Texto")
    [Console]::Error.WriteLine("El estado es recuperable: el respaldo previo está en $respaldo. Repita este comando (con la palabra RESTABLECER) para continuar, o restaure ese respaldo con restaurar.ps1 (LEEME, sección Recuperación).")
    Escribir-Registro "FALLÓ a medias: $Texto"; Terminar 1
}
function Falla-SinBorrar([string]$Texto) { [Console]::Error.WriteLine("ERROR: $Texto; NO se borró nada."); Escribir-Registro "respaldo previo: $Texto"; Terminar 1 }
try {
    $cnf = Join-Path $tmp 'migracion.cnf'
    [IO.File]::WriteAllText($cnf, ("[client]`nhost={0}`nport={1}`nuser=plataforma_mig`npassword={2}`n" -f $anf, $mysqlPuerto, (Leer-Protegido $archivoMig)))
    if ($reanuda) {
        $q = Invoke-Nativo $cliente @("--defaults-extra-file=$cnf", '-N', '-e', "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$base' AND table_name='core_sucursal'")
        if ($q.Codigo -ne 0 -or $q.Salida -notmatch '^[0-9]+$') { Niega "No se pudo comprobar el estado de la base '$base' para continuar el restablecimiento." }
        if ([int]$q.Salida -gt 0) {
            $f = Invoke-Nativo $cliente @("--defaults-extra-file=$cnf", '-N', '-e', "SELECT COUNT(*) FROM ``$base``.core_sucursal")
            if ($f.Codigo -ne 0 -or $f.Salida -notmatch '^[0-9]+$' -or [int]$f.Salida -ne 0) {
                Move-Item -LiteralPath $enCurso -Destination "$enCurso.obsoleto" -Force -ErrorAction SilentlyContinue
                Niega "La base '$base' tiene sucursales y no está marcada demo: no es un restablecimiento a medias (se apartó $enCurso como obsoleto)."
            }
        }
    }

    # ------------------------------------------------------------ Barrera 3: respaldo previo, escrito y verificado ANTES de borrar nada
    if (-not $reanuda) {
        if (-not (Test-Path $previos)) { New-Item -ItemType Directory $previos | Out-Null; Proteger-Ruta $previos @() 'F' }
        $claveArchivo = Join-Path $sec 'respaldo.clave.dpapi'; $clave = ''; $claveNueva = $false
        if (Test-Path $claveArchivo) { $clave = Leer-Protegido $claveArchivo }
        if (-not (Clave-Valida $clave)) { $clave = Clave-Nueva; $claveNueva = $true }
        $cont = Join-Path $tmp 'contenido'; New-Item -ItemType Directory $cont | Out-Null
        if (-not (Volcar-Base $cnf $dump $base (Join-Path $cont 'base.sql.gz'))) { Falla-SinBorrar 'no se pudo respaldar la base' }
        $dsec = Join-Path $cont 'secretos'; New-Item -ItemType Directory $dsec | Out-Null
        Get-ChildItem -LiteralPath $sec -File | ForEach-Object {
            if ($_.Name -eq 'respaldo.clave.dpapi') { return }
            if ($_.Extension -eq '.dpapi') { [IO.File]::WriteAllText((Join-Path $dsec $_.BaseName), (Leer-Protegido $_.FullName)) } else { Copy-Item -LiteralPath $_.FullName -Destination $dsec }
        }
        if (Test-Path (Join-Path $Carpeta 'pki')) { Copy-Item -LiteralPath (Join-Path $Carpeta 'pki') -Destination (Join-Path $cont 'pki') -Recurse }
        Copy-Item -LiteralPath (Join-Path $Carpeta 'configuracion') -Destination (Join-Path $cont 'configuracion') -Recurse
        # IT-728: sin seguir enlaces plantados en "archivos" (LocalService lo puede escribir); los omitidos se anotan en el registro y no impiden el respaldo.
        if (Test-Path (Join-Path $Carpeta 'archivos')) { [void](Copiar-SinSeguirEnlaces (Join-Path $Carpeta 'archivos') (Join-Path $cont 'archivos')) }
        if (Test-Path (Join-Path $Carpeta 'VERSION')) { Copy-Item -LiteralPath (Join-Path $Carpeta 'VERSION') -Destination $cont }
        Escribir-Manifiesto $cont
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = Join-Path $tmp 'contenido.zip'
        [IO.Compression.ZipFile]::CreateFromDirectory($cont, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
        $nombre = 'plataforma-{0}-previo-restablecer-{1}.respaldo' -f $servicio, [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
        $parcial = Join-Path $previos "$nombre.parcial"
        try { Cifrar-Archivo $zip $parcial $clave } catch { if (Test-Path $parcial) { Remove-Item -LiteralPath $parcial -Force }; Falla-SinBorrar "no se pudo escribir el respaldo cifrado ($($_.Exception.Message))" }
        $ver = Join-Path $tmp 'verificacion'; New-Item -ItemType Directory $ver | Out-Null
        try { Abrir-Respaldo $parcial $clave $ver } catch { Remove-Item -LiteralPath $parcial -Force -ErrorAction SilentlyContinue; Falla-SinBorrar "el respaldo escrito no pasó la verificación ($($_.Exception.Message))" }
        Move-Item -LiteralPath $parcial -Destination (Join-Path $previos $nombre) -Force; $respaldo = Join-Path $previos $nombre
        Info "Respaldo previo verificado (con la historia de la demo): $respaldo"
        if ($claveNueva) {
            Write-Host '== CLAVE DE ESTE RESPALDO: es la ÚNICA copia (se muestra una sola vez y no se guarda). El respaldo contiene secretos\ de la instalación: guarde la clave FUERA de este servidor, o no se podrá abrir. =='
            Write-Host ('   ' + (Clave-ParaMostrar $clave))
        }
        [IO.File]::WriteAllText($enCurso, "RESPALDO=$respaldo`n")
    }

    # ------------------------------------------------------------ borrar y recrear
    Info "Deteniendo el servicio $servicio y recreando la base '$base'"
    Stop-Service -Name $servicio -Force -ErrorAction SilentlyContinue
    $sv = Get-Service -Name $servicio -ErrorAction SilentlyContinue
    if ($sv -and $sv.Status -ne 'Stopped') { Recuperable 'No se pudo detener el servicio; no se borró nada.' }
    if (-not (Vaciar-Base $cnf $cliente $base)) { Recuperable "No se pudo recrear la base '$base'." }
    Banderas-Demo $Carpeta 'productiva'   # IT-589: deja de ser demo; vale lo compilado: Taller encendido (DEC-336), facturación apagada
    [void](Fiscal-Demo "HKLM:\SYSTEM\CurrentControlSet\Services\$servicio" 'productiva')   # IT-591: sin el adaptador del sandbox
    $r = Invoke-Nativo $comando @('migrar')
    if ($r.Codigo -ne 0) { Write-Host $r.Salida; Recuperable 'Las migraciones fallaron sobre la base recreada.' }
    $satFallo = $false
    $sat = Join-Path $Paquete 'catalogos\catalogos-sat.zip'
    $destinoSat = Join-Path $Carpeta 'catalogos\catalogos-sat.zip'
    if (-not (Test-Path -LiteralPath $sat)) { $sat = $destinoSat }
    if (Test-Path -LiteralPath $sat) {
        if (-not (Test-Path (Join-Path $Carpeta 'catalogos'))) { New-Item -ItemType Directory (Join-Path $Carpeta 'catalogos') | Out-Null }
        if ($sat -ne $destinoSat) { Copy-Item -LiteralPath $sat -Destination $destinoSat -Force }
        $r = Invoke-Nativo $comando @('cargar-catalogos-fiscales', $destinoSat)
        if ($r.Codigo -eq 0) { Info 'Catálogos del SAT al día.' } else { Write-Host $r.Salida; $satFallo = $true; Escribir-Registro 'catálogos del SAT: no se cargaron' }
    } else { $satFallo = $true; Escribir-Registro 'no hay catálogos del SAT en el paquete ni en la instalación' }
    $r = Invoke-Nativo $comando @('verificar-datos')
    if ($r.Codigo -ne 0) { Write-Host $r.Salida; Recuperable 'verificar-datos no pasó sobre la base recreada.' }
    $catalogos = 'cargados'; if ($satFallo) { $catalogos = 'pendientes' }
    $r = Invoke-Nativo $comando @('marca-instalacion', 'fijar', '--tipo', 'productiva', '--catalogos', $catalogos)
    if ($r.Codigo -ne 0) { Write-Host $r.Salida; Recuperable 'No se pudo marcar la base como productiva.' }
    Escribir-Registro "marca: productiva, catálogos $catalogos"
    Remove-Item -LiteralPath $enCurso -Force   # hecho lo irreversible: ya no hay nada que reanudar

    Start-Service -Name $servicio -ErrorAction SilentlyContinue
    $sano = $false
    for ($i = 0; $i -lt 60 -and -not $sano; $i++) {
        try { $sano = ((Obtener-Https 'localhost' ([int]$puerto) '/api/v1/core/salud' (Join-Path $Carpeta 'pki\autoridad-local.crt')) -match '"estado":"ok"') } catch { $sano = $false }
        if (-not $sano) { Start-Sleep -Seconds 1 }
    }
    if (-not $sano) { [Console]::Error.WriteLine("ERROR: la base quedó limpia y marcada productiva, pero el servicio no respondió sano. Vea $Carpeta\registro."); Terminar 1 }

    # ------------------------------------------------------------ primera configuración
    $faltan = @(); foreach ($par in @('Organizacion', 'RazonSocial', 'IdentificadorFiscal', 'SucursalCodigo', 'SucursalNombre', 'ZonaHoraria', 'PreciosConImpuesto', 'AdminNombreAcceso', 'AdminNombre')) { if (-not (Get-Variable $par -ValueOnly)) { $faltan += $par } }
    if ($Organizacion -and $faltan.Count -eq 0) {
        $precios = 'false'; if ($PreciosConImpuesto -ceq 'si') { $precios = 'true' }
        $args1 = @('primera-configuracion', '--organizacion', $Organizacion, '--empresa', $RazonSocial, '--rfc', $IdentificadorFiscal, '--sucursal-codigo', $SucursalCodigo, '--sucursal-nombre', $SucursalNombre,
                   '--zona', $ZonaHoraria, '--admin-nombre-acceso', $AdminNombreAcceso, '--admin-nombre', $AdminNombre, '--precios-con-impuesto', $precios)
        if ($Moneda) { $args1 += @('--moneda', $Moneda) }
        Write-Host ''; Write-Host '== Primer administrador (la contraseña temporal sale solo por pantalla, no se guarda en el registro) =='
        $r = Invoke-Nativo $comando $args1; Write-Host $r.Salida
        if ($r.Codigo -ne 0) { [Console]::Error.WriteLine("ERROR: no se pudo crear la configuración inicial; la base quedó limpia. Repita: $comando primera-configuracion ..."); Terminar 1 }
    } else {
        Write-Host ''; Write-Host 'La base quedó limpia y SIN organización. Haga la primera configuración con:'
        Write-Host "  $comando primera-configuracion --organizacion ... --empresa ... --rfc ... --sucursal-codigo ... --sucursal-nombre ... --zona ... --admin-nombre-acceso ... --admin-nombre ... --precios-con-impuesto true|false"
    }
    Write-Host "Restablecida: base '$base' productiva y limpia. El respaldo previo (historia de la demo) queda en $respaldo; no se borra."
    if ($satFallo) {
        [Console]::Error.WriteLine(''); [Console]::Error.WriteLine('================================================================')
        [Console]::Error.WriteLine('AVISO: CATÁLOGOS SAT PENDIENTES. La base se restableció, pero los catálogos del SAT no se cargaron.')
        [Console]::Error.WriteLine("Para repetir la carga: $comando cargar-catalogos-fiscales $destinoSat")
        [Console]::Error.WriteLine('================================================================')
        $salida = 4
    }
} catch {
    [Console]::Error.WriteLine("ERROR inesperado: $_")
    if ($respaldo -and (Test-Path -LiteralPath $enCurso)) { [Console]::Error.WriteLine("El estado es recuperable: el respaldo previo está en $respaldo. Repita este comando para continuar.") }
    Terminar 1
}
Terminar $salida
