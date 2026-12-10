using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Herramientas.GeneradorDemo.Validacion;

namespace Plataforma.Herramientas.GeneradorDemo.Paquete;

/// <summary>
/// El mandato <c>volcar</c> (SPEC-DEMO-001 §6.2 y §6.3): valida, vuelca la base <c>demo_*</c> con <c>mysqldump</c> a <c>demo.sql.gz</c> y escribe
/// <c>manifiesto-demo.json</c>. La contraseña de MySQL viaja en un archivo de opciones temporal (0600) que se borra; nunca en la línea de comandos.
/// </summary>
public static class Volcador
{
    public const string ArchivoDeVolcado = "demo.sql.gz";
    public const string ArchivoDeManifiesto = "manifiesto-demo.json";
    public const string VersionDelGenerador = "1.0.0";

    private static readonly JsonSerializerOptions Indentado = new() { WriteIndented = true };

    /// <summary>Opciones de §6.3; sin <c>CREATE USER</c> ni <c>GRANT</c> (los privilegios los da <c>migrar</c>).</summary>
    public static readonly string[] OpcionesDeMysqldump =
        ["--single-transaction", "--no-create-db", "--routines", "--triggers", "--set-gtid-purged=OFF", "--no-tablespaces"];

    /// <summary>Devuelve el código de salida: 0, 5 si la validación no se aprueba (violaciones, o verificar-datos en FALLA o sin módulos: no vuelca) o 4 si <c>mysqldump</c> falla.</summary>
    public static async Task<int> VolcarAsync(string cadenaDeAdministrador, string baseDemo, string migraciones, string salida, TextWriter errores, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(errores);
        var cadena = new MySqlConnectionStringBuilder(cadenaDeAdministrador) { Database = baseDemo }.ConnectionString;
        Directory.CreateDirectory(salida);
        return await VolcarAsync(cadenaDeAdministrador, baseDemo, migraciones, salida, errores, () => Validador.ValidarAsync(cadena, migraciones, salida, cancelacion), cancelacion);
    }

    /// <summary>Lo mismo con la validación dada: las pruebas comprueban con ella que no se vuelca sin aprobar (m3).</summary>
    public static async Task<int> VolcarAsync(
        string cadenaDeAdministrador, string baseDemo, string migraciones, string salida, TextWriter errores, Func<Task<InformeDeValidacion>> validar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(errores);
        ArgumentNullException.ThrowIfNull(validar);
        var cadena = new MySqlConnectionStringBuilder(cadenaDeAdministrador) { Database = baseDemo }.ConnectionString;
        Directory.CreateDirectory(salida);
        var informe = await validar();
        if (informe.MotivoDeRechazo is { } motivo)
        {
            await errores.WriteLineAsync(motivo + ": no se vuelca.");
            return CodigosDeSalida.Violaciones;
        }

        var volcado = Path.Combine(salida, ArchivoDeVolcado);
        if (!await MysqldumpAsync(cadenaDeAdministrador, baseDemo, volcado, cancelacion))
        {
            await errores.WriteLineAsync("mysqldump falló, o el usuario, la contraseña o el servidor de MySQL llevan comillas dobles o saltos de línea (cliente.cnf no los admite); no se escribió el manifiesto.");
            return CodigosDeSalida.FallaDeRuta;
        }

        var manifiesto = await ManifiestoAsync(cadena, migraciones, salida, informe, Sha256DeArchivo(volcado), cancelacion);
        await File.WriteAllTextAsync(Path.Combine(salida, ArchivoDeManifiesto), JsonSerializer.Serialize(manifiesto, Indentado), cancelacion);
        return CodigosDeSalida.Correcto;
    }

    /// <summary>
    /// El <c>cliente.cnf</c> de mysqldump (m5). En un archivo de opciones de MySQL la barra invertida es escape: se duplica. Una comilla doble o un
    /// salto de línea no tienen escape fiable: con ellos se devuelve nulo y no se vuelca (el mensaje lo da quien llama).
    /// </summary>
    public static string? OpcionesDeCliente(string usuario, string contrasena, string servidor, uint puerto)
    {
        string? Valor(string v) => v.IndexOfAny(['"', '\n', '\r']) >= 0 ? null : v.Replace("\\", "\\\\", StringComparison.Ordinal);
        return Valor(usuario) is { } u && Valor(contrasena) is { } c && Valor(servidor) is { } s
            ? string.Create(CultureInfo.InvariantCulture, $"[client]\nuser=\"{u}\"\npassword=\"{c}\"\nhost=\"{s}\"\nport={puerto}\n")
            : null;
    }

