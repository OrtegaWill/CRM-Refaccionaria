<#
IT-1198 (SPEC-INS-001 §2): reinstalar con el certificado del servidor en sus últimos 30 días lo renueva (730 días). Ejecuta SOLO el bloque de
instalar.ps1 que decide la renovación (desde «$renovar = $false» hasta el fin de «if ($renovar)»), tomado por AST, sobre una carpeta temporal, con la
emisión sustituida por una función que solo anota la llamada. Los certificados de prueba se crean en memoria y en la carpeta temporal; no usa el almacén.
Uso: .\probar-sust-renovacion-servidor-windows.ps1 [-Guiones carpeta con instalar.ps1]
#>
param([string]$Guiones)
$ErrorActionPreference = 'Stop'
if (-not $Guiones) { $Guiones = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows' }

$script:fallas = 0
function Afirmar($Condicion, [string]$Texto) { if ($Condicion) { Write-Host "PASA   $Texto" } else { $script:fallas++; Write-Host "FALLA  $Texto" } }

# El bloque, por AST: exactamente una asignación y un if después de ella; si no, no se ejecuta nada.
$t = $null; $e = $null
$arbol = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath (Join-Path $Guiones 'instalar.ps1')).Path, [ref]$t, [ref]$e)
$inicio = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Extent.Text -ceq '$renovar = $false' }, $true))
if ($inicio.Count -ne 1) { throw "FALLA  instalar.ps1 no tiene exactamente una asignación `$renovar = `$false ($($inicio.Count))" }
$fin = @($arbol.FindAll({ param($n) $n -is [System.Management.Automation.Language.IfStatementAst] -and $n.Clauses[0].Item1.Extent.Text -ceq '$renovar' -and $n.Extent.StartOffset -gt $inicio[0].Extent.StartOffset }, $true))
if ($fin.Count -ne 1) { throw "FALLA  instalar.ps1 no tiene exactamente un if (`$renovar) después de la asignación ($($fin.Count))" }
$bloque = [scriptblock]::Create($arbol.Extent.Text.Substring($inicio[0].Extent.StartOffset, $fin[0].Extent.EndOffset - $inicio[0].Extent.StartOffset))

# Una lista por referencia: así las anotaciones no dependen del ámbito en que corra el bloque.
$llamadas = New-Object System.Collections.Generic.List[object]
function Info { param($Texto) }
function Cargar-Autoridad { return 'AUTORIDAD-SUSTITUTA' }
function Emitir-CertificadoServidor { $llamadas.Add(@($args)) }
foreach ($n in 'Info', 'Cargar-Autoridad', 'Emitir-CertificadoServidor') {
    if ((Get-Command $n).CommandType -ne 'Function') { throw "FALLA  $n no está sustituido; no se ejecuta el bloque" }
}

$T = Join-Path ([IO.Path]::GetTempPath()) ('it1198-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
try {
    $X = 'System.Security.Cryptography.X509Certificates'
    $pfxClave = [Guid]::NewGuid().ToString('N')
    $sanTexto = 'DNS:localhost,DNS:servidor-prueba,IP:127.0.0.1'
    $nombres = New-Object System.Collections.Generic.List[string]; $nombres.Add('servidor-prueba'); $nombres.Add('localhost')

    # Corre el bloque con un pki propio. $Dias nulo = sin servidor.pfx. Devuelve el valor final de $certCambio.
    function Correr-Caso($Dias, [string]$SanGuardado) {
        $pki = Join-Path $T ([Guid]::NewGuid().ToString('N')); New-Item -ItemType Directory $pki | Out-Null
        $pfxServidor = Join-Path $pki 'servidor.pfx'; $sanArchivo = Join-Path $pki 'servidor.san'
        [IO.File]::WriteAllText($sanArchivo, "$SanGuardado`n")
        if ($null -ne $Dias) {
            $rsa = [Security.Cryptography.RSA]::Create(2048)
            $req = New-Object "$X.CertificateRequest" -ArgumentList 'CN=servidor-prueba', $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
            $cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddDays($Dias))
            [IO.File]::WriteAllBytes($pfxServidor, $cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $pfxClave))
        }
        $certCambio = $false
        $llamadas.Clear()
        . $bloque | Out-Null
        return $certCambio
    }
    function Es-UnaEmision { return ($llamadas.Count -eq 1 -and $llamadas[0].Count -eq 6 -and $llamadas[0][0] -ceq 'AUTORIDAD-SUSTITUTA' -and $llamadas[0][2] -ceq $sanTexto -and $llamadas[0][3] -ceq 'servidor-prueba' -and $llamadas[0][4] -ceq $pfxClave -and $llamadas[0][5] -eq 730) }

    $cambio = Correr-Caso 29 $sanTexto
    Afirmar ((Es-UnaEmision) -and $cambio) "1: a 29 días se emite una vez con 730 y `$certCambio es verdadero (llamadas: $($llamadas.Count); certCambio: $cambio)"

    $cambio = Correr-Caso 31 $sanTexto
    Afirmar ($llamadas.Count -eq 0 -and $cambio -eq $false) "2: a 31 días no se emite (llamadas: $($llamadas.Count); certCambio: $cambio)"

    $cambio = Correr-Caso $null $sanTexto
    Afirmar ((Es-UnaEmision) -and $cambio) "3: sin servidor.pfx se emite una vez (llamadas: $($llamadas.Count))"

    $cambio = Correr-Caso 400 'DNS:localhost,IP:127.0.0.1'
    Afirmar ((Es-UnaEmision) -and $cambio) "3: con servidor.san distinto se emite una vez (llamadas: $($llamadas.Count))"
} finally {
    Remove-Item -Recurse -Force -LiteralPath $T -ErrorAction SilentlyContinue
}
if ($script:fallas) { throw "FALLA  IT-1198: $script:fallas aserción(es) sin cumplir" }
Write-Host 'IT-1198: todo pasa.'
