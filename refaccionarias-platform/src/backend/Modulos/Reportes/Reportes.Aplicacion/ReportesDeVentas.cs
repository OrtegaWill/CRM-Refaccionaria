using Plataforma.Caja.Contratos;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Armado común de filas: personas por <see cref="IUsuarios"/> y aviso de lo que aún no se puede mostrar. Los reportes de ventas no traen costo con ningún permiso.</summary>
internal static class ArmadoDeFilas
{
    public static async Task<IReadOnlyDictionary<Guid, UsuarioResumen>> PersonasAsync(IUsuarios usuarios, IEnumerable<Guid?> ids, CancellationToken cancelacion) =>
        await usuarios.ObtenerAsync(ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList(), cancelacion);

    public static object? Persona(IReadOnlyDictionary<Guid, UsuarioResumen> personas, Guid? id) =>
        id is null ? null : new { id = id.Value, nombre = personas.TryGetValue(id.Value, out var p) ? p.Nombre : string.Empty };

    public static ResultadoDeEjecucion Armar(DefinicionDeReporte d, string? agrupar, List<IReadOnlyDictionary<string, object?>> datos, Dictionary<string, object?> totales, int total) =>
        new(d.ColumnasDe(agrupar), datos, totales, total, []);
}

/// <summary>Reporte <c>ventas</c> (SPEC-REP-001 §2.2): neto = Σ documentos − Σ cancelaciones − Σ devoluciones, cada uno en su fecha. La agrupación por caja y por forma de pago llega con el contrato de caja (parte 2).</summary>
public sealed class ReporteDeVentas(IConsultasVentas ventas, IUsuarios usuarios, IConsultasCaja? caja = null, IPermisos? permisos = null, IFormasDePago? formas = null) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeVentasDefinidos.Ventas;

    /// <summary>Por caja y por forma de pago REP agrupa en memoria (<see cref="VentasConCaja"/>); las demás agrupaciones las pagina VEN.</summary>
    public bool ComponeEnMemoria(string? agrupar) => agrupar is "caja" or "formaPago";

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var agrupar = contexto.Agrupar!;
        IReadOnlyList<Guid>? turnos = null;
        if (agrupar is "caja" or "formaPago" || contexto.Identificador("cajaId") is not null)
        {
            // Caja y forma de pago dependen de POS (parte 2): con POS apagado no están disponibles.
            if (caja is null || permisos is null || formas is null)
            {
                return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.ModuloDeshabilitado());
            }

            if (agrupar is "caja" or "formaPago")
            {
                return await VentasConCaja.EjecutarAsync(contexto, Definicion, ventas, caja, permisos, formas, cancelacion);
            }

            turnos = await caja.TurnosDeCajaAsync(contexto.Alcance, contexto.Identificador("cajaId")!.Value, cancelacion);
            if (turnos.Count == 0)
            {
                return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, agrupar, [], VentasConCaja.Cero(), 0));
            }
        }

        var agrupacion = agrupar switch
        {
            "dia" => AgrupacionDeVentas.Dia,
            "vendedor" => AgrupacionDeVentas.Vendedor,
            "producto" => AgrupacionDeVentas.Producto,
            "marca" => AgrupacionDeVentas.Marca,
            _ => AgrupacionDeVentas.Categoria,
        };
        var filtro = new FiltroDeVentas(agrupacion, contexto.VendedorId, turnos, contexto.Identificador("clienteId"), contexto.Identificador("conceptoId"), contexto.Texto("marca"), contexto.Texto("categoria"));
        var r = await ventas.VentasAsync(contexto.Alcance, contexto.Periodo!, filtro, contexto.Pagina, cancelacion);
        var personas = agrupacion == AgrupacionDeVentas.Vendedor ? await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.Select(f => f.GrupoId), cancelacion) : new Dictionary<Guid, UsuarioResumen>();
        var datos = r.Filas.Select(f =>
        {
            var fila = new Dictionary<string, object?>
            {
                [agrupar] = agrupacion switch { AgrupacionDeVentas.Dia => f.Dia, AgrupacionDeVentas.Vendedor => ArmadoDeFilas.Persona(personas, f.GrupoId), _ => f.Grupo },
                ["documentos"] = f.Documentos,
                ["ventaBruta"] = f.VentaBruta,
                ["cancelado"] = f.Cancelado,
                ["devuelto"] = f.Devuelto,
                ["ventaNeta"] = f.VentaNeta,
                ["impuestos"] = f.Impuestos,
                ["ventaNetaSinImpuesto"] = f.VentaNetaSinImpuesto,
            };
            if (f.GrupoId is not null && agrupacion == AgrupacionDeVentas.Producto)
            {
                fila["conceptoId"] = f.GrupoId;
            }

            return (IReadOnlyDictionary<string, object?>)fila;
        }).ToList();
        var t = r.Totales;
        var totales = new Dictionary<string, object?>
        {
            ["documentos"] = t.Documentos,
            ["ventaBruta"] = t.VentaBruta,
            ["cancelado"] = t.Cancelado,
            ["devuelto"] = t.Devuelto,
            ["ventaNeta"] = t.VentaNeta,
            ["impuestos"] = t.Impuestos,
            ["ventaNetaSinImpuesto"] = t.VentaNetaSinImpuesto,
        };
        if (filtro.ConceptoId is null && filtro.Marca is null && filtro.Categoria is null)
        {
            totales["redondeo"] = t.Redondeo;
        }

        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, agrupar, datos, totales, r.Total));
    }
}

