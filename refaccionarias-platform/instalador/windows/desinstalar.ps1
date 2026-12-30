<#
.SYNOPSIS
Desinstala el servidor de sucursal (SPEC-INS-001 §2). Por omisión CONSERVA los datos: la base, los respaldos, los secretos y la autoridad local.
Solo con -BorrarTodo y -ConfirmoBorrarTodo se borra la carpeta entera (incluida la base que instaló este guion).
#>
[CmdletBinding()]
param(
    [string]$Carpeta = 'C:\Plataforma',
    [string]$NombreServicio = 'PlataformaSucursal',
    [switch]$BorrarTodo,
    [switch]$ConfirmoBorrarTodo
)
$ErrorActionPreference = 'Stop'
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { throw 'ERROR: se necesitan permisos de administrador.' }
if ($BorrarTodo -and -not $ConfirmoBorrarTodo) { throw 'ERROR: -BorrarTodo borra la base y los respaldos; confírmelo con -ConfirmoBorrarTodo.' }
if ($Carpeta -notmatch '^[A-Za-z]:\\[A-Za-z0-9_.\\-]+$') { throw 'ERROR: -Carpeta debe ser una ruta absoluta sin espacios.' }
$Carpeta = $Carpeta.TrimEnd('\')
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'lib\comun.ps1')
# IT-255 (IN-8): -BorrarTodo solo borra una carpeta que tenga las señales de una instalación (su configuración guardada o sus secretos); una
# carpeta mal escrita (C:\Programas en vez de C:\Plataforma) se niega antes de tocar nada, también antes de cerrar procesos que corran desde ella.
if ($BorrarTodo -and (Test-Path -LiteralPath $Carpeta) -and
    -not (Test-Path -LiteralPath (Join-Path $Carpeta 'configuracion\parametros-instalacion.env') -PathType Leaf) -and
    -not (Test-Path -LiteralPath (Join-Path $Carpeta 'secretos') -PathType Container)) {
    throw "ERROR (IN-8): $Carpeta no parece una instalación de la plataforma (no tiene configuracion\parametros-instalacion.env ni secretos\); no se borró ni se detuvo nada. Revise -Carpeta."
}

if (Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue) {
    Stop-Service -Name $NombreServicio -Force -ErrorAction SilentlyContinue
    & sc.exe delete $NombreServicio | Out-Null
}
$tareaRespaldo = Get-ScheduledTask -TaskName "$NombreServicio-respaldo" -ErrorAction SilentlyContinue
if ($tareaRespaldo) { Unregister-ScheduledTask -TaskName "$NombreServicio-respaldo" -Confirm:$false }
$tareaRenovar = Get-ScheduledTask -TaskName "$NombreServicio-renovar-certificado" -ErrorAction SilentlyContinue
if ($tareaRenovar) { Unregister-ScheduledTask -TaskName "$NombreServicio-renovar-certificado" -Confirm:$false }
$mysqlSvc = "$NombreServicio-mysql"
if (Get-Service -Name $mysqlSvc -ErrorAction SilentlyContinue) {
    Stop-Service -Name $mysqlSvc -Force -ErrorAction SilentlyContinue
    & sc.exe delete $mysqlSvc | Out-Null
}
$regla = Get-NetFirewallRule -DisplayName "$NombreServicio HTTPS *" -ErrorAction SilentlyContinue
if ($regla) { $regla | Remove-NetFirewallRule }
# IT-1296: la línea de hosts que escribió confiar-central para ESTA carpeta termina en su marca (la de …2 es de otra instalación).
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
$hosts = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
try {
    if (Test-Path -LiteralPath $hosts) {
        $latin = [Text.Encoding]::GetEncoding(28591); $fin = "# plataforma confiar-central $Carpeta"   # byte por byte: lo ajeno no cambia
        $antes = $latin.GetString([IO.File]::ReadAllBytes($hosts))
        $despues = -join @([regex]::Matches($antes, '[^\r\n]*(?:\r\n|\r|\n)|[^\r\n]+\z') | ForEach-Object { $_.Value } | Where-Object { -not $_.TrimEnd("`r", "`n").EndsWith($fin, [StringComparison]::OrdinalIgnoreCase) })
        if ($despues -cne $antes) {
            Escribir-SinVaciar $hosts ($latin.GetBytes($despues))
            Write-Host "Se quitó de $hosts la línea que escribió confiar-central. Si reinstala y el nombre del central no resuelve, repita confiar-central con -IpCentral."
            try { Clear-DnsClientCache } catch { }
        }
    }
} catch { Write-Warning "No se pudo quitar de $hosts la línea «# plataforma confiar-central $Carpeta»; bórrela a mano: $($_.Exception.Message)" }
Start-Sleep -Seconds 2
if ($BorrarTodo) {
    # IT-728: ahora SÍ se borra la carpeta completa aunque la sesión (o el proceso) esté dentro de ella: se sale antes, para no dejar a quien llamó en una ruta que ya no existe.
    $aqui = (Get-Location).Path; $procesoAqui = [Environment]::CurrentDirectory
    foreach ($ubicacion in @($aqui, $procesoAqui)) {
        if ($ubicacion -and ($ubicacion -ieq $Carpeta -or $ubicacion.StartsWith("$Carpeta", [StringComparison]::OrdinalIgnoreCase))) {
            Set-Location -LiteralPath ([IO.Path]::GetTempPath()); [Environment]::CurrentDirectory = [IO.Path]::GetTempPath(); break
        }
    }
    # MySQL puede tardar en soltar sus archivos: se cierra lo que quede de la carpeta y se reintenta.
    for ($i = 0; $i -lt 15; $i++) {
        Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith("$Carpeta\", [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force -ErrorAction SilentlyContinue
        # IT-728: Borrar-SinSeguirEnlaces no entra en uniones plantadas en datos o archivos.
        try { Borrar-SinSeguirEnlaces $Carpeta; break } catch { if ($i -eq 14) { throw }; Start-Sleep -Seconds 2 }
    }
    Write-Host "Se borró todo: $Carpeta."
} else {
    # IT-155: con una actualización cortada, los archivos (también "previa", VERSION y HUELLA) son lo que la recuperación necesita: no se borra ninguno.
    if (Test-Path -LiteralPath (Join-Path $Carpeta 'actualizacion-en-curso')) {
        Write-Host "AVISO: hay una actualización cortada ($Carpeta\actualizacion-en-curso). Se conservan también los archivos del servidor; al reinstalar se recupera la versión anterior."
    } else {
        # IT-728: en estas carpetas LocalService solo tiene lectura y ejecución (no puede plantar enlaces): Remove-Item -Recurse es seguro.
        foreach ($x in @('servidor', 'wwwroot', 'migraciones', 'previa', 'lib')) { $r = Join-Path $Carpeta $x; if (Test-Path $r) { Remove-Item -Recurse -Force $r } }
        foreach ($x in @('comando.ps1', 'respaldo.ps1', 'VERSION', 'HUELLA')) { $r = Join-Path $Carpeta $x; if (Test-Path $r) { Remove-Item -Force $r } }
    }
    Write-Host "Servicios y regla de cortafuegos quitados. Se conservan los datos, los respaldos, los secretos y la autoridad local en $Carpeta."
    Write-Host 'Para volver a instalar, corra instalar.ps1 con la misma carpeta.'
}
