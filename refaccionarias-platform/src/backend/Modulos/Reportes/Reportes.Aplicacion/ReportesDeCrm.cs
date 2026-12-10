using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Lo común de los indicadores de CRM (SPEC-REP-002 §5.4). CRM calcula; REP compone nombres, ordena, totaliza y pagina.</summary>
internal static class ComposicionDeCrm
{
    public static AlcanceDeIndicadoresDeSeguimiento Alcance(ContextoDeEjecucion contexto) => new(contexto.Alcance.EmpresaId, contexto.Alcance.SucursalIds);

    /// <summary>El filtro <c>dias</c> (N) lo elige quien consulta; no hay valor por omisión (DN-R-06).</summary>
    public static int? Dias(ContextoDeEjecucion contexto) =>
        contexto.Texto("dias") is { } t && int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var d) && d is >= 1 and <= 3650 ? d : null;

    public static Resultado<ResultadoDeEjecucion> SinDias() => Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("dias", "Indique de 1 a 3,650 días."));
}

/// <summary><c>crm-oportunidades</c>: número e importe estimado por etapa, al momento. Un importe en otra moneda sale en su fila y no entra al total (§8).</summary>
public sealed class ReporteDeOportunidadesPorEtapa(IConsultasSeguimiento seguimiento, IConfiguracionDeEmpresa empresa) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeCrmDefinidos.Oportunidades;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var moneda = await empresa.MonedaAsync(contexto.Alcance.EmpresaId, cancelacion);
        var filas = await seguimiento.OportunidadesPorEtapaAsync(ComposicionDeCrm.Alcance(contexto), cancelacion);
        var datos = filas.Select(f => new Dictionary<string, object?>
        {
            ["orden"] = f.Orden,
            ["etapa"] = f.Etapa,
            ["moneda"] = f.Moneda ?? moneda,
            ["oportunidades"] = f.Oportunidades,
            ["importeEstimado"] = f.ImporteEstimado,
            ["id"] = f.EtapaId,
        }).ToList();
        var propias = filas.Where(f => f.Moneda is null || f.Moneda == moneda).ToList();
        var totales = new Dictionary<string, object?> { ["oportunidades"] = filas.Sum(f => f.Oportunidades), ["importeEstimado"] = propias.Sum(f => f.ImporteEstimado) };
        IReadOnlyList<AvisoDeReporte> avisos = propias.Count == filas.Count
            ? []
            : [new AvisoDeReporte("rep.crm.otras_monedas", "El importe total solo suma la moneda de la empresa; las oportunidades en otra moneda salen en su propia fila.")];
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(null), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "orden", "etapa", "moneda"), totales, datos.Count, avisos));
    }
}

/// <summary><c>crm-sin-compra</c>: clientes con compra anterior y ninguna en los últimos <c>dias</c> días locales. Sin módulo de compras habilitado no hay dato: 403, nunca una lista inventada.</summary>
public sealed class ReporteDeClientesSinCompra(IConsultasSeguimiento seguimiento, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeCrmDefinidos.SinCompra;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeCrm.Dias(contexto) is not { } dias)
        {
            return ComposicionDeCrm.SinDias();
        }

        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
        var r = await seguimiento.ClientesSinCompraAsync(ComposicionDeCrm.Alcance(contexto), hoy, dias, cancelacion);
        if (!r.EsCorrecto)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(r.Error!);
        }

        if (r.Valor is not { } filas)
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.ModuloDeshabilitado());
        }

        var datos = filas.Select(f => new Dictionary<string, object?>
        {
            ["cliente"] = f.Cliente,
            ["ultimaCompra"] = f.UltimaCompra.Fecha,
            ["diasSinCompra"] = hoy.DayNumber - f.UltimaCompra.Fecha.DayNumber,
            ["folio"] = f.UltimaCompra.Folio,
            ["importe"] = f.UltimaCompra.Total,
            ["moneda"] = f.UltimaCompra.Moneda,
            ["id"] = f.TerceroId,
        }).ToList();
        var totales = new Dictionary<string, object?> { ["clientes"] = datos.Count };
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(null), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "ultimaCompra", "cliente"), totales, datos.Count, []));
    }
}

/// <summary><c>crm-por-vencer</c>: tareas abiertas que vencen de hoy a hoy + <c>dias</c>, por responsable.</summary>
public sealed class ReporteDeActividadesPorVencer(IConsultasSeguimiento seguimiento, IUsuarios usuarios, IZonaDeLaSucursal zona, IReloj reloj) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeCrmDefinidos.PorVencer;

    public bool ComponeEnMemoria(string? agrupar) => true;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        if (ComposicionDeCrm.Dias(contexto) is not { } dias)
        {
            return ComposicionDeCrm.SinDias();
        }

        var hoy = await zona.FechaLocalDeSucursalAsync(contexto.Alcance.EmpresaId, ComposicionDeReportes.SucursalEjecutada(contexto), reloj.Ahora, cancelacion);
        var filas = await seguimiento.ActividadesPorVencerAsync(ComposicionDeCrm.Alcance(contexto), hoy, dias, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, filas.Select(f => (Guid?)f.ResponsableId), cancelacion);
        var datos = filas.Select(f => new Dictionary<string, object?>
        {
            ["responsable"] = ArmadoDeFilas.Persona(personas, f.ResponsableId),
            ["actividades"] = f.Actividades,
            ["vencenHoy"] = f.VencenHoy,
            ["proximoVencimiento"] = f.ProximoVencimiento,
            // Desempate estable por nombre: la columna de la persona es un objeto y no ordena.
            ["nombreResponsable"] = personas.TryGetValue(f.ResponsableId, out var p) ? p.Nombre : string.Empty,
            ["id"] = f.ResponsableId,
        }).ToList();
        var totales = new Dictionary<string, object?> { ["responsables"] = filas.Count, ["actividades"] = filas.Sum(f => f.Actividades), ["vencenHoy"] = filas.Sum(f => f.VencenHoy) };
        return Resultado.Correcto(new ResultadoDeEjecucion(Definicion.ColumnasDe(null), ComposicionDeReportes.Pagina(datos, contexto.Pagina, "nombreResponsable"), totales, datos.Count, []));
    }
}
