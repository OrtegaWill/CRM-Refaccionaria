<#
IT-1300 (SPEC-INS-001 §2 y §5.1): una migración inicial que falla a medias en una base creada por esta instalación la deja recreada y vacía, y el
reintento termina bien. Una base que ya existía, con contenido o dudosa NUNCA se borra.
Parte A, siempre: sustitutos de mysql, mysqldump y del comando de migrar, en una carpeta temporal; registra las llamadas y no toca el equipo.
Parte B, solo con -Mysql y -Cnf: las funciones contra un MySQL de PRUEBA. Crea bases y cuentas propias (it1300…) y al terminar borra solo esas.
No se llama probar-sust-*: probar-windows.ps1 correría esas sin -Mysql ni -Cnf.
Uso: .\probar-base-incompleta-windows.ps1 [-Guiones carpeta con instalar.ps1 y lib\] [-Mysql ruta\mysql.exe -Cnf credenciales-de-administrador.cnf]
#>
param([string]$Guiones, [string]$Mysql, [string]$Cnf)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }
if ([bool]$Mysql -ne [bool]$Cnf) { throw 'FALLA  IT-1300: -Mysql y -Cnf van juntos' }
. (Join-Path $Guiones 'lib\comun.ps1')

$script:fallas = 0
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { $script:fallas++; Write-Host "FALLA  $Texto" } }

