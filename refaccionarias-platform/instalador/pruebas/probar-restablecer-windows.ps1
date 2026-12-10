<#
IT-487 (DEC-257): negativas de restablecer-limpia.ps1 con una instalación SIMULADA (comando.ps1 falso que solo responde la marca): AC-INS-257-10 (base productiva,
sin marca o ilegible = 3) y AC-INS-257-11 (la palabra exacta; sin consola y sin -Palabra = 3), sin cambiar nada (sin respaldos-previos, sin marca en curso).
Las pruebas de borrado, respaldo y SAT con un servidor real corren en la CI de Windows con el instalador (modo 3 y luego restablecer).
Uso, como administrador: .\probar-restablecer-windows.ps1 -Paquete <carpeta con restablecer-limpia.ps1 y lib\>
#>
param([Parameter(Mandatory)][string]$Paquete)
$ErrorActionPreference = 'Stop'
function Falla([string]$m) { throw "FALLA  $m" }
function Pasa([string]$m) { Write-Host "PASA   $m" }
$script = Join-Path $Paquete 'restablecer-limpia.ps1'
$T = Join-Path ([IO.Path]::GetTempPath()) ('restablecer-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $T | Out-Null
try {
    function Nueva([string]$Marca) {
        $c = Join-Path $T 'inst'; if (Test-Path $c) { Remove-Item -LiteralPath $c -Recurse -Force }
        New-Item -ItemType Directory (Join-Path $c 'configuracion'), (Join-Path $c 'secretos') | Out-Null
        [IO.File]::WriteAllText((Join-Path $c 'configuracion\parametros-instalacion.env'), "BASE=demo_plataforma`nSERVICIO=SvcPrueba`nMYSQL_ANF=127.0.0.1`nMYSQL_PUERTO=3307`nPUERTO=8443`n")
        $cuerpo = "if (`$args[0] -eq 'marca-instalacion' -and `$args[1] -eq 'leer') { $(if ($Marca) { "'$Marca'" } else { "exit 1" }); exit 0 }`nexit 0`n"
        [IO.File]::WriteAllText((Join-Path $c 'comando.ps1'), $cuerpo)
        return $c
    }
    function Correr([string]$Carpeta, [string[]]$Extra) {
        # PowerShell 5.1 con Stop convierte el stderr del hijo en NativeCommandError: aquí se esperan fallos, así que se mira el código.
        $ErrorActionPreference = 'Continue'
        # Windows PowerShell 5.1 descarta un argumento vacío al llamar un ejecutable (queda -Palabra sin valor y falla el enlace de parámetros): '""' llega como vacío.
        if ($PSVersionTable.PSVersion.Major -lt 7) { $Extra = @($Extra | ForEach-Object { if ($_ -ceq '') { '""' } else { $_ } }) }
        $r = $null | & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $script -Carpeta $Carpeta @Extra 2>&1 | ForEach-Object { "$_" } | Out-String
        return @{ Codigo = $LASTEXITCODE; Salida = $r }
    }
    function SinCambios([string]$C) { return (-not (Test-Path (Join-Path $C 'respaldos-previos')) -and -not (Test-Path (Join-Path $C 'restablecer-en-curso'))) }
    foreach ($marca in @("tipo=productiva`ncatalogos=cargados", '', 'basura')) {
        $c = Nueva $marca; $r = Correr $c @('-Palabra', 'RESTABLECER')
        if ($r.Codigo -ne 3) { Falla "AC-INS-257-10: con la marca '$marca' debía salir con 3 y salió con $($r.Codigo)" }
        if (-not (SinCambios $c)) { Falla 'AC-INS-257-10: se negó pero cambió algo' }
    }
    Pasa 'AC-INS-257-10: base productiva, sin marca o ilegible: salida 3 y nada cambia'
    foreach ($palabra in @('restablecer', 'RESTABLECER ', ' RESTABLECER', 'Restablecer', '', 'SI')) {
        $c = Nueva "tipo=demo`ncatalogos=cargados"; $r = Correr $c @('-Palabra', $palabra)
        if ($r.Codigo -ne 3) { Falla "AC-INS-257-11: la palabra '$palabra' debía salir con 3 y salió con $($r.Codigo)" }
        if (-not (SinCambios $c)) { Falla "AC-INS-257-11: la palabra '$palabra' se negó pero cambió algo" }
    }
    $c = Nueva "tipo=demo`ncatalogos=cargados"; $r = Correr $c @()
    if ($r.Codigo -ne 3 -or $r.Salida -notmatch '-Palabra') { Falla "AC-INS-257-11: sin consola y sin -Palabra debía salir con 3 (salió con $($r.Codigo))" }
    Pasa 'AC-INS-257-11: la palabra exacta; sin consola y sin -Palabra se niega con 3'
    Write-Host 'RESULTADO: todo pasa'
    # Las negativas dejan $LASTEXITCODE distinto de 0 y el paso de la integración continua lo tomaría como fallo.
    exit 0
} finally { Remove-Item -LiteralPath $T -Recurse -Force -ErrorAction SilentlyContinue }
