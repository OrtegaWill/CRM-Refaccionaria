<#
Pruebas de confiar-central.ps1 y de la confianza solo del enlace en Windows (IT-1265; SPEC-INS-002 CA-16, CA-17 y CA-21, y sus casos de falla).
Sin -Paquete: el guion, sin instalación. No necesita administrador y no cambia nada fuera de una carpeta temporal.
Con -Paquete: además instala de verdad, INSTALA UNA AUTORIDAD DE PRUEBA en el almacén de la máquina y escribe en hosts; el cliente corre como LocalService
con una tarea programada. Por eso se niega fuera de un ejecutor desechable de GitHub.
Autoridades, certificados y llaves nacen al correr. Necesita openssl, python y Git para Windows. Equivale a probar-confiar-central-linux.sh.
Uso: .\probar-confiar-central-windows.ps1 [-Guiones carpeta] [-Paquete plataforma-X-win-x64.zip -RaizDestinos D:\otra-unidad [-Puerto 8448] [-MysqlPuerto 3393]]
#>
param([string]$Guiones = '', [string]$Paquete = '', [string]$RaizDestinos = '', [int]$Puerto = 8448, [int]$MysqlPuerto = 3393)
$ErrorActionPreference = 'Stop'
if ($Paquete -and ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted')) { throw 'Con -Paquete solo corre en un ejecutor desechable de GitHub: instala una autoridad de prueba y un servidor.' }
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) '..\windows' }
$Guiones = (Resolve-Path -LiteralPath $Guiones).ProviderPath
. (Join-Path $Guiones 'lib\comun.ps1')
. (Join-Path $Guiones 'lib\cifrado.ps1')
$openssl = (Get-Command openssl -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $openssl) { $openssl = Join-Path $env:ProgramFiles 'Git\usr\bin\openssl.exe' }
$python = (Get-Command python -ErrorAction Stop | Select-Object -First 1).Source
$interprete = (Get-Process -Id $PID).Path   # el mismo PowerShell (5.1 o 7) que corre la prueba

$T = Join-Path ([IO.Path]::GetTempPath()) ('it1265-' + [Guid]::NewGuid().ToString('N').Substring(0, 12)); New-Item -ItemType Directory $T | Out-Null
$T = (Get-Item -LiteralPath $T).FullName; $C = Join-Path $T 'c'; New-Item -ItemType Directory $C | Out-Null
$hosts = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'; $hostsOriginal = [IO.File]::ReadAllBytes($hosts)
$otro = 'otro.it1265.test'; $Carpeta = 'C:\PruebaConfiar'; $Servicio = 'PruebaConfiar'; $script:Puerto0 = Get-Random -Minimum 20000 -Maximum 30000; $servidores = New-Object System.Collections.ArrayList
$V1 = ''; $disco = ''; $ajenaInstalada = $null; $script:UltimaSalida = ''
function Pasa([string]$t) { Write-Host "PASA   $t" }
function Falla([string]$t) { throw "FALLA  $t`n--- última salida:`n$script:UltimaSalida" }
function Afirmar([bool]$condicion, [string]$t) { if ($condicion) { Pasa $t } else { Falla $t } }

# IT-1296: un hosts con finales de línea solo CR no se pierde al reescribirlo. Corre las funciones del guion, sacadas de su texto, sobre un hosts temporal.
function Probar-FinesCR([string]$Guion, [string]$Donde) {
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($Guion, [ref]$null, [ref]$null)
    $nombres = 'Leer-Hosts', 'Es-LineaPropia', 'Linea-Propia', 'Otras-Ips', 'Escribir-Hosts', 'Escribir-SinVaciar', 'Poner-Bytes'
    $funciones = @($ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $nombres -contains $n.Name }, $true))
    if ($funciones.Count -ne $nombres.Count) { Falla "confiar-central.ps1 no tiene las funciones $($nombres -join ', ')" }
    foreach ($f in $funciones) { . ([scriptblock]::Create($f.Extent.Text)) }
    function Clear-DnsClientCache { }
    function Resolve-DnsName { param($Name, [switch]$DnsOnly, [switch]$NoHostsFile, $ErrorAction) }
    function Resolver([string]$N) { return @() }
    $hosts = Join-Path $Donde 'hosts-solo-cr'   # nunca el del equipo
    $bytesDeTexto = [Text.Encoding]::GetEncoding(28591); $marca = '# plataforma confiar-central C:\Plataforma'
    $propia = "127.0.0.1 central.prueba.test $marca"
    function Poner([string]$Texto) { [IO.File]::WriteAllBytes($hosts, $bytesDeTexto.GetBytes($Texto)) }
    function Quedo([string]$Texto) { return ($bytesDeTexto.GetString([IO.File]::ReadAllBytes($hosts)) -ceq $Texto) }

    Poner "127.0.0.1 localhost`r$propia`r"; Escribir-Hosts ''
    Afirmar (Quedo "127.0.0.1 localhost`r") 'solo CR, la propia al final: no se borra todo hosts'
    Poner "192.0.2.9 vecino.prueba.test`r$propia"; Escribir-Hosts ''
    Afirmar (Quedo "192.0.2.9 vecino.prueba.test`r") 'solo CR: la línea ajena anterior a la propia queda'
    Poner "127.0.0.1 localhost`r$propia`r192.0.2.8 ultimo.prueba.test`r`n"
    Afirmar (@(Linea-Propia).Count -eq 1) 'solo CR: la propia en medio se reconoce'
    Escribir-Hosts ''
    Afirmar (Quedo "127.0.0.1 localhost`r192.0.2.8 ultimo.prueba.test`r`n") 'solo CR: la propia en medio se quita y lo demás conserva sus finales'
    Poner "192.0.2.7 central.prueba.test`r$propia"
    Afirmar ((@(Otras-Ips 'central.prueba.test') -join ',') -ceq '192.0.2.7') 'solo CR: la línea ajena con el mismo nombre se ve aunque la propia vaya después'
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

