using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Plataforma.Anfitrion.Central;

/// <summary>
/// Cabeceras de seguridad de toda respuesta del central (API y archivos del portal) (IT-674): <c>X-Content-Type-Options: nosniff</c> en la API, los archivos y los
/// errores, y Kestrel sin la cabecera <c>Server</c>. Se pone al iniciar la respuesta, para que sobreviva a quien limpia las cabeceras al responder un error.
/// </summary>
public static class CabecerasDeSeguridadDelCentral
{
    public static void Configurar(WebApplicationBuilder constructor)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        constructor.Services.Configure<KestrelServerOptions>(o => o.AddServerHeader = false);
    }

    public static void Usar(IApplicationBuilder aplicacion)
    {
        ArgumentNullException.ThrowIfNull(aplicacion);
        aplicacion.Use(async (contexto, siguiente) =>
        {
            var respuesta = contexto.Response;
            respuesta.OnStarting(() =>
            {
                respuesta.Headers.XContentTypeOptions = "nosniff";
                respuesta.Headers.Remove("Server");
                return Task.CompletedTask;
            });
            await siguiente(contexto);
        });
    }
}
