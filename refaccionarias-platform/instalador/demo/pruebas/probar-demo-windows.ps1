<#
Prueba de la variante DEMO del instalador de Windows (SPEC-DEMO-001; IT-445; CP-DEMO-306 = 301 a 304; AC-DEMO-06, 07, 08, 12). Instala de verdad:
úsela en un equipo de prueba (la integración continua usa el ejecutor windows-latest, al marcar el pull request como listo, DEC-109).
Uso (como administrador): .\probar-demo-windows.ps1 -Paquete plataforma-X-win-x64.zip [-Puerto 8445] [-MysqlPuerto 3397]
#>
param(
    [Parameter(Mandatory)][string]$Paquete,
    [int]$Puerto = 8445,
    [int]$MysqlPuerto = 3397
)
$ErrorActionPreference = 'Stop'
$aqui = Split-Path -Parent $MyInvocation.MyCommand.Path
$instalador = Split-Path -Parent (Split-Path -Parent $aqui)
$T = Join-Path ([IO.Path]::GetTempPath()) ("prueba-demo-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
$Carpeta = 'C:\PruebaDemo'; $Servicio = 'PruebaDemo'; $Base = 'demo_prueba'
$CarpetaGen = 'C:\PruebaDemoGen'; $ServicioGen = 'PruebaDemoGen'
function Pasa([string]$t) { Write-Host "PASA   $t" }
function Falla([string]$t) { throw "FALLA  $t" }
function Afirmar([bool]$condicion, [string]$t) { if (-not $condicion) { Falla $t } else { Pasa $t } }
# Desinstala con el guion real y reintenta (acotado): MySQL o un antivirus pueden tardar en soltar los archivos ("in use"). Detiene solo los
# servicios y los procesos de ESTA carpeta, por nombre y por ruta. Si al final no se pudo borrar la carpeta y el servicio ya no existe, avisa y sigue.
function Desinstalar-Con-Reintentos([string]$Dir, [string]$Carpeta, [string]$Servicio, [bool]$Obligatorio) {
    $ultimo = $null
    for ($i = 1; $i -le 6; $i++) {
        try { & (Join-Path $Dir 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo *> $null; return }
        catch {
            $ultimo = "$_"
            foreach ($n in @($Servicio, "$Servicio-mysql")) { Stop-Service -Name $n -Force -ErrorAction SilentlyContinue }
            Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith("$Carpeta\", [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force -ErrorAction SilentlyContinue
            Start-Sleep -Seconds 10
        }
    }
    $sigue = Get-Service -Name $Servicio, "$Servicio-mysql" -ErrorAction SilentlyContinue
    if ($Obligatorio -and $sigue) { Falla "no se pudo desinstalar $Carpeta ($ultimo)" }
    Write-Warning "No se pudo borrar $Carpeta tras los reintentos (no afecta a la prueba): $ultimo"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path $Paquete).Path, (Join-Path $T 'base'))
$M = (Get-ChildItem (Join-Path $T 'base') -Directory | Select-Object -First 1).FullName
. (Join-Path $M 'lib\comun.ps1')

$ocupante = $null; $sondeo = $null
try {
    # ---- Volcado de prueba: instalación real con una organización de prueba, volcado y desinstalación
    Write-Host '== Volcado de prueba'
    $p = @{ SucursalNombre = 'Matriz Centro'; SucursalCodigo = 'S1'; Direccion = 'localhost'; Puerto = ($Puerto + 1); Carpeta = $CarpetaGen; NombreServicio = $ServicioGen
            BaseDatos = 'demo_gen'; Organizacion = 'Refacciones del Bajio'; RazonSocial = 'Refacciones del Bajio SA de CV'; IdentificadorFiscal = 'XAXX010101000'
            Moneda = 'MXN'; ZonaHoraria = 'America/Mexico_City'; PreciosConImpuesto = 'si'; AdminNombreAcceso = 'demo.admin'; AdminNombre = 'Administrador General'
            PrimeraPcNombre = 'PC Mostrador'; PrimeraPcTipo = 'administracion'; Mysql = 'instalar'; MysqlPuerto = ($MysqlPuerto + 1); ModoInstalacion = '1' }
    & (Join-Path $M 'instalar.ps1') @p *> (Join-Path $T 'gen.txt')
    $cnf = Join-Path $T 'gen.cnf'
    [IO.File]::WriteAllText($cnf, "[client]`nhost=127.0.0.1`nport=$($MysqlPuerto + 1)`nuser=plataforma_mig`npassword=$(Leer-Protegido (Join-Path $CarpetaGen 'secretos\mysql-migracion.clave.dpapi'))`n")
    $volcado = Join-Path $T 'demo.sql.gz'
    Afirmar (Volcar-Base $cnf (Join-Path $CarpetaGen 'mysql\bin\mysqldump.exe') 'demo_gen' $volcado) 'volcado de prueba'
    Remove-Item $cnf -Force
    Desinstalar-Con-Reintentos $M $CarpetaGen $ServicioGen $true

    # ---- Paquete DEMO de prueba (la misma forma que arma empaquetar-demo.sh)
    $raiz = Join-Path $T 'demo-paquete'; Copy-Item -Recurse $M $raiz
    $d = Join-Path $raiz 'demo'; New-Item -ItemType Directory (Join-Path $d 'lib'), (Join-Path $d 'preparador') | Out-Null
    Copy-Item $volcado (Join-Path $d 'demo.sql.gz')
    Copy-Item (Join-Path $instalador 'demo\instalar-demo.ps1') $d; Copy-Item (Join-Path $instalador 'demo\lib\demo-comun.ps1') (Join-Path $d 'lib')
    $fuente = Join-Path $T 'preparador.cs'
    [IO.File]::WriteAllText($fuente, 'using System; class P { static int Main(string[] a) { if (a.Length < 3 || a[0] != "preparar") return 2; var r = new Random(); var h = new System.Text.StringBuilder(); for (int i = 0; i < 16; i++) h.Append("0123456789abcdef"[r.Next(16)]); Console.WriteLine("usuario | rol | contrasena temporal | vence"); Console.WriteLine("demo.admin | Administrador de empresa | SIM-" + h + " | 2099-01-01"); return 0; } }')
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:"$(Join-Path $d 'preparador\Plataforma.Herramientas.PreparadorDemo.exe')" $fuente | Out-Null
    $huellaMig = Huella-Carpeta (Join-Path $raiz 'migraciones')
    $manifiesto = @{ formato = 1; versionGenerador = '0.0.0'; huellaMigraciones = $huellaMig; historial = @{ desde = '2026-01-01'; hasta = '2026-03-16'; dias = 75; semilla = 1 }
        organizacion = @{ nombre = 'Refacciones del Bajio'; razonSocial = 'Refacciones del Bajio SA de CV'; identificadorFiscal = 'XAXX010101000'; zonaHoraria = 'America/Mexico_City'; moneda = 'MXN'; preciosConImpuesto = $true }
        sucursal = @{ codigo = 'S1'; nombre = 'Matriz Centro' }
        usuarios = @(@{ nombreAcceso = 'demo.admin'; nombre = 'Administrador General'; rol = 'Administrador de empresa'; activo = $true })
        sha256Volcado = (Get-FileHash $volcado -Algorithm SHA256).Hash.ToLower() }
    function Escribir-Manifiesto([string]$Carpeta, $Datos) { [IO.File]::WriteAllText((Join-Path $Carpeta 'manifiesto-demo.json'), ($Datos | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false))) }
    Escribir-Manifiesto $d $manifiesto
    [IO.File]::WriteAllText((Join-Path $raiz 'HUELLA'), (Huella-Carpeta $raiz) + "`n")

    function Foto {
        $t = @((Get-ChildItem 'C:\' -Directory -Name | Sort-Object)) + @((Get-Service | ForEach-Object { $_.Name } | Sort-Object)) + @((Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | ForEach-Object { $_.LocalPort } | Sort-Object))
        return ($t -join '|')
    }
    # Niega: el instalador DEMO sale con 3, dice por qué y no cambia nada.
    function Niega([string]$Descripcion, [string]$Texto, [string]$Dir, [hashtable]$Extra) {
        $a = @{ Direccion = 'localhost'; Puerto = $Puerto; Carpeta = $Carpeta; NombreServicio = $Servicio; BaseDatos = $Base; MysqlPuerto = $MysqlPuerto }
        foreach ($k in $Extra.Keys) { $a[$k] = $Extra[$k] }
        $antes = Foto
        # Invoke-Nativo corre con $ErrorActionPreference='Continue' y vuelve texto el stderr: en Windows PowerShell 5.1 la negativa esperada (que escribe por stderr)
        # no se vuelve un error terminante. Vale igual en 5.1 y en 7.
        $argumentos = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Dir 'demo\instalar-demo.ps1')) + @(foreach ($k in $a.Keys) { if ($a[$k] -is [bool]) { if ($a[$k]) { "-$k" } } else { "-$k"; "$($a[$k])" } })
        $r = Invoke-Nativo 'powershell.exe' $argumentos
        $salida = $r.Salida; $rc = $r.Codigo
        Afirmar ($rc -eq 3) "$Descripcion`: sale con código 3 (salió con $rc)"
        Afirmar ($salida.Contains($Texto)) "$Descripcion`: se niega por la razón esperada ('$Texto')"
        Afirmar ($antes -ceq (Foto)) "$Descripcion`: no cambia nada en el equipo"
    }

    Write-Host '== AC-DEMO-08 / CP-DEMO-302: cada caso de §7.2 se niega y no cambia nada'
    Niega 'base sin demo_ (M7)' 'no empieza con demo_' $raiz @{ BaseDatos = 'plataforma' }
    Niega 'carpeta de producción (M8)' 'es la de una instalación de producción' $raiz @{ Carpeta = 'C:\Plataforma' }
    Niega 'servicio de producción' 'es el de omisión de producción' $raiz @{ NombreServicio = 'PlataformaSucursal' }
    Niega 'carpeta de producción con .\ y mayúsculas (se normaliza)' 'es la de una instalación de producción' $raiz @{ Carpeta = 'C:\PLATAFORMA\.' }
    Niega 'carpeta existente con contenido (Windows)' 'no está vacía' $raiz @{ Carpeta = 'C:\Windows' }
    Niega 'servicio ya existente (ej. Spooler)' 'ya existe el servicio' $raiz @{ NombreServicio = 'Spooler' }
    $prod = 'C:\PruebaDemoProd'; New-Item -ItemType Directory (Join-Path $prod 'configuracion') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $prod 'configuracion\parametros-instalacion.env'), "BASE=plataforma`nSERVICIO=PlataformaSucursal`n")
    Niega 'carpeta con una base que no es DEMO (M8)' 'no es DEMO' $raiz @{ Carpeta = $prod }
    $ocupante = New-Object System.Net.Sockets.TcpListener([Net.IPAddress]::Any, $Puerto); $ocupante.Start()
    Niega 'puerto HTTPS ocupado' 'está ocupado' $raiz @{}
    $ocupante.Stop(); $ocupante = $null

    Write-Host '== AC-DEMO-12 / CP-DEMO-304: otra huella, volcado alterado, paquete alterado'
    $otra = Join-Path $T 'otra-huella'; Copy-Item -Recurse $raiz $otra
    $m2 = $manifiesto.Clone(); $m2['huellaMigraciones'] = ('0' * 64); Escribir-Manifiesto (Join-Path $otra 'demo') $m2
    [IO.File]::WriteAllText((Join-Path $otra 'HUELLA'), (Huella-Carpeta $otra) + "`n")
    Niega 'manifiesto con otra huellaMigraciones (M10)' 'otra versión del esquema' $otra @{}
    $alt = Join-Path $T 'volcado-alterado'; Copy-Item -Recurse $raiz $alt
    [IO.File]::AppendAllText((Join-Path $alt 'demo\demo.sql.gz'), 'extra')
    [IO.File]::WriteAllText((Join-Path $alt 'HUELLA'), (Huella-Carpeta $alt) + "`n")
    Niega 'volcado alterado' 'volcado demo.sql.gz está alterado' $alt @{}
    $alt2 = Join-Path $T 'paquete-alterado'; Copy-Item -Recurse $raiz $alt2
    [IO.File]::AppendAllText((Join-Path $alt2 'demo\demo.sql.gz'), 'extra')
    Niega 'paquete alterado sin recalcular la huella' 'alterado o incompleto' $alt2 @{}

    Write-Host '== AC-DEMO-06 y AC-DEMO-07 / CP-DEMO-301: instalación limpia'
    $sondeo = Start-Job -ArgumentList (Join-Path $T 'procesos.txt') -ScriptBlock {
        param($salida)
        while ($true) { Get-CimInstance Win32_Process | ForEach-Object { $_.CommandLine } | Add-Content -LiteralPath $salida; Start-Sleep -Milliseconds 500 }
    }
    $salida = & (Join-Path $raiz 'demo\instalar-demo.ps1') -Direccion localhost -Puerto $Puerto -Carpeta $Carpeta -NombreServicio $Servicio -BaseDatos $Base -MysqlPuerto $MysqlPuerto *>&1 |
        ForEach-Object { Write-Host "$_"; "$_" } | Out-String
    $rc = $LASTEXITCODE
    Stop-Job $sondeo; Remove-Job $sondeo -Force; $sondeo = $null
    Afirmar ($rc -eq 0) "la instalación DEMO termina con código 0 (salió con $rc)"
    Afirmar ($salida -match 'verificar-datos: PASA') 'verificar-datos: PASA'
    Afirmar ($salida -match 'salud: ok') 'salud: ok'
    Afirmar ($salida -match 'INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN') 'advertencias DEMO visibles'

    Write-Host '== CP-DEMO-303: contraseñas y código solo por pantalla (M9)'
    $clave = [regex]::Match($salida, 'SIM-[0-9a-f]{16}').Value
    $codigo = [regex]::Match($salida, 'Código de activación: (\d{8})').Groups[1].Value
    Afirmar ($clave -ne '') 'la pantalla mostró la contraseña temporal'
    Afirmar ($codigo -ne '') 'la pantalla mostró el código de la PC'
    Afirmar (([regex]::Matches($salida, [regex]::Escape($clave))).Count -eq 1) 'la contraseña salió una sola vez'
    $registroDemo = Join-Path $Carpeta 'registro\instalacion-demo.log'
    Afirmar ((Test-Path $registroDemo) -and ((Get-Content $registroDemo -Raw) -match 'verificar-datos: PASA')) 'registro DEMO con pasos y resultados'
    $hallazgos = @(Get-ChildItem (Join-Path $Carpeta 'registro'), (Join-Path $Carpeta 'configuracion') -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object { $c = Get-Content -LiteralPath $_.FullName -Raw -ErrorAction SilentlyContinue; $c -and ($c.Contains($clave) -or $c.Contains($codigo)) })
    Afirmar ($hallazgos.Count -eq 0) 'ni el registro ni la configuración tienen la contraseña ni el código'
    $procesos = Get-Content (Join-Path $T 'procesos.txt') -Raw -ErrorAction SilentlyContinue
    Afirmar (-not ($procesos -and $procesos.Contains($clave))) 'la contraseña no apareció en la lista de procesos'

    Write-Host '== Otra instalación en el equipo y carpeta ya instalada (§7.2, DEMO-D6)'
    Niega 'segunda demo sin -JuntoAOtraInstalacion (D6)' 'ya tiene otra instalación' $raiz @{ Puerto = ($Puerto + 10); MysqlPuerto = ($MysqlPuerto + 10); Carpeta = 'C:\PruebaDemo2'; NombreServicio = 'PruebaDemo2'; BaseDatos = 'demo_prueba2' }
    Niega 'carpeta ya instalada' 'ya tiene una instalación' $raiz @{ JuntoAOtraInstalacion = $true }
    Write-Host '== Terminó bien'
} finally {
    if ($ocupante) { $ocupante.Stop() }
    if ($sondeo) { Remove-Job $sondeo -Force -ErrorAction SilentlyContinue }
    foreach ($par in @(@($Carpeta, $Servicio), @($CarpetaGen, $ServicioGen))) {
        if (Test-Path -LiteralPath $par[0]) { try { Desinstalar-Con-Reintentos $M $par[0] $par[1] $false } catch { } }
    }
    if (Test-Path 'C:\PruebaDemoProd') { Remove-Item 'C:\PruebaDemoProd' -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $T) { Remove-Item $T -Recurse -Force -ErrorAction SilentlyContinue }
}
