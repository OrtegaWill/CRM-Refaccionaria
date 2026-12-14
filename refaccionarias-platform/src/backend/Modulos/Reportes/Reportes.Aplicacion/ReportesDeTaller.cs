using Plataforma.Compartido;
using Plataforma.Reportes.Dominio;
using Plataforma.Taller.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// <c>taller-11</c> (IT-638): órdenes de garantía abiertas en el periodo entre órdenes entregadas en él, un renglón por sucursal. TAL calcula por <see cref="IConsultasTaller"/>; REP no lee tablas
/// <c>tal_</c>. Sin entregadas el porcentaje es nulo, no cero. Sin TAL (contrato nulo), 403.
/// </summary>
public sealed class ReporteDeReingresosPorGarantia(IConsultasTaller? taller) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeTallerDefinidos.Reingresos;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (taller is null)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.ModuloDeshabilitado());
        }

        var r = await taller.ReingresosPorGarantiaAsync(contexto.Alcance, contexto.Periodo!, cancelacion);
        var fila = new Dictionary<string, object?>
        {
            ["reingresos"] = r.Reingresos,
            ["entregadas"] = r.Entregadas,
            ["porcentaje"] = TotalDeReporte.Porcentaje(r.Reingresos, r.Entregadas),
        };
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(null), contexto.Pagina.Saltar == 0 ? [fila] : [], new Dictionary<string, object?>(fila), 1, []));
    }
}
