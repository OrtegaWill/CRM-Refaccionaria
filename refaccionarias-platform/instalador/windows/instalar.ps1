<#
.SYNOPSIS
Instalador del servidor de sucursal para Windows (SPEC-INS-001). Repetible: con la misma versión no cambia nada; con otra, respalda,
migra y reinicia, y si la migración falla restaura el respaldo. Corre desde la carpeta del paquete, como administrador.

.DESCRIPTION
Equivale al instalar.sh de Linux; los parámetros se llaman igual con la forma de PowerShell (-SucursalNombre en lugar de --sucursal-nombre).
La carpeta de instalación no puede llevar espacios.
Al reinstalar o actualizar, el puerto y las opciones de respaldo que se omitan son los instalados (DEC-209); si no se pueden leer, se piden. La contraseña del administrador de un MySQL existente va en la variable de entorno
PLATAFORMA_MYSQL_ADMIN_CONTRASENA, nunca como argumento.
Base elegida en una instalación nueva (SPEC-INS-001 §5.1): vacía, sigue; con datos de otra aplicación o de otra sucursal, se niega sin cambiar nada;
con datos de esta misma sucursal (mismo código e identificador fiscal), avisa y solo sigue con -ConfirmoBaseConDatos, que no salta las negativas.
Si la base ya tiene datos, se respalda en <carpeta>\respaldos antes de migrar; si la migración falla, se devuelve ese respaldo (DEC-212, N-01).
Autoridad local (DEC-212, N-03): solo admite los nombres de -Direccion, localhost y las IP locales (10/8, 127/8, 172.16/12, 192.168/16) o dadas.
-RenovarAutoridad crea una autoridad nueva (con otros nombres, o para limitar una creada antes de DEC-212); después hay que volver a correr
confiar-pc.ps1 en CADA PC: la autoridad anterior deja de servir.

.DESCRIPTION
Modo de instalación (solo en una instalación nueva; DEC-257 y DEC-258): -Modo 1|2|3. 1 = base limpia; 2 = base limpia con los catálogos del SAT;
3 = base de DEMOSTRACIÓN completa (datos ficticios, incluye los catálogos del SAT; solo sobre base vacía; trae su propia organización: no admite los
datos del negocio). Sin -Modo y con consola, se pregunta; sin consola se detiene (código 2). Al reinstalar o actualizar nunca se pregunta y -Modo se ignora.
Códigos de salida: 0 correcto; 1 falló un paso ya iniciado; 2 uso (parámetros); 3 se niega sin cambiar nada; 4 instalada con aviso (los catálogos del SAT no
se cargaron: el aviso final trae el comando para repetir).

.EXAMPLE
.\instalar.ps1 -SucursalNombre "Matriz" -SucursalCodigo S1 -Direccion "servidor,192.168.1.10" -Organizacion "..." -RazonSocial "..." `
  -IdentificadorFiscal "..." -Moneda MXN -ZonaHoraria America/Mexico_City -PreciosConImpuesto si -PrimeraPcNombre "Caja 1" -PrimeraPcTipo caja
#>
[CmdletBinding()]
param(
    [string]$SucursalNombre = '',
    [string]$SucursalCodigo = '',
    [Parameter(Mandatory)][string]$Direccion,
    [string]$Organizacion = '',
    [string]$RazonSocial = '',
    [string]$IdentificadorFiscal = '',
    [string]$Moneda = '',
    [string]$ZonaHoraria = '',
    [string]$PreciosConImpuesto = '',
    [string]$AdminNombreAcceso = '',
    [string]$AdminNombre = '',
    [string]$PrimeraPcNombre = '',
    [string]$PrimeraPcTipo = '',
    [int]$Puerto = 443,
    [ValidateSet('existente', 'instalar')][string]$Mysql = 'instalar',
    [string]$Carpeta = 'C:\Plataforma',
    [string]$NombreServicio = 'PlataformaSucursal',
    [string]$BaseDatos = 'plataforma',
    [string]$MysqlAnfitrion = '127.0.0.1',
    [int]$MysqlPuerto = 3306,
    [string]$MysqlAdminUsuario = '',
    [string]$MysqlBin = '',
    [string]$MysqlHostUsuario = '',
    [string]$PaqueteMysql = '',
    [switch]$EmitirCodigo,
    # SPEC-INS-001 §5.1: la base ya tiene datos de esta misma sucursal y se quiere instalar sobre ellos.
    [switch]$ConfirmoBaseConDatos,
    # DEC-212 (N-03): reemplazar la autoridad local (las PC tienen que volver a correr confiar-pc.ps1).
    [switch]$RenovarAutoridad,
    # Respaldo programado (SPEC-INS-001 §2.1): destino en OTRA unidad o recurso de red; sin él no se programa respaldo.
    [string]$RespaldoDestino = '',
    [string]$RespaldoHora = '02:00',
    [int]$RespaldoDias = 14,
    # IT-516 (SPEC-SYN-002 §8.5): archivo con la clave PÚBLICA (PEM) con la que se verifican las versiones del central. Sin ella toda versión se
    # rechaza; al reinstalar o actualizar sin el parámetro se conserva la instalada (LEEME, «Clave pública de versiones»).
    [string]$ClavePublicaVersiones = '',
    # Lo usa restaurar.ps1: carga este volcado en la base nueva y no crea la configuración inicial.
    [string]$RestaurarBase = '',
    # DEC-257 y DEC-258: modo de instalación nueva: 1 = base limpia, 2 = base limpia con los catálogos del SAT, 3 = demostración completa (solo sobre
    # base vacía; trae su propia organización y no admite los datos del negocio). Sin -Modo y con consola se pregunta; sin consola se detiene (código 2).
    # (El nombre real es ModoInstalacion porque PowerShell no distingue $Modo de la variable interna $modo; se llama con -Modo por el alias.)
    [Alias('Modo')][string]$ModoInstalacion = '',
    # Solo el modo 3: permite instalar la demo en un equipo que ya tiene otra instalación (no se toca la otra).
    [switch]$JuntoAOtraInstalacion
)
$ErrorActionPreference = 'Stop'
$Paquete = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $Paquete 'lib\comun.ps1')
. (Join-Path $Paquete 'lib\cifrado.ps1')

# DEC-257: -Modo debe ser exactamente 1, 2 o 3 (nada de espacios, ceros a la izquierda ni palabras).
$modoDado = $PSBoundParameters.ContainsKey('ModoInstalacion')
if ($modoDado -and $ModoInstalacion -cnotmatch '^[123]\z') { [Console]::Error.WriteLine("-Modo debe ser 1, 2 o 3 (dado: '$ModoInstalacion')"); exit 2 }
# Los datos del negocio se exigen después de saber el modo: el modo 3 trae su propia organización y no los admite.
function Exigir-Negocio {
    $faltan = @()
    foreach ($par in @('SucursalNombre', 'SucursalCodigo', 'Organizacion', 'RazonSocial', 'IdentificadorFiscal', 'ZonaHoraria', 'PreciosConImpuesto', 'AdminNombreAcceso', 'AdminNombre', 'PrimeraPcNombre', 'PrimeraPcTipo')) {
        if (-not (Get-Variable -Name $par -ValueOnly -Scope Script)) { $faltan += "-$par" }
    }
    if ($faltan.Count -gt 0) { [Console]::Error.WriteLine("Faltan parámetros: $($faltan -join ' ') (use Get-Help)"); exit 2 }
    if ($script:PreciosConImpuesto -cnotin @('si', 'no')) { [Console]::Error.WriteLine("-PreciosConImpuesto debe ser si o no"); exit 2 }
}

# ---------------------------------------------------------------- validaciones (§5)
$esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $esAdmin) { Fallar 'Se necesitan permisos de administrador: abra PowerShell con "Ejecutar como administrador".' }
if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem -or [Environment]::OSVersion.Version.Major -lt 10) {
    Fallar 'Sistema no soportado: este paquete es para Windows 10, Windows Server 2016 o posterior, de 64 bits.'
}
if ($Puerto -lt 1 -or $Puerto -gt 65535) { Fallar '-Puerto no es válido.' }
if ($Moneda -and $Moneda -cnotmatch '^[A-Z]{3}$') { Fallar '-Moneda debe ser un código de tres letras mayúsculas (ISO 4217).' }
if ($NombreServicio -notmatch '^[A-Za-z][A-Za-z0-9]{1,24}$') { Fallar '-NombreServicio: letras y números (2 a 25).' }
if ($BaseDatos -notmatch '^[A-Za-z][A-Za-z0-9_]{0,40}$') { Fallar '-BaseDatos: letras, números y guion bajo.' }
if ($Carpeta -notmatch '^[A-Za-z]:\\[A-Za-z0-9_.\\-]+$' -or $Carpeta -match '\.\.') { Fallar '-Carpeta debe ser una ruta absoluta sin espacios (por ejemplo C:\Plataforma).' }
$Carpeta = $Carpeta.TrimEnd('\')
if ($RespaldoHora -cnotmatch '^([01][0-9]|2[0-3]):[0-5][0-9]$') { Fallar '-RespaldoHora debe ser HH:MM (24 horas).' }
if ($RespaldoDias -lt 1 -or $RespaldoDias -gt 3650) { Fallar '-RespaldoDias debe ser un número de 1 a 3650.' }
if ($RestaurarBase -and -not (Test-Path -LiteralPath $RestaurarBase)) { Fallar "-RestaurarBase: no existe $RestaurarBase" }
$claveVersiones = ''
if ($PSBoundParameters.ContainsKey('ClavePublicaVersiones')) { $claveVersiones = Leer-ClavePublica $ClavePublicaVersiones }
if ($RespaldoDestino) {
    $RespaldoDestino = $RespaldoDestino.TrimEnd('\')
    if ($RespaldoDestino -notmatch '^([A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)' -or $RespaldoDestino -match '\.\.') { Fallar '-RespaldoDestino debe ser una ruta absoluta (unidad o recurso de red).' }
    if ($RespaldoDestino -match '[''"`$;&|<>]') { Fallar '-RespaldoDestino tiene caracteres que no se admiten.' }
}
$IdentificadorFiscal = ($IdentificadorFiscal -replace '\s', '').ToUpperInvariant()
$preciosTxt = 'false'; if ($PreciosConImpuesto -eq 'si') { $preciosTxt = 'true' }
if ($Mysql -eq 'instalar') { $MysqlAnfitrion = '127.0.0.1' }

$nombres = New-Object System.Collections.Generic.List[string]; $ips = New-Object System.Collections.Generic.List[string]
foreach ($d in ($Direccion -split ',')) {
    $d = $d.Trim(); if (-not $d) { continue }
    if ($d -notmatch '^[A-Za-z0-9.:-]+$') { Fallar "-Direccion: '$d' no es un nombre ni una IP." }
    if (Es-Ip $d) { $ips.Add($d) } else { $nombres.Add($d) }
}
if ($nombres.Count + $ips.Count -eq 0) { Fallar '-Direccion está vacía.' }
$hostsVerificacion = @($nombres) + @($ips)
if (-not $nombres.Contains('localhost')) { $nombres.Add('localhost') }
if (-not $ips.Contains('127.0.0.1')) { $ips.Add('127.0.0.1') }
$sanDns = @($nombres | Sort-Object -Unique | ForEach-Object { "DNS:$_" }); $sanIp = @($ips | Sort-Object -Unique | ForEach-Object { "IP:$_" })
$sanTexto = ($sanDns + $sanIp) -join ','

foreach ($f in @('VERSION', 'HUELLA', 'servidor\Plataforma.Anfitrion.Sucursal.exe')) {
    if (-not (Test-Path (Join-Path $Paquete $f))) { Fallar 'Esto no es la carpeta de un paquete del instalador para Windows.' }
}
$version = (Get-Content -LiteralPath (Join-Path $Paquete 'VERSION') -Raw).Trim()
$huella = (Get-Content -LiteralPath (Join-Path $Paquete 'HUELLA') -Raw).Trim()
if ((Huella-Carpeta $Paquete) -ne $huella) { Fallar 'El paquete está alterado o incompleto (la huella no coincide).' }

$sec = Join-Path $Carpeta 'secretos'; $pki = Join-Path $Carpeta 'pki'; $resp = Join-Path $Carpeta 'respaldos'
$servidorExe = Join-Path $Carpeta 'servidor\Plataforma.Anfitrion.Sucursal.exe'
$caCrt = Join-Path $pki 'autoridad-local.crt'; $servicioMysql = "$NombreServicio-mysql"
$appUsuario = 'plataforma_app'   # cuenta de OPERAR: solo datos, tabla por tabla (IT-055); la concede el comando 'migrar'
$migUsuario = 'plataforma_mig'   # cuenta de MIGRAR: dueña de la estructura; solo 'migrar', 'primera-configuracion' y el respaldo
$SID_LOCALSERVICE = 'S-1-5-19'

