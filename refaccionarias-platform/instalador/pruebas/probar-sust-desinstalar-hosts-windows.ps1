<#
IT-1296 (SPEC-INS-001 §2): desinstalar.ps1 quita de hosts solo la línea que confiar-central escribió para ESTA carpeta. Corre una COPIA de desinstalar.ps1
y lib\comun.ps1 (con la comprobación de administrador y la ruta de hosts reemplazadas) sobre una carpeta y un hosts temporales, con los comandos de
servicios, tareas, cortafuegos, procesos y caché de nombres sustituidos. No toca el equipo.
Uso: .\probar-sust-desinstalar-hosts-windows.ps1 [-Guiones carpeta con desinstalar.ps1 y lib\comun.ps1]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }

$script:fallas = 0
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { $script:fallas++; Write-Host "FALLA  $Texto" } }

function Get-Service { param([string]$Name, $ErrorAction) return [pscustomobject]@{ Name = $Name; Status = 'Running' } }
function Stop-Service { param([string]$Name, [switch]$Force, $ErrorAction) }
function sc.exe { }
function Get-ScheduledTask { param([string]$TaskName, $ErrorAction) return [pscustomobject]@{ TaskName = $TaskName } }
function Unregister-ScheduledTask { param([string]$TaskName, [switch]$Confirm) }
function Get-NetFirewallRule { param([string]$DisplayName, $ErrorAction) return [pscustomobject]@{ DisplayName = $DisplayName } }
function Remove-NetFirewallRule { }
function Get-Process { }
function Stop-Process { }
function Clear-DnsClientCache { }
# Antes de ejecutar nada: sin los sustitutos la copia tocaría el equipo.
foreach ($n in 'Get-Service', 'Stop-Service', 'sc.exe', 'Get-ScheduledTask', 'Unregister-ScheduledTask', 'Get-NetFirewallRule', 'Remove-NetFirewallRule', 'Get-Process', 'Stop-Process', 'Clear-DnsClientCache') {
    if ((Get-Command $n).CommandType -ne 'Function') { throw "FALLA  $n no está sustituido; no se ejecuta la copia para no tocar el equipo" }
}

