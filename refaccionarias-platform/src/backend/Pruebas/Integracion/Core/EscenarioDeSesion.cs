using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>Reloj que la prueba mueve: los tokens, los bloqueos y las fechas de la base dependen de él.</summary>
public sealed class RelojAjustable(DateTimeOffset inicio) : IReloj
{
    public DateTimeOffset Ahora { get; set; } = inicio;

    public void Avanzar(TimeSpan tiempo) => Ahora += tiempo;
}

/// <summary>
/// Interruptor del choque de versiones: con <see cref="Activo"/>, la siguiente escritura de una sesión encuentra la fila ya
/// cambiada por "otra operación", como en una carrera real pero de forma controlada y sin depender del reloj ni de los hilos.
/// </summary>
public sealed class ChoqueDeVersion
{
    public bool Activo { get; set; }
}

/// <summary>
/// Decora el repositorio real de sesiones: antes de guardar, si el interruptor está activo, sube la versión de las sesiones
/// seguidas con otra conexión. El guardado del contexto exige la versión leída y falla como en una escritura simultánea.
/// </summary>
internal sealed class RepositorioDeSesionesConChoque(IRepositorioSesiones interno, ChoqueDeVersion choque, string cadena) : IRepositorioSesiones
{
    public Task AgregarAsync(Sesion sesion, CancellationToken cancelacion) => interno.AgregarAsync(sesion, cancelacion);

    public Task<Sesion?> BuscarPorAccesoAsync(byte[] resumen, CancellationToken cancelacion) => interno.BuscarPorAccesoAsync(resumen, cancelacion);

    public Task<Sesion?> BuscarParaModificarAsync(Guid id, CancellationToken cancelacion) => interno.BuscarParaModificarAsync(id, cancelacion);

    public Task<Sesion?> BuscarParaModificarPorRenovacionAsync(byte[] resumen, CancellationToken cancelacion) =>
        interno.BuscarParaModificarPorRenovacionAsync(resumen, cancelacion);

    public Task<Sesion?> BuscarParaModificarPorRenovacionAnteriorAsync(byte[] resumen, CancellationToken cancelacion) =>
        interno.BuscarParaModificarPorRenovacionAnteriorAsync(resumen, cancelacion);

    public Task<IReadOnlyList<Sesion>> ListarActivasParaModificarAsync(Guid usuarioId, CancellationToken cancelacion) =>
        interno.ListarActivasParaModificarAsync(usuarioId, cancelacion);

    public Task<PaginaDeDatos<Sesion>> ListarDeUsuarioEnEmpresaAsync(Guid empresaId, Guid usuarioId, ParametrosDePagina pagina, CancellationToken cancelacion) =>
        interno.ListarDeUsuarioEnEmpresaAsync(empresaId, usuarioId, pagina, cancelacion);

    public async Task GuardarAsync(CancellationToken cancelacion)
    {
        if (choque.Activo)
        {
            await using var conexion = new MySqlConnection(cadena);
            await conexion.OpenAsync(cancelacion);
            await new MySqlCommand("UPDATE core_sesion SET version = version + 1 WHERE estado = 'activa'", conexion).ExecuteNonQueryAsync(cancelacion);
        }

        await interno.GuardarAsync(cancelacion);
    }
}

/// <summary>Verificador de terminal de pruebas: reconoce los tokens que se le den, con el estado que se le dé.</summary>
public sealed class VerificadorDePrueba : IVerificadorDispositivo
{
    private readonly Dictionary<string, DispositivoVerificado> _conocidos = [];

    public void Conocer(string token, DispositivoVerificado dispositivo) => _conocidos[token] = dispositivo;

    public Task<DispositivoVerificado?> VerificarAsync(string? token, CancellationToken cancelacion) =>
        Task.FromResult(token is not null && _conocidos.TryGetValue(token, out var d) ? d : null);
}

