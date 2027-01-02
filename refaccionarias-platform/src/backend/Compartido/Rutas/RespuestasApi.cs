using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using MySqlConnector;

namespace Plataforma.Compartido.Rutas;

/// <summary>Página pedida: <c>?pagina=1&amp;tamano=50</c>, con tamaño máximo 200 (catalogo-api §1).</summary>
public sealed record ParametrosDePagina(int Pagina, int Tamano)
{
    public const int TamanoPorOmision = 50;
    public const int TamanoMaximo = 200;

    public static ParametrosDePagina Normalizar(int? pagina, int? tamano) =>
        new(Math.Max(pagina ?? 1, 1), Math.Clamp(tamano ?? TamanoPorOmision, 1, TamanoMaximo));

    /// <summary>En 64 bits y con tope: la página la elige el cliente y la multiplicación en <c>int</c> daría la vuelta (PS-46).</summary>
    public int Saltar => (int)Math.Min((long)(Pagina - 1) * Tamano, int.MaxValue);
}

/// <summary>Respuesta de una lista: <c>datos</c>, <c>pagina</c>, <c>tamano</c> y <c>total</c> (catalogo-api §1).</summary>
public sealed record PaginaDeDatos<T>(IReadOnlyList<T> Datos, int Pagina, int Tamano, int Total)
{
    public PaginaDeDatos<TSalida> Convertir<TSalida>(Func<T, TSalida> convertir) =>
        new([.. Datos.Select(convertir)], Pagina, Tamano, Total);
}

/// <summary>
/// Piezas comunes de las rutas de los módulos de negocio: lectura del cuerpo, formato de error y paginación. Todo error de regla se traduce
/// igual: 404 si el recurso no existe en la empresa de la sesión, 403 si falta el permiso, 400 si la petición está mal formada, 409 si el
/// recurso cambió o la transición o el duplicado no se permiten, y 422 para cualquier otra regla o validación.
/// </summary>
public static class RespuestasApi
{
    public const string TipoPeticion = "peticion-mal-formada";
    public const string TipoAcceso = "acceso-denegado";
    public const string TipoNoEncontrado = "no-encontrado";
    public const string TipoConflicto = "conflicto";
    public const string TipoRegla = "regla-negocio";

    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoPeticionMalFormada = "core.peticion_mal_formada";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";

    /// <summary>Tope del cuerpo de las rutas de escritura; defensa, ninguna petición legítima se le acerca.</summary>
    public const int LimiteDeCuerpo = 64 * 1024;

    public static readonly JsonSerializerOptions OpcionesJson = CrearOpciones();

    private static JsonSerializerOptions CrearOpciones()
    {
        var opciones = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        opciones.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return opciones;
    }

    public static async Task<T?> LeerAsync<T>(HttpContext http, CancellationToken cancelacion)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(http);
        if (!http.Request.HasJsonContentType())
        {
            return null;
        }

        // Un charset que .NET no reconoce es una petición mal formada (IT-1420, como IT-1261). Se usa tal como llega, igual que al leer el cuerpo.
        if (http.Request.GetTypedHeaders().ContentType is { Charset: { HasValue: true } charset })
        {
            try
            {
                _ = System.Text.Encoding.GetEncoding(charset.Value);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                return null;
            }
        }

        try
        {
            return await http.Request.ReadFromJsonAsync<T>(OpcionesJson, cancelacion);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (BadHttpRequestException)
        {
            return null;
        }
    }

