<#
IT-300, hallazgos H1, H2 y H4 del instalador de Windows. Corre las funciones tomadas tal cual de instalar.ps1 y lib\comun.ps1, con MySQL, el servicio y
el registro simulados dentro de una carpeta temporal: no instala nada ni toca el sistema. H3 se prueba en probar-respaldo-windows.ps1.
Uso: .\probar-hallazgos-windows.ps1 [-Guiones carpeta con instalar.ps1 y lib\comun.ps1]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }
function Tomar([string]$Archivo, [string]$Nombre) {
    $t = $null; $e = $null
    $arbol = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath (Join-Path $Guiones $Archivo)).Path, [ref]$t, [ref]$e)
    $f = $arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $Nombre }, $true) | Select-Object -First 1
    if (-not $f) { throw "FALLA  no está $Nombre en $Archivo" }
    return $f.Extent.Text
}
foreach ($n in 'Volcar-Base', 'Conservar-Previos') { Invoke-Expression (Tomar (Join-Path 'lib' 'comun.ps1') $n) }
foreach ($n in 'Respaldar-Base', 'Volver-ALaPrevia', 'Asegurar-Servicio', 'Escribir-Servicio', 'Privilegios-Del-Servicio', 'Fijar-Privilegios') { Invoke-Expression (Tomar 'instalar.ps1' $n) }
function Afirmar($Condicion, [string]$Texto) { if (-not $Condicion) { throw "FALLA  $Texto" } else { Write-Host "PASA   $Texto" } }
function Fallar([string]$Texto) { throw "ERROR: $Texto" }
$PRIVILEGIOS_SERVICIO = 'SeChangeNotifyPrivilege/SeCreateGlobalPrivilege'   # IT-739: el valor de instalar.ps1, que no es una función y no se toma por AST
$script:privs = 'SeImpersonatePrivilege/SeChangeNotifyPrivilege'                # lista «de fábrica» simulada del servicio
function Invoke-Nativo([string]$Exe, [string[]]$Argumentos) {
    $script:llamadas += , ($Argumentos -join ' ')
    if ($Exe -eq 'sc.exe' -and $Argumentos[0] -eq 'qprivs') { return @{ Codigo = 0; Salida = (($script:privs -split '/') -join "`n") } }   # IT-739: sc.exe privs / qprivs simulados con estado
    if ($Exe -eq 'sc.exe' -and $Argumentos[0] -eq 'privs') { $script:privs = $Argumentos[2]; return @{ Codigo = 0; Salida = '' } }
    foreach ($a in $Argumentos) { if ($a -like '--result-file=*') { [IO.File]::WriteAllText($a.Substring(14), '-- Dump completed') } }
    return @{ Codigo = 0; Salida = '' }
}