/// <summary>
/// El anfitrión real con los guiones reales, la terminal de desarrollo configurada, un reloj controlable y una jerarquía
/// sembrada con identificadores fijos (organización, dos empresas, tres sucursales). Los datos son ficticios.
/// Las iteraciones de la derivación bajan por configuración, sin cambiar el código de producción (riesgo de IT-005).
/// </summary>
public sealed class EscenarioDeSesion : IDisposable
{
    public static readonly Guid OrganizacionId = Guid.Parse("00000000-0000-7000-8000-00000000f001");
    public static readonly Guid EmpresaId = Guid.Parse("00000000-0000-7000-8000-00000000f002");
    public static readonly Guid SucursalId = Guid.Parse("00000000-0000-7000-8000-00000000f003");
    public static readonly Guid OtraSucursalId = Guid.Parse("00000000-0000-7000-8000-00000000f004");
    public static readonly Guid OtraEmpresaId = Guid.Parse("00000000-0000-7000-8000-00000000f005");
    public static readonly Guid SucursalDeOtraEmpresaId = Guid.Parse("00000000-0000-7000-8000-00000000f006");
    public static readonly Guid DispositivoId = Guid.Parse("00000000-0000-7000-8000-00000000f0d1");

    /// <summary>Terminal de desarrollo de las pruebas. Se genera al azar en cada ejecución: ningún literal con forma de llave en el repositorio.</summary>
    public static readonly string TokenDeDispositivo = "terminal-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));

    /// <summary>Valor por omisión de los parámetros de terminal: significa "la terminal de desarrollo configurada".</summary>
    public const string LaDeDesarrollo = "@terminal-de-desarrollo";
    public const string Contrasena = "contrasena-ficticia-123";
    public const int BloqueoMinutos = 7;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly FabricaAnfitrion _fabrica;

    private EscenarioDeSesion(
        FabricaAnfitrion fabrica, string cadena, RelojAjustable reloj, VerificadorDePrueba verificador, ProveedorRegistroCapturado registro, ChoqueDeVersion choque)
    {
        Choque = choque;
        _fabrica = fabrica;
        Cadena = cadena;
        Reloj = reloj;
        Verificador = verificador;
        Registro = registro;
        Cliente = fabrica.CreateClient();
    }

    public string Cadena { get; }

    public ChoqueDeVersion Choque { get; }

    public RelojAjustable Reloj { get; }

    public VerificadorDePrueba Verificador { get; }

    public ProveedorRegistroCapturado Registro { get; }

    public HttpClient Cliente { get; }

    public IServiceProvider Servicios => _fabrica.Services;

