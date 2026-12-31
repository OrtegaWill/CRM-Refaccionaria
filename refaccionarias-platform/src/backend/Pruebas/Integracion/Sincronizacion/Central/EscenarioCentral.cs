using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Central;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Infraestructura;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// Red simulada entre una sucursal y el central (IT-406): cortar (no llega), perder la respuesta (llega y se procesa, pero la sucursal
/// no la recibe) y retrasar (la petición espera a que la prueba abra la puerta). Envuelve el manejador en proceso del central.
/// </summary>
public sealed class RedSimulada(HttpMessageHandler central) : DelegatingHandler(central)
{
    public bool Cortada { get; set; }

    public bool PerderRespuesta { get; set; }

    /// <summary>Si no es nula, cada petición espera a que se complete antes de salir.</summary>
    public TaskCompletionSource? Retraso { get; set; }

    public int Llamadas { get; private set; }

    /// <summary>Si devuelve verdadero para una petición que no es de <c>/eventos</c>, esa llamada no llega al central (corte de red a media subida, IT-430).</summary>
    public Func<HttpRequestMessage, bool>? CortarSi { get; set; }

    /// <summary>Se completa cuando una petición llegó a la puerta de <see cref="Retraso"/> (barrera de las pruebas de carrera, IT-411).</summary>
    public TaskCompletionSource EnLaPuerta { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Respuestas de <c>/eventos</c> que se pierden después de que el central las procesó (IT-411, CP-SYN-61).</summary>
    public int PerderRespuestasDeEventos { get; set; }

    /// <summary>Si devuelve una respuesta, sale en lugar de llamar al central (413, 503 simulados).</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Interceptar { get; set; }

    /// <summary>Cada <c>/eventos</c> enviado: estado de la respuesta (0 si no hubo), cuántos eventos y sus operaciones, en orden.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<(int Estado, int Eventos, Guid?[] Operaciones)> Lotes { get; } = new();

    public int LlamadasA(string ruta) => Rutas.Count(r => r.EndsWith(ruta, StringComparison.Ordinal));

    public System.Collections.Concurrent.ConcurrentQueue<string> Rutas { get; } = new();

    /// <summary>Como <see cref="Interceptar"/>, para las rutas que no son de <c>/eventos</c> (IT-1347: códigos simulados y días enviados a <c>/conciliaciones</c>).</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? InterceptarOtras { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Llamadas++;
        var ruta = request.RequestUri!.AbsolutePath;
        Rutas.Enqueue(ruta);
        if (Retraso is { } puerta)
        {
            EnLaPuerta.TrySetResult();
            await puerta.Task.WaitAsync(cancellationToken);
        }

        if (ruta.EndsWith("/eventos", StringComparison.Ordinal))
        {
            return await EventosAsync(request, cancellationToken);
        }

        if (Cortada || CortarSi?.Invoke(request) == true)
        {
            throw new HttpRequestException("Red cortada (simulada).");
        }

        if (InterceptarOtras?.Invoke(request) is { } simulada)
        {
            return simulada;
        }

        var respuesta = await base.SendAsync(request, cancellationToken);
        if (PerderRespuesta)
        {
            respuesta.Dispose();
            throw new HttpRequestException("Respuesta perdida (simulada).");
        }

        return respuesta;
    }

    private async Task<HttpResponseMessage> EventosAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var bytes = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
        Stream contenido = new MemoryStream(bytes);
        if (request.Content.Headers.ContentEncoding.Contains("gzip"))
        {
            contenido = new System.IO.Compression.GZipStream(contenido, System.IO.Compression.CompressionMode.Decompress);
        }

        using var lector = new StreamReader(contenido);
        var lote = JsonElement.Parse(await lector.ReadToEndAsync(cancellationToken));
        var operaciones = lote.GetProperty("eventos").EnumerateArray()
            .Select(e => e.TryGetProperty("operacionId", out var o) && o.ValueKind == JsonValueKind.String ? Guid.Parse(o.GetString()!) : (Guid?)null).ToArray();
        if (Interceptar?.Invoke(request) is { } simulada)
        {
            Lotes.Enqueue(((int)simulada.StatusCode, operaciones.Length, operaciones));
            return simulada;
        }

