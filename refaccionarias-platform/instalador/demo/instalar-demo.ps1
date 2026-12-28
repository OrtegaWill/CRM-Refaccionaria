<#
INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN para Windows (SPEC-DEMO-001 §6.5, §7; IT-445). ENVUELVE al instalador real (..\instalar.ps1) sin modificarlo:
comprueba el paquete y se niega ante cualquier instalación, carpeta o base que no sea DEMO (R6, §7.2); carga la base precargada con -RestaurarBase del
instalador real; asigna contraseñas temporales aleatorias con el preparador y las muestra UNA sola vez, por pantalla (R5).
Corre desde la carpeta demo\ del paquete DEMO, como administrador. Datos de la organización, la sucursal y los usuarios: demo\manifiesto-demo.json.
Códigos de salida: 0 correcto; 3 se niega (no cambió nada); 1 falló un paso después de empezar; 4 instalada con aviso (los catálogos del SAT no se cargaron).
IT-486: es el MODO 3 del instalador (instalar.ps1 -Modo 3 llama a este guion); marca la base como demo, sin caducidad.
Uso: .\instalar-demo.ps1 -Direccion localhost [-Puerto 8443] [-Carpeta C:\PlataformaDemo] [-NombreServicio PlataformaDemo] [-BaseDatos demo_plataforma]
     [-MysqlPuerto 3307] [-PrimeraPcNombre 'PC Principal'] [-PrimeraPcTipo administracion] [-JuntoAOtraInstalacion]
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Direccion,
    [int]$Puerto = 8443,
    [string]$Carpeta = 'C:\PlataformaDemo',
    [string]$NombreServicio = 'PlataformaDemo',
    [string]$BaseDatos = 'demo_plataforma',
    [int]$MysqlPuerto = 3307,
    [string]$PrimeraPcNombre = 'PC Principal',
    [ValidateSet('caja', 'mostrador', 'almacen', 'administracion')][string]$PrimeraPcTipo = 'administracion',
    [switch]$JuntoAOtraInstalacion
)
$ErrorActionPreference = 'Stop'
$Demo = Split-Path -Parent $MyInvocation.MyCommand.Path
$Paquete = Split-Path -Parent $Demo
. (Join-Path $Paquete 'lib\comun.ps1')
. (Join-Path $Demo 'lib\demo-comun.ps1')