# IT-1296: si escribir hosts falla, no queda vacío ni cambiado. Como Probar-FinesCR: las funciones del guion sobre un hosts temporal.
function Probar-EscrituraCortada([string]$Guion, [string]$Donde) {
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($Guion, [ref]$null, [ref]$null)
    $nombres = 'Leer-Hosts', 'Es-LineaPropia', 'Escribir-Hosts', 'Escribir-SinVaciar', 'Poner-Bytes'
    foreach ($f in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $nombres -contains $n.Name }, $true)) { . ([scriptblock]::Create($f.Extent.Text)) }
    function Clear-DnsClientCache { }
    $hosts = Join-Path $Donde 'hosts-cortado'   # nunca el del equipo
    $bytesDeTexto = [Text.Encoding]::GetEncoding(28591); $marca = '# plataforma confiar-central C:\Plataforma'
    $propia = "127.0.0.1 central.prueba.test $marca"; $ajena = "127.0.0.1 localhost`r`n"
    function Contenido([string]$Ruta) { return $bytesDeTexto.GetString([IO.File]::ReadAllBytes($Ruta)) }
    function Intentar([string]$Texto, [string]$Linea) {  # escribe hosts con ese texto, pide el cambio y devuelve el error
        [IO.File]::WriteAllBytes($hosts, $bytesDeTexto.GetBytes($Texto))
        try { Escribir-Hosts $Linea; return '' } catch { return "$($_.Exception.Message)" }
    }
    $temporalAntes = $env:TMP; $env:TMP = $Donde
    try {
        foreach ($caso in @(@('quitar', ($ajena + "$propia`r`n"), ''), @('agregar', $ajena, $propia))) {
            [IO.File]::WriteAllBytes($hosts, $bytesDeTexto.GetBytes($caso[1])); $candado = Bloquear $hosts
            try { $error1 = ''; try { Escribir-Hosts $caso[2] } catch { $error1 = "$($_.Exception.Message)" } } finally { $candado.Dispose() }
            Afirmar ($error1 -and (Contenido $hosts) -ceq $caso[1]) "al $($caso[0]), si la escritura falla: sale con error y hosts sigue idéntico"
        }
        # Falla a media, ya truncado (disco lleno): Poner-Bytes cambiado por uno que corta las primeras escrituras.
        function Poner-Bytes([string]$Ruta, [byte[]]$Datos) {
            $global:IT1296Escrituras++
            if ($global:IT1296Escrituras -le $global:IT1296Fallos) { [IO.File]::WriteAllBytes($Ruta, [byte[]]@($Datos[0..4])); throw 'disco lleno (prueba)' }
            [IO.File]::WriteAllBytes($Ruta, $Datos)
        }
        $con = $ajena + "$propia`r`n"
        foreach ($fallos in 1, 99) {
            $global:IT1296Escrituras = 0; $global:IT1296Fallos = $fallos
            Get-ChildItem -LiteralPath $Donde -Filter 'hosts-antes-*' | Remove-Item -Force
            $error1 = Intentar $con ''
            $copias = @(Get-ChildItem -LiteralPath $Donde -Filter 'hosts-antes-*')
            if ($fallos -eq 1) { Afirmar ($error1 -match 'sigue como estaba' -and (Contenido $hosts) -ceq $con -and $copias.Count -eq 0) 'cortada la escritura, repone hosts y sale con error' }
            else { Afirmar ($copias.Count -eq 1 -and (Contenido $copias[0].FullName) -ceq $con -and $error1.Contains($copias[0].Name) -and $error1 -match 'incompleto') 'si tampoco puede reponer, deja una copia íntegra y dice dónde' }
        }
        Remove-Variable -Scope Global -Name IT1296Escrituras, IT1296Fallos
    } finally { $env:TMP = $temporalAntes }
}

