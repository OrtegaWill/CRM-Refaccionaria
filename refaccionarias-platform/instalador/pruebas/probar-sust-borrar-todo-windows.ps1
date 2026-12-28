<#
IT-1191 (SPEC-INS-001 §2): desinstalar.ps1 con -BorrarTodo y sin -ConfirmoBorrarTodo se niega sin tocar nada. Corre una COPIA de desinstalar.ps1 y
lib\comun.ps1 (solo con la comprobación de administrador reemplazada) sobre una carpeta temporal, con los comandos de servicios, tareas, cortafuegos y
procesos sustituidos por funciones que solo anotan la llamada. No toca el equipo.
Uso: .\probar-sust-borrar-todo-windows.ps1 [-Guiones carpeta con desinstalar.ps1 y lib\comun.ps1]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }

$script:fallas = 0
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { $script:fallas++; Write-Host "FALLA  $Texto" } }

# Una lista por referencia: dentro de la copia, $script: sería el ámbito de la copia y las anotaciones se perderían.
$RegistroIT1191 = New-Object System.Collections.Generic.List[string]
function Anotar([string]$Texto) { $RegistroIT1191.Add($Texto) }
function Get-Service { param([string]$Name, $ErrorAction) Anotar "Get-Service $Name"; return [pscustomobject]@{ Name = $Name; Status = 'Running' } }
function Stop-Service { param([string]$Name, [switch]$Force, $ErrorAction) Anotar "Stop-Service $Name" }
function sc.exe { Anotar "sc.exe $args" }
function Get-ScheduledTask { param([string]$TaskName, $ErrorAction) Anotar "Get-ScheduledTask $TaskName"; return [pscustomobject]@{ TaskName = $TaskName } }
function Unregister-ScheduledTask { param([string]$TaskName, [switch]$Confirm) Anotar "Unregister-ScheduledTask $TaskName" }
function Get-NetFirewallRule { param([string]$DisplayName, $ErrorAction) Anotar "Get-NetFirewallRule $DisplayName"; return [pscustomobject]@{ DisplayName = $DisplayName } }
function Remove-NetFirewallRule { Anotar 'Remove-NetFirewallRule' }
function Get-Process { Anotar 'Get-Process' }
function Stop-Process { Anotar 'Stop-Process' }
# Antes de ejecutar nada: sin los sustitutos la copia tocaría el equipo.
foreach ($n in 'Get-Service', 'Stop-Service', 'sc.exe', 'Get-ScheduledTask', 'Unregister-ScheduledTask', 'Get-NetFirewallRule', 'Remove-NetFirewallRule', 'Get-Process', 'Stop-Process') {
    if ((Get-Command $n).CommandType -ne 'Function') { throw "FALLA  $n no está sustituido; no se ejecuta la copia para no tocar el equipo" }
}

# -Carpeta no admite espacios, acentos ni nombres cortos (~): la temporal del ejecutor o la ruta larga de la temporal del usuario; si esa ruta no sirve
# (p. ej. un usuario con espacio en el nombre), la carpeta pública.
$base = $env:RUNNER_TEMP; if (-not $base) { $base = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Temp' }
if ($base -notmatch '^[A-Za-z]:\\[A-Za-z0-9_.\\-]+$') { $base = $env:PUBLIC }
$T = Join-Path $base ('it1191-' + [Guid]::NewGuid().ToString('N'))
$ubicacion = (Get-Location).Path; $directorio = [Environment]::CurrentDirectory
New-Item -ItemType Directory $T | Out-Null
try {
    $copia = Join-Path $T 'guiones'; New-Item -ItemType Directory (Join-Path $copia 'lib') | Out-Null
    Copy-Item -LiteralPath (Join-Path $Guiones 'lib\comun.ps1') (Join-Path $copia 'lib\comun.ps1')
    $texto = [IO.File]::ReadAllText((Resolve-Path -LiteralPath (Join-Path $Guiones 'desinstalar.ps1')).Path)
    $admin = [regex]'(?m)^\$esAdmin = [^\r\n]*'
    if ($admin.Matches($texto).Count -ne 1) { throw 'FALLA  desinstalar.ps1 no tiene exactamente una línea $esAdmin = ...; no se ejecuta' }
    $desinstalar = Join-Path $copia 'desinstalar.ps1'
    [IO.File]::WriteAllText($desinstalar, $admin.Replace($texto, '$$esAdmin = $$true'), (New-Object System.Text.UTF8Encoding $true))

    $inst = Join-Path $T 'instalacion'
    foreach ($d in 'configuracion', 'secretos', 'datos') { New-Item -ItemType Directory (Join-Path $inst $d) | Out-Null }
    $senal = Join-Path $inst 'configuracion\parametros-instalacion.env'; [IO.File]::WriteAllText($senal, 'x')
    $testigo = Join-Path $inst 'datos\testigo.txt'; [IO.File]::WriteAllText($testigo, 'x')
    $servicio = 'PruebaIT1191-' + [Guid]::NewGuid().ToString('N')

    # 1 y 2
    $RegistroIT1191.Clear(); $mensaje = ''
    try { & $desinstalar -Carpeta $inst -NombreServicio $servicio -BorrarTodo | Out-Null } catch { $mensaje = $_.Exception.Message }
    Afirmar ($mensaje -ceq 'ERROR: -BorrarTodo borra la base y los respaldos; confírmelo con -ConfirmoBorrarTodo.') "1: sin -ConfirmoBorrarTodo se niega con su mensaje ($mensaje)"
    Afirmar ($RegistroIT1191.Count -eq 0) "2: no se llamó a ningún comando del equipo ($($RegistroIT1191 -join ' | '))"
    Afirmar ((Test-Path -LiteralPath $testigo) -and (Test-Path -LiteralPath $senal) -and (Test-Path -LiteralPath (Join-Path $inst 'secretos'))) '2: el testigo, la configuración y los secretos siguen'

    # 3: control. Se repone lo que hubiera borrado una copia defectuosa para que el control no sea vacuo.
    foreach ($d in 'configuracion', 'secretos', 'datos') { New-Item -ItemType Directory -Force (Join-Path $inst $d) | Out-Null }
    [IO.File]::WriteAllText($senal, 'x'); [IO.File]::WriteAllText($testigo, 'x')
    $RegistroIT1191.Clear(); $mensaje = ''
    try { & $desinstalar -Carpeta $inst -NombreServicio $servicio -BorrarTodo -ConfirmoBorrarTodo | Out-Null } catch { $mensaje = $_.Exception.Message }
    Afirmar (-not $mensaje -and -not (Test-Path -LiteralPath $inst)) "3: con los dos modificadores la carpeta desaparece $mensaje"
    foreach ($esperada in "Stop-Service $servicio", "sc.exe delete $servicio", "Unregister-ScheduledTask $servicio-respaldo", 'Remove-NetFirewallRule') {
        Afirmar ($RegistroIT1191 -ccontains $esperada) "3: los sustitutos anotaron «$esperada»"
    }
} finally {
    Set-Location -LiteralPath $ubicacion; [Environment]::CurrentDirectory = $directorio
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
if ($script:fallas) { throw "FALLA  IT-1191: $script:fallas aserción(es) sin cumplir" }
Write-Host 'IT-1191: todo pasa.'