if ($Puerto -lt 1 -or $Puerto -gt 65535 -or $MysqlPuerto -lt 1 -or $MysqlPuerto -gt 65535 -or $Puerto -eq $MysqlPuerto) { [Console]::Error.WriteLine('Los puertos no son válidos o son iguales.'); exit 2 }
if ($NombreServicio -notmatch '^[A-Za-z][A-Za-z0-9]{1,24}$') { [Console]::Error.WriteLine('-NombreServicio: letras y números (2 a 25).'); exit 2 }
if ($BaseDatos -notmatch '^[A-Za-z][A-Za-z0-9_]{0,40}$') { [Console]::Error.WriteLine('-BaseDatos: letras, números y guion bajo.'); exit 2 }
if ($Carpeta -notmatch '^[A-Za-z]:\\[A-Za-z0-9_.\\-]+$' -or $Carpeta -match '\.\.') { [Console]::Error.WriteLine('-Carpeta debe ser una ruta absoluta sin espacios (por ejemplo C:\PlataformaDemo).'); exit 2 }
$Carpeta = [IO.Path]::GetFullPath($Carpeta).TrimEnd('\')   # normaliza (.\, \\, mayúsculas) antes de comparar con producción

# ---------------------------------------------------------------- verificaciones: NINGUNA cambia nada (§7.1 paso 1, §7.2)
Demo-VerificarRequisitos
$m = Demo-VerificarPaquete $Paquete $Demo
# IT-588 (DEC-270): el paquete es de demostración por su manifiesto del generador, no por «DEMO» en los nombres (igual que demo-comun.sh).
if ([string]::IsNullOrWhiteSpace([string]$m.organizacion.nombre) -or [string]::IsNullOrWhiteSpace([string]$m.versionGenerador)) { Demo-Niega 'el manifiesto no es de un paquete de demostración (sin organización o sin versionGenerador).' }
$admin = @($m.usuarios | Where-Object { $_.activo -and $_.rol -like '*dministrador*' }) | Select-Object -First 1
if (-not $admin) { Demo-Niega 'el manifiesto no trae un administrador activo.' }
Demo-VerificarProteccion

Write-Host '================================================================'
Write-Host ' INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN — no usar en operación'
Write-Host " Datos ficticios. Base '$BaseDatos', carpeta '$Carpeta', servicio '$NombreServicio', puertos $Puerto (HTTPS) y $MysqlPuerto (MySQL propio)."
Write-Host " Organización: $($m.organizacion.nombre) · sucursal $($m.sucursal.codigo). Historial del $($m.historial.desde) al $($m.historial.hasta)."
Write-Host '================================================================'
Demo-Log "inicio: servicio=$NombreServicio base=$BaseDatos carpeta=$Carpeta puerto=$Puerto mysql-puerto=$MysqlPuerto"

# ---------------------------------------------------------------- instalador real, con la base precargada
$moneda = [string]$m.organizacion.moneda
$precios = 'no'; if ($m.organizacion.preciosConImpuesto) { $precios = 'si' }
$parametros = @{
    SucursalNombre = [string]$m.sucursal.nombre; SucursalCodigo = [string]$m.sucursal.codigo; Direccion = $Direccion; Puerto = $Puerto; Carpeta = $Carpeta
    NombreServicio = $NombreServicio; BaseDatos = $BaseDatos; Organizacion = [string]$m.organizacion.nombre; RazonSocial = [string]$m.organizacion.razonSocial
    IdentificadorFiscal = [string]$m.organizacion.identificadorFiscal; Moneda = $moneda; ZonaHoraria = [string]$m.organizacion.zonaHoraria
    PreciosConImpuesto = $precios; AdminNombreAcceso = [string]$admin.nombreAcceso; AdminNombre = [string]$admin.nombre
    PrimeraPcNombre = $PrimeraPcNombre; PrimeraPcTipo = $PrimeraPcTipo; Mysql = 'instalar'; MysqlPuerto = $MysqlPuerto
    RestaurarBase = (Join-Path $Demo 'demo.sql.gz'); ModoInstalacion = '3'
}
Write-Host '== Instalador real (con la base DEMO precargada)'
$ocultar = $false
$satPendiente = $false
try {
    $global:LASTEXITCODE = 0
    $env:PLATAFORMA_DEMO_ENVOLTORIO = '1'
    & (Join-Path $Paquete 'instalar.ps1') @parametros *>&1 | ForEach-Object { Write-Host (Demo-FiltrarLinea "$_" ([ref]$ocultar)) }
    $rcReal = $LASTEXITCODE
    if ($rcReal -eq 3) { Demo-Log 'instalador real: se niega (3)'; [Console]::Error.WriteLine('ERROR: el instalador se negó a instalar la demo (la base no está vacía); no se cambió nada.'); exit 3 }
    if ($rcReal -eq 4) { $satPendiente = $true; Demo-Log 'catálogos SAT: pendientes'; [Console]::Error.WriteLine('AVISO: la instalación sigue, pero los catálogos del SAT quedaron pendientes (ver el aviso de arriba).') }
    elseif ($rcReal -ne 0 -and $null -ne $rcReal) { throw "el instalador real salió con código $rcReal" }
} catch {
    Demo-Log 'instalador real: falló'
    [Console]::Error.WriteLine("ERROR: el instalador real falló: $_")
    [Console]::Error.WriteLine("Vea $Carpeta\registro\instalacion.log. Para empezar de cero use desinstalar.ps1 -BorrarTodo -ConfirmoBorrarTodo.")
    exit 1
}
Demo-Log 'instalador real: correcto'

# ---------------------------------------------------------------- verificación de datos y salud
Write-Host '== Verificación de datos'
$comando = Join-Path $Carpeta 'comando.ps1'
$vd = Invoke-Nativo $comando @('verificar-datos')
if ($vd.Codigo -ne 0 -or $vd.Salida -notmatch 'Resultado: PASA') { Write-Host $vd.Salida; Demo-Log 'verificar-datos: FALLA'; [Console]::Error.WriteLine('ERROR: verificar-datos no pasó.'); exit 1 }
Demo-Log 'verificar-datos: PASA'; Write-Host 'verificar-datos: PASA'
$salud = Obtener-Https 'localhost' $Puerto '/api/v1/core/salud' (Join-Path $Carpeta 'pki\autoridad-local.crt')
if ("$salud" -notmatch '"estado":"ok"') { Demo-Log 'salud: falla'; [Console]::Error.WriteLine('ERROR: la salud del servidor no respondió ok.'); exit 1 }
Demo-Log 'salud: ok'; Write-Host 'salud: ok'

# ---------------------------------------------------------------- contraseñas temporales y código de la PC: solo por pantalla
$prep = Join-Path $Demo 'preparador\Plataforma.Herramientas.PreparadorDemo.exe'
if (-not (Test-Path -LiteralPath $prep)) { Demo-Log 'preparador: no está'; [Console]::Error.WriteLine("ERROR: falta el preparador de contraseñas ($prep)."); exit 1 }
New-Item -ItemType Directory -Force (Join-Path $Carpeta 'demo') | Out-Null
Copy-Item -LiteralPath (Join-Path $Demo 'manifiesto-demo.json') (Join-Path $Carpeta 'demo\manifiesto-demo.json') -Force
Write-Host ''
Write-Host '== Contraseñas temporales (se muestran UNA sola vez; no se guardan en ningún archivo)'
# El preparador usa la configuración del servicio instalado (como comando.ps1): su entorno, sin abrir red.
$entorno = (Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$NombreServicio" -Name Environment).Environment
# IT-591: las variables del adaptador de CFDI Express (Fiscal-Demo) no pasan al preparador, que las rechaza (R6); en Linux tampoco le llegan.
$entorno = @($entorno | Where-Object { -not $_.StartsWith('Plataforma__Fiscal__CfdiExpress__', [StringComparison]::Ordinal) })
foreach ($linea in $entorno) { $i = $linea.IndexOf('='); [Environment]::SetEnvironmentVariable($linea.Substring(0, $i), $linea.Substring($i + 1), 'Process') }
Push-Location (Join-Path $Carpeta 'servidor')
$ErrorActionPreference = 'Continue'
try { & $prep preparar --manifiesto (Join-Path $Carpeta 'demo\manifiesto-demo.json') | ForEach-Object { Write-Host "$_" }; $rcPrep = $LASTEXITCODE } finally { Pop-Location; $ErrorActionPreference = 'Stop' }
if ($rcPrep -ne 0) { Demo-Log "preparador: falló ($rcPrep)"; [Console]::Error.WriteLine("ERROR: el preparador de contraseñas falló (código $rcPrep); no se muestra ninguna contraseña."); exit 1 }
Demo-Log 'preparador: contraseñas asignadas (no se registran)'

Write-Host ''
Write-Host '== Código de activación de la primera PC (un solo uso, 15 minutos; no se guarda)'
$cod = Invoke-Nativo $comando @('codigo-primera-pc', '--nombre', $PrimeraPcNombre, '--tipo', $PrimeraPcTipo, '--sucursal', [string]$m.sucursal.codigo, '--confirmar')
if ($cod.Codigo -ne 0) { Demo-Log "codigo-primera-pc: falló ($($cod.Codigo))"; [Console]::Error.WriteLine("ERROR: no se obtuvo el código de la PC (código $($cod.Codigo))."); exit 1 }
foreach ($l in ($cod.Salida -split "`r?`n")) { if ($l -and -not $l.StartsWith('{')) { Write-Host $l } }
Demo-Log 'codigo-primera-pc: emitido (no se registra)'

# ---------------------------------------------------------------- pantalla final
Write-Host ''
Write-Host '================================================================'
Write-Host ' INSTALACIÓN DE DEMOSTRACIÓN TERMINADA — datos ficticios, no usar en operación'
Write-Host " URL: https://$(($Direccion -split ',')[0]):$Puerto/"
Write-Host " Autoridad local: $Carpeta\pki\autoridad-local.crt"
Write-Host ' Las contraseñas y el código de arriba no se volverán a mostrar. Para regenerarlas: desinstalar y volver a instalar.'
Write-Host '================================================================'
Demo-Log 'fin: correcto'
if ($satPendiente) { exit 4 }
exit 0
