<#
IT-1194 (SPEC-INS-001 §2 y §6; DEC-212, N-03): la autoridad local y el certificado del servidor con nombres e IP distintos de localhost y
127.0.0.1. Ejecuta los bloques de instalar.ps1 y las funciones de lib\comun.ps1 sobre una carpeta temporal: no escribe en ningún almacén de
certificados ni toca servicios o cortafuegos.
Uso: .\probar-sust-autoridad-nombres-windows.ps1 [-Guiones carpeta con instalar.ps1 y lib\comun.ps1]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }
$Guiones = (Resolve-Path -LiteralPath $Guiones).Path
. (Join-Path $Guiones 'lib\comun.ps1')

$fallos = New-Object System.Collections.Generic.List[string]
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { Write-Host "FALLA  $Texto"; $fallos.Add($Texto) } }
$mensajes = New-Object System.Collections.Generic.List[string]
function Info([string]$Texto) { $mensajes.Add($Texto); Write-Host $Texto }
function Fallar([string]$Texto) { throw "ERROR: $Texto" }

# Los dos bloques de instalar.ps1, tal cual: el que interpreta -Direccion y el «if» que crea la autoridad.
$errores = $null; $piezas = $null
$arbol = [System.Management.Automation.Language.Parser]::ParseFile((Join-Path $Guiones 'instalar.ps1'), [ref]$piezas, [ref]$errores)
function Asignacion([string]$Variable) {
    $a = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -ceq $Variable }, $true))
    if ($a.Count -ne 1) { throw "FALLA  se esperaba una sola asignación de $Variable en instalar.ps1 y hay $($a.Count)" }
    return $a[0]
}
$desde = (Asignacion '$nombres').Extent.StartOffset; $hasta = (Asignacion '$sanTexto').Extent.EndOffset
$bloqueDirecciones = $arbol.Extent.Text.Substring($desde, $hasta - $desde)
$si = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.IfStatementAst] -and $n.Clauses[0].Item1.Extent.Text -match 'Test-Path \$caPfx.*Test-Path \$caCrt' }, $true))
if ($si.Count -ne 1) { throw "FALLA  se esperaba un solo «if» que crea la autoridad en instalar.ps1 y hay $($si.Count)" }

# Lector DER mínimo, propio de la prueba: devuelve los elementos (Etiqueta, Valor) contenidos en $Bytes.
function Leer-Der([byte[]]$Bytes) {
    $i = 0
    while ($i -lt $Bytes.Length) {
        $etiqueta = [int]$Bytes[$i]; $largo = [int]$Bytes[$i + 1]; $i += 2
        if ($largo -ge 128) { $n = $largo -band 0x7F; $largo = 0; for ($k = 0; $k -lt $n; $k++) { $largo = $largo * 256 + $Bytes[$i]; $i++ } }
        $valor = New-Object byte[] $largo; [Array]::Copy($Bytes, $i, $valor, 0, $largo); $i += $largo
        New-Object psobject -Property @{ Etiqueta = $etiqueta; Valor = $valor }
    }
}
# GeneralName como texto: «DNS:nombre», «IP:dirección» (4 o 16 bytes) o «IP:dirección/prefijo» (dirección y máscara).
function Nombre-General($G) {
    if ($G.Etiqueta -eq 0x82) { return 'DNS:' + [Text.Encoding]::ASCII.GetString($G.Valor) }
    if ($G.Etiqueta -ne 0x87) { return "otro:$($G.Etiqueta)" }
    $n = $G.Valor.Length
    if ($n -eq 4 -or $n -eq 16) { return 'IP:' + (New-Object Net.IPAddress (, $G.Valor)).ToString() }
    $mitad = [int]($n / 2); $dir = New-Object byte[] $mitad; [Array]::Copy($G.Valor, 0, $dir, 0, $mitad)
    $bits = (($G.Valor[$mitad..($n - 1)]) | ForEach-Object { [Convert]::ToString([int]$_, 2).PadLeft(8, '0') }) -join ''
    if ($bits -notmatch '^1*0*$') { return "máscara:$bits" }
    return 'IP:' + (New-Object Net.IPAddress (, $dir)).ToString() + '/' + $bits.TrimEnd('0').Length
}
function Ordenar([string[]]$Lista) { $u = [string[]]@($Lista); [Array]::Sort($u, [StringComparer]::Ordinal); return $u -join '|' }

$esperadas = 'DNS:localhost|DNS:mostrador1|DNS:servidor.sucursal.internal|IP:10.0.0.0/8|IP:127.0.0.0/8|IP:172.16.0.0/12|IP:192.168.0.0/16|IP:203.0.113.7/32|IP:::1/128|IP:fd00::10/128'
$esperadasSan = @('DNS:localhost', 'DNS:MOSTRADOR1', 'DNS:servidor.sucursal.internal', 'IP:127.0.0.1', 'IP:192.168.50.10', 'IP:203.0.113.7', 'IP:fd00::10')

