using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Herramientas.GeneradorDemo;
using Plataforma.Herramientas.PreparadorDemo.Preparacion;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Herramientas.PreparadorDemo.Pruebas;

/// <summary>Una base DEMO real con los usuarios de D1 (generador, solo maestros) y su manifiesto (§6.2), compartida por las pruebas del preparador.</summary>
public sealed class BaseDemoGenerada : IAsyncLifetime
{
    /// <summary>
    /// Los usuarios de <c>docs/Demo-BD/usuarios-y-accesos.md</c> (IT-718, D1): nombre de acceso real (inicial y primer apellido), rol y si están activos; con los
    /// cuatro mecánicos del taller (§2 bis). <c>tespinoza</c> está desactivado.
    /// </summary>
    public static readonly (string Nombre, string Rol, bool Activo)[] Usuarios =
    [
        ("relizondo", "Administrador de empresa", true), ("lmendez", "Gerente de sucursal", true), ("druiz", "Cajero", true),
        ("mtorres", "Cajero", true), ("jnavarro", "Vendedor", true), ("bramirez", "Almacenista", true),
        ("caguilar", "Comprador", true), ("scastaneda", "Administrativo", true), ("esalinas", "Asesor de servicio", true),
        ("arosales", "Jefe de taller", true), ("phernandez", "Mecánico", true), ("jdominguez", "Mecánico", true),
        ("acisneros", "Mecánico", true), ("rocampo", "Mecánico", true), ("tespinoza", "Vendedor", false),
    ];

    public MySqlDeLasPruebas MySql { get; } = new();

    public string Base { get; private set; } = string.Empty;

    public string Carpeta { get; private set; } = string.Empty;

    public string Manifiesto => Path.Combine(Carpeta, "manifiesto-demo.json");

    public string Migraciones { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await MySql.InitializeAsync();
        Base = await MySql.CrearBaseAsync("prep");
        Carpeta = Directory.CreateTempSubdirectory("demo-prep-").FullName;
        Migraciones = BuscarMigraciones();
        using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var opciones = new Opciones(Base, 1, 75, new DateOnly(2026, 12, 8), "propuesta", Path.Combine(Carpeta, "generacion"), true, Migraciones);
        var codigo = await new Generador(opciones, MySql.Cadena, new StringWriter(), new StringWriter()).EjecutarAsync(limite.Token);
        Assert.Equal(CodigosDeSalida.Correcto, codigo);
        EscribirManifiesto(Manifiesto, Generador.NombreDeLaOrganizacion);
    }

    public static void EscribirManifiesto(string archivo, string organizacion, IEnumerable<(string Nombre, string Rol, bool Activo)>? usuarios = null) =>
        File.WriteAllText(archivo, JsonSerializer.Serialize(new
        {
            formato = 1,
            huellaMigraciones = "prueba",
            organizacion = new { nombre = organizacion, razonSocial = Generador.RazonSocial, identificadorFiscal = Generador.RfcDePrueba, zonaHoraria = "America/Mexico_City", moneda = "MXN", preciosConImpuesto = true },
            sucursal = new { codigo = Generador.CodigoDeSucursal, nombre = Generador.NombreDeLaSucursal },
            usuarios = (usuarios ?? Usuarios).Select(u => new { nombreAcceso = u.Nombre, nombre = u.Nombre, rol = u.Rol, activo = u.Activo }),
        }));

    private static string BuscarMigraciones()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidata = Path.Combine(d.FullName, "database", "migrations");
            if (Directory.Exists(candidata))
            {
                return candidata;
            }
        }

        throw new InvalidOperationException("No se encontró database/migrations.");
    }

    public async Task DisposeAsync()
    {
        await MySql.DisposeAsync();
        Directory.Delete(Carpeta, true);
    }
}

/// <summary>Una corrida del preparador en proceso, con las variables en el ENTORNO REAL del proceso y la consola capturada.</summary>
internal sealed record Corrida(int Codigo, string Salida, string Errores, string Consola, Dictionary<string, string> Temporales);

[CollectionDefinition("PreparadorDemo", DisableParallelization = true)]
public sealed class ColeccionDelPreparador;