$versionInstalada = ''; $huellaInstalada = ''
if (Test-Path (Join-Path $Carpeta 'VERSION')) { $versionInstalada = (Get-Content -LiteralPath (Join-Path $Carpeta 'VERSION') -Raw).Trim() }
if (Test-Path (Join-Path $Carpeta 'HUELLA')) { $huellaInstalada = (Get-Content -LiteralPath (Join-Path $Carpeta 'HUELLA') -Raw).Trim() }
if (-not $versionInstalada) { $modo = 'nueva' }
elseif ($versionInstalada -eq $version) {
    if ($huellaInstalada -ne $huella) { Fallar "La versión $version ya está instalada pero con otro contenido. Cambie el número de versión del paquete." }
    $modo = 'igual'
} else { $modo = 'actualizar' }
# IT-155 (A1): una actualización cortada (apagón, reinicio, error al copiar o mover) deja la marca 'actualizacion-en-curso', escrita después del
# respaldo previo y antes de mover nada. Si la versión anotada no es la de destino, no terminó: esta corrida devuelve primero la versión y la
# base anteriores (modo recuperar). Si ya es la de destino, terminó y solo faltó quitar la marca.
$marcaActualizacion = Join-Path $Carpeta 'actualizacion-en-curso'; $respaldoMarca = ''
function Leer-Marca([string]$Clave) {
    foreach ($l in [IO.File]::ReadAllLines($marcaActualizacion)) { if ($l.StartsWith("$Clave=")) { return $l.Substring($Clave.Length + 1) } }
    return ''
}
if (Test-Path -LiteralPath $marcaActualizacion) {
    if ($versionInstalada -and $versionInstalada -eq (Leer-Marca 'DESTINO')) { Remove-Item -LiteralPath $marcaActualizacion -Force }
    else {
        $versionInstalada = Leer-Marca 'PREVIA'; $huellaInstalada = Leer-Marca 'PREVIA_HUELLA'; $respaldoMarca = Leer-Marca 'RESPALDO'
        if (-not $versionInstalada -or -not $respaldoMarca) { Fallar "La marca $marcaActualizacion está incompleta: no se sabe a qué versión volver. Ver LEEME, sección Recuperación." }
        $modo = 'recuperar'
    }
}
# ---------------------------------------------------------------- modo de instalación (DEC-257, DEC-258)
# Solo una instalación NUEVA elige modo, antes de cambiar nada. Reinstalar, actualizar o recuperar nunca preguntan ni cargan la demo.
$modoInst = ''
if ($modo -eq 'nueva') {
    if ($modoDado) { $modoInst = $ModoInstalacion }
    if ($RestaurarBase) {
        # restaurar.ps1 (equipo nuevo desde un respaldo) no lleva modo; instalar-demo.ps1 pasa -Modo 3 con su volcado.
        if ($modoInst -ne '' -and $modoInst -ne '3') { [Console]::Error.WriteLine('-RestaurarBase solo admite -Modo 3 (o ningún modo).'); exit 2 }
        # Con -Modo 3 los datos del negocio los trae el envoltorio de la demo (instalar-demo.ps1 marca PLATAFORMA_DEMO_ENVOLTORIO); a mano, no se admiten.
        if ($modoInst -eq '3' -and -not $env:PLATAFORMA_DEMO_ENVOLTORIO) {
            foreach ($k in @('SucursalNombre', 'SucursalCodigo', 'Organizacion', 'RazonSocial', 'IdentificadorFiscal', 'ZonaHoraria', 'PreciosConImpuesto', 'AdminNombreAcceso', 'AdminNombre', 'Moneda')) {
                if ($PSBoundParameters.ContainsKey($k)) { [Console]::Error.WriteLine("El modo 3 trae su propia organización: no admite -$k (datos del negocio)."); exit 2 }
            }
        }
    } elseif (-not $modoInst) {
        if ([Environment]::UserInteractive -and -not [Console]::IsInputRedirected -and -not [Console]::IsOutputRedirected) {
            while (-not $modoInst) {
                Write-Host 'Modo de instalación:'
                Write-Host '  1) Base limpia'
                Write-Host '  2) Base limpia con los catálogos del SAT'
                Write-Host '  3) Base de DEMOSTRACIÓN completa (datos ficticios; incluye los catálogos del SAT)'
                $respuesta = Read-Host 'Elija 1, 2 o 3'
                if ($null -eq $respuesta) { [Console]::Error.WriteLine('Entrada cerrada: no se cambió nada.'); exit 3 }
                if ($respuesta -cmatch '^[123]\z') { $modoInst = $respuesta } else { [Console]::Error.WriteLine('Respuesta no válida: escriba solo 1, 2 o 3.') }
            }
        } else {
            [Console]::Error.WriteLine('Indique -Modo 1|2|3 (no hay consola para preguntar).'); exit 2
        }
    }
} elseif ($modoDado) {
    Write-Host 'AVISO: -Modo se ignora al reinstalar o actualizar: no se pregunta el modo ni se carga la demo.'
}
if ($modoInst -eq '3' -and -not $RestaurarBase) {
    # Modo 3: la demo completa la instala instalar-demo (misma lógica y mismas negativas, §7 de SPEC-DEMO-001). No admite datos del negocio.
    $comunes = @([System.Management.Automation.PSCmdlet]::CommonParameters) + @([System.Management.Automation.PSCmdlet]::OptionalCommonParameters)
    $negocio = @('SucursalNombre', 'SucursalCodigo', 'Organizacion', 'RazonSocial', 'IdentificadorFiscal', 'ZonaHoraria', 'PreciosConImpuesto', 'AdminNombreAcceso', 'AdminNombre', 'Moneda')
    $permitidos = @('Direccion', 'Puerto', 'Carpeta', 'NombreServicio', 'BaseDatos', 'MysqlPuerto', 'PrimeraPcNombre', 'PrimeraPcTipo', 'JuntoAOtraInstalacion', 'ModoInstalacion')
    $paraDemo = @{}
    foreach ($k in $PSBoundParameters.Keys) {
        if ($comunes -contains $k) { continue }
        if ($negocio -contains $k) { [Console]::Error.WriteLine("El modo 3 trae su propia organización: no admite -$k (datos del negocio)."); exit 2 }
        if ($permitidos -notcontains $k) { [Console]::Error.WriteLine("El modo 3 no admite -$k."); exit 2 }
        if ($k -ne 'ModoInstalacion') { $paraDemo[$k] = $PSBoundParameters[$k] }
    }
    $demoInstalar = Join-Path $Paquete 'demo\instalar-demo.ps1'
    if (-not (Test-Path -LiteralPath $demoInstalar) -or -not (Test-Path -LiteralPath (Join-Path $Paquete 'demo\demo.sql.gz'))) {
        [Console]::Error.WriteLine('ERROR: este paquete no trae la demo (carpeta demo\). No se cambió nada.'); exit 3
    }
    $global:LASTEXITCODE = 0
    & $demoInstalar @paraDemo
    exit $LASTEXITCODE
}
Exigir-Negocio
$script:baseVaciaVerificada = $false; $script:satFallo = $false; $script:satDestino = ''

# IT-155 (A6): al reinstalar, actualizar o recuperar, la base y su MySQL deben ser los guardados por la instalación. Un parámetro omitido toma su
# valor de omisión y, si no es el guardado, se prepararía otra base (vacía) con la misma carpeta. Se niega antes de cambiar nada.
$parametrosGuardados = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
if ($modo -ne 'nueva' -and (Test-Path -LiteralPath $parametrosGuardados)) {
    $guardados = @{}
    foreach ($l in [IO.File]::ReadAllLines($parametrosGuardados)) { $i = $l.IndexOf('='); if ($i -gt 0) { $guardados[$l.Substring(0, $i)] = $l.Substring($i + 1) } }
    foreach ($c in @(@('BASE', '-BaseDatos', $BaseDatos), @('MYSQL_MODO', '-Mysql', $Mysql), @('MYSQL_ANF', '-MysqlAnfitrion', $MysqlAnfitrion),
                     @('MYSQL_PUERTO', '-MysqlPuerto', "$MysqlPuerto"), @('SERVICIO', '-NombreServicio', $NombreServicio))) {
        $g = $guardados[$c[0]]
        if ($g -and $g -ne $c[2]) { Fallar "$($c[1]) vale '$($c[2])' (dado u omitido) pero esta instalación usa '$g' ($parametrosGuardados). Repita con $($c[1]) $g; no se cambió nada." }
    }
}
# DEC-209 (R5): al reinstalar, actualizar o recuperar se conservan el puerto y las opciones de respaldo instalados; antes de cambiar nada.
if ($modo -ne 'nueva') {
    $instaladas = Conservar-Opciones $parametrosGuardados $PSBoundParameters @{ Puerto = $Puerto; Destino = $RespaldoDestino; Hora = $RespaldoHora; Dias = $RespaldoDias }
    if ($instaladas.Faltan) { Fallar "DEC-209 (R5): no se pueden leer las opciones instaladas ($parametrosGuardados). Repita dando: $($instaladas.Faltan)$($instaladas.Nota). No se cambió nada." }
    $Puerto = $instaladas.Puerto; $RespaldoDestino = $instaladas.Destino.TrimEnd('\'); $RespaldoHora = $instaladas.Hora; $RespaldoDias = $instaladas.Dias
}
# ¿La versión instalada era de una sola cuenta? Sin migrar.env lo era; pero esta ejecución crea migrar.env, y si la actualización falla y se restaura, el
# archivo se queda. Por eso, antes de crearlo se deja la marca secretos\una-cuenta, que se conserva al restaurar y se borra solo cuando una
# actualización (o la misma versión) termina bien. Era de una sola cuenta si no hay migrar.env o si existe la marca. Una instalación nueva nunca la deja.
$unaCuentaMarca = Join-Path $Carpeta 'secretos\una-cuenta'
$eraUnaCuenta = $false
if ($modo -eq 'actualizar') {
    if (-not (Test-Path -LiteralPath (Join-Path $Carpeta 'secretos\migrar.env'))) {
        if (Test-Path -LiteralPath (Join-Path $Carpeta 'secretos') -PathType Container) { [IO.File]::WriteAllText($unaCuentaMarca, '1') }
        $eraUnaCuenta = $true
    } elseif (Test-Path -LiteralPath $unaCuentaMarca) { $eraUnaCuenta = $true }
} elseif ($modo -eq 'recuperar') {
    # La marca una-cuenta se escribió antes de crear migrar.env y solo la borra una actualización que termina bien.
    if ((Test-Path -LiteralPath $unaCuentaMarca) -or -not (Test-Path -LiteralPath (Join-Path $Carpeta 'secretos\migrar.env'))) { $eraUnaCuenta = $true }
}

# DEC-143: el prefijo de los folios lleva el código de la sucursal (S1V-000001), así que un código NUEVO mide 7 letras o números como máximo.
# Una instalación anterior conserva el suyo aunque sea más largo: el servidor le crea las series que falten sin renumerar nada.
# IT-155 (A4): restaurar (-RestaurarBase) reinstala una sucursal que ya existía con el código de su respaldo, aunque sea más largo.
if ($modo -eq 'nueva' -and -not $RestaurarBase -and $SucursalCodigo -cnotmatch '^[A-Za-z0-9]{1,7}$') { Fallar '-SucursalCodigo: de 1 a 7 letras o números, sin espacios ni signos (el prefijo de los folios lo lleva).' }

# Destino del respaldo (SPEC-INS-001 §2.1): debe existir, admitir escritura y estar en OTRO volumen que los datos.
# Un destino conservado (omitido al actualizar) que hoy no cumple no detiene la actualización ni la recuperación: se conserva y se avisa; el respaldo
# diario lo rechaza mientras siga así.
function Rechazar-Destino([string]$Mensaje) {
    if ($modo -eq 'nueva' -or $parametrosDados.ContainsKey('RespaldoDestino')) { Fallar $Mensaje }
    Write-Warning "$Mensaje Se conserva el destino instalado; corríjalo, porque el respaldo programado fallará."
}
$parametrosDados = $PSBoundParameters
if ($RespaldoDestino) {
    if (-not (Test-Path -LiteralPath $RespaldoDestino -PathType Container)) { Rechazar-Destino "-RespaldoDestino: $RespaldoDestino no existe. Conecte primero el disco o el recurso de red." }
    else {
        $prueba = Join-Path $RespaldoDestino ('.escritura-' + [Guid]::NewGuid().ToString('N'))
        $escribible = $true
        try { [IO.File]::WriteAllText($prueba, 'x'); Remove-Item -LiteralPath $prueba -Force } catch { $escribible = $false }
        if (-not $escribible) { Rechazar-Destino "-RespaldoDestino: no se puede escribir en $RespaldoDestino." }
        elseif (Mismo-Volumen $RespaldoDestino $Carpeta) {
            Rechazar-Destino "-RespaldoDestino: $RespaldoDestino está en el mismo volumen que los datos ($Carpeta). Un respaldo ahí no protege contra la falla del disco: use otra unidad, un disco externo o un recurso de red (DEC-121)."
        }
    }
}

$servicioActual = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
if ((Puerto-Ocupado $Puerto) -and -not ($servicioActual -and $servicioActual.Status -eq 'Running')) {
    Fallar "El puerto $Puerto está ocupado por otro programa. Elija otro con -Puerto."
}

# Autoridad local (DEC-212, N-03): si ya existe y no admite alguna dirección dada, se niega antes de cambiar nada. Nunca se reemplaza sola.
$nombresCa = Join-Path $pki 'autoridad-local.nombres'
if (-not $RenovarAutoridad -and (Test-Path -LiteralPath $caCrt) -and (Test-Path -LiteralPath $nombresCa)) {
    $faltanCa = @(Autoridad-NoAdmite $nombresCa @($hostsVerificacion))
    if ($faltanCa.Count -gt 0) {
        Fallar "N-03 (DEC-212): la autoridad local de esta instalación no admite $($faltanCa -join ' ') (admite: $(([IO.File]::ReadAllLines($nombresCa)) -join ' ')). No se cambió nada. Use las direcciones de siempre o repita con -RenovarAutoridad; con él hay que volver a correr confiar-pc.ps1 en cada PC (ver LEEME, «Autoridad local y sus nombres»)."
    }
}

# ---------------------------------------------------------------- base elegida en una instalación nueva (SPEC-INS-001 §5.1, D-23)
# Restaurar ya exige base vacía; actualizar y reinstalar (con la configuración guardada de esta carpeta para esa base y sucursal) no cambian.
$comprobarBase = $false; $destinoConocido = $false
if ($modo -eq 'nueva' -and (-not $RestaurarBase -or $modoInst -eq '3')) {   # el modo 3 (demo) también comprueba que la base esté vacía
    $comprobarBase = $true
    $g = Leer-Guardados $parametrosGuardados
    if (Destino-Guardado $g $BaseDatos $Mysql $MysqlAnfitrion $MysqlPuerto) {
        $destinoConocido = $true
        # El modo 3 (demo) nunca se salta la comprobación de base vacía.
        if ($modoInst -ne '3' -and (Sucursal-Guardada $g $SucursalCodigo $IdentificadorFiscal)) { $comprobarBase = $false }
    }
}
function Comprobar-BaseElegida([string]$Cnf, [string]$Cliente, [string]$Temporal) {  # sigue o termina con la negativa; no cambia nada
    $sinCambios = 'No se cambió nada en la base ni en sus cuentas.'
    $estado = Clasificar-Base $Cnf $Cliente $BaseDatos $SucursalCodigo $IdentificadorFiscal $Temporal
    # Estructura sin sucursales: solo es propia si es el resto de una instalación de esta carpeta sobre esta base que falló a medias.
    if ($estado -eq 'sin_sucursal') { if ($destinoConocido) { $estado = 'vacia' } else { $estado = 'otra_sucursal' } }
    # DEC-257: el modo 3 (demo) solo va sobre base vacía; cualquier otra cosa se niega con código 3 sin cambiar nada.
    if ($modoInst -eq '3' -and $estado -ne 'vacia') {
        Escribir-Registro "ERROR: modo 3: la base '$BaseDatos' no está vacía (estado: $estado)"
        [Console]::Error.WriteLine("ERROR: el modo 3 (demostración) solo se instala sobre una base vacía y la base '$BaseDatos' tiene datos (o no se pudo comprobar). $sinCambios"); exit 3
    }
    switch ($estado) {
        'vacia' { }
        'ajena' { Fallar "SPEC-INS-001 §5.1: la base '$BaseDatos' tiene datos de otra aplicación; no se instala sobre ella. $sinCambios Elija una base vacía con -BaseDatos." }
        'otra_sucursal' { Fallar "SPEC-INS-001 §5.1: la base '$BaseDatos' tiene datos de otra sucursal (no coinciden el código '$SucursalCodigo' y el identificador fiscal); no se instala sobre ella. $sinCambios Elija una base vacía con -BaseDatos." }
        'misma_sucursal' {
            if (-not $ConfirmoBaseConDatos) { Fallar "SPEC-INS-001 §5.1: la base '$BaseDatos' ya tiene datos de esta sucursal (código '$SucursalCodigo' y mismo identificador fiscal). $sinCambios Si es la base correcta, repita con -ConfirmoBaseConDatos." }
            Info "AVISO: la base '$BaseDatos' ya tiene datos de esta sucursal; se instala sobre ellos porque se dio -ConfirmoBaseConDatos."
        }
        default { Fallar "SPEC-INS-001 §5.1: no se pudo comprobar qué tiene la base '$BaseDatos' (error de conexión o una cuenta sin permiso para ver todo su contenido). $sinCambios Use una cuenta administradora: -MysqlAdminUsuario y PLATAFORMA_MYSQL_ADMIN_CONTRASENA." }
    }
}
function Buscar-Mysql([string]$Programa) {
    if ($MysqlBin) { $r = Join-Path $MysqlBin $Programa; if (Test-Path $r) { return $r } }
    $c = Get-Command $Programa -ErrorAction SilentlyContinue
    if ($c) { return $c.Source }
    return $null
}
# En un MySQL existente se comprueba aquí, antes de crear nada. El que instala este guion se comprueba al arrancarlo, antes de preparar la base.
if ($comprobarBase -and $Mysql -eq 'existente') {
    $cliente = Buscar-Mysql 'mysql.exe'
    if (-not $cliente) { Fallar 'Faltan mysql.exe y mysqldump.exe (cliente de MySQL 8.4): agréguelos al PATH o use -MysqlBin.' }
    $migGuardada = Join-Path $sec 'mysql-migracion.clave.dpapi'
    if ($MysqlAdminUsuario -and $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA) { $usuarioClase = $MysqlAdminUsuario; $claveClase = $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA }
    elseif (Test-Path -LiteralPath $migGuardada) { $usuarioClase = $migUsuario; $claveClase = Leer-Protegido $migGuardada }
    else { Fallar "SPEC-INS-001 §5.1: para comprobar qué tiene la base '$BaseDatos' antes de instalar use -MysqlAdminUsuario y la variable PLATAFORMA_MYSQL_ADMIN_CONTRASENA (no se guarda). No se cambió nada." }
    $tmpClase = Join-Path ([IO.Path]::GetTempPath()) ("plataforma-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmpClase | Out-Null
    try {
        Proteger-Ruta $tmpClase @() 'F'
        $cnfClase = Join-Path $tmpClase 'clase.cnf'
        [IO.File]::WriteAllText($cnfClase, "[client]`nhost=$MysqlAnfitrion`nport=$MysqlPuerto`nuser=$usuarioClase`npassword=$claveClase`n")
        Comprobar-BaseElegida $cnfClase $cliente $tmpClase
    } finally { Remove-Item -Recurse -Force -LiteralPath $tmpClase -ErrorAction SilentlyContinue }
}

foreach ($d in @($Carpeta, $sec, $pki, $resp, (Join-Path $Carpeta 'registro'), (Join-Path $Carpeta 'datos'), (Join-Path $Carpeta 'archivos'), (Join-Path $Carpeta 'enlace'))) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null }
}
# DEC-212 (N-02): la carpeta raíz corta la herencia de permisos de la unidad (que puede dar escritura a todos los usuarios): solo SYSTEM y
# Administradores con control total y la cuenta del servicio con lectura. Programas, base y registro la heredan; secretos y respaldos se
# protegen aparte, y datos y archivos agregan la escritura de la cuenta del servicio.
Proteger-Ruta $Carpeta @($SID_LOCALSERVICE) 'RX'
$script:ArchivoRegistro = Join-Path $Carpeta 'registro\instalacion.log'
Info "Instalación $modo de la versión $version en $Carpeta (servicio $NombreServicio)"
Proteger-Ruta $sec @() 'F'; Proteger-Ruta $resp @() 'F'
# Los archivos adjuntos (core_archivo) viven fuera de "servidor", que cambia en cada actualización; el respaldo los incluye.
# IT-726: SIN /T. LocalService ya escribe en "archivos" y podría plantar una unión o un enlace simbólico en cualquier nivel; icacls /T, que corre
# como administrador, lo seguiría y daría Modify sobre el destino (secretos, pki, respaldos, sistema). Con la concesión solo en la raíz, Windows
# propaga la entrada heredable (OI)(CI) a los hijos normales y no atraviesa puntos de reanálisis. Enlaces duros: SUPOSICIÓN PENDIENTE DE VERIFICAR (no es un hecho): se cree que crear uno exige
# escritura de atributos sobre el archivo destino, que LocalService no tiene en las rutas protegidas; falta comprobarlo en Windows Server 2016.
$r = Invoke-Nativo 'icacls.exe' @((Join-Path $Carpeta 'archivos'), '/grant', "*${SID_LOCALSERVICE}:(OI)(CI)M", '/C', '/Q')
# IT-725: la llave privada del enlace con el central vive en <carpeta>\enlace, fuera de "servidor" (que cada actualización mueve a "previa"). Misma
# protección que los secretos (SYSTEM y Administradores; DEC-212, N-02) y solo lectura de la cuenta del servicio (la escribe comando.ps1, como administrador). Actualizar y volver atrás no la tocan;
# -BorrarTodo la borra con la carpeta. El respaldo no la incluye todavía (pendiente anotado en el LEEME).
$carpetaLlaveEnlace = Join-Path $Carpeta 'enlace'
$archivoLlaveEnlace = Join-Path $carpetaLlaveEnlace 'enlace-central.key'
# La llave la escribe comando.ps1 (corre como el administrador que lo llama): LocalService solo necesita LEERLA, así que no tiene escritura en la carpeta
# (con Modify podría vaciarla y volverla una unión a otra ruta, que icacls seguiría al correr como SYSTEM). Se niega ante cualquier enlace.
# (Negar-SiEsEnlace vive en lib\comun.ps1 desde IT-728.)
Negar-SiEsEnlace $carpetaLlaveEnlace
Proteger-Ruta $carpetaLlaveEnlace @($SID_LOCALSERVICE) 'RX'
# Instalación anterior a IT-725: si la llave quedó en la ruta vieja, pasa a la nueva ANTES de que la actualización mueva "servidor" a "previa".
$llaveEnlaceVieja = Join-Path $Carpeta 'servidor\datos\enlace-central.key'
Negar-SiEsEnlace $llaveEnlaceVieja
Negar-SiEsEnlace $archivoLlaveEnlace
if (Test-Path -LiteralPath $llaveEnlaceVieja) {
    if (-not (Test-Path -LiteralPath $archivoLlaveEnlace)) { Copy-Item -LiteralPath $llaveEnlaceVieja -Destination $archivoLlaveEnlace }   # hereda la ACL de la carpeta
    Remove-Item -LiteralPath $llaveEnlaceVieja -Force
}

