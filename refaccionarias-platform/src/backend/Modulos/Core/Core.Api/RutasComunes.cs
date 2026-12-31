using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Api;

/// <summary>Cuerpo de error de catalogo-api §1.</summary>
internal sealed record CuerpoDeError(
    string Tipo,
    string Codigo,
    string Mensaje,
    IReadOnlyList<DetalleError> Detalle,
    string Correlacion,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Motivo = null);

/// <summary>
/// Piezas comunes de las rutas de CORE: lectura del cuerpo, formato de error del catálogo (catalogo-api §1) y paginación. Todo
/// error de regla se traduce igual: 404 si el recurso no existe en el contexto de la sesión, 409 si el recurso cambió o la transición
/// no se permite, 422 si una regla de negocio o una validación se incumple.
/// </summary>
internal static class RutasComunes
{
    public const string TipoPeticion = "peticion-mal-formada";
    public const string TipoAutenticacion = "autenticacion";
    public const string TipoAcceso = "acceso-denegado";
    public const string TipoNoEncontrado = "no-encontrado";
    public const string TipoConflicto = "conflicto";
    public const string TipoRegla = "regla-negocio";

    /// <summary>Tope del cuerpo de las rutas de administración. Sirve de defensa; ninguna petición legítima se le acerca.</summary>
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

    public static OrigenDelCambio Origen(SesionActual sesion) => new(sesion.UsuarioId, sesion.DispositivoId);

    public static async Task<T?> LeerAsync<T>(HttpContext http, CancellationToken cancelacion)
        where T : class
    {
        if (!http.Request.HasJsonContentType())
        {
            return null;
        }

        // Un charset que .NET no reconoce es una petición mal formada (IT-1261). Se usa tal como llega, igual que al leer el cuerpo.
        if (http.Request.GetTypedHeaders().ContentType is { Charset: { HasValue: true } charset })
        {
            try
            {
                _ = Encoding.GetEncoding(charset.Value);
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
        catch (InvalidDataException)
        {
            // Cuerpo comprimido que no se puede leer (IT-1259).
            return null;
        }
    }

    public static IResult Json(object cuerpo, int estado = StatusCodes.Status200OK) => Results.Json(cuerpo, OpcionesJson, statusCode: estado);

    public static IResult Creado(string ubicacion, object cuerpo) =>
        Results.Json(cuerpo, OpcionesJson, statusCode: StatusCodes.Status201Created).ConUbicacion(ubicacion);

    public static IResult PeticionMalFormada(HttpContext http) =>
        Error(http, StatusCodes.Status400BadRequest, TipoPeticion, new ErrorRegla("core.peticion_mal_formada", "El cuerpo o los parámetros de la petición no tienen la forma esperada."));

    public static IResult Error(HttpContext http, int estado, string tipo, ErrorRegla error, string? motivo = null)
    {
        var correlacion = http.Response.Headers["X-Correlacion"].ToString();
        return Results.Json(new CuerpoDeError(tipo, error.Codigo, error.Mensaje, error.Detalle, correlacion, motivo), OpcionesJson, statusCode: estado);
    }

    /// <summary>Traduce el error de un caso de uso a su respuesta: 404, 409 o 422.</summary>
    public static IResult ErrorDeRegla(HttpContext http, ErrorRegla error) => error.Codigo switch
    {
        ErroresCore.CodigoNoExiste => Error(http, StatusCodes.Status404NotFound, TipoNoEncontrado, error),
        ErroresDeCanal.CodigoPermisoDenegado => Error(http, StatusCodes.Status403Forbidden, TipoAcceso, error),
        ErroresCore.CodigoVersionObsoleta
            or ErroresTransversales.CodigoTransicionDeAutorizacionInvalida
            or ErroresCore.CodigoTransicionInvalida
            or ErroresCore.CodigoTransicionDeUsuarioInvalida
            or ErroresCore.CodigoRolSemillaNoEditable
            or ErroresCore.CodigoAdopcionIdentificadorEnUso
            or ErroresCore.CodigoAdopcionOrganizacionConDatos
            or ErroresDeAdopcion.CodigoLineaBasePendiente => Error(http, StatusCodes.Status409Conflict, TipoConflicto, error),
        _ => Error(http, StatusCodes.Status422UnprocessableEntity, TipoRegla, error),
    };

    public static IResult Respuesta<T>(HttpContext http, Resultado<T> resultado, int estado = StatusCodes.Status200OK)
        where T : notnull =>
        resultado.EsCorrecto ? Json(resultado.Valor, estado) : ErrorDeRegla(http, resultado.Error!);

    /// <summary>Lee <c>?pagina=</c> y <c>?tamano=</c>. Un valor que no es entero positivo hace la petición inválida.</summary>
    public static bool TryLeerPagina(HttpContext http, out ParametrosDePagina pagina)
    {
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
}

internal static class ResultadosExtensiones
{
    /// <summary>Agrega el encabezado <c>Location</c> a un resultado.</summary>
    public static IResult ConUbicacion(this IResult resultado, string ubicacion) => new ResultadoConUbicacion(resultado, ubicacion);

    private sealed class ResultadoConUbicacion(IResult interno, string ubicacion) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.Headers.Location = ubicacion;
            return interno.ExecuteAsync(httpContext);
        }
    }
}
