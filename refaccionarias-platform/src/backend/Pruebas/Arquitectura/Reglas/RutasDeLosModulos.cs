using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Compartido.Modulos;

namespace Plataforma.Pruebas.Arquitectura.Reglas;

/// <summary>Una ruta que un módulo mapeó: método, patrón, acceso declarado (nulo si no declaró ninguno) y si acepta <c>Idempotency-Key</c>.</summary>
public sealed record RutaDelModulo(string Modulo, string Metodo, string Patron, AccesoRuta? Acceso, bool Idempotente)
{
    public bool EsEscritura => Metodo is "POST" or "PUT" or "PATCH" or "DELETE";

    public override string ToString() => $"{Metodo} {Patron}";
}

/// <summary>Mapea las rutas reales de los módulos sobre el anfitrión sin iniciarlo y las lista por módulo, a partir del grupo <c>/api/v1/{codigo}</c> que declara el anfitrión.</summary>
public static class RutasDeLosModulos
{
    public static IReadOnlyList<RutaDelModulo> De(IEnumerable<IModulo> modulos)
    {
        ArgumentNullException.ThrowIfNull(modulos);
        var lista = modulos.ToList();
        var aplicacion = AnfitrionSucursal.Construir(WebApplication.CreateBuilder(), lista);
        var rutas = aplicacion.Services.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>().ToList();
        var resultado = new List<RutaDelModulo>();
        foreach (var modulo in lista)
        {
            var prefijo = $"/api/v1/{modulo.Declaracion.Codigo}/";
            foreach (var ruta in rutas.Where(r => r.RoutePattern.RawText?.StartsWith(prefijo, StringComparison.Ordinal) == true))
            {
                var acceso = ruta.Metadata.GetMetadata<MetadatoAcceso>()?.Acceso;
                var idempotente = ruta.Metadata.GetMetadata<MetadatoIdempotente>() is not null;
                var metodos = ruta.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"];
                resultado.AddRange(metodos.Select(m => new RutaDelModulo(modulo.Declaracion.Codigo, m, ruta.RoutePattern.RawText!, acceso, idempotente)));
            }
        }

        return resultado;
    }
}
