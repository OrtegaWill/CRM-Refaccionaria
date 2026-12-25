# Funciones de autorizar-equipo.ps1 (IT-849; DEC-314, ADR-018; enmienda de SPEC-SYN-001 §6.1). Se carga con ". lib\equipo.ps1" después de lib\comun.ps1; no se ejecuta solo.
# Compatible con Windows PowerShell 5.1 y PowerShell 7. Cada función de la sección «Puntos de sustitución» es un doble posible en la prueba.
# Nunca guarda ni escribe en disco una llave o un certificado: la llave nace en esta PC y no es exportable.

$script:OrgEquipos = 'Plataforma-Equipos'
$script:PrefijoNombreAmistoso = 'plataforma-equipo '
$script:RaizPoliticaPorOmision = 'HKLM:\SOFTWARE\Policies'

# Códigos de salida de autorizar-equipo.ps1, uno por causa.
$script:SalidaOk = 0
$script:SalidaParametros = 1
$script:SalidaCuenta = 2
$script:SalidaPermisoCancelado = 3
$script:SalidaSinConfianza = 4
$script:SalidaRechazoServidor = 5
$script:SalidaFalloAlCrear = 6
$script:SalidaPrepararFallo = 7

function Enmascarar-Codigo([string]$Codigo) {
    if (-not $Codigo -or $Codigo.Length -lt 3) { return '********' }
    return ('*' * ($Codigo.Length - 2)) + $Codigo.Substring($Codigo.Length - 2)
}

function Normalizar-Direccion([string]$Direccion) { return $Direccion.Trim().TrimEnd('/') }

# FriendlyName con el que se reconocen las identidades creadas para una dirección (así «autorizar de nuevo» solo toca las de esa dirección).
function Nombre-Amistoso([string]$Direccion) { return $script:PrefijoNombreAmistoso + (Normalizar-Direccion $Direccion) }

function Certificados-DelEquipo([string]$Direccion) {
    $nombre = Nombre-Amistoso $Direccion
    return @(Get-ChildItem Cert:\CurrentUser\My | Where-Object {
            $_.FriendlyName -eq $nombre -and $_.Subject -match "O=$($script:OrgEquipos)(,|$)"
        })
}

function Entrada-DePolitica([string]$Direccion) {
    return '{"pattern":"' + (Normalizar-Direccion $Direccion) + '","filter":{"ISSUER":{"O":"' + $script:OrgEquipos + '"}}}'
}

# Escribe AutoSelectCertificateForUrls de Edge y de Chrome sin borrar ni reescribir lo que ya hay: agrega en el siguiente índice libre y,
# si ya existe una entrada igual, no hace nada. Devuelve cuántas entradas agregó.
function Escribir-Politica([string]$Raiz, [string]$Direccion) {
    $json = Entrada-DePolitica $Direccion
    $agregadas = 0
    foreach ($ruta in @("$Raiz\Microsoft\Edge\AutoSelectCertificateForUrls", "$Raiz\Google\Chrome\AutoSelectCertificateForUrls")) {
        if (-not (Test-Path -LiteralPath $ruta)) { New-Item -Path $ruta -Force | Out-Null }
        $clave = Get-Item -LiteralPath $ruta
        $existentes = @{}
        foreach ($n in $clave.GetValueNames()) { $existentes[$n] = [string]$clave.GetValue($n) }
        if ($existentes.Values -contains $json) { continue }
        $i = 1
        while ($existentes.ContainsKey("$i")) { $i++ }
        New-ItemProperty -LiteralPath $ruta -Name "$i" -Value $json -PropertyType String | Out-Null
        $agregadas++
    }
    return $agregadas
}

#region Puntos de sustitución (la prueba los reemplaza por dobles)

function Obtener-SidDelDuenoDelEscritorio {
    $sesion = (Get-Process -Id $PID).SessionId
    $explorer = Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$sesion" | Select-Object -First 1
    if (-not $explorer) { return $null }
    return (Invoke-CimMethod -InputObject $explorer -MethodName GetOwnerSid).Sid
}

function Obtener-SidActual { return [Security.Principal.WindowsIdentity]::GetCurrent().User.Value }

