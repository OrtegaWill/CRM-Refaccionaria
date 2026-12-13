using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Los códigos de salida del generador (SPEC-DEMO-001 §6.1).</summary>
public static class CodigosDeSalida
{
    public const int Correcto = 0;
    public const int UsoIncorrecto = 2;
    public const int Proteccion = 3;
    public const int FallaDeRuta = 4;
    public const int Violaciones = 5;
}

/// <summary>
/// El mandato <c>generar</c> (SPEC-DEMO-001 §6.1). D1: <c>--solo-maestros</c>. Levanta el servidor real en proceso, activa la PC del generador con
/// el mecanismo vigente y carga configuración, catálogos y datos maestros por rutas reales, con el reloj en el día 0.
/// </summary>
public sealed class Generador(
    Opciones opciones, string cadenaDeAdministrador, TextWriter salida, TextWriter errores, IReadOnlyDictionary<string, string?>? entorno = null)
{
    /// <summary>Variable que declara, como <c>servidor:puerto</c>, un MySQL no local admitido (m10). Sin ella solo vale un servidor local.</summary>
    public const string VariableDeServidorDeclarado = "PLATAFORMA_DEMO_MYSQL_SERVIDOR";

    private static readonly JsonSerializerOptions Indentado = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions IndentadoWeb = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public const string RfcDePrueba = "XAXX010101000";
    public const string NombreDeLaOrganizacion = "Refacciones Diésel del Altiplano";
    public const string RazonSocial = "Refacciones y Servicio Diésel del Altiplano S.A. de C.V.";
    public const string NombreDeLaSucursal = "Matriz Carretera Norte";
    public const string CodigoDeSucursal = "S1";
    public const string AdminNombreAcceso = "demo.admin";
    public const string NombreDelGenerador = "PC GENERADORA";

    /// <summary>Los secretos de la última corrida, solo para que las pruebas comprueben que no salieron (CP-DEMO-105).</summary>
    public Secretos? SecretosDeLaCorrida { get; private set; }

    /// <summary>Solo pruebas (m6): corta la corrida tras esa venta de ese día, a media jornada, para probar la reanudación.</summary>
    public (int Dia, int Venta)? InterrupcionDePrueba { get; init; }

    public async Task<int> EjecutarAsync(CancellationToken cancelacion = default)
    {
        // R6: protección contra producción, antes de tocar nada.
        if (!opciones.Base.StartsWith(Opciones.PrefijoDeBase, StringComparison.Ordinal) || !NombreValido(opciones.Base))
        {
            await errores.WriteLineAsync($"La base «{opciones.Base}» no empieza con «{Opciones.PrefijoDeBase}»: el generador se niega (R6).");
            return CodigosDeSalida.Proteccion;
        }

        // R6: una variable Plataforma__* del entorno (cadena de migrar, enlace con la central, llave, terminal de desarrollo…) se sumaría a la configuración del
        // servidor en proceso y se saltaría la guarda del prefijo. El generador solo admite la cadena de PLATAFORMA_DEMO_MYSQL.
        var variables = VariablesDePlataforma(entorno ?? EntornoDelProceso());
        if (variables.Count > 0)
        {
            await errores.WriteLineAsync("Hay variables de entorno Plataforma__* (" + string.Join(", ", variables) + "): el generador se niega para que no cambien el servidor en proceso (R6). Quítelas y repita.");
            return CodigosDeSalida.Proteccion;
        }

        // m10: solo un MySQL local o el declarado explícitamente en PLATAFORMA_DEMO_MYSQL_SERVIDOR.
        var entornoActual = entorno ?? EntornoDelProceso();
        if (Protecciones.ServidorNoPermitido(cadenaDeAdministrador, entornoActual.GetValueOrDefault(VariableDeServidorDeclarado)) is { } rechazo)
        {
            await errores.WriteLineAsync(rechazo);
            return CodigosDeSalida.Proteccion;
        }

        var cadena = new MySqlConnectionStringBuilder(cadenaDeAdministrador) { Database = opciones.Base }.ConnectionString;
        var estado = await EstadoDeLaBaseAsync(cadena, cancelacion);
        if (estado == EstadoDeBase.Ajena)
        {
            await errores.WriteLineAsync($"La base «{opciones.Base}» no está vacía ni es una base DEMO: el generador se niega y no cambia nada (R6).");
            return CodigosDeSalida.Proteccion;
        }

        // Una base DEMO con datos se reanuda (D2): los pasos son deterministas y repiten sus claves de idempotencia, así que lo ya hecho se devuelve sin duplicarse.
        Directory.CreateDirectory(opciones.Salida);
        var secretos = new Secretos();
        SecretosDeLaCorrida = secretos;
        using var registro = new RegistroDeGeneracion(Path.Combine(opciones.Salida, "generacion.log"), secretos);
        var zona = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");
        var inicio = new DateTimeOffset(opciones.Dia0.ToDateTime(new TimeOnly(8, 0)), zona.GetUtcOffset(opciones.Dia0.ToDateTime(new TimeOnly(8, 0)))).ToUniversalTime();
        var reloj = new RelojDeGeneracion(inicio);
        var migraciones = opciones.Migraciones ?? Environment.GetEnvironmentVariable("PLATAFORMA_DEMO_MIGRACIONES") ?? BuscarMigraciones();
        if (migraciones is null || !Directory.Exists(migraciones))
        {
            await errores.WriteLineAsync("No se encontró la carpeta database/migrations; indíquela con --migraciones o PLATAFORMA_DEMO_MIGRACIONES.");
            return CodigosDeSalida.UsoIncorrecto;
        }

        try
        {
            await using var anfitrion = new AnfitrionDeGeneracion(cadena, migraciones, reloj);
            var http = anfitrion.CreateClient();
            var api = new ClienteDeApi(http, reloj, registro, secretos, opciones.Semilla);
            var contexto = new ContextoDeGeneracion(opciones, anfitrion.Services, api, reloj, registro, secretos) { Cadena = cadena, Volumen = Volumen.Leer(opciones.Volumen), InterrupcionDePrueba = InterrupcionDePrueba };
            registro.Escribir("anfitrion", "arranque", "ok", 0, AnfitrionDeGeneracion.Entorno);

            var salud = await api.EnviarAsync(HttpMethod.Get, "anfitrion.salud", "/core/salud");
            _ = salud;
            // IT-471: los catálogos del SAT van dentro de la base, con el mismo cargador del instalador, tras las migraciones y antes de cualquier dato.
            var zipDeCatalogos = CatalogosSatDeLaDemo.Localizar(opciones.Catalogos, (entorno ?? EntornoDelProceso()).GetValueOrDefault(CatalogosSatDeLaDemo.VariableDeRuta), migraciones)
                ?? throw new CatalogosSatNoCargadosException("No se pudo ubicar el ZIP de catálogos del SAT.");
            var carga = await CatalogosSatDeLaDemo.CargarAsync(anfitrion.Services, zipDeCatalogos, cancelacion);
            registro.Escribir("catalogos-sat", "carga", carga.SinCambios ? "sin-cambios" : "ok", 0, carga.Filas.ToString(CultureInfo.InvariantCulture) + " filas");
            // IT-588: la marca tipo=demo, con el servicio del comando marca-instalacion (excepción R1 a); es lo que distingue la base, no los nombres.
            await MarcaDeLaDemo.FijarAsync(anfitrion.Services, cancelacion);
            await PreparacionDeSesion.PrepararAsync(contexto, cancelacion);
            await Maestros.CargarAsync(contexto, cancelacion);
            var rechazos = Path.Combine(opciones.Salida, "rechazos-esperados.json");
            if (!opciones.SoloMaestros)
            {
                var escenarios = await Historial.Historia.GenerarAsync(contexto, cancelacion);
                await Validacion.HistorialDeclarado.EscribirAsync(opciones.Salida, opciones, cancelacion);
                if (escenarios.Count > 0)
                {
                    await File.WriteAllTextAsync(rechazos, JsonSerializer.Serialize(escenarios, IndentadoWeb), cancelacion);
                }
            }

            await PreparacionDeSesion.TerminarAsync(contexto, cancelacion);
            await File.WriteAllTextAsync(Path.Combine(opciones.Salida, "conteos.json"), JsonSerializer.Serialize(await Historial.ConteosDelHistorial.LeerTodoAsync(cadena, cancelacion), Indentado), cancelacion);
            if (!File.Exists(rechazos))
            {
                await File.WriteAllTextAsync(rechazos, "[]", cancelacion);
            }
            await salida.WriteLineAsync(opciones.SoloMaestros ? "Generación de datos maestros terminada." : "Generación del historial terminada.");
            return CodigosDeSalida.Correcto;
        }
        catch (CatalogosSatNoCargadosException ex)
        {
            await errores.WriteLineAsync(ex.Message);
            return CodigosDeSalida.FallaDeRuta;
        }
        catch (FallaDeRutaException ex)
        {
            await errores.WriteLineAsync(ex.Message);
            return CodigosDeSalida.FallaDeRuta;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Solo el tipo: ni la traza ni el mensaje (podrían llevar cadenas de conexión o secretos).
            await errores.WriteLineAsync($"Falla inesperada ({ex.GetType().Name}); consulte generacion.log.");
            return CodigosDeSalida.FallaDeRuta;
        }
    }

    /// <summary>
    /// Los nombres (nunca los valores) de las variables de entorno que configuran la plataforma: <c>Plataforma__*</c>, con o sin los prefijos
    /// <c>DOTNET_</c> y <c>ASPNETCORE_</c> que el host de ASP.NET también lee, sin distinguir mayúsculas.
    /// </summary>
    public static List<string> VariablesDePlataforma(IReadOnlyDictionary<string, string?> entorno)
    {
        ArgumentNullException.ThrowIfNull(entorno);
        static string SinPrefijo(string nombre) =>
            nombre.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ? nombre[7..]
            : nombre.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase) ? nombre[11..]
            : nombre;
        return [.. entorno.Keys.Where(k => SinPrefijo(k).StartsWith("Plataforma__", StringComparison.OrdinalIgnoreCase) || SinPrefijo(k).StartsWith("Plataforma:", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];
    }

    /// <summary>El nombre exacto de una PC del generador: <c>GENERADOR DEMO</c> o <c>GENERADOR DEMO &lt;n&gt;</c>, no cualquiera que empiece igual.</summary>
    public static bool EsPcDelGenerador(string? nombre) =>
        nombre is not null && System.Text.RegularExpressions.Regex.IsMatch(nombre, "^" + NombreDelGenerador + "( [0-9]+)?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    internal static Dictionary<string, string?> EntornoDelProceso() =>
        Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string?)e.Value, StringComparer.Ordinal);

    private static bool NombreValido(string nombre) => nombre.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

    private enum EstadoDeBase { Vacia, DemoConDatos, Ajena }

    private static async Task<EstadoDeBase> EstadoDeLaBaseAsync(string cadena, CancellationToken cancelacion)
    {
        await using var conexion = new MySqlConnection(cadena);
        try
        {
            await conexion.OpenAsync(cancelacion);
        }
        catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.UnknownDatabase)
        {
            return EstadoDeBase.Vacia;
        }

        async Task<long> Escalar(string sql)
        {
            await using var comando = new MySqlCommand(sql, conexion);
            return Convert.ToInt64(await comando.ExecuteScalarAsync(cancelacion), CultureInfo.InvariantCulture);
        }

        var tablas = await Escalar("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()");
        if (tablas == 0)
        {
            return EstadoDeBase.Vacia;
        }

        if (await Escalar("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'core_organizacion'") == 0)
        {
            return EstadoDeBase.Ajena;
        }

        // IT-588 (DEC-270): la base es de la demostración por su marca (core_instalacion_marca tipo=demo, la que el generador fija al empezar), no por
        // el texto de los nombres.
        var hayTablaDeMarca = await Escalar("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'core_instalacion_marca'") == 1;
        var marcasDeTipo = hayTablaDeMarca ? await Escalar("SELECT COUNT(*) FROM core_instalacion_marca WHERE clave = 'tipo'") : 0;
        var esDemo = hayTablaDeMarca && await Escalar("SELECT COUNT(*) FROM core_instalacion_marca WHERE clave = 'tipo' AND valor = 'demo'") == 1;

        var organizaciones = await Escalar("SELECT COUNT(*) FROM core_organizacion");
        if (organizaciones == 0)
        {
            // Migrada y sin organizaciones: vacía solo si no trae otra marca; una marca distinta de demo (p. ej. productiva) no se reescribe (R6).
            return marcasDeTipo == 0 || esDemo ? EstadoDeBase.Vacia : EstadoDeBase.Ajena;
        }

        return esDemo ? EstadoDeBase.DemoConDatos : EstadoDeBase.Ajena;
    }

    public static string? BuscarMigraciones()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            var candidata = Path.Combine(directorio.FullName, "database", "migrations");
            if (Directory.Exists(candidata) && File.Exists(Path.Combine(directorio.FullName, "src", "backend", "Plataforma.sln")))
            {
                return candidata;
            }

            directorio = directorio.Parent;
        }

        return null;
    }
}

