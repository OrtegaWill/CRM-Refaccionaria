# Funciones de la variante DEMO del instalador de Windows (SPEC-DEMO-001 §7). Las verificaciones no cambian nada: solo leen.
# Se carga después de lib\comun.ps1 del instalador real (Huella-Carpeta, Puerto-Ocupado).

# Se niega (código 3) sin haber cambiado nada.
function Demo-Niega([string]$Texto) {
    [Console]::Error.WriteLine("SE NIEGA (instalación DEMO, SPEC-DEMO-001 §7.2): $Texto")
    [Console]::Error.WriteLine('No se cambió nada.')
    exit 3
}
# Registro de la instalación DEMO: pasos y resultados, NUNCA contraseñas, códigos ni claves. Antes de que exista la carpeta del registro no escribe.
$script:DemoPendiente = New-Object System.Collections.Generic.List[string]
function Demo-Log([string]$Texto) {
    $linea = '{0} {1}' -f [DateTime]::UtcNow.ToString('o'), $Texto
    $dir = Join-Path $Carpeta 'registro'
    if (Test-Path -LiteralPath $dir) {
        $archivo = Join-Path $dir 'instalacion-demo.log'
        if ($script:DemoPendiente.Count -gt 0) { Add-Content -LiteralPath $archivo -Value $script:DemoPendiente; $script:DemoPendiente.Clear() }
        Add-Content -LiteralPath $archivo -Value $linea
    } else { $script:DemoPendiente.Add($linea) }
}
# Filtro en memoria de la salida del instalador real: oculta contraseñas, códigos y claves si algún día las imprime (con -RestaurarBase no las imprime).
function Demo-FiltrarLinea([string]$Linea, [ref]$OcultarSiguiente) {
    if ($OcultarSiguiente.Value) { $OcultarSiguiente.Value = $false; return '   (oculto por la variante DEMO)' }
    if ($Linea -match '^== .*CLAVE DE RECUPERACI') { $OcultarSiguiente.Value = $true; return $Linea }
    if ($Linea -match '^(Contraseña temporal|Código de activación):') { return '(oculto por la variante DEMO)' }
    return $Linea
}
function Demo-VerificarRequisitos {
    $esAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $esAdmin) { Demo-Niega 'se necesitan permisos de administrador (abra PowerShell con "Ejecutar como administrador").' }
    if ($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem -or [Environment]::OSVersion.Version.Major -lt 10) {
        Demo-Niega 'se necesita Windows 10, Windows Server 2016 o posterior, de 64 bits.'
    }
    $unidad = Get-PSDrive -Name $Carpeta.Substring(0, 1) -ErrorAction SilentlyContinue
    if (-not $unidad -or $unidad.Free -lt 2GB) { Demo-Niega 'se necesitan al menos 2 GB libres en la unidad de la instalación.' }
}
function Demo-VerificarPaquete([string]$Paquete, [string]$Demo) {
    foreach ($f in @("$Paquete\VERSION", "$Paquete\HUELLA", "$Paquete\instalar.ps1", "$Paquete\lib\comun.ps1", "$Demo\demo.sql.gz", "$Demo\manifiesto-demo.json")) {
        if (-not (Test-Path -LiteralPath $f)) { Demo-Niega "el paquete DEMO está incompleto: falta $f." }
    }
    if ((Huella-Carpeta $Paquete) -ne (Get-Content -LiteralPath "$Paquete\HUELLA" -Raw).Trim()) { Demo-Niega 'el paquete está alterado o incompleto (la huella no coincide).' }
    try { $m = Get-Content -LiteralPath "$Demo\manifiesto-demo.json" -Raw -Encoding UTF8 | ConvertFrom-Json } catch { Demo-Niega 'el manifiesto no es un JSON válido.' }
    if ($m.formato -ne 1) { Demo-Niega 'el manifiesto es de un formato que este instalador no conoce.' }
    if ((Get-FileHash -LiteralPath "$Demo\demo.sql.gz" -Algorithm SHA256).Hash.ToLower() -ne $m.sha256Volcado) { Demo-Niega 'el volcado demo.sql.gz está alterado (su suma no coincide con el manifiesto).' }
    # AC-DEMO-12 / M10: una base de otra versión del esquema no se carga.
    if ((Huella-Carpeta "$Paquete\migraciones") -ne $m.huellaMigraciones) { Demo-Niega 'la huella de las migraciones del manifiesto no es la de este paquete: el respaldo es de otra versión del esquema.' }
    return $m
}
# §7.2: cada caso se niega sin cambiar nada.
function Demo-VerificarProteccion {
    if ($BaseDatos -cnotlike 'demo_*') { Demo-Niega "la base '$BaseDatos' no empieza con demo_ (R6)." }
    if ($Carpeta -match '^[A-Za-z]:\\?$') { Demo-Niega "la carpeta '$Carpeta' no puede ser el destino de una instalación." }
    if ($Carpeta -ieq 'C:\Plataforma' -or $Carpeta -ilike 'C:\Plataforma\*') { Demo-Niega "la carpeta '$Carpeta' es la de una instalación de producción." }
    if (@('PlataformaSucursal', 'Plataforma') -contains $NombreServicio) { Demo-Niega "el servicio '$NombreServicio' es el de omisión de producción." }
    $env_ = Join-Path $Carpeta 'configuracion\parametros-instalacion.env'
    if (Test-Path -LiteralPath $env_) {
        $b = ((Get-Content -LiteralPath $env_ | Where-Object { $_ -like 'BASE=*' } | Select-Object -First 1) -replace '^BASE=', '')
        if ($b -clike 'demo_*') { Demo-Niega "la carpeta '$Carpeta' ya tiene una instalación DEMO (base '$b'). Desinstálela primero con desinstalar.ps1; esta variante nunca instala encima." }
        Demo-Niega "la carpeta '$Carpeta' tiene una instalación cuya base ('$b') no es DEMO."
    }
    if (Test-Path -LiteralPath (Join-Path $Carpeta 'VERSION')) { Demo-Niega "la carpeta '$Carpeta' ya tiene una instalación." }
    # Debe ser una carpeta propia: inexistente o vacía.
    if (Test-Path -LiteralPath $Carpeta) {
        if (-not (Test-Path -LiteralPath $Carpeta -PathType Container)) { Demo-Niega "'$Carpeta' existe y no es una carpeta." }
        if (@(Get-ChildItem -LiteralPath $Carpeta -Force -ErrorAction SilentlyContinue).Count -gt 0) { Demo-Niega "la carpeta '$Carpeta' no está vacía: la demo solo se instala en una carpeta nueva o vacía." }
    }
    if (Get-Service -Name $NombreServicio -ErrorAction SilentlyContinue) { Demo-Niega "ya existe el servicio '$NombreServicio'." }
    if (-not $JuntoAOtraInstalacion) {
        $otras = @(Get-CimInstance Win32_Service -ErrorAction SilentlyContinue | Where-Object { $_.PathName -like '*Plataforma.Anfitrion.Sucursal.exe*' } | ForEach-Object { $_.Name })
        if (Test-Path -LiteralPath 'C:\Plataforma') { $otras += 'C:\Plataforma' }
        if ($otras.Count -gt 0) { Demo-Niega ("este equipo ya tiene otra instalación ({0}). Para instalar la demo junto a ella, repita con -JuntoAOtraInstalacion (no se toca la otra)." -f ($otras -join ' ')) }
    }
    if (Puerto-Ocupado $Puerto) { Demo-Niega "el puerto $Puerto está ocupado." }
    if (Puerto-Ocupado $MysqlPuerto) { Demo-Niega "el puerto $MysqlPuerto (MySQL propio de la demo) está ocupado." }
}
