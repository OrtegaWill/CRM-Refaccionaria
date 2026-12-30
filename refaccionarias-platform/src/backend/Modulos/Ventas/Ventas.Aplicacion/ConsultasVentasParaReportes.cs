using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Implementa <see cref="IConsultasVentas"/> (SPEC-REP-001 §2.1 y §6.1 punto 5) sobre las tablas de VEN. No lee la sesión: el alcance llega como dato. Toda consulta filtra primero el
/// encabezado por empresa, sucursal y fecha (índices por <c>creado_en</c>) y de ahí baja a las líneas; nunca se aplica una función a <c>creado_en</c>. El estado actual del documento no se filtra:
/// la venta cuenta en su fecha y la cancelación y la devolución restan en la suya, atribuidas al vendedor y al turno del documento original.
/// </summary>
public sealed partial class ConsultasVentasParaReportes(ComandosSql sql, IAutorizaciones autorizaciones, IMotivos motivos) : IConsultasVentas
{
    private sealed record Acumulado(long Documentos, decimal Bruta, decimal ImpuestosVenta, decimal Cancelado, decimal ImpuestosCancelado, decimal Devuelto, decimal ImpuestosDevuelto)
    {
        public static Acumulado Cero { get; } = new(0, 0, 0, 0, 0, 0, 0);
    }

    private sealed class Condiciones
    {
        public string Sql { get; set; } = string.Empty;

        public List<(string, object?)> Parametros { get; } = [];
    }

    // ---- condiciones comunes ----

    private static Condiciones Base(AlcanceDeReporte alcance, string encabezado)
    {
        var c = new Condiciones { Sql = $" WHERE {encabezado}.empresa_id = @e" };
        c.Parametros.Add(("@e", alcance.EmpresaId));
        var sucursales = string.Join(", ", alcance.SucursalIds.Select((_, i) => "@s" + i.ToString(CultureInfo.InvariantCulture)));
        c.Sql += $" AND {encabezado}.sucursal_id IN ({sucursales})";
        for (var i = 0; i < alcance.SucursalIds.Count; i++)
        {
            c.Parametros.Add(("@s" + i.ToString(CultureInfo.InvariantCulture), alcance.SucursalIds[i]));
        }

        return c;
    }

    private static Condiciones Rango(AlcanceDeReporte alcance, string encabezado, DateTimeOffset inicio, DateTimeOffset finExcluido)
    {
        var c = Base(alcance, encabezado);
        c.Sql += $" AND {encabezado}.creado_en >= @ini AND {encabezado}.creado_en < @fin";
        c.Parametros.Add(("@ini", inicio));
        c.Parametros.Add(("@fin", finExcluido));
        return c;
    }

    /// <summary>Filtros del documento original (alias <c>d</c>). El vendedor de un alcance propio manda sobre cualquier otro.</summary>
    private static void FiltrosDeDocumento(Condiciones c, Guid? vendedorId, Guid? solo, Guid? clienteId, IReadOnlyList<Guid>? turnos)
    {
        var vendedor = solo ?? vendedorId;
        if (vendedor is { } v)
        {
            c.Sql += " AND d.vendedor_id = @vend";
            c.Parametros.Add(("@vend", v));
        }

        if (clienteId is { } cl)
        {
            c.Sql += " AND d.cliente_id = @cli";
            c.Parametros.Add(("@cli", cl));
        }

        if (turnos is { Count: > 0 })
        {
            c.Sql += " AND d.turno_id IN (" + string.Join(", ", turnos.Select((_, i) => "@t" + i.ToString(CultureInfo.InvariantCulture))) + ")";
            for (var i = 0; i < turnos.Count; i++)
            {
                c.Parametros.Add(("@t" + i.ToString(CultureInfo.InvariantCulture), turnos[i]));
            }
        }
    }

    /// <summary>Filtros de la línea (alias <c>l</c>): producto, marca y categoría copiados en la línea al vender.</summary>
    private static void FiltrosDeLinea(Condiciones c, Guid? conceptoId, string? marca, string? categoria)
    {
        if (conceptoId is { } co)
        {
            c.Sql += " AND l.concepto_id = @conc";
            c.Parametros.Add(("@conc", co));
        }

        if (marca is not null)
        {
            c.Sql += " AND COALESCE(NULLIF(l.marca_nombre, ''), 'Sin marca') = @marca";
            c.Parametros.Add(("@marca", marca));
        }

        if (categoria is not null)
        {
            c.Sql += " AND COALESCE(NULLIF(l.categoria_nombre, ''), 'Sin categoría') = @categ";
            c.Parametros.Add(("@categ", categoria));
        }
    }