# Candado compartido desde el byte 8: todos leen y nadie escribe ahí. Quien trunca el archivo antes de escribir (WriteAllBytes) lo deja vacío.
if (-not ('It1296.Candado' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace It1296 {
    public static class Candado {
        [StructLayout(LayoutKind.Sequential)] struct O { public IntPtr a; public IntPtr b; public uint bajo; public uint alto; public IntPtr evento; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool LockFileEx(IntPtr h, uint banderas, uint reservado, uint bajo, uint alto, ref O o);
        public static bool Compartido(IntPtr h) { O o = new O(); o.bajo = 8; return LockFileEx(h, 0, 0, 0x100000, 0, ref o); }
    }
}
'@
}
function Bloquear([string]$Ruta) {
    $c = [IO.File]::Open($Ruta, 'Open', 'Read', 'ReadWrite')
    if (-not [It1296.Candado]::Compartido($c.SafeFileHandle.DangerousGetHandle())) { $c.Dispose(); throw 'FALLA  no se pudo bloquear el hosts de prueba' }
    return $c
}

# -Carpeta no admite espacios, acentos ni nombres cortos (~): la temporal del ejecutor o la ruta larga de la temporal del usuario; si no sirve, la pública.
$base = $env:RUNNER_TEMP; if (-not $base) { $base = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Temp' }
if ($base -notmatch '^[A-Za-z]:\\[A-Za-z0-9_.\\-]+$') { $base = $env:PUBLIC }
$T = Join-Path $base ('it1296-' + [Guid]::NewGuid().ToString('N'))
$ubicacion = (Get-Location).Path; $directorio = [Environment]::CurrentDirectory; $temporalAntes = $env:TMP
New-Item -ItemType Directory $T | Out-Null
try {
    $env:TMP = $T   # aquí quedan las copias que haga desinstalar
    $hostsPrueba = Join-Path $T 'hosts'
    $copia = Join-Path $T 'guiones'; New-Item -ItemType Directory (Join-Path $copia 'lib') | Out-Null
    Copy-Item -LiteralPath (Join-Path $Guiones 'lib\comun.ps1') (Join-Path $copia 'lib\comun.ps1')
    $texto = [IO.File]::ReadAllText((Resolve-Path -LiteralPath (Join-Path $Guiones 'desinstalar.ps1')).Path)
    $admin = [regex]'(?m)^\$esAdmin = [^\r\n]*'; $lineaHosts = [regex]'(?m)^\$hosts = [^\r\n]*'
    if ($admin.Matches($texto).Count -ne 1) { throw 'FALLA  desinstalar.ps1 no tiene exactamente una línea $esAdmin = ...; no se ejecuta' }
    if ($lineaHosts.Matches($texto).Count -ne 1) { throw 'FALLA  desinstalar.ps1 no tiene exactamente una línea $hosts = ...; no se ejecuta' }
    $texto = $admin.Replace($texto, '$$esAdmin = $$true')
    $texto = $lineaHosts.Replace($texto, [Text.RegularExpressions.MatchEvaluator] { param($m) "`$hosts = '$hostsPrueba'" })
    if (@($texto -split "`n" | Where-Object { $_ -notmatch '^\s*#' -and $_ -match 'etc\\hosts' }).Count) { throw 'FALLA  la copia todavía nombra el hosts real; no se ejecuta' }
    $desinstalar = Join-Path $copia 'desinstalar.ps1'
    [IO.File]::WriteAllText($desinstalar, $texto, (New-Object System.Text.UTF8Encoding $true))

    $latin = [Text.Encoding]::GetEncoding(28591)   # un carácter por byte: las comparaciones son byte por byte
    $inst = Join-Path $T 'Plataforma'
    $servicio = 'PruebaIT1296-' + [Guid]::NewGuid().ToString('N')
    function Nueva {
        if (Test-Path -LiteralPath $inst) { Remove-Item -Recurse -Force -LiteralPath $inst }
        foreach ($d in 'configuracion', 'secretos', 'pki') { New-Item -ItemType Directory (Join-Path $inst $d) | Out-Null }
        [IO.File]::WriteAllText((Join-Path $inst 'configuracion\parametros-instalacion.env'), 'x'); [IO.File]::WriteAllText((Join-Path $inst 'pki\autoridad-central.crt'), 'x')
    }
    function Marca([string]$De) { return "127.0.0.1 central.prueba.test # plataforma confiar-central $De" }  # como la escribe confiar-central.ps1
    function Escribir([string]$Contenido) { [IO.File]::WriteAllBytes($hostsPrueba, $latin.GetBytes($Contenido)) }
    function Quedo([string]$Esperado) { return ($latin.GetString([IO.File]::ReadAllBytes($hostsPrueba)) -ceq $Esperado) }
    function Desinstalar([string]$Ruta, [switch]$Borrar) {
        $p = @{ Carpeta = $Ruta; NombreServicio = $servicio }
        if ($Borrar) { $p.BorrarTodo = $true; $p.ConfirmoBorrarTodo = $true }
        $script:salida = ''; $script:fallo = ''
        try { $script:salida = (& $desinstalar @p *>&1 | ForEach-Object { "$_" }) -join "`n" } catch { $script:fallo = $_.Exception.Message }
    }
    $antes = "127.0.0.1 localhost`r`n192.0.2.7 otro.prueba.test`r`n"; $despues = "192.0.2.8 ultimo.prueba.test`r`n"

    Nueva; Escribir ($antes + (Marca $inst) + "`r`n" + $despues)
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo ($antes + $despues))) "1: sin borrado total quita la línea propia y deja lo demás byte por byte $($script:fallo)"
    Afirmar ($script:salida -match 'Se quitó de .*hosts la línea') '1: dice que quitó la línea'
    Afirmar (Test-Path -LiteralPath (Join-Path $inst 'pki\autoridad-central.crt')) '1: la autoridad sigue en pki'

    Nueva; Escribir ($antes + (Marca $inst) + "`r`n" + $despues)
    Desinstalar $inst -Borrar
    Afirmar (-not $script:fallo -and (Quedo ($antes + $despues)) -and -not (Test-Path -LiteralPath $inst)) "2: con borrado total quita la línea y borra la carpeta $($script:fallo)"

    $otras = (Marca "${inst}2") + "`r`n"; $pruebas = (Marca "$inst-pruebas") + "`r`n"
    Nueva; Escribir ($antes + $otras + (Marca $inst) + "`r`n" + $pruebas + $despues)
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo ($antes + $otras + $pruebas + $despues))) '3: las líneas de las carpetas de nombre parecido quedan intactas'

    Nueva; $solo = $antes + (Marca "${inst}2")
    Escribir $solo
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo $solo) -and $script:salida -notmatch 'Se quitó') '4: si solo está la línea de otra carpeta, hosts no cambia y no se anuncia nada'

    # Byte 0xE9 suelto (no es UTF-8), saltos LF y CRLF mezclados y la última línea sin salto.
    $mezcla = "127.0.0.1 localhost`r`n# compa" + [char]0xE9 + "ia`n192.0.2.7 otro.prueba.test`n"; $ultima = "192.0.2.9 vecino.prueba.test`r`n192.0.2.8 ultimo.prueba.test"
    Nueva; Escribir ($mezcla + (Marca $inst) + "`r`n" + $ultima)
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo ($mezcla + $ultima))) "5: lo ajeno sobrevive byte por byte (no UTF-8, LF y CRLF, sin salto final) $($script:fallo)"

    Nueva; Escribir ($antes + (Marca $inst) + "`r`n")
    Desinstalar "$inst\"
    Afirmar (-not $script:fallo -and (Quedo $antes)) '6: -Carpeta con \ final quita la propia'
    $minusculas = $inst.ToLowerInvariant()
    Afirmar ($minusculas -cne $inst) '6: la ruta en minúsculas es distinta (control)'
    Nueva; Escribir ($antes + (Marca $inst) + "`r`n")
    Desinstalar $minusculas
    Afirmar (-not $script:fallo -and (Quedo $antes)) '6: -Carpeta en minúsculas quita la propia'

    # Finales de línea solo CR: cada uno corta la línea; lo ajeno no se va con la propia.
    Nueva; Escribir ("127.0.0.1 localhost`r" + (Marca $inst) + "`r")
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo "127.0.0.1 localhost`r")) '8: solo CR, la propia al final: no se borra todo hosts'
    Nueva; Escribir ("192.0.2.9 vecino.prueba.test`r" + (Marca $inst))
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo "192.0.2.9 vecino.prueba.test`r")) '8: ajena, CR y la propia sin salto: la ajena queda'
    Nueva; Escribir ("127.0.0.1 localhost`r" + (Marca $inst) + "`r192.0.2.8 ultimo.prueba.test`r`n")
    Desinstalar $inst
    Afirmar (-not $script:fallo -and (Quedo "127.0.0.1 localhost`r192.0.2.8 ultimo.prueba.test`r`n")) '8: solo CR, la propia en medio: se quita y lo demás conserva sus finales'

    # Una escritura que falla de verdad: hosts no queda vacío ni cambiado.
    Nueva; $con = $antes + (Marca $inst) + "`r`n" + $despues; Escribir $con
    $candado = Bloquear $hostsPrueba
    try { Desinstalar $inst } finally { $candado.Dispose() }
    Afirmar (-not $script:fallo -and (Quedo $con)) '9: si la escritura falla, hosts sigue idéntico'
    Afirmar ($script:salida -match 'sigue como estaba') '9: lo dice'

    # Falla a media, ya truncado (disco lleno): con Poner-Bytes cambiado por uno que corta las primeras escrituras.
    $funcion = @([System.Management.Automation.Language.Parser]::ParseInput($texto, [ref]$null, [ref]$null).FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Poner-Bytes' }, $true))
    Afirmar ($funcion.Count -eq 1) '10: desinstalar escribe hosts con Poner-Bytes'
    if ($funcion.Count -eq 1) {
        $cortada = 'function Poner-Bytes([string]$Ruta, [byte[]]$Datos) { $global:IT1296Escrituras++; if ($global:IT1296Escrituras -le $global:IT1296Fallos) { [IO.File]::WriteAllBytes($Ruta, [byte[]]@($Datos[0..4])); throw ''disco lleno (prueba)'' }; [IO.File]::WriteAllBytes($Ruta, $Datos) }'
        $roto = Join-Path $copia 'desinstalar-cortado.ps1'
        [IO.File]::WriteAllText($roto, ($texto.Substring(0, $funcion[0].Extent.StartOffset) + $cortada + $texto.Substring($funcion[0].Extent.EndOffset)), (New-Object System.Text.UTF8Encoding $true))
        $entero = $desinstalar; $desinstalar = $roto
        foreach ($fallos in 1, 99) {
            $global:IT1296Escrituras = 0; $global:IT1296Fallos = $fallos
            Get-ChildItem -LiteralPath $T -Filter 'hosts-antes-*' | Remove-Item -Force
            Nueva; Escribir $con
            Desinstalar $inst
            $copias = @(Get-ChildItem -LiteralPath $T -Filter 'hosts-antes-*')
            if ($fallos -eq 1) {
                Afirmar (-not $script:fallo -and (Quedo $con) -and $copias.Count -eq 0 -and $script:salida -match 'sigue como estaba') '10: cortada la escritura, repone hosts y lo dice'
            } else {
                Afirmar (-not $script:fallo -and $copias.Count -eq 1 -and $latin.GetString([IO.File]::ReadAllBytes($copias[0].FullName)) -ceq $con) '10: si tampoco puede reponer, deja una copia íntegra'
                Afirmar ($copias.Count -eq 1 -and $script:salida.Contains($copias[0].Name) -and $script:salida -match 'incompleto') '10: y dice dónde está'
            }
        }
        $desinstalar = $entero; Remove-Variable -Scope Global -Name IT1296Escrituras, IT1296Fallos
    }

    foreach ($borrar in $false, $true) {
        Nueva; $con = $antes + (Marca $inst) + "`r`n"; Escribir $con
        Set-ItemProperty -LiteralPath $hostsPrueba -Name IsReadOnly -Value $true
        try { Desinstalar $inst -Borrar:$borrar } finally { Set-ItemProperty -LiteralPath $hostsPrueba -Name IsReadOnly -Value $false }
        Afirmar (-not $script:fallo -and (Quedo $con)) "7 (borrado total: $borrar): con hosts de solo lectura no lanza y no lo cambia $($script:fallo)"
        Afirmar ($script:salida -match 'No se pudo quitar de .*bórrela a mano') "7 (borrado total: $borrar): avisa"
        if ($borrar) { Afirmar (-not (Test-Path -LiteralPath $inst)) '7: con borrado total la carpeta se va' }
        else { Afirmar ($script:salida -match 'Servicios y regla de cortafuegos quitados') '7: la desinstalación termina' }
    }
} finally {
    $env:TMP = $temporalAntes
    Set-Location -LiteralPath $ubicacion; [Environment]::CurrentDirectory = $directorio
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
if ($script:fallas) { throw "FALLA  IT-1296: $script:fallas aserción(es) sin cumplir" }
Write-Host 'IT-1296: todo pasa.'