public sealed class ReporteDeDescuentos(IConsultasVentas ventas) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeVentasDefinidos.Descuentos;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var r = await ventas.DescuentosAsync(contexto.Alcance, contexto.Periodo!, contexto.VendedorId, contexto.Pagina, cancelacion);
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["tipo"] = f.Tipo, ["lineas"] = f.Lineas, ["otorgado"] = f.Otorgado, ["cancelado"] = f.Cancelado, ["neto"] = f.Neto }).ToList();
        var t = r.Totales;
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new() { ["lineas"] = t.Lineas, ["otorgado"] = t.Otorgado, ["cancelado"] = t.Cancelado, ["neto"] = t.Neto, ["redondeo"] = t.Redondeo }, r.Total));
    }
}

public sealed class ReporteDeDescuentosAutorizados(IConsultasVentas ventas, IUsuarios usuarios) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeVentasDefinidos.DescuentosAutorizados;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var excepcion = contexto.Texto("excepcion");
        if (excepcion is not null and not "descuento" and not "precio")
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("excepcion", "Use descuento o precio."));
        }

        var r = await ventas.DescuentosAutorizadosAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeDescuentosAutorizados(contexto.VendedorId, contexto.Identificador("autorizadorId"), excepcion), contexto.Pagina, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.SelectMany(f => new Guid?[] { f.VendedorId, f.AutorizadorId }), cancelacion);
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["fecha"] = f.Fecha,
            ["folio"] = f.Folio,
            ["cliente"] = f.Cliente,
            ["vendedor"] = ArmadoDeFilas.Persona(personas, f.VendedorId),
            ["codigo"] = f.Codigo,
            ["descripcion"] = f.Descripcion,
            ["cantidad"] = f.Cantidad,
            ["excepcion"] = f.Excepcion,
            ["precioLista"] = f.PrecioLista,
            ["precioAplicado"] = f.PrecioAplicado,
            ["descuentoPorcentaje"] = f.DescuentoPorcentaje,
            ["descuentoMonto"] = f.DescuentoMonto,
            ["autorizador"] = ArmadoDeFilas.Persona(personas, f.AutorizadorId),
            ["heredada"] = f.Heredada,
            ["cancelada"] = f.Cancelada,
            ["documentoId"] = f.DocumentoId,
            ["clienteId"] = f.ClienteId,
        }).ToList();
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new() { ["lineas"] = r.Totales.Lineas, ["descuentoMonto"] = r.Totales.DescuentoMonto }, r.Total));
    }
}

public sealed class ReporteDeDevoluciones(IConsultasVentas ventas, IUsuarios usuarios) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeVentasDefinidos.Devoluciones;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var tipo = contexto.Texto("tipo");
        if (tipo is not null and not "cancelacion" and not "devolucion")
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("tipo", "Use cancelacion o devolucion."));
        }

        var r = await ventas.CorreccionesAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeCorrecciones(tipo, contexto.VendedorId, contexto.Identificador("motivoId"), contexto.Identificador("autorizadorId")), contexto.Pagina, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.SelectMany(f => new Guid?[] { f.VendedorId, f.AutorizadorId, f.AutorizadorPlazoId }), cancelacion);
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["fecha"] = f.Fecha,
            ["tipo"] = f.Tipo,
            ["folio"] = f.Folio,
            ["folioVenta"] = f.FolioVenta,
            ["fechaVenta"] = f.FechaVenta,
            ["cliente"] = f.Cliente,
            ["vendedor"] = ArmadoDeFilas.Persona(personas, f.VendedorId),
            ["importe"] = f.Importe,
            ["reembolsado"] = f.Reembolsado,
            ["aSaldoFavor"] = f.ASaldoFavor,
            ["sinDinero"] = f.SinDinero,
            ["motivo"] = f.Motivo,
            ["autorizador"] = ArmadoDeFilas.Persona(personas, f.AutorizadorId),
            ["autorizadorPlazo"] = ArmadoDeFilas.Persona(personas, f.AutorizadorPlazoId),
            ["registro"] = f.Registro,
            ["documentoId"] = f.DocumentoId,
            ["clienteId"] = f.ClienteId,
        }).ToList();
        var t = r.Totales;
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new()
        {
            ["cancelaciones"] = t.Cancelaciones,
            ["importeCancelaciones"] = t.ImporteCancelaciones,
            ["devoluciones"] = t.Devoluciones,
            ["importeDevoluciones"] = t.ImporteDevoluciones,
            ["importe"] = t.Importe,
            ["reembolsado"] = t.Reembolsado,
            ["aSaldoFavor"] = t.ASaldoFavor,
            ["sinDinero"] = t.SinDinero,
        }, r.Total));
    }
}

