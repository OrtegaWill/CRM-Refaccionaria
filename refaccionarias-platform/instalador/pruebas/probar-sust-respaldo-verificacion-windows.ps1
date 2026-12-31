<#
IT-1192 (SPEC-INS-001 §2.1): un respaldo que no pasa su verificación cuenta como fallido. Corre respaldo.ps1 de verdad, en un proceso hijo,
desde una instalación falsa en una carpeta temporal: sin permisos de administrador, DPAPI, MySQL, tareas programadas ni cambios de permisos.
Uso: .\probar-sust-respaldo-verificacion-windows.ps1 [-Guiones carpeta con respaldo.ps1 y lib\]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }
$Guiones = (Resolve-Path -LiteralPath $Guiones).Path
. (Join-Path $Guiones 'lib\comun.ps1')
. (Join-Path $Guiones 'lib\cifrado.ps1')

$fallos = New-Object System.Collections.Generic.List[string]
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { Write-Host "FALLA  $Texto"; $fallos.Add($Texto) } }

# Sustitutos: se agregan al final de la copia de cifrado.ps1, que respaldo.ps1 carga después de comun.ps1.
$sustitutos = @'

# ---- sustitutos de la prueba IT-1192
function Proteger-Ruta([string]$Ruta, [string[]]$ExtraSid, [string]$Permiso) { }
function Nueva-CarpetaProtegida([string]$Ruta) { [void][IO.Directory]::CreateDirectory($Ruta) }
function Leer-Protegido([string]$Ruta) { return [IO.File]::ReadAllText($Ruta).Trim() }
function Mismo-Volumen([string]$A, [string]$B) { return $false }
function Volcar-Base([string]$Cnf, [string]$Mysqldump, [string]$Base, [string]$Destino) {
    $sql = "-- volcado de prueba`nCREATE TABLE prueba (id INT);`n"
    if ($env:PRUEBA_IT1192_MODO -ne 'cortado') { $sql += "-- Dump completed on 2026-01-01`n" }
    $bytes = [Text.Encoding]::UTF8.GetBytes($sql)
    $sal = [IO.File]::Create($Destino)
    try { $z = New-Object IO.Compression.GZipStream($sal, [IO.Compression.CompressionMode]::Compress); try { $z.Write($bytes, 0, $bytes.Length) } finally { $z.Dispose() } }
    finally { $sal.Dispose() }
    return $true
}
${function:Cifrar-ArchivoReal} = ${function:Cifrar-Archivo}
function Cifrar-Archivo([string]$Entrada, [string]$Salida, [string]$Clave) {
    Cifrar-ArchivoReal $Entrada $Salida $Clave
    if ($env:PRUEBA_IT1192_MODO -eq 'alterado') {
        $b = [IO.File]::ReadAllBytes($Salida); $i = [int][Math]::Floor($b.Length / 2); $b[$i] = $b[$i] -bxor 1
        [IO.File]::WriteAllBytes($Salida, $b)
    }
}
'@

