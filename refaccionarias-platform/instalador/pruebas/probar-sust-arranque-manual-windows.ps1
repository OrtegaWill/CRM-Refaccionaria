<#
IT-1193 (SPEC-INS-001 §2, DEC-214 punto 4): el arranque del servicio pasa a manual ANTES de detener y volcar, y antes de volver a detener una versión
restaurada que no responde. Corre las funciones tomadas tal cual de instalar.ps1 con el servicio, el volcado y la restauración simulados: cada sustituto
anota el tipo de inicio y el estado en el instante de la llamada. No instala nada ni toca servicios.
Uso: .\probar-sust-arranque-manual-windows.ps1 [-Guiones carpeta con instalar.ps1]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }
function Tomar([string]$Nombre) {
    $t = $null; $e = $null
    $arbol = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath (Join-Path $Guiones 'instalar.ps1')).Path, [ref]$t, [ref]$e)
    $f = $arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $Nombre }, $true) | Select-Object -First 1
    if (-not $f) { throw "FALLA  no está $Nombre en instalar.ps1" }
    return $f.Extent.Text
}
foreach ($n in 'Conservar-BaseActual', 'Volver-ALaPrevia') { Invoke-Expression (Tomar $n) }

$script:fallas = 0
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { $script:fallas++; Write-Host "FALLA  $Texto" } }

# Sustitutos. La foto es «nombre inicio estado» tal como estaban al entrar.
function Anotar([string]$Nombre) { $script:llamadas += "$Nombre $($script:inicio) $($script:estado)" }
function Set-Service { param([string]$Name, $StartupType) Anotar 'Set-Service'; if ($script:fijarFalla) { throw 'Acceso denegado' }; $script:inicio = "$StartupType" }
function Detener-Servicio { Anotar 'Detener-Servicio'; $script:estado = 'Stopped' }
function Volcar-Base { Anotar 'Volcar-Base'; if ($script:volcadoFalla) { throw 'No hay espacio en el disco' }; return $true }
function Restaurar-Archivos { Anotar 'Restaurar-Archivos' }
function Restaurar-Base([string]$Gz) { Anotar 'Restaurar-Base'; return $true }
function Restaurar-Privilegios { Anotar 'Restaurar-Privilegios' }
function Arrancar-Y-Verificar { Anotar 'Arrancar-Y-Verificar'; $script:inicio = 'Automatic'; $script:estado = 'Running'; return $false }
function Info([string]$Texto) { Write-Host $Texto }
function Fallar([string]$Texto) { throw "ERROR: $Texto" }
foreach ($n in 'Set-Service', 'Detener-Servicio', 'Volcar-Base', 'Restaurar-Archivos', 'Restaurar-Base', 'Restaurar-Privilegios', 'Arrancar-Y-Verificar', 'Info', 'Fallar') {
    if ((Get-Command $n).CommandType -ne 'Function') { throw "FALLA  $n no está sustituido; no se llama nada para no tocar el equipo" }
}

# El servicio de partida: en marcha y con arranque automático.
function Preparar { $script:llamadas = @(); $script:inicio = 'Automatic'; $script:estado = 'Running'; $script:fijarFalla = $false; $script:volcadoFalla = $false }
function Foto([string]$Nombre) { return (@($script:llamadas | Where-Object { $_ -like "$Nombre *" }) -join ' | ') }
function Probar-Conservar([string]$Momento) {
    try { [void](Conservar-BaseActual $Momento); return '' } catch { return "$_" }
}

$T = Join-Path ([IO.Path]::GetTempPath()) ('it1193-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
try {
    $NombreServicio = 'PruebaIT1193-' + [Guid]::NewGuid().ToString('N'); $Carpeta = $T; $resp = Join-Path $T 'respaldos'; New-Item -ItemType Directory $resp | Out-Null
    $cnfMig = Join-Path $T 'migrar.cnf'; $dumpMysql = 'mysqldump-simulado'; $BaseDatos = 'plataforma'
    $marcaActualizacion = Join-Path $T 'actualizacion-en-curso'; [IO.File]::WriteAllText($marcaActualizacion, 'x')

    foreach ($momento in 'volver-atras', 'recuperar') {
        # 1
        Preparar; $error1 = Probar-Conservar $momento
        Afirmar (-not $error1) "1 ($momento): el volcado completo no falla $error1"
        Afirmar ((Foto 'Detener-Servicio') -ceq 'Detener-Servicio Manual Running') "1 ($momento): al detener, el arranque ya es manual ($(Foto 'Detener-Servicio'))"
        Afirmar ((Foto 'Volcar-Base') -ceq 'Volcar-Base Manual Stopped') "1 ($momento): al volcar, manual y detenido ($(Foto 'Volcar-Base'))"
        # 2
        Preparar; $script:volcadoFalla = $true; $error2 = Probar-Conservar $momento
        Afirmar ($error2 -match 'No se pudo volcar la base actual') "2 ($momento): el volcado interrumpido se informa como falla"
        Afirmar ((Foto 'Volcar-Base') -ceq 'Volcar-Base Manual Stopped') "2 ($momento): la foto al volcar es la misma ($(Foto 'Volcar-Base'))"
        Afirmar (@($script:llamadas -like 'Restaurar-*').Count -eq 0 -and @($script:llamadas -like 'Arrancar-*').Count -eq 0) "2 ($momento): no se restaura ni se arranca nada"
        Afirmar ($script:inicio -eq 'Manual' -and $script:estado -eq 'Stopped') "2 ($momento): queda en manual y detenido ($script:inicio, $script:estado)"
    }

    # 3
    Preparar; $script:fijarFalla = $true; $error3 = Probar-Conservar 'recuperar'
    Afirmar ($error3 -match 'No se pudo quitar el arranque automático') '3: si no se puede fijar el arranque manual, se informa como falla'
    Afirmar (-not (Foto 'Volcar-Base')) "3: no se vuelca ($(Foto 'Volcar-Base'))"

    # 4: Volver-ALaPrevia también detiene al principio; lo que cuenta es la detención posterior a la verificación que falla.
    Preparar; $previo = Join-Path $resp 'previo.sql.gz'; [IO.File]::WriteAllText($previo, 'x')
    $error4 = ''; try { Volver-ALaPrevia $previo 'fin' } catch { $error4 = "$_" }
    $desde = [Array]::IndexOf([string[]]$script:llamadas, ($script:llamadas -like 'Arrancar-Y-Verificar *' | Select-Object -First 1))
    Afirmar ($desde -ge 0 -and $error4 -match 'H2: .*DETENIDO') '4: la versión restaurada se intenta arrancar y, como no responde, se informa'
    $despues = @(); if ($desde -ge 0) { $despues = @($script:llamadas | Select-Object -Skip ($desde + 1) | Where-Object { $_ -like 'Detener-Servicio *' }) }
    Afirmar (($despues -join ' | ') -ceq 'Detener-Servicio Manual Running') "4: la detención posterior ya ve el arranque manual ($($despues -join ' | '))"
    Afirmar ($script:inicio -eq 'Manual' -and $script:estado -eq 'Stopped') "4: queda en manual y detenido ($script:inicio, $script:estado)"
} finally {
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
if ($script:fallas) { throw "FALLA  IT-1193: $script:fallas aserción(es) sin cumplir" }
Write-Host 'IT-1193: todo pasa.'
