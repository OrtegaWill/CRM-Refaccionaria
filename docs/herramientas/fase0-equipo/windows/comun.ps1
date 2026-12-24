# Funciones comunes de los guiones de la fase 0. Se cargan con:  . (Join-Path $PSScriptRoot 'comun.ps1')
# Funciona en Windows PowerShell 5.1 y en PowerShell 7.

$script:MarcaFase0 = 'fase0-equipo'          # FriendlyName de todo lo que crean estos guiones
$script:OrgEquipos = 'Plataforma-Equipos'    # O= del certificado de equipo
$script:OrgAjena = 'Prueba-Ajena'            # O= del certificado "de otra cosa" para la prueba extra

$script:Pausa = $false   # $true cuando el guion corre en la ventana de administrador (para que no se cierre sola)

function Terminar([int]$Codigo = 0) {
    if ($script:Pausa) { Read-Host 'Presiona Enter para cerrar esta ventana' | Out-Null }
    exit $Codigo
}

function Fallar([string]$Mensaje) {
    Write-Host ''
    Write-Host "ERROR: $Mensaje" -ForegroundColor Red
    Terminar 1
}

function Test-EsAdmin {
    $p = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Get-HuellaSha256([System.Security.Cryptography.X509Certificates.X509Certificate2]$Cert) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { $b = $sha.ComputeHash($Cert.RawData) } finally { $sha.Dispose() }
    return (($b | ForEach-Object { $_.ToString('X2') }) -join ':')
}

# Ruta del PowerShell que está corriendo (powershell.exe 5.1 o pwsh.exe 7), para relanzar con el mismo.
function Get-PowerShellActual { return (Get-Process -Id $PID).Path }

# Comprueba que el guion corre en la cuenta que tiene abierto el escritorio y SIN "Ejecutar como administrador"
# cuando esa cuenta no es administradora (el certificado debe quedar en la cuenta de siempre).
function Assert-CuentaDelEscritorio {
    $sesion = (Get-Process -Id $PID).SessionId
    $explorer = Get-CimInstance Win32_Process -Filter "Name='explorer.exe' AND SessionId=$sesion" | Select-Object -First 1
    if (-not $explorer) { Fallar 'No encontré el escritorio de esta sesión (explorer.exe). Abre el guion desde el escritorio normal.' }
    $dueno = Invoke-CimMethod -InputObject $explorer -MethodName GetOwnerSid
    $actual = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    if ($dueno.Sid -ne $actual) {
        Fallar 'Abre este guion en la cuenta de Windows de siempre, sin "Ejecutar como administrador".'
    }
}

# Relanza un guion de esta carpeta con permiso de administrador (Windows muestra la ventana de permiso).
function Invoke-ComoAdmin([string]$Guion, [string[]]$Argumentos) {
    $ruta = Join-Path $PSScriptRoot $Guion
    $lista = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$ruta`"") + $Argumentos + @('-Pausa')
    try {
        $p = Start-Process -FilePath (Get-PowerShellActual) -Verb RunAs -Wait -PassThru -ArgumentList $lista
    } catch {
        Fallar 'Se canceló el permiso de administrador. No se cambió nada de la máquina.'
    }
    return $p.ExitCode
}

# Certificados de esta prueba en la cuenta actual (CurrentUser\My).
function Get-CertificadosFase0 {
    Get-ChildItem Cert:\CurrentUser\My | Where-Object {
        $_.FriendlyName -eq $script:MarcaFase0 -or $_.Subject -match "O=($script:OrgEquipos|$script:OrgAjena)(,|$)"
    }
}

# Proveedor de la llave (TPM o software), leído con certutil, que funciona en 5.1 y 7.
function Get-ProveedorDeLlave([System.Security.Cryptography.X509Certificates.X509Certificate2]$Cert) {
    $salida = & certutil.exe -user -store My $Cert.Thumbprint 2>$null
    $linea = $salida | Where-Object { $_ -match 'Provider\s*=|Proveedor\s*=' } | Select-Object -First 1
    if ($linea) { return ($linea -split '=', 2)[1].Trim() }
    return '(no se pudo leer)'
}