        if (Cortada)
        {
            throw new HttpRequestException("Red cortada (simulada).");
        }

        var respuesta = await base.SendAsync(request, cancellationToken);
        if (PerderRespuestasDeEventos > 0)
        {
            PerderRespuestasDeEventos--;
            Lotes.Enqueue((0, operaciones.Length, operaciones));
            respuesta.Dispose();
            throw new HttpRequestException("Respuesta perdida (simulada).");
        }

        Lotes.Enqueue(((int)respuesta.StatusCode, operaciones.Length, operaciones));
        return respuesta;
    }
}

/// <summary>El manejador del enlace que usan las sucursales de prueba: la red simulada hacia el central en proceso.</summary>
public sealed class ManejadorDePrueba(HttpMessageHandler manejador) : IManejadorDelCentral
{
    public HttpMessageHandler Manejador { get; } = manejador;
}

/// <summary>Una sucursal (servidor) de prueba ante el central: su par de claves vive solo en la prueba.</summary>
public sealed class ServidorDePrueba : IDisposable
{
    public ECDsa Clave { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string X => Base64Url.EncodeToString(Clave.ExportParameters(false).Q.X!);

    public string Y => Base64Url.EncodeToString(Clave.ExportParameters(false).Q.Y!);

    public object ClavePublica => new { kty = "EC", crv = "P-256", x = X, y = Y };

    public string Firmar(string texto) => Base64Url.EncodeToString(
        Clave.SignData(Encoding.UTF8.GetBytes(texto), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));

    public void Dispose() => Clave.Dispose();
}

/// <summary>
/// Arnés de IT-406: un central en proceso (<see cref="AnfitrionCentral"/> sobre TestServer) con su base desechable, migrada con los guiones
/// reales, la jerarquía ficticia de <see cref="EscenarioDeSesion"/> y un reloj controlado. Las sucursales son <see cref="EscenarioDeSesion"/>
/// con la red simulada inyectada. Datos ficticios.
/// </summary>
public sealed class EscenarioCentral : IAsyncDisposable
{
    public const string Url = "https://central.prueba.invalid";
    public static readonly Guid AdministradorId = Guid.Parse("00000000-0000-7000-8000-0000000ce001");
    public static readonly SesionDelPortal Sesion = new(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, AdministradorId);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly WebApplication _aplicacion;

    private EscenarioCentral(WebApplication aplicacion, string cadena, RelojAjustable reloj, Uri? direccionKestrel)
    {
        _aplicacion = aplicacion;
        Cadena = cadena;
        Reloj = reloj;
        DireccionKestrel = direccionKestrel;

        // Con Kestrel real (IT-745) la red simulada envuelve un manejador de red de verdad: no se usa en esas pruebas, solo cumple la forma del arnés.
        Red = new RedSimulada(direccionKestrel is null ? aplicacion.GetTestServer().CreateHandler() : new SocketsHttpHandler());
        Cliente = new HttpClient(Red, disposeHandler: false) { BaseAddress = direccionKestrel ?? new Uri(Url) };
    }

    /// <summary>Dirección <c>http://127.0.0.1:puerto</c> del central cuando se creó con Kestrel real (IT-745); nula con el servidor de pruebas.</summary>
    public Uri? DireccionKestrel { get; }

    public string Cadena { get; }

    public RelojAjustable Reloj { get; }

    public RedSimulada Red { get; }

    public HttpClient Cliente { get; }

    public IServiceProvider Servicios => _aplicacion.Services;

