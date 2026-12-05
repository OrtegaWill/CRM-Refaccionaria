<#
IN-4: una inicialización de MySQL cortada se repara al repetir. Corre la función Instalar-MysqlLocal, tomada tal cual de instalar.ps1, con un MySQL
y unos servicios simulados dentro de una carpeta temporal: no instala nada ni toca el sistema. El corte es una excepción en el punto indicado (la
función no tiene nada que corra al salir, así que deja el disco como lo dejaría un corte).
Uso: .\probar-inicializacion-windows.ps1 [-Instalador ruta\instalar.ps1]
#>
param([string]$Instalador)
$ErrorActionPreference = 'Stop'
if (-not $Instalador) { $Instalador = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows\instalar.ps1' }
$tokens = $null; $errores = $null
$arbol = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath $Instalador).Path, [ref]$tokens, [ref]$errores)
$funcion = $arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Instalar-MysqlLocal' }, $true) | Select-Object -First 1
if (-not $funcion) { throw 'FALLA  IN-4: no está Instalar-MysqlLocal en instalar.ps1' }
Invoke-Expression $funcion.Extent.Text

function Afirmar($Condicion, [string]$Texto) { if (-not $Condicion) { throw "FALLA  $Texto" } }
function Info([string]$Texto) { }
function Fallar([string]$Texto) { throw "ERROR: $Texto" }
function Obtener-Secreto([string]$Carpeta, [string]$Nombre, [int]$Largo) { return 'ClaveDePrueba' }
function Escribir-SiCambia([string]$Ruta, [string]$Contenido) { [IO.File]::WriteAllText($Ruta, $Contenido); return $true }
function Escribir-Cnf([string]$Ruta, [string]$Anfitrion, [int]$PuertoMysql, [string]$Usuario, [string]$Clave) { }
# MySQL simulado: "completa" = la inicialización terminó; "clave-root" vacía = cuenta administradora sin proteger.
function Invoke-Sql([string]$Cnf, [string]$Sql, [string]$Base) {
    if ($script:corte -eq 'antes-de-proteger') { throw 'CORTE' }
    $f = Join-Path $ddir 'clave-root'
    if ((Get-Item -LiteralPath $f).Length -gt 0) { return @{ Codigo = 1; Salida = 'Access denied' } }
    [IO.File]::WriteAllText($f, ($Sql -replace "^.*IDENTIFIED BY '([^']*)'.*$", '$1'))
    if ($script:corte -eq 'despues-de-proteger') { throw 'CORTE' }
    return @{ Codigo = 0; Salida = '' }
}
function Invoke-Nativo([string]$Exe, [string[]]$Argumentos) {
    if ($Argumentos -contains '--initialize-insecure') {
        New-Item -ItemType Directory -Force -Path (Join-Path $ddir 'mysql') | Out-Null
        if ($script:corte -eq 'inicializando') { throw 'CORTE' }
        [IO.File]::WriteAllText((Join-Path $ddir 'completa'), '1')
        [IO.File]::WriteAllText((Join-Path $ddir 'clave-root'), '')
        $script:inicializaciones++
    }
    if ($Argumentos -contains '--install') { $script:servicio = 'Stopped' }
    return @{ Codigo = 0; Salida = 'mysqld is alive' }
}
function Get-Service { param([string]$Name, $ErrorAction) if ($script:servicio) { return New-Object psobject -Property @{ Status = $script:servicio } } }
function Set-Service { param([string]$Name, $StartupType) }
function Start-Service { param([string]$Name) if (-not (Test-Path -LiteralPath (Join-Path $ddir 'completa'))) { throw 'MySQL no arranca con la carpeta a medias' }; $script:servicio = 'Running' }
function Stop-Service { param([string]$Name, [switch]$Force) $script:servicio = 'Stopped' }