# ---------------------------------------------------------------- certificados de prueba
$TODAS = 'excluded;IP:0.0.0.0/0.0.0.0,excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0'; $SIN4 = 'excluded;IP:0.0.0.0/0.0.0.0'; $SIN6 = 'excluded;IP:0:0:0:0:0:0:0:0/0:0:0:0:0:0:0:0'; $SINSUB = 'excluded;DNS:.localhost'; $SOLO = 'permitted;IP:127.0.0.2/255.255.255.255'
function Ssl([string[]]$Argumentos) { $r = Invoke-Nativo $openssl $Argumentos; if ($r.Codigo -ne 0) { throw "openssl falló: $($r.Salida)" }; return $r.Salida }
function Escribir([string]$Ruta, [string]$Texto) { [IO.File]::WriteAllText($Ruta, $Texto, (New-Object Text.UTF8Encoding($false))) }
function Autoridad([string]$N, [string]$Restriccion, [string]$Basica = 'CA:true,pathlen:0', [string]$Critica = 'critical,', [string]$Cn = '') {
    if (-not $Cn) { $Cn = $N }
    $t = "[req]`ndistinguished_name=dn`nprompt=no`nx509_extensions=v3`n[dn]`nCN=IT-1265 $Cn`n[v3]`nbasicConstraints=critical,$Basica`nkeyUsage=critical,keyCertSign,cRLSign`nextendedKeyUsage=serverAuth`nsubjectKeyIdentifier=hash`n"
    if ($Restriccion) { $t += "nameConstraints=$Critica$Restriccion`n" }
    Escribir "$C\$N.cnf" $t
    [void](Ssl @('req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-keyout', "$C\$N.key", '-out', "$C\$N.crt", '-sha256', '-days', '3', '-config', "$C\$N.cnf"))
}
function Hoja([string]$N, [string]$Ca, [string]$Cn, [string]$San) {
    Escribir "$C\$N.cnf" "[req]`ndistinguished_name=dn`nprompt=no`n[dn]`nCN=$Cn`n[ext]`nbasicConstraints=critical,CA:false`nextendedKeyUsage=serverAuth`nauthorityKeyIdentifier=keyid`nsubjectAltName=$San`n"
    [void](Ssl @('req', '-new', '-newkey', 'rsa:2048', '-nodes', '-keyout', "$C\$N.key", '-out', "$C\$N.csr", '-config', "$C\$N.cnf"))
    [void](Ssl @('x509', '-req', '-in', "$C\$N.csr", '-CA', "$C\$Ca.crt", '-CAkey', "$C\$Ca.key", '-CAcreateserial', '-out', "$C\$N.crt", '-days', '2', '-sha256', '-extfile', "$C\$N.cnf", '-extensions', 'ext'))
}
# IT-1335: la autoridad REAL y su certificado, con el código del central (preparar_red_local, en Bash de Git); así, si el central cambia lo que emite, esta
# prueba lo ve. Lo único distinto del central: aquí no hay root ni permisos de Unix, y «install» solo copia o crea la carpeta.
$bash = Join-Path $env:ProgramFiles 'Git\bin\bash.exe'
if (-not (Test-Path -LiteralPath $bash)) { throw 'Se necesita Git para Windows (su Bash genera la autoridad del central).' }
$autoridadDelCentral = (Resolve-Path -LiteralPath (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) '..\central\lib\autoridad-central.sh')).ProviderPath
Escribir "$T\del-central.sh" (@'
set -euo pipefail
unset MSYS_NO_PATHCONV; export MSYS2_ARG_CONV_EXCL='/CN='   # sin esto, Git convierte «-subj /CN=...» en una ruta de Windows
die() { echo "ERROR: $*" >&2; exit 1; }; info() { :; }
install() {
  local a=() hacer=cp
  while [ $# -gt 0 ]; do case "$1" in -o|-g|-m) shift 2;; -d) hacer="mkdir -p"; shift;; *) a+=("$1"); shift;; esac; done
  $hacer "${a[@]}"
}
PKI="$2/pki"; SEC="$2/secretos"; DOMINIO="$3"; IP_CENTRAL="${4:-}"; USUARIO_CADDY=root; mkdir -p "$PKI"
. "$1"
preparar_red_local
'@ -replace "`r", '')
function Del-Central([string]$N, [string]$Hoja, [string]$Nombre, [string]$Ip = '') {
    $d = "$T\central\$N"; New-Item -ItemType Directory $d | Out-Null
    $a = @("$T\del-central.sh", $autoridadDelCentral, $d, $Nombre) | ForEach-Object { $_ -replace '\\', '/' }
    if ($Ip) { $a += $Ip }
    $r = Invoke-Nativo $bash $a; if ($r.Codigo -ne 0) { throw "el central no generó su autoridad (${N}): $($r.Salida)" }
    Copy-Item "$d\pki\autoridad-central.crt" "$C\$N.crt"; Copy-Item "$d\secretos\autoridad\autoridad-central.llave" "$C\$N.key"
    Copy-Item "$d\pki\central.crt" "$C\$Hoja.crt"; Copy-Item "$d\secretos\certificado.llave" "$C\$Hoja.key"
}
function Restriccion-De([string]$N) { return [Convert]::ToBase64String(@((Certificado-DePem "$C\$N.crt").Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.30' })[0].RawData) }
function Huella([string]$N) { return (Huella-Formato (Certificado-DePem "$C\$N.crt")) }

# ---------------------------------------------------------------- servidor TLS de prueba: anota cada conexión y cada petición
Escribir "$T\servidor.py" @'
import http.server, socket, ssl, sys
crt, llave, ip, puerto, modo, registro = sys.argv[1:]
def anotar(t):
    with open(registro, "a") as f: f.write(t + "\n")
class Manejo(http.server.BaseHTTPRequestHandler):
    def responder(self, codigo, cuerpo):
        self.rfile.read(int(self.headers.get("Content-Length") or 0)); anotar("PETICION " + self.command + " " + self.path)
        self.send_response(codigo); self.send_header("Content-Type", "application/json"); self.send_header("Content-Length", str(len(cuerpo))); self.send_header("Connection", "close")
        self.end_headers(); self.wfile.write(cuerpo)
    def do_GET(self):
        self.responder(503 if modo == "degradado" else 200, b'{"estado":"ok","modo":"%s"}' % (b"sucursal" if modo == "sucursal" else b"central"))
    def do_POST(self): self.responder(422, b'{"codigo":"prueba.it1265"}')
    def log_message(self, *a): pass
class Servidor(http.server.ThreadingHTTPServer):
    allow_reuse_address = False   # en Windows, reutilizar deja que otra corrida atienda el mismo puerto
    address_family = socket.AF_INET6 if ":" in ip else socket.AF_INET
    daemon_threads = True
    def finish_request(self, peticion, cliente):
        anotar("CONEXION")
        try: seguro = contexto.wrap_socket(peticion, server_side=True)
        except (ssl.SSLError, OSError): return
        try: self.RequestHandlerClass(seguro, cliente, self)
        except (ssl.SSLError, OSError): pass
        finally: seguro.close()
contexto = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); contexto.load_cert_chain(crt, llave)
s = Servidor((ip, int(puerto)), Manejo); anotar("LISTO"); s.serve_forever()
'@
function Leer-Registro([string]$Ruta) {
    if (-not (Test-Path -LiteralPath $Ruta)) { return '' }
    $f = [IO.File]::Open($Ruta, 'Open', 'Read', 'ReadWrite'); try { return (New-Object IO.StreamReader($f)).ReadToEnd() } finally { $f.Dispose() }
}
function Servir([string]$Certificado, [string]$Ip = '127.0.0.1', [string]$Modo = 'central') {
    $script:Puerto0++; $reg = "$T\servidor-$($script:Puerto0).log"
    # -WorkingDirectory: instalar.ps1 deja la sesión dentro de $Carpeta, y un servidor que naciera ahí impediría borrarla al desinstalar.
    $p = Start-Process -FilePath $python -WorkingDirectory $T -PassThru -WindowStyle Hidden -ArgumentList @('-I', "`"$T\servidor.py`"", "`"$C\$Certificado.crt`"", "`"$C\$Certificado.key`"", $Ip, $script:Puerto0, $Modo, "`"$reg`"")
    [void]$servidores.Add($p)
    for ($i = 0; $i -lt 100; $i++) { if ((Leer-Registro $reg) -match 'LISTO') { return (New-Object psobject -Property @{ Puerto = $script:Puerto0; Registro = $reg }) }; Start-Sleep -Milliseconds 100 }
    Falla "el servidor de prueba no arrancó ($Certificado)"
}
function Apagar-Servidores { foreach ($p in $servidores) { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } }; $servidores.Clear() }

function Foto-Almacen { return ((Get-ChildItem Cert:\LocalMachine\Root, Cert:\LocalMachine\CA, Cert:\CurrentUser\Root, Cert:\CurrentUser\CA | ForEach-Object { "$($_.PSParentPath)$($_.Thumbprint)" } | Sort-Object) -join "`n") }
function Foto([string]$Dir) {
    $a = @(Get-ChildItem -LiteralPath (Join-Path $Dir 'pki') -Force -Recurse -File | Sort-Object FullName | ForEach-Object { "$($_.FullName) $((Get-FileHash -LiteralPath $_.FullName).Hash) $((Get-Acl -LiteralPath $_.FullName).Sddl)" }) -join "`n"
    return "$a`n$(Foto-Almacen)`n$((Get-FileHash -LiteralPath $hosts).Hash)"
}
function Lineas-Hosts { return @([IO.File]::ReadAllLines($hosts) | Where-Object { $_ -match 'plataforma confiar-central' }).Count }
function Confiar([string[]]$Argumentos) {  # en otro proceso, como lo corre una persona; devuelve el código de salida
    $r = Invoke-Nativo $interprete (@('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $script:DirGuion 'confiar-central.ps1')) + $Argumentos + @('-Carpeta', $script:DirCarpeta))
    $script:UltimaSalida = $r.Salida; return $r.Codigo
}
function Negado([int]$Codigo, [string]$Que, [string]$Patron, [string[]]$Argumentos) {
    $antes = Foto $script:DirCarpeta; $rc = Confiar $Argumentos
    if ($rc -ne $Codigo) { Falla "${Que}: se esperaba salida $Codigo y fue $rc" }
    # La consola corta y recodifica los renglones: se compara sin espacios y solo con patrones sin acentos.
    if (($script:UltimaSalida -replace '\s', '') -notmatch ($Patron -replace '\s', '')) { Falla "${Que}: el mensaje no dice «$Patron»" }
    if ((Foto $script:DirCarpeta) -cne $antes) { Falla "${Que}: cambió pki, el almacén o hosts" }
    Pasa "CA-17: $Que (salida $Codigo, sin cambios)"
}
function Probado([int]$Paso, [string]$Que, [string]$Patron, [string]$Url) {
    $antes = Foto $script:DirCarpeta; $rc = Confiar @('-Probar', '-Url', $Url); $lineas = $script:UltimaSalida -split "`r?`n"
    if ($rc -ne [int]($Paso -ne 0)) { Falla "-Probar, ${Que}: salió $rc" }
    foreach ($i in 1..4) {
        $debe = 'PASA'; if ($Paso -and $i -ge $Paso) { $debe = 'FALLA' }
        if (-not @($lineas | Where-Object { $_ -match "^$debe\s+$i\." }).Count) { Falla "-Probar, ${Que}: el paso $i debía dar $debe" }
    }
    if ($Patron -and ($script:UltimaSalida -replace '\s', '') -notmatch ("FALLA$Paso\..*" + ($Patron -replace '\s', ''))) { Falla "-Probar, ${Que}: no dice «$Patron»" }
    if ((Foto $script:DirCarpeta) -cne $antes) { Falla "-Probar, ${Que}: cambió algo" }
    Pasa "-Probar: $Que"
}
function Guardar-Directo([string]$Dir, [string[]]$Nombres) {
    Escribir (Join-Path $Dir 'pki\autoridad-central.crt') ((@($Nombres) | ForEach-Object { Certificado-APem (Certificado-DePem "$C\$_.crt") }) -join '')
}

try {
    Write-Host '== Autoridades y certificados de prueba'
    # El nombre del central es «localhost» en la parte sin instalación, para no tocar hosts; con instalación es un nombre propio.
    foreach ($n in @(@('l', 'localhost'), @('c', 'central.it1265.test'))) {
        $x = $n[0]; $nombre = $n[1]
        if ($x -eq 'c' -and -not $Paquete) { continue }
        Del-Central "$x-buena" "$x-central" $nombre
        Del-Central "$x-conip" "$x-conip-esa" $nombre '127.0.0.2'
        Autoridad "$x-ajena" "permitted;DNS:$nombre,excluded;DNS:.$nombre,$TODAS"
        Hoja "$x-subdominio" "$x-buena" "sub.$nombre" "DNS:sub.$nombre"
        Hoja "$x-central-ajena" "$x-ajena" $nombre "DNS:$nombre"
        Hoja "$x-otronombre" "$x-buena" $otro "DNS:$otro"
        Hoja "$x-ipv4" "$x-buena" $nombre "DNS:$nombre,IP:127.0.0.2"
        Hoja "$x-ipv6" "$x-buena" $nombre "DNS:$nombre,IP:::1"
        Hoja "$x-conip-otra" "$x-conip" $nombre "DNS:$nombre,IP:127.0.0.3"
        Hoja "$x-conip-v6" "$x-conip" $nombre "DNS:$nombre,IP:::1"
        Hoja "$x-conip-otronombre" "$x-conip" $otro "DNS:$otro"
    }
    Del-Central 'siguiente' 'central2' 'localhost'
    Del-Central 'tocaya' 'central-tocaya' 'localhost'   # el central siempre le pone el mismo nombre a su autoridad
    # Las que se rechazan se arman a mano, cada una con UNA diferencia respecto de la real; «exacta» y «exactaip» comprueban que se parte de la real.
    Autoridad 'exacta' "permitted;DNS:localhost,$SINSUB,$TODAS"; Autoridad 'exactaip' "permitted;DNS:localhost,$SINSUB,$SOLO,$SIN6"
    if ((Restriccion-De 'exacta') -cne (Restriccion-De 'l-buena') -or (Restriccion-De 'exactaip') -cne (Restriccion-De 'l-conip')) { Falla 'las autoridades armadas a mano ya no parten de lo que emite el central' }
    Autoridad 'libre' ''; Autoridad 'nocritica' "permitted;DNS:localhost,$SINSUB,$TODAS" 'CA:true,pathlen:0' ''; Autoridad 'noca' "permitted;DNS:localhost,$SINSUB,$TODAS" 'CA:false'
    Autoridad 'consub' "permitted;DNS:localhost,$TODAS"; Autoridad 'subajeno' "permitted;DNS:localhost,excluded;DNS:.$otro,$TODAS"
    Autoridad 'sinpunto' "permitted;DNS:localhost,excluded;DNS:localhost,$TODAS"; Autoridad 'demas' "permitted;DNS:localhost,$SINSUB,excluded;DNS:.$otro,$TODAS"
    Autoridad 'sinmencion' "permitted;DNS:localhost,$SINSUB"; Autoridad 'solo4' "permitted;DNS:localhost,$SINSUB,$SIN4"; Autoridad 'solo6' "permitted;DNS:localhost,$SINSUB,$SIN6"
    Autoridad 'dosnombres' "permitted;DNS:localhost,permitted;DNS:$otro,$SINSUB,$TODAS"
    Autoridad 'red' "permitted;DNS:localhost,permitted;IP:127.0.0.0/255.255.255.0,$SINSUB,$SIN6"; Autoridad 'correo' "permitted;DNS:localhost,permitted;email:it1265.test,$SINSUB,$TODAS"
    Autoridad 'ipconsub' "permitted;DNS:localhost,$SOLO,$SIN6"; Autoridad 'ipsin6' "permitted;DNS:localhost,$SINSUB,$SOLO"
    $rsa = [System.Security.Cryptography.RSA]::Create()
    $pet = New-Object System.Security.Cryptography.X509Certificates.CertificateRequest('CN=IT-1265 vencida', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256, [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $pet.CertificateExtensions.Add((New-Object System.Security.Cryptography.X509Certificates.X509BasicConstraintsExtension($true, $true, 0, $true)))
    Escribir "$C\vencida.crt" (Certificado-APem $pet.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-9), [DateTimeOffset]::UtcNow.AddDays(-2)))
    Escribir "$C\conllave.crt" ([IO.File]::ReadAllText("$C\l-buena.crt") + [IO.File]::ReadAllText("$C\l-buena.key"))
    Escribir "$C\doble.crt" ([IO.File]::ReadAllText("$C\l-buena.crt") + [IO.File]::ReadAllText("$C\siguiente.crt"))
    Escribir "$C\basura.crt" 'esto no es un certificado'

    # ================================================================ parte 1: el guion, sin instalación
    Write-Host '== hosts con finales de línea solo CR (IT-1296)'
    Probar-FinesCR (Join-Path $Guiones 'confiar-central.ps1') $T
    Write-Host '== hosts cuando la escritura falla (IT-1296)'
    Probar-EscrituraCortada (Join-Path $Guiones 'confiar-central.ps1') $T
    Write-Host '== El guion, sin instalación: se niega sin cambiar nada'
    $script:DirGuion = $Guiones; $script:DirCarpeta = Join-Path $T 'inst'; New-Item -ItemType Directory (Join-Path $script:DirCarpeta 'pki') | Out-Null
    Escribir (Join-Path $script:DirCarpeta 'pki\autoridad-local.crt') 'autoridad local de mentira'
    $h = Huella 'l-buena'; $h64 = $h -replace ':', ''; $ultimo = '0'; if ($h64.EndsWith('0')) { $ultimo = '1' }
    $base1 = @('-Archivo', "$C\l-buena.crt", '-Nombre', 'localhost')
    # IT-1335: lo que emite el central, la sucursal lo acepta: pasa la autoridad y se niega por lo siguiente (no hay instalación, o no se es administrador).
    # La huella, como se dicta.
    Negado 3 'autoridad del central, sin instalación' 'administrador|instalaci' ($base1 + @('-Huella', ('sha256: ' + ($h -replace ':', ' ').ToLowerInvariant())))
    Negado 3 'autoridad del central con --ip, sin instalación' 'administrador|instalaci' @('-Archivo', "$C\l-conip.crt", '-Huella', (Huella 'l-conip'), '-Nombre', 'localhost', '-IpCertificado', '127.0.0.2')
    Negado 2 'sin huella' 'Falta -Huella' $base1
    Negado 2 '-Si no existe' 'desconocida: -Si' ($base1 + '-Si')
    Negado 2 'solo el principio de la huella' '64' ($base1 + @('-Huella', $h64.Substring(0, 16)))
    Negado 3 'huella que solo cambia en el último dígito' 'huella no coincide' ($base1 + @('-Huella', ($h64.Substring(0, 63) + $ultimo)))
    Negado 3 'huella de otra autoridad' 'huella no coincide' ($base1 + @('-Huella', (Huella 'siguiente')))
    Negado 3 'archivo con una llave' 'llave privada' @('-Archivo', "$C\conllave.crt", '-Nombre', 'localhost', '-Huella', $h)
    Negado 3 'archivo con dos certificados' 'un solo certificado' @('-Archivo', "$C\doble.crt", '-Nombre', 'localhost', '-Huella', $h)
    Negado 3 'archivo que no es un certificado' 'un solo certificado' @('-Archivo', "$C\basura.crt", '-Nombre', 'localhost', '-Huella', $h)
    function Negar-Autoridad([string]$A, [string]$Que, [string]$Patron, [string[]]$Mas = @()) { Negado 3 $Que $Patron (@('-Archivo', "$C\$A.crt", '-Huella', (Huella $A), '-Nombre', 'localhost') + $Mas) }
    Negar-Autoridad 'noca' 'no es autoridad' 'no es una autoridad'
    Negar-Autoridad 'vencida' 'autoridad vencida, y dice la hora del equipo' 'este equipo dice que es'
    Negar-Autoridad 'libre' 'sin restricción de nombres' 'no limita los nombres'
    Negar-Autoridad 'nocritica' 'restricción que no es crítica' 'un programa'
    Negar-Autoridad 'sinmencion' 'limita los nombres y no dice nada de las IP' 'exactamente'
    Negar-Autoridad 'solo4' 'excluye las IPv4 y no las IPv6' 'exactamente'
    Negar-Autoridad 'solo6' 'excluye las IPv6 y no las IPv4' 'exactamente'
    Negar-Autoridad 'consub' 'admite también los subdominios' 'exactamente'
    Negar-Autoridad 'subajeno' 'excluye los subdominios de otro nombre' 'exactamente'
    Negar-Autoridad 'sinpunto' 'excluye el propio nombre, no sus subdominios' 'exactamente'
    Negar-Autoridad 'demas' 'trae una exclusión de más' 'exactamente'
    Negar-Autoridad 'ipconsub' 'con -IpCertificado, admite también los subdominios' 'exactamente' @('-IpCertificado', '127.0.0.2')
    Negar-Autoridad 'ipsin6' 'con -IpCertificado, no excluye las IPv6' 'exactamente' @('-IpCertificado', '127.0.0.2')
    Negar-Autoridad 'dosnombres' 'admite además otro nombre' 'exactamente'
    Negar-Autoridad 'correo' 'restringe algo que no es nombre ni IP' 'No se entiende'
    Negar-Autoridad 'l-conip' 'admite una IP que no se dio' 'exactamente'
    Negar-Autoridad 'red' 'admite una red y no una IP' 'exactamente' @('-IpCertificado', '127.0.0.2')
    Negar-Autoridad 'l-conip' 'admite otra IP que la dada' 'exactamente' @('-IpCertificado', '127.0.0.3')
    Negar-Autoridad 'l-buena' 'no admite la IP dada' 'exactamente' @('-IpCertificado', '127.0.0.2')
    Negado 3 'autoridad de otro nombre' 'exactamente' @('-Archivo', "$C\l-buena.crt", '-Huella', $h, '-Nombre', $otro)
    Negado 2 '-Probar con http' 'https://' @('-Probar', '-Url', 'http://localhost')
    Negado 2 '-Probar junto con -Archivo' 'no va con' @('-Probar', '-Url', 'https://localhost', '-Archivo', "$C\l-buena.crt")

    Write-Host '== -Probar distingue sus cuatro fallos'
    $s = Servir 'l-central'; $urlBuena = "https://localhost:$($s.Puerto)"
    Probado 3 'sin autoridad guardada, un central en red local' 'falta confiar-central' $urlBuena
    Guardar-Directo $script:DirCarpeta @('l-buena')
    Probado 0 'los cuatro pasos en PASA' '' $urlBuena
    Probado 1 'el nombre no resuelve' 'DNS o -IpCentral' 'https://nadie.it1265.test'
    Probado 2 'el puerto no responde' 'VPN' "https://localhost:$($script:Puerto0 - 1)"
    $s = Servir 'l-central-ajena'; Probado 3 'la firmó otra autoridad' 'no la guardada' "https://localhost:$($s.Puerto)"
    $s = Servir 'central-tocaya'; Probado 3 'el central se reinstaló: otra autoridad con el mismo nombre' 'no la guardada' "https://localhost:$($s.Puerto)"
    $s = Servir 'l-ipv4' '127.0.0.2'; Probado 3 'CA-16 (b): la autoridad no puede emitir para una IP' 'no puede emitir' "https://127.0.0.2:$($s.Puerto)"
    $s = Servir 'l-otronombre'; Probado 3 'certificado de otro nombre' 'no puede emitir|otro nombre' "https://localhost:$($s.Puerto)"
    $s = Servir 'l-central' '127.0.0.1' 'sucursal'; Probado 4 'contesta otro servidor' 'contesta otro servidor' "https://localhost:$($s.Puerto)"
    $s = Servir 'l-central' '127.0.0.1' 'degradado'; Probado 4 'el central no está sano' '503' "https://localhost:$($s.Puerto)"
    Guardar-Directo $script:DirCarpeta @('l-buena', 'siguiente')
    $s = Servir 'central2'; Probado 0 'rotación: el central ya usa la segunda' '' "https://localhost:$($s.Puerto)"
    Probado 0 'rotación: el central todavía usa la primera' '' $urlBuena
    Guardar-Directo $script:DirCarpeta @('l-conip')
    $s = Servir 'l-conip-esa' '127.0.0.2'; Probado 0 'con --ip, por esa IP' '' "https://127.0.0.2:$($s.Puerto)"
    $s = Servir 'l-conip-otra' '127.0.0.3'; Probado 3 'con --ip, otra IPv4' 'no puede emitir' "https://127.0.0.3:$($s.Puerto)"
    foreach ($malo in @('basura', ((Certificado-APem (Certificado-DePem "$C\l-buena.crt")) + 'sobra'))) {
        Escribir (Join-Path $script:DirCarpeta 'pki\autoridad-central.crt') $malo
        if ((Confiar @('-Probar', '-Url', $urlBuena)) -ne 1 -or $script:UltimaSalida -notmatch 'FALLA\s+3\.' -or $script:UltimaSalida -match 'PASA') { Falla '-Probar no avisó del archivo dañado' }
    }
    Pasa '-Probar: archivo guardado dañado, o con algo de sobra'
    Apagar-Servidores
    if (-not $Paquete) { Write-Host 'RESULTADO: parte 1 correcta (sin -Paquete no se prueba el servidor real)'; exit 0 }

    # ================================================================ parte 2: el servidor real, como LocalService
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path $Paquete).Path, (Join-Path $T 'v1'))
    $V1 = (Get-ChildItem (Join-Path $T 'v1') -Directory | Select-Object -First 1).FullName
    Afirmar (Test-Path (Join-Path $V1 'confiar-central.ps1')) 'el paquete trae confiar-central.ps1'
    $script:DirGuion = $V1; $script:DirCarpeta = $Carpeta; $central = 'central.it1265.test'; $guardado = Join-Path $Carpeta 'pki\autoridad-central.crt'
    $disco = Join-Path $RaizDestinos 'disco-confiar'; if (Test-Path $disco) { Remove-Item -Recurse -Force $disco }; New-Item -ItemType Directory $disco | Out-Null
    $args1 = @{
        SucursalNombre = 'Sucursal de prueba'; SucursalCodigo = 'S1'; Direccion = 'localhost'; Puerto = $Puerto; Carpeta = $Carpeta; NombreServicio = $Servicio; BaseDatos = 'prueba_confiar'
        Organizacion = 'Organizacion de prueba'; RazonSocial = 'Empresa de prueba SA'; IdentificadorFiscal = 'XAXX010101000'; Moneda = 'MXN'; AdminNombreAcceso = 'admin'
        AdminNombre = 'Administrador de prueba'; ZonaHoraria = 'America/Mexico_City'; PreciosConImpuesto = 'si'; PrimeraPcNombre = 'Caja de prueba'; PrimeraPcTipo = 'caja'
        Mysql = 'instalar'; MysqlPuerto = $MysqlPuerto
    }
    function Instalar([string]$Dir, [hashtable]$Extra = @{}) {
        $p = $args1.Clone(); foreach ($k in $Extra.Keys) { $p[$k] = $Extra[$k] }
        $script:UltimaSalida = (& (Join-Path $Dir 'instalar.ps1') @p *>&1 | ForEach-Object { "$_" } | Out-String)
    }
    function En-Marcha([string]$Que) {
        for ($i = 0; $i -lt 60; $i++) { try { if ((Obtener-Https 'localhost' $Puerto '/api/v1/core/salud' (Join-Path $Carpeta 'pki\autoridad-local.crt')) -match '"estado":"ok"') { return } } catch { }; Start-Sleep -Seconds 1 }
        Falla "${Que}: la sucursal no responde"
    }
    Write-Host '== Instalación real'
    Instalar $V1 @{ ModoInstalacion = '1'; RespaldoDestino = $disco }
    $m = [regex]::Match($script:UltimaSalida, 'RECUPERACI.N DE LOS RESPALDOS[^\r\n]*\r?\n\s+([0-9A-F-]{71})'); Afirmar $m.Success 'el instalador mostró la clave de recuperación'
    $clave = Clave-Normalizar $m.Groups[1].Value
    function Entorno { return [string[]]@((Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$Servicio" -Name Environment).Environment) }
    Afirmar ((Entorno) -ccontains "Plataforma__Sincronizacion__AutoridadDelCentral=$guardado") 'el instalador fija la ruta de la autoridad'

    # El comando real, con el entorno real del servicio, como LocalService: una tarea programada. La carpeta solo la abren administradores y LocalService.
    $ls = "$env:SystemDrive\it1265-ls"; New-Item -ItemType Directory $ls | Out-Null; Proteger-Ruta $ls @('S-1-5-19') 'M'
    Escribir "$ls\correr.ps1" ("`$ErrorActionPreference = 'Continue'`nforeach (`$l in [IO.File]::ReadAllLines('$ls\entorno.txt')) { `$i = `$l.IndexOf('='); [Environment]::SetEnvironmentVariable(`$l.Substring(0, `$i), `$l.Substring(`$i + 1), 'Process') }`n" +
        "`$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value`nSet-Location '$Carpeta\servidor'`n`$s = & '$Carpeta\servidor\Plataforma.Anfitrion.Sucursal.exe' enlazar-central --url ([IO.File]::ReadAllText('$ls\url.txt')) --codigo AAAA-BBBB 2>&1 | ForEach-Object { `"`$_`" } | Out-String`n" +
        "[IO.File]::WriteAllText('$ls\salida.tmp', `"`$sid|`$LASTEXITCODE|`$s`"); Move-Item '$ls\salida.tmp' '$ls\salida.txt'`n")
    function Enlazar([string]$Url) {
        [IO.File]::WriteAllLines("$ls\entorno.txt", (Entorno)); Escribir "$ls\url.txt" $Url; Remove-Item "$ls\salida.txt" -Force -ErrorAction SilentlyContinue
        $accion = New-ScheduledTaskAction -Execute (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$ls\correr.ps1`""
        $cuenta = New-ScheduledTaskPrincipal -UserId 'NT AUTHORITY\LOCAL SERVICE' -LogonType ServiceAccount
        Register-ScheduledTask -TaskName 'IT-1265-enlazar' -Action $accion -Principal $cuenta -Force | Out-Null
        try {
            Start-ScheduledTask -TaskName 'IT-1265-enlazar'
            for ($i = 0; $i -lt 240 -and -not (Test-Path "$ls\salida.txt"); $i++) { Start-Sleep -Milliseconds 500 }
            if (-not (Test-Path "$ls\salida.txt")) { Falla "la tarea de LocalService no terminó (resultado $((Get-ScheduledTaskInfo -TaskName 'IT-1265-enlazar').LastTaskResult))" }
        } finally { Unregister-ScheduledTask -TaskName 'IT-1265-enlazar' -Confirm:$false; Remove-Item "$ls\entorno.txt" -Force }
        $script:UltimaSalida = [IO.File]::ReadAllText("$ls\salida.txt"); $c = $script:UltimaSalida.Split('|')
        if ($c[0] -ne 'S-1-5-19') { Falla "el comando corrió como $($c[0]), no como LocalService" }
        if ($c[1] -eq '0') { Falla 'enlazar-central no podía terminar bien con un servidor de prueba' }
    }
    function Nuevas([string]$Registro, [string]$Url) { $antes = (Leer-Registro $Registro).Length; Enlazar $Url; Start-Sleep -Milliseconds 300; return (Leer-Registro $Registro).Substring($antes) }
    function Llega([string]$Que, $S, [string]$Anfitrion) { Afirmar ((Nuevas $S.Registro "https://${Anfitrion}:$($S.Puerto)") -match 'PETICION POST /api/v1/syn/enlace/alta') "${Que}: llega al servidor" }
    function Rechaza([string]$Que, $S, [string]$Anfitrion) {  # llegó la conexión y el cliente la cortó antes de pedir nada: es el certificado, no la red
        $n = Nuevas $S.Registro "https://${Anfitrion}:$($S.Puerto)"
        if ($n -notmatch 'CONEXION') { Falla "${Que}: ni siquiera se conectó; no prueba nada" }
        Afirmar ($n -notmatch 'PETICION') "${Que}: rechaza el certificado"
    }
    function Agregar-Hosts([string]$L) { [IO.File]::AppendAllText($hosts, "`r`n$L`r`n"); Clear-DnsClientCache }

    Write-Host '== CA-16 (Windows, LocalService, TLS real)'
    $ajenaInstalada = Import-Certificate -FilePath "$C\c-ajena.crt" -CertStoreLocation Cert:\LocalMachine\Root
    $almacen = Foto-Almacen; Agregar-Hosts "127.0.0.1 $central"
    $sAjena = Servir 'c-central-ajena'; Llega 'control: sin archivo vale el almacén de Windows' $sAjena $central
    $sBuena = Servir 'c-central'; Rechaza 'CA-16 (a), antes de confiar-central' $sBuena $central
    [IO.File]::WriteAllBytes($hosts, $hostsOriginal); Clear-DnsClientCache
    $h = Huella 'c-buena'; $buena = @('-Archivo', "$C\c-buena.crt", '-Huella', $h, '-Nombre', $central); $pid1 = (Get-CimInstance Win32_Service -Filter "Name='$Servicio'").ProcessId
    $rc = Confiar ($buena + @('-IpCentral', '127.0.0.1', '-Puerto', $sBuena.Puerto)); if ($rc -ne 0) { Falla "confiar-central salió con $rc" }
    Afirmar ((Get-CimInstance Win32_Service -Filter "Name='$Servicio'").ProcessId -ne $pid1) 'reinició el servicio'
    Afirmar ((Lineas-Hosts) -eq 1) 'escribió una línea en hosts'
    En-Marcha 'tras confiar-central'
    Llega 'CA-16 (a), después de confiar-central' $sBuena $central
    $rc = Confiar ($buena + @('-IpCentral', '127.0.0.1', '-Puerto', $sBuena.Puerto))
    Afirmar ($rc -eq 0 -and (Lineas-Hosts) -eq 1 -and [regex]::Matches([IO.File]::ReadAllText($guardado), 'BEGIN CERT').Count -eq 1) 'repetir no duplica ni la autoridad ni la línea de hosts'
    Agregar-Hosts "127.0.0.1 $otro sub.$central"
    Rechaza 'CA-16 (b), otro nombre' (Servir 'c-otronombre') $otro
    Rechaza 'IT-1335, un subdominio del central' (Servir 'c-subdominio') "sub.$central"
    Rechaza 'CA-16 (b), sin --ip, una IPv4' (Servir 'c-ipv4' '127.0.0.2') '127.0.0.2'
    Rechaza 'CA-16 (b), sin --ip, una IPv6' (Servir 'c-ipv6' '::1') '[::1]'
    Rechaza 'CA-16 (c), otra autoridad que sí está en el almacén de Windows' $sAjena $central
    Afirmar ((Foto-Almacen) -ceq $almacen) 'CA-16 (d): el almacén de Windows queda igual'

    Write-Host '== CA-21: cambia la IP del central'
    $s2 = Servir 'c-central' '127.0.0.2'; $suma = (Get-FileHash $guardado).Hash
    if ((Nuevas $s2.Registro "https://${central}:$($s2.Puerto)") -match 'CONEXION') { Falla 'CA-21: con la IP vieja no debía llegar' }
    $rc = Confiar ($buena + @('-IpCentral', '127.0.0.2', '-Puerto', $s2.Puerto))
    Afirmar ($rc -eq 0 -and (Lineas-Hosts) -eq 1 -and (Get-FileHash $guardado).Hash -eq $suma) 'CA-21: corrige hosts sin tocar la autoridad'
    Llega 'CA-21, con hosts corregido' $s2 $central

    Write-Host '== Archivo de la autoridad dañado'
    $bien = [IO.File]::ReadAllBytes($guardado); [IO.File]::WriteAllText($guardado, 'mal')
    if ((Nuevas $s2.Registro "https://${central}:$($s2.Puerto)") -match 'CONEXION') { Falla 'con el archivo dañado llamó al central' }
    if ((Nuevas $sAjena.Registro "https://127.0.0.1:$($sAjena.Puerto)") -match 'CONEXION') { Falla 'con el archivo dañado usó el almacén de Windows' }
    Restart-Service -Name $Servicio -Force; En-Marcha 'con el archivo dañado'
    Pasa 'archivo dañado: no llama al central, no usa el almacén de Windows y la sucursal sigue en marcha'
    [IO.File]::WriteAllBytes($guardado, $bien)

    Write-Host '== La autoridad se conserva al actualizar y al respaldar y restaurar'
    $v2 = Join-Path $T 'v2'; Copy-Item -Recurse $V1 $v2; $version2 = (Get-Content (Join-Path $V1 'VERSION') -Raw).Trim() + '-b'
    [IO.File]::WriteAllText((Join-Path $v2 'VERSION'), "$version2`n"); [IO.File]::WriteAllText((Join-Path $v2 'HUELLA'), (Huella-Carpeta $v2) + "`n")
    Instalar $v2
    Afirmar ((Get-Content (Join-Path $Carpeta 'VERSION') -Raw).Trim() -eq $version2 -and (Get-FileHash $guardado).Hash -eq $suma) 'la actualización conserva la autoridad'
    Llega 'tras actualizar' $s2 $central
    $r = Invoke-Nativo 'powershell.exe' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $Carpeta 'respaldo.ps1')); $script:UltimaSalida = $r.Salida; Afirmar ($r.Codigo -eq 0) 'el respaldo terminó bien'
    $respaldo = (Get-ChildItem -LiteralPath $disco -File -Filter "plataforma-$Servicio-*.respaldo" | Sort-Object Name | Select-Object -Last 1).FullName
    Set-Location $T
    & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo | Out-Null
    Afirmar (-not (Test-Path $Carpeta)) 'equipo limpio antes de restaurar'
    Afirmar ((Lineas-Hosts) -eq 0) 'desinstalar quita la línea de hosts'
    $env:PLATAFORMA_CLAVE_RECUPERACION = $clave
    try { $script:UltimaSalida = (& (Join-Path $v2 'restaurar.ps1') -Respaldo $respaldo -Carpeta $Carpeta -RespaldoDestino $disco -Puerto $Puerto -Mysql instalar -MysqlPuerto $MysqlPuerto *>&1 | ForEach-Object { "$_" } | Out-String) }
    finally { Remove-Item Env:\PLATAFORMA_CLAVE_RECUPERACION -ErrorAction SilentlyContinue }
    Afirmar ((Get-FileHash $guardado).Hash -eq $suma) 'la restauración conserva la autoridad'
    # IT-1296: desinstalar quitó la línea de hosts y restaurar no la repone: se repite confiar-central.
    $rc = Confiar ($buena + @('-IpCentral', '127.0.0.2', '-Puerto', $s2.Puerto))
    Afirmar ($rc -eq 0 -and (Lineas-Hosts) -eq 1) 'tras restaurar, confiar-central escribe otra vez hosts'
    Llega 'tras respaldar y restaurar' $s2 $central

    Write-Host '== CA-16 (b), central instalado con --ip; y -Quitar'
    $rc = Confiar @('-Quitar', $h); Afirmar ($rc -eq 0 -and -not (Test-Path $guardado) -and (Lineas-Hosts) -eq 0) '-Quitar la última retira el archivo y la línea de hosts'
    $sIp = Servir 'c-conip-esa' '127.0.0.2'
    $rc = Confiar @('-Archivo', "$C\c-conip.crt", '-Huella', (Huella 'c-conip'), '-Nombre', $central, '-IpCertificado', '127.0.0.2', '-IpCentral', '127.0.0.2', '-Puerto', $sIp.Puerto)
    if ($rc -ne 0) { Falla "confiar-central -IpCertificado salió con $rc" }
    Llega 'con --ip, por el nombre' $sIp $central; Llega 'con --ip, por esa IP' $sIp '127.0.0.2'
    Rechaza 'con --ip, otra IPv4' (Servir 'c-conip-otra' '127.0.0.3') '127.0.0.3'
    Rechaza 'con --ip, una IPv6' (Servir 'c-conip-v6' '::1') '[::1]'
    Rechaza 'con --ip, otro nombre' (Servir 'c-conip-otronombre') $otro
    Agregar-Hosts "127.0.0.9 $central"   # una línea ajena: la propia no cuenta
    Negado 3 'el nombre ya resuelve a otra IP' 'ya resuelve a otra IP' @('-Archivo', "$C\c-buena.crt", '-Huella', $h, '-Nombre', $central, '-IpCentral', '192.0.2.7')
    Afirmar ((Foto-Almacen) -ceq $almacen) 'CA-16 (d): el almacén de Windows queda igual'
    Write-Host 'RESULTADO: todo pasa'
} catch {
    # Se muestra antes de limpiar: los mensajes de la limpieza saldrían primero y taparían este.
    Write-Host "PRIMER ERROR: $_`n$($_.ScriptStackTrace)"
    throw
} finally {
    $ErrorActionPreference = 'Continue'
    Apagar-Servidores
    Set-Location $env:SystemDrive\
    if ($Paquete) {
        Remove-Item -Recurse -Force "$env:SystemDrive\it1265-ls" -ErrorAction SilentlyContinue
        if ($ajenaInstalada) { Remove-Item "Cert:\LocalMachine\Root\$($ajenaInstalada.Thumbprint)" }
        [IO.File]::WriteAllBytes($hosts, $hostsOriginal)
        if ($V1) { try { & (Join-Path $V1 'desinstalar.ps1') -Carpeta $Carpeta -NombreServicio $Servicio -BorrarTodo -ConfirmoBorrarTodo *> $null } catch { Write-Host "Limpieza: $_" } }
        if ($disco) { Remove-Item -Recurse -Force $disco -ErrorAction SilentlyContinue }
    }
    Remove-Item -Recurse -Force $T -ErrorAction SilentlyContinue
}
exit 0   # los casos negados dejan un código distinto de 0 en $LASTEXITCODE y el paso de la CI lo tomaría