public sealed class ReporteDeMasVendidos(IConsultasVentas ventas) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeVentasDefinidos.MasVendidos;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var por = contexto.Texto("por") ?? "importe";
        if (por is not "importe" and not "cantidad")
        {
            return Resultado.Fallo<ResultadoDeEjecucion>(ErroresReportes.DatosInvalidos("por", "Use importe o cantidad."));
        }

        // El orden de este reporte lo fija «por»: descendente por importe o por cantidad, solo con cantidad neta mayor que cero. El desempate es el concepto.
        var r = await ventas.MasVendidosAsync(contexto.Alcance, contexto.Periodo!, new FiltroDeMasVendidos(por, contexto.Texto("marca"), contexto.Texto("categoria"), contexto.Texto("tipoConcepto")), contexto.Pagina with { Orden = por == "cantidad" ? "-cantidadNeta" : "-ventaNeta" }, cancelacion);
        var lugar = contexto.Pagina.Saltar;
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["lugar"] = ++lugar,
            ["codigo"] = f.Codigo,
            ["descripcion"] = f.Descripcion,
            ["marca"] = f.Marca,
            ["categoria"] = f.Categoria,
            ["unidad"] = f.Unidad,
            ["cantidadNeta"] = f.CantidadNeta,
            ["ventaNeta"] = f.VentaNeta,
            ["documentos"] = f.Documentos,
            ["conceptoId"] = f.ConceptoId,
        }).ToList();
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new() { ["ventaNeta"] = r.Totales.VentaNeta }, r.Total));
    }
}

public sealed class ReporteDeVendedores(IConsultasVentas ventas, IUsuarios usuarios) : IEjecutorDeReporte
{
    public DefinicionDeReporte Definicion => ReportesDeVentasDefinidos.Vendedores;

    public async Task<Resultado<ResultadoDeEjecucion>> EjecutarAsync(ContextoDeEjecucion contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var r = await ventas.VendedoresAsync(contexto.Alcance, contexto.Periodo!, contexto.VendedorId, contexto.Pagina, cancelacion);
        var personas = await ArmadoDeFilas.PersonasAsync(usuarios, r.Filas.Select(f => (Guid?)f.VendedorId), cancelacion);
        var datos = r.Filas.Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["vendedor"] = ArmadoDeFilas.Persona(personas, f.VendedorId),
            ["documentos"] = f.Documentos,
            ["ventaBruta"] = f.VentaBruta,
            ["cancelado"] = f.Cancelado,
            ["devuelto"] = f.Devuelto,
            ["ventaNeta"] = f.VentaNeta,
            ["descuento"] = f.Descuento,
            ["descuentoPromedio"] = f.DescuentoPromedio,
            ["devoluciones"] = f.Devoluciones,
            ["porcentajeDevuelto"] = f.PorcentajeDevuelto,
        }).ToList();
        var t = r.Totales;
        return Resultado.Correcto(ArmadoDeFilas.Armar(Definicion, null, datos, new()
        {
            ["documentos"] = t.Documentos,
            ["ventaBruta"] = t.VentaBruta,
            ["cancelado"] = t.Cancelado,
            ["devuelto"] = t.Devuelto,
            ["ventaNeta"] = t.VentaNeta,
            ["descuento"] = t.Descuento,
            ["descuentoPromedio"] = t.DescuentoPromedio,
            ["devoluciones"] = t.Devoluciones,
            ["porcentajeDevuelto"] = t.PorcentajeDevuelto,
        }, r.Total));
    }
}