$T = Join-Path ([IO.Path]::GetTempPath()) ('in4-' + [Guid]::NewGuid().ToString('N'))
$raizDelSistema = $env:SystemRoot
try {
    if (-not $env:SystemRoot) {  # fuera de Windows: la función solo comprueba que este archivo exista
        $env:SystemRoot = Join-Path $T 'sistema'
        New-Item -ItemType Directory -Force -Path (Join-Path $env:SystemRoot 'System32') | Out-Null
        [IO.File]::WriteAllText((Join-Path $env:SystemRoot 'System32\vcruntime140.dll'), '')
    }
    function Preparar([string]$Nombre) {
        $script:Carpeta = Join-Path $T $Nombre
        foreach ($d in @('mysql\bin', 'datos', 'sec', 'tmp')) { New-Item -ItemType Directory -Force -Path (Join-Path $script:Carpeta $d) | Out-Null }
        [IO.File]::WriteAllText((Join-Path $script:Carpeta 'mysql\bin\mysqld.exe'), '')
        $script:sec = Join-Path $script:Carpeta 'sec'; $script:tmpMysql = Join-Path $script:Carpeta 'tmp'; $script:cnfAdmin = Join-Path $script:tmpMysql 'admin.cnf'
        $script:ddir = Join-Path $script:Carpeta 'datos\mysql'
        $script:servicio = $null; $script:inicializaciones = 0
    }
    $MysqlPuerto = 3399; $BaseDatos = 'plataforma'; $servicioMysql = 'PruebaMySQL'; $PaqueteMysql = ''; $Paquete = $T
    foreach ($c in @('inicializando', 'antes-de-proteger', 'despues-de-proteger')) {
        Preparar $c
        $script:corte = $c; $cortado = $false
        try { Instalar-MysqlLocal } catch { if ("$_" -notmatch 'CORTE') { throw }; $cortado = $true }
        Afirmar $cortado "IN-4 ($c): el corte simulado no ocurrió"
        $script:corte = ''
        Instalar-MysqlLocal
        Afirmar ([IO.File]::ReadAllText((Join-Path $ddir 'clave-root')) -ceq 'ClaveDePrueba') "IN-4 ($c): tras repetir, la cuenta administradora quedó sin proteger"
        Afirmar (-not (Test-Path -LiteralPath (Join-Path $Carpeta 'datos\mysql-sin-proteger'))) "IN-4 ($c): tras terminar quedó la marca de inicialización sin terminar"
        Write-Host "PASA   IN-4: cortada $c, la repetición deja MySQL inicializado y la cuenta administradora protegida"
    }
    [IO.File]::WriteAllText((Join-Path $ddir 'dato-de-la-sucursal'), '1')
    $n = $script:inicializaciones
    Instalar-MysqlLocal
    Afirmar ((Test-Path -LiteralPath (Join-Path $ddir 'dato-de-la-sucursal')) -and $script:inicializaciones -eq $n) 'IN-4: repetir una instalación completa rehízo la carpeta de datos'
    Write-Host 'PASA   IN-4: repetir una inicialización terminada no toca la carpeta de datos'
    # Revisión de IT-242: si queda la marca pero MySQL ya tiene la base de la plataforma, no se rehace ni se borra nada.
    New-Item -ItemType Directory -Force -Path (Join-Path $ddir 'plataforma') | Out-Null
    [IO.File]::WriteAllText((Join-Path $Carpeta 'datos\mysql-sin-proteger'), "1`n")
    $mensaje = ''; try { Instalar-MysqlLocal } catch { $mensaje = "$_" }
    Afirmar ($mensaje -match 'IN-4: está la marca' -and (Test-Path -LiteralPath (Join-Path $ddir 'dato-de-la-sucursal'))) "IN-4: con la base ya creada, la marca no debe borrar la carpeta de datos ($mensaje)"
    Write-Host 'PASA   IN-4: una marca junto a una base ya creada no borra nada: el instalador se detiene'
} finally {
    $env:SystemRoot = $raizDelSistema
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