    public static async Task<EscenarioCentral> CrearAsync(
        MySqlDesechable mysql, string rutaMigraciones, RelojAjustable? reloj = null, IReadOnlyDictionary<string, string?>? ajustes = null,
        Action<IServiceCollection>? servicios = null, bool conKestrel = false)
    {
        // El central migra con la cuenta de administrador de su base desechable: el instalador del central (dos cuentas) no existe aún.
        var cadena = await mysql.CrearBaseVaciaAsync();
        var relojDelCentral = reloj ?? new RelojAjustable(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var constructor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Pruebas" });
        if (conKestrel)
        {
            // Kestrel real en el bucle local, puerto libre (IT-745): aplica los topes de cuerpo que TestServer no aplica.
            constructor.WebHost.UseSetting("urls", "http://127.0.0.1:0");
            constructor.Configuration["Plataforma:Central:ProxiesDeConfianza:0"] = "127.0.0.1";
        }
        else
        {
            constructor.WebHost.UseTestServer();
        }

        constructor.Configuration["Plataforma:BaseDatos:CadenaConexion"] = cadena;
        constructor.Configuration["Plataforma:Migraciones:Ruta"] = rutaMigraciones;
        constructor.Configuration["Plataforma:Migraciones:EjecutarAlArrancar"] = "true";

        // La tarea de aplicación (IT-419) no corre sola en las pruebas: cada una llama sus vueltas (las que la quieren la encienden en sus ajustes).
        constructor.Configuration["Plataforma:Sincronizacion:Aplicacion:AplicacionAutomatica"] = "false";

        // Llaves del portal (IT-606): el central no arranca sin ellas. Se generan al correr, nunca literales; una prueba puede quitarlas o cambiarlas en sus ajustes.
        constructor.Configuration["Plataforma:Portal:LlaveDeSecretos"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        constructor.Configuration["Plataforma:Portal:ClaveAdicional"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        foreach (var (clave, valor) in ajustes ?? new Dictionary<string, string?>())
        {
            constructor.Configuration[clave] = valor;
        }

        constructor.Services.AddSingleton<IReloj>(relojDelCentral);
        servicios?.Invoke(constructor.Services);
        var aplicacion = AnfitrionCentral.Construir(constructor);
        try
        {
            await aplicacion.StartAsync();
        }
        catch
        {
            await aplicacion.DisposeAsync();
            throw;
        }

        var direccion = conKestrel
            ? new Uri(aplicacion.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().Replace("[::]", "127.0.0.1", StringComparison.Ordinal))
            : null;
        var escenario = new EscenarioCentral(aplicacion, cadena, relojDelCentral, direccion);
        foreach (var sql in new[]
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), 'Organización Ficticia', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES (UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), 'Empresa Ficticia Uno', 'EMP1', 'USD', 'UTC', 1, UTC_TIMESTAMP(3)), (UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), 'Empresa Ficticia Dos', 'EMP2', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES (UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'S1', 'Sucursal Uno', UTC_TIMESTAMP(3)), (UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'S2', 'Sucursal Dos', UTC_TIMESTAMP(3))",
        })
        {
            _ = await escenario.EjecutarSqlAsync(sql);
        }

        return escenario;
    }

    /// <summary>Configuración y servicios de una sucursal de prueba que habla con este central por la red simulada.</summary>
    public Action<IServiceCollection> ServiciosDeSucursal() => s => s.AddSingleton<IManejadorDelCentral>(new ManejadorDePrueba(Red));

    public async Task<CodigoDeEnlaceDto> CodigoAsync(Guid sucursalId, string modo = "adoptar")
    {
        await using var alcance = Servicios.CreateAsyncScope();
        var resultado = await alcance.ServiceProvider.GetRequiredService<GenerarCodigoDeEnlace>().EjecutarAsync(Sesion, sucursalId, modo, CancellationToken.None);
        return resultado.EsCorrecto ? resultado.Valor : throw new InvalidOperationException(resultado.Error!.Codigo);
    }

    public async Task<Resultado<EstadoDeEnlaceDto>> CambiarAsync(string accion, Guid enlaceId)
    {
        await using var alcance = Servicios.CreateAsyncScope();
        var caso = alcance.ServiceProvider.GetRequiredService<CambiarEstadoDelEnlace>();
        return accion switch
        {
            "suspender" => await caso.SuspenderAsync(Sesion, enlaceId, CancellationToken.None),
            "reactivar" => await caso.ReactivarAsync(Sesion, enlaceId, CancellationToken.None),
            _ => await caso.RevocarAsync(Sesion, enlaceId, CancellationToken.None),
        };
    }

