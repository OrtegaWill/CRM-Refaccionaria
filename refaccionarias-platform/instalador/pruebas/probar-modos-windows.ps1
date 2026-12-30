<#
IT-486 (DEC-257 y DEC-258): pruebas de uso del instalador de Windows que no instalan nada: -Modo inválido, sin consola, y el modo 3 con datos del negocio.
Corre como administrador, desde un paquete ya armado: .\probar-modos-windows.ps1 -Paquete <carpeta con instalar.ps1>
Cada caso lanza instalar.ps1 en un powershell aparte con la entrada cerrada y comprueba el código de salida.
#>
param([Parameter(Mandatory)][string]$Paquete)
$ErrorActionPreference = 'Stop'
$inst = Join-Path $Paquete 'instalar.ps1'
function Falla([string]$m) { throw "FALLA  $m" }
function Pasa([string]$m) { Write-Host "PASA   $m" }
function Correr([string[]]$Argumentos) {
    # En PowerShell 5.1, con Stop, lo que el proceso hijo escribe en stderr se vuelve NativeCommandError al redirigirlo: aquí se esperan fallos, así que se mira el código.
    $ErrorActionPreference = 'Continue'
    $salida = $null | & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $inst @Argumentos 2>&1 | ForEach-Object { "$_" } | Out-String
    return @{ Codigo = $LASTEXITCODE; Salida = $salida }
}
$basicos = @('-Direccion', 'localhost', '-Carpeta', 'C:\PruebaModosNoInstalar')
foreach ($m in @('0', '4', '01', ' 1', '1 ', 'uno', '12', '-1', '1.0')) {
    $r = Correr ($basicos + @("-Modo", $m))
    if ($r.Codigo -ne 2) { Falla "AC-INS-257-01: -Modo '$m' debía salir con 2 y salió con $($r.Codigo)" }
}
Pasa 'AC-INS-257-01: solo -Modo 1, 2 o 3 exactos; lo demás sale con 2'
$r = Correr $basicos
if ($r.Codigo -ne 2 -or $r.Salida -notmatch 'Indique -Modo') { Falla "AC-INS-257-02: sin consola y sin -Modo debía salir con 2 (salió con $($r.Codigo))" }
Pasa 'AC-INS-257-02: sin consola y sin -Modo se detiene con 2'
$r = Correr ($basicos + @('-Modo', '3', '-Organizacion', 'Otra'))
if ($r.Codigo -ne 2 -or $r.Salida -notmatch 'no admite') { Falla "AC-INS-257-08: modo 3 con datos del negocio debía salir con 2 (salió con $($r.Codigo))" }
Pasa 'AC-INS-257-08: el modo 3 no admite datos del negocio'
$r = Correr ($basicos + @('-Modo', '1'))
if ($r.Codigo -ne 2 -or $r.Salida -notmatch 'Faltan parámetros') { Falla "modo 1 sin datos del negocio debía salir con 2 (salió con $($r.Codigo))" }
Pasa 'modo 1 o 2 sin datos del negocio sale con 2'
# IT-589: banderas.json solo en la instalación marcada demo.
. (Join-Path $Paquete 'lib\comun.ps1')
$inventada = Join-Path ([IO.Path]::GetTempPath()) ('banderas-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory (Join-Path $inventada 'wwwroot') | Out-Null
$archivo = Join-Path $inventada 'wwwroot\banderas.json'
try {
    Banderas-Demo $inventada 'demo'
    if ([IO.File]::ReadAllText($archivo).Trim() -cne '{"banderas":{"taller":true,"fis":true}}') { Falla 'IT-589: la demo debía escribir taller y fis encendidas' }
    foreach ($tipo in @('productiva', '', 'DEMO', 'demo2')) {
        Banderas-Demo $inventada 'demo'; Banderas-Demo $inventada $tipo
        if (Test-Path -LiteralPath $archivo) { Falla "IT-589: con la marca '$tipo' no debe quedar banderas.json" }
    }
    if (@(Select-String -LiteralPath $inst -SimpleMatch 'Banderas-Demo $Carpeta (Marca-Leer ''tipo'')').Count -ne 1) { Falla 'IT-589: instalar.ps1 no ajusta las banderas según la marca' }
    if (@(Select-String -LiteralPath (Join-Path $Paquete 'restablecer-limpia.ps1') -SimpleMatch 'Banderas-Demo $Carpeta ''productiva''').Count -ne 1) { Falla 'IT-589: restablecer a limpia no quita las banderas' }
} finally { Remove-Item -Recurse -Force $inventada }
Pasa 'IT-589: solo la marca exacta demo escribe banderas.json; las demás lo quitan'
# IT-1124 (DEC-336): ningún guion ni archivo de paquete apaga Taller. Los .md quedan fuera (pueden explicar cómo apagarlo en una instalación de prueba).
$apaga = 'taller\\*"+\s*:\s*false'
# IT-1126 (Q-028): las dos pruebas del humo escriben el apagado a propósito (es lo que el humo debe rechazar). Se excluyen esos dos archivos por su
# ruta exacta, nunca por nombre ni con comodines: uno igual en otra carpeta sigue contando.
function Apagan-Taller([string]$Raiz) {
    $excluidos = @('pruebas\probar-humo-linux.sh', 'pruebas\probar-humo-windows.ps1') | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $Raiz $_)) }
    Get-ChildItem -LiteralPath $Raiz -Recurse -File | Where-Object { $_.Extension -ne '.md' -and $excluidos -notcontains [IO.Path]::GetFullPath($_.FullName) } |
        Select-String -Pattern $apaga -List | ForEach-Object { [IO.Path]::GetFullPath($_.Path) }
}
$hallados = @(Apagan-Taller (Split-Path -Parent $PSScriptRoot))
if ($hallados.Count -ne 0) { Falla "IT-1124: estos archivos del instalador apagan Taller: $($hallados -join ', ')" }
Pasa 'IT-1124: ningún guion ni archivo del instalador apaga Taller'
# IT-1126: el control sigue fallando para todo lo demás. Árbol de mentira cuyo contenido es el de las propias pruebas del humo.
$control = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) ('control-' + [Guid]::NewGuid().ToString('N'))))
try {
    foreach ($d in @('pruebas\probar-humo-linux.sh', 'pruebas\probar-humo-windows.ps1', 'pruebas\humo-posinstalacion.ps1', 'linux\probar-humo-linux.sh',
            'windows\probar-humo-windows.ps1', 'otra\pruebas\probar-humo-windows.ps1')) {
        $destino = Join-Path $control $d
        New-Item -ItemType Directory -Force (Split-Path -Parent $destino) | Out-Null
        $origen = if ($d.EndsWith('.ps1')) { 'probar-humo-windows.ps1' } else { 'probar-humo-linux.sh' }
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $origen) -Destination $destino
    }
    $obtenidos = @(Apagan-Taller $control | ForEach-Object { $_.Substring($control.Length + 1) } | Sort-Object) -join ';'
    if ($obtenidos -cne 'linux\probar-humo-linux.sh;otra\pruebas\probar-humo-windows.ps1;pruebas\humo-posinstalacion.ps1;windows\probar-humo-windows.ps1') {
        Falla "IT-1126: el control de Taller solo debía excluir las dos pruebas del humo por su ruta; detectó: $obtenidos"
    }
} finally { Remove-Item -Recurse -Force $control -ErrorAction SilentlyContinue }
Pasa 'IT-1126: cualquier otro archivo que apague Taller sigue haciendo fallar el control'
# IT-591: el adaptador de CFDI Express (sandbox) solo en la instalación marcada demo, sin llave y solo en test.
$clave = 'HKCU:\Software\PlataformaPruebas\IT591-' + [Guid]::NewGuid().ToString('N')
New-Item -Path $clave -Force | Out-Null
try {
    $base = [string[]]@('ASPNETCORE_ENVIRONMENT=Production', 'Plataforma__Web__Ruta=C:\x')
    Set-ItemProperty -Path $clave -Name Environment -Value $base -Type MultiString
    if (-not (Fiscal-Demo $clave 'demo')) { Falla 'IT-591: la demo debía agregar el adaptador (y avisar que cambió)' }
    $env1 = [string[]]@((Get-ItemProperty -Path $clave -Name Environment).Environment)
    if ($env1 -notcontains 'Plataforma__Fiscal__CfdiExpress__Activo=true') { Falla 'IT-591: la demo debía activar el adaptador' }
    if (@($env1 | Where-Object { $_ -like 'Plataforma__Fiscal__CfdiExpress__Ambiente=*' }) -join ',' -cne 'Plataforma__Fiscal__CfdiExpress__Ambiente=test') { Falla 'IT-591 mutación 3: la demo solo admite el ambiente test' }
    if (@($env1 | Where-Object { $_ -match 'sk_(test|live)_|ArchivoDeLlave' }).Count -ne 0) { Falla 'IT-591 mutación 2: el servicio no lleva llave ni ruta de llave' }
    if (Fiscal-Demo $clave 'demo') { Falla 'IT-591: repetir la demo sin cambios no debe pedir reinicio' }
    foreach ($tipo in @('productiva', '', 'DEMO', 'demo2')) {
        [void](Fiscal-Demo $clave 'demo')
        if (-not (Fiscal-Demo $clave $tipo)) { Falla "IT-591: con la marca '$tipo' debía quitar el adaptador" }
        $env2 = [string[]]@((Get-ItemProperty -Path $clave -Name Environment).Environment)
        if (($env2 -join "`n") -cne ($base -join "`n")) { Falla "IT-591 mutación 1: con la marca '$tipo' no debe quedar el adaptador configurado" }
    }
    if (@(Select-String -LiteralPath $inst -SimpleMatch 'Fiscal-Demo $claveServicio (Marca-Leer ''tipo'')').Count -ne 1) { Falla 'IT-591: instalar.ps1 debe ajustar el adaptador según la marca' }
    if (@(Select-String -LiteralPath $inst -SimpleMatch 'CfdiExpress').Count -ne 0) { Falla 'IT-591 mutación 1: instalar.ps1 no escribe el adaptador fuera de Fiscal-Demo' }
    if (@(Select-String -LiteralPath (Join-Path $Paquete 'restablecer-limpia.ps1') -SimpleMatch "'productiva')   # IT-591").Count -ne 1) { Falla 'IT-591: restablecer a limpia no quita el adaptador' }
} finally { Remove-Item -Path $clave -Recurse -Force }
Pasa 'IT-591: solo la marca exacta demo configura el adaptador (test, sin llave); las demás lo quitan'
Write-Host 'RESULTADO: todo pasa'
# Las negativas dejan $LASTEXITCODE distinto de 0 y el paso de la integración continua lo tomaría como fallo.
exit 0
