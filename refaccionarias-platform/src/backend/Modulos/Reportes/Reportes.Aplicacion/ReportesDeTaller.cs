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

/// <summary>
/// <c>taller-7</c> y <c>taller-8</c> (IT-803): ingresos por mano de obra y por refacciones de los documentos nacidos de órdenes, con la venta neta del reporte de ventas. TAL calcula por
/// <see cref="IConsultasTaller"/>; sin <c>tal.importe.consultar</c> solo viajan los documentos. Sin TAL (contrato nulo), 403.
/// </summary>
public sealed class ReporteDeIngresosDelTaller(IConsultasTaller? taller, bool manoDeObra) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => manoDeObra ? ReportesDeTallerDefinidos.IngresosManoDeObra : ReportesDeTallerDefinidos.IngresosRefacciones;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (taller is null)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.ModuloDeshabilitado());
        }

        var r = await taller.IngresosAsync(contexto.Alcance, contexto.Periodo!, cancelacion);
        var conImporte = contexto.TienePermiso(PermisosDeTaller.ImporteConsultar);
        var fila = new Dictionary<string, object?>();
        if (conImporte)
        {
            fila["importe"] = manoDeObra ? r.ManoDeObra : r.Refacciones;
        }

        fila["documentos"] = manoDeObra ? r.DocumentosManoDeObra : r.DocumentosRefacciones;
        var columnas = Definicion.ColumnasDe(null).Where(c => conImporte || c.Clave != "importe").ToList();
        return Resultado.Correcto(new ResultadoDeEjecucion(columnas, contexto.Pagina.Saltar == 0 ? [fila] : [], new Dictionary<string, object?>(fila), 1, []));
    }
}
