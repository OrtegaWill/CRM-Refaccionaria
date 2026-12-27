<#
IT-849 (DEC-314, ADR-018; SPEC-SYN-001 §6.1): autorizar-equipo.ps1 y lib\equipo.ps1. Corre en Windows PowerShell 5.1 y en PowerShell 7, sin servidor ni red:
la red, el dueño del escritorio, la elevación y la confianza son dobles; la política se escribe en HKCU:\Software\PlataformaPruebas\Politicas (no en HKLM).
Los certificados SÍ se crean de verdad en Cert:\CurrentUser\My del ejecutor, con una dirección de prueba única, y se borran al terminar.
Ninguna llave ni certificado queda en el repositorio. Uso: .\probar-autorizar-equipo-windows.ps1
#>
$ErrorActionPreference = 'Stop'
$carpetaWindows = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows'
. (Join-Path $carpetaWindows 'lib\comun.ps1')
. (Join-Path $carpetaWindows 'lib\equipo.ps1')

$sufijo = [Guid]::NewGuid().ToString('N').Substring(0, 10)
$direccion = "https://prueba-$sufijo.local:8443"
$otraDireccion = "https://otra-$sufijo.local:8443"
$raiz = 'HKCU:\Software\PlataformaPruebas\Politicas'
$guion = Join-Path $carpetaWindows 'autorizar-equipo.ps1'

function Afirmar($Condicion, [string]$Texto) { if (-not $Condicion) { throw "FALLA  $Texto" } }
function Huellas-Almacen([string]$Ubicacion) { return @(Get-ChildItem "Cert:\$Ubicacion\My" | ForEach-Object { $_.Thumbprint } | Sort-Object) }
function Mismos([string[]]$A, [string[]]$B) { return (@($A) -join ',') -eq (@($B) -join ',') }
function Ultimo($Salida) { return [int]@($Salida)[-1] }

$confianzaReal = ${function:Instalar-Confianza}
# Dobles: lo que no es la prueba misma. Cada uno anota sus llamadas.
$script:Dueno = 'S-1-5-21-1-1-1-1001'
$script:Actual = 'S-1-5-21-1-1-1-1001'
$script:Elevado = $false
$script:Permiso = 'aprobado'
$script:Confiable = $true
$script:EstadoServidor = 201
$script:Llamadas = New-Object System.Collections.ArrayList
$script:Cuerpos = New-Object System.Collections.ArrayList
function Obtener-SidDelDuenoDelEscritorio { return $script:Dueno }
function Obtener-SidActual { return $script:Actual }
function Proceso-Elevado { return $script:Elevado }
function Instalar-Confianza([string]$Carpeta, [string]$Autoridad, [string]$Huella) { }
function Elevar-Preparar([string]$Guion, [string[]]$Argumentos) {
    $script:ArgsElevar = @($Argumentos)
    if ($script:Permiso -eq 'cancelado') { return $null }
    return (Ultimo (Invoke-Preparar $carpetaWindows $direccion '' '' $raiz))
}
function Servidor-Confiable([string]$Direccion) { return $script:Confiable }
function Activar-Equipo([string]$Direccion, $Certificado, [string]$CuerpoJson) {
    [void]$script:Llamadas.Add($Direccion); [void]$script:Cuerpos.Add($CuerpoJson)
    return @{ Estado = $script:EstadoServidor; Cuerpo = '' }
}
function Pedir-CierreDeNavegadores { }
function Abrir-Direccion([string]$Direccion) { }
function Reiniciar-Dobles {
    $script:Dueno = $script:Actual; $script:Elevado = $false; $script:Permiso = 'aprobado'; $script:Confiable = $true; $script:EstadoServidor = 201
    $script:Llamadas.Clear(); $script:Cuerpos.Clear()
}
function Autorizar([string]$Dir = $direccion) { return (Ultimo (Invoke-AutorizarEquipo $guion $Dir '12345678' '' '' 'PC-PRUEBA' $raiz)) }