# ---------------------------------------------------------------- secretos (DPAPI de la máquina; nunca en el paquete)
$appClave = Obtener-Secreto $sec 'mysql-aplicacion.clave' 32
$migClave = Obtener-Secreto $sec 'mysql-migracion.clave' 32
$pfxClave = Obtener-Secreto $sec 'certificado.clave' 32

# Llave maestra de los secretos que viven cifrados en la base (SPEC-FIS-001 §6.1 punto 14, C3): 32 bytes al azar, en Base64 y protegidos con DPAPI. Además de SYSTEM y Administradores, solo la
# lee la cuenta del servicio. Nunca se reemplaza: sin la anterior, lo cifrado ya no abre. Entra en el respaldo cifrado como los demás secretos.
$llaveMaestra = Join-Path $sec 'datos-protegidos.clave.dpapi'
if (-not (Test-Path -LiteralPath $llaveMaestra)) {
    $azar = New-Object byte[] 32
    $generador = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $generador.GetBytes($azar); $generador.Dispose()
    Guardar-Protegido $llaveMaestra ([Convert]::ToBase64String($azar))
    [Array]::Clear($azar, 0, $azar.Length)
}
Proteger-Ruta $llaveMaestra @($SID_LOCALSERVICE) 'R'

# ---------------------------------------------------------------- MySQL
$tmpMysql = Join-Path ([IO.Path]::GetTempPath()) ("plataforma-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmpMysql | Out-Null
Proteger-Ruta $tmpMysql @() 'F'
$cnfApp = Join-Path $tmpMysql 'aplicacion.cnf'; $cnfMig = Join-Path $tmpMysql 'migracion.cnf'; $cnfAdmin = Join-Path $tmpMysql 'admin.cnf'
$clienteMysql = $null; $dumpMysql = $null
function Escribir-Cnf([string]$Ruta, [string]$Anfitrion, [int]$PuertoMysql, [string]$Usuario, [string]$Clave) {
    [IO.File]::WriteAllText($Ruta, "[client]`nhost=$Anfitrion`nport=$PuertoMysql`nuser=$Usuario`npassword=$Clave`n")
}
Escribir-Cnf $cnfApp $MysqlAnfitrion $MysqlPuerto $appUsuario $appClave
Escribir-Cnf $cnfMig $MysqlAnfitrion $MysqlPuerto $migUsuario $migClave

# Ejecuta SQL (de un archivo temporal UTF-8 sin BOM) con el cliente: devuelve Codigo y Salida. $Cnf es el archivo de credenciales.
function Invoke-Sql([string]$Cnf, [string]$Sql, [string]$Base) {
    $archivo = Join-Path $tmpMysql ("q" + [Guid]::NewGuid().ToString('N') + '.sql')
    [IO.File]::WriteAllText($archivo, $Sql, (New-Object System.Text.UTF8Encoding($false)))
    $a = @("--defaults-extra-file=$Cnf", '--default-character-set=utf8mb4', '-N')
    if ($Base) { $a += $Base }
    $a += @('-e', ('source ' + $archivo.Replace('\', '/')))
    $r = Invoke-Nativo $clienteMysql $a
    Remove-Item -LiteralPath $archivo -Force
    return $r
}

# IT-739: lista de privilegios requeridos del servicio, sin SeImpersonatePrivilege (LocalService la trae y con ella un servicio comprometido suele llegar a SYSTEM).
# Se fija en cada corrida (repetible). Si falla, la instalación falla: no se sigue con privilegios de más. Devuelve $true si la lista cambió: el proceso en
# marcha conserva su token anterior, así que quien llama debe reiniciar el servicio para que el token pierda SeImpersonatePrivilege de verdad.
$script:privMysqlCambio = $false
$PRIVILEGIOS_SERVICIO = 'SeChangeNotifyPrivilege/SeCreateGlobalPrivilege'
function Privilegios-Del-Servicio([string]$Servicio) {
    $r = Invoke-Nativo 'sc.exe' @('qprivs', $Servicio)
    if ($r.Codigo -ne 0) { Fallar "No se pudo leer la lista de privilegios del servicio ${Servicio}: $($r.Salida)" }
    return (@([regex]::Matches($r.Salida, 'Se\w+Privilege') | ForEach-Object { $_.Value } | Sort-Object) -join ',')
}
function Fijar-Privilegios([string]$Servicio) {
    $esperada = (@($PRIVILEGIOS_SERVICIO -split '/') | Sort-Object) -join ','
    if ((Privilegios-Del-Servicio $Servicio) -ceq $esperada) { return $false }
    $r = Invoke-Nativo 'sc.exe' @('privs', $Servicio, $PRIVILEGIOS_SERVICIO)
    if ($r.Codigo -ne 0) { Fallar "No se pudo fijar la lista de privilegios del servicio ${Servicio}: $($r.Salida)" }
    if ((Privilegios-Del-Servicio $Servicio) -cne $esperada) { Fallar "La lista de privilegios del servicio $Servicio no quedó como se fijó." }
    return $true
}
function Instalar-MysqlLocal {
    $mdir = Join-Path $Carpeta 'mysql'; $ddir = Join-Path $Carpeta 'datos\mysql'
    $claveRoot = Obtener-Secreto $sec 'mysql-administrador.clave' 32
    if (-not (Test-Path (Join-Path $mdir 'bin\mysqld.exe'))) {
        $d = Leer-Descarga (Join-Path $Paquete 'descargas.txt') 'mysql-windows'
        if ($PaqueteMysql) { $origen = $PaqueteMysql; if (-not (Test-Path $origen)) { Fallar "No existe $PaqueteMysql" } }
        else {
            $dir = Join-Path $Carpeta 'descargas'; if (-not (Test-Path $dir)) { New-Item -ItemType Directory $dir | Out-Null }
            $origen = Join-Path $dir $d.Archivo
            if (-not (Test-Path $origen)) {
                Info "Descargando MySQL ($($d.Archivo))..."
                $bajado = $false
                for ($intento = 1; $intento -le 4 -and -not $bajado; $intento++) {
                    try { $ProgressPreference = 'SilentlyContinue'; Invoke-WebRequest -Uri $d.Url -OutFile "$origen.parcial" -UseBasicParsing; $bajado = $true }
                    catch { Start-Sleep -Seconds (5 * $intento) }
                }
                if (-not $bajado) { Fallar "No se pudo descargar MySQL. Sin internet, use -PaqueteMysql con el archivo $($d.Archivo)." }
                Move-Item "$origen.parcial" $origen
            }
        }
        Verificar-Suma $origen $d.Suma
        Info "Instalando MySQL en $mdir"
        $tmpZip = Join-Path $Carpeta 'mysql.parcial'
        if (Test-Path $tmpZip) { Remove-Item -Recurse -Force $tmpZip }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($origen, $tmpZip)
        $interna = Get-ChildItem -LiteralPath $tmpZip -Directory | Select-Object -First 1
        Move-Item -LiteralPath $interna.FullName -Destination $mdir
        Remove-Item -Recurse -Force $tmpZip
    }
    if (-not (Test-Path (Join-Path $env:SystemRoot 'System32\vcruntime140.dll'))) {
        Fallar 'A MySQL le falta el Visual C++ Redistributable 2015-2022 (x64) de Microsoft. Instálelo y vuelva a correr el instalador.'
    }
    $cnf = "[mysqld]`nbasedir=$($mdir.Replace('\','/'))`ndatadir=$($ddir.Replace('\','/'))`nport=$MysqlPuerto`nbind-address=127.0.0.1`nmysqlx=OFF`ncharacter-set-server=utf8mb4`nlog-error=$((Join-Path $Carpeta 'datos\mysql-error.log').Replace('\','/'))`n"
    [void](Escribir-SiCambia (Join-Path $mdir 'my.ini') $cnf)
    # IN-4: la marca existe desde antes de inicializar hasta que la cuenta administradora queda protegida. Mientras existe, la base de la
    # plataforma no se ha creado: si una corrida se cortó en ese tramo, la carpeta de datos (a medias o sin proteger) se rehace.
    $nuevo = $false
    $pendiente = Join-Path $Carpeta 'datos\mysql-sin-proteger'
    if (Test-Path -LiteralPath $pendiente) {
        # Revisión de IT-242: con la marca, la base de la plataforma aún no se creó. Si su carpeta ya existe, la marca no es de confiar: no se borra nada.
        if (Test-Path -LiteralPath (Join-Path $ddir $BaseDatos)) { Fallar "IN-4: está la marca $pendiente pero MySQL ya tiene la base '$BaseDatos' ($ddir\$BaseDatos); no se rehace su carpeta de datos ni se borra nada. Ver LEEME, Recuperación." }
        Info 'IN-4: una corrida anterior no terminó de inicializar MySQL; se rehace su carpeta de datos, que aún no tiene datos.'
        $s = Get-Service -Name $servicioMysql -ErrorAction SilentlyContinue
        if ($s -and $s.Status -ne 'Stopped') { Stop-Service -Name $servicioMysql -Force }
        # El proceso puede tardar en soltar sus archivos después de que el servicio se da por detenido.
        # IT-728: "datos" es escribible por LocalService (MySQL): si $ddir es una unión o enlace, se niega sin borrar; el borrado no entra en uniones anidadas.
        Negar-SiEsEnlace $ddir
        for ($i = 1; (Existe-Ruta $ddir); $i++) {
            try { Borrar-SinSeguirEnlaces $ddir }
            catch { if ($i -ge 30) { Fallar "IN-4: no se pudo rehacer la carpeta de datos de MySQL: $($_.Exception.Message)" }; Start-Sleep -Seconds 1 }
        }
    }
    if (-not (Test-Path (Join-Path $ddir 'mysql'))) {
        Info 'Inicializando la base de datos de MySQL'
        Negar-SiEsEnlace $ddir   # IT-728: antes de escribir la marca o de borrar nada
        Borrar-SinSeguirEnlaces $pendiente   # IT-728: la marca puede ser un enlace (simbólico o duro) plantado por el servicio; se quita el nombre, no se escribe a través de él
        # CreateNew: si el servicio replantó el nombre tras quitarlo, falla en vez de escribir a través de un enlace.
        $fsMarca = [IO.File]::Open($pendiente, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $bm = [Text.Encoding]::ASCII.GetBytes("1`n"); $fsMarca.Write($bm, 0, $bm.Length) } finally { $fsMarca.Dispose() }
        Borrar-SinSeguirEnlaces $ddir
        $r = Invoke-Nativo (Join-Path $mdir 'bin\mysqld.exe') @("--defaults-file=$(Join-Path $mdir 'my.ini')", '--initialize-insecure', '--console')
        if ($r.Codigo -ne 0) { Fallar "No se pudo inicializar MySQL: $($r.Salida)" }
        $nuevo = $true
    }
    $svc = Get-Service -Name $servicioMysql -ErrorAction SilentlyContinue
    if (-not $svc) {
        $r = Invoke-Nativo (Join-Path $mdir 'bin\mysqld.exe') @('--install', $servicioMysql, "--defaults-file=$(Join-Path $mdir 'my.ini')", '--local-service')
        if ($r.Codigo -ne 0) { Fallar "No se pudo registrar el servicio de MySQL: $($r.Salida)" }
    }
    # IT-726: SIN /T en "datos" (MySQL corre como LocalService y puede plantar uniones ahí; ver el comentario de "archivos"). La entrada heredable se propaga sola.
    $r = Invoke-Nativo 'icacls.exe' @((Join-Path $Carpeta 'datos'), '/grant', "*${SID_LOCALSERVICE}:(OI)(CI)M", '/C', '/Q')
    # IT-726: "mysql" (programas) solo da lectura y ejecución a LocalService (hereda RX de la carpeta raíz): no puede plantar enlaces ahí, así que /T es seguro.
    $r = Invoke-Nativo 'icacls.exe' @($mdir, '/grant', "*${SID_LOCALSERVICE}:(OI)(CI)RX", '/T', '/C', '/Q')
    Set-Service -Name $servicioMysql -StartupType Automatic
    if ((Get-Service -Name $servicioMysql).Status -ne 'Running') { Start-Service -Name $servicioMysql }
    $script:clienteMysql = Join-Path $mdir 'bin\mysql.exe'; $script:dumpMysql = Join-Path $mdir 'bin\mysqldump.exe'
    $script:cnfAdminLocal = $claveRoot
    $listo = $false
    for ($i = 0; $i -lt 90 -and -not $listo; $i++) {
        $r = Invoke-Nativo (Join-Path $mdir 'bin\mysqladmin.exe') @('-h', '127.0.0.1', '-P', "$MysqlPuerto", '-uroot', 'ping')
        if ($r.Salida -match 'alive|Access denied') { $listo = $true } else { Start-Sleep -Seconds 1 }
    }
    if (-not $listo) { Fallar 'MySQL no arrancó (ver datos\mysql-error.log).' }
    if ($nuevo) {
        # La contraseña va en un archivo de credenciales, nunca como argumento (se vería en la lista de procesos).
        $cnfRootVacio = Join-Path $tmpMysql 'root-inicial.cnf'
        Escribir-Cnf $cnfRootVacio '127.0.0.1' $MysqlPuerto 'root' ''
        $r = Invoke-Sql $cnfRootVacio "ALTER USER 'root'@'localhost' IDENTIFIED BY '$claveRoot';" ''
        if ($r.Codigo -ne 0) { Fallar "No se pudo proteger la cuenta administradora de MySQL: $($r.Salida)" }
        Remove-Item -LiteralPath $pendiente -Force -ErrorAction Stop
    }
    Escribir-Cnf $cnfAdmin '127.0.0.1' $MysqlPuerto 'root' $claveRoot
}

# IT-1300: marca de instalación inicial incompleta. Va en la raíz de la instalación, donde la cuenta del servicio solo lee.
$marcaIncompleta = Join-Path $Carpeta 'instalacion-incompleta'
$identidadBase = Identidad-Base $MysqlAnfitrion $MysqlPuerto $BaseDatos

function Preparar-Base {
    $r = Invoke-Sql $cnfMig 'SELECT 1' $BaseDatos
    if ($r.Codigo -eq 0) { Info "La base '$BaseDatos' y sus dos cuentas ya existen."; return }
    if ($Mysql -eq 'existente') {
        if (-not $MysqlAdminUsuario -or -not $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA) {
            Fallar 'Para preparar la base y sus dos cuentas (operar y migrar) en un MySQL existente, o para pasar una instalación de una sola cuenta a dos, use -MysqlAdminUsuario y la variable PLATAFORMA_MYSQL_ADMIN_CONTRASENA (solo esta vez; no se guarda).'
        }
        Escribir-Cnf $cnfAdmin $MysqlAnfitrion $MysqlPuerto $MysqlAdminUsuario $env:PLATAFORMA_MYSQL_ADMIN_CONTRASENA
    }
    $v = Invoke-Sql $cnfAdmin 'SELECT VERSION()' ''
    if ($v.Codigo -ne 0) { Fallar "No se pudo conectar a MySQL como administrador: $($v.Salida)" }
    if ($v.Salida -notmatch '^8\.4\.') { Fallar "Se necesita MySQL 8.4; el servidor responde $($v.Salida)." }
    $enPermisos = Base-EnPermisos $cnfAdmin $clienteMysql $BaseDatos $tmpMysql
    if (-not $enPermisos) { Fallar 'IN-5: no se pudo leer partial_revokes de este MySQL; no se cambió nada.' }
    # IN-5: una cuenta de operar que ya existía (instalación de una sola cuenta) pasa lo que tiene al nombre escapado; una cuenta nueva no tiene nada.
    $trasladar = ''
    if ($enPermisos -cne $BaseDatos -and (Invoke-Sql $cnfApp 'SELECT 1' '').Codigo -eq 0) {
        $trasladar = Permisos-SinEscapar $cnfApp $clienteMysql $BaseDatos $tmpMysql
        if ($null -eq $trasladar) { Fallar 'IN-5: no se pudieron leer los privilegios de la cuenta de operar; no se cambió nada.' }
    }
    Info "Creando la base '$BaseDatos' y las cuentas '$appUsuario' (operar) y '$migUsuario' (migrar)"
    $sql = "CREATE DATABASE IF NOT EXISTS ``$BaseDatos`` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;`n"
    $origenes = @('localhost', '127.0.0.1'); if ($MysqlHostUsuario) { $origenes = @($MysqlHostUsuario -split '\s+') }
    # IT-093: a una cuenta que ya existe no se le cambia la contraseña (puede ser de otra sucursal en el mismo MySQL). Se comprueba antes de crear nada.
    $lista = ($origenes | ForEach-Object { "'" + $_.Replace("'", "''") + "'" }) -join ','
    foreach ($par in @(@($appUsuario, $cnfApp), @($migUsuario, $cnfMig))) {
        $r = Invoke-Sql $cnfAdmin "SELECT COUNT(*) FROM mysql.user WHERE User='$($par[0])' AND Host IN ($lista)" ''
        if ($r.Codigo -ne 0) { Fallar "IT-093: no se pudo comprobar si la cuenta '$($par[0])' ya existe; no se cambió nada en MySQL." }
        if ("$($r.Salida)".Trim() -ne '0') {
            $e = Invoke-Sql $par[1] 'SELECT 1' ''
            if ($e.Codigo -ne 0) { Fallar "IT-093: la cuenta '$($par[0])' ya existe en este MySQL y su contraseña no es la de esta instalación. No se cambió ni la cuenta ni la base. Ver LEEME, Recuperación." }
        }
    }
    # IT-1300: en una instalación nueva la base se crea aparte, sin IF NOT EXISTS, y solo así lleva la marca. Si ya existía, sigue sin marca y no se
    # recrea nunca. Va después de comprobar las cuentas: una negativa no deja una base creada.
    if ($modo -eq 'nueva' -and -not $RestaurarBase) { [void](Crear-BaseConMarca $cnfAdmin $clienteMysql $BaseDatos $marcaIncompleta $identidadBase) }
    # Lo de la cuenta de operar va antes que la de migrar: si algo falla, la de migrar aún no sirve y al repetir se vuelve a pasar por aquí.
    foreach ($h in $origenes) {
        $sql += "CREATE USER IF NOT EXISTS '$appUsuario'@'$h' IDENTIFIED BY '$appClave';`n"
        if ($trasladar) {
            $sql += "GRANT $trasladar ON ``$enPermisos``.* TO '$appUsuario'@'$h';`n"
            $sql += "REVOKE IF EXISTS ALL PRIVILEGES ON ``$BaseDatos``.* FROM '$appUsuario'@'$h';`n"
        }
    }
    foreach ($h in $origenes) {
        $sql += "CREATE USER IF NOT EXISTS '$migUsuario'@'$h' IDENTIFIED BY '$migClave';`n"
        $sql += "GRANT ALL PRIVILEGES ON ``$enPermisos``.* TO '$migUsuario'@'$h' WITH GRANT OPTION;`n"
    }
    $r = Invoke-Sql $cnfAdmin $sql ''
    if ($r.Codigo -ne 0) { Fallar "No se pudo crear la base ni las cuentas de la aplicación: $($r.Salida)" }
    $r = Invoke-Sql $cnfMig 'SELECT 1' $BaseDatos
    if ($r.Codigo -ne 0) { Fallar "La cuenta de migrar no puede conectarse a '$BaseDatos': $($r.Salida)" }
    # La cuenta de operar no recibe nada aquí: el comando 'migrar' le concede sus privilegios tabla por tabla al terminar de migrar (IT-055).
}

try {
if ($Mysql -eq 'instalar') {
    if ((Puerto-Ocupado $MysqlPuerto) -and -not (Get-Service -Name $servicioMysql -ErrorAction SilentlyContinue)) { Fallar "El puerto $MysqlPuerto (MySQL) está ocupado. Use -MysqlPuerto." }
    Instalar-MysqlLocal
    # IT-739: fuera de Instalar-MysqlLocal (la prueba IN-4 solo extrae esa función). En cada corrida; solo el MySQL que instala esta herramienta (con -Mysql existente no se llega aquí).
    # El proceso en marcha conserva su token: si la lista cambió se reinicia MySQL (y, por dependencia, el servicio) para que pierda SeImpersonatePrivilege.
    if (Fijar-Privilegios $servicioMysql) {
        $script:privMysqlCambio = $true
        Stop-Service -Name $servicioMysql -Force; (Get-Service -Name $servicioMysql).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(120))
        Start-Service -Name $servicioMysql
        $listoPriv = $false
        for ($intentoPriv = 0; $intentoPriv -lt 90 -and -not $listoPriv; $intentoPriv++) {
            $r = Invoke-Nativo (Join-Path (Split-Path -Parent $clienteMysql) 'mysqladmin.exe') @('-h', '127.0.0.1', '-P', "$MysqlPuerto", '-uroot', 'ping')
            if ($r.Salida -match 'alive|Access denied') { $listoPriv = $true } else { Start-Sleep -Seconds 1 }
        }
        if (-not $listoPriv) { Fallar 'MySQL no arrancó tras fijar sus privilegios (ver datos\mysql-error.log).' }
    }
    if ($comprobarBase) { Comprobar-BaseElegida $cnfAdmin $clienteMysql $tmpMysql }
} else {
    $clienteMysql = Buscar-Mysql 'mysql.exe'; $dumpMysql = Buscar-Mysql 'mysqldump.exe'
    if (-not $clienteMysql -or -not $dumpMysql) { Fallar 'Faltan mysql.exe y mysqldump.exe (cliente de MySQL 8.4): agréguelos al PATH o use -MysqlBin.' }
}
Preparar-Base

# ---------------------------------------------------------------- certificado local (ADR-016 §10)
Add-Type -AssemblyName System.Security
$X = 'System.Security.Cryptography.X509Certificates'
$certCambio = $false; $autoridadSinLimite = $false; $autoridadRenovada = $false
$caPfx = Join-Path $sec 'autoridad-local.pfx'; $caClave = Obtener-Secreto $sec 'autoridad-local.clave' 32
# DEC-212 (N-03): la autoridad solo admite los nombres y rangos locales de la sucursal (nameConstraints crítica). Se crea si falta o si se pide
# con -RenovarAutoridad; una autoridad creada antes (sin la lista de nombres) se conserva y se avisa: reemplazarla obliga a repetir confiar-pc.
if ($RenovarAutoridad -and (Test-Path $caCrt)) {
    Info 'N-03: se reemplaza la autoridad local por -RenovarAutoridad. Las PC dejan de confiar en el servidor hasta volver a correr confiar-pc.ps1.'
    foreach ($f in @($caPfx, $caCrt, $nombresCa)) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
    $autoridadRenovada = $true
}
function Cargar-Autoridad {
    return (New-Object "$X.X509Certificate2" -ArgumentList $caPfx, $caClave, ([Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable))
}
if (-not (Test-Path $caPfx) -or -not (Test-Path $caCrt)) {
    $restricciones = @(Nombres-Autoridad @($hostsVerificacion))
    Info "Creando la autoridad local de la sucursal (la llave no sale de este servidor; solo admite: $($restricciones -join ' '))"
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    $req = New-Object "$X.CertificateRequest" -ArgumentList "CN=Autoridad local - $SucursalNombre", $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $req.CertificateExtensions.Add((New-Object "$X.X509BasicConstraintsExtension" -ArgumentList $true, $true, 0, $true))
    $req.CertificateExtensions.Add((New-Object "$X.X509KeyUsageExtension" -ArgumentList ([Security.Cryptography.X509Certificates.X509KeyUsageFlags]'KeyCertSign, CrlSign'), $true))
    $req.CertificateExtensions.Add((New-Object "$X.X509SubjectKeyIdentifierExtension" -ArgumentList $req.PublicKey, $false))
    $req.CertificateExtensions.Add((Extension-NombresAutoridad $restricciones))
    $ca = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(10))
    [IO.File]::WriteAllBytes($caPfx, $ca.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $caClave))
    [IO.File]::WriteAllText($caCrt, (Certificado-APem $ca))
    [IO.File]::WriteAllText($nombresCa, (($restricciones -join "`n") + "`n"))
    if (Test-Path (Join-Path $pki 'servidor.pfx')) { Remove-Item (Join-Path $pki 'servidor.pfx') -Force }
} elseif (-not (Test-Path -LiteralPath $nombresCa)) { $autoridadSinLimite = $true }
$pfxServidor = Join-Path $pki 'servidor.pfx'; $sanArchivo = Join-Path $pki 'servidor.san'
$renovar = $false
if (-not (Test-Path $pfxServidor)) { $renovar = $true }
elseif (-not (Test-Path $sanArchivo) -or ((Get-Content -LiteralPath $sanArchivo -Raw).Trim() -ne $sanTexto)) { $renovar = $true }
else {
    $actual = New-Object "$X.X509Certificate2" -ArgumentList $pfxServidor, $pfxClave
    if ($actual.NotAfter -lt (Get-Date).AddDays(30)) { $renovar = $true }
}
if ($renovar) {
    Info "Emitiendo el certificado del servidor para: $sanTexto"
    # La emisión es la común (lib\comun.ps1), la misma de la tarea diaria de renovación (DEC-314, ADR-018 decisión 9).
    $ca = Cargar-Autoridad
    [void](Emitir-CertificadoServidor $ca $pki $sanTexto $nombres[0] $pfxClave 730)
    $certCambio = $true
}
Proteger-Ruta $pki @($SID_LOCALSERVICE) 'RX'
$autoridad = Certificado-DePem $caCrt
$huellaCa = Huella-Formato $autoridad
$venceCert = (New-Object "$X.X509Certificate2" -ArgumentList $pfxServidor, $pfxClave).NotAfter.ToUniversalTime().ToString('yyyy-MM-dd')
$venceCa = $autoridad.NotAfter.ToUniversalTime().ToString('yyyy-MM-dd')

# ---------------------------------------------------------------- cortafuegos: solo el puerto elegido
$reglaFw = "$NombreServicio HTTPS $Puerto"
if (-not (Get-NetFirewallRule -DisplayName $reglaFw -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $reglaFw -Direction Inbound -Protocol TCP -LocalPort $Puerto -Action Allow -Profile Any | Out-Null
    Info "Cortafuegos de Windows: puerto $Puerto abierto."
}
# IT-1179 (SPEC-INS-001 §6, «abren solo el puerto elegido»): al cambiar de puerto se quitan las reglas propias de los puertos anteriores. Solo las que
# el instalador crea («<servicio> HTTPS <número>»): ni las puestas a mano ni las de otro servicio. No poder quitarlas no deshace una instalación sana.
function Quitar-ReglasAnteriores([string]$Servicio, [string]$Vigente) {
    $propia = '^' + [regex]::Escape($Servicio) + ' HTTPS \d+$'
    foreach ($regla in @(Get-NetFirewallRule -DisplayName "$Servicio HTTPS *" -ErrorAction SilentlyContinue)) {
        $nombre = $regla.DisplayName
        if ($nombre -notmatch $propia -or $nombre -eq $Vigente) { continue }
        try {
            $regla | Remove-NetFirewallRule -ErrorAction Stop
            Info "Cortafuegos de Windows: puerto $(($nombre -split ' ')[-1]) cerrado."
        } catch { Write-Warning "No se pudo quitar la regla del cortafuegos '$nombre'; quítela a mano: $_" }
    }
}

# ---------------------------------------------------------------- clave pública de versiones del central (IT-516)
# Vive en pki\ (el respaldo y la restauración ya la llevan). La dada reemplaza; sin el parámetro se conserva la instalada.
$archivoPublicaVersiones = Join-Path $pki 'versiones-central.pub'
if ($claveVersiones) { [void](Escribir-SiCambia $archivoPublicaVersiones $claveVersiones) }
elseif (Test-Path -LiteralPath $archivoPublicaVersiones) { $claveVersiones = Leer-ClavePublica $archivoPublicaVersiones }

# ---------------------------------------------------------------- configuración y servicio nativo de Windows
# El anfitrión se integra con el administrador de servicios (UseWindowsService): no hace falta una envoltura. Su configuración
# (Plataforma__...) va en el valor "Environment" de la clave del servicio, que solo leen SYSTEM y los Administradores.
$cadena = "Server=$MysqlAnfitrion;Port=$MysqlPuerto;Database=$BaseDatos;User ID=$appUsuario;Password=$appClave;"
$claveServicio = "HKLM:\SYSTEM\CurrentControlSet\Services\$NombreServicio"
function Escribir-Servicio {  # devuelve $true si cambió la configuración
    $vars = [ordered]@{
        'ASPNETCORE_ENVIRONMENT' = 'Production'
        'ASPNETCORE_URLS' = "https://*:$Puerto"
        'DOTNET_SYSTEM_GLOBALIZATION_INVARIANT' = '1'
        'Plataforma__BaseDatos__CadenaConexion' = $cadena
        'Plataforma__Migraciones__Ruta' = (Join-Path $Carpeta 'migraciones')
        'Plataforma__Migraciones__EjecutarAlArrancar' = 'false'
        'Plataforma__Https__Certificado' = $pfxServidor
        'Plataforma__Https__Contrasena' = $pfxClave
        'Plataforma__Web__Ruta' = (Join-Path $Carpeta 'wwwroot')
        'Plataforma__Archivos__Ruta' = (Join-Path $Carpeta 'archivos')
        'Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace' = (Join-Path (Join-Path $Carpeta 'enlace') 'enlace-central.key')
        'Plataforma__Sincronizacion__AutoridadDelCentral' = (Join-Path (Join-Path $Carpeta 'pki') 'autoridad-central.crt')
        'Plataforma__Secretos__ArchivoDeLlave' = $llaveMaestra
    }
    if ($claveVersiones) { $vars['Plataforma__Sincronizacion__Versiones__ClavePublicaDeFirma'] = $claveVersiones }
    $lineas = [string[]]@($vars.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" })
    $actual = $null
    $p = Get-ItemProperty -Path $claveServicio -Name Environment -ErrorAction SilentlyContinue
    if ($p) { $actual = [string[]]@($p.Environment) }
    $cambio = -not ($actual -and (($actual -join "`n") -ceq ($lineas -join "`n")))
    if ($cambio) { Set-ItemProperty -Path $claveServicio -Name Environment -Value $lineas -Type MultiString }
    # H4 (IT-300): la lista de acceso se aplica en cada corrida: un corte después de escribir el valor dejaba las contraseñas con permisos heredados.
    $acl = Get-Acl -Path $claveServicio
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($regla in @($acl.Access)) { [void]$acl.RemoveAccessRule($regla) }
    foreach ($sid in @('S-1-5-18', 'S-1-5-32-544')) {
        $id = New-Object Security.Principal.SecurityIdentifier($sid)
        $acl.AddAccessRule((New-Object Security.AccessControl.RegistryAccessRule($id, 'FullControl', 'ContainerInherit', 'None', 'Allow')))
    }
    Set-Acl -Path $claveServicio -AclObject $acl
    return $cambio
}
function Servicio-Ejecutando { $s = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue; return ($s -and $s.Status -eq 'Running') }
function Detener-Servicio {
    $s = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
    if ($s -and $s.Status -ne 'Stopped') { Stop-Service -Name $NombreServicio -Force; $s.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60)) }
}
function Asegurar-Servicio {  # devuelve $true si hubo que fijar la cuenta o la lista de privilegios (pide reiniciar)
    if (-not (Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue)) {
        $a = @{ Name = $NombreServicio; BinaryPathName = "`"$servidorExe`""; DisplayName = "Plataforma - servidor de sucursal ($NombreServicio)"; StartupType = 'Automatic'
                Description = 'Servidor de sucursal de la plataforma ERP + CRM' }
        if ($Mysql -eq 'instalar') { $a['DependsOn'] = $servicioMysql }
        [void](New-Service @a)
    }
    # H4 (IT-300): cuenta y recuperación se aplican en cada corrida (son repetibles): un registro cortado a medias se completa al repetir.
    $anterior = (Get-CimInstance Win32_Service -Filter "Name='$NombreServicio'").StartName
    # Cuenta de pocos privilegios: LocalService (puede abrir el puerto 443; no es administradora). Se repone sola si el proceso cae.
    $r = Invoke-Nativo 'sc.exe' @('config', $NombreServicio, 'obj=', 'NT AUTHORITY\LocalService')
    if ($r.Codigo -ne 0) { Fallar "No se pudo fijar la cuenta del servicio: $($r.Salida)" }
    $privCambio = Fijar-Privilegios $NombreServicio
    $r = Invoke-Nativo 'sc.exe' @('failure', $NombreServicio, 'reset=', '3600', 'actions=', 'restart/5000/restart/10000/restart/30000')
    if ($r.Codigo -ne 0) { Fallar "No se pudo fijar la recuperación del servicio: $($r.Salida)" }
    return (($anterior -ne 'NT AUTHORITY\LocalService') -or $privCambio)
}
function Iniciar-Servicio { Start-Service -Name $NombreServicio }
function Reiniciar-Servicio { Detener-Servicio; Iniciar-Servicio }

# ---------------------------------------------------------------- verificación (§5)
function Probar-Salud([string]$Nombre) {
    try { $t = Obtener-Https $Nombre $Puerto '/api/v1/core/salud' $caCrt } catch { return $false }
    return ($t -match '"estado":"ok"')
}
# IT-155 (A3): un fallo de la petición es «falso», nunca una excepción que se salte la restauración.
function Probar-Html([string]$Nombre, [string]$Ruta) {
    try { return ((Obtener-Https $Nombre $Puerto $Ruta $caCrt) -match '(?i)<html') } catch { Write-Host "$_"; return $false }
}
function Esperar-Salud([int]$Segundos) {
    for ($i = 0; $i -lt $Segundos; $i++) {
        if (Servicio-Ejecutando) { if (Probar-Salud 'localhost') { return $true } }
        else {
            $s = Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue
            if ($s -and $s.Status -eq 'Stopped' -and $i -gt 10) { return $false }
        }
        Start-Sleep -Seconds 1
    }
    return $false
}
function Mostrar-RegistroDelServicio {
    $ev = Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddMinutes(-10) } -ErrorAction SilentlyContinue |
        Where-Object { $_.ProviderName -like "*$NombreServicio*" -or $_.ProviderName -like '.NET Runtime*' -or $_.ProviderName -eq 'Application Error' } | Select-Object -First 6
    foreach ($e in $ev) { $m = "$($e.Message)"; Write-Host ("--- {0}: {1}" -f $e.ProviderName, $m.Substring(0, [Math]::Min(700, $m.Length))) }
}
function Verificar-Instalacion {
    if (-not (Esperar-Salud 60)) { Mostrar-RegistroDelServicio; return $false }
    foreach ($h in $hostsVerificacion) {
        if (-not (Probar-Salud $h)) { Write-Host "Salud no responde ok en $h (¿el certificado lleva ese nombre?)"; return $false }
        if (-not (Probar-Html $h '/')) { Write-Host "La aplicación web no responde en $h"; return $false }
    }
    if (-not (Probar-Html 'localhost' '/una/ruta/de/la/aplicacion')) { Write-Host 'La aplicación web no cae a index.html'; return $false }
    $s = Get-CimInstance Win32_Service -Filter "Name='$NombreServicio'"
    if ($s.StartMode -eq 'Disabled' -or $s.StartMode -eq 'Manual') { Write-Host 'El servicio no está configurado para arrancar con el sistema'; return $false }
    return $true
}

# ---------------------------------------------------------------- despliegue de archivos
function Copiar-Version {
    Set-Location $Carpeta   # ningún proceso de esta sesión debe tener abierta la carpeta que se va a mover
    $nuevo = Join-Path $Carpeta '.nuevo'; $previa = Join-Path $Carpeta 'previa'
    # IT-728: .nuevo y previa cuelgan de la raíz y de servidor/wwwroot/migraciones, donde LocalService solo tiene RX (no puede plantar enlaces): Remove-Item -Recurse es seguro.
    foreach ($d in @($nuevo, $previa)) { if (Test-Path $d) { Remove-Item -Recurse -Force $d } }
    New-Item -ItemType Directory $nuevo | Out-Null; New-Item -ItemType Directory $previa | Out-Null
    foreach ($x in @('servidor', 'wwwroot', 'migraciones')) { Copy-Item -Recurse (Join-Path $Paquete $x) (Join-Path $nuevo $x) }
    foreach ($x in @('servidor', 'wwwroot', 'migraciones', 'VERSION', 'HUELLA')) {
        $o = Join-Path $Carpeta $x; if (Test-Path $o) { Move-Item $o (Join-Path $previa $x) }
    }
    foreach ($x in @('servidor', 'wwwroot', 'migraciones')) { Move-Item (Join-Path $nuevo $x) (Join-Path $Carpeta $x) }
    Remove-Item $nuevo
    # IT-726: LocalService solo tiene lectura y ejecución aquí (no escribe, no puede plantar enlaces): /T es seguro.
    foreach ($x in @('servidor', 'wwwroot', 'migraciones')) {
        $r = Invoke-Nativo 'icacls.exe' @((Join-Path $Carpeta $x), '/grant', "*${SID_LOCALSERVICE}:(OI)(CI)RX", '/T', '/C', '/Q')
    }
}
# También tras una copia cortada (IT-155): lo que alcanzó a pasar a "previa" vuelve; lo que no, nunca se movió (Copiar-Version mueve primero
# todo lo anterior y después mete lo nuevo).
function Restaurar-Archivos {
    Set-Location $Carpeta
    $previa = Join-Path $Carpeta 'previa'
    foreach ($x in @('servidor', 'wwwroot', 'migraciones')) {
        $d = Join-Path $Carpeta $x; $p = Join-Path $previa $x
        if (Test-Path -LiteralPath $p) {
            if (Test-Path -LiteralPath $d) { Remove-Item -Recurse -Force -LiteralPath $d }
            Move-Item -LiteralPath $p -Destination $d
        }
        if (-not (Test-Path -LiteralPath $d)) { throw "Falta $d y no está en $previa." }
    }
    $n = Join-Path $Carpeta '.nuevo'; if (Test-Path -LiteralPath $n) { Remove-Item -Recurse -Force -LiteralPath $n }
    foreach ($x in @('VERSION', 'HUELLA')) { Remove-Item -LiteralPath (Join-Path $previa $x) -Force -ErrorAction SilentlyContinue }
    Anotar $versionInstalada $huellaInstalada
}
# Primero la huella y al final la versión, cada una por archivo nuevo y reemplazo: la versión anotada es la que manda.
function Anotar([string]$V, [string]$H) {
    $fh = Join-Path $Carpeta 'HUELLA'; $fv = Join-Path $Carpeta 'VERSION'
    if ($H) { [IO.File]::WriteAllText("$fh.nueva", "$H`n"); Move-Item -LiteralPath "$fh.nueva" -Destination $fh -Force }
    else { Remove-Item -LiteralPath $fh -Force -ErrorAction SilentlyContinue }
    [IO.File]::WriteAllText("$fv.nueva", "$V`n"); Move-Item -LiteralPath "$fv.nueva" -Destination $fv -Force
}
function Anotar-Version { Anotar $version $huella }
function Escribir-MarcaActualizacion([string]$Respaldo) {  # IT-155 (A1): después del respaldo previo y antes de mover nada; se baja al disco
    $b = (New-Object Text.UTF8Encoding($false)).GetBytes("PREVIA=$versionInstalada`nPREVIA_HUELLA=$huellaInstalada`nDESTINO=$version`nRESPALDO=$Respaldo`n")
    $fs = New-Object IO.FileStream("$marcaActualizacion.nueva", [IO.FileMode]::Create, [IO.FileAccess]::Write)
    try { $fs.Write($b, 0, $b.Length); $fs.Flush($true) } finally { $fs.Dispose() }
    Move-Item -LiteralPath "$marcaActualizacion.nueva" -Destination $marcaActualizacion -Force
}
function Respaldar-Base {
    $destino = Join-Path $resp ("{0}-v{1}.sql.gz" -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'), $versionInstalada)
    # H1 (IT-300): una excepción (disco lleno al comprimir) es «no hay respaldo», para que el servicio ya detenido se vuelva a arrancar.
    try { if (Volcar-Base $cnfMig $dumpMysql $BaseDatos $destino) { return $destino } } catch { Write-Host "$_" }
    return $null
}
function Restaurar-Base([string]$Gz) { return (Cargar-Base $cnfMig $clienteMysql $BaseDatos $Gz $tmpMysql) }
# Tras restaurar la versión anterior, la cuenta de operar queda como esa versión la espera (IT-055):
#  - si era de una sola cuenta, recupera todo a nivel de base (la próxima actualización vuelve a converger);
#  - si ya era de dos, no se le da más: se converge con la versión restaurada (su comando "migrar" concede y quita según sus propias declaraciones).
# Un paso que falla es un error claro: nunca se sigue en silencio con privilegios que no son los de esa versión.
function Devolver-CuentaUnica {
    $origenes = @('localhost', '127.0.0.1'); if ($MysqlHostUsuario) { $origenes = @($MysqlHostUsuario -split '\s+') }
    $enPermisos = Base-EnPermisos $cnfMig $clienteMysql $BaseDatos $tmpMysql
    if (-not $enPermisos) { Fallar "Se restauró la versión $versionInstalada pero no se pudo leer partial_revokes para devolver sus privilegios a la cuenta de operar; el servicio no se reinició. Ver LEEME, sección Recuperación." }
    $sql = ''; foreach ($h in $origenes) { $sql += "GRANT ALL PRIVILEGES ON ``$enPermisos``.* TO '$appUsuario'@'$h';`n" }
    $r = Invoke-Sql $cnfMig $sql $BaseDatos
    if ($r.Codigo -ne 0) { Fallar "Se restauró la versión $versionInstalada pero no se pudo devolver a la cuenta de operar los privilegios de una sola cuenta; el servicio no se reinició. Ver LEEME, sección Recuperación." }
}
function Converger-CuentasRestauradas {
    if (-not (Migrar-Base)) { Fallar "Se restauró la versión $versionInstalada pero no se pudieron reajustar los privilegios de la cuenta de operar; el servicio no se reinició. Ver LEEME, sección Recuperación." }
    Escribir-Registro 'privilegios reajustados con la versión restaurada'
}
function Restaurar-Privilegios { if ($eraUnaCuenta) { Devolver-CuentaUnica } else { Converger-CuentasRestauradas } }
# IT-155: antes de recuperar, la base tal como está (puede tener datos capturados después del corte) se vuelca y se conserva; con el servicio
# detenido. Si no se puede, no se restaura nada y el servicio queda detenido y sin arranque automático (DEC-214, punto 4). Devuelve la ruta del volcado. IT-255 (IN-6): también antes de volver atrás tras una
# actualización fallida, porque entre el arranque de la versión nueva y la restauración las PC pudieron capturar.
function Conservar-BaseActual([ValidateSet('recuperar', 'volver-atras')][string]$Momento = 'recuperar') {
    $texto = if ($Momento -eq 'recuperar') { 'recuperar' } else { 'volver a la versión anterior' }
    # DEC-214 (4): el arranque automático se quita ANTES de detener y volcar: un apagón, reinicio o Ctrl+C a medio volcado no debe levantar la
    # versión sin terminar. Lo devuelve Arrancar-Y-Verificar al restaurar.
    $sinQuitar = $false
    try { Set-Service -Name $NombreServicio -StartupType Manual } catch { Write-Host "$_"; $sinQuitar = $true }
    try { Detener-Servicio | Out-Null } catch { Write-Host "$_"; Fallar 'No se pudo detener el servicio; no se restauró nada. Ver LEEME, sección Recuperación.' }
    if ($sinQuitar) { Fallar 'No se pudo quitar el arranque automático del servicio; no se volcó ni se restauró nada. El servicio quedó detenido: no reinicie el equipo antes de recuperar. Corrija la causa y vuelva a correr el instalador. Ver LEEME, sección Recuperación.' }
    $destino = Join-Path $resp ("{0}-{1}-antes-de-{2}.sql.gz" -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'), $PID, $Momento)
    $bien = $false
    try { $bien = Volcar-Base $cnfMig $dumpMysql $BaseDatos $destino } catch { Write-Host "$_"; Remove-Item -LiteralPath $destino -Force -ErrorAction SilentlyContinue }
    if (-not $bien) {
        # DEC-214 (4): no se vuelve a arrancar (sería la versión sin terminar); el arranque automático ya está quitado.
        Fallar "No se pudo volcar la base actual antes de $texto; no se restauró nada y la marca $marcaActualizacion sigue. El servicio quedó DETENIDO y no arranca solo (DEC-214). Remedio: corrija la causa (espacio en disco, MySQL en marcha, el error de arriba) y vuelva a correr el instalador: repite el volcado y devuelve la versión anterior. No arranque el servicio a mano. Ver LEEME, sección Recuperación."
    }
    Info "La base actual se conservó antes de $texto en: $destino"
    return $destino
}
# Devuelve la versión anterior y su base del respaldo previo; termina siempre con error (la actualización no se hizo). Lo usan la actualización
# fallida y la recuperación de una actualización cortada. La marca se quita solo cuando la versión anterior ya responde (IT-155).
function Volver-ALaPrevia([string]$Respaldo, [string]$Mensaje) {
    try { Detener-Servicio } catch { Write-Host "$_" }
    try { Restaurar-Archivos } catch { Write-Host "$_"; Fallar "No se pudieron restaurar los archivos de la versión anterior (están en $Carpeta\previa). Ver LEEME, sección Recuperación." }
    if (-not (Test-Path -LiteralPath $Respaldo)) { Fallar "No está el respaldo previo $Respaldo; no se tocó la base. Ver LEEME, sección Recuperación." }
    if (-not (Restaurar-Base $Respaldo)) { Fallar "No se pudo restaurar la base. El respaldo está en $Respaldo; ver LEEME, sección Recuperación." }
    Restaurar-Privilegios
    if (-not (Arrancar-Y-Verificar)) {
        # H2 (IT-300): con la marca puesta la próxima corrida reemplaza la base; no puede quedar un servicio en el que las PC sigan capturando.
        $detenido = $true
        try { Set-Service -Name $NombreServicio -StartupType Manual } catch { Write-Host "$_"; $detenido = $false }
        try { Detener-Servicio | Out-Null } catch { Write-Host "$_"; $detenido = $false }
        if (-not $detenido) { Fallar "H2: se restauró, pero la versión anterior no responde, y NO se pudo dejar el servicio detenido y sin arranque automático: hágalo a mano antes de que alguien capture. La marca $marcaActualizacion sigue. Ver LEEME, sección Recuperación." }
        Fallar "H2: se restauró, pero la versión anterior no responde. El servicio quedó DETENIDO y sin arranque automático, y la marca $marcaActualizacion sigue. Corrija la causa y vuelva a correr el instalador. No arranque el servicio a mano. Ver LEEME, sección Recuperación."
    }
    Remove-Item -LiteralPath $marcaActualizacion -Force -ErrorAction SilentlyContinue
    Fallar $Mensaje
}

# Comando del servidor (migrar, primera-configuracion, codigo-primera-pc, desbloquear-usuario) con la configuración del servicio.
function Escribir-Comando {
    # La cadena de migrar NO va en el entorno del servicio: solo la cargan 'migrar' y 'primera-configuracion', desde un archivo que solo leen los administradores.
    $archivoMigrar = Join-Path $sec 'migrar.env'
    [void](Escribir-SiCambia $archivoMigrar "Server=$MysqlAnfitrion;Port=$MysqlPuerto;Database=$BaseDatos;User ID=$migUsuario;Password=$migClave;")
    Proteger-Ruta $archivoMigrar @() 'F'
    $c = @"
# Corre un comando del servidor con la configuración del servicio. Uso (como administrador):
#   $Carpeta\comando.ps1 codigo-primera-pc --nombre "Caja 2" --tipo caja --sucursal $SucursalCodigo
#   $Carpeta\comando.ps1 desbloquear-usuario --nombre-acceso ana
`$ErrorActionPreference = 'Stop'
`$p = Get-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Services\$NombreServicio' -Name Environment
# Este guion corre dentro del proceso de quien lo llama: las variables que ponga (incluida la cadena de migrar) se devuelven a como estaban al terminar.
`$antes = @{}
function Poner([string]`$nombre, [string]`$valor) { if (-not `$antes.ContainsKey(`$nombre)) { `$antes[`$nombre] = [Environment]::GetEnvironmentVariable(`$nombre, 'Process') }; [Environment]::SetEnvironmentVariable(`$nombre, `$valor, 'Process') }
try {
    foreach (`$linea in `$p.Environment) { `$i = `$linea.IndexOf('='); Poner `$linea.Substring(0, `$i) `$linea.Substring(`$i + 1) }
    if (@('migrar', 'primera-configuracion') -contains `$args[0]) { Poner 'Plataforma__BaseDatos__CadenaConexionMigrar' ([IO.File]::ReadAllText('$sec\migrar.env')).Trim() }
    Push-Location '$Carpeta\servidor'
    `$ErrorActionPreference = 'Continue'
    try { & '$servidorExe' @args; `$codigo = `$LASTEXITCODE } finally { Pop-Location }
} finally {
    foreach (`$nombre in @(`$antes.Keys)) {
        if (`$null -eq `$antes[`$nombre]) { Remove-Item -LiteralPath "Env:\`$nombre" -ErrorAction SilentlyContinue } else { [Environment]::SetEnvironmentVariable(`$nombre, `$antes[`$nombre], 'Process') }
    }
}
exit `$codigo
"@
    [void](Escribir-SiCambia (Join-Path $Carpeta 'comando.ps1') $c)
    Proteger-Ruta (Join-Path $Carpeta 'comando.ps1') @() 'F'
}
# Corre un comando y muestra su salida SIN registrarla (puede llevar contraseñas o códigos); devuelve el código de salida.
function Correr-Comando([string[]]$Argumentos) {
    $r = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') $Argumentos
    foreach ($l in ($r.Salida -split "`r?`n")) { if ($l -and -not $l.StartsWith('{')) { Write-Host $l } }
    return $r.Codigo
}
function Migrar-Base {  # comando "migrar": aplica las migraciones pendientes y termina; el servicio sigue en solo verificar
    $r = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('migrar')
    if ($r.Codigo -ne 0) { Write-Host $r.Salida; Escribir-Registro 'migrar falló'; return $false }
    Escribir-Registro 'migrar: migraciones al día'
    return $true
}
# Marca de la instalación (IT-489, DEC-257 y DEC-258): tipo (productiva|demo) y estado de los catálogos (no_solicitados|cargados|pendientes).
function Marca-Leer([string]$Clave) {
    $r = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('marca-instalacion', 'leer')
    if ($r.Codigo -ne 0) { return '' }
    foreach ($l in ($r.Salida -split "`r?`n")) { if ($l.StartsWith("$Clave=")) { return $l.Substring($Clave.Length + 1).Trim() } }
    return ''
}
function Marca-Fijar([string[]]$Argumentos) {
    $r = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') (@('marca-instalacion', 'fijar') + $Argumentos)
    if ($r.Codigo -ne 0) { Write-Host $r.Salida; Escribir-Registro "marca-instalacion fijar $($Argumentos -join ' '): falló"; return $false }
    Escribir-Registro "marca-instalacion fijar $($Argumentos -join ' ')"
    return $true
}
# Solo una base que ESTA corrida comprobó vacía y cargó se marca demo: nunca se fija el tipo sobre una base con datos que no corresponda.
function Marcar-Demo {
    if (-not $script:baseVaciaVerificada) { Fallar 'No se marcó la base como demo porque esta corrida no comprobó que estuviera vacía (no se fija el tipo sobre datos ajenos).' }
    if (-not (Marca-Fijar @('--tipo', 'demo'))) { Fallar 'No se pudo marcar la base como demostración.' }
}
# Catálogos del SAT que viajan con la versión (SPEC-FIS-001 §6.1 punto 15; DEC-257, DEC-258). Se cargan en una instalación nueva con modo 2 o 3, y al
# reinstalar o actualizar SOLO si la marca de la instalación es 'cargados' (nunca si es 'pendientes' o 'no solicitados'). Repetir el mismo archivo no
# cambia nada. Un fallo no deshace la instalación: sigue la versión anterior, la marca queda 'pendientes', se avisa al final y el código de salida es 4.
function Cargar-Catalogos {
    $origen = Join-Path $Paquete 'catalogos\catalogos-sat.zip'
    $destino = Join-Path (Join-Path $Carpeta 'catalogos') 'catalogos-sat.zip'
    $quiero = $false
    if ($modo -eq 'nueva' -and $modoInst) { $quiero = ($modoInst -ne '1') }
    else { $quiero = ((Marca-Leer 'catalogos') -eq 'cargados') }
    if (-not $quiero) { Info 'Catálogos del SAT: no se cargan en esta corrida.'; return }
    $script:satDestino = $destino
    if (-not (Test-Path -LiteralPath $origen)) {
        Info 'Este paquete no trae catálogos del SAT: no se cargan.'
        if ($modo -eq 'nueva') { [void](Marca-Fijar @('--catalogos', 'pendientes')); $script:satFallo = $true }
        return
    }
    $carpetaCatalogos = Join-Path $Carpeta 'catalogos'
    if (-not (Test-Path -LiteralPath $carpetaCatalogos)) { New-Item -ItemType Directory $carpetaCatalogos | Out-Null }
    Copy-Item -LiteralPath $origen -Destination $destino -Force
    $r = Invoke-Nativo (Join-Path $Carpeta 'comando.ps1') @('cargar-catalogos-fiscales', $destino)
    if ($r.Codigo -eq 0) { Escribir-Registro 'catálogos del SAT: al día'; Info 'Catálogos del SAT al día.'; [void](Marca-Fijar @('--catalogos', 'cargados')); return }
    Write-Host $r.Salida
    Escribir-Registro 'catálogos del SAT: no se cargaron'
    $script:satFallo = $true
    if ($modo -eq 'nueva') { [void](Marca-Fijar @('--catalogos', 'pendientes')) }
}
# DEC-212 (N-01): una instalación nueva sobre una base que ya tiene datos la respalda antes de migrar, como la actualización; si la migración
# falla, se devuelve ese respaldo y la base queda como estaba. Deja la ruta en $script:respaldoInstalacion ($null si la base no tenía nada).
$script:respaldoInstalacion = $null
function Respaldar-AntesDeMigrar {
    $rc = Base-Vacia $cnfMig $clienteMysql $BaseDatos
    if ($rc -eq 0) { return }
    if ($rc -ne 1) { Fallar "N-01 (DEC-212): no se pudo comprobar si la base '$BaseDatos' tiene datos; no se migró nada." }
    $destino = Join-Path $resp ("{0}-{1}-antes-de-instalar.sql.gz" -f [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'), $PID)
    $bien = $false
    try { $bien = Volcar-Base $cnfMig $dumpMysql $BaseDatos $destino } catch { Write-Host "$_"; Remove-Item -LiteralPath $destino -Force -ErrorAction SilentlyContinue }
    if (-not $bien) { Fallar "N-01 (DEC-212): la base '$BaseDatos' ya tiene datos y no se pudo respaldar antes de migrar; no se migró nada." }
    $script:respaldoInstalacion = $destino
    Info "N-01: la base '$BaseDatos' ya tiene datos; respaldo antes de migrar: $destino"
}
function Migrar-InstalacionNueva {
    $r = $script:respaldoInstalacion
    # IT-1300: sin respaldo (la base no tenía datos) y sin -RestaurarBase, se migra con la marca de instalación incompleta.
    if (-not $r -and -not $RestaurarBase) {
        Migrar-ConMarca -Marca $marcaIncompleta -Identidad $identidadBase -Cnf $cnfMig -Mysql $clienteMysql -Mysqldump $dumpMysql -Base $BaseDatos `
            -Codigo $SucursalCodigo -Fiscal $IdentificadorFiscal -Temporal $tmpMysql -Respaldos $resp -Migrar { Migrar-Base }
        return
    }
    if (Migrar-Base) { Quitar-MarcaIncompleta $marcaIncompleta; return }
    if (-not $r) { Fallar 'Las migraciones fallaron. Corrija la causa y vuelva a correr el instalador (es repetible).' }
    if (-not (Restaurar-Base $r)) { Fallar "Las migraciones fallaron y no se pudo devolver la base a como estaba. Su respaldo está en $r; ver LEEME, sección Recuperación." }
    Escribir-Registro "N-01: base devuelta desde $r"
    Fallar "Las migraciones fallaron; la base '$BaseDatos' se devolvió a como estaba antes de migrar (respaldo: $r). Corrija la causa y vuelva a correr el instalador (es repetible)."
}
function Configurar-PrimeraVez {  # comando "primera-configuracion": organización, empresa, sucursal y primer administrador (BR-CORE-001)
    # §5.1: si la sucursal ya está en la base, se conserva su organización; con otro nombre el comando crearía una segunda organización y sucursal.
    $organizacionFinal = Organizacion-DeLaSucursal $cnfMig $clienteMysql $BaseDatos $SucursalCodigo $IdentificadorFiscal $tmpMysql
    if ($null -eq $organizacionFinal) { Fallar 'No se pudo comprobar si la sucursal ya está en la base; no se creó la configuración inicial.' }
    if ($organizacionFinal -and $organizacionFinal -cne $Organizacion) { Info 'La sucursal ya está en la base: se conserva su organización registrada.' } else { $organizacionFinal = $Organizacion }
    $a = @('primera-configuracion', '--organizacion', $organizacionFinal, '--empresa', $RazonSocial, '--rfc', $IdentificadorFiscal, '--sucursal-codigo', $SucursalCodigo,
           '--sucursal-nombre', $SucursalNombre, '--zona', $ZonaHoraria, '--admin-nombre-acceso', $AdminNombreAcceso, '--admin-nombre', $AdminNombre,
           '--precios-con-impuesto', $preciosTxt)
    if ($Moneda) { $a += @('--moneda', $Moneda) }
    Write-Host ''
    Write-Host '== Primer administrador (la contraseña temporal sale solo por pantalla, no se guarda en el registro) =='
    $rc = Correr-Comando $a
    if ($rc -eq 0) { Escribir-Registro 'primera-configuracion: creada' }
    elseif ($rc -eq 4) { Escribir-Registro 'primera-configuracion: ya estaba configurado' }
    else { Fallar "No se pudo crear la configuración inicial (código $rc); vea el mensaje del servidor." }
}

# ---------------------------------------------------------------- respaldo programado (SPEC-INS-001 §2.1, DEC-121)
# Parámetros de la instalación (sin secretos): con ellos restaurar.ps1 reinstala un equipo nuevo sin volver a pedirlos.
function Guardar-Parametros {
    $p = [ordered]@{
        SUC_NOMBRE = $SucursalNombre; SUC_CODIGO = $SucursalCodigo; DIRECCION = $Direccion; ORG = $Organizacion; RAZON = $RazonSocial; FISCAL = $IdentificadorFiscal
        MONEDA = $Moneda; ZONA = $ZonaHoraria; PRECIOS = $PreciosConImpuesto; PC_NOMBRE = $PrimeraPcNombre; PC_TIPO = $PrimeraPcTipo; ADMIN_USU = $AdminNombreAcceso
        ADMIN_NOM = $AdminNombre; PUERTO = "$Puerto"; MYSQL_MODO = $Mysql; SERVICIO = $NombreServicio; BASE = $BaseDatos; MYSQL_PUERTO = "$MysqlPuerto"
        MYSQL_ANF = $MysqlAnfitrion; RESP_DESTINO = $RespaldoDestino; RESP_HORA = $RespaldoHora; RESP_DIAS = "$RespaldoDias"
    }
    $conf = Join-Path $Carpeta 'configuracion'
    if (-not (Test-Path $conf)) { New-Item -ItemType Directory $conf | Out-Null; Proteger-Ruta $conf @() 'F' }
    [void](Escribir-SiCambia (Join-Path $conf 'parametros-instalacion.env') ((($p.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join "`n") + "`n"))
}
$script:respaldoCambio = $false; $script:claveRecuperacionNueva = ''
function Configurar-Respaldo {
    if (-not $RespaldoDestino) { Info 'Sin -RespaldoDestino: no se programa respaldo. Agréguelo corriendo el instalador de nuevo con ese parámetro.'; return }
    $archivoClave = Join-Path $sec 'respaldo.clave.dpapi'
    if (-not (Test-Path $archivoClave)) {
        $clave = Clave-Nueva; Guardar-Protegido $archivoClave $clave
        $script:claveRecuperacionNueva = $clave; $script:respaldoCambio = $true
    }
    $libDestino = Join-Path $Carpeta 'lib'
    if (-not (Test-Path $libDestino)) { New-Item -ItemType Directory $libDestino | Out-Null }
    # Lo que corre como SYSTEM solo lo pueden cambiar SYSTEM y los administradores.
    Proteger-Ruta $libDestino @() 'F'
    foreach ($par in @(@('respaldo.ps1', 'respaldo.ps1'), @('lib\comun.ps1', 'lib\comun.ps1'), @('lib\cifrado.ps1', 'lib\cifrado.ps1'))) {
        $origen = Join-Path $Paquete $par[0]; $destino = Join-Path $Carpeta $par[1]
        if (-not (Test-Path $destino) -or (Get-FileHash $origen -Algorithm SHA256).Hash -ne (Get-FileHash $destino -Algorithm SHA256).Hash) {
            # Archivo nuevo y reemplazo: un respaldo que esté leyendo el guion anterior no lo ve cambiar a medias.
            Copy-Item -LiteralPath $origen -Destination "$destino.nuevo" -Force; Move-Item -LiteralPath "$destino.nuevo" -Destination $destino -Force; $script:respaldoCambio = $true
        }
    }
    Proteger-Ruta (Join-Path $Carpeta 'respaldo.ps1') @() 'F'
    $conf = "Servicio=$NombreServicio`nSucursal=$SucursalCodigo`nBase=$BaseDatos`nDestino=$RespaldoDestino`nDias=$RespaldoDias`nMysqlAnfitrion=$MysqlAnfitrion`nMysqlPuerto=$MysqlPuerto`n"
    if (Escribir-SiCambia (Join-Path $Carpeta 'configuracion\respaldo.conf') $conf) { $script:respaldoCambio = $true }
    $nombreTarea = "$NombreServicio-respaldo"
    if ($script:respaldoCambio -or -not (Get-ScheduledTask -TaskName $nombreTarea -ErrorAction SilentlyContinue)) {
        $accion = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $Carpeta 'respaldo.ps1') + '"')
        $disparador = New-ScheduledTaskTrigger -Daily -At $RespaldoHora
        $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
        $ajustes = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 6)
        [void](Register-ScheduledTask -TaskName $nombreTarea -Action $accion -Trigger $disparador -Principal $principal -Settings $ajustes -Description 'Respaldo cifrado diario de la plataforma' -Force)
        $script:respaldoCambio = $true
    }
    Info "Respaldo diario a las $RespaldoHora en $RespaldoDestino, conservado $RespaldoDias días."
}