[Collection("PreparadorDemo")]
public sealed class PreparadorPruebas(BaseDemoGenerada g) : IClassFixture<BaseDemoGenerada>
{
    private static readonly SemaphoreSlim Consola = new(1, 1);

    private Dictionary<string, string?> EntornoDelServicio(string? baseDeDatos = null) => new(StringComparer.Ordinal)
    {
        ["Plataforma__BaseDatos__CadenaConexion"] = g.MySql.CadenaDe(baseDeDatos ?? g.Base),
        ["Plataforma__Migraciones__Ruta"] = g.Migraciones,
        ["Plataforma__Migraciones__EjecutarAlArrancar"] = "false",
    };

    private async Task<Corrida> PrepararAsync(IReadOnlyDictionary<string, string?> entorno, string[]? args = null)
    {
        args ??= ["preparar", "--manifiesto", g.Manifiesto];
        var anteriores = entorno.Keys.ToDictionary(k => k, Environment.GetEnvironmentVariable, StringComparer.Ordinal);
        var salida = new StringWriter();
        var errores = new StringWriter();
        var consola = new StringWriter();
        await Consola.WaitAsync();
        var (outOriginal, errOriginal) = (Console.Out, Console.Error);
        try
        {
            foreach (var (k, v) in entorno)
            {
                Environment.SetEnvironmentVariable(k, v);
            }

            Console.SetOut(consola);
            Console.SetError(consola);
            using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var codigo = await Preparador.EjecutarAsync(args, salida, errores, limite.Token);
            var temporales = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var fila in salida.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1))
            {
                var partes = fila.Split(" · ");
                temporales[partes[0]] = partes[2];
            }

