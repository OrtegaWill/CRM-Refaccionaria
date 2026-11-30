using System.Diagnostics;
namespace Plataforma.Anfitrion.Sucursal.Registro;

/// <summary>
/// Un registro de acceso propio por petición (NFR-OBS-01): método, ruta sin cadena de consulta, estado y duración,
/// con la correlación. No depende del nivel de registro de <c>Microsoft.*</c>. Nunca incluye cadena de consulta,
/// encabezados ni cuerpos (NFR-OBS-04). Va dentro del ámbito de correlación y fuera del manejo de errores, para
/// ver también el 500 que ese manejo produce.
/// </summary>
public sealed class RegistroDeAccesoMiddleware(RequestDelegate siguiente, ILoggerFactory fabrica)
{
    /// <summary>Categoría fija del registro de acceso; la configuración de niveles de la plataforma la deja en Information.</summary>
    public const string Categoria = "Plataforma.Anfitrion.Sucursal.Acceso";

    private const int LargoMaximoRuta = 200;

    private readonly ILogger _registro = fabrica.CreateLogger(Categoria);

    public async Task InvokeAsync(HttpContext contexto)
    {
        var inicio = Stopwatch.GetTimestamp();
        var estado = StatusCodes.Status500InternalServerError;
        try
        {
            await siguiente(contexto);
            estado = contexto.Response.StatusCode;
        }
        finally
        {
            var ruta = contexto.Request.Path.Value ?? string.Empty;
            if (ruta.Length > LargoMaximoRuta)
            {
                ruta = ruta[..LargoMaximoRuta];
            }

            _registro.LogInformation(
                "Acceso {Metodo} {Ruta} {Estado} {DuracionMs}ms",
                contexto.Request.Method,
                ruta,
                estado,
                Stopwatch.GetElapsedTime(inicio).TotalMilliseconds);
        }
    }
}