# ---------------------------------------------------------------- renovación diaria del certificado del servidor (DEC-314, ADR-018 decisión 9)
# Independiente del respaldo: se programa aunque no haya -RespaldoDestino. Corre como SYSTEM; la llave de la autoridad solo la lee esta tarea.
function Configurar-RenovacionCertificado {
    $libDestino = Join-Path $Carpeta 'lib'
    if (-not (Test-Path $libDestino)) { New-Item -ItemType Directory $libDestino | Out-Null }
    Proteger-Ruta $libDestino @() 'F'   # lo que corre como SYSTEM solo lo pueden cambiar SYSTEM y los administradores
    $cambio = $false
    foreach ($par in @(@('renovar-certificado.ps1', 'renovar-certificado.ps1'), @('lib\comun.ps1', 'lib\comun.ps1'))) {
        $origen = Join-Path $Paquete $par[0]; $destino = Join-Path $Carpeta $par[1]
        if (-not (Test-Path $destino) -or (Get-FileHash $origen -Algorithm SHA256).Hash -ne (Get-FileHash $destino -Algorithm SHA256).Hash) {
            # Archivo nuevo y reemplazo: una renovación que esté leyendo el guion anterior no lo ve cambiar a medias.
            Copy-Item -LiteralPath $origen -Destination "$destino.nuevo" -Force; Move-Item -LiteralPath "$destino.nuevo" -Destination $destino -Force; $cambio = $true
        }
    }
    Proteger-Ruta (Join-Path $Carpeta 'renovar-certificado.ps1') @() 'F'
    $nombreTarea = "$NombreServicio-renovar-certificado"
    if ($cambio -or -not (Get-ScheduledTask -TaskName $nombreTarea -ErrorAction SilentlyContinue)) {
        $accion = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $Carpeta 'renovar-certificado.ps1') + '"')
        $disparador = New-ScheduledTaskTrigger -Daily -At '04:30'
        $principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
        $ajustes = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 1)
        [void](Register-ScheduledTask -TaskName $nombreTarea -Action $accion -Trigger $disparador -Principal $principal -Settings $ajustes -Description 'Renovación diaria del certificado del servidor de la plataforma' -Force)
    }
    Info 'Renovación diaria del certificado del servidor a las 04:30 (la tarea renueva cuando quedan menos de 60 días).'
}

