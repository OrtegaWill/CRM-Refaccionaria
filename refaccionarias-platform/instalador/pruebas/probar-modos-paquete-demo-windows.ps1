<#
IT-488 (DEC-257, DEC-258): valida con el PAQUETE DEMO regenerado de Windows los modos 1, 2 y 3, el SAT roto (salida 4 y reintento) y restablecer a limpia.
Instala de verdad: solo en la CI de Windows o en una máquina de prueba, como administrador.
Uso: .\probar-modos-paquete-demo-windows.ps1 -Paquete instalacion-demo-<v>-win-x64.zip [-Puerto 8447] [-MysqlPuerto 3394]
#>
param([Parameter(Mandatory)][string]$Paquete, [int]$Puerto = 8447, [int]$MysqlPuerto = 3394)
$ErrorActionPreference = 'Stop'
function Falla([string]$m) { throw "FALLA  $m" }
function Pasa([string]$m) { Write-Host "PASA   $m" }
$T = Join-Path ([IO.Path]::GetTempPath()) ('modos-demo-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
Expand-Archive -LiteralPath $Paquete -DestinationPath (Join-Path $T 'p') -Force
$Raiz = (Get-ChildItem (Join-Path $T 'p') -Directory | Select-Object -First 1).FullName
$Car = 'C:\PruebaModosDemo'; $Serv = 'PruebaModosDemo'; $Base = 'demo_modos'
Copy-Item (Join-Path $Raiz 'catalogos\catalogos-sat.zip') (Join-Path $T 'sat-bueno.zip')
function Des { $ErrorActionPreference = 'Continue'; if (Test-Path $Car) { try { & (Join-Path $Raiz 'desinstalar.ps1') -Carpeta $Car -NombreServicio $Serv -BorrarTodo -ConfirmoBorrarTodo *> $null } catch { Write-Host "Limpieza: $_" } } }
$negocio = @{ SucursalNombre = 'Matriz'; SucursalCodigo = 'S1'; Organizacion = 'Org prueba'; RazonSocial = 'Empresa SA'; IdentificadorFiscal = 'XAXX010101000'; ZonaHoraria = 'America/Mexico_City'
              PreciosConImpuesto = 'si'; AdminNombreAcceso = 'admin'; AdminNombre = 'Admin'; PrimeraPcNombre = 'Caja'; PrimeraPcTipo = 'caja' }
function Instalar([string]$Modo, [hashtable]$Extra = @{}) {
    $p = @{ ModoInstalacion = $Modo; Carpeta = $Car; NombreServicio = $Serv; BaseDatos = $Base; Puerto = $Puerto; Direccion = 'localhost'; MysqlPuerto = $MysqlPuerto }
    if ($Modo -ne '3') { $p['Mysql'] = 'instalar' }   # el modo 3 no admite -Mysql: la demo instala su propio MySQL
    foreach ($k in $Extra.Keys) { $p[$k] = $Extra[$k] }
    $pares = ($p.GetEnumerator() | ForEach-Object { "-$($_.Key)", "$($_.Value)" })
    $linea = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Raiz 'instalar.ps1')) + $pares
    # PowerShell 5.1 con Stop convierte el stderr del hijo en NativeCommandError: hay casos que esperan fallo, así que se mira el código.
    $ErrorActionPreference = 'Continue'
    $salida = $null | & powershell.exe @linea 2>&1 | ForEach-Object { "$_" } | Out-String
    return @{ Codigo = $LASTEXITCODE; Salida = $salida }
}
function Marca { $ErrorActionPreference = 'Continue'; $r = & (Join-Path $Car 'comando.ps1') marca-instalacion leer 2>$null; return (($r | ForEach-Object { "$_".Trim() } | Where-Object { $_ -match '^(tipo|catalogos)=' }) -join ' ') }
function Sql([string]$Consulta) {
    $cnf = Join-Path $T 'm.cnf'
    [IO.File]::WriteAllText($cnf, "[client]`nhost=127.0.0.1`nport=$MysqlPuerto`nuser=plataforma_mig`npassword=$(Leer-Protegido (Join-Path $Car 'secretos\mysql-migracion.clave.dpapi'))`n")
    return ((& (Join-Path $Car 'mysql\bin\mysql.exe') "--defaults-extra-file=$cnf" -N -e $Consulta $Base) | Out-String).Trim()
}
. (Join-Path $Raiz 'lib\comun.ps1')
# IT-1247 (AC-1247-4): el humo sobre la demo real, con la huella que imprimió el instalador y sin secretos de la instalación en su salida (DEC-276).
function Humo-Real([string]$Momento, [hashtable]$Opciones) {
    $secretos = @($script:secretosDemo) + @(Get-ChildItem -LiteralPath (Join-Path $Car 'secretos') -Filter 'mysql-*.clave.dpapi' | ForEach-Object { Leer-Protegido $_.FullName })
    $lineas = New-Object System.Collections.Generic.List[string]; $interrupcion = ''
    $global:LASTEXITCODE = 0
    try { & (Join-Path $PSScriptRoot 'humo-posinstalacion.ps1') -Carpeta $Car -Servicio $Serv -Url "https://127.0.0.1:$Puerto" -Huella $script:huellaDemo -VersionEsperada ((Get-Content -Raw -LiteralPath (Join-Path $Raiz 'VERSION')).Trim()) @Opciones *>&1 | ForEach-Object { $lineas.Add("$_") } }
    catch { $interrupcion = "$_" }
    $codigoHumo = $global:LASTEXITCODE; $global:LASTEXITCODE = 0
    $todo = ($lineas -join "`n") + "`n" + $interrupcion
    foreach ($s in $secretos) {
        if (-not $s) { Falla 'AC-1247-5: no se pudo leer un secreto de la instalación, así que la salida del humo no se puede comprobar' }
        if ($todo.Contains($s)) { Falla 'AC-1247-5: la salida del humo contiene un secreto de la instalación (DEC-276); no se muestra' }
    }
    $lineas | ForEach-Object { Write-Host $_ }
    if ($interrupcion -or $codigoHumo -ne 0 -or $lineas -cnotcontains 'RESULTADO: PASA') { Falla "AC-1247-4: el humo de $Momento salió con código $codigoHumo $interrupcion" }
    Pasa "AC-1247-4: humo en verde en $Momento, sin secretos en su salida"
}
try {
    Write-Host '== AC-DEMO-488-01'
    if (-not (Test-Path (Join-Path $Raiz 'demo\demo.sql.gz'))) { Falla 'AC-DEMO-488-01: el paquete no trae demo\' }
    $manifiesto = Get-Content -Raw -LiteralPath (Join-Path $Raiz 'demo\manifiesto-demo.json') | ConvertFrom-Json
    if ($manifiesto.huellaMigraciones -notmatch '^[0-9a-f]{64}$') { Falla 'AC-DEMO-488-01: el manifiesto no trae huellaMigraciones' }
    Pasa 'AC-DEMO-488-01: demo\ está en el paquete y el manifiesto trae huellaMigraciones (la coincidencia exacta la comprueba empaquetar-demo al armarlo)'

    Write-Host '== Modo 3 (demo) y AC-DEMO-488-02'
    $r = Instalar '3'
    if ($r.Codigo -ne 0) { Write-Host $r.Salida; Falla "modo 3: debía salir con 0 y salió con $($r.Codigo)" }
    if ((Marca) -ne 'tipo=demo catalogos=cargados') { Falla "AC-DEMO-488-02: la marca del modo 3 debía ser demo y cargados (es: $(Marca))" }
    if ([int](Sql 'SELECT COUNT(*) FROM fis_catalogo_version') -lt 1) { Falla 'AC-DEMO-488-02: la demo debía traer los catálogos del SAT' }
    Pasa 'modo 3: demo instalada, tipo=demo, catalogos=cargados y catálogos SAT presentes'

    Write-Host '== Humo sobre la demo real (IT-1247, AC-1247-4)'
    $m = [regex]::Matches($r.Salida, 'Huella SHA-256 de la autoridad[^\r\n]*?((?:[0-9A-F]{2}:){31}[0-9A-F]{2})')
    if (-not $m.Count) { Falla 'AC-1247-3: el instalador no imprimió la línea «Huella SHA-256 de la autoridad …»; el humo no se corre con una huella calculada del archivo' }
    $script:huellaDemo = $m[$m.Count - 1].Groups[1].Value
    # Una contraseña temporal por usuario («usuario · rol · contraseña · vence»; el separador y la «ó» pueden llegar con otra página de códigos) y el código de la primera PC.
    $temporales = @([regex]::Matches($r.Salida, '(\S+) \S{1,3} \d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z') | ForEach-Object { $_.Groups[1].Value })
    $codigoPc = [regex]::Match($r.Salida, 'activaci\S{1,3}n: (\d{8})').Groups[1].Value
    if (-not $temporales.Count -or -not $codigoPc) { Falla 'AC-1247-5: la instalación de la demo no mostró sus contraseñas temporales y el código de activación; no se puede comprobar la salida del humo' }
    $script:secretosDemo = $temporales + $codigoPc
    Humo-Real 'la demostración' @{ Tipo = 'demo' }

    Write-Host '== Restablecer a limpia sobre la demo real'
    $res = & { $ErrorActionPreference = 'Continue'; $null | & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $Raiz 'restablecer-limpia.ps1') -Carpeta $Car -Palabra RESTABLECER 2>&1 | ForEach-Object { "$_" } | Out-String }
    if ($LASTEXITCODE -ne 0) { Write-Host $res; Falla "restablecer: debía salir con 0 y salió con $LASTEXITCODE" }
    if ((Marca) -ne 'tipo=productiva catalogos=cargados' -or (Sql 'SELECT COUNT(*) FROM core_organizacion') -ne '0' -or -not (Get-ChildItem (Join-Path $Car 'respaldos-previos') -Filter '*.respaldo')) { Falla "restablecer: debía dejar la base productiva, sin organización y con respaldo previo (marca: $(Marca))" }
    & { $ErrorActionPreference = 'Continue'; $null | & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $Raiz 'restablecer-limpia.ps1') -Carpeta $Car -Palabra RESTABLECER *> $null }
    if ($LASTEXITCODE -ne 3) { Falla "restablecer: la segunda corrida debía negarse (3) y salió con $LASTEXITCODE" }
    Pasa 'restablecer a limpia: productiva, sin organización, con respaldo previo; la segunda corrida se niega'
    Humo-Real 'la demostración restablecida a limpia (instalación normal)' @{}
    Des

    Write-Host '== Modo 1'
    $r = Instalar '1' $negocio; if ($r.Codigo -ne 0) { Write-Host $r.Salida; Falla "modo 1: salió con $($r.Codigo)" }
    if ((Marca) -ne 'tipo=productiva catalogos=no_solicitados' -or (Sql 'SELECT COUNT(*) FROM fis_catalogo_version') -ne '0') { Falla "modo 1: debía quedar sin catálogos del SAT (marca: $(Marca))" }
    Pasa 'modo 1: base limpia sin catálogos del SAT'
    Des
    Write-Host '== Modo 2'
    $r = Instalar '2' $negocio; if ($r.Codigo -ne 0) { Write-Host $r.Salida; Falla "modo 2: salió con $($r.Codigo)" }
    if ((Marca) -ne 'tipo=productiva catalogos=cargados' -or (Sql 'SELECT COUNT(*) FROM fis_catalogo_version') -ne '1') { Falla "modo 2: debía quedar con los catálogos cargados (marca: $(Marca))" }
    Pasa 'modo 2: base limpia con los catálogos del SAT'
    Des
    Write-Host '== SAT roto en el modo 2'
    [IO.File]::WriteAllText((Join-Path $Raiz 'catalogos\catalogos-sat.zip'), 'esto no es un zip')
    [IO.File]::WriteAllText((Join-Path $Raiz 'HUELLA'), (Huella-Carpeta $Raiz) + "`n")
    $r = Instalar '2' $negocio
    if ($r.Codigo -ne 4 -or $r.Salida -notmatch 'CAT.LOGOS SAT PENDIENTES' -or (Marca) -ne 'tipo=productiva catalogos=pendientes') { Write-Host $r.Salida; Falla "SAT roto: debía salir con 4, avisar y dejar pendientes (rc=$($r.Codigo), marca: $(Marca))" }
    & { $ErrorActionPreference = 'Continue'; & (Join-Path $Car 'comando.ps1') cargar-catalogos-fiscales (Join-Path $T 'sat-bueno.zip') *> $null }
    if ($LASTEXITCODE -ne 0 -or (Marca) -ne 'tipo=productiva catalogos=cargados') { Falla 'SAT roto: el reintento debía dejar los catálogos cargados' }
    Pasa 'SAT roto: instalada con aviso (4), pendientes y el reintento los deja cargados'
    # comando.ps1 corre en este mismo proceso: no puede dejar en el entorno la cadena de migrar (el preparador de la demo la rechaza, R6).
    & { $ErrorActionPreference = 'Continue'; & (Join-Path $Car 'comando.ps1') migrar *> $null }
    if (Test-Path Env:\Plataforma__BaseDatos__CadenaConexionMigrar) { Falla 'comando.ps1 dejó la cadena de migrar en el entorno' }
    Write-Host 'RESULTADO: todo pasa'
    # Las negativas dejan $LASTEXITCODE distinto de 0 y el paso de la integración continua lo tomaría como fallo.
    exit 0
} finally { Des; Remove-Item -LiteralPath $T -Recurse -Force -ErrorAction SilentlyContinue }