$T = Join-Path ([IO.Path]::GetTempPath()) ('it1194-' + [Guid]::NewGuid().ToString('N'))
$abiertos = @()
try {
    $pki = Join-Path $T 'pki'; $sec = Join-Path $T 'secretos'
    foreach ($d in $pki, $sec) { New-Item -ItemType Directory $d -Force | Out-Null }
    $X = 'System.Security.Cryptography.X509Certificates'
    $caClave = [Guid]::NewGuid().ToString('N'); $pfxClave = [Guid]::NewGuid().ToString('N')
    $caPfx = Join-Path $sec 'autoridad-local.pfx'; $caCrt = Join-Path $pki 'autoridad-local.crt'; $nombresCa = Join-Path $pki 'autoridad-local.nombres'
    $SucursalNombre = 'Sucursal de prueba'
    $Direccion = 'MOSTRADOR1,servidor.sucursal.internal,192.168.50.10,203.0.113.7,fd00::10'

    . ([scriptblock]::Create($bloqueDirecciones))
    . ([scriptblock]::Create($si[0].Extent.Text))
    if (-not ((Test-Path $caPfx) -and (Test-Path $caCrt) -and (Test-Path $nombresCa))) { throw 'FALLA  el bloque de instalar.ps1 no creó la autoridad' }
    $abiertos += $ca   # la autoridad que dejó abierta el bloque (abajo se reutiliza el nombre)

    # 1
    $lista = @([IO.File]::ReadAllLines($nombresCa) | Where-Object { $_ }) -join '|'
    Afirmar ($lista -ceq $esperadas) "1: autoridad-local.nombres es la lista esperada (obtenida: $lista)"

    # 2
    $autoridad = New-Object "$X.X509Certificate2" -ArgumentList $caCrt; $abiertos += $autoridad
    $ext = @($autoridad.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.30' })
    Afirmar ($ext.Count -eq 1 -and $ext[0].Critical) '2: la autoridad lleva una extensión 2.5.29.30 crítica'
    $subarboles = ''
    if ($ext.Count -eq 1) {
        $fuera = @(Leer-Der $ext[0].RawData); $grupos = @(Leer-Der $fuera[0].Valor)
        if ($fuera.Count -eq 1 -and $fuera[0].Etiqueta -eq 0x30 -and $grupos.Count -eq 1 -and $grupos[0].Etiqueta -eq 0xA0) {   # solo permitidos, sin excluidos
            $subarboles = Ordenar @(Leer-Der $grupos[0].Valor | ForEach-Object { Nombre-General (@(Leer-Der $_.Valor)[0]) })
        }
    }
    Afirmar ($subarboles -ceq $esperadas) "2: los subárboles permitidos son los diez esperados (obtenidos: $subarboles)"

    # 3: con la función real y los mismos argumentos que instalar.ps1.
    $ca = New-Object "$X.X509Certificate2" -ArgumentList $caPfx, $caClave, ([Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable); $abiertos += $ca
    $abiertos += Emitir-CertificadoServidor $ca $pki $sanTexto $nombres[0] $pfxClave 730   # la hoja que devuelve también se suelta
    $hoja = New-Object "$X.X509Certificate2" -ArgumentList (Join-Path $pki 'servidor.crt'); $abiertos += $hoja
    $san = @($hoja.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' })
    $obtenidas = @(); if ($san.Count -eq 1) { $obtenidas = @(Leer-Der (@(Leer-Der $san[0].RawData)[0].Valor) | ForEach-Object { Nombre-General $_ }) }
    Afirmar ((Ordenar $obtenidas) -ceq (Ordenar $esperadasSan)) "3: el SAN del servidor lleva los nombres, localhost, las IP dadas y 127.0.0.1 (obtenido: $($obtenidas -join '|'))"

    # 4
    $faltan = @(Autoridad-NoAdmite $nombresCa @('MOSTRADOR1', 'servidor.sucursal.internal', '192.168.50.10', '203.0.113.7', 'fd00::10'))
    Afirmar ($faltan.Count -eq 0) "4: la autoridad admite todo lo dado (no admite: $($faltan -join '|'))"
    $faltan = @(Autoridad-NoAdmite $nombresCa @('otro'))
    Afirmar (($faltan -join '|') -ceq 'DNS:otro') "4: un nombre no dado se informa como DNS:otro (obtenido: $($faltan -join '|'))"
} finally {
    foreach ($c in $abiertos) { $c.Reset() }   # suelta la llave pasajera que Windows crea al abrir el PFX
    Remove-Item -LiteralPath $T -Recurse -Force -ErrorAction SilentlyContinue
}
if ($fallos.Count) { Write-Host "FALLARON $($fallos.Count) comprobaciones."; exit 1 }
Write-Host 'IT-1194: todo pasa.'
exit 0