    /// <summary>Una vuelta de la aplicación de la sucursal (IT-419), como la daría la tarea del central.</summary>
    public async Task<VueltaDeAplicacion> AplicarAsync(Guid sucursalId, CancellationToken cancelacion = default)
    {
        await using var alcance = Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<AplicarPendientes>().EjecutarAsync(sucursalId, cancelacion);
    }

    /// <summary>Resolver una revisión de la cola (IT-419) con la sesión del portal dada (por omisión, la de la empresa del escenario).</summary>
    public async Task<Resultado<RevisionDto>> ResolverAsync(Guid revisionId, string? accion, string? nota, SesionDelPortal? sesion = null)
    {
        await using var alcance = Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ResolverRevision>().EjecutarAsync(sesion ?? Sesion, revisionId, accion, nota, CancellationToken.None);
    }

    public async Task<RespuestaDelEnlace<IdentidadDelEnlace>> VerificarTokenAsync(string token)
    {
        await using var alcance = Servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<VerificarTokenDeEnlace>().EjecutarAsync(token, CancellationToken.None);
    }

    public async Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> PostAsync(string ruta, object cuerpo)
    {
        using var respuesta = await Cliente.PostAsJsonAsync(ruta, cuerpo, Json);
        var texto = await respuesta.Content.ReadAsStringAsync();
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        return (respuesta.StatusCode, texto, json);
    }

    public async Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> AltaAsync(string? codigo, object clavePublica) =>
        await PostAsync("/api/v1/syn/enlace/alta", new { codigo, clavePublica, version = "1.0.0", identidad = await IdentidadDelCodigoAsync(codigo) });

    /// <summary>
    /// La identidad que mandaría la sucursal correcta de ese código (DEC-293): la del enlace al que el central lo ligó. Un código que no existe manda la estándar,
    /// y el central lo rechaza por inválido.
    /// </summary>
    public async Task<object> IdentidadDelCodigoAsync(string? codigo)
    {
        if (codigo is null)
        {
            return IdentidadDelEscenario;
        }

        var resumen = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(codigo)));
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(
            $"SELECT BIN_TO_UUID(e.organizacion_id), BIN_TO_UUID(e.empresa_id), BIN_TO_UUID(e.sucursal_id) FROM syn_codigo_enlace c JOIN syn_sucursal_enlace e ON e.id = c.enlace_id WHERE c.resumen = UNHEX('{resumen}')",
            conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        return await lector.ReadAsync()
            ? new { organizacionId = lector.GetString(0), empresaId = lector.GetString(1), sucursalId = lector.GetString(2) }
            : IdentidadDelEscenario;
    }

    /// <summary>La identidad de la sucursal de las pruebas del enlace (la misma que el central tiene para sus enlaces; DEC-293).</summary>
    public static object IdentidadDelEscenario { get; } = new { organizacionId = EscenarioDeSesion.OrganizacionId, empresaId = EscenarioDeSesion.EmpresaId, sucursalId = EscenarioDeSesion.SucursalId };