$T = Join-Path ([IO.Path]::GetTempPath()) ('it1300-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
$marca = Join-Path $T 'instalacion-incompleta'
$respaldos = Join-Path $T 'respaldos'; New-Item -ItemType Directory $respaldos | Out-Null
$temporal = Join-Path $T 'tmp'; New-Item -ItemType Directory $temporal | Out-Null

try {
    # ================================================================ parte A: sustitutos (en su propio ámbito, para que la parte B use lo real)
    & {
        $sim = @{}
        function Preparar([bool]$Existe, [int]$Objetos, [string]$TextoMarca) {
            $sim.Existe = $Existe; $sim.Objetos = $Objetos; $sim.Propias = 0; $sim.Sucursales = '0 0'; $sim.Privilegios = '4'
            # Candado visto antes de «migrar», después (una lista: la última respuesta se repite) y en la sesión del DROP.
            $sim.LibreAntes = '1'; $sim.LibreDespues = @('1'); $sim.LibreAlBorrar = '1'; $sim.Lecturas = 0; $sim.AlMirar = $null
            $sim.Datos = 0; $sim.Volcados = 0; $sim.AlVolcar = $null; $sim.SinCierre = $false; $sim.Borrados = 0
            $sim.VolcadoFalla = $false; $sim.RecrearFalla = $false; $sim.Migraciones = 0; $sim.MigrarBien = $false
            $sim.Log = New-Object System.Collections.Generic.List[string]
            foreach ($x in @($marca, "$marca.nueva")) { if (Test-Path -LiteralPath $x) { Remove-Item -Recurse -Force -LiteralPath $x } }
            Get-ChildItem -LiteralPath $respaldos -File | Remove-Item -Force
            if ($TextoMarca) { [IO.File]::WriteAllText($marca, "$TextoMarca`n") }
        }
        function Resultado([int]$Codigo, [string]$Salida) { return (New-Object psobject -Property @{ Codigo = $Codigo; Salida = $Salida }) }
        function Invoke-Nativo([string]$Exe, [string[]]$Argumentos) {
            if ($Exe -ceq 'mysqldump-sustituto') {
                $sim.Log.Add('VOLCADO')
                if ($sim.VolcadoFalla) { return (Resultado 2 'mysqldump: falla de prueba') }
                $archivo = @($Argumentos | Where-Object { $_.StartsWith('--result-file=') })[0].Substring('--result-file='.Length)
                $sim.Volcados++
                $contenido = "-- volcado sustituto`nobjetos=$($sim.Objetos) datos=$($sim.Datos)`n"
                if (-not $sim.SinCierre) { $contenido += "-- Dump completed on 2026-01-01 00:00:0$($sim.Volcados)`n" }
                [IO.File]::WriteAllText($archivo, $contenido)
                if ($sim.AlVolcar) { & $sim.AlVolcar $sim.Volcados }   # lo que pase mientras dura el volcado
                return (Resultado 0 '')
            }
            if ($Exe -cne 'mysql-sustituto') { throw "sustituto: programa no previsto: $Exe" }
            $sql = $Argumentos[$Argumentos.Count - 1]
            if ($sql.StartsWith('source ')) { $sql = [IO.File]::ReadAllText($sql.Substring(7)) }
            $sim.Log.Add($sql)
            if ($sql -match 'COUNT\(DISTINCT p\.t\)') { return (Resultado 0 $sim.Privilegios) }
            if ($sql -match 'information_schema\.routines') { return (Resultado 0 "$($sim.Objetos)") }
            if ($sql -match "table_name IN \('core_migracion'") { return (Resultado 0 "$($sim.Propias)") }
            if ($sql -match 'core_sucursal s') { return (Resultado 0 $sim.Sucursales) }
            if ($sql -match 'IS_FREE_LOCK') {
                if ($sim.Migraciones -eq 0) { return (Resultado 0 $sim.LibreAntes) }
                $i = [Math]::Min($sim.Lecturas, $sim.LibreDespues.Count - 1); $sim.Lecturas++
                $libre = $sim.LibreDespues[$i]
                if ($sim.AlMirar) { & $sim.AlMirar $libre }
                return (Resultado 0 $libre)
            }
            if ($sql -match 'partial_revokes') { return (Resultado 0 '0') }
            if ($sql -match 'DROP DATABASE') {
                # Como el servidor: solo respeta el candado la sentencia que lo pide en su propia sesión y condiciona el DROP a tenerlo.
                if ($sql -match 'GET_LOCK' -and $sql -match "IF\(@libre = 1, 'DROP" -and $sim.LibreAlBorrar -cne '1') { return (Resultado 0 'ocupada') }
                if ($sim.RecrearFalla) { return (Resultado 1 'no se pudo') }
                $sim.Borrados++; $sim.Objetos = 0; $sim.Propias = 0; $sim.Sucursales = '0 0'; return (Resultado 0 'recreada')
            }
            if ($sql -match '^\s*CREATE DATABASE (?!IF)') {
                if ($sim.Existe) { return (Resultado 1 'ERROR 1007: database exists') }
                $sim.Existe = $true; return (Resultado 0 '')
            }
            # Como MySQL: con IF NOT EXISTS termina bien aunque la base ya exista.
            if ($sql -match '^\s*CREATE DATABASE IF NOT EXISTS') { $sim.Existe = $true; return (Resultado 0 '') }
            throw "sustituto: consulta no prevista: $sql"
        }
        function Borrados { return $sim.Borrados }
        function Volcados { return $sim.Volcados }
        function Guardados { return @(Get-ChildItem -LiteralPath $respaldos -Filter '*-antes-de-recrear.sql.gz').Count }

        $base = 'plataforma'
        $id = Identidad-Base '127.0.0.1' 3306 $base
        $fallaAMedias = { $sim.Migraciones++; $sim.Objetos = 5; $sim.Propias = 1; $false }
        $terminaBien = { $sim.Migraciones++; $sim.Objetos = 40; $true }
        function Crear { return (Crear-BaseConMarca 'a.cnf' 'mysql-sustituto' $base $marca $id) }
        function Migrar([scriptblock]$Comando) {
            try {
                Migrar-ConMarca -Marca $marca -Identidad $id -Cnf 'm.cnf' -Mysql 'mysql-sustituto' -Mysqldump 'mysqldump-sustituto' -Base $base -Codigo 'S1' `
                    -Fiscal 'XAXX010101000' -Temporal $temporal -Respaldos $respaldos -Migrar $Comando | Out-Null
                return ''
            } catch { return $_.Exception.Message }
        }
        function Comprobar { try { [void](Comprobar-MarcaIncompleta $marca $id 'm.cnf' 'mysql-sustituto' $base 'S1' 'XAXX010101000' $temporal); return '' } catch { return $_.Exception.Message } }

        # AC-1300-1: base creada por esta instalación, falla a medias: recreada y vacía, con marca; el reintento termina bien y la quita.
        Preparar $false 0 ''
        Afirmar ((Crear) -and (Es-MarcaIncompleta $marca $id)) 'A AC-1300-1: crear la base que no existía pone la marca'
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 1 -and $sim.Objetos -eq 0 -and (Es-MarcaIncompleta $marca $id) -and $m -match 'se recreó vacía' -and $m -match 'es repetible') "A AC-1300-1: falla a medias: recreada vacía y la marca sigue ($m)"
        Afirmar (@(Get-ChildItem -LiteralPath $respaldos -Filter '*-antes-de-recrear.sql.gz').Count -eq 1) 'A AC-1300-1: antes de borrar quedó el volcado en respaldos'
        Afirmar ($sim.Log.IndexOf('VOLCADO') -lt $sim.Log.FindIndex([Predicate[string]] { param($l) $l -match 'DROP DATABASE' })) 'A AC-1300-1: el volcado va antes del DROP'
        $m = Migrar $terminaBien
        Afirmar (-not $m -and (Borrados) -eq 1 -and -not (Test-Path -LiteralPath $marca)) "A AC-1300-1: el reintento termina bien y quita la marca ($m)"

        # AC-1300-2: base con datos y sin marca.
        Preparar $true 3 ''
        $m = Migrar $fallaAMedias
        Afirmar ($sim.Migraciones -eq 1 -and (Borrados) -eq 0 -and -not (Test-Path -LiteralPath $marca) -and $m -match 'No se tocó la base') "A AC-1300-2: base con datos sin marca: no se borra ni se marca ($m)"

        # AC-1300-3: marca de esta base y contenido cargado a mano.
        Preparar $true 4 $id
        $m = Comprobar
        Afirmar ($m -match 'No se tocó la base') "A AC-1300-3: marca y contenido: la comprobación previa aborta ($m)"
        $m = Migrar $terminaBien
        Afirmar ($sim.Migraciones -eq 0 -and (Borrados) -eq 0 -and (Es-MarcaIncompleta $marca $id) -and $m -match 'No se tocó la base') "A AC-1300-3: marca y contenido: no se migra ni se borra ($m)"

        # AC-1300-4: marca de otro anfitrión, otro puerto u otra base (con la base vacía: solo la identidad niega el permiso).
        foreach ($otra in @("otro-anfitrion:3306:$base", "127.0.0.1:3307:$base", '127.0.0.1:3306:otra', '127.0.0.1:3306:Plataforma')) {
            Preparar $true 0 $otra
            $m = Migrar $fallaAMedias
            Afirmar ((Borrados) -eq 0 -and [IO.File]::ReadAllText($marca).Trim() -ceq $otra -and $m -match 'No se tocó la base') "A AC-1300-4: la marca «$otra» no da permiso de borrar ($m)"
        }

        # AC-1300-5: la base ya existía (vacía): no la creó esta instalación.
        Preparar $true 0 ''
        Afirmar ((-not (Crear)) -and -not (Test-Path -LiteralPath $marca)) 'A AC-1300-5: una base que ya existía no recibe marca'
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'ya existía') "A AC-1300-5: y no se recrea; el mensaje lo dice ($m)"

        # AC-1300-6: cuenta sin EVENT y una base que solo tiene un evento: information_schema lo calla (0 objetos).
        Preparar $true 0 $id; $sim.Privilegios = '3'
        $m = Migrar $fallaAMedias
        Afirmar ($sim.Migraciones -eq 0 -and (Borrados) -eq 0 -and $m -match 'no se pudo comprobar') "A AC-1300-6: sin poder ver toda la base se niega sin migrar ($m)"

        # AC-1300-7: el candado visto ocupado una sola vez, en cualquier momento, niega el DROP.
        Preparar $true 0 $id; $sim.LibreAntes = '0'
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'candado de migraciones') "A AC-1300-7: ocupado antes de migrar y libre al fallar: no hay DROP ($m)"
        Afirmar (@($sim.Log | Where-Object { $_ -match "IS_FREE_LOCK\('plataforma_migraciones:plataforma'\)" }).Count -ge 1) 'A AC-1300-7: pregunta por el candado que usa «migrar»'
        # Caso real: «migrar» falla porque otra instancia aplica migraciones; al soltar el candado ya hay una sucursal.
        Preparar $true 0 $id; $sim.LibreDespues = @('0', '1'); $sim.AlMirar = { param($libre) if ($libre -eq '0') { $sim.Sucursales = '1 0'; $sim.Propias = 3 } }
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'candado de migraciones') "A AC-1300-7: ocupado al fallar y luego libre: no se espera ni se borra ($m)"
        Preparar $true 0 $id; $sim.LibreAlBorrar = '0'
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'candado de migraciones') "A AC-1300-7: tomado después del volcado: la sesión del DROP no borra ($m)"

        # Lo que cambia mientras se vuelca: sucursal nueva (con el mismo volcado), datos nuevos o estado que ya no se puede ver.
        Preparar $true 0 $id; $sim.AlVolcar = { param($n) if ($n -eq 1) { $sim.Sucursales = '1 0'; $sim.Propias = 3 } }
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'No se tocó la base') "A: aparece una sucursal durante el volcado: no se borra ($m)"
        Preparar $true 0 $id; $sim.AlVolcar = { param($n) if ($n -eq 2) { $sim.Sucursales = '1 0'; $sim.Propias = 3 } }
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'ya tiene sucursales') "A: se vuelve a clasificar después del volcado, justo antes del DROP ($m)"
        Preparar $true 0 $id; $sim.AlVolcar = { param($n) if ($n -eq 1) { $sim.Datos = 7 } }
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'contenido cambió') "A: cambian los datos durante el volcado: no se borra ($m)"
        Preparar $true 0 $id; $sim.AlVolcar = { param($n) if ($n -eq 2) { $sim.Privilegios = '3' } }
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'No se tocó la base') "A: si al volver a mirar el estado es indeterminado, no se borra ($m)"
        Preparar $true 0 $id; $sim.SinCierre = $true
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and (Guardados) -eq 0 -and $m -match 'no se pudo volcar entera') "A P-3: un volcado sin «Dump completed» no vale y no se borra ($m)"

        # La marca se lee una vez: si no se puede leer, no se salta ninguna comprobación ni se migra.
        Preparar $true 4 $id
        $retiene = [IO.File]::Open($marca, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        try { $m = Migrar $fallaAMedias; $previa = Comprobar } finally { $retiene.Dispose() }
        Afirmar ($sim.Migraciones -eq 0 -and (Borrados) -eq 0 -and $m -match 'no se pudo leer' -and $previa -match 'no se pudo leer') "A: con la marca ilegible se aborta sin migrar ($m)"

        # AC-1300-8: una excepción, o no saber cómo terminó, no dan permiso.
        Preparar $true 0 $id
        $m = Migrar { $sim.Objetos = 5; throw 'corte de prueba' }
        Afirmar ((Borrados) -eq 0 -and (Es-MarcaIncompleta $marca $id) -and $m -match 'corte de prueba') "A AC-1300-8: con una excepción no hay DROP y la marca sigue ($m)"
        Preparar $true 0 $id
        $m = Migrar { $sim.Objetos = 5 }
        Afirmar ((Borrados) -eq 0 -and (Es-MarcaIncompleta $marca $id) -and $m -match 'No se tocó la base') "A AC-1300-8: sin resultado de «migrar» no hay DROP ($m)"

        # Ante la duda: falla y sigue vacía, ya tiene sucursales, no se puede volcar, o no se puede recrear.
        Preparar $true 0 $id
        $m = Migrar { $false }
        Afirmar ((Borrados) -eq 0 -and (Volcados) -eq 0 -and $m -match 'sigue vacía') "A: si tras el fallo sigue vacía no se borra nada ($m)"
        Preparar $true 0 $id; $sim.Sucursales = '1 0'
        $m = Migrar { $sim.Objetos = 5; $sim.Propias = 3; $false }
        Afirmar ((Borrados) -eq 0 -and $m -match 'ya tiene sucursales') "A: con sucursales en la base no se borra ($m)"
        Preparar $true 0 $id; $sim.VolcadoFalla = $true
        $m = Migrar $fallaAMedias
        Afirmar ((Borrados) -eq 0 -and $m -match 'no se pudo volcar') "A P-3: si el volcado falla no se borra ($m)"
        Preparar $true 0 $id; $sim.RecrearFalla = $true
        $m = Migrar $fallaAMedias
        Afirmar ($m -match 'no se pudo recrear' -and $m -notmatch 'es repetible') "A: si no se puede recrear lo dice ($m)"

        # AC-1300-10: no se puede escribir la marca (su nombre es una carpeta): falla antes de migrar.
        Preparar $false 0 ''; New-Item -ItemType Directory $marca | Out-Null
        $m = ''; try { [void](Crear) } catch { $m = $_.Exception.Message }
        Afirmar ($m -match 'no se pudo escribir la marca' -and (Borrados) -eq 0 -and $sim.Objetos -eq 0) "A AC-1300-10: sin marca escrita, falla antes de migrar ($m)"
        Afirmar ($m -match 'Repetir no basta' -and $m -match 'borre la base vacía') 'A AC-1300-10: el mensaje no invita a repetir sin más'

        # ------------------------------------------------------------ las funciones de instalar.ps1, tomadas por AST
        $rutaInstalar = (Resolve-Path -LiteralPath (Join-Path $Guiones 'instalar.ps1')).Path
        $t1 = $null; $e1 = $null
        $arbol = [System.Management.Automation.Language.Parser]::ParseFile($rutaInstalar, [ref]$t1, [ref]$e1)
        foreach ($nombre in 'Preparar-Base', 'Migrar-InstalacionNueva') {
            $f = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $nombre }, $true))
            if ($f.Count -ne 1) { throw "FALLA  no está exactamente una vez $nombre en instalar.ps1 ($($f.Count))" }
            Invoke-Expression $f[0].Extent.Text
        }
        function Invoke-Sql([string]$CnfSql, [string]$Sql, [string]$BaseSql) {
            if ($Sql -ceq 'SELECT 1' -and $BaseSql) { $sim.Unos++; if ($sim.Unos -eq 1) { return (Resultado 1 'no existe') }; return (Resultado 0 '1') }
            if ($Sql -ceq 'SELECT VERSION()') { return (Resultado 0 '8.4.0') }
            if ($Sql -match 'FROM mysql\.user') { return (Resultado 0 '0') }
            return (Resultado 0 '')
        }
        function Info { param($Texto) }
        function Migrar-Base { $sim.Migraciones++; if (-not $sim.MigrarBien) { $sim.Objetos = 5; $sim.Propias = 1 }; return $sim.MigrarBien }
        $Mysql = 'instalar'; $BaseDatos = $base; $clienteMysql = 'mysql-sustituto'; $dumpMysql = 'mysqldump-sustituto'; $tmpMysql = $temporal; $resp = $respaldos
        $cnfMig = 'm.cnf'; $cnfApp = 'p.cnf'; $cnfAdmin = 'a.cnf'; $appUsuario = 'plataforma_app'; $migUsuario = 'plataforma_mig'; $appClave = 'x'; $migClave = 'x'; $MysqlHostUsuario = ''
        $SucursalCodigo = 'S1'; $IdentificadorFiscal = 'XAXX010101000'; $marcaIncompleta = $marca; $identidadBase = $id

        foreach ($caso in @(@('nueva', '', $false, $true), @('nueva', '', $true, $false), @('actualizar', '', $false, $false), @('nueva', 'respaldo.sql.gz', $false, $false))) {
            Preparar $caso[2] 0 ''; $sim.Unos = 0; $modo = $caso[0]; $RestaurarBase = $caso[1]
            Preparar-Base
            Afirmar ((Es-MarcaIncompleta $marca $id) -eq $caso[3]) "A: Preparar-Base (modo $($caso[0]), restaurar '$($caso[1])', ya existía $($caso[2])) pone la marca: $($caso[3])"
        }

        $RestaurarBase = ''; $script:respaldoInstalacion = $null
        Preparar $true 0 $id
        $m = ''; try { Migrar-InstalacionNueva } catch { $m = $_.Exception.Message }
        Afirmar ($sim.Migraciones -eq 1 -and (Borrados) -eq 1 -and $m -match 'se recreó vacía') "A AC-1300-1: Migrar-InstalacionNueva recrea la base creada por esta instalación ($m)"
        $sim.MigrarBien = $true
        $m = ''; try { Migrar-InstalacionNueva } catch { $m = $_.Exception.Message }
        Afirmar (-not $m -and -not (Test-Path -LiteralPath $marca)) "A AC-1300-1: Migrar-InstalacionNueva quita la marca al terminar bien ($m)"

        # AC-1300-9: con -RestaurarBase, una marca vieja no da permiso.
        $RestaurarBase = 'respaldo.sql.gz'
        Preparar $true 30 $id
        $m = ''; try { Migrar-InstalacionNueva } catch { $m = $_.Exception.Message }
        Afirmar ($sim.Migraciones -eq 1 -and (Borrados) -eq 0 -and (Volcados) -eq 0 -and $m -match 'es repetible') "A AC-1300-9: restaurando, migra como siempre y no borra ($m)"
        $sim.MigrarBien = $true
        Migrar-InstalacionNueva
        Afirmar (-not (Test-Path -LiteralPath $marca)) 'A AC-1300-9: la marca vieja se quita'
        $texto = [IO.File]::ReadAllText($rutaInstalar)
        Afirmar ($texto -match '(?s)if \(\$RestaurarBase\) \{(?:(?!Cargar-EnBaseVacia).)*?Quitar-MarcaIncompleta \$marcaIncompleta.*?Cargar-EnBaseVacia') 'A AC-1300-9: instalar.ps1 quita la marca antes de cargar el respaldo'
        Afirmar ($texto -match '(?s)\{ \[void\]\(Comprobar-MarcaIncompleta \$marcaIncompleta[^\r\n]*\}\r?\n\s*if \(-not \$RestaurarBase\) \{ Respaldar-AntesDeMigrar \}') 'A AC-1300-3: instalar.ps1 comprueba la marca antes del respaldo N-01'
    }

    # ================================================================ parte B: MySQL real
    if ($Mysql) {
        $rutaMysql = (Resolve-Path -LiteralPath $Mysql).Path
        $rutaDump = Join-Path (Split-Path -Parent $rutaMysql) 'mysqldump.exe'
        $cnfAdmin = (Resolve-Path -LiteralPath $Cnf).Path
        $lineas = [IO.File]::ReadAllLines($cnfAdmin)
        $anfitrion = @($lineas | Where-Object { $_.StartsWith('host=') })[0].Substring(5)
        $puerto = [int]@($lineas | Where-Object { $_.StartsWith('port=') })[0].Substring(5)
        $sufijo = (Nuevo-Aleatorio 8).ToLowerInvariant()
        $baseB = "it1300_$sufijo"
        $cuentas = @{ mig = "it1300m_$sufijo"; sin = "it1300s_$sufijo" }
        $clave = Nuevo-Aleatorio 24
        function Admin([string]$Sql) {
            $r = Consultar-Sql $cnfAdmin $rutaMysql $Sql $temporal
            if ($r.Codigo -ne 0) { throw "FALLA  IT-1300: el administrador falló: $($r.Salida)" }
            return "$($r.Salida)".Trim()
        }
        $cnfMigra = Join-Path $T 'mig.cnf'; $cnfSinEvento = Join-Path $T 'sin.cnf'
        [IO.File]::WriteAllText($cnfMigra, "[client]`nhost=$anfitrion`nport=$puerto`nuser=$($cuentas.mig)`npassword=$clave`n")
        [IO.File]::WriteAllText($cnfSinEvento, "[client]`nhost=$anfitrion`nport=$puerto`nuser=$($cuentas.sin)`npassword=$clave`n")
        $idB = Identidad-Base $anfitrion $puerto $baseB
        function En-Base([string]$Sql) {
            $r = Consultar-Sql $cnfMigra $rutaMysql "USE ``$baseB``; $Sql" $temporal
            if ($r.Codigo -ne 0) { throw "FALLA  IT-1300: la cuenta de migrar falló: $($r.Salida)" }
            return "$($r.Salida)".Trim()
        }
        function Tablas { return (Admin "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='$baseB'") }
        function Foto-Datos { return (Admin "SELECT COUNT(*) FROM ``$baseB``.datos; CHECKSUM TABLE ``$baseB``.datos;") }
        function Nueva-Base([switch]$ConDatos) {
            [void](Admin "DROP DATABASE IF EXISTS ``$baseB``; CREATE DATABASE ``$baseB`` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;")
            if ($ConDatos) { [void](Admin "CREATE TABLE ``$baseB``.datos (id INT PRIMARY KEY, v VARCHAR(20)); INSERT INTO ``$baseB``.datos VALUES (1,'uno'),(2,'dos'),(3,'tres');") }
            Remove-Item -LiteralPath $marca -Force -ErrorAction SilentlyContinue
        }
        # Un «migrar» que crea una tabla y falla (el DDL queda: es el defecto) y otro que crea la misma tabla y termina bien.
        $migrarFalla = { [void](En-Base 'CREATE TABLE a (id INT PRIMARY KEY)'); $false }
        $migrarBien = { [void](En-Base 'CREATE TABLE a (id INT PRIMARY KEY)'); $true }
        function Migrar-Real([scriptblock]$Comando, [string]$CnfCuenta = $cnfMigra) {
            try {
                Migrar-ConMarca -Marca $marca -Identidad $idB -Cnf $CnfCuenta -Mysql $rutaMysql -Mysqldump $rutaDump -Base $baseB -Codigo 'S1' `
                    -Fiscal 'XAXX010101000' -Temporal $temporal -Respaldos $respaldos -Migrar $Comando | Out-Null
                return ''
            } catch { return $_.Exception.Message }
        }
        Get-ChildItem -LiteralPath $respaldos -File | Remove-Item -Force
        Remove-Item -Recurse -Force -LiteralPath $marca -ErrorAction SilentlyContinue
        $retenedor = $null
        try {
            $enPermisos = Base-EnPermisos $cnfAdmin $rutaMysql $baseB $temporal
            if (-not $enPermisos) { throw 'FALLA  IT-1300: no se pudo leer partial_revokes' }
            foreach ($h in 'localhost', '127.0.0.1') {
                [void](Admin "CREATE USER '$($cuentas.mig)'@'$h' IDENTIFIED BY '$clave'; GRANT ALL PRIVILEGES ON ``$enPermisos``.* TO '$($cuentas.mig)'@'$h';")
                [void](Admin "CREATE USER '$($cuentas.sin)'@'$h' IDENTIFIED BY '$clave'; GRANT SELECT, EXECUTE, TRIGGER, CREATE, DROP ON ``$enPermisos``.* TO '$($cuentas.sin)'@'$h';")
            }

            # AC-1300-5: la base ya existía.
            Nueva-Base
            Afirmar ((-not (Crear-BaseConMarca $cnfAdmin $rutaMysql $baseB $marca $idB)) -and -not (Test-Path -LiteralPath $marca)) 'B AC-1300-5: una base que ya existía no recibe marca'

            # AC-1300-1: creada aquí, falla a medias, reintento.
            [void](Admin "DROP DATABASE ``$baseB``;")
            Afirmar ((Crear-BaseConMarca $cnfAdmin $rutaMysql $baseB $marca $idB) -and (Es-MarcaIncompleta $marca $idB)) 'B AC-1300-1: crear la base pone la marca'
            $m = Migrar-Real $migrarFalla
            Afirmar ($m -match 'se recreó vacía' -and (Base-Vacia $cnfMigra $rutaMysql $baseB) -eq 0 -and (Es-MarcaIncompleta $marca $idB)) "B AC-1300-1: falla a medias: recreada vacía y con marca ($m)"
            $volcados = @(Get-ChildItem -LiteralPath $respaldos -Filter '*-antes-de-recrear.sql.gz')
            $contenido = ''
            if ($volcados.Count -eq 1) {
                $entrada = [IO.File]::OpenRead($volcados[0].FullName)
                try { $lector = New-Object IO.StreamReader((New-Object IO.Compression.GZipStream($entrada, [IO.Compression.CompressionMode]::Decompress))); $contenido = $lector.ReadToEnd(); $lector.Dispose() } finally { $entrada.Dispose() }
            }
            Afirmar ($contenido.Contains('CREATE TABLE `a`')) 'B P-3: el volcado previo tiene lo que se borró'
            $m = Migrar-Real $migrarBien
            Afirmar (-not $m -and (Tablas) -eq '1' -and -not (Test-Path -LiteralPath $marca)) "B AC-1300-1: el reintento termina bien y quita la marca ($m)"

            # AC-1300-2: base con datos sin marca.
            Nueva-Base -ConDatos
            $antes = Foto-Datos
            $m = Migrar-Real $migrarFalla
            Afirmar ((Foto-Datos) -ceq $antes -and (Tablas) -eq '2' -and -not (Test-Path -LiteralPath $marca) -and $m -match 'No se tocó la base') "B AC-1300-2: base con datos: intacta y sin marca ($m)"

            # AC-1300-3: marca y datos cargados a mano.
            Nueva-Base -ConDatos; [void](Poner-MarcaIncompleta $marca $idB)
            $antes = Foto-Datos
            $m = Migrar-Real $migrarBien
            Afirmar ((Foto-Datos) -ceq $antes -and (Tablas) -eq '1' -and $m -match 'No se tocó la base') "B AC-1300-3: marca y datos: no se migra ni se borra ($m)"

            # AC-1300-4: marca de otro destino.
            foreach ($otra in @("otro-anfitrion:${puerto}:$baseB", "${anfitrion}:$($puerto + 1):$baseB", "${anfitrion}:${puerto}:otra")) {
                Nueva-Base; [void](Poner-MarcaIncompleta $marca $otra)
                $m = Migrar-Real $migrarFalla
                Afirmar ((Tablas) -eq '1' -and $m -match 'No se tocó la base') "B AC-1300-4: la marca «$otra» no da permiso ($m)"
            }

            # AC-1300-6: cuenta sin EVENT y base que solo tiene un evento.
            Nueva-Base; [void](Admin "CREATE EVENT ``$baseB``.it1300_evento ON SCHEDULE AT CURRENT_TIMESTAMP + INTERVAL 1 DAY DO DO 0;")
            [void](Poner-MarcaIncompleta $marca $idB)
            $m = Migrar-Real $migrarFalla $cnfSinEvento
            Afirmar ((Admin "SELECT COUNT(*) FROM information_schema.events WHERE event_schema='$baseB'") -eq '1' -and (Tablas) -eq '0' -and $m -match 'no se pudo comprobar') "B AC-1300-6: se niega sin migrar y el evento sigue ($m)"

            # AC-1300-7: otra conexión tiene el candado de migraciones.
            Nueva-Base; [void](Poner-MarcaIncompleta $marca $idB)
            $candado = "plataforma_migraciones:$baseB"
            $guionCandado = Join-Path $T 'candado.sql'
            [IO.File]::WriteAllText($guionCandado, "SELECT GET_LOCK('$candado', 0); SELECT SLEEP(120);")
            $retenedor = Start-Process -FilePath $rutaMysql -ArgumentList "`"--defaults-extra-file=$cnfAdmin`"", '-N', '-e', "`"source $($guionCandado.Replace('\', '/'))`"" `
                -NoNewWindow -PassThru -RedirectStandardOutput (Join-Path $T 'candado.out') -RedirectStandardError (Join-Path $T 'candado.err')
            $conexion = ''
            for ($i = 0; $i -lt 30 -and $conexion -notmatch '^\d+$'; $i++) { Start-Sleep -Seconds 1; $conexion = Admin "SELECT IFNULL(IS_USED_LOCK('$candado'), '');" }
            Afirmar ($conexion -match '^\d+$') 'B AC-1300-7: otra conexión tomó el candado'
            $m = Migrar-Real $migrarFalla
            Afirmar ((Tablas) -eq '1' -and (Es-MarcaIncompleta $marca $idB) -and $m -match 'candado de migraciones') "B AC-1300-7: con el candado tomado no hay DROP ($m)"
            $recreada = Recrear-ConCandado $cnfMigra $rutaMysql $baseB
            Afirmar ($recreada -ceq 'ocupada' -and (Tablas) -eq '1') "B AC-1300-7: la sesión del DROP no borra con el candado ajeno ($recreada)"
            if ($conexion -match '^\d+$') { [void](Admin "KILL $conexion;") }
        } finally {
            if ($retenedor -and -not $retenedor.HasExited) { Stop-Process -Id $retenedor.Id -Force -ErrorAction SilentlyContinue }
            $limpieza = "DROP DATABASE IF EXISTS ``$baseB``;"
            foreach ($h in 'localhost', '127.0.0.1') { $limpieza += " DROP USER IF EXISTS '$($cuentas.mig)'@'$h', '$($cuentas.sin)'@'$h';" }
            $r = Consultar-Sql $cnfAdmin $rutaMysql $limpieza $temporal
            if ($r.Codigo -ne 0) { Write-Warning "IT-1300: no se pudo limpiar $baseB y sus cuentas: $($r.Salida)" }
        }
    } else {
        Write-Host 'OMITE  parte B (MySQL real): se corre con -Mysql y -Cnf'
    }
} finally {
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
if ($script:fallas) { throw "FALLA  IT-1300: $script:fallas aserción(es) sin cumplir" }
