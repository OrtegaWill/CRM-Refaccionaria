<#
.SYNOPSIS
Restauración de un respaldo en un equipo nuevo con Windows (SPEC-INS-001 §2.1). Corre desde la carpeta del paquete, como administrador,
en un equipo sin instalación: descifra y verifica el respaldo, devuelve secretos, autoridad local y archivos, reinstala con los mismos datos
de la sucursal, carga la base y comprueba la salud al terminar. Los datos y el inicio de sesión quedan como estaban.

.DESCRIPTION
Equivale a restaurar.sh de Linux. La clave de recuperación (la que mostró el instalador) va en la variable de entorno
PLATAFORMA_CLAVE_RECUPERACION, en un archivo (-ClaveArchivo) o se teclea cuando se pide; nunca como argumento. Los datos de la sucursal salen del
propio respaldo; las opciones de abajo cambian lo que el respaldo trae. Use el paquete de la MISMA versión que el respaldo o una posterior.

.EXAMPLE
$env:PLATAFORMA_CLAVE_RECUPERACION = '…'; .\restaurar.ps1 -Respaldo D:\respaldos\plataforma-plataformasucursal-20261201-020000.respaldo
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Respaldo,
    [string]$ClaveArchivo = '',
    [string]$Carpeta = 'C:\Plataforma',
    [int]$Puerto = 0,
    [string]$Direccion = '',
    [string]$NombreServicio = '',
    [string]$BaseDatos = '',
    [string]$Mysql = '',
    [string]$MysqlAnfitrion = '',
    [int]$MysqlPuerto = 0,
    [string]$MysqlAdminUsuario = '',
    [string]$MysqlHostUsuario = '',
    [string]$MysqlBin = '',
    [string]$PaqueteMysql = '',
    [string]$RespaldoDestino = '',
    [string]$RespaldoHora = '',
    [int]$RespaldoDias = 0
)
$ErrorActionPreference = 'Stop'
$Paquete = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $Paquete 'lib\comun.ps1')
. (Join-Path $Paquete 'lib\cifrado.ps1')

$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { Fallar 'Se necesitan permisos de administrador: abra PowerShell con "Ejecutar como administrador".' }
if (-not (Test-Path -LiteralPath $Respaldo)) { Fallar "No existe el respaldo: $Respaldo" }
$Carpeta = $Carpeta.TrimEnd('\')

if ($ClaveArchivo) { $clave = Get-Content -LiteralPath $ClaveArchivo -Raw }
elseif ($env:PLATAFORMA_CLAVE_RECUPERACION) { $clave = $env:PLATAFORMA_CLAVE_RECUPERACION }
else {
    $seguro = Read-Host 'Clave de recuperación' -AsSecureString
    $clave = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($seguro))
}
$clave = Clave-Normalizar $clave
if (-not (Clave-Valida $clave)) { Fallar 'La clave de recuperación no tiene el formato esperado (64 caracteres hexadecimales, con o sin guiones).' }