$interprete = (Get-Process -Id $PID).Path
$T = Join-Path ([IO.Path]::GetTempPath()) ('it1192-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
$modoAnterior = $env:PRUEBA_IT1192_MODO

# Arma la instalación falsa y su destino, corre el respaldo y devuelve lo que se observa.
function Correr-Respaldo([string]$Modo) {
    $inst = Join-Path $T "$Modo\instalacion"; $destino = Join-Path $T "$Modo\destino"
    foreach ($d in 'lib', 'configuracion', 'secretos', 'pki', 'registro', 'mysql\bin') { New-Item -ItemType Directory (Join-Path $inst $d) -Force | Out-Null }
    New-Item -ItemType Directory $destino | Out-Null
    $guion = [IO.File]::ReadAllText((Join-Path $Guiones 'respaldo.ps1'))
    $patron = '(?m)^\$esAdmin = [^\r\n]*'
    if ([regex]::Matches($guion, $patron).Count -ne 1) { throw 'FALLA  la línea $esAdmin de respaldo.ps1 no aparece exactamente una vez' }
    $conBom = New-Object System.Text.UTF8Encoding($true)
    [IO.File]::WriteAllText((Join-Path $inst 'respaldo.ps1'), [regex]::Replace($guion, $patron, '$$esAdmin = $$true'), $conBom)
    Copy-Item -LiteralPath (Join-Path $Guiones 'lib\comun.ps1') -Destination (Join-Path $inst 'lib')
    [IO.File]::WriteAllText((Join-Path $inst 'lib\cifrado.ps1'), ([IO.File]::ReadAllText((Join-Path $Guiones 'lib\cifrado.ps1')) + "`r`n" + $sustitutos), $conBom)
    $servicio = 'prueba' + [Guid]::NewGuid().ToString('N').Substring(0, 12)   # candado propio
    [IO.File]::WriteAllText((Join-Path $inst 'configuracion\respaldo.conf'), "Servicio=$servicio`nSucursal=S-1`nBase=plataforma`nDestino=$destino`nDias=1`nMysqlAnfitrion=127.0.0.1`nMysqlPuerto=3306`n")
    [IO.File]::WriteAllText((Join-Path $inst 'secretos\respaldo.clave.dpapi'), (Clave-Nueva))
    [IO.File]::WriteAllText((Join-Path $inst 'secretos\mysql-migracion.clave.dpapi'), (Clave-Nueva))
    [IO.File]::WriteAllText((Join-Path $inst 'pki\autoridad-local.crt'), 'prueba')
    [IO.File]::WriteAllText((Join-Path $inst 'VERSION'), '0.0-prueba')
    [IO.File]::WriteAllText((Join-Path $inst 'mysql\bin\mysqldump.exe'), '')
    [IO.File]::WriteAllText((Join-Path $inst 'comando.ps1'), "Add-Content -LiteralPath (Join-Path `$PSScriptRoot 'informes.txt') -Value (`$args -join '|') -Encoding UTF8`r`nexit 0`r`n", $conBom)
    $antiguo = Join-Path $destino ("plataforma-$servicio-$(Sucursal-ParaArchivo 'S-1')-20200101-000000.respaldo")
    [IO.File]::WriteAllText($antiguo, 'respaldo antiguo')

    $env:PRUEBA_IT1192_MODO = $Modo
    $anterior = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try {
        $salida = (& $interprete -NoProfile -NonInteractive -File (Join-Path $inst 'respaldo.ps1') 2>&1 | ForEach-Object { "$_" }) -join "`n"
        $codigo = $LASTEXITCODE
    } finally { $ErrorActionPreference = $anterior }
    Write-Host "-- $Modo (código $codigo)"; Write-Host $salida
    $informes = @()
    $archivoInformes = Join-Path $inst 'informes.txt'
    if (Test-Path -LiteralPath $archivoInformes) { $informes = @([IO.File]::ReadAllLines($archivoInformes, [Text.Encoding]::UTF8)) }
    return New-Object psobject -Property @{
        Codigo = $codigo; Salida = $salida; Informes = $informes
        Antiguo = (Test-Path -LiteralPath $antiguo)
        Nuevos = @(Get-ChildItem -LiteralPath $destino -File -Force | Where-Object { $_.Name -like '*.respaldo' -and $_.FullName -ne $antiguo })
        Parciales = @(Get-ChildItem -LiteralPath $destino -File -Force | Where-Object { $_.Name -like '*.parcial' })
    }
}

try {
    $r = Correr-Respaldo 'bien'
    Afirmar ($r.Codigo -eq 0) '1 control: un volcado completo termina con código 0'
    Afirmar ($r.Nuevos.Count -eq 1 -and $r.Parciales.Count -eq 0) '1 control: queda un respaldo en el destino y ningún parcial'
    Afirmar ($r.Informes.Count -eq 1 -and $r.Informes[0].StartsWith('registrar-respaldo|--resultado|correcto|')) '1 control: informa --resultado correcto'

    foreach ($caso in @(
            @{ Numero = '2'; Modo = 'cortado'; Nombre = 'volcado cortado'; Causa = 'incompleto' },
            @{ Numero = '3'; Modo = 'alterado'; Nombre = 'cifrado alterado'; Causa = 'alterado o truncado' })) {
        $p = "$($caso.Numero) $($caso.Nombre):"
        $r = Correr-Respaldo $caso.Modo
        Afirmar ($r.Codigo -ne 0) "$p termina con código distinto de 0"
        Afirmar ($r.Salida -match 'RESPALDO FALLIDO: El respaldo escrito no pas. la verificaci.n') "$p dice que el respaldo escrito no pasó la verificación"
        Afirmar ($r.Informes.Count -eq 1 -and $r.Informes[0].StartsWith('registrar-respaldo|--resultado|fallido|') -and $r.Informes[0].Contains('El respaldo escrito no pasó la verificación') -and $r.Informes[0].Contains($caso.Causa)) "$p informa --resultado fallido con su causa, nunca correcto"
        Afirmar ($r.Nuevos.Count -eq 0 -and $r.Parciales.Count -eq 0) "$p no queda ningún respaldo nuevo ni parcial"
        Afirmar $r.Antiguo "4 $($caso.Nombre): el respaldo antiguo sigue en el destino"
    }
} finally {
    $env:PRUEBA_IT1192_MODO = $modoAnterior
    Remove-Item -LiteralPath $T -Recurse -Force -ErrorAction SilentlyContinue
}
if ($fallos.Count) { Write-Host "FALLARON $($fallos.Count) comprobaciones."; exit 1 }
Write-Host 'IT-1192: todo pasa.'
exit 0   # explícito: los respaldos fallidos a propósito dejan $LASTEXITCODE distinto de 0