    private static async Task<bool> MysqldumpAsync(string cadenaDeAdministrador, string baseDemo, string destino, CancellationToken cancelacion)
    {
        var datos = new MySqlConnectionStringBuilder(cadenaDeAdministrador);
        var carpeta = Directory.CreateTempSubdirectory("demo-volcar-");
        var opciones = Path.Combine(carpeta.FullName, "cliente.cnf");
        try
        {
            var modo = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                modo.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            var contenido = OpcionesDeCliente(datos.UserID, datos.Password, datos.Server, datos.Port);
            if (contenido is null)
            {
                return false;
            }

            await using (var flujo = new FileStream(opciones, modo))
            await using (var texto = new StreamWriter(flujo, new UTF8Encoding(false)))
            {
                await texto.WriteAsync(contenido);
            }

            var inicio = new ProcessStartInfo(Environment.GetEnvironmentVariable("PLATAFORMA_DEMO_MYSQLDUMP") ?? "mysqldump")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            inicio.ArgumentList.Add("--defaults-extra-file=" + opciones);
            foreach (var o in OpcionesDeMysqldump)
            {
                inicio.ArgumentList.Add(o);
            }

            inicio.ArgumentList.Add(baseDemo);
            using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se pudo iniciar mysqldump.");
            var error = proceso.StandardError.ReadToEndAsync(cancelacion);
            await using (var archivo = File.Create(destino))
            await using (var gz = new GZipStream(archivo, CompressionLevel.SmallestSize))
            {
                await proceso.StandardOutput.BaseStream.CopyToAsync(gz, cancelacion);
            }

            await proceso.WaitForExitAsync(cancelacion);
            _ = await error;
            return proceso.ExitCode == 0;
        }
        finally
        {
            carpeta.Delete(true);
        }
    }

    public static string Sha256DeArchivo(string ruta)
    {
        using var flujo = File.OpenRead(ruta);
        return Convert.ToHexStringLower(SHA256.HashData(flujo));
    }

