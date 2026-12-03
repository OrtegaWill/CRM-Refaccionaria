using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Descuentos, descuentos autorizados, correcciones, más vendidos y vendedores de <see cref="ConsultasVentasParaReportes"/>.</summary>
public sealed partial class ConsultasVentasParaReportes
{
    // ---- vendedores ----

    public async Task<FilasDeReporte<FilaDeVendedor, TotalesDeVendedores>> VendedoresAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, Guid? vendedorId, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(pagina);
        var filtro = new FiltroDeVentas(AgrupacionDeVentas.Vendedor, vendedorId);
        var porDocumento = await PorDocumentoAsync(alcance, periodo.Inicio, periodo.FinExcluido, "vendedor_id", filtro, cancelacion);

        // Descuento (Σ descuento_total) y su base (descuento + total, o + subtotal si los precios van sin impuesto), y número de devoluciones.
        var v = Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(v, vendedorId, alcance.SoloUsuarioId, null, null);
        var descuentos = (await AgruparAsync(
            "SELECT d.vendedor_id, SUM(d.descuento_total), SUM(d.descuento_total + CASE WHEN d.precios_con_impuesto = 0 THEN d.subtotal ELSE d.total END)", " FROM ven_documento d", v, 2, cancelacion))
            .ToDictionary(x => x.Clave, x => (Descuento: Dec(x.Valores[0]), Base: Dec(x.Valores[1])));
        var dv = Rango(alcance, "v", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(dv, vendedorId, alcance.SoloUsuarioId, null, null);
        var devoluciones = (await AgruparAsync("SELECT d.vendedor_id, COUNT(*)", " FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id", dv, 1, cancelacion))
            .ToDictionary(x => x.Clave, x => Ent(x.Valores[0]));

        var filas = porDocumento.Where(x => x.Key != Guid.Empty).Select(x =>
        {
            var d = descuentos.GetValueOrDefault(x.Key);
            var a = x.Value;
            var neta = a.Bruta - a.Cancelado - a.Devuelto;
            return new FilaDeVendedor(x.Key, a.Documentos, a.Bruta, a.Cancelado, a.Devuelto, neta, d.Descuento, Porcentaje(d.Descuento, d.Base), devoluciones.GetValueOrDefault(x.Key), Porcentaje(a.Devuelto, a.Bruta));
        }).ToList();

        var ordenadas = Ordenar(filas, pagina.Orden, VendedorSel);
        var tD = descuentos.Values.Sum(x => x.Descuento);
        var tB = descuentos.Values.Sum(x => x.Base);
        var totales = new TotalesDeVendedores(
            filas.Sum(f => f.Documentos), filas.Sum(f => f.VentaBruta), filas.Sum(f => f.Cancelado), filas.Sum(f => f.Devuelto), filas.Sum(f => f.VentaNeta), tD, Porcentaje(tD, tB),
            filas.Sum(f => f.Devoluciones), Porcentaje(filas.Sum(f => f.Devuelto), filas.Sum(f => f.VentaBruta)));
        return new FilasDeReporte<FilaDeVendedor, TotalesDeVendedores>([.. ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar)], filas.Count, totales);
    }

    private static decimal? Porcentaje(decimal parte, decimal divisor) => divisor > 0 ? Math.Round(100m * parte / divisor, 2, MidpointRounding.AwayFromZero) : null;

    private static IComparable? VendedorSel(FilaDeVendedor f, string clave) =>
        clave switch
        {
            "documentos" => f.Documentos,
            "ventaBruta" => f.VentaBruta,
            "cancelado" => f.Cancelado,
            "devuelto" => f.Devuelto,
            "descuento" => f.Descuento,
            "descuentoPromedio" => f.DescuentoPromedio,
            "devoluciones" => f.Devoluciones,
            "porcentajeDevuelto" => f.PorcentajeDevuelto,
            _ => f.VentaNeta,
        };

    /// <summary>Orden genérico: por la columna pedida y, al empatar, por una clave única (para que una página no repita ni salte filas).</summary>
    private static List<T> Ordenar<T>(List<T> filas, string? orden, Func<T, string, IComparable?> sel)
        where T : notnull
    {
        var texto = string.IsNullOrWhiteSpace(orden) ? "-ventaNeta" : orden;
        var desc = texto.StartsWith('-');
        var clave = desc ? texto[1..] : texto;
        var comparador = Comparer<IComparable?>.Create(Comparar);
        var ordenadas = desc ? filas.OrderByDescending(f => sel(f, clave), comparador) : filas.OrderBy(f => sel(f, clave), comparador);
        return [.. ordenadas.ThenBy(f => f.ToString(), StringComparer.Ordinal)];
    }

    // ---- descuentos ----

    public async Task<FilasDeReporte<FilaDeDescuento, TotalesDeDescuentos>> DescuentosAsync(AlcanceDeReporte alcance, PeriodoDeReporte periodo, Guid? vendedorId, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(pagina);
        var tipos = new Dictionary<string, (long Lineas, decimal Otorgado, decimal Cancelado)>(StringComparer.Ordinal);

        var v = Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(v, vendedorId, alcance.SoloUsuarioId, null, null);
        v.Sql += " AND l.descuento_tipo <> 'ninguno'";
        foreach (var x in await sql.ListarAsync(
            "SELECT l.descuento_tipo, COUNT(*), SUM(l.descuento_monto) FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id" + v.Sql + " GROUP BY 1",
            l => (Tipo: l.GetString(0), Lineas: l.GetInt64(1), Monto: l.GetDecimal(2)), cancelacion, [.. v.Parametros]))
        {
            tipos[x.Tipo] = (x.Lineas, x.Monto, 0m);
        }

        var c = Rango(alcance, "c", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(c, vendedorId, alcance.SoloUsuarioId, null, null);
        c.Sql += " AND l.descuento_tipo <> 'ninguno'";
        foreach (var x in await sql.ListarAsync(
            "SELECT l.descuento_tipo, SUM(l.descuento_monto) FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id" + c.Sql + " GROUP BY 1",
            l => (Tipo: l.GetString(0), Monto: l.GetDecimal(1)), cancelacion, [.. c.Parametros]))
        {
            var o = tipos.GetValueOrDefault(x.Tipo);
            tipos[x.Tipo] = (o.Lineas, o.Otorgado, x.Monto);
        }

        var filas = tipos.Select(x => new FilaDeDescuento(x.Key, x.Value.Lineas, Redondear(x.Value.Otorgado), Redondear(x.Value.Cancelado), Redondear(x.Value.Otorgado) - Redondear(x.Value.Cancelado))).ToList();

        // «redondeo» lleva Σ descuento_total de los documentos (menos el de los cancelados) a la suma de las filas, para que Σ filas + redondeo = total.
        var td = Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(td, vendedorId, alcance.SoloUsuarioId, null, null);
        var totalVenta = Dec(await sql.EscalarAsync("SELECT COALESCE(SUM(d.descuento_total), 0) FROM ven_documento d" + td.Sql, cancelacion, [.. td.Parametros]));
        var tc = Rango(alcance, "c", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(tc, vendedorId, alcance.SoloUsuarioId, null, null);
        var totalCancelado = Dec(await sql.EscalarAsync("SELECT COALESCE(SUM(d.descuento_total), 0) FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id" + tc.Sql, cancelacion, [.. tc.Parametros]));
        var neto = totalVenta - totalCancelado;
        var totales = new TotalesDeDescuentos(filas.Sum(f => f.Lineas), filas.Sum(f => f.Otorgado), filas.Sum(f => f.Cancelado), neto, neto - filas.Sum(f => f.Neto));
        var ordenadas = Ordenar(filas, pagina.Orden, (f, k) => k switch { "tipo" => f.Tipo, "lineas" => f.Lineas, "otorgado" => f.Otorgado, "cancelado" => f.Cancelado, _ => f.Neto });
        return new FilasDeReporte<FilaDeDescuento, TotalesDeDescuentos>([.. ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar)], filas.Count, totales);
    }

    // ---- descuentos autorizados ----

    public async Task<FilasDeReporte<FilaDeDescuentoAutorizado, TotalesDeDescuentosAutorizados>> DescuentosAutorizadosAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeDescuentosAutorizados filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var c = Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido);
        FiltrosDeDocumento(c, filtro.VendedorId, alcance.SoloUsuarioId, null, null);
        c.Sql += filtro.Excepcion is null ? " AND a.excepcion IN ('descuento', 'precio')" : " AND a.excepcion = @exc";
        if (filtro.Excepcion is not null)
        {
            c.Parametros.Add(("@exc", filtro.Excepcion));
        }

        if (filtro.AutorizadorId is { } aut)
        {
            c.Sql += " AND a.autorizador_id = @aut";
            c.Parametros.Add(("@aut", aut));
        }

        const string desde = " FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id JOIN ven_documento_linea_autorizacion a ON a.linea_id = l.id";
        var cancelada = "EXISTS (SELECT 1 FROM ven_cancelacion x WHERE x.documento_id = d.id AND x.empresa_id = d.empresa_id)";
        var texto = string.IsNullOrWhiteSpace(pagina.Orden) ? "-fecha" : pagina.Orden;
        var desc = texto.StartsWith('-');
        var columna = (desc ? texto[1..] : texto) switch
        {
            "folio" => "d.folio",
            "cliente" => "d.cliente_nombre",
            "codigo" => "l.codigo",
            "descripcion" => "l.descripcion",
            "cantidad" => "l.cantidad",
            "excepcion" => "a.excepcion",
            "precioLista" => "l.precio_lista",
            "precioAplicado" => "l.precio_aplicado",
            "descuentoPorcentaje" => "l.descuento_porcentaje",
            "descuentoMonto" => "l.descuento_monto",
            "heredada" => "a.heredada",
            "cancelada" => cancelada,
            _ => "d.creado_en",
        };
        var filas = await sql.ListarAsync(
            "SELECT d.id, l.id, d.creado_en, d.folio, d.cliente_id, d.cliente_nombre, d.vendedor_id, l.codigo, l.descripcion, l.cantidad, a.excepcion, l.precio_lista, l.precio_aplicado, l.descuento_porcentaje, l.descuento_monto, a.autorizador_id, a.heredada, "
            + cancelada + desde + c.Sql + $" ORDER BY {columna} {(desc ? "DESC" : "ASC")}, d.id, l.id, a.id LIMIT @n OFFSET @o",
            l => new FilaDeDescuentoAutorizado(
                l.GetGuid(0), l.GetGuid(1), Plataforma.Compartido.Datos.ComandosSql.Fecha(l, 2), l.GetString(3), l.GetGuid(4), l.GetString(5), l.GetGuid(6), l.GetString(7), l.GetString(8), l.GetDecimal(9), l.GetString(10),
                l.GetDecimal(11), l.GetDecimal(12), l.GetDecimal(13), l.GetDecimal(14), l.GetGuid(15), l.GetBoolean(16), l.GetBoolean(17)),
            cancelacion, [.. c.Parametros, ("@n", pagina.Tomar), ("@o", pagina.Saltar)]);
        var totales = (await sql.ListarAsync("SELECT COUNT(*), COALESCE(SUM(l.descuento_monto), 0)" + desde + c.Sql, l => (N: l.GetInt64(0), M: l.GetDecimal(1)), cancelacion, [.. c.Parametros])).Single();
        return new FilasDeReporte<FilaDeDescuentoAutorizado, TotalesDeDescuentosAutorizados>(filas, (int)totales.N, new TotalesDeDescuentosAutorizados(totales.N, Redondear(totales.M)));
    }

    // ---- cancelaciones y devoluciones ----

    private sealed record Correccion(FilaDeCorreccion Fila, Guid MotivoId, Guid? AutorizacionId, Guid? PlazoId);

    public async Task<FilasDeReporte<FilaDeCorreccion, TotalesDeCorrecciones>> CorreccionesAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeCorrecciones filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var todas = new List<Correccion>();
        if (filtro.Tipo is null or "cancelacion")
        {
            var c = Rango(alcance, "c", periodo.Inicio, periodo.FinExcluido);
            FiltrosDeDocumento(c, filtro.VendedorId, alcance.SoloUsuarioId, null, null);
            if (filtro.MotivoId is { } m)
            {
                c.Sql += " AND c.motivo_id = @mot";
                c.Parametros.Add(("@mot", m));
            }

            todas.AddRange(await sql.ListarAsync(
                "SELECT c.id, c.documento_id, c.creado_en, d.folio, d.creado_en, d.cliente_id, d.cliente_nombre, d.vendedor_id, c.importe, c.importe_reembolsado, c.saldo_favor_generado, c.motivo_id, c.autorizacion_id FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id" + c.Sql,
                l =>
                {
                    var importe = l.GetDecimal(8);
                    var reembolsado = l.GetDecimal(9);
                    var favor = l.GetDecimal(10);
                    var fecha = Plataforma.Compartido.Datos.ComandosSql.Fecha(l, 2);
                    return new Correccion(
                        new FilaDeCorreccion(l.GetGuid(0), l.GetGuid(1), fecha, "cancelacion", null, l.GetString(3), Plataforma.Compartido.Datos.ComandosSql.Fecha(l, 4), l.GetGuid(5), l.GetString(6), l.GetGuid(7), importe, reembolsado, favor, importe - reembolsado - favor, null, null, null, fecha),
                        l.GetGuid(11), Plataforma.Compartido.Datos.ComandosSql.GuidONulo(l, 12), null);
                },
                cancelacion, [.. c.Parametros]));
        }

        if (filtro.Tipo is null or "devolucion")
        {
            var c = Rango(alcance, "v", periodo.Inicio, periodo.FinExcluido);
            FiltrosDeDocumento(c, filtro.VendedorId, alcance.SoloUsuarioId, null, null);
            if (filtro.MotivoId is { } m)
            {
                c.Sql += " AND v.motivo_id = @mot";
                c.Parametros.Add(("@mot", m));
            }

            todas.AddRange(await sql.ListarAsync(
                "SELECT v.id, v.documento_id, v.creado_en, v.folio, d.folio, d.creado_en, d.cliente_id, d.cliente_nombre, d.vendedor_id, v.importe, v.importe_reembolsado, v.importe_saldo_favor, v.motivo_id, v.autorizacion_id, v.autorizacion_plazo_id FROM ven_devolucion v JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id" + c.Sql,
                l =>
                {
                    var importe = l.GetDecimal(9);
                    var reembolsado = l.GetDecimal(10);
                    var favor = l.GetDecimal(11);
                    var fecha = Plataforma.Compartido.Datos.ComandosSql.Fecha(l, 2);
                    return new Correccion(
                        new FilaDeCorreccion(l.GetGuid(0), l.GetGuid(1), fecha, "devolucion", l.GetString(3), l.GetString(4), Plataforma.Compartido.Datos.ComandosSql.Fecha(l, 5), l.GetGuid(6), l.GetString(7), l.GetGuid(8), importe, reembolsado, favor, importe - reembolsado - favor, null, null, null, fecha),
                        l.GetGuid(12), Plataforma.Compartido.Datos.ComandosSql.GuidONulo(l, 13), Plataforma.Compartido.Datos.ComandosSql.GuidONulo(l, 14));
                },
                cancelacion, [.. c.Parametros]));
        }

        // Los autorizadores salen de la autorización consumida (CORE); se filtran y se muestran con esa resolución.
        var ids = todas.SelectMany(x => new[] { x.AutorizacionId, x.PlazoId }).Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        var resoluciones = ids.Count == 0 ? new Dictionary<Guid, ResolucionDeAutorizacion>() : new Dictionary<Guid, ResolucionDeAutorizacion>(await autorizaciones.ResolucionesAsync(ids, cancelacion));
        var conAutorizador = todas.Select(x => x with
        {
            Fila = x.Fila with
            {
                AutorizadorId = x.AutorizacionId is { } a && resoluciones.TryGetValue(a, out var ra) ? ra.AutorizadorId : null,
                AutorizadorPlazoId = x.PlazoId is { } p && resoluciones.TryGetValue(p, out var rp) ? rp.AutorizadorId : null,
            },
        }).ToList();
        if (filtro.AutorizadorId is { } filtroAut)
        {
            conAutorizador = [.. conAutorizador.Where(x => x.Fila.AutorizadorId == filtroAut || x.Fila.AutorizadorPlazoId == filtroAut)];
        }

        var filas = conAutorizador.Select(x => x.Fila).ToList();
        var totales = new TotalesDeCorrecciones(
            filas.Count(f => f.Tipo == "cancelacion"), filas.Where(f => f.Tipo == "cancelacion").Sum(f => f.Importe), filas.Count(f => f.Tipo == "devolucion"), filas.Where(f => f.Tipo == "devolucion").Sum(f => f.Importe),
            filas.Sum(f => f.Importe), filas.Sum(f => f.Reembolsado), filas.Sum(f => f.ASaldoFavor), filas.Sum(f => f.SinDinero));

        var texto = string.IsNullOrWhiteSpace(pagina.Orden) ? "-fecha" : pagina.Orden;
        var desc = texto.StartsWith('-');
        var clave = desc ? texto[1..] : texto;
        var comparador = Comparer<IComparable?>.Create(Comparar);
        Func<FilaDeCorreccion, IComparable?> sel = clave switch
        {
            "tipo" => f => f.Tipo,
            "folio" => f => f.Folio,
            "folioVenta" => f => f.FolioVenta,
            "fechaVenta" => f => f.FechaVenta,
            "cliente" => f => f.Cliente,
            "importe" => f => f.Importe,
            "reembolsado" => f => f.Reembolsado,
            "aSaldoFavor" => f => f.ASaldoFavor,
            "sinDinero" => f => f.SinDinero,
            "registro" => f => f.Registro,
            _ => f => f.Fecha,
        };
        var ordenadas = (desc ? filas.OrderByDescending(sel, comparador) : filas.OrderBy(sel, comparador)).ThenBy(f => f.Id).ToList();
        var pag = ordenadas.Skip(pagina.Saltar).Take(pagina.Tomar).ToList();
        var descripciones = new Dictionary<Guid, string?>();
        var motivos2 = conAutorizador.ToDictionary(x => x.Fila.Id, x => x.MotivoId);
        var resultado = new List<FilaDeCorreccion>();
        foreach (var f in pag)
        {
            var motivoId = motivos2[f.Id];
            if (!descripciones.TryGetValue(motivoId, out var texto2))
            {
                texto2 = await motivos.DescripcionAsync(alcance.EmpresaId, motivoId, cancelacion);
                descripciones[motivoId] = texto2;
            }

            resultado.Add(f with { Motivo = texto2 });
        }

        return new FilasDeReporte<FilaDeCorreccion, TotalesDeCorrecciones>(resultado, filas.Count, totales);
    }

    // ---- más vendidos ----

    public async Task<FilasDeReporte<FilaDeMasVendido, TotalesDeMasVendidos>> MasVendidosAsync(
        AlcanceDeReporte alcance, PeriodoDeReporte periodo, FiltroDeMasVendidos filtro, PaginaDeReporte pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var mapa = new Dictionary<Guid, (decimal Cantidad, decimal Valor, long Documentos)>();

        void Filtros(Condiciones c)
        {
            FiltrosDeDocumento(c, null, alcance.SoloUsuarioId, null, null);
            FiltrosDeLinea(c, null, filtro.Marca, filtro.Categoria);
            if (filtro.TipoConcepto is not null)
            {
                c.Sql += " AND l.tipo_concepto = @tc";
                c.Parametros.Add(("@tc", filtro.TipoConcepto));
            }
        }

        async Task SumarAsync(string campos, string desde, Condiciones c, int signo, bool cuentaDocumentos)
        {
            Filtros(c);
            foreach (var x in await sql.ListarAsync(
                $"SELECT l.concepto_id, {campos}" + desde + c.Sql + " GROUP BY 1",
                l => (Id: l.GetGuid(0), Cantidad: l.GetDecimal(1), Valor: l.GetDecimal(2), Docs: l.GetInt64(3)), cancelacion, [.. c.Parametros]))
            {
                var o = mapa.GetValueOrDefault(x.Id);
                mapa[x.Id] = (o.Cantidad + signo * x.Cantidad, o.Valor + signo * x.Valor, o.Documentos + (cuentaDocumentos ? x.Docs : 0));
            }
        }

        const string vL = " FROM ven_documento d JOIN ven_documento_linea l ON l.documento_id = d.id";
        const string cL = " FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id AND d.empresa_id = c.empresa_id JOIN ven_documento_linea l ON l.documento_id = d.id";
        await SumarAsync("SUM(l.cantidad), SUM(l.base), COUNT(DISTINCT d.id)", vL, Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido), 1, true);
        await SumarAsync("CAST(0 AS DECIMAL(18,6)), SUM(i.monto), 0", vL + " JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id", Rango(alcance, "d", periodo.Inicio, periodo.FinExcluido), 1, false);
        await SumarAsync("SUM(l.cantidad), SUM(l.base), 0", cL, Rango(alcance, "c", periodo.Inicio, periodo.FinExcluido), -1, false);
        await SumarAsync("CAST(0 AS DECIMAL(18,6)), SUM(i.monto), 0", cL + " JOIN ven_documento_linea_impuesto i ON i.linea_id = l.id", Rango(alcance, "c", periodo.Inicio, periodo.FinExcluido), -1, false);
        await SumarAsync(
            "SUM(dl.cantidad), SUM(dl.importe), 0", " FROM ven_devolucion v JOIN ven_devolucion_linea dl ON dl.devolucion_id = v.id JOIN ven_documento_linea l ON l.id = dl.linea_id JOIN ven_documento d ON d.id = v.documento_id AND d.empresa_id = v.empresa_id",
            Rango(alcance, "v", periodo.Inicio, periodo.FinExcluido), -1, false);

        var positivos = mapa.Where(x => x.Value.Cantidad > 0).Select(x => (Id: x.Key, x.Value.Cantidad, Valor: Redondear(x.Value.Valor), x.Value.Documentos)).ToList();
        var porCantidad = filtro.Por == "cantidad" || pagina.Orden?.EndsWith("cantidadNeta", StringComparison.Ordinal) == true;
        var ordenados = (porCantidad ? positivos.OrderByDescending(x => x.Cantidad) : positivos.OrderByDescending(x => x.Valor)).ThenBy(x => x.Id).ToList();
        var pag = ordenados.Skip(pagina.Saltar).Take(pagina.Tomar).ToList();
        var filas = new List<FilaDeMasVendido>();
        foreach (var x in pag)
        {
            var d = await UltimaDescripcionAsync(alcance, x.Id, cancelacion);
            filas.Add(new FilaDeMasVendido(x.Id, d?.Codigo ?? string.Empty, d?.Nombre ?? string.Empty, d?.Marca ?? string.Empty, d?.Categoria ?? string.Empty, d?.Unidad ?? string.Empty, x.Cantidad, x.Valor, x.Documentos));
        }

        return new FilasDeReporte<FilaDeMasVendido, TotalesDeMasVendidos>(filas, positivos.Count, new TotalesDeMasVendidos(positivos.Sum(x => x.Valor), positivos.Sum(x => x.Documentos)));
    }
}