# Lo que se descifra (con secretos en claro) va a una carpeta temporal propia, no a la de la instalación: abrir el respaldo no toca nada.
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('plataforma-restaurar-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $tmp | Out-Null; Proteger-Ruta $tmp @() 'F'
# Si la restauración falla a la mitad, limpia SOLO lo que ella creó ($creado se marca tras comprobar que no había nada) y se puede repetir.
$creado = $false; $exito = $false; $carpetaExistia = $false; $nombreServicioRestaurado = $NombreServicio
try {
    Write-Host '== Verificando y abriendo el respaldo'
    try { Abrir-Respaldo (Resolve-Path -LiteralPath $Respaldo).Path $clave $tmp }
    catch { Fallar "El respaldo no se puede restaurar: $($_.Exception.Message) No se cambió nada." }
    # El paquete no puede ser más viejo que el respaldo: una versión anterior no sabe leer lo que escribió una posterior.
    $versionRespaldo = (Get-Content -LiteralPath (Join-Path $tmp 'VERSION') -Raw).Trim(); $versionPaquete = (Get-Content -LiteralPath (Join-Path $Paquete 'VERSION') -Raw).Trim()
    if (Version-Menor $versionPaquete $versionRespaldo) {
        Fallar "El respaldo es de la versión $versionRespaldo y este paquete es la $versionPaquete, más vieja. Use un paquete de la $versionRespaldo o posterior. No se cambió nada."
    }
    $archivoParametros = Join-Path $tmp 'configuracion\parametros-instalacion.env'
    if (-not (Test-Path $archivoParametros)) { Fallar 'El respaldo no trae los parámetros de la instalación.' }

    # Parámetros del respaldo (lista cerrada de claves; no se ejecuta nada de lo que traiga el archivo).
    $permitidas = 'SUC_NOMBRE', 'SUC_CODIGO', 'DIRECCION', 'ORG', 'RAZON', 'FISCAL', 'MONEDA', 'ZONA', 'PRECIOS', 'PC_NOMBRE', 'PC_TIPO', 'ADMIN_USU', 'ADMIN_NOM', 'PUERTO', 'MYSQL_MODO', 'SERVICIO', 'BASE', 'MYSQL_PUERTO', 'MYSQL_ANF', 'RESP_DESTINO', 'RESP_HORA', 'RESP_DIAS'
    $P = @{}
    foreach ($l in [IO.File]::ReadAllLines($archivoParametros)) {
        $i = $l.IndexOf('='); if ($i -le 0) { continue }
        $k = $l.Substring(0, $i); if ($permitidas -contains $k) { $P[$k] = $l.Substring($i + 1) }
    }

    if (-not $nombreServicioRestaurado) { $nombreServicioRestaurado = $P['SERVICIO'] }
    # Equipo limpio: sin servicio con ese nombre y con la carpeta inexistente o vacía. Una instalación previa nunca se toca.
    if ((Get-Service -Name $nombreServicioRestaurado -ErrorAction SilentlyContinue) -or (Get-Service -Name "$nombreServicioRestaurado-mysql" -ErrorAction SilentlyContinue)) {
        Fallar "Ya existe el servicio $nombreServicioRestaurado en este equipo. La restauración es para un equipo limpio; no se cambió nada."
    }
    if (Test-Path -LiteralPath $Carpeta) {
        if (-not (Test-Path -LiteralPath $Carpeta -PathType Container) -or @(Get-ChildItem -LiteralPath $Carpeta -Force).Count -gt 0) {
            Fallar "$Carpeta ya tiene contenido (¿una instalación?). La restauración es para un equipo limpio; no se cambió nada."
        }
        $carpetaExistia = $true
    } else { New-Item -ItemType Directory $Carpeta | Out-Null }
    $creado = $true

    # Devuelve secretos (protegidos de nuevo con DPAPI de ESTE equipo), autoridad local y archivos.
    Write-Host '== Devolviendo secretos, autoridad local y archivos'
    $sec = Join-Path $Carpeta 'secretos'; $pki = Join-Path $Carpeta 'pki'
    foreach ($d in @($sec, $pki)) { if (-not (Test-Path $d)) { New-Item -ItemType Directory $d | Out-Null } }
    Proteger-Ruta $sec @() 'F'
    Get-ChildItem -LiteralPath (Join-Path $tmp 'secretos') -File | ForEach-Object {
        if ($_.Extension -eq '.clave') { Guardar-Protegido (Join-Path $sec ($_.Name + '.dpapi')) ([IO.File]::ReadAllText($_.FullName)) }
        else { Copy-Item -LiteralPath $_.FullName -Destination $sec -Force }
    }
    Copy-Item -Path (Join-Path $tmp 'pki\*') -Destination $pki -Recurse -Force
    foreach ($x in 'servidor.pfx', 'servidor.crt', 'servidor.san') { $f = Join-Path $pki $x; if (Test-Path $f) { Remove-Item $f -Force } }   # el certificado del servidor se emite de nuevo con los nombres de este equipo
    if (Test-Path (Join-Path $tmp 'archivos')) { Copy-Item -LiteralPath (Join-Path $tmp 'archivos') -Destination (Join-Path $Carpeta 'archivos') -Recurse -Force }
    Guardar-Protegido (Join-Path $sec 'respaldo.clave.dpapi') $clave   # los respaldos de este equipo siguen con la misma clave

    # Argumentos del instalador: lo del respaldo, salvo lo que se dio aquí.
    function Valor($Dado, $Clave) { if ($Dado) { return "$Dado" } else { return "$($P[$Clave])" } }
    $a = @{
        SucursalNombre = $P['SUC_NOMBRE']; SucursalCodigo = $P['SUC_CODIGO']; Direccion = (Valor $Direccion 'DIRECCION'); Organizacion = $P['ORG']; RazonSocial = $P['RAZON']
        IdentificadorFiscal = $P['FISCAL']; ZonaHoraria = $P['ZONA']; PreciosConImpuesto = $P['PRECIOS']; AdminNombreAcceso = $P['ADMIN_USU']; AdminNombre = $P['ADMIN_NOM']
        PrimeraPcNombre = $P['PC_NOMBRE']; PrimeraPcTipo = $P['PC_TIPO']; Carpeta = $Carpeta
        Puerto = $(if ($Puerto) { $Puerto } else { [int]$P['PUERTO'] }); NombreServicio = $nombreServicioRestaurado; BaseDatos = (Valor $BaseDatos 'BASE')
        Mysql = (Valor $Mysql 'MYSQL_MODO'); MysqlPuerto = $(if ($MysqlPuerto) { $MysqlPuerto } else { [int]$P['MYSQL_PUERTO'] })
    }
    if ($P['MONEDA']) { $a['Moneda'] = $P['MONEDA'] }
    if ($MysqlAnfitrion) { $a['MysqlAnfitrion'] = $MysqlAnfitrion } elseif ($a['Mysql'] -eq 'existente' -and $P['MYSQL_ANF']) { $a['MysqlAnfitrion'] = $P['MYSQL_ANF'] }
    if ($MysqlAdminUsuario) { $a['MysqlAdminUsuario'] = $MysqlAdminUsuario }
    if ($MysqlHostUsuario) { $a['MysqlHostUsuario'] = $MysqlHostUsuario }
    if ($MysqlBin) { $a['MysqlBin'] = $MysqlBin }
    if ($PaqueteMysql) { $a['PaqueteMysql'] = $PaqueteMysql }
    # Destino del respaldo: el pedido; si no, el del respaldo cuando existe en este equipo en otro volumen.
    $destinoNuevo = $RespaldoDestino
    if (-not $destinoNuevo -and $P['RESP_DESTINO']) {
        if ((Test-Path -LiteralPath $P['RESP_DESTINO'] -PathType Container) -and -not (Mismo-Volumen $P['RESP_DESTINO'] $Carpeta)) { $destinoNuevo = $P['RESP_DESTINO'] }
        else { Write-Warning "El destino de respaldos anterior ($($P['RESP_DESTINO'])) no está disponible aquí. Programe el respaldo con -RespaldoDestino cuando tenga la unidad." }
    }
    if ($destinoNuevo) {
        $a['RespaldoDestino'] = $destinoNuevo
        $a['RespaldoHora'] = $(if ($RespaldoHora) { $RespaldoHora } elseif ($P['RESP_HORA']) { $P['RESP_HORA'] } else { '02:00' })
        $a['RespaldoDias'] = $(if ($RespaldoDias) { $RespaldoDias } elseif ($P['RESP_DIAS']) { [int]$P['RESP_DIAS'] } else { 14 })
    }
    $a['RestaurarBase'] = (Join-Path $tmp 'base.sql.gz')

    Write-Host '== Instalando y cargando la base de datos'
    & (Join-Path $Paquete 'instalar.ps1') @a
    $exito = $true

    # Comprobación final: la sucursal y los usuarios del respaldo están en la base.
    Write-Host '== Comprobando lo restaurado'
    $clienteMysql = Join-Path $Carpeta 'mysql\bin\mysql.exe'
    if (-not (Test-Path $clienteMysql)) { $c = Get-Command mysql.exe -ErrorAction SilentlyContinue; if ($MysqlBin) { $clienteMysql = Join-Path $MysqlBin 'mysql.exe' } elseif ($c) { $clienteMysql = $c.Source } }
    $cnf = Join-Path $tmp 'c.cnf'
    $anf = $(if ($a['MysqlAnfitrion']) { $a['MysqlAnfitrion'] } else { '127.0.0.1' })
    [IO.File]::WriteAllText($cnf, "[client]`nhost=$anf`nport=$($a['MysqlPuerto'])`nuser=plataforma_mig`npassword=$(Leer-Protegido (Join-Path $sec 'mysql-migracion.clave.dpapi'))`n")
    $sql = Join-Path $tmp 'c.sql'; [IO.File]::WriteAllText($sql, 'SELECT (SELECT COUNT(*) FROM core_sucursal), (SELECT COUNT(*) FROM core_usuario);')
    $r = Invoke-Nativo $clienteMysql @("--defaults-extra-file=$cnf", '-N', $a['BaseDatos'], '-e', ('source ' + $sql.Replace('\', '/')))
    $cuentas = ($r.Salida -split '\s+')
    # Si esta comprobación falla, la instalación ya está hecha: se dice qué quedó en la base y cómo seguir (no se borra nada por su cuenta).
    if ($r.Codigo -ne 0 -or $cuentas[0] -notmatch '^\d+$' -or [int]$cuentas[0] -lt 1) {
        $motivo = $(if ($r.Codigo -ne 0) { 'no se pudo consultar la base restaurada.' } else { 'la base restaurada no tiene sucursales.' })
        $tabs = Invoke-Nativo $clienteMysql @("--defaults-extra-file=$cnf", '-N', '-e', "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$($a['BaseDatos'])'")
        $tablas = $(if ($tabs.Codigo -eq 0) { $tabs.Salida.Trim() } else { '?' })
        $quitar = "quite la instalación: $Paquete\desinstalar.ps1 -Carpeta $Carpeta -NombreServicio $nombreServicioRestaurado -BorrarTodo -ConfirmoBorrarTodo"
        if ($a['Mysql'] -eq 'existente') {
            Fallar ("$motivo`nLa instalación quedó hecha y la base '$($a['BaseDatos'])' del MySQL existente ($anf`:$($a['MysqlPuerto'])) quedó con lo que cargó el respaldo ($tablas tablas). Nada se borró por su cuenta.`n" +
                "Para repetir la restauración: 1) $quitar; 2) vacíe la base con una cuenta administradora de MySQL: DROP DATABASE ``$($a['BaseDatos'])``; CREATE DATABASE ``$($a['BaseDatos'])``; 3) vuelva a correr restaurar.ps1 con el mismo respaldo y la clave.")
        } else {
            Fallar ("$motivo`nLa instalación quedó hecha y los datos restaurados están en $Carpeta\datos\mysql ($tablas tablas). Nada se borró por su cuenta.`n" +
                "Para repetir la restauración: $quitar y vuelva a correr restaurar.ps1 con el mismo respaldo y la clave.")
        }
    }
    # Época nueva de sincronización (SPEC-SYN-002 §8.9; IT-618): el respaldo vuelve a usar secuencias que el central ya recibió; con la época nueva el
    # central cierra la anterior y un servidor viejo encendido después ya no mezcla sus datos. No usa red; sin enlace con el central no hace nada.
    Write-Host '== Época nueva de sincronización'
    $comando = Join-Path $Carpeta 'comando.ps1'
    $epoca = Invoke-Nativo $comando @('nueva-epoca')
    if ($epoca.Codigo -ne 0) { Write-Warning "No se pudo subir la época de sincronización. Hasta hacerlo, el envío al central queda detenido. Córralo a mano: $comando nueva-epoca`n$($epoca.Salida)" }
    else { Write-Host $epoca.Salida.Trim() }
    Write-Host "Restauración terminada: $($cuentas[0]) sucursal(es) y $($cuentas[1]) usuario(s) restaurados; el servicio responde por HTTPS."
    Write-Warning 'El respaldo puede no tener las ventas posteriores a él; los folios siguientes pueden repetir folios ya impresos. Revise el último folio impreso antes de vender.'
    Write-Host 'Las PCs siguen confiando en la autoridad local (es la misma). Si este equipo tiene otra dirección, actualice el nombre o la IP con que las PCs abren la aplicación.'
} finally {
    Set-Location ([IO.Path]::GetTempPath())   # el instalador deja esta sesión dentro de la carpeta de instalación
    if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
    if ($creado -and -not $exito) {
        Write-Warning 'La restauración no terminó: se quita lo que creó (la carpeta estaba vacía y no había servicio) para poder repetirla.'
        try { & (Join-Path $Paquete 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $nombreServicioRestaurado -BorrarTodo -ConfirmoBorrarTodo | Out-Null } catch { Write-Warning "Limpieza: $_" }
        if ($carpetaExistia -and -not (Test-Path $Carpeta)) { New-Item -ItemType Directory $Carpeta | Out-Null }
    }
}
