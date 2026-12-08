using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>
/// Tope de un recorrido completo de terceros (IT-441; SPEC-CRM-002 §6 punto 6). <see cref="MaximoDeTerceros"/> cuenta los terceros leídos de TER, no los que cumplen. 100,000 es la meta de volumen
/// de la especificación; el valor que decida el negocio es pendiente de dato.
/// </summary>
public sealed record LimitesDeRecorrido(int MaximoDeTerceros = 100_000);

/// <summary>
/// Recorre por llave (<see cref="ICriteriosDeSegmento.ListarDespuesDeAsync"/>: sin conteo ni desplazamiento) los terceros que cumplen los criterios de TER, conserva los que acepta <c>evaluar</c>
/// y los devuelve ordenados por nombre (sin mayúsculas ni acentos) e id: el orden que ve la persona no es el de la llave. Pasado el tope, 422 <c>crm.segmento.demasiado_grande</c>.
/// </summary>
internal static class RecorridoDeTerceros
{
    private const int Lote = 200;

    public static async Task<Resultado<List<T>>> RecorrerAsync<T>(
        ICriteriosDeSegmento terceros, Guid empresaId, CriteriosDeTer criterios, LimitesDeRecorrido limites,
        Func<IReadOnlyList<TerceroDeSegmento>, Task<IEnumerable<(TerceroDeSegmento Tercero, T Dato)>>> evaluar, CancellationToken cancelacion)
    {
        var aceptados = new List<(TerceroDeSegmento Tercero, T Dato)>();
        Guid? despuesDe = null;
        var leidos = 0;
        do
        {
            cancelacion.ThrowIfCancellationRequested();
            var lote = await terceros.ListarDespuesDeAsync(empresaId, criterios, despuesDe, Lote, cancelacion);
            if (!lote.EsCorrecto)
            {
                return Resultado.Fallo<List<T>>(lote.Error!);
            }

            leidos += lote.Valor.Elementos.Count;
            if (leidos > limites.MaximoDeTerceros)
            {
                return Resultado.Fallo<List<T>>(ErroresCrm.SegmentoDemasiadoGrande(limites.MaximoDeTerceros));
            }

            if (lote.Valor.Elementos.Count > 0)
            {
                aceptados.AddRange(await evaluar(lote.Valor.Elementos));
            }

            var siguiente = lote.Valor.SiguienteDespuesDeId;
            if (siguiente is not null && siguiente == despuesDe)
            {
                break;
            }

            despuesDe = siguiente;
        }
        while (despuesDe is not null);

        aceptados.Sort((a, b) =>
        {
            var c = string.Compare(a.Tercero.Nombre, b.Tercero.Nombre, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);
            return c != 0 ? c : string.CompareOrdinal(a.Tercero.TerceroId.ToString(), b.Tercero.TerceroId.ToString());
        });
        return Resultado.Correcto(aceptados.Select(a => a.Dato).ToList());
    }
}