    /// <param name="mysql">MySQL desechable de la prueba.</param>
    /// <param name="rutaMigraciones">Carpeta de los guiones reales del producto.</param>
    /// <param name="ajustes">Configuración que se suma o sustituye a la del escenario.</param>
    /// <param name="modulos">Módulos de prueba que el anfitrión carga además de CORE.</param>
    /// <param name="servicios">Servicios de prueba que se registran después de los del escenario (por ejemplo, otro paso «módulo habilitado»).</param>
    public static async Task<EscenarioDeSesion> CrearAsync(
        MySqlDesechable mysql,
        string rutaMigraciones,
        IReadOnlyDictionary<string, string?>? ajustes = null,
        Plataforma.Compartido.Modulos.IModulo[]? modulos = null,
        Action<IServiceCollection>? servicios = null)
    {
        var cadena = await mysql.CrearBaseVaciaAsync();
        var reloj = new RelojAjustable(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var verificador = new VerificadorDePrueba();
        var choque = new ChoqueDeVersion();
        var configuracion = new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = rutaMigraciones,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            ["Plataforma:Sesion:IteracionesContrasena"] = "1000",

            // Las contraseñas de las pruebas son largas y de forma libre; las pruebas de la política de DEC-085 sustituyen estos dos
            // valores por los reales (PoliticaReal). Largo mínimo 6 (la temporal generada tiene 8) conserva lo que ya probaban las pruebas de IT-005.
            ["Plataforma:Sesion:LongitudMinimaContrasena"] = "6",
            ["Plataforma:Sesion:LongitudMaximaContrasena"] = "200",
            ["Plataforma:Sesion:BloqueoMinutos"] = BloqueoMinutos.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Plataforma:Dispositivo:Desarrollo:Token"] = TokenDeDispositivo,
            ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = SucursalId.ToString(),
            ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = DispositivoId.ToString(),
        };
        foreach (var (clave, valor) in ajustes ?? new Dictionary<string, string?>())
        {
            configuracion[clave] = valor;
        }

        var fabrica = new FabricaAnfitrion(modulos ?? [])
            .ConConfiguracion(configuracion)
            .ConServicios(s =>
            {
                s.AddSingleton<IReloj>(reloj);
                s.AddSingleton<IVerificadorDispositivo>(verificador);
                s.AddSingleton(choque);

                // El repositorio real de sesiones es interno de la infraestructura: se crea por su nombre y se decora.
                var real = Type.GetType("Plataforma.Core.Infraestructura.Repositorios.RepositorioSesiones, Plataforma.Core.Infraestructura", throwOnError: true)!;
                s.AddScoped<IRepositorioSesiones>(proveedor => new RepositorioDeSesionesConChoque(
                    (IRepositorioSesiones)ActivatorUtilities.CreateInstance(proveedor, real), choque, cadena));
                servicios?.Invoke(s);
            });
        var registro = fabrica.Registro;
        var escenario = new EscenarioDeSesion(fabrica, cadena, reloj, verificador, registro, choque); // arranca el anfitrión y migra
        await escenario.SembrarJerarquiaAsync();
        return escenario;
    }