    /// <summary>Alta desde una dirección de origen dada (el servidor de prueba no tiene una propia): para los límites por origen y por código.</summary>
    public async Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> AltaDesdeAsync(string origen, string? codigo, object clavePublica)
    {
        var cuerpo = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { codigo, clavePublica, version = "1.0.0", identidad = await IdentidadDelCodigoAsync(codigo) }, Json));
        var contexto = await _aplicacion.GetTestServer().SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Scheme = "https";
            c.Request.Path = "/api/v1/syn/enlace/alta";
            c.Request.ContentType = "application/json";
            c.Request.ContentLength = cuerpo.Length;
            c.Request.Body = new MemoryStream(cuerpo);
            c.Connection.RemoteIpAddress = IPAddress.Parse(origen);
        });
        using var lector = new StreamReader(contexto.Response.Body);
        var texto = await lector.ReadToEndAsync();
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        return ((HttpStatusCode)contexto.Response.StatusCode, texto, json);
    }

    /// <summary>Pide un desafío para el enlace y devuelve su texto (o falla la prueba).</summary>
    public async Task<string> DesafioAsync(Guid enlaceId)
    {
        var r = await PostAsync("/api/v1/syn/enlace/desafios", new { enlaceId });
        return r.Estado == HttpStatusCode.OK ? r.Cuerpo.GetProperty("desafio").GetString()! : throw new InvalidOperationException(r.Texto);
    }

    public Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> AccesoAsync(Guid enlaceId, string desafio, string firma, object? extra = null) =>
        PostAsync("/api/v1/syn/enlace/accesos", extra ?? new { enlaceId, desafio, firma });

    /// <summary>Un enlace activo de la sucursal con una clave de prueba y su token (para llamar a <c>/eventos</c> y <c>/latido</c> sin el envío de la sucursal).</summary>
    public async Task<(Guid EnlaceId, string Token, ServidorDePrueba Servidor)> EnlaceConTokenAsync(Guid sucursalId)
    {
        var codigo = await CodigoAsync(sucursalId);
        var servidor = new ServidorDePrueba();
        var alta = await AltaAsync(codigo.Codigo, servidor.ClavePublica);
        var enlaceId = Guid.Parse(alta.Cuerpo.GetProperty("enlaceId").GetString()!);
        var desafio = await DesafioAsync(enlaceId);
        var acceso = await AccesoAsync(enlaceId, desafio, servidor.Firmar(desafio));
        return (enlaceId, acceso.Cuerpo.GetProperty("token").GetString()!, servidor);
    }

    /// <summary><c>POST</c> con el token del enlace en la cabecera; el cuerpo va tal cual (texto JSON), sin comprimir.</summary>
    public Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> ConTokenAsync(string ruta, string token, string cuerpoJson) =>
        ConTokenAsync(HttpMethod.Post, ruta, token, cuerpoJson);

    public async Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> ConTokenAsync(HttpMethod metodo, string ruta, string token, string cuerpoJson)
    {
        using var peticion = new HttpRequestMessage(metodo, "/api/v1/syn/enlace/" + ruta) { Content = new StringContent(cuerpoJson, Encoding.UTF8, "application/json") };
        peticion.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var respuesta = await Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        var json = texto.Length > 0 && texto[0] == '{' ? JsonElement.Parse(texto) : default;
        return (respuesta.StatusCode, texto, json);
    }

    /// <summary>
    /// Fija en la base de la sucursal de prueba cuál es la suya (clave <c>sucursal_local</c>, como lo haría primera-configuracion; DEC-293). Las hermanas
    /// que siembra el escenario genérico se conservan: una base real las tiene.
    /// </summary>
    public static async Task<EscenarioDeSesion> ConSucursalLocalAsync(EscenarioDeSesion sucursal, Guid? sucursalId = null)
    {
        ArgumentNullException.ThrowIfNull(sucursal);
        await EjecutarEnAsync(
            sucursal.Cadena,
            $"INSERT INTO core_instalacion_marca (clave, valor, version, actualizado_en) VALUES ('sucursal_local', '{sucursalId ?? EscenarioDeSesion.SucursalId}', 1, UTC_TIMESTAMP(3))");
        return sucursal;
    }

    /// <summary>Como <see cref="ConSucursalLocalAsync"/>, y además cambia la identidad local: solo los identificadores que se den (los demás quedan). Las hermanas no se tocan.</summary>
    public static async Task<EscenarioDeSesion> ConIdentidadLocalAsync(EscenarioDeSesion sucursal, Guid? organizacion = null, Guid? empresa = null, Guid? sucursalId = null)
    {
        var sentencias = new List<string> { "SET FOREIGN_KEY_CHECKS = 0" };
        if (organizacion is { } o)
        {
            sentencias.Add($"UPDATE core_empresa SET organizacion_id = UUID_TO_BIN('{o}')");
            sentencias.Add($"UPDATE core_organizacion SET empresa_duena_id = NULL, id = UUID_TO_BIN('{o}')");
        }

        if (empresa is { } e)
        {
            sentencias.Add($"UPDATE core_sucursal SET empresa_id = UUID_TO_BIN('{e}') WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
            sentencias.Add($"UPDATE core_empresa SET id = UUID_TO_BIN('{e}') WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        }

        if (sucursalId is { } s)
        {
            sentencias.Add($"UPDATE core_sucursal SET id = UUID_TO_BIN('{s}') WHERE id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");
        }

        sentencias.Add("SET FOREIGN_KEY_CHECKS = 1");
        await EjecutarEnAsync(sucursal.Cadena, [.. sentencias]);
        return await ConSucursalLocalAsync(sucursal, sucursalId);
    }

    /// <summary>Deja la base sin organización, empresa ni sucursal: una sucursal «nueva» que aún no recibió nada del central (§8.7).</summary>
    public static async Task<EscenarioDeSesion> SinOrganizacionAsync(EscenarioDeSesion sucursal)
    {
        ArgumentNullException.ThrowIfNull(sucursal);
        await EjecutarEnAsync(sucursal.Cadena, "SET FOREIGN_KEY_CHECKS = 0", "DELETE FROM core_sucursal", "DELETE FROM core_empresa", "UPDATE core_organizacion SET empresa_duena_id = NULL", "DELETE FROM core_organizacion", "SET FOREIGN_KEY_CHECKS = 1");
        return sucursal;
    }

    private static async Task EjecutarEnAsync(string cadena, params string[] sentencias)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        foreach (var sql in sentencias)
        {
            await using var comando = new MySqlCommand(sql, conexion);
            _ = await comando.ExecuteNonQueryAsync();
        }
    }

    /// <summary>Alta directa con la identidad dada (nula = sin el campo, como una sucursal vieja).</summary>
    public Task<(HttpStatusCode Estado, string Texto, JsonElement Cuerpo)> AltaConIdentidadAsync(string? codigo, object clavePublica, object? identidad, bool conCampo = true) =>
        conCampo
            ? PostAsync("/api/v1/syn/enlace/alta", new { codigo, clavePublica, version = "1.0.0", identidad })
            : PostAsync("/api/v1/syn/enlace/alta", new { codigo, clavePublica, version = "1.0.0" });

    public async Task<object?> EscalarAsync(string sql)
    {
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        var valor = await comando.ExecuteScalarAsync();
        return valor is DBNull ? null : valor;
    }

    public async Task<int> EjecutarSqlAsync(string sql)
    {
        await using var conexion = new MySqlConnection(Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        return await comando.ExecuteNonQueryAsync();
    }

    /// <summary>Filas de cualquier tabla de la base cuyo contenido (todas las columnas juntas) contiene el literal.</summary>
    public static async Task<IReadOnlyList<string>> TablasQueContienenAsync(string cadena, string literal)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var columnas = new List<(string Tabla, string Columna)>();
        await using (var comando = new MySqlCommand(
            "SELECT table_name, column_name FROM information_schema.columns WHERE table_schema = DATABASE() ORDER BY table_name, ordinal_position", conexion))
        await using (var lector = await comando.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                columnas.Add((lector.GetString(0), lector.GetString(1)));
            }
        }

        var encontradas = new List<string>();
        foreach (var tabla in columnas.GroupBy(c => c.Tabla))
        {
            var juntas = string.Join(", ", tabla.Select(c => $"`{c.Columna}`"));
            await using var comando = new MySqlCommand($"SELECT COUNT(*) FROM `{tabla.Key}` WHERE INSTR(CONCAT_WS('|', {juntas}), @literal) > 0", conexion);
            comando.Parameters.AddWithValue("@literal", literal);
            if (Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0)
            {
                encontradas.Add(tabla.Key);
            }
        }

        return encontradas;
    }

    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        Red.Dispose();
        await _aplicacion.StopAsync();
        await _aplicacion.DisposeAsync();
    }
}