# ---------------------------------------------------------------- flujo
# El servicio siempre queda en "solo verificar" (ADR-014 D5); las migraciones las aplica el comando "migrar" con el servicio detenido.
$codigoPendiente = $false
# El respaldo y esta instalación o actualización no pueden coincidir (un respaldo a media actualización sería de una base a medias): se toma el
# candado del respaldo con espera acotada y se suelta antes del primer respaldo.
$candadoRespaldo = New-Object System.Threading.Mutex($false, "Global\plataforma-respaldo-$NombreServicio")
$candadoTomado = $false
try { $candadoTomado = $candadoRespaldo.WaitOne([TimeSpan]::FromMinutes(30)) } catch [System.Threading.AbandonedMutexException] { $candadoTomado = $true }
if (-not $candadoTomado) { Fallar 'Hay un respaldo en curso desde hace más de 30 minutos. Espere a que termine y repita.' }
$cuentaFijada = Asegurar-Servicio
$cfgCambio = (Escribir-Servicio) -or $cuentaFijada -or [bool]$script:privMysqlCambio   # una cuenta o lista de privilegios repuesta (o MySQL reiniciado) pide reiniciar el servicio
Escribir-Comando
# IT-155 (A3): un arranque que falla es «falso» y lleva a la restauración, no una excepción que la salte.
function Arrancar-Y-Verificar {
    try { Set-Service -Name $NombreServicio -StartupType Automatic; Iniciar-Servicio } catch { Write-Host "El servicio no arrancó: $_"; return $false }
    try { return (Verificar-Instalacion) } catch { Write-Host "$_"; return $false }
}