/// <summary>Lo que comparten los pasos de la generación.</summary>
public sealed class ContextoDeGeneracion(Opciones opciones, IServiceProvider servicios, ClienteDeApi api, RelojDeGeneracion reloj, RegistroDeGeneracion registro, Secretos secretos)
{
    public Opciones Opciones { get; } = opciones;

    public IServiceProvider Servicios { get; } = servicios;

    public ClienteDeApi Api { get; } = api;

    public RelojDeGeneracion Reloj { get; } = reloj;

    public RegistroDeGeneracion Registro { get; } = registro;

    public Secretos Secretos { get; } = secretos;

    /// <summary>Identificadores que los pasos se pasan entre sí (almacenes, lista de precios, PCs…).</summary>
    public Dictionary<string, Guid> Ids { get; } = new(StringComparer.Ordinal);

    /// <summary>Contraseñas temporales de los usuarios creados en esta corrida; solo memoria (D2 abre sesiones con ellas).</summary>
    public Dictionary<string, string> TemporalesDeUsuarios { get; } = new(StringComparer.Ordinal);

    /// <summary>Los productos creados o encontrados, con lo que INV necesita para sus mínimos y la existencia inicial.</summary>
    public List<ProductoDemo> Productos { get; } = [];

    /// <summary>IT-588: la clave de producto del SAT de cada concepto (producto o servicio) y la de su unidad, para dejarlos facturables (FIS).</summary>
    public Dictionary<Guid, string> ClavesSatDeConceptos { get; } = [];