function Limpiar {
    foreach ($c in @(Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.FriendlyName -like "$($script:PrefijoNombreAmistoso)https://*-$sufijo.local:8443" })) {
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($c.Thumbprint)" -DeleteKey -ErrorAction SilentlyContinue
    }
    if (Test-Path 'HKCU:\Software\PlataformaPruebas\Politicas') { Remove-Item -Recurse -Force 'HKCU:\Software\PlataformaPruebas\Politicas' -ErrorAction SilentlyContinue }
}

try {
    Limpiar
    # 4. Preparar no crea certificados ni llaves (ni en la cuenta ni en el equipo).
    $usuarioAntes = Huellas-Almacen 'CurrentUser'; $equipoAntes = Huellas-Almacen 'LocalMachine'
    Reiniciar-Dobles
    Afirmar ((Ultimo (Invoke-Preparar $carpetaWindows $otraDireccion '' '' $raiz)) -eq 0) '4: preparar debía terminar bien'
    Afirmar (Mismos (Huellas-Almacen 'CurrentUser') $usuarioAntes) '4: preparar creó un certificado en CurrentUser\My'
    Afirmar (Mismos (Huellas-Almacen 'LocalMachine') $equipoAntes) '4: preparar creó un certificado en LocalMachine\My'
    Write-Host 'PASA   4. preparar no crea certificados'

    # 1. CA-314-07: otra cuenta, o proceso elevado: se detiene antes de usar el código. 0 llamadas y ningún certificado.
    $antes = Huellas-Almacen 'CurrentUser'
    Reiniciar-Dobles; $script:Dueno = 'S-1-5-21-9-9-9-2002'
    Afirmar ((Autorizar) -eq $script:SalidaCuenta) '1: con otra cuenta debía salir con el código de cuenta'
    Afirmar ($script:Llamadas.Count -eq 0) '1: con otra cuenta se llamó a la activación'
    Afirmar (Mismos (Huellas-Almacen 'CurrentUser') $antes) '1: con otra cuenta se creó un certificado'
    Reiniciar-Dobles; $script:Elevado = $true
    Afirmar ((Autorizar) -eq $script:SalidaCuenta) '1: elevado debía salir con el código de cuenta'
    Afirmar ($script:Llamadas.Count -eq 0) '1: elevado se llamó a la activación'
    Afirmar (Mismos (Huellas-Almacen 'CurrentUser') $antes) '1: elevado se creó un certificado'
    Write-Host 'PASA   1. otra cuenta o proceso elevado: se detiene, 0 llamadas y sin certificado'

    # 2. Código rechazado: el certificado creado desaparece.
    Reiniciar-Dobles; $script:EstadoServidor = 422
    Afirmar ((Autorizar) -eq $script:SalidaRechazoServidor) '2: con 422 debía salir con el código de rechazo'
    Afirmar ($script:Llamadas.Count -eq 1) '2: debía llamar una vez a la activación'
    Afirmar (Mismos (Huellas-Almacen 'CurrentUser') $antes) '2: el certificado creado debía borrarse al rechazar el servidor'
    Write-Host 'PASA   2. código rechazado (422): el certificado creado ya no está y sale con código distinto de 0'

    # 3. Política conservada: las entradas 1 y 2 de otros sitios quedan y se agrega la 3 una sola vez.
    foreach ($ruta in @("$raiz\Microsoft\Edge\AutoSelectCertificateForUrls", "$raiz\Google\Chrome\AutoSelectCertificateForUrls")) {
        New-Item -Path $ruta -Force | Out-Null
        New-ItemProperty -LiteralPath $ruta -Name '1' -Value '{"pattern":"https://otro-sitio-1.local","filter":{"ISSUER":{"O":"Otra"}}}' -PropertyType String | Out-Null
        New-ItemProperty -LiteralPath $ruta -Name '2' -Value '{"pattern":"https://otro-sitio-2.local","filter":{"ISSUER":{"O":"Otra"}}}' -PropertyType String | Out-Null
    }
    $a = Escribir-Politica $raiz $direccion
    $b = Escribir-Politica $raiz $direccion
    Afirmar ($a -eq 2 -and $b -eq 0) "3: debía agregar 2 entradas la primera vez y ninguna la segunda (agregó $a y $b)"
    foreach ($ruta in @("$raiz\Microsoft\Edge\AutoSelectCertificateForUrls", "$raiz\Google\Chrome\AutoSelectCertificateForUrls")) {
        $clave = Get-Item -LiteralPath $ruta
        Afirmar ($clave.GetValue('1') -like '*otro-sitio-1.local*' -and $clave.GetValue('2') -like '*otro-sitio-2.local*') "3: se perdió una entrada existente en $ruta"
        Afirmar ($clave.GetValue('3') -eq (Entrada-DePolitica $direccion)) "3: la entrada 3 no es la esperada en $ruta"
        Afirmar (@($clave.GetValueNames()).Count -eq 3) "3: debía haber exactamente 3 entradas en $ruta"
        Afirmar ($clave.GetValue('3') -like '*"ISSUER"*Plataforma-Equipos*') '3: el filtro debía ser ISSUER con O=Plataforma-Equipos'
    }
    Write-Host 'PASA   3. la política conserva las entradas existentes, agrega la 3 y no se repite'

    # 5. Certificado creado.
    Reiniciar-Dobles
    Afirmar ((Autorizar) -eq 0) '5: la autorización debía salir bien'
    $nuevo = @(Certificados-DelEquipo $direccion)
    Afirmar ($nuevo.Count -eq 1) "5: debía haber un certificado de esta dirección (hay $($nuevo.Count))"
    $cert = $nuevo[0]
    Afirmar ($cert.Subject -match 'O=Plataforma-Equipos(,|$)') '5: el asunto debía llevar O=Plataforma-Equipos'
    Afirmar ($cert.Subject -match 'CN=PC-PRUEBA') '5: el asunto debía llevar el nombre de la PC'
    $uso = $cert.Extensions | Where-Object { $_ -is [System.Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension] }
    Afirmar (@($uso.EnhancedKeyUsages | Where-Object { $_.Value -eq '1.3.6.1.5.5.7.3.2' }).Count -eq 1) '5: debía tener uso de autenticación de cliente'
    Afirmar ($cert.PublicKey.Oid.Value -eq '1.2.840.10045.2.1') '5: la llave debía ser ECDSA'
    Afirmar ([System.Security.Cryptography.X509Certificates.ECDsaCertificateExtensions]::GetECDsaPublicKey($cert).KeySize -eq 256) '5: la curva debía ser P-256'
    Afirmar ($cert.NotAfter.Year -eq 9999) '5: debía vencer en 9999'
    $exporto = $false
    try { [void]$cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, 'Prueba-1234'); $exporto = $true } catch { }
    Afirmar (-not $exporto) '5: la llave no debía poder exportarse a PFX'
    $cuerpo5 = $script:Cuerpos[0] | ConvertFrom-Json
    $proveedor = (& certutil.exe -user -store My $cert.Thumbprint 2>$null | Where-Object { $_ -match 'Provider\s*=|Proveedor\s*=' } | Select-Object -First 1)
    $esTpm = ($proveedor -match 'Platform Crypto')
    Afirmar ($cuerpo5.proteccion -eq $(if ($esTpm) { 'tpm' } else { 'software' })) "5: la protección enviada ($($cuerpo5.proteccion)) no es la obtenida"
    if ($env:GITHUB_ACTIONS) { Afirmar ($cuerpo5.proteccion -eq 'software') '5: en la CI (sin TPM) la protección debía ser software' }
    Write-Host "PASA   5. certificado de equipo: O=Plataforma-Equipos, cliente, ECDSA P-256, 9999, no exportable (protección: $($cuerpo5.proteccion))"

    # 6. Autorizar de nuevo: se borra el anterior de la misma dirección y no el de otra dirección.
    $anterior = $cert.Thumbprint
    $deOtra = (Crear-IdentidadEquipo 'PC-OTRA' $otraDireccion).Certificado.Thumbprint
    Reiniciar-Dobles
    Afirmar ((Autorizar) -eq 0) '6: autorizar de nuevo debía salir bien'
    $ahora = @(Certificados-DelEquipo $direccion)
    Afirmar ($ahora.Count -eq 1 -and $ahora[0].Thumbprint -ne $anterior) '6: debía quedar solo el certificado nuevo de esta dirección'
    Afirmar (-not (Test-Path "Cert:\CurrentUser\My\$anterior")) '6: el anterior debía borrarse'
    Afirmar (Test-Path "Cert:\CurrentUser\My\$deOtra") '6: el de otra dirección no debía tocarse'
    Write-Host 'PASA   6. autorizar de nuevo borra el anterior de la misma dirección y respeta el de otra'

    # 7. Permiso cancelado: no crea certificado ni llama a la activación.
    $antes7 = Huellas-Almacen 'CurrentUser'
    Reiniciar-Dobles; $script:Permiso = 'cancelado'
    Afirmar ((Autorizar) -eq $script:SalidaPermisoCancelado) '7: con el permiso cancelado debía salir con su código'
    Afirmar ($script:Llamadas.Count -eq 0) '7: con el permiso cancelado se llamó a la activación'
    Afirmar (Mismos (Huellas-Almacen 'CurrentUser') $antes7) '7: con el permiso cancelado se creó un certificado'
    Write-Host 'PASA   7. permiso cancelado: se detiene sin certificado y sin llamar a la activación'

    # 8. El cuerpo no lleva huella y la protección es la obtenida.
    Reiniciar-Dobles
    Afirmar ((Autorizar) -eq 0) '8: la autorización debía salir bien'
    $texto = $script:Cuerpos[0]
    $obj = $texto | ConvertFrom-Json
    Afirmar ($texto -notmatch '(?i)huella|thumbprint|fingerprint') '8: el cuerpo no debía llevar ninguna huella'
    Afirmar ((@($obj.PSObject.Properties.Name | Sort-Object) -join ',') -eq 'codigo,descripcion,proteccion') '8: el cuerpo debía tener solo codigo, descripcion y proteccion'
    Afirmar ($obj.proteccion -in @('tpm', 'software')) '8: la protección debía ser tpm o software'
    Afirmar ($obj.descripcion.sistema -eq 'windows' -and $obj.descripcion.nombre -eq 'PC-PRUEBA') '8: la descripción no es la esperada'
    Write-Host 'PASA   8. el cuerpo no lleva huella y trae la protección obtenida'

    # 9. La autoridad viaja al guion elevado (que arranca en System32) con ruta absoluta y entre comillas, aunque se dé relativa y con espacios.
    $carpetaAut = Join-Path ([IO.Path]::GetTempPath()) "autoridad prueba $sufijo"
    New-Item -ItemType Directory -Path $carpetaAut -Force | Out-Null
    $archivoAut = Join-Path $carpetaAut 'autoridad local.crt'
    Set-Content -LiteralPath $archivoAut -Value 'no es una autoridad real'
    Push-Location (Split-Path -Parent $carpetaAut)
    try {
        Reiniciar-Dobles; $script:ArgsElevar = @()
        $s9 = Ultimo (Invoke-AutorizarEquipo $guion $direccion '12345678' ".\autoridad prueba $sufijo\autoridad local.crt" 'AA:BB' 'PC-PRUEBA' $raiz)
        $i9 = [array]::IndexOf($script:ArgsElevar, '-Autoridad')
        Afirmar ($i9 -ge 0) '9: la autoridad debía viajar al guion elevado'
        Afirmar ($script:ArgsElevar[$i9 + 1] -eq "`"$archivoAut`"") "9: la autoridad debía viajar absoluta y entre comillas (viajó: $($script:ArgsElevar[$i9 + 1]))"
        Afirmar ($script:ArgsElevar -contains '-Huella') '9: la huella debía viajar con la autoridad'
        Reiniciar-Dobles; $script:ArgsElevar = @()
        $s9b = Ultimo (Invoke-AutorizarEquipo $guion $direccion '12345678' '.\no-existe.crt' 'AA:BB' 'PC-PRUEBA' $raiz)
        Afirmar ($s9b -eq $script:SalidaParametros -and $script:ArgsElevar.Count -eq 0 -and $script:Llamadas.Count -eq 0) '9: una autoridad inexistente debía salir con el código de datos y sin elevar'
    } finally { Pop-Location; Remove-Item -LiteralPath $carpetaAut -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Host 'PASA   9. la autoridad viaja absoluta y entre comillas; si no existe, se detiene sin elevar'

    # 10. Autoridad sin huella: se detiene antes de elevar y de usar el código (no se instala confianza sin verificar).
    Reiniciar-Dobles; $script:ArgsElevar = @()
    $s10 = Ultimo (Invoke-AutorizarEquipo $guion $direccion '12345678' $guion '' 'PC-PRUEBA' $raiz)
    Afirmar ($s10 -eq $script:SalidaParametros -and $script:ArgsElevar.Count -eq 0 -and $script:Llamadas.Count -eq 0) '10: con -Autoridad sin -Huella debía salir con el código de datos, sin elevar y sin usar el código'
    $sinHuella = $false
    try { & $confianzaReal $carpetaWindows $guion '' } catch { $sinHuella = $true }
    Afirmar $sinHuella '10: Instalar-Confianza debía negarse sin huella'
    Write-Host 'PASA   10. autoridad sin huella: se detiene antes de elevar'

    # 11. H1 (IT-880): Instalar-Confianza real llama a confiar-pc.ps1 con parámetros POR NOMBRE (un arreglo se repartiría por posición).
    $carpetaFalsa = Join-Path ([IO.Path]::GetTempPath()) "confiar falso $sufijo"
    New-Item -ItemType Directory -Path $carpetaFalsa -Force | Out-Null
    try {
        $registro = Join-Path $carpetaFalsa 'registro.txt'
        Set-Content -LiteralPath (Join-Path $carpetaFalsa 'confiar-pc.ps1') -Value @'
[CmdletBinding()]
param([string]$Archivo = '', [string]$Huella = '', [switch]$Si)
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'registro.txt') -Value "Archivo=$Archivo|Huella=$Huella|Si=$($Si.IsPresent)"
'@
        & $confianzaReal $carpetaFalsa 'C:\ruta con espacios\autoridad.crt' 'AA:BB:CC'
        Afirmar (Test-Path -LiteralPath $registro) '11: confiar-pc.ps1 no llegó a ejecutarse con los parámetros dados'
        $visto = (Get-Content -LiteralPath $registro -Raw).Trim()
        Afirmar ($visto -eq 'Archivo=C:\ruta con espacios\autoridad.crt|Huella=AA:BB:CC|Si=False') "11: confiar-pc.ps1 debía recibir Archivo y Huella por nombre y sin -Si (recibió: $visto)"
    } finally { Remove-Item -LiteralPath $carpetaFalsa -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Host 'PASA   11. Instalar-Confianza real pasa -Archivo y -Huella por nombre a confiar-pc.ps1'

    Afirmar ((Enmascarar-Codigo '12345678') -eq '******78') 'el código debía enmascararse'
    Write-Host 'PASA   el código se enmascara en pantalla'
} finally { Limpiar }

# IT-909: con todo en PASA, Windows PowerShell 5.1 (`powershell -command`) salía con 1 porque el último paso de la
# limpieza deja $? en falso (errores no terminantes silenciados por -ErrorAction SilentlyContinue). Una falla real
# lanza antes de llegar aquí; aquí solo se informa lo silenciado y se sale explícitamente con 0.
foreach ($e in @($Error)) { Write-Host "AVISO  (no falla) $($e.ToString())" }
Write-Host 'RESULTADO: todo pasa'
exit 0