    /// <summary>
    /// La huella de una carpeta como <c>instalador/comun/huella.sh</c>: SHA-256 de las líneas <c>«sha256  ./ruta»</c> ordenadas por ruta en bytes
    /// (C), una por archivo y cada una con salto de línea, sin <c>HUELLA</c> ni <c>MANIFIESTO.sha256</c>.
    /// </summary>
    public static string HuellaDeCarpeta(string carpeta)
    {
        var raiz = Path.GetFullPath(carpeta);
        var rutas = Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories)
            .Where(r => Path.GetFileName(r) is not ("HUELLA" or "MANIFIESTO.sha256"))
            .Select(r => (Completa: r, Relativa: "./" + Path.GetRelativePath(raiz, r).Replace('\\', '/')))
            .OrderBy(r => Encoding.UTF8.GetBytes(r.Relativa), ComparadorDeBytes.Instancia);
        var lista = new StringBuilder();
        foreach (var (completa, relativa) in rutas)
        {
            lista.Append(Sha256DeArchivo(completa)).Append("  ").Append(relativa).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lista.ToString())));
    }

    private sealed class ComparadorDeBytes : IComparer<byte[]>
    {
        public static readonly ComparadorDeBytes Instancia = new();

        public int Compare(byte[]? x, byte[]? y) => x.AsSpan().SequenceCompareTo(y.AsSpan());
    }

    private static async Task<Dictionary<string, object?>> ManifiestoAsync(
        string cadena, string migraciones, string salida, InformeDeValidacion informe, string sha256, CancellationToken cancelacion)
    {
        var historial = await HistorialDeclarado.LeerDatosAsync(salida, cancelacion);
        var raiz = Directory.GetParent(Path.GetFullPath(migraciones).TrimEnd(Path.DirectorySeparatorChar, '/'))?.Parent;
        return new Dictionary<string, object?>
        {
            ["formato"] = 1,
            ["versionBackend"] = Version(typeof(Program).Assembly),
            ["versionFrontend"] = await VersionDelFrontendAsync(raiz, cancelacion),
            ["commit"] = Environment.GetEnvironmentVariable("PLATAFORMA_DEMO_COMMIT") ?? await CommitAsync(raiz, cancelacion),
            ["huellaMigraciones"] = HuellaDeCarpeta(migraciones),
            ["versionGenerador"] = VersionDelGenerador,
            ["generadoEn"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            ["historial"] = historial is null ? null : new { desde = historial.Desde, hasta = historial.Hasta, dias = historial.Dias, semilla = historial.Semilla },
            ["organizacion"] = new
            {
                nombre = Generador.NombreDeLaOrganizacion,
                razonSocial = Generador.RazonSocial,
                identificadorFiscal = Generador.RfcDePrueba,
                zonaHoraria = "America/Mexico_City",
                moneda = "MXN",
                preciosConImpuesto = true,
            },
            ["sucursal"] = new { codigo = Generador.CodigoDeSucursal, nombre = Generador.NombreDeLaSucursal },
            ["usuarios"] = await UsuariosAsync(cadena, cancelacion),
            ["conteos"] = await Historial.ConteosDelHistorial.LeerTodoAsync(cadena, cancelacion),
            ["catalogosSat"] = await CatalogosSatAsync(cadena, cancelacion),
            ["validacion"] = new { violaciones = informe.Violaciones, reglas = informe.TotalDeReglas },
            ["sha256Volcado"] = sha256,
        };
    }

    /// <summary>IT-471: la versión vigente de los catálogos del SAT dentro de la base (huella del ZIP cargado, fecha de publicación, filas y filas por catálogo).</summary>
    private static async Task<object?> CatalogosSatAsync(string cadena, CancellationToken cancelacion)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        await using (var comando = new MySqlCommand("SELECT LOWER(HEX(sha256)), DATE_FORMAT(publicado_en, '%Y-%m-%d'), filas FROM fis_catalogo_version WHERE estado = 'vigente'", conexion))
        {
            await using var lector = await comando.ExecuteReaderAsync(cancelacion);
            if (!await lector.ReadAsync(cancelacion))
            {
                return null;
            }

            var version = (Huella: lector.GetString(0), Publicado: lector.GetString(1), Filas: lector.GetInt32(2));
            await lector.CloseAsync();
            var porCatalogo = new SortedDictionary<string, int>(StringComparer.Ordinal);
            await using var consulta = new MySqlCommand(
                "SELECT v.catalogo, COUNT(*) FROM fis_catalogo_valor v JOIN fis_catalogo_version r ON r.id = v.version_id WHERE r.estado = 'vigente' GROUP BY v.catalogo", conexion);
            await using var filas = await consulta.ExecuteReaderAsync(cancelacion);
            while (await filas.ReadAsync(cancelacion))
            {
                porCatalogo[filas.GetString(0)] = filas.GetInt32(1);
            }

            return new { huellaDeLaVersion = version.Huella, publicadoEn = version.Publicado, filas = version.Filas, catalogos = porCatalogo };
        }
    }

    private static string Version(Assembly ensamblado) =>
        ensamblado.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? ensamblado.GetName().Version?.ToString() ?? "desconocida";

    private static async Task<string> VersionDelFrontendAsync(DirectoryInfo? raiz, CancellationToken cancelacion)
    {
        var paquete = raiz is null ? null : Path.Combine(raiz.FullName, "src", "frontend", "package.json");
        if (paquete is null || !File.Exists(paquete))
        {
            return "desconocida";
        }

        var json = JsonElement.Parse(await File.ReadAllTextAsync(paquete, cancelacion));
        return json.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "desconocida";
    }

    private static async Task<string> CommitAsync(DirectoryInfo? raiz, CancellationToken cancelacion)
    {
        if (raiz is null)
        {
            return "desconocido";
        }

        try
        {
            var inicio = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = raiz.FullName };
            inicio.ArgumentList.Add("rev-parse");
            inicio.ArgumentList.Add("HEAD");
            using var proceso = Process.Start(inicio);
            if (proceso is null)
            {
                return "desconocido";
            }

            var texto = (await proceso.StandardOutput.ReadToEndAsync(cancelacion)).Trim();
            await proceso.WaitForExitAsync(cancelacion);
            return proceso.ExitCode == 0 && texto.Length == 40 ? texto : "desconocido";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "desconocido";
        }
    }

    private static async Task<List<object>> UsuariosAsync(string cadena, CancellationToken cancelacion)
    {
        var usuarios = new List<object>();
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);
        await using var comando = new MySqlCommand(
            "SELECT u.nombre_acceso, u.nombre, MIN(r.nombre), u.estado FROM core_usuario u LEFT JOIN core_asignacion_rol a ON a.usuario_id = u.id " +
            "LEFT JOIN core_rol r ON r.id = a.rol_id GROUP BY u.id, u.nombre_acceso, u.nombre, u.estado ORDER BY u.nombre_acceso", conexion);
        await using var lector = await comando.ExecuteReaderAsync(cancelacion);
        while (await lector.ReadAsync(cancelacion))
        {
            usuarios.Add(new { nombreAcceso = lector.GetString(0), nombre = lector.GetString(1), rol = lector.IsDBNull(2) ? null : lector.GetString(2), activo = lector.GetString(3) == "activo" });
        }

        return usuarios;
    }
}