switch ($modo) {
    'nueva' {
        Remove-Item -LiteralPath $unaCuentaMarca -Force -ErrorAction SilentlyContinue
        Detener-Servicio
        Copiar-Version
        if ($RestaurarBase) {
            # IT-1300: una marca vieja no vale para una base cargada de un respaldo; se quita antes de cargarlo.
            Quitar-MarcaIncompleta $marcaIncompleta
            # Equipo nuevo desde un respaldo (restaurar.ps1): la base debe estar vacía; el volcado ya trae la configuración inicial.
            Info 'Cargando la base de datos del respaldo'
            $rcCarga = Cargar-EnBaseVacia $cnfMig $clienteMysql $BaseDatos $RestaurarBase $tmpMysql
            if ($rcCarga -eq 0) { $script:baseVaciaVerificada = $true }
            if ($rcCarga -eq 1) { Fallar "La base '$BaseDatos' no está vacía (tiene tablas, vistas, rutinas, eventos o disparadores): no se restaura encima de datos existentes y no se tocó. Use una base vacía o elija otra con -BaseDatos." }
            if ($rcCarga -eq 2) { Fallar "No se pudo comprobar si la base '$BaseDatos' está vacía; no se tocó." }
            if ($rcCarga -ne 0) { Fallar 'No se pudo cargar la base de datos del respaldo.' }
        }
        # D-P5: desde aquí la base tiene datos de esta instalación; con la configuración guardada, repetirla tras una falla no pide confirmación.
        if (-not $RestaurarBase) { Guardar-Parametros }
        # IT-1300: con la marca de esta base y la base con contenido se aborta aquí, antes de respaldar o migrar.
        if (-not $RestaurarBase) { [void](Comprobar-MarcaIncompleta $marcaIncompleta $identidadBase $cnfMig $clienteMysql $BaseDatos $SucursalCodigo $IdentificadorFiscal $tmpMysql) }
        if (-not $RestaurarBase) { Respaldar-AntesDeMigrar }
        Migrar-InstalacionNueva
        if ($RestaurarBase) {
            # Época nueva de sincronización (SPEC-SYN-002 §8.9; IT-618) ANTES de arrancar el servicio: el respaldo vuelve a usar secuencias que el central ya
            # recibió; con el servicio arriba en la época vieja, una venta nueva podría quedar marcada como enviada sin viajar. Sin red; sin enlace no hace nada.
            Write-Host '== Época nueva de sincronización (antes de arrancar el servicio)'
            if ((Correr-Comando @('nueva-epoca')) -ne 0) { Fallar 'No se pudo subir la época de sincronización (nueva-epoca); el servicio no se arrancó. Corrija la causa y repita la restauración.' }
        }
        if (-not $RestaurarBase) { Configurar-PrimeraVez }
        if (-not (Arrancar-Y-Verificar)) { Mostrar-RegistroDelServicio; Fallar 'El servidor no arrancó sano o la verificación falló. Corrija la causa y vuelva a correr el instalador (es repetible).' }
        Anotar-Version
        if ($modoInst -eq '3') { Marcar-Demo }
        if (-not $RestaurarBase) { $codigoPendiente = $true }
    }
    'igual' {
        Info "Misma versión ($version): no se cambian archivos ni datos."
        $cambios = ([bool]$certCambio) -or $cfgCambio
        Set-Service -Name $NombreServicio -StartupType Automatic
        if (-not (Servicio-Ejecutando)) { Iniciar-Servicio } elseif ($cambios) { Reiniciar-Servicio }
        if (-not (Verificar-Instalacion)) { Fallar 'La verificación falló.' }
        Remove-Item -LiteralPath $unaCuentaMarca -Force -ErrorAction SilentlyContinue
    }
    'actualizar' {
        Info "Actualizando de $versionInstalada a $version"
        # IT-155 (A2): el servicio se detiene ANTES del respaldo previo, para que el respaldo tenga todo lo capturado hasta la parada.
        Detener-Servicio
        $respaldo = Respaldar-Base
        if (-not $respaldo) { try { Iniciar-Servicio } catch { }; Fallar 'No se pudo hacer el respaldo previo; no se cambió nada.' }
        Info "Respaldo previo: $respaldo"
        # IT-155 (A1): lo que quede en "previa" es de una actualización anterior; si se cortara esta, la recuperación no debe confundirlo con lo suyo.
        $previaVieja = Join-Path $Carpeta 'previa'; if (Test-Path -LiteralPath $previaVieja) { Remove-Item -Recurse -Force -LiteralPath $previaVieja }
        Escribir-MarcaActualizacion $respaldo
        # IT-155 (A3): cualquier excepción al copiar, migrar, arrancar o verificar lleva a la restauración.
        $bien = $false
        try {
            Copiar-Version
            $bien = (Migrar-Base)
            if ($bien) { $bien = (Arrancar-Y-Verificar) }
            if ($bien) { Anotar-Version }
        } catch { Write-Host "$_"; Escribir-Registro "la actualización falló: $_"; $bien = $false }
        if ($bien) {
            Remove-Item -LiteralPath $unaCuentaMarca -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $marcaActualizacion -Force -ErrorAction SilentlyContinue
            Info "Actualización a $version terminada."
            # DEC-209 (R6): solo con la actualización terminada. No poder depurar no la deshace.
            try { [void](Conservar-Previos $resp $respaldo) } catch { Write-Warning "No se pudieron depurar los respaldos previos de ${resp}: $_" }
        } else {
            Mostrar-RegistroDelServicio
            Info "La actualización falló: se restaura el respaldo previo y la versión $versionInstalada."
            # IT-255 (IN-6): lo capturado con la versión nueva antes de la falla se conserva en un volcado antes de restaurar encima.
            $conservada = Conservar-BaseActual 'volver-atras'
            Volver-ALaPrevia $respaldo "La actualización a $version falló y se restauró la versión $versionInstalada con su base. La base que había antes de volver atrás quedó en $conservada."
        }
    }
    'recuperar' {
        Info "IT-155: la actualización de $versionInstalada a $(Leer-Marca 'DESTINO') quedó cortada a medias (apagón, reinicio o error). Se devuelven la versión $versionInstalada y su base del respaldo previo ($respaldoMarca)."
        if (-not (Test-Path -LiteralPath $respaldoMarca)) { Fallar "No está el respaldo previo $respaldoMarca; no se tocó nada. Ver LEEME, sección Recuperación." }
        $conservada = Conservar-BaseActual 'recuperar'
        Volver-ALaPrevia $respaldoMarca "Se recuperó la versión $versionInstalada con su base tras la actualización cortada. La base que había antes de recuperar quedó en $conservada. Vuelva a correr el instalador para actualizar."
    }
}