    /// <summary>
    /// Lee el cuerpo y dice qué campos trajo: un campo ausente no cambia y uno con <c>null</c> se borra (la interfaz manda <c>null</c> para vaciar un dato).
    /// </summary>
    public static async Task<(T? Valor, IReadOnlySet<string> Campos)> LeerConCamposAsync<T>(HttpContext http, CancellationToken cancelacion)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(http);
        var vacios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!http.Request.HasJsonContentType())
        {
            return (null, vacios);
        }

        try
        {
            using var documento = await JsonDocument.ParseAsync(http.Request.Body, cancellationToken: cancelacion);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (null, vacios);
            }

            var campos = new HashSet<string>(documento.RootElement.EnumerateObject().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            return (documento.RootElement.Deserialize<T>(OpcionesJson), campos);
        }
        catch (JsonException)
        {
            return (null, vacios);
        }
        catch (BadHttpRequestException)
        {
            return (null, vacios);
        }
    }

    public static IResult Json(object cuerpo, int estado = StatusCodes.Status200OK) => Results.Json(cuerpo, OpcionesJson, statusCode: estado);

    public static IResult Creado(string ubicacion, object cuerpo) => new ResultadoCreado(cuerpo, ubicacion);

    public static IResult SinContenido() => Results.StatusCode(StatusCodes.Status204NoContent);

    public static IResult PeticionMalFormada(HttpContext http) =>
        Error(http, StatusCodes.Status400BadRequest, TipoPeticion, new ErrorRegla(CodigoPeticionMalFormada, "El cuerpo o los parámetros de la petición no tienen la forma esperada."));

    public static IResult Error(HttpContext http, int estado, string tipo, ErrorRegla error)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(error);
        var correlacion = http.Response.Headers["X-Correlacion"].ToString();

        // Cuerpo de error de catalogo-api §1; los campos extra de la regla (coincidencias, existente...) van al mismo nivel.
        var cuerpo = new Dictionary<string, object?>
        {
            ["tipo"] = tipo,
            ["codigo"] = error.Codigo,
            ["mensaje"] = error.Mensaje,
            ["detalle"] = error.Detalle,
            ["correlacion"] = correlacion,
        };
        foreach (var (clave, valor) in error.Datos ?? new Dictionary<string, object?>())
        {
            cuerpo[clave] = valor;
        }

        return Results.Json(cuerpo, OpcionesJson, statusCode: estado);
    }

    /// <summary>Traduce el error de un caso de uso a su respuesta: 400, 403, 404, 409 o 422.</summary>
    public static IResult ErrorDeRegla(HttpContext http, ErrorRegla error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Codigo switch
        {
            CodigoNoExiste => Error(http, StatusCodes.Status404NotFound, TipoNoEncontrado, error),
            CodigoPeticionMalFormada => Error(http, StatusCodes.Status400BadRequest, TipoPeticion, error),
            CodigoPermisoDenegado => Error(http, StatusCodes.Status403Forbidden, TipoAcceso, error),
            var c when EsConflicto(c) => Error(http, StatusCodes.Status409Conflict, TipoConflicto, error),
            _ => Error(http, StatusCodes.Status422UnprocessableEntity, TipoRegla, error),
        };
    }

    private static bool EsConflicto(string codigo) =>
        codigo.EndsWith(".reintentable", StringComparison.Ordinal)
        || codigo.EndsWith(".version_obsoleta", StringComparison.Ordinal)
        || codigo.EndsWith(".transicion_invalida", StringComparison.Ordinal)
        || codigo.EndsWith(".posible_duplicado", StringComparison.Ordinal)
        || codigo.EndsWith(".identificador_fiscal_repetido", StringComparison.Ordinal)
        || codigo.EndsWith(".ya_registrado", StringComparison.Ordinal)
        || codigo.EndsWith(".ya_registrada", StringComparison.Ordinal)
        || codigo.EndsWith(".ya_revertido", StringComparison.Ordinal)
        || codigo.EndsWith(".ya_confirmado", StringComparison.Ordinal)
        || codigo.EndsWith(".origen_con_datos_distintos", StringComparison.Ordinal)
        || codigo.EndsWith(".aun_no_llega", StringComparison.Ordinal)
        || codigo.EndsWith(".linea_base_pendiente", StringComparison.Ordinal)
        // SPEC-SYN-005 §5: la emergencia activa y la sucursal en línea son 409.
        || codigo.EndsWith(".emergencia.activa", StringComparison.Ordinal)
        || codigo.EndsWith(".sucursal_en_linea", StringComparison.Ordinal);

    public static IResult Respuesta<T>(HttpContext http, Resultado<T> resultado, int estado = StatusCodes.Status200OK)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(resultado);
        return resultado.EsCorrecto ? Json(resultado.Valor, estado) : ErrorDeRegla(http, resultado.Error!);
    }

    /// <summary>Lee <c>?pagina=</c> y <c>?tamano=</c>. Un valor que no es entero positivo hace la petición inválida.</summary>
    public static bool TryLeerPagina(HttpContext http, out ParametrosDePagina pagina)
    {
        ArgumentNullException.ThrowIfNull(http);
        pagina = ParametrosDePagina.Normalizar(null, null);
        int? numero = null;
        int? tamano = null;
        if (http.Request.Query.TryGetValue("pagina", out var p))
        {
            if (!EsEnteroPositivo(p.ToString(), out var n))
            {
                return false;
            }

            numero = n;
        }

        if (http.Request.Query.TryGetValue("tamano", out var t))
        {
            if (!EsEnteroPositivo(t.ToString(), out var m))
            {
                return false;
            }

            tamano = m;
        }

        pagina = ParametrosDePagina.Normalizar(numero, tamano);
        return true;
    }

    private static bool EsEnteroPositivo(string texto, out int valor) =>
        int.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out valor) && valor >= 1;

    /// <summary>La base rechazó la escritura por repetir una llave única.</summary>
    public static bool EsLlaveRepetida(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return ex is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry } || ex.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry };
    }

    private sealed class ResultadoCreado(object cuerpo, string ubicacion) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            ArgumentNullException.ThrowIfNull(httpContext);
            httpContext.Response.Headers.Location = ubicacion;
            return Results.Json(cuerpo, OpcionesJson, statusCode: StatusCodes.Status201Created).ExecuteAsync(httpContext);
        }
    }
}

/// <summary>
/// Filtro de estado de las listas (diseño 2026-12): sin estado, cada lista muestra su estado de siempre (p. ej. solo las
/// activas); con <c>?estado=todos</c> no filtra por estado.
/// </summary>
public static class FiltroDeEstado
{
    public const string Todos = "todos";
}
