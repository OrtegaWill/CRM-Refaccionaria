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
Write-Host 'RESULTADO: todo pasa'
# Las negativas dejan $LASTEXITCODE distinto de 0 y el paso de la integración continua lo tomaría como fallo.
exit 0