# IT-589: después de cambiar archivos, la demo recupera sus banderas y ninguna otra instalación las conserva.
Banderas-Demo $Carpeta (Marca-Leer 'tipo')
# IT-591: el adaptador de CFDI Express (sandbox) solo en la demo; si cambió, el servicio se reinicia con él y debe volver sano.
if (Fiscal-Demo $claveServicio (Marca-Leer 'tipo')) {
    Restart-Service -Name $NombreServicio -Force
    if (-not (Verificar-Instalacion)) { Fallar 'El servicio no volvió sano tras ajustar la facturación de la demo (IT-591). Vea el visor de eventos.' }
}

# IT-1179: solo con el servicio ya verificado; una corrida que falla no cierra el puerto por el que las PC todavía podrían entrar.
Quitar-ReglasAnteriores $NombreServicio $reglaFw

# ---------------------------------------------------------------- catálogos del SAT: con el servicio ya sano, y antes del primer respaldo
Cargar-Catalogos

# ---------------------------------------------------------------- respaldo programado: con el servicio ya sano (el primer respaldo informa a su base)
Guardar-Parametros
Configurar-Respaldo
Configurar-RenovacionCertificado
$candadoRespaldo.ReleaseMutex(); $candadoTomado = $false
$primerRespaldoFallo = $false
if ($RespaldoDestino -and $script:respaldoCambio) {
    Info 'Haciendo el primer respaldo para comprobar el destino y la clave.'
    # En un proceso aparte y con Windows PowerShell 5.1, igual que lo correrá el Programador de tareas.
    $r = Invoke-Nativo 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Carpeta 'respaldo.ps1'))
    Write-Host $r.Salida
    if ($r.Codigo -ne 0) { $primerRespaldoFallo = $true }
}

