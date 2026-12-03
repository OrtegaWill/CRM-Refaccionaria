using Plataforma.Automotriz.Contratos;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>
/// Las fuentes que AUT aporta a la búsqueda general de CAT (<c>GET /cat/conceptos?q=</c>; SPEC-AUT-001 §5.1, «IFuenteBusqueda»): número alterno, parte de referencia,
/// referencia cruzada y sinónimo. Reciben el texto como lo escribió el usuario y lo normalizan aquí: CAT no sabe de números de parte. Con AUT deshabilitado para la
/// sesión no aportan nada.
/// </summary>
public sealed class FuenteDeBusquedaDeAutomotriz(
    string nombre, ConsultaDeNumeros numeros, ConsultarVehiculos vehiculos, IModulosHabilitados habilitados, IContextoOperacion contexto) : IFuenteBusqueda
{
    public const string NumeroAlterno = "numeroAlterno";
    public const string ParteReferencia = "parteReferencia";
    public const string ReferenciaCruzada = "referenciaCruzada";
    public const string Sinonimo = "sinonimo";

    public string Nombre => nombre;

    public async Task<IReadOnlyList<CoincidenciaDeFuente>> BuscarAsync(Guid empresaId, string texto, int limite, CancellationToken cancelacion)
    {
        if (string.IsNullOrWhiteSpace(texto) || contexto.Sesion is { } sesion && !await habilitados.EstaHabilitadoAsync(DeclaracionAutomotriz.Codigo, sesion, cancelacion))
        {
            return [];
        }

        IEnumerable<Guid> ids;
        if (nombre == Sinonimo)
        {
            ids = await numeros.ConceptosPorSinonimoAsync(empresaId, texto, cancelacion);
        }
        else
        {
            var variantes = NormalizadorNumeroParte.Variantes(texto, await vehiculos.ReglasAsync(empresaId, cancelacion));
            if (variantes.Count == 0)
            {
                return [];
            }

            if (nombre == ReferenciaCruzada)
            {
                var cruces = await numeros.CrucesAsync(empresaId, variantes, cancelacion);
                ids = (await numeros.ConceptosAsync(empresaId, [.. cruces.Select(c => c.NumeroHalladoNormalizado).Distinct(StringComparer.Ordinal)], prefijo: false, cancelacion)).Select(h => h.ConceptoId);
            }
            else
            {
                ids = (await numeros.ConceptosAsync(empresaId, variantes, prefijo: false, cancelacion)).Where(h => h.Fuente == nombre).Select(h => h.ConceptoId);
            }
        }

        return [.. ids.Distinct().Take(limite).Select(id => new CoincidenciaDeFuente(id, null))];
    }
}
