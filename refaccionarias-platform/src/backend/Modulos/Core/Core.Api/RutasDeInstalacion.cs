using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Api;

/// <summary>
/// <c>GET /core/instalacion</c> (IT-489, DEC-258): la marca de la instalación para que la aplicación avise «Base de demostración» y «catálogos pendientes». Solo
/// sesión, sin permiso propio y solo lectura: la marca no lleva datos de operación y solo la cambia el comando del servidor.
/// </summary>
internal static class RutasDeInstalacion
{
    public static void Mapear(IEndpointRouteBuilder grupo) =>
        grupo.MapGet("/instalacion", async (IMarcaDeInstalacion marca, CancellationToken ct) =>
        {
            var m = await marca.LeerAsync(ct);
            return RutasComunes.Json(new { tipo = m.Tipo, catalogos = m.Catalogos });
        }).ConSesion();
}