function Proceso-Elevado {
    $p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Relanza este mismo guion con -Preparar y permiso de administrador (Windows muestra su ventana). Devuelve el código de salida del
# guion elevado, o $null si se canceló el permiso.
function Elevar-Preparar([string]$Guion, [string[]]$Argumentos) {
    $lista = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$Guion`"") + $Argumentos + @('-Preparar')
    try {
        $p = Start-Process -FilePath (Get-Process -Id $PID).Path -Verb RunAs -Wait -PassThru -ArgumentList $lista
    } catch { return $null }
    return $p.ExitCode
}

# Instala la confianza llamando a confiar-pc.ps1 del mismo paquete, sin copiarlo.
function Instalar-Confianza([string]$Carpeta, [string]$Autoridad, [string]$Huella) {
    if (-not $Huella) { throw 'Con -Autoridad hay que dar también -Huella: sin ella no se puede verificar la autoridad.' }
    $args2 = @('-Archivo', $Autoridad, '-Huella', $Huella)
    & (Join-Path $Carpeta 'confiar-pc.ps1') @args2
}

# ¿Esta PC confía ya en el servidor? Un GET sin errores de TLS.
function Servidor-Confiable([string]$Direccion) {
    try {
        $r = [System.Net.HttpWebRequest]::Create((Normalizar-Direccion $Direccion) + '/')
        $r.Method = 'GET'; $r.Timeout = 15000
        $resp = $r.GetResponse(); $resp.Close()
        return $true
    } catch [System.Net.WebException] {
        # Una respuesta HTTP (aunque sea 4xx) prueba que el TLS se estableció; sin respuesta es un fallo de confianza o de red.
        return ($null -ne $_.Exception.Response)
    } catch { return $false }
}

# Crea la identidad en Cert:\CurrentUser\My: ECDSA P-256 no exportable, primero en el TPM y, si falla, en software.
# New-SelfSignedCertificate es de Windows PowerShell 5.1: en PowerShell 7 se corre en un 5.1 hijo (no se pasa ningún dato secreto).
# Devuelve @{ Certificado; Proteccion = 'tpm'|'software' }; lanza si no pudo.
function Crear-IdentidadEquipo([string]$Nombre, [string]$Direccion) {
    $sujeto = 'CN=' + ($Nombre -replace '[,=+"\\<>#;]', '-') + ', O=' + $script:OrgEquipos
    $amistoso = Nombre-Amistoso $Direccion
    $texto = @'
param([string]$Sujeto, [string]$Amistoso)
$ErrorActionPreference = 'Stop'
function Nuevo([string]$Proveedor) {
    New-SelfSignedCertificate -Type Custom -Subject $Sujeto -FriendlyName $Amistoso -CertStoreLocation 'Cert:\CurrentUser\My' `
        -Provider $Proveedor -KeyAlgorithm ECDSA_nistP256 -CurveExport CurveName -KeyUsage DigitalSignature -KeyExportPolicy NonExportable `
        -NotAfter ([datetime]'9999-12-30') -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.2')
}
$cert = $null; $uso = ''
try { $cert = Nuevo 'Microsoft Platform Crypto Provider'; $uso = 'tpm' } catch { }
if (-not $cert) { $cert = Nuevo 'Microsoft Software Key Storage Provider'; $uso = 'software' }
Write-Output ("RESULTADO|{0}|{1}" -f $uso, $cert.Thumbprint)
'@
    if ($PSVersionTable.PSEdition -eq 'Core') {
        $codificado = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes("& { $texto } -Sujeto '$($sujeto -replace "'", "''")' -Amistoso '$($amistoso -replace "'", "''")'"))
        $salida = & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -EncodedCommand $codificado 2>&1
    } else {
        $salida = & ([scriptblock]::Create($texto)) -Sujeto $sujeto -Amistoso $amistoso
    }
    $linea = @($salida | ForEach-Object { "$_" } | Where-Object { $_ -like 'RESULTADO|*' }) | Select-Object -First 1
    if (-not $linea) { throw 'No se pudo crear la identidad de este equipo.' }
    $partes = $linea -split '\|'
    $cert = Get-Item -LiteralPath ("Cert:\CurrentUser\My\" + $partes[2])
    return @{ Certificado = $cert; Proteccion = $partes[1] }
}

# POST /api/v1/syn/activacion/equipo presentando el certificado en la conexión TLS. Devuelve @{ Estado = <código HTTP, 0 si no hubo respuesta>; Cuerpo }.
# El cuerpo lo arma quien llama; aquí solo viaja. HttpWebRequest sirve igual en Windows PowerShell 5.1 y en PowerShell 7.
function Activar-Equipo([string]$Direccion, $Certificado, [string]$CuerpoJson) {
    try {
        $r = [System.Net.HttpWebRequest]::Create((Normalizar-Direccion $Direccion) + '/api/v1/syn/activacion/equipo')
        $r.Method = 'POST'; $r.ContentType = 'application/json'; $r.Timeout = 30000
        $r.Headers.Add('Idempotency-Key', [Guid]::NewGuid().ToString('N'))
        [void]$r.ClientCertificates.Add($Certificado)
        $bytes = [Text.Encoding]::UTF8.GetBytes($CuerpoJson)
        $r.ContentLength = $bytes.Length
        $flujo = $r.GetRequestStream(); try { $flujo.Write($bytes, 0, $bytes.Length) } finally { $flujo.Dispose() }
        $resp = $r.GetResponse()
    } catch [System.Net.WebException] {
        $resp = $_.Exception.Response
        if (-not $resp) { return @{ Estado = 0; Cuerpo = '' } }
    } catch { return @{ Estado = 0; Cuerpo = '' } }
    try {
        $lector = New-Object IO.StreamReader($resp.GetResponseStream())
        try { $cuerpo = $lector.ReadToEnd() } finally { $lector.Dispose() }
        return @{ Estado = [int]$resp.StatusCode; Cuerpo = $cuerpo }
    } finally { $resp.Close() }
}

function Borrar-Certificado($Certificado) {
    Remove-Item -LiteralPath ("Cert:\CurrentUser\My\" + $Certificado.Thumbprint) -DeleteKey -ErrorAction SilentlyContinue
}

function Pedir-CierreDeNavegadores {
    $abiertos = @(Get-Process -Name msedge, chrome -ErrorAction SilentlyContinue)
    if ($abiertos.Count -gt 0) { Write-Host 'Cierre todas las ventanas de Edge y de Chrome (no se cierran solas) y abra la dirección de nuevo.' -ForegroundColor Yellow }
}

function Abrir-Direccion([string]$Direccion) { Start-Process (Normalizar-Direccion $Direccion) }

#endregion

# Modo -Preparar (con administrador): instala la confianza si se dio la autoridad y escribe la política. No crea certificados ni llaves.
function Invoke-Preparar([string]$Carpeta, [string]$Direccion, [string]$Autoridad, [string]$Huella, [string]$RaizPolitica) {
    if ($Autoridad) { Instalar-Confianza $Carpeta $Autoridad $Huella }
    $n = Escribir-Politica $RaizPolitica $Direccion
    Write-Host "Política de selección de certificado: $n entrada(s) agregada(s)."
    return $script:SalidaOk
}

# Flujo completo (enmienda §6.1). Devuelve el código de salida; no llama a «exit».
function Invoke-AutorizarEquipo([string]$Guion, [string]$Direccion, [string]$Codigo, [string]$Autoridad, [string]$Huella, [string]$Nombre, [string]$RaizPolitica) {
    $Direccion = Normalizar-Direccion $Direccion
    if ($Direccion -notmatch '^https://[^/\s]+$') {
        Write-Host 'La dirección debe ser https://<servidor>:<puerto>.' -ForegroundColor Red
        return $script:SalidaParametros
    }
    if ($Codigo -notmatch '^\d{8}$') {
        Write-Host 'El código son 8 dígitos.' -ForegroundColor Red
        return $script:SalidaParametros
    }
    Write-Host "Código recibido: $(Enmascarar-Codigo $Codigo)"

    # 1. Cuenta: la de siempre, sin «Ejecutar como administrador». Antes de usar el código.
    $dueno = Obtener-SidDelDuenoDelEscritorio
    if (-not $dueno -or $dueno -ne (Obtener-SidActual) -or (Proceso-Elevado)) {
        Write-Host 'Use la cuenta de Windows de siempre de esta PC (sin "Ejecutar como administrador").' -ForegroundColor Red
        return $script:SalidaCuenta
    }

    # 2. Preparar, con un solo permiso de administrador. El guion elevado arranca en System32: la autoridad viaja con ruta absoluta y entre comillas.
    if ($Autoridad) {
        if (-not $Huella) {
            Write-Host 'Con -Autoridad hay que dar también -Huella (la muestra el instalador del servidor).' -ForegroundColor Red
            return $script:SalidaParametros
        }
        $Autoridad = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Autoridad)
        if (-not (Test-Path -LiteralPath $Autoridad -PathType Leaf)) {
            Write-Host "No existe el archivo de la autoridad: $Autoridad" -ForegroundColor Red
            return $script:SalidaParametros
        }
    }
    $argumentos = @('-Direccion', $Direccion)
    if ($RaizPolitica -ne $script:RaizPoliticaPorOmision) { $argumentos += @('-RaizPolitica', $RaizPolitica) }
    if ($Autoridad) { $argumentos += @('-Autoridad', "`"$Autoridad`"") }
    if ($Huella) { $argumentos += @('-Huella', $Huella) }
    $codigoPreparar = Elevar-Preparar $Guion $argumentos
    if ($null -eq $codigoPreparar) {
        Write-Host 'Se canceló el permiso de administrador. No se cambió nada y el código sigue vigente.' -ForegroundColor Yellow
        return $script:SalidaPermisoCancelado
    }
    if ($codigoPreparar -ne 0) {
        Write-Host "La preparación terminó con error ($codigoPreparar). El código no se usó." -ForegroundColor Red
        return $script:SalidaPrepararFallo
    }

    # 4. ¿Confía esta PC en el servidor?
    if (-not (Servidor-Confiable $Direccion)) {
        Write-Host 'Esta PC no confía en el servidor. Instale la confianza (confiar-pc) o dé la autoridad con -Autoridad y -Huella. El código no se usó.' -ForegroundColor Red
        return $script:SalidaSinConfianza
    }

    # 5. Identidad nueva.
    if (-not $Nombre) { $Nombre = $env:COMPUTERNAME }
    $antes = @(Certificados-DelEquipo $Direccion | ForEach-Object { $_.Thumbprint })
    try { $identidad = Crear-IdentidadEquipo $Nombre $Direccion }
    catch {
        Write-Host "No se pudo crear la identidad de esta PC: $($_.Exception.Message)" -ForegroundColor Red
        return $script:SalidaFalloAlCrear
    }
    $nuevo = $identidad.Certificado

    # 6. Activar. La huella no viaja: el servidor la toma del certificado de la conexión.
    $cuerpo = @{ codigo = $Codigo; descripcion = @{ nombre = $Nombre; sistema = 'windows' }; proteccion = $identidad.Proteccion } | ConvertTo-Json -Compress -Depth 4
    $respuesta = Activar-Equipo $Direccion $nuevo $cuerpo
    if ($respuesta.Estado -ne 201) {
        Borrar-Certificado $nuevo
        Write-Host "El servidor no aceptó el código (respuesta $($respuesta.Estado)). Pida otro código al administrador." -ForegroundColor Red
        return $script:SalidaRechazoServidor
    }

    # 7. Autorizar de nuevo: fuera las identidades anteriores de esta dirección en esta cuenta, nunca la recién creada.
    foreach ($c in (Certificados-DelEquipo $Direccion)) {
        if ($c.Thumbprint -ne $nuevo.Thumbprint -and $antes -contains $c.Thumbprint) { Borrar-Certificado $c }
    }
    Write-Host "Equipo autorizado (protección: $($identidad.Proteccion))." -ForegroundColor Green

    # 8. Navegadores.
    Pedir-CierreDeNavegadores
    Abrir-Direccion $Direccion
    return $script:SalidaOk
}