    private async Task SembrarJerarquiaAsync()
    {
        var ahora = "UTC_TIMESTAMP(3)";
        var sentencias = new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{OrganizacionId}'), 'Organización Ficticia', {ahora})",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EmpresaId}'), UUID_TO_BIN('{OrganizacionId}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, {ahora}), (UUID_TO_BIN('{OtraEmpresaId}'), UUID_TO_BIN('{OrganizacionId}'), 'Empresa Ficticia Dos', 'EMP2', 'USD', 'UTC', 1, {ahora})",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{SucursalId}'), UUID_TO_BIN('{EmpresaId}'), 'S1', 'Sucursal Uno', {ahora}), (UUID_TO_BIN('{OtraSucursalId}'), UUID_TO_BIN('{EmpresaId}'), 'S2', 'Sucursal Dos', {ahora}), (UUID_TO_BIN('{SucursalDeOtraEmpresaId}'), UUID_TO_BIN('{OtraEmpresaId}'), 'S3', 'Sucursal Tres', {ahora})",
        };
        foreach (var sql in sentencias)
        {
            await EjecutarAsync(sql);
        }
    }

    private static string? Terminal(string? dispositivo) => dispositivo == LaDeDesarrollo ? TokenDeDispositivo : dispositivo;

    // ---- operaciones de CORE, cada una en su propio alcance, como una petición ----

    public async Task<T> EnOperacionAsync<T>(Func<IServiceProvider, Task<T>> trabajo)
    {
        await using var alcance = _fabrica.Services.CreateAsyncScope();
        return await trabajo(alcance.ServiceProvider);
    }

    /// <summary>
    /// Crea un usuario, un rol propio (de <paramref name="empresaDelRol"/>, por omisión la empresa uno) y una asignación del rol con
    /// el alcance indicado. Devuelve el usuario. El rol no concede permisos: sirve para iniciar sesión, no para administrar.
    /// </summary>
    public async Task<UsuarioDto> CrearUsuarioAsync(
        string nombreAcceso, string contrasena = Contrasena, TipoDeAlcance? alcance = TipoDeAlcance.Sucursal, Guid? alcanceId = null, Guid? empresaDelRol = null)
    {
        var usuario = (await EnOperacionAsync(s => s.GetRequiredService<CrearUsuario>()
            .EjecutarAsync(OrganizacionId, empresaDelRol ?? EmpresaId, nombreAcceso, "Persona " + nombreAcceso, contrasena, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        if (alcance is { } tipo)
        {
            var rol = (await EnOperacionAsync(s => s.GetRequiredService<CrearRol>()
                .EjecutarAsync(OrganizacionId, empresaDelRol ?? EmpresaId, new DatosDeRol("rol-" + nombreAcceso, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
            var id = alcanceId ?? tipo switch
            {
                TipoDeAlcance.Organizacion => OrganizacionId,
                TipoDeAlcance.Empresa => EmpresaId,
                _ => SucursalId,
            };
            if (tipo == TipoDeAlcance.Organizacion)
            {
                // DEC-080: ya no se puede asignar un rol de empresa con alcance de organización. La fila se siembra a mano para
                // seguir probando que la evaluación cubre ese alcance en un dato anterior a la regla.
                await EjecutarAsync(
                    "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
                    + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rol.Id}'), 'organizacion', UUID_TO_BIN('{id}'), UTC_TIMESTAMP(3))");
                return usuario;
            }

            var asignada = await EnOperacionAsync(s => s.GetRequiredService<AsignarRol>()
                .EjecutarAsync(OrganizacionId, empresaDelRol ?? EmpresaId, usuario.Id, rol.Id, tipo, id, SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None));
            Assert.True(asignada.EsCorrecto, asignada.Error?.Mensaje);
        }

        return usuario;
    }

    public Task<Resultado<ResultadoDeInicio>> IniciarAsync(string nombreAcceso, string contrasena = Contrasena, string? dispositivo = LaDeDesarrollo) =>
        EnOperacionAsync(s => s.GetRequiredService<IniciarSesion>()
            .EjecutarAsync(new ComandoDeInicio(nombreAcceso, contrasena, Terminal(dispositivo)), CancellationToken.None));

    public async Task<SesionIniciada> IniciarCorrectamenteAsync(string nombreAcceso, string contrasena = Contrasena)
    {
        var resultado = await IniciarAsync(nombreAcceso, contrasena);
        Assert.Equal(RechazoDeInicio.Ninguno, resultado.Valor.Rechazo);
        return resultado.Valor.Sesion!;
    }

    /// <summary>Los valores reales de la política de contraseña (4 a 8 caracteres), para las pruebas que la ejercitan.</summary>
    public static readonly IReadOnlyDictionary<string, string?> PoliticaReal = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:LongitudMinimaContrasena"] = "4",
        ["Plataforma:Sesion:LongitudMaximaContrasena"] = "8",
    };

    /// <summary>Cambia las opciones del anfitrión en marcha a los valores reales de la política (4 a 8 caracteres).</summary>
    public void AplicarPoliticaReal()
    {
        var opciones = Servicios.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpcionesDeSesion>>().Value;
        opciones.LongitudMinimaContrasena = 4;
        opciones.LongitudMaximaContrasena = 8;
    }

    /// <summary>La sesión de la petición tal como la entrega el canal, para llamar un caso de uso directo.</summary>
    public static SesionActual SesionDe(Guid usuarioId, Guid? sesionId = null, Guid? empresaId = null, Guid? sucursalId = null) =>
        new(sesionId ?? Guid.NewGuid(), usuarioId, OrganizacionId, empresaId ?? EmpresaId, sucursalId ?? SucursalId, DispositivoId, false);

    public Task<Resultado<ResultadoDeCambioDeContrasena>> CambiarContrasenaAsync(Guid usuarioId, Guid? sesionId, string? actual, string? nueva) =>
        EnOperacionAsync(s => s.GetRequiredService<CambiarContrasena>().EjecutarAsync(SesionDe(usuarioId, sesionId), actual, nueva, CancellationToken.None));

    public Task<Resultado<ResultadoDeVerificacion>> VerificarAsync(Guid usuarioId, string? contrasena) =>
        EnOperacionAsync(s => s.GetRequiredService<VerificarContrasena>().EjecutarAsync(SesionDe(usuarioId), contrasena, CancellationToken.None));

    public Task<Resultado<SesionActual>> ValidarAsync(string? tokenAcceso) =>
        EnOperacionAsync(s => s.GetRequiredService<ValidarSesion>().EjecutarAsync(tokenAcceso, CancellationToken.None));

    public Task<Resultado<ResultadoDeRenovacion>> RenovarAsync(string? tokenRenovacion, string? dispositivo = LaDeDesarrollo) =>
        EnOperacionAsync(s => s.GetRequiredService<RenovarSesion>().EjecutarAsync(tokenRenovacion, Terminal(dispositivo), CancellationToken.None));

    // ---- por HTTP ----

    public Task<HttpResponseMessage> PostAsync(string ruta, object cuerpo, string? dispositivo = LaDeDesarrollo)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(cuerpo, options: Json) };
        if (Terminal(dispositivo) is { } terminal)
        {
            peticion.Headers.Add("X-Dispositivo", terminal);
        }

        return Cliente.SendAsync(peticion);
    }

    public Task<HttpResponseMessage> CerrarPorHttpAsync(string? tokenAcceso, string? dispositivo = LaDeDesarrollo)
    {
        var peticion = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/core/sesiones");
        if (Terminal(dispositivo) is { } terminal)
        {
            peticion.Headers.Add("X-Dispositivo", terminal);
        }

        if (tokenAcceso is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + tokenAcceso);
        }

        return Cliente.SendAsync(peticion);
    }

    public static async Task<JsonElement> LeerJsonAsync(HttpResponseMessage respuesta) =>
        JsonElement.Parse(await respuesta.Content.ReadAsStringAsync());

    // ---- la base ----

    public async Task EjecutarAsync(string sql)
    {
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
        if (sql.Contains("CREATE TABLE", StringComparison.OrdinalIgnoreCase) && sql.Contains("prueba_", StringComparison.OrdinalIgnoreCase))
        {
            // Andamiaje de la prueba (IT-055): la cuenta de operar necesita las tablas prueba_* que la prueba acaba de crear.
            FabricaAnfitrion.Servidor?.ConcederTablasDePrueba(Cadena);
        }
    }

    public async Task<T> ConsultarEscalarAsync<T>(string sql)
    {
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        var valor = await new MySqlCommand(sql, conexion).ExecuteScalarAsync();
        return (T)Convert.ChangeType(valor!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public Task<long> ContarAsync(string tabla, string condicion = "1 = 1") =>
        ConsultarEscalarAsync<long>($"SELECT COUNT(*) FROM {tabla} WHERE {condicion}");

    /// <summary>Todo lo que hay en una tabla, fila por fila, como texto: sirve para buscar lo que no debería estar.</summary>
    public async Task<string> VolcarAsync(string tabla)
    {
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand($"SELECT * FROM {tabla}", conexion).ExecuteReaderAsync();
        var texto = new System.Text.StringBuilder();
        while (await lector.ReadAsync())
        {
            for (var i = 0; i < lector.FieldCount; i++)
            {
                var valor = lector.GetValue(i);
                texto.Append(valor is byte[] bytes ? Convert.ToHexString(bytes) + "|" + Convert.ToBase64String(bytes) : Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }

            texto.AppendLine();
        }

        return texto.ToString();
    }

    public void Dispose()
    {
        Cliente.Dispose();
        _fabrica.Dispose();
        MySqlConnection.ClearAllPools();
    }
}