    /// <summary>IT-588: las unidades de CAT por clave (<c>PZA</c>, <c>JGO</c>…) con su clave de unidad del SAT.</summary>
    public Dictionary<string, (Guid Id, string ClaveSat)> Unidades { get; } = new(StringComparer.Ordinal);

    /// <summary>IT-588: las descripciones de los productos, para los textos del catálogo vehicular.</summary>
    public Dictionary<Guid, string> NombresDeProductos { get; } = [];

    public Volumen Volumen { get; set; } = Volumen.Propuesta;

    public SortedDictionary<string, int> Conteos { get; } = new(StringComparer.Ordinal);

    /// <summary>Solo pruebas: ver <see cref="Generador.InterrupcionDePrueba"/>.</summary>
    public (int Dia, int Venta)? InterrupcionDePrueba { get; init; }

    /// <summary>La sesión del administrador sobre la PC activada del generador.</summary>
    public SesionDeApi Admin { get; set; } = null!;

    /// <summary>La cadena de la base DEMO; solo para lecturas (R1 prohíbe escribir por SQL).</summary>
    public string Cadena { get; set; } = string.Empty;

    public Guid OrganizacionId { get; set; }

    public Guid EmpresaId { get; set; }

    public Guid SucursalId { get; set; }

    /// <summary>Contraseña aleatoria de 8 caracteres (la política de DEC-085 admite de 4 a 8, sin exigir símbolos); solo en memoria.</summary>
    public string ContrasenaAleatoria()
    {
        const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";
        var contrasena = Secretos.Agregar(RandomNumberGenerator.GetString(alfabeto, 8));
        PrimeraContrasenaAleatoria ??= contrasena;
        return contrasena;
    }

    /// <summary>
    /// La primera contraseña aleatoria de la corrida: la del administrador, que <see cref="PreparacionDeSesion"/> pide antes que nadie al cambiar su temporal.
    /// El historial la usa para volver a entrar como administrador cuando su sesión vence con el reloj de generación. Solo en memoria.
    /// </summary>
    public string? PrimeraContrasenaAleatoria { get; private set; }

    public void Contar(string concepto, int cantidad = 1) =>
        Conteos[concepto] = Conteos.GetValueOrDefault(concepto) + cantidad;
}

/// <summary>Un producto DEMO y su plan de existencias: mínimo, existencia inicial (cero si está agotado) y almacén de la existencia.</summary>
public sealed record ProductoDemo(int Indice, Guid Id, string Codigo, decimal Costo, decimal PrecioMostrador, decimal Minimo, decimal Existencia, string Almacen, bool Inactivo);