            return new Corrida(codigo, salida.ToString(), errores.ToString(), consola.ToString(), temporales);
        }
        finally
        {
            Console.SetOut(outOriginal);
            Console.SetError(errOriginal);
            foreach (var (k, v) in anteriores)
            {
                Environment.SetEnvironmentVariable(k, v);
            }

            Consola.Release();
        }
    }

    /// <summary>Huella de las contraseñas y sesiones: si no cambia, el preparador no tocó la base.</summary>
    private Task<long> HuellaAsync() =>
        g.MySql.EscalarAsync(g.Base, "SELECT CRC32(CONCAT((SELECT GROUP_CONCAT(resumen_contrasena, debe_cambiar_contrasena ORDER BY nombre_acceso) FROM core_usuario), '|', (SELECT COUNT(*) FROM core_sesion)))");

    [Fact(Timeout = 280_000)]
    public async Task CP_DEMO_305_Un_usuario_entra_con_su_temporal_la_cambia_y_la_temporal_ya_no_sirve()
    {
        var primera = await PrepararAsync(EntornoDelServicio());
        Assert.True(primera.Codigo == Preparador.Correcto, primera.Errores);
        var segunda = await PrepararAsync(EntornoDelServicio()); // repetir es seguro: temporales nuevas
        Assert.Equal(Preparador.Correcto, segunda.Codigo);

        // La tabla: encabezado y una fila por usuario activo, en el orden del manifiesto; el desactivado no aparece.
        var lineas = segunda.Salida.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(Preparador.Encabezado, lineas[0]);
        Assert.Equal(BaseDemoGenerada.Usuarios.Where(u => u.Activo).Select(u => $"{u.Nombre} · {u.Rol}"), lineas.Skip(1).Select(l => string.Join(" · ", l.Split(" · ")[..2])));
        Assert.DoesNotContain("tespinoza", segunda.Salida, StringComparison.Ordinal);
        Assert.Equal(14, segunda.Temporales.Values.Distinct().Count());
        Assert.All(segunda.Temporales, t => Assert.NotEqual(primera.Temporales[t.Key], t.Value));
        Assert.Equal(14, await g.MySql.EscalarAsync(g.Base, "SELECT COUNT(*) FROM core_usuario WHERE debe_cambiar_contrasena = 1 AND estado = 'activo'"));

        using var sesion = await SesionDePruebaAsync();
        var anterior = await sesion.EntrarAsync("druiz", primera.Temporales["druiz"]);
        Assert.Equal(HttpStatusCode.Unauthorized, anterior.Estado); // la temporal de la corrida anterior ya no sirve

        var temporal = segunda.Temporales["druiz"];
        var entrada = await sesion.EntrarAsync("druiz", temporal);
        Assert.Equal(HttpStatusCode.OK, entrada.Estado);
        Assert.True(entrada.DebeCambiar, "la temporal obliga a cambiar la contraseña");
        const string nueva = "Nv7q";
        var cambio = await sesion.Api.EnviarAsync(HttpMethod.Post, "cambio", "/core/sesiones/contrasena", new { contrasenaActual = temporal, contrasenaNueva = nueva }, entrada.Sesion, exigirExito: false);
        Assert.True(cambio.Correcta, cambio.Texto);

        var conLaNueva = await sesion.EntrarAsync("druiz", nueva);
        Assert.Equal(HttpStatusCode.OK, conLaNueva.Estado);
        Assert.False(conLaNueva.DebeCambiar);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sesion.EntrarAsync("druiz", temporal)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_DEMO_305_M9_Las_temporales_solo_salen_por_la_salida_estandar()
    {
        var inicio = DateTime.UtcNow.AddSeconds(-1);
        using var ajeno = ArchivoAjenoIlegible();
        var corrida = await PrepararAsync(EntornoDelServicio());
        Assert.Equal(Preparador.Correcto, corrida.Codigo);
        Assert.Equal(14, corrida.Temporales.Count);
        foreach (var temporal in corrida.Temporales.Values)
        {
            Assert.DoesNotContain(temporal, corrida.Errores, StringComparison.Ordinal);
            Assert.DoesNotContain(temporal, corrida.Consola, StringComparison.Ordinal); // el registro del anfitrión
        }

        // Ningún archivo escrito durante la corrida (carpeta del ejecutable, la del manifiesto y la temporal) las contiene.
        var carpetas = new[] { (AppContext.BaseDirectory, SearchOption.AllDirectories), (g.Carpeta, SearchOption.AllDirectories), (Path.GetTempPath(), SearchOption.TopDirectoryOnly) };
        foreach (var (carpeta, alcance) in carpetas)
        {
            // La temporal del sistema es compartida: ahí hay archivos de otros procesos que no se pueden abrir o que desaparecen.
            var compartida = alcance == SearchOption.TopDirectoryOnly;
            foreach (var archivo in Directory.EnumerateFiles(carpeta, "*", new EnumerationOptions { RecurseSubdirectories = !compartida, IgnoreInaccessible = true }))
            {
                string texto;
                try
                {
                    var info = new FileInfo(archivo);
                    // Un archivo vacío no contiene nada (y abrir una tubería de otro proceso dejaría la prueba colgada).
                    if (info.LastWriteTimeUtc < inicio || info.Length is 0 or > 4_000_000)
                    {
                        continue;
                    }

                    texto = File.ReadAllText(archivo);
                }
                catch (IOException)
                {
                    continue;
                }
                catch (UnauthorizedAccessException) when (compartida)
                {
                    continue; // lo que escribe esta corrida es de este usuario y se puede leer: este es de otro
                }

                Assert.All(corrida.Temporales.Values, t => Assert.DoesNotContain(t, texto, StringComparison.Ordinal));
            }
        }
    }

    /// <summary>Simula en la temporal compartida un archivo reciente de otro proceso, sin permiso de lectura.</summary>
    private static FileStream ArchivoAjenoIlegible()
    {
        var ruta = Path.Combine(Path.GetTempPath(), "ajeno-" + Guid.NewGuid().ToString("N"));
        var archivo = new FileStream(ruta, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose);
        archivo.Write("ajeno"u8);
        archivo.Flush();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(ruta, UnixFileMode.None); // en Windows basta con FileShare.None
        }

        return archivo;
    }

    [Theory(Timeout = 120_000)]
    [InlineData("Plataforma__BaseDatos__CadenaConexionMigrar")]
    [InlineData("Plataforma__Dispositivo__Desarrollo__Token")]
    [InlineData("DOTNET_Plataforma__BaseDatos__CadenaConexion")]
    [InlineData("ASPNETCORE_PLATAFORMA__Sincronizacion__Enlace__Url")]
    [InlineData("plataforma__basedatos__cadenaconexion")]
    [InlineData("Plataforma:BaseDatos:CadenaConexion")]
    public async Task R6_Una_variable_de_la_plataforma_que_el_instalador_no_escribe_se_niega_sin_cambiar_nada(string variable)
    {
        var antes = await HuellaAsync();
        var entorno = EntornoDelServicio();
        entorno[variable] = "Server=127.0.0.1;Database=pl_produccion";
        var corrida = await PrepararAsync(entorno);
        Assert.Equal(Preparador.Proteccion, corrida.Codigo);
        Assert.Contains(variable, corrida.Errores, StringComparison.Ordinal);
        Assert.DoesNotContain("pl_produccion", corrida.Errores, StringComparison.Ordinal); // el nombre, nunca el valor
        Assert.Equal(string.Empty, corrida.Salida);
        Assert.Equal(antes, await HuellaAsync());
    }

    [Theory(Timeout = 120_000)]
    [InlineData("pl_produccion")]
    [InlineData("plataforma")]
    [InlineData("Demo_mayusculas")]
    [InlineData("demo_")]
    public async Task M7_Una_base_sin_prefijo_demo_se_niega_sin_cambiar_nada(string baseDeDatos)
    {
        var antes = await HuellaAsync();
        var corrida = await PrepararAsync(EntornoDelServicio(baseDeDatos));
        Assert.Equal(Preparador.Proteccion, corrida.Codigo);
        Assert.Contains("no empieza con «demo_»", corrida.Errores, StringComparison.Ordinal);
        Assert.Equal(string.Empty, corrida.Salida);
        Assert.Equal(antes, await HuellaAsync());
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_588_M3_Una_base_sin_la_marca_tipo_demo_se_niega_sin_cambiar_nada()
    {
        var antes = await HuellaAsync();
        await g.MySql.EjecutarAsync($"UPDATE `{g.Base}`.core_instalacion_marca SET valor = 'productiva' WHERE clave = 'tipo'");
        try
        {
            var corrida = await PrepararAsync(EntornoDelServicio());
            Assert.Equal(Preparador.Proteccion, corrida.Codigo);
            Assert.Contains("tipo=demo", corrida.Errores, StringComparison.Ordinal);
            Assert.Equal(string.Empty, corrida.Salida);
            Assert.Equal(antes, await HuellaAsync());
        }
        finally
        {
            await g.MySql.EjecutarAsync($"UPDATE `{g.Base}`.core_instalacion_marca SET valor = 'demo' WHERE clave = 'tipo'");
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task R6_Un_manifiesto_de_otra_organizacion_se_niega_sin_cambiar_nada()
    {
        var antes = await HuellaAsync();
        var otro = Path.Combine(g.Carpeta, "otro-manifiesto.json");
        BaseDemoGenerada.EscribirManifiesto(otro, "DEMO Otra Organización");
        var corrida = await PrepararAsync(EntornoDelServicio(), ["preparar", "--manifiesto", otro]);
        Assert.Equal(Preparador.Proteccion, corrida.Codigo);
        Assert.Contains("no coincide", corrida.Errores, StringComparison.Ordinal);
        Assert.Equal(string.Empty, corrida.Salida);
        Assert.Equal(antes, await HuellaAsync());
    }

    [Theory(Timeout = 60_000)]
    [InlineData]
    [InlineData("preparar")]
    [InlineData("preparar", "--manifiesto")]
    [InlineData("generar", "--manifiesto", "x.json")]
    [InlineData("preparar", "--manifiesto", "/no/existe/manifiesto-demo.json")]
    public async Task Uso_incorrecto_devuelve_2(params string[] args)
    {
        var corrida = await PrepararAsync(EntornoDelServicio(), args);
        Assert.Equal(Preparador.UsoIncorrecto, corrida.Codigo);
        Assert.Equal(string.Empty, corrida.Salida);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("tespinoza", null)] // desactivado en la base
    [InlineData("bramirez", "bloqueado")]
    public async Task R6_Un_usuario_activo_en_el_manifiesto_pero_no_en_la_base_se_niega_sin_cambiar_nada(string usuario, string? estadoEnLaBase)
    {
        if (estadoEnLaBase is not null)
        {
            await g.MySql.EjecutarAsync($"UPDATE `{g.Base}`.core_usuario SET estado = '{estadoEnLaBase}' WHERE nombre_acceso = '{usuario}'");
        }

        try
        {
            var antes = await HuellaAsync();
            var manifiesto = Path.Combine(g.Carpeta, "manifiesto-" + usuario + ".json");
            // El usuario de la prueba, activo en el manifiesto, va al final para que, sin la guarda, los anteriores sí cambiarían.
            BaseDemoGenerada.EscribirManifiesto(manifiesto, Generador.NombreDeLaOrganizacion,
                [.. BaseDemoGenerada.Usuarios.Where(u => u.Nombre != usuario).Select(u => (u.Nombre, u.Rol, u.Activo)), (usuario, "Vendedor", true)]);
            var corrida = await PrepararAsync(EntornoDelServicio(), ["preparar", "--manifiesto", manifiesto]);
            Assert.Equal(Preparador.Proteccion, corrida.Codigo);
            Assert.Contains($"{usuario} del manifiesto no está activo", corrida.Errores, StringComparison.Ordinal);
            Assert.Equal(string.Empty, corrida.Salida);
            Assert.Equal(antes, await HuellaAsync());
        }
        finally
        {
            if (estadoEnLaBase is not null)
            {
                await g.MySql.EjecutarAsync($"UPDATE `{g.Base}`.core_usuario SET estado = 'activo' WHERE nombre_acceso = '{usuario}'");
            }
        }
    }

    [Fact]
    public void R6_La_configuracion_solo_lleva_las_variables_permitidas_y_las_claves_fijas()
    {
        var builder = new Microsoft.Extensions.Configuration.ConfigurationBuilder();
        // Lo que traería otra fuente (un appsettings junto al ejecutable): no debe sobrevivir.
        Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(builder, new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = "Server=otro;Database=pl_produccion",
            ["Plataforma:Fiscal:CfdiExpress:Activo"] = "true",
            ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = "11111111-1111-1111-1111-111111111111",
            ["Plataforma:Otra:Clave"] = "x",
        });
        Preparador.Configurar(builder, new Dictionary<string, string?>
        {
            ["Plataforma__BaseDatos__CadenaConexion"] = "Server=127.0.0.1;Database=demo_x",
            ["Plataforma__Web__Ruta"] = "/opt/plataforma-demo/wwwroot",
            ["OTRA"] = "y",
        });
        var configuracion = builder.Build();
        Assert.Equal("Server=127.0.0.1;Database=demo_x", configuracion["Plataforma:BaseDatos:CadenaConexion"]);
        Assert.Equal("/opt/plataforma-demo/wwwroot", configuracion["Plataforma:Web:Ruta"]);
        Assert.Equal("false", configuracion["Plataforma:Fiscal:CfdiExpress:Activo"]);
        Assert.Equal(string.Empty, configuracion["Plataforma:Dispositivo:Desarrollo:SucursalId"]);
        Assert.Equal(string.Empty, configuracion["Plataforma:Dispositivo:Desarrollo:DispositivoId"]);
        Assert.Equal(string.Empty, configuracion["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"]);
        Assert.Null(configuracion["Plataforma:Otra:Clave"]);
        Assert.Null(configuracion["OTRA"]);
    }

    [Fact]
    public void La_lista_permitida_es_exactamente_la_del_instalador()
    {
        // servidor.env de Linux (la de migrar va aparte, en secretos/migrar.env) y el valor Environment del servicio de Windows.
        var instalador = Path.Combine(Path.GetDirectoryName(g.Migraciones)!, "..", "instalador");
        var linux = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(instalador, "linux", "instalar.sh")), @"^(Plataforma__[A-Za-z_]+)=", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var windows = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(instalador, "windows", "instalar.ps1")), @"(?:^\s*|\$vars\[)'(Plataforma__[A-Za-z_]+)'\]? = ", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var delInstalador = GuardaDeEntorno.Permitidas.Union(GuardaDeEntorno.Neutralizadas).ToHashSet(StringComparer.Ordinal);
        Assert.True(delInstalador.SetEquals(linux), string.Join(", ", linux));
        Assert.True(delInstalador.SetEquals(windows), string.Join(", ", windows));
        // La llave del enlace pasa la guarda pero no entra a la configuración: el preparador la fuerza a vacío.
        Assert.DoesNotContain("Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace", GuardaDeEntorno.Permitidas);
        var constructor = new Microsoft.Extensions.Configuration.ConfigurationBuilder();
        Preparador.Configurar(constructor, new Dictionary<string, string?> { ["Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace"] = "/ruta/real.key" });
        Assert.Equal(string.Empty, constructor.Build()["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"]);
        Assert.Empty(GuardaDeEntorno.VariablesAjenas(new Dictionary<string, string?> { ["Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace"] = "x" }));
        // La autoridad del central tampoco entra: queda sin valor, que el servidor trata igual que vacío (ManejadorDelCentral).
        Assert.DoesNotContain("Plataforma__Sincronizacion__AutoridadDelCentral", GuardaDeEntorno.Permitidas);
        var conAutoridad = new Microsoft.Extensions.Configuration.ConfigurationBuilder();
        Preparador.Configurar(conAutoridad, new Dictionary<string, string?> { ["Plataforma__Sincronizacion__AutoridadDelCentral"] = "/ruta/autoridad-central.crt" });
        Assert.True(string.IsNullOrEmpty(conAutoridad.Build()["Plataforma:Sincronizacion:AutoridadDelCentral"]));
        Assert.Empty(GuardaDeEntorno.VariablesAjenas(new Dictionary<string, string?> { ["Plataforma__Sincronizacion__AutoridadDelCentral"] = "x" }));
    }

    private async Task<SesionDePrueba> SesionDePruebaAsync()
    {
        var reloj = new RelojDeGeneracion(DateTimeOffset.UtcNow);
        var anfitrion = new AnfitrionDeGeneracion(g.MySql.CadenaDe(g.Base), g.Migraciones, reloj);
        var secretos = new Secretos();
        var registro = new RegistroDeGeneracion(Path.Combine(g.Carpeta, "prueba-sesion.log"), secretos);
        var api = new ClienteDeApi(anfitrion.CreateClient(), reloj, registro, secretos, 305);
        await using var alcance = anfitrion.Services.CreateAsyncScope();
        var codigo = await alcance.ServiceProvider.GetRequiredService<GenerarCodigoDeLaPrimeraPc>()
            .EjecutarAsync("DEMO Prueba Preparador " + Guid.NewGuid().ToString("N")[..6], "administracion", Generador.CodigoDeSucursal, confirmar: true, CancellationToken.None);
        var pcDelCodigo = codigo.Valor.Pc!;
        var pc = new PcEnMemoria(pcDelCodigo.DispositivoId, "prueba", PcEnMemoria.NuevaClave());
        await api.EnviarAsync(HttpMethod.Post, "activacion", "/syn/activacion",
            new { codigo = pcDelCodigo.Codigo, clavePublica = new { kty = "EC", crv = "P-256", x = pc.X, y = pc.Y }, descripcion = new { nombre = "prueba", navegador = "Pruebas", sistema = "Pruebas" } });
        return new SesionDePrueba(anfitrion, registro, api, pc);
    }

    private sealed class SesionDePrueba(AnfitrionDeGeneracion anfitrion, RegistroDeGeneracion registro, ClienteDeApi api, PcEnMemoria pc) : IDisposable
    {
        public ClienteDeApi Api { get; } = api;

        public async Task<(HttpStatusCode Estado, SesionDeApi? Sesion, bool DebeCambiar)> EntrarAsync(string usuario, string contrasena)
        {
            try
            {
                var (sesion, debe) = await Api.IniciarSesionAsync("entrar." + usuario, usuario, contrasena, pc);
                return (HttpStatusCode.OK, sesion, debe);
            }
            catch (FallaDeRutaException ex)
            {
                return (ex.Estado, null, false);
            }
        }

        public void Dispose()
        {
            pc.Dispose();
            registro.Dispose();
            anfitrion.Dispose();
        }
    }
}
