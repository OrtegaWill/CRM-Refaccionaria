using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Reporte <c>margenes</c> (SPEC-REP-001 §2.5). Sin <c>cat.costo.consultar</c> (<c>ConCosto: false</c>) la consulta a VEN se hace sin costo y las claves de costo y margen no se arman: no viajan ni en
/// <c>null</c>. La venta sin costo va aparte y no entra al margen.
/// </summary>
public sealed class ReporteDeMargenes(IConsultasVentas ventas) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeMargenesDefinidos.Margenes;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var agrupar = contexto.Agrupar!;
        var agrupacion = agrupar switch { "producto" => AgrupacionDeMargenes.Producto, "marca" => AgrupacionDeMargenes.Marca, _ => AgrupacionDeMargenes.Categoria };
        var conCosto = contexto.Alcance.ConCosto;
        var r = await ventas.MargenesAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeMargenes(agrupacion, contexto.VendedorId, contexto.Texto("marca"), contexto.Texto("categoria")), contexto.Pagina, cancelacion);
        var datos = r.Filas.Select(f =>
        {
            var fila = new Dictionary<string, object?> { [agrupar] = f.Grupo, ["ventaSinImpuesto"] = f.VentaSinImpuesto };
            if (agrupacion == AgrupacionDeMargenes.Producto)
            {
                fila["cantidadNeta"] = f.CantidadNeta;
                fila["conceptoId"] = f.GrupoId;
            }

            if (conCosto)
            {
                fila["ventaSinCosto"] = f.VentaSinCosto;
                fila["costo"] = f.Costo;
                fila["margen"] = f.Margen;
                fila["margenPorcentaje"] = f.MargenPorcentaje;
            }

            return (IReadOnlyDictionary<string, object?>)fila;
        }).ToList();
        var t = r.Totales;
        var totales = new Dictionary<string, object?> { ["ventaSinImpuesto"] = t.VentaSinImpuesto };
        if (conCosto)
        {
            totales["ventaSinCosto"] = t.VentaSinCosto;
            totales["costo"] = t.Costo;
            totales["margen"] = t.Margen;
            totales["margenPorcentaje"] = t.MargenPorcentaje;
        }

        if (t.Redondeo is not null)
        {
            totales["redondeo"] = t.Redondeo;
        }

        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, agrupar, datos, totales, r.Total));
    }
}

/// <summary>Reporte <c>ventas-bajo-margen</c>: líneas con autorización de margen, con los valores al vender. El mínimo que regía no se guarda en la línea y no se muestra.</summary>
public sealed class ReporteDeVentasBajoMargen(IConsultasVentas ventas, IUsuarios usuarios) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeMargenesDefinidos.BajoMargen;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var conCosto = contexto.Alcance.ConCosto;
        var r = await ventas.BajoMargenAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeBajoMargen(contexto.VendedorId, contexto.Identificador("autorizadorId")), contexto.Pagina, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.SelectMany(f => new Guid?[] { f.VendedorId, f.AutorizadorId }), cancelacion);
        var datos = r.Filas.Select(f =>
        {
            var fila = new Dictionary<string, object?>
            {
                ["fecha"] = f.Fecha,
                ["folio"] = f.Folio,
                ["cliente"] = f.Cliente,
                ["vendedor"] = ArmadoDeFilas.Persona(personas, f.VendedorId),
                ["codigo"] = f.Codigo,
                ["descripcion"] = f.Descripcion,
                ["cantidad"] = f.Cantidad,
                ["precioSinImpuesto"] = f.PrecioSinImpuesto,
                ["ventaSinImpuesto"] = f.VentaSinImpuesto,
                ["autorizador"] = ArmadoDeFilas.Persona(personas, f.AutorizadorId),
                ["cancelada"] = f.Cancelada,
                ["documentoId"] = f.DocumentoId,
                ["clienteId"] = f.ClienteId,
            };
            if (conCosto)
            {
                fila["costoUnitario"] = f.CostoUnitario;
                fila["costo"] = f.Costo;
                fila["margen"] = f.Margen;
                fila["margenPorcentaje"] = f.MargenPorcentaje;
            }

            return (IReadOnlyDictionary<string, object?>)fila;
        }).ToList();
        var totales = new Dictionary<string, object?> { ["lineas"] = r.Totales.Lineas, ["ventaSinImpuesto"] = r.Totales.VentaSinImpuesto };
        if (conCosto)
        {
            totales["costo"] = r.Totales.Costo;
            totales["margen"] = r.Totales.Margen;
        }

        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, totales, r.Total));
    }
}

/// <summary>
/// Reporte <c>excepciones</c> (SPEC-REP-001 §2.5): las autorizaciones del periodo. Una reservada (DEC-153) no muestra valor, unidad ni descripción a quien no tiene el permiso de su acción:
/// CORE lo decide con los permisos del lector. Esas tres columnas no ordenan, porque el orden revelaría el valor.
/// </summary>
public sealed class ReporteDeExcepciones(IConsultasAutorizaciones autorizaciones, IUsuarios usuarios, IPermisos permisos, IReloj reloj) : IEjecutorDeReporte
{
    private static readonly string[] Estados = ["pendiente", "aprobada", "rechazada", "vencida", "usada"];

    public DefinicionDeReporte Definicion => ReportesDeMargenesDefinidos.Excepciones;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var estado = contexto.Texto("estado");
        if (estado is not null && !Estados.Contains(estado))
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("estado", "Use pendiente, aprobada, rechazada, vencida o usada."));
        }

        var solo = contexto.Texto("soloAutoautorizadas");
        if (solo is not null && !bool.TryParse(solo, out _) && solo is not ("1" or "0"))
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("soloAutoautorizadas", "Use true o false."));
        }

        var visibles = contexto.Permisos ?? (await permisos.DeLaSesionAsync(cancelacion)).Concedidos.Select(c => c.Permiso).ToHashSet(StringComparer.Ordinal);
        var filtro = new FiltroDeExcepciones(contexto.Texto("accion"), estado, contexto.Identificador("solicitanteId"), contexto.Identificador("autorizadorId"), solo is "1" || (bool.TryParse(solo, out var s) && s), reloj.Ahora, visibles);
        var r = await autorizaciones.ExcepcionesAsync(contexto.Alcance, contexto.Periodo!, filtro, contexto.Pagina, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.SelectMany(f => new Guid?[] { f.SolicitanteId, f.AutorizadorId }), cancelacion);
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["solicitadaEn"] = f.SolicitadaEn,
            ["accion"] = f.Accion,
            ["descripcion"] = f.Descripcion,
            ["valorSolicitado"] = f.ValorSolicitado,
            ["unidad"] = f.Unidad,
            ["motivo"] = f.Motivo,
            ["solicitante"] = ArmadoDeFilas.Persona(personas, f.SolicitanteId),
            ["autorizador"] = ArmadoDeFilas.Persona(personas, f.AutorizadorId),
            ["estado"] = f.Estado,
            ["resueltaEn"] = f.ResueltaEn,
            ["notaResolucion"] = f.NotaResolucion,
            ["autoautorizada"] = f.Autoautorizada,
        }).ToList();
        var t = r.Totales;
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new()
        {
            ["pendientes"] = t.Pendientes,
            ["aprobadas"] = t.Aprobadas,
            ["rechazadas"] = t.Rechazadas,
            ["vencidas"] = t.Vencidas,
            ["usadas"] = t.Usadas,
            ["autoautorizadas"] = t.Autoautorizadas,
        }, r.Total));
    }
}
