using System.Text.RegularExpressions;
using Plataforma.Compartido;

namespace Plataforma.Anfitrion.Sucursal.Correlacion;

/// <summary>Acceso a la correlación de la petición en curso.</summary>
public static class ContextoCorrelacion
{
    private const string Clave = "Plataforma.Correlacion";

    public static string Obtener(this HttpContext contexto) =>
        contexto.Items.TryGetValue(Clave, out var valor) && valor is string texto ? texto : string.Empty;

    internal static void Fijar(this HttpContext contexto, string correlacion) => contexto.Items[Clave] = correlacion;
}

/// <summary>
/// Lee <c>X-Correlacion</c> o genera uno nuevo, lo devuelve en toda respuesta y lo pone en el
/// ámbito del registro técnico (NFR-OBS-01). Un valor con caracteres raros o demasiado largo se
/// sustituye, para no inyectar texto en los registros.
/// </summary>
public sealed partial class CorrelacionMiddleware(
    RequestDelegate siguiente,
    IGeneradorIdentificador generador,
    ILogger<CorrelacionMiddleware> registro)
{
    public const string Encabezado = "X-Correlacion";

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex Valida();

    public async Task InvokeAsync(HttpContext contexto)
    {
        var recibida = contexto.Request.Headers[Encabezado].ToString();
        var correlacion = Valida().IsMatch(recibida) ? recibida : generador.Nuevo().ToString("N");

        contexto.Fijar(correlacion);

        // La bitácora automática enlaza cada hecho con el registro técnico por esta correlación.
        contexto.RequestServices.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>().Auditoria.Correlacion = correlacion;
        contexto.Response.Headers[Encabezado] = correlacion;

        using (registro.BeginScope(new Dictionary<string, object> { ["Correlacion"] = correlacion }))
        {
            await siguiente(contexto);
        }
    }
}