    private async Task<IReadOnlyList<(Guid Clave, object?[] Valores)>> AgruparAsync(string select, string desde, Condiciones c, int columnas, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            select + desde + c.Sql + " GROUP BY 1",
            l =>
            {
                var clave = l.IsDBNull(0) ? Guid.Empty : (l.GetFieldType(0) == typeof(Guid) ? l.GetGuid(0) : Guid.Empty);
                var valores = new object?[columnas];
                for (var i = 0; i < columnas; i++)
                {
                    valores[i] = l.IsDBNull(i + 1) ? null : l.GetValue(i + 1);
                }

                return (Clave: clave, Valores: valores);
            },
            ct, [.. c.Parametros]);
        return filas;
    }

    private static decimal Dec(object? v) => v is null ? 0m : Convert.ToDecimal(v, CultureInfo.InvariantCulture);

    private static long Ent(object? v) => v is null ? 0L : Convert.ToInt64(v, CultureInfo.InvariantCulture);

    // ---- opciones de filtro con identificador y nombre (cliente y motivo) ----

    private const string DesdeCancelaciones = " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id";

    private const string DesdeDevoluciones = " FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id";

    public async Task<IReadOnlyList<OpcionDeVentas>> OpcionesConNombreAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, string filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        return filtro switch
        {
            "clienteId" => await ClientesDelPeriodoAsync(alcance, periodo, cancelacion),
            "motivoId" => await MotivosDelPeriodoAsync(alcance, periodo, cancelacion),
            _ => [],
        };
    }

    private async Task<IReadOnlyList<(Guid Id, string? Nombre, DateTimeOffset Ultima)>> DelPeriodoAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, string columnas, string desde, string alias, string grupo, CancellationToken ct)
    {
        var c = Rango(alcance, alias, periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(c, null, alcance.SoloUsuarioId, null, null);
        return await sql.ListarAsync(
            $"SELECT {columnas}, MAX({alias}.creado_en){desde}{c.Sql} GROUP BY {grupo} ORDER BY 3 DESC LIMIT 5000",
            l => (l.GetGuid(0), l.IsDBNull(1) ? null : l.GetString(1), ComandosSql.Fecha(l, 2)), ct, [.. c.Parametros]);
    }

    private async Task<IReadOnlyList<OpcionDeVentas>> ClientesDelPeriodoAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken ct)
    {
        const string columnas = "d.cliente_id, d.cliente_nombre";
        const string grupo = "d.cliente_id, d.cliente_nombre";
        var filas = new List<(Guid Id, string? Nombre, DateTimeOffset Ultima)>();
        filas.AddRange(await DelPeriodoAsync(alcance, periodo, columnas, " FROM ven_documento d", "d", grupo, ct));
        filas.AddRange(await DelPeriodoAsync(alcance, periodo, columnas, DesdeCancelaciones, "c", grupo, ct));
        filas.AddRange(await DelPeriodoAsync(alcance, periodo, columnas, DesdeDevoluciones, "v", grupo, ct));
        return [.. filas.OrderByDescending(f => f.Ultima).DistinctBy(f => f.Id).Select(f => new OpcionDeVentas(f.Id, f.Nombre))];
    }

    private async Task<IReadOnlyList<OpcionDeVentas>> MotivosDelPeriodoAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, CancellationToken ct)
    {
        var filas = new List<(Guid Id, string? Nombre, DateTimeOffset Ultima)>();
        filas.AddRange(await DelPeriodoAsync(alcance, periodo, "c.motivo_id, NULL", DesdeCancelaciones, "c", "c.motivo_id", ct));
        filas.AddRange(await DelPeriodoAsync(alcance, periodo, "v.motivo_id, NULL", DesdeDevoluciones, "v", "v.motivo_id", ct));
        var opciones = new List<OpcionDeVentas>();
        foreach (var id in filas.Select(f => f.Id).Distinct())
        {
            if (await motivos.DescripcionAsync(alcance.EmpresaId, id, ct) is { } descripcion)
            {
                opciones.Add(new OpcionDeVentas(id, descripcion));
            }
        }

        return opciones;
    }

    // ---- ventas por documento (día, turno, vendedor) ----

    /// <summary>Venta, cancelación y devolución en [inicio, fin) agrupadas por <paramref name="columna"/> del documento original (nula: todo en un solo grupo).</summary>
    private async Task<Dictionary<Guid, Acumulado>> PorDocumentoAsync(AlcanceDeReporte a, DateTimeOffset ini, DateTimeOffset fin, string? columna, FiltroDeVentas f, CancellationToken ct)
    {
        var clave = columna is null ? "CAST(NULL AS CHAR)" : "d." + columna;
        var resultado = new Dictionary<Guid, Acumulado>();

        var v = Rango(a, "d", ini, fin);
        FiltrosDeDocumento(v, f.VendedorId, a.SoloUsuarioId, f.ClienteId, f.TurnoIds);
        foreach (var (k, x) in await AgruparAsync($"SELECT {clave}, COUNT(*), SUM(d.total), SUM(d.impuestos)", " FROM ven_documento d", v, 3, ct))
        {
            resultado[k] = Acumulado.Cero with { Documentos = Ent(x[0]), Bruta = Dec(x[1]), ImpuestosVenta = Dec(x[2]) };
        }

        var c = Rango(a, "c", ini, fin);
        FiltrosDeDocumento(c, f.VendedorId, a.SoloUsuarioId, f.ClienteId, f.TurnoIds);
        foreach (var (k, x) in await AgruparAsync($"SELECT {clave}, SUM(c.importe), SUM(d.impuestos)", " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id", c, 2, ct))
        {
            resultado[k] = resultado.GetValueOrDefault(k, Acumulado.Cero) with { Cancelado = Dec(x[0]), ImpuestosCancelado = Dec(x[1]) };
        }

        var d2 = Rango(a, "v", ini, fin);
        FiltrosDeDocumento(d2, f.VendedorId, a.SoloUsuarioId, f.ClienteId, f.TurnoIds);
        foreach (var (k, x) in await AgruparAsync($"SELECT {clave}, SUM(v.importe)", " FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id", d2, 1, ct))
        {
            resultado[k] = resultado.GetValueOrDefault(k, Acumulado.Cero) with { Devuelto = Dec(x[0]) };
        }

        var i2 = Rango(a, "v", ini, fin);
        FiltrosDeDocumento(i2, f.VendedorId, a.SoloUsuarioId, f.ClienteId, f.TurnoIds);
        foreach (var (k, x) in await AgruparAsync(
            $"SELECT {clave}, SUM(i.monto)",
            " FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id JOIN ven_devolucion_linea l ON l.devolucion_id = v.id JOIN ven_devolucion_linea_impuesto i ON i.devolucion_linea_id = l.id",
            i2, 1, ct))
        {
            resultado[k] = resultado.GetValueOrDefault(k, Acumulado.Cero) with { ImpuestosDevuelto = Dec(x[0]) };
        }

        return resultado;
    }

    private static FilaDeVentas Fila(Guid? id, string? grupo, DateOnly? dia, Acumulado x)
    {
        var neta = x.Bruta - x.Cancelado - x.Devuelto;
        var impuestos = x.ImpuestosVenta - x.ImpuestosCancelado - x.ImpuestosDevuelto;
        return new FilaDeVentas(id, grupo, dia, x.Documentos, x.Bruta, x.Cancelado, x.Devuelto, neta, impuestos, neta - impuestos);
    }

    // ---- ventas por línea (producto, marca, categoría o con filtro de línea) ----

    private static (string Clave, string Uniones) LineaDe(string tipo, FiltroDeVentas f)
    {
        var clave = f.Agrupar switch
        {
            AgrupacionDeVentas.Producto => "l.concepto_id",
            AgrupacionDeVentas.Marca => "COALESCE(NULLIF(l.marca_nombre, ''), 'Sin marca')",
            AgrupacionDeVentas.Categoria => "COALESCE(NULLIF(l.categoria_nombre, ''), 'Sin categoría')",
            AgrupacionDeVentas.Vendedor => "d.vendedor_id",
            AgrupacionDeVentas.Turno => "d.turno_id",
            _ => "CAST(NULL AS CHAR)",
        };
        return (clave, tipo);
    }

    /// <summary>
    /// Valor de las líneas (base + impuestos) vendidas, canceladas y devueltas por grupo. La clave puede ser texto (marca, categoría) o identificador: se lee como texto y se vuelve a
    /// identificador solo cuando el grupo es un id.
    /// </summary>
    private async Task<Dictionary<string, Acumulado>> PorLineaAsync(AlcanceDeReporte a, DateTimeOffset ini, DateTimeOffset fin, FiltroDeVentas f, CancellationToken ct)
    {
        var clave = LineaDe(string.Empty, f).Clave;
        var seleccion = f.Agrupar is AgrupacionDeVentas.Marca or AgrupacionDeVentas.Categoria ? clave : $"CAST(BIN_TO_UUID({clave}) AS CHAR)";
        if (f.Agrupar is AgrupacionDeVentas.Dia)
        {
            seleccion = "CAST(NULL AS CHAR)";
        }

        var resultado = new Dictionary<string, Acumulado>(StringComparer.Ordinal);

        async Task<IReadOnlyList<(string K, decimal X, decimal Y, long N)>> LeerAsync(string campos, string desde, Condiciones c)
        {
            FiltrosDeDocumento(c, f.VendedorId, a.SoloUsuarioId, f.ClienteId, f.TurnoIds);
            FiltrosDeLinea(c, f.ConceptoId, f.Marca, f.Categoria);
            return await sql.ListarAsync(
                $"SELECT {seleccion}, {campos}" + desde + c.Sql + " GROUP BY 1",
                l => (K: l.IsDBNull(0) ? string.Empty : l.GetString(0), X: l.IsDBNull(1) ? 0m : Convert.ToDecimal(l.GetValue(1), CultureInfo.InvariantCulture), Y: l.IsDBNull(2) ? 0m : Convert.ToDecimal(l.GetValue(2), CultureInfo.InvariantCulture), N: l.IsDBNull(3) ? 0L : Convert.ToInt64(l.GetValue(3), CultureInfo.InvariantCulture)),
                ct, [.. c.Parametros]);
        }

        // Ventas: base, impuestos y documentos distintos.
        foreach (var x in await LeerAsync("SUM(l.base), 0, COUNT(DISTINCT d.id)", " FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id", Rango(a, "d", ini, fin)))
        {
            resultado[x.K] = resultado.GetValueOrDefault(x.K, Acumulado.Cero) with { Documentos = x.N, Bruta = x.X };
        }

        foreach (var x in await LeerAsync("SUM(i.monto), 0, 0", " FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id", Rango(a, "d", ini, fin)))
        {
            var o = resultado.GetValueOrDefault(x.K, Acumulado.Cero);
            resultado[x.K] = o with { Bruta = o.Bruta + x.X, ImpuestosVenta = x.X };
        }

        // Cancelaciones: el valor de las líneas del documento cancelado, en la fecha de la cancelación.
        foreach (var x in await LeerAsync("SUM(l.base), 0, 0", " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id", Rango(a, "c", ini, fin)))
        {
            var o = resultado.GetValueOrDefault(x.K, Acumulado.Cero);
            resultado[x.K] = o with { Cancelado = x.X };
        }

        foreach (var x in await LeerAsync("SUM(i.monto), 0, 0", " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id", Rango(a, "c", ini, fin)))
        {
            var o = resultado.GetValueOrDefault(x.K, Acumulado.Cero);
            resultado[x.K] = o with { Cancelado = o.Cancelado + x.X, ImpuestosCancelado = x.X };
        }

        // Devoluciones: importe y base de cada línea devuelta (la marca y la categoría son las de la línea vendida).
        foreach (var x in await LeerAsync(
            "SUM(dl.importe), SUM(dl.base), 0", " FROM ven_devolucion v JOIN ven_devolucion_linea dl ON dl.devolucion_id = v.id JOIN ven_documento_linea l ON l.id = dl.linea_id JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id", Rango(a, "v", ini, fin)))
        {
            var o = resultado.GetValueOrDefault(x.K, Acumulado.Cero);
            resultado[x.K] = o with { Devuelto = x.X, ImpuestosDevuelto = x.X - x.Y };
        }

        return resultado;
    }

    public async Task<FilasDeReporte<FilaDeVentas, TotalesDeVentas>> VentasAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeVentas filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var filas = new List<FilaDeVentas>();
        var porLinea = filtro.PorLinea;
        var lineaConFiltro = filtro.ConceptoId is not null || filtro.Marca is not null || filtro.Categoria is not null;
        switch (filtro.Agrupar)
        {
            case AgrupacionDeVentas.Dia:
                foreach (var dia in periodo.Dias)
                {
                    var acum = porLinea
                        ? (await PorLineaAsync(alcance, dia.Inicio, dia.Fin, filtro, cancelacion)).Values.Aggregate(Acumulado.Cero, Sumar)
                        : (await PorDocumentoAsync(alcance, dia.Inicio, dia.Fin, null, filtro, cancelacion)).Values.Aggregate(Acumulado.Cero, Sumar);
                    if (acum == Acumulado.Cero)
                    {
                        // IT-1338 (DEC-346): el día sin venta, cancelación ni devolución no sale como fila.
                        continue;
                    }

                    filas.Add(Fila(null, null, dia.Fecha, porLinea ? Centavos(acum) : acum));
                }

                break;
            case AgrupacionDeVentas.Turno or AgrupacionDeVentas.Vendedor when !porLinea || lineaConFiltro:
                var columna = filtro.Agrupar == AgrupacionDeVentas.Turno ? "turno_id" : "vendedor_id";
                if (!lineaConFiltro)
                {
                    foreach (var (k, x) in await PorDocumentoAsync(alcance, periodo.Inicio, periodo.FinExcluido, columna, filtro, cancelacion))
                    {
                        filas.Add(Fila(k == Guid.Empty ? null : k, null, null, x));
                    }
                }
                else
                {
                    foreach (var (k, x) in await PorLineaAsync(alcance, periodo.Inicio, periodo.FinExcluido, filtro, cancelacion))
                    {
                        filas.Add(Fila(Guid.TryParse(k, out var g) ? g : null, null, null, Centavos(x)));
                    }
                }

                break;
            default:
                foreach (var (k, x) in await PorLineaAsync(alcance, periodo.Inicio, periodo.FinExcluido, filtro, cancelacion))
                {
                    if (filtro.Agrupar == AgrupacionDeVentas.Producto)
                    {
                        filas.Add(Fila(Guid.TryParse(k, out var g) ? g : null, null, null, Centavos(x)));
                    }
                    else
                    {
                        filas.Add(Fila(null, k, null, Centavos(x)));
                    }
                }

                break;
        }

        // Totales de todo el filtro. Con filtro de línea son los de las filas; sin él, los de los documentos y la diferencia va a «redondeo».
        TotalesDeVentas totales;
        var sumaDeFilas = new TotalesDeVentas(
            filas.Sum(f => f.Documentos), filas.Sum(f => f.VentaBruta), filas.Sum(f => f.Cancelado), filas.Sum(f => f.Devuelto), filas.Sum(f => f.VentaNeta), filas.Sum(f => f.Impuestos), filas.Sum(f => f.VentaNetaSinImpuesto), 0m);
        if (lineaConFiltro || !porLinea)
        {
            totales = sumaDeFilas with { Documentos = lineaConFiltro && filtro.Agrupar != AgrupacionDeVentas.Dia ? await DocumentosDistintosAsync(alcance, periodo, filtro, cancelacion) : sumaDeFilas.Documentos };
        }
        else
        {
            var global = (await PorDocumentoAsync(alcance, periodo.Inicio, periodo.FinExcluido, null, filtro, cancelacion)).Values.Aggregate(Acumulado.Cero, Sumar);
            var g = Fila(null, null, null, global);
            totales = new TotalesDeVentas(g.Documentos, g.VentaBruta, g.Cancelado, g.Devuelto, g.VentaNeta, g.Impuestos, g.VentaNetaSinImpuesto, g.VentaNeta - sumaDeFilas.VentaNeta);
        }

        var ordenadas = Ordenar(filas, pagina.Orden);
        if (filtro.Agrupar == AgrupacionDeVentas.Producto)
        {
            ordenadas = await ConDescripcionesAsync(alcance, ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar).ToList(), cancelacion);
            return new FilasDeReporte<FilaDeVentas, TotalesDeVentas>(ordenadas, filas.Count, totales);
        }

        return new FilasDeReporte<FilaDeVentas, TotalesDeVentas>([.. ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar)], filas.Count, totales);
    }

    private static Acumulado Sumar(Acumulado x, Acumulado y) =>
        new(x.Documentos + y.Documentos, x.Bruta + y.Bruta, x.ImpuestosVenta + y.ImpuestosVenta, x.Cancelado + y.Cancelado, x.ImpuestosCancelado + y.ImpuestosCancelado, x.Devuelto + y.Devuelto, x.ImpuestosDevuelto + y.ImpuestosDevuelto);

    /// <summary>Cada grupo mostrado se lleva a centavos, mitad hacia arriba (DEC-142); documentos no se redondea.</summary>
    private static Acumulado Centavos(Acumulado x) =>
        new(x.Documentos, Redondear(x.Bruta), Redondear(x.ImpuestosVenta), Redondear(x.Cancelado), Redondear(x.ImpuestosCancelado), Redondear(x.Devuelto), Redondear(x.ImpuestosDevuelto));

    private static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

    private async Task<long> DocumentosDistintosAsync(AlcanceDeReporte a, PeriodoDeReporte p, FiltroDeVentas f, CancellationToken ct)
    {
        var c = Rango(a, "d", p.Inicio, p.FinExcluido);
        FiltrosDeDocumento(c, f.VendedorId, a.SoloUsuarioId, f.ClienteId, f.TurnoIds);
        FiltrosDeLinea(c, f.ConceptoId, f.Marca, f.Categoria);
        return await sql.ContarAsync("SELECT COUNT(DISTINCT d.id) FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id" + c.Sql, ct, [.. c.Parametros]);
    }

    /// <summary>Orden por una columna del reporte; el desempate es siempre la clave del grupo, para que una página no repita ni salte filas.</summary>
    private static List<FilaDeVentas> Ordenar(List<FilaDeVentas> filas, string? orden)
    {
        var texto = string.IsNullOrWhiteSpace(orden) ? "dia" : orden;
        var desc = texto.StartsWith('-');
        var clave = desc ? texto[1..] : texto;
        Func<FilaDeVentas, IComparable?> sel = clave switch
        {
            "documentos" => f => f.Documentos,
            "ventaBruta" => f => f.VentaBruta,
            "cancelado" => f => f.Cancelado,
            "devuelto" => f => f.Devuelto,
            "ventaNeta" => f => f.VentaNeta,
            "impuestos" => f => f.Impuestos,
            "ventaNetaSinImpuesto" => f => f.VentaNetaSinImpuesto,
            "producto" or "marca" or "categoria" => f => f.Grupo,
            _ => f => f.Dia,
        };
        var ordenadas = desc ? filas.OrderByDescending(sel, Comparer<IComparable?>.Create(Comparar)) : filas.OrderBy(sel, Comparer<IComparable?>.Create(Comparar));
        return [.. ordenadas.ThenBy(f => f.Dia).ThenBy(f => f.GrupoId).ThenBy(f => f.Grupo, StringComparer.Ordinal)];
    }

    private static int Comparar(IComparable? x, IComparable? y) =>
        (x, y) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string a, string b) => string.CompareOrdinal(a, b),
            _ => x.CompareTo(y),
        };

    /// <summary>Nombre del producto: el de su última venta (código y descripción copiados en la línea).</summary>
    private async Task<List<FilaDeVentas>> ConDescripcionesAsync(AlcanceDeReporte a, List<FilaDeVentas> filas, CancellationToken ct)
    {
        var resultado = new List<FilaDeVentas>();
        foreach (var f in filas)
        {
            var nombre = f.GrupoId is { } id ? (await UltimaDescripcionAsync(a, id, ct))?.Nombre : null;
            resultado.Add(f with { Grupo = nombre ?? f.Grupo });
        }

        return resultado;
    }

    private async Task<(string Codigo, string Nombre, string Marca, string Categoria, string Unidad)?> UltimaDescripcionAsync(AlcanceDeReporte a, Guid conceptoId, CancellationToken ct)
    {
        var c = Base(a, "l");
        c.Sql += " AND l.concepto_id = @conc ORDER BY l.creado_en DESC, l.id DESC LIMIT 1";
        c.Parametros.Add(("@conc", conceptoId));
        var filas = await sql.ListarAsync(
            "SELECT l.codigo, l.descripcion, COALESCE(NULLIF(l.marca_nombre, ''), 'Sin marca'), COALESCE(NULLIF(l.categoria_nombre, ''), 'Sin categoría'), l.unidad_nombre FROM ven_documento_linea l" + c.Sql,
            l => (l.GetString(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4)), ct, [.. c.Parametros]);
        return filas.Count == 0 ? null : (filas[0].Item1, filas[0].Item2, filas[0].Item3, filas[0].Item4, filas[0].Item5);
    }
}