# ---------------------------------------------------------------- primera configuración (DEC-101)
if ($codigoPendiente -or $EmitirCodigo) {
    Write-Host ''
    Write-Host '== Código de activación de la primera PC (un solo uso, 15 minutos; no se guarda en el registro) =='
    $rc = Correr-Comando @('codigo-primera-pc', '--nombre', $PrimeraPcNombre, '--tipo', $PrimeraPcTipo, '--sucursal', $SucursalCodigo)
    if ($rc -ne 0) { Fallar "El servidor no entregó el código (ver su mensaje). Repita con: $Carpeta\comando.ps1 codigo-primera-pc --nombre ... --tipo ... --sucursal $SucursalCodigo [--confirmar]" }
}

Write-Host ''
Info "Instalación terminada. Versión $version, servicio $NombreServicio, https://$($hostsVerificacion[0]):$Puerto/"
Write-Host "Autoridad local (copie a las PCs el archivo, nunca la llave): $caCrt"
Write-Host "Huella SHA-256 de la autoridad (compárela en la PC antes de confiar): $huellaCa"
Write-Host 'Siguiente paso en cada PC: confiar-pc.ps1 (ver LEEME.md).'
if ($claveVersiones) { Info "Clave pública de versiones del central configurada (SHA-256 $(Huella-ClavePublica $claveVersiones))." }
else { Info 'Sin clave pública de versiones: esta sucursal rechazará toda versión que publique el central. Para ponerla, vuelva a correr este instalador con -ClavePublicaVersiones ARCHIVO.' }
# DEC-314 (ADR-018 decisión 9): una tarea diaria renueva el certificado del servidor; el instalador solo lo hace si falta, cambió la dirección o vence en menos de 30 días.
Write-Host "Certificado del servidor vigente hasta el $venceCert (autoridad local: hasta el $venceCa). Se renueva solo cada día desde 60 días antes; si la renovación falla, revise el registro de la tarea (LEEME, «Vigencia y renovación del certificado del servidor»)."
if ($autoridadRenovada) { Write-Warning 'N-03: la autoridad local es NUEVA. Corra confiar-pc.ps1 en CADA PC con el archivo y la huella de arriba; hasta entonces no abren la aplicación con confianza.' }
if ($autoridadSinLimite) { Write-Warning 'DEC-212, N-03: la autoridad local de esta instalación se creó sin límite de nombres; las PC confían en ella para cualquier sitio. No se cambia sola: repita con -RenovarAutoridad cuando pueda volver a correr confiar-pc.ps1 en cada PC (LEEME, «Autoridad local y sus nombres»).' }
if ($primerRespaldoFallo) { Write-Warning "El primer respaldo falló (ver arriba). Corrija el destino y pruebe con: powershell -File $Carpeta\respaldo.ps1" }
if ($script:claveRecuperacionNueva) {
    Write-Host ''
    Write-Host '== CLAVE DE RECUPERACIÓN DE LOS RESPALDOS (se muestra una sola vez; no se guarda en el registro) =='
    Write-Host ('   ' + (Clave-ParaMostrar $script:claveRecuperacionNueva))
    Write-Host 'Guárdela FUERA de este servidor (papel en un lugar seguro, gestor de contraseñas). Sin ella un respaldo no se puede restaurar en otro equipo.'
}
$script:instalacionTerminada = $true
} finally {
    if ($candadoTomado) { try { $candadoRespaldo.ReleaseMutex() } catch { } }
    # Si falla una restauración después de cargar la base, esa base (que estaba vacía y la cargó este instalador) se vacía para que la
    # restauración se pueda repetir (en un MySQL existente la base no se va con la carpeta).
    if ($script:baseCargada -and -not $script:instalacionTerminada -and (Test-Path $cnfApp)) {
        try { [void](Vaciar-Base $cnfMig $clienteMysql $BaseDatos) } catch { }
    }
    if (Test-Path $tmpMysql) { Remove-Item -Recurse -Force $tmpMysql -ErrorAction SilentlyContinue }
}
# DEC-257: instalada con aviso (código 4) si los catálogos del SAT no se cargaron; después del bloque finally, que ya limpió lo temporal.
if ($script:satFallo) {
    [Console]::Error.WriteLine('')
    [Console]::Error.WriteLine('================================================================')
    [Console]::Error.WriteLine('AVISO: CATÁLOGOS SAT PENDIENTES. La instalación terminó, pero los catálogos del SAT no se cargaron (la aplicación avisa al administrador).')
    $sat = $script:satDestino; if (-not $sat) { $sat = Join-Path $Carpeta 'catalogos\catalogos-sat.zip' }
    [Console]::Error.WriteLine("Para repetir la carga: $Carpeta\comando.ps1 cargar-catalogos-fiscales $sat")
    [Console]::Error.WriteLine('================================================================')
    exit 4
}