$T = Join-Path ([IO.Path]::GetTempPath()) ('it300-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
try {
    # ------------------------------------------------------------ H1
    $resp = Join-Path $T 'respaldos'; New-Item -ItemType Directory $resp | Out-Null
    $versionInstalada = '1'; $cnfMig = 'cnf'; $dumpMysql = 'mysqldump'; $BaseDatos = 'plataforma'; $script:llamadas = @()
    $r = & {
        # Disco lleno a media compresión: quedan unos bytes escritos y se lanza una excepción.
        function New-Object { param($TypeName, $ArgumentList) $ArgumentList[0].Write([byte[]](31, 139, 8, 0), 0, 4); throw 'No hay espacio en el disco' }
        try { return @{ Valor = (Respaldar-Base); Lanzo = $false } } catch { return @{ Valor = $null; Lanzo = $true } }
    }
    Afirmar (-not $r.Lanzo -and -not $r.Valor) 'H1: un volcado cortado devuelve «sin respaldo», sin excepción que deje el servicio detenido'
    Afirmar (@(Get-ChildItem -LiteralPath $resp -File).Count -eq 0) 'H1: un volcado cortado no deja respaldo truncado ni parciales'
    $bueno = Respaldar-Base
    Afirmar ($bueno -and (Test-Path -LiteralPath $bueno) -and @(Get-ChildItem -LiteralPath $resp -File).Count -eq 1) 'H1: el volcado completo toma su nombre y no deja temporales'
    [IO.File]::WriteAllText((Join-Path $resp '20250101-000000-v0.sql.gz.parcial'), 'x'); $script:RespaldosPrevios = 3
    [void](Conservar-Previos $resp $bueno)
    Afirmar (@(Get-ChildItem -LiteralPath $resp -File).Count -eq 1) 'H1: los parciales de un apagón se quitan tras una actualización terminada'

    # ------------------------------------------------------------ H2
    $NombreServicio = 'PruebaIT300'; $Carpeta = $T
    $marcaActualizacion = Join-Path $T 'actualizacion-en-curso'; [IO.File]::WriteAllText($marcaActualizacion, 'x')
    $script:estado = 'Stopped'; $script:inicio = 'Manual'
    function Detener-Servicio { $script:estado = 'Stopped' }
    function Restaurar-Archivos { }
    function Restaurar-Base([string]$Gz) { return $true }
    function Restaurar-Privilegios { }
    function Arrancar-Y-Verificar { $script:estado = 'Running'; $script:inicio = 'Automatic'; return $false }
    function Set-Service { param([string]$Name, $StartupType) $script:inicio = "$StartupType" }
    $mensaje = ''; try { Volver-ALaPrevia $bueno 'fin' } catch { $mensaje = "$_" }
    Afirmar ($script:estado -eq 'Stopped' -and $script:inicio -eq 'Manual') "H2: si la versión restaurada no responde, el servicio queda detenido y en inicio manual ($script:estado, $script:inicio)"
    Afirmar ((Test-Path -LiteralPath $marcaActualizacion) -and $mensaje -match 'H2: .*DETENIDO') 'H2: la marca sigue y el mensaje dice que quedó detenido'

    # ------------------------------------------------------------ H4: el servicio ya existe, quedó como LocalSystem, sin recuperación y con la clave heredada
    $servidorExe = 'servidor.exe'; $Mysql = 'existente'; $script:llamadas = @()
    function Get-Service { param([string]$Name, $ErrorAction) return [pscustomobject]@{ Status = 'Running' } }
    function Get-CimInstance { param($ClassName, $Filter) return [pscustomobject]@{ StartName = 'LocalSystem' } }
    $cambio = Asegurar-Servicio
    Afirmar (@($script:llamadas -like 'config PruebaIT300 obj= NT AUTHORITY\LocalService').Count -eq 1) 'H4: repetir fija la cuenta de un servicio que ya existe'
    Afirmar (@($script:llamadas -like 'failure PruebaIT300 *restart/5000*').Count -eq 1) 'H4: repetir fija la recuperación de un servicio que ya existe'
    Afirmar ($cambio -eq $true) 'H4: una cuenta repuesta pide reiniciar'
    Afirmar (@($script:llamadas -like 'privs PruebaIT300 SeChangeNotifyPrivilege/SeCreateGlobalPrivilege').Count -eq 1 -and $script:privs -notmatch 'SeImpersonatePrivilege') 'IT-739: Asegurar-Servicio fija la lista de privilegios sin SeImpersonatePrivilege'
    $script:llamadas = @(); [void](Asegurar-Servicio)
    Afirmar (@($script:llamadas -like 'privs *').Count -eq 0) 'IT-739: con la lista ya fijada no se vuelve a llamar sc.exe privs'
    $Puerto = 8443; $cadena = 'cadena'; $pfxServidor = 'pfx'; $pfxClave = 'ClaveDePrueba'; $llaveMaestra = 'llave'; $claveServicio = 'HKLM:\Prueba'
    $script:valor = $null; $script:listas = 0; $script:protegida = $false
    function Get-ItemProperty { param($Path, $Name, $ErrorAction) if ($script:valor) { return [pscustomobject]@{ Environment = $script:valor } } }
    function Set-ItemProperty { param($Path, $Name, $Value, $Type) $script:valor = $Value }
    function Get-Acl { param($Path)
        $a = [pscustomobject]@{ Access = @() }
        $a | Add-Member ScriptMethod SetAccessRuleProtection { param($p, $h) $script:protegida = ($p -and -not $h) }
        $a | Add-Member ScriptMethod RemoveAccessRule { param($r) $true }
        $a | Add-Member ScriptMethod AddAccessRule { param($r) }
        return $a
    }
    function Set-Acl { param($Path, $AclObject) $script:listas++ }
    $primera, $segunda = & {
        # Identidades y reglas simuladas: la prueba no depende de las clases de Windows.
        function New-Object { param($TypeName, $ArgumentList) return "$TypeName" }
        Escribir-Servicio
        $script:listas = 0; $script:protegida = $false   # corte entre el valor y la lista de acceso: el valor ya coincide
        Escribir-Servicio
    }
    Afirmar ($primera -eq $true -and $segunda -eq $false) 'H4: solo la primera escritura cuenta como cambio de configuración'
    Afirmar ($script:listas -eq 1 -and $script:protegida) 'H4: repetir protege la clave del servicio aunque el valor ya coincida'

    # ------------------------------------------------------------ IT-1179: al cambiar de puerto se quitan las reglas anteriores (cortafuegos simulado)
    function Get-NetFirewallRule { [CmdletBinding()] param([string]$DisplayName) $script:reglas | Where-Object { $_ -like $DisplayName } | ForEach-Object { [pscustomobject]@{ DisplayName = $_ } } }
    function Remove-NetFirewallRule { [CmdletBinding()] param([Parameter(ValueFromPipeline = $true)]$Regla)
        process { if ($script:quitarFalla) { throw 'Acceso denegado' }; $script:reglas = @($script:reglas | Where-Object { $_ -ne $Regla.DisplayName }) } }
    # Antes de llamar nada: sin los sustitutos se tocaría el cortafuegos real.
    foreach ($n in 'Get-NetFirewallRule', 'Remove-NetFirewallRule') { Afirmar ((Get-Command $n).CommandType -eq 'Function') "IT-1179: $n está sustituido; no se toca el cortafuegos real" }
    function Info([string]$Texto) { Write-Host $Texto }
    Invoke-Expression (Tomar 'instalar.ps1' 'Quitar-ReglasAnteriores')
    $vigente = 'PruebaIT1179 HTTPS 8445'; $script:quitarFalla = $false
    $script:reglas = @('PruebaIT1179 HTTPS 8443', $vigente)
    Quitar-ReglasAnteriores 'PruebaIT1179' $vigente
    Afirmar (($script:reglas -join '|') -ceq $vigente) "IT-1179 C1: de 8443 y 8445 queda solo la vigente ($($script:reglas -join '|'))"
    $ajenas = @('OtroServicio HTTPS 443', 'PruebaIT1179 HTTPS oficina')
    $script:reglas = @('PruebaIT1179 HTTPS 8443', $vigente) + $ajenas
    Quitar-ReglasAnteriores 'PruebaIT1179' $vigente
    Afirmar (($script:reglas -join '|') -ceq ((@($vigente) + $ajenas) -join '|')) "IT-1179 C2: sobreviven la de otro servicio y la puesta a mano ($($script:reglas -join '|'))"
    $script:reglas = @($vigente)
    Quitar-ReglasAnteriores 'PruebaIT1179' $vigente
    Afirmar (($script:reglas -join '|') -ceq $vigente) 'IT-1179 C3: con solo la vigente no se quita nada'
    $script:reglas = @('PruebaIT1179 HTTPS 8443', $vigente); $script:quitarFalla = $true
    $avisos = @(); $lanzo = $false
    try { $avisos = @(Quitar-ReglasAnteriores 'PruebaIT1179' $vigente 3>&1) } catch { $lanzo = $true }
    Afirmar (-not $lanzo -and "$avisos" -match 'PruebaIT1179 HTTPS 8443') 'IT-1179 C4: si quitar falla, avisa con el nombre de la regla y sigue'
    $t = $null; $e = $null
    $arbol = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath (Join-Path $Guiones 'instalar.ps1')).Path, [ref]$t, [ref]$e)
    $usos = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Quitar-ReglasAnteriores' }, $true))
    $porModo = $arbol.Find({ param($n) $n -is [System.Management.Automation.Language.SwitchStatementAst] -and $n.Condition.Extent.Text -eq '$modo' }, $true)
    Afirmar ($usos.Count -eq 1 -and $porModo -and $usos[0].Extent.StartOffset -gt $porModo.Extent.EndOffset) 'IT-1179 C5: una sola llamada a Quitar-ReglasAnteriores, después del switch ($modo)'
    $demo = $arbol.Find({ param($n) $n -is [System.Management.Automation.Language.IfStatementAst] -and $n.Clauses[0].Item1.Extent.Text -like 'Fiscal-Demo *' }, $true)
    Afirmar ($demo -and $usos.Count -eq 1 -and $usos[0].Extent.StartOffset -gt $demo.Extent.EndOffset) 'IT-1179 C5: la llamada va también después del bloque de Fiscal-Demo (el servicio ya volvió sano)'
} finally {
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
