<#
IT-1271: corre los casos como LocalService con una tarea programada, sin confianza, con confianza solo del enlace y con el almacén de la
máquina. INSTALA AUTORIDADES DE PRUEBA y escribe en hosts: se niega fuera de un ejecutor desechable de GitHub.
Uso: .\correr.ps1 -Programa <it1271.exe> -Datos <carpeta de preparar.sh>
#>
param([Parameter(Mandatory)][string]$Programa, [Parameter(Mandatory)][string]$Datos)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Solo corre en un ejecutor desechable de GitHub: instala autoridades de prueba.' }

$salida = Join-Path $Datos 'salida'; New-Item -ItemType Directory $salida | Out-Null
# LocalService lee el programa, el plan y las autoridades (no las llaves) y escribe solo en «salida».
icacls (Split-Path -Parent $Programa) /grant '*S-1-5-19:(OI)(CI)RX' /Q | Out-Null
icacls $Datos /inheritance:r /grant '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-18:(OI)(CI)F' '*S-1-5-19:RX' /Q | Out-Null
icacls $salida /grant '*S-1-5-19:(OI)(CI)M' /Q | Out-Null
Get-ChildItem $Datos -File | Where-Object { $_.Name -eq 'plan.tsv' -or $_.Name -like 'ca-*.crt' } | ForEach-Object { icacls $_.FullName /grant '*S-1-5-19:R' /Q | Out-Null }
if ($LASTEXITCODE) { throw 'No se pudieron dar los permisos.' }
Add-Content "$env:SystemRoot\System32\drivers\etc\hosts" "`r`n127.0.0.1 central.it1271.test`r`n127.0.0.1 ajeno.it1271.test"

function Correr-Fase([string]$Fase) {
    $archivo = Join-Path $salida "$Fase.tsv"
    $accion = New-ScheduledTaskAction -Execute $Programa -Argument "cliente `"$Datos`" $Fase `"$archivo`""
    $cuenta = New-ScheduledTaskPrincipal -UserId 'NT AUTHORITY\LOCAL SERVICE' -LogonType ServiceAccount
    Register-ScheduledTask -TaskName "IT-1271-$Fase" -Action $accion -Principal $cuenta | Out-Null
    Start-ScheduledTask -TaskName "IT-1271-$Fase"
    $limite = (Get-Date).AddMinutes(5)
    while (-not (Test-Path $archivo) -and (Get-Date) -lt $limite) { Start-Sleep -Seconds 1 }
    if (-not (Test-Path $archivo)) { throw "La fase $Fase no terminó; resultado de la tarea: $((Get-ScheduledTaskInfo -TaskName "IT-1271-$Fase").LastTaskResult)" }
    Unregister-ScheduledTask -TaskName "IT-1271-$Fase" -Confirm:$false
    return , [IO.File]::ReadAllLines($archivo)
}

$listo = Join-Path $Datos 'servidor.log'
$servidor = Start-Process $Programa -ArgumentList 'servir', "`"$Datos`"" -PassThru -RedirectStandardOutput $listo -RedirectStandardError "$listo.err"
$lineas = New-Object System.Collections.Generic.List[string]
$instaladas = @()
try {
    $limite = (Get-Date).AddSeconds(60)
    while (-not (Select-String -Path $listo -Pattern LISTO -Quiet)) {
        if ($servidor.HasExited -or (Get-Date) -gt $limite) { throw "El servidor de prueba no arrancó: $(Get-Content "$listo.err" -Raw)" }
        Start-Sleep -Milliseconds 500
    }
    $lineas.AddRange([string[]](Correr-Fase 'sin'))
    $lineas.AddRange([string[]](Correr-Fase 'enlace'))
    $instaladas = @(Get-ChildItem $Datos -Filter 'ca-*.crt' | ForEach-Object { Import-Certificate -FilePath $_.FullName -CertStoreLocation Cert:\LocalMachine\Root })
    if ($instaladas.Count -ne 6) { throw "Se esperaban 6 autoridades instaladas y hay $($instaladas.Count)." }
    $lineas.AddRange([string[]](Correr-Fase 'almacen'))
    $lineas.AddRange([string[]](Correr-Fase 'cruzado'))
} finally {
    foreach ($c in $instaladas) { Remove-Item "Cert:\LocalMachine\Root\$($c.Thumbprint)" -ErrorAction Continue }
    if (-not $servidor.HasExited) { Stop-Process -Id $servidor.Id }
}

# Un rechazo solo cuenta si es por lo que se mide: la restricción de nombres, o la falta de confianza en la raíz.
$titulos = [ordered]@{ sin = 'Sin confianza'; enlace = 'Confianza solo del enlace (CustomRootTrust)'; almacen = 'Almacén de la máquina'; cruzado = 'Solo del enlace, con la autoridad libre instalada en la máquina' }
$informe = New-Object System.Collections.Generic.List[string]; $malas = 0
foreach ($fase in $titulos.Keys) {
    $propias = @($lineas | Where-Object { $_.StartsWith("$fase`t") })
    $cabeza = @($lineas | Where-Object { $_.StartsWith("#`t$fase`t") })[0].Split("`t")
    if ($cabeza[3] -ne 'S-1-5-19') { throw "La fase $fase corrió como $($cabeza[2]), no como LocalService." }
    $informe.Add("### $($titulos[$fase])"); $informe.Add(''); $informe.Add("Cuenta: ``$($cabeza[2])`` ($($cabeza[3])); $($cabeza[4]); $($cabeza[5])"); $informe.Add('')
    $informe.Add('| Caso | Autoridad | Descripción | Esperado | Observado | Motivo | |'); $informe.Add('|---|---|---|---|---|---|---|')
    foreach ($l in $propias) {
        $c = $l.Split("`t"); $esperado = $c[4]; $observado = $c[5]; $motivo = $c[6]
        $porRaiz = $motivo -match 'UntrustedRoot|PartialChain'; $porNombres = $motivo -match 'NameConstraint'
        if ($fase -in 'sin', 'cruzado') { $esperado = 'rechaza'; $bien = $porRaiz } else { $bien = $porNombres -and -not $porRaiz }
        $marca = if ($observado -like 'error*') { 'NO CONCLUYE' } elseif ($esperado -eq 'anota') { 'se anota' } elseif ($observado -ne $esperado) { 'DISTINTO' } `
            elseif ($observado -eq 'rechaza' -and -not $bien) { 'OTRO MOTIVO' } else { 'como se esperaba' }
        if ($marca -in 'NO CONCLUYE', 'OTRO MOTIVO' -or ($marca -eq 'DISTINTO' -and $fase -ne 'almacen')) { $malas++ }
        $informe.Add("| $($c[1]) | $($c[3]) | $($c[7]) | $esperado | $observado | $motivo | $marca |")
    }
    $informe.Add('')
}
$informe | Write-Output
if ($env:GITHUB_STEP_SUMMARY) { $informe | Out-File -FilePath $env:GITHUB_STEP_SUMMARY -Encoding utf8 -Append }
if ($malas) { Write-Output "NO SE SOSTIENE O NO CONCLUYE: $malas casos."; exit 1 }
Write-Output 'IT-1271: todo como se esperaba (lo distinto en el almacén de la máquina solo se anota).'
exit 0
