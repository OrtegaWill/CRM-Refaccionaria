<#
IT-1199 (SPEC-INS-001 §5 y N-01): instalar.ps1 se niega sin permisos de administrador y en un sistema no soportado, y no migra una base con datos sin
respaldo. Las negativas corren sobre una COPIA de instalar.ps1 y lib\ con la comprobación de administrador reemplazada y un CENTINELA justo después de
las validaciones de administrador y de sistema: la copia nunca pasa de ahí. Respaldar-AntesDeMigrar se toma por AST y corre con sustitutos. No toca el equipo.
Uso: .\probar-sust-negativas-instalar-windows.ps1 [-Guiones carpeta con instalar.ps1 y lib\]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }

$script:fallas = 0
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { $script:fallas++; Write-Host "FALLA  $Texto" } }

$T = Join-Path ([IO.Path]::GetTempPath()) ('it1199-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
try {
    # ------------------------------------------------------------ 5.02 y 5.03: negativas sobre una copia
    $texto = [IO.File]::ReadAllText((Resolve-Path -LiteralPath (Join-Path $Guiones 'instalar.ps1')).Path)
    $admin = [regex]'(?m)^\$esAdmin = [^\r\n]*'
    $sistema = [regex]'(?ms)^if \(\$env:OS -ne [^\r\n]*\{\r?\n.*?^\}'
    if ($admin.Matches($texto).Count -ne 1) { throw 'FALLA  instalar.ps1 no tiene exactamente una línea $esAdmin = ...; no se ejecuta' }
    if ($sistema.Matches($texto).Count -ne 1) { throw 'FALLA  instalar.ps1 no tiene exactamente una validación de sistema; no se ejecuta' }

    # Corre la copia en un proceso hijo del mismo PowerShell. $Antes: líneas previas en el hijo (solo para 5.03).
    function Correr-Copia([string]$EsAdmin, [string]$Antes) {
        $copia = Join-Path $T ([Guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $copia | Out-Null
        Copy-Item -Recurse -LiteralPath (Join-Path $Guiones 'lib') (Join-Path $copia 'lib')
        $cambiado = $admin.Replace($texto, "`$`$esAdmin = `$`$$EsAdmin")
        $cambiado = $sistema.Replace($cambiado, "`$0`r`nthrow 'CENTINELA: pasó las validaciones'")
        if ([regex]::Matches($cambiado, "(?m)^\`$esAdmin = \`$$EsAdmin\r?$").Count -ne 1 -or [regex]::Matches($cambiado, "(?m)^throw 'CENTINELA: ").Count -ne 1) { throw 'FALLA  la copia quedó sin sus dos reemplazos; no se ejecuta' }
        $guion = Join-Path $copia 'instalar.ps1'
        [IO.File]::WriteAllText($guion, $cambiado, (New-Object System.Text.UTF8Encoding $true))
        $destino = Join-Path $copia 'instalacion'
        $hijo = Join-Path $copia 'hijo.ps1'
        # El hijo escribe él mismo el mensaje: PowerShell 5.1 y 7 parten y adornan distinto el error no atrapado.
        $lineas = @($Antes,
            "try { & '$($guion -replace "'", "''")' -Carpeta '$($destino -replace "'", "''")' -Direccion 'servidor-prueba' -SucursalNombre 'Prueba' -SucursalCodigo 'S1' -Organizacion 'Prueba' -RazonSocial 'Prueba' -IdentificadorFiscal 'XAXX010101000' -Moneda MXN -ZonaHoraria 'America/Mexico_City' -PreciosConImpuesto si -AdminNombreAcceso 'admin' -AdminNombre 'Prueba' -PrimeraPcNombre 'Caja 1' -PrimeraPcTipo caja } catch { [Console]::Out.WriteLine(`$_.Exception.Message); exit 1 }")
        [IO.File]::WriteAllLines($hijo, [string[]]$lineas, (New-Object System.Text.UTF8Encoding $true))
        $salida = Join-Path $copia 'salida.txt'; $errores = Join-Path $copia 'errores.txt'
        $p = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList '-NoProfile', '-NonInteractive', '-File', "`"$hijo`"" -NoNewWindow -PassThru -RedirectStandardOutput $salida -RedirectStandardError $errores
        $null = $p.Handle # sin esto, Windows PowerShell 5.1 pierde el código de salida
        if (-not $p.WaitForExit(120000)) { $p.Kill(); throw 'FALLA  la copia no terminó en 120 s' }
        $todo = (@(Get-Content -LiteralPath $salida) + @(Get-Content -LiteralPath $errores)) -join "`n"
        return [pscustomobject]@{ Codigo = $p.ExitCode; Salida = $todo; ExisteCarpeta = (Test-Path -LiteralPath $destino) }
    }

    $r = Correr-Copia 'false' ''
    Afirmar ($r.Codigo -ne 0 -and $r.Salida -match 'Se necesitan permisos de administrador' -and $r.Salida -notmatch 'CENTINELA' -and -not $r.ExisteCarpeta) "1: sin administrador se niega y no crea -Carpeta (código $($r.Codigo))"
    $r = Correr-Copia 'true' "`$env:OS = 'Otro'"
    Afirmar ($r.Codigo -ne 0 -and $r.Salida -match 'Sistema no soportado' -and $r.Salida -notmatch 'CENTINELA' -and -not $r.ExisteCarpeta) "2: en un sistema no soportado se niega y no crea -Carpeta (código $($r.Codigo))"
    $r = Correr-Copia 'true' ''
    Afirmar ($r.Salida -match 'CENTINELA' -and $r.Salida -notmatch 'Se necesitan permisos|Sistema no soportado') "3: control, con administrador y este sistema las validaciones dejan pasar (código $($r.Codigo))"

    # ------------------------------------------------------------ 5.20 y 5.21: Respaldar-AntesDeMigrar con sustitutos
    $t1 = $null; $e1 = $null
    $arbol = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath (Join-Path $Guiones 'instalar.ps1')).Path, [ref]$t1, [ref]$e1)
    $f = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Respaldar-AntesDeMigrar' }, $true))
    if ($f.Count -ne 1) { throw "FALLA  no está exactamente una vez Respaldar-AntesDeMigrar en instalar.ps1 ($($f.Count))" }
    Invoke-Expression $f[0].Extent.Text

    # Lista por referencia: los destinos que recibe Volcar-Base.
    $volcados = New-Object System.Collections.Generic.List[string]
    $caso = @{ Vacia = 0; Volcado = $true }
    function Base-Vacia { return $caso.Vacia }
    function Volcar-Base { $volcados.Add([string]$args[3]); return $caso.Volcado }
    function Info { param($Texto) }
    function Fallar([string]$Texto) { throw "ERROR: $Texto" }
    foreach ($n in 'Base-Vacia', 'Volcar-Base', 'Info', 'Fallar') {
        if ((Get-Command $n).CommandType -ne 'Function') { throw "FALLA  $n no está sustituido; no se ejecuta la función" }
    }
    $cnfMig = Join-Path $T 'migracion.cnf'; $clienteMysql = 'mysql-sustituto'; $dumpMysql = 'mysqldump-sustituto'; $BaseDatos = 'plataforma'
    $resp = Join-Path $T 'respaldos'; New-Item -ItemType Directory $resp | Out-Null

    function Correr-Respaldo([int]$Vacia, [bool]$Volcado) {
        $caso.Vacia = $Vacia; $caso.Volcado = $Volcado; $volcados.Clear(); $script:respaldoInstalacion = $null
        try { Respaldar-AntesDeMigrar | Out-Null; return '' } catch { return $_.Exception.Message }
    }

    $m = Correr-Respaldo 0 $true
    Afirmar (-not $m -and $volcados.Count -eq 0 -and $null -eq $script:respaldoInstalacion) "4: base vacía, sin volcado ni respaldo (volcados: $($volcados.Count)) $m"
    $m = Correr-Respaldo 1 $false
    Afirmar ($m -match 'no se pudo respaldar antes de migrar' -and $volcados.Count -eq 1 -and $null -eq $script:respaldoInstalacion) "5: base con datos y volcado fallido, se niega ($m)"
    $m = Correr-Respaldo 2 $true
    Afirmar ($m -match 'no se pudo comprobar' -and $volcados.Count -eq 0) "5: sin poder comprobar la base, se niega sin volcar (volcados: $($volcados.Count)) ($m)"
    $m = Correr-Respaldo 1 $true
    Afirmar (-not $m -and $volcados.Count -eq 1 -and $script:respaldoInstalacion -ceq $volcados[0]) "5: control, base con datos y volcado correcto, queda anotado el respaldo $m"
} finally {
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
if ($script:fallas) { throw "FALLA  IT-1199: $script:fallas aserción(es) sin cumplir" }
Write-Host 'IT-1199: todo pasa.'
