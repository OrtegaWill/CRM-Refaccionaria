using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.Anfitrion.Sucursal.Correlacion;
using Plataforma.Anfitrion.Sucursal.Errores;
using Plataforma.Compartido;

namespace Plataforma.Anfitrion.Sucursal.Canal;

/// <summary>
/// Escribe una respuesta de error con el formato de catalogo-api §1. Es la única forma en que el canal de peticiones
/// responde: así el 401, el 403, el 404 y el 405 salen iguales sin importar quién los produce.
/// </summary>
internal static class RespuestaDeError
{
    public const string TipoAutenticacion = "autenticacion";
    public const string TipoAcceso = "acceso-denegado";
    public const string TipoNoEncontrado = "no-encontrado";
    public const string TipoMetodoNoPermitido = "metodo-no-permitido";

    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <param name="contexto">La petición.</param>
    /// <param name="estado">Código HTTP.</param>
    /// <param name="tipo">Tipo de error del catálogo.</param>
    /// <param name="error">El error de regla.</param>
    /// <param name="motivo">Solo el 403 de una terminal registrada que no está autorizada (SPEC-SYN-001 §5): <c>suspendida</c>, <c>revocada</c> o <c>no-reconocida</c>.</param>
    public static async Task EscribirAsync(HttpContext contexto, int estado, string tipo, ErrorRegla error, string? motivo = null)
    {
        contexto.Response.StatusCode = estado;
        contexto.Response.ContentType = "application/json";
        var cuerpo = new ErrorApi(tipo, error.Codigo, error.Mensaje, error.Detalle, contexto.Obtener(), motivo);
        await JsonSerializer.SerializeAsync(contexto.Response.Body, cuerpo, OpcionesJson, contexto.RequestAborted);
    }
}
