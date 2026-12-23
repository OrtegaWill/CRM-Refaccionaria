using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Un renglón de <c>GET /ven/documentos</c> (SPEC-VEN-001 §6.1, «Consultar»).</summary>
public sealed record ElementoDeDocumento(
    Guid Id, string Folio, string Estado, PersonaNombrada Cliente, PersonaNombrada Vendedor, decimal Total, decimal SaldoPorPagar, bool ACredito, DateTimeOffset CreadoEn, UnidadDelDocumento? Unidad = null);

/// <summary>Filtros de <c>GET /ven/documentos</c>. <c>Desde</c> y <c>Hasta</c> son instantes; <c>DiaDesde</c> y <c>DiaHasta</c>, días completos en la zona de la sucursal; todos incluidos. <see cref="SoloDe"/> limita a los documentos de un vendedor (quien no tiene <c>rep.ventas.consultar</c> ve los suyos, salvo por folio exacto; duda T10).</summary>
public sealed record FiltroDeDocumentos(
    string? Folio, Guid? ClienteId, string? Estado, DateTimeOffset? Desde, DateTimeOffset? Hasta, bool? PendienteDeCobro, bool? ACredito, bool Ascendente, Guid? SoloDe,
    DateOnly? DiaDesde = null, DateOnly? DiaHasta = null, Guid? UnidadId = null);

/// <summary>
/// Lectura de documentos de venta: el detalle, la lista y los pendientes de cobro. Siempre de la empresa y la sucursal de la sesión: uno de otra es nulo y quien llama responde 404.
/// Todo lo que devuelve es la copia guardada al vender (BR-VEN-007): no vuelve a preguntar el precio, el nombre ni el costo del concepto.
/// </summary>
public sealed class ConsultarDocumentos(IContextoOperacion contexto, ComandosSql sql, IUsuarios usuarios, IMotivos motivos, IPeriodosDeReporte periodos) : IConsultaDeDocumentos
{
    private const string PendienteDeCobro = "estado = 'confirmado' AND a_credito = 0 AND saldo_por_pagar > 0";

    private sealed record Encabezado(
        Guid Id, string Folio, string Estado, string Clase, string? OrigenTipo, Guid? OrigenId, Guid ClienteId, string ClienteNombre, Guid VendedorId, Guid? TurnoId, string Moneda,
        bool PreciosConImpuesto, decimal Subtotal, decimal DescuentoTotal, decimal Impuestos, decimal Total, bool ACredito, decimal ImporteACredito, decimal ImportePagado, decimal SaldoPorPagar,
        decimal ImporteDevuelto, int Version, DateTimeOffset CreadoEn, UnidadDelDocumento? Unidad);

    private const string ColumnasDeEncabezado =
        "id, folio, estado, clase, origen_tipo, origen_id, cliente_id, cliente_nombre, vendedor_id, turno_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, a_credito, "
        + "importe_a_credito, importe_pagado, saldo_por_pagar, importe_devuelto, version, creado_en, unidad_id, unidad_identificador, unidad_descripcion";

    private static Encabezado LeerEncabezado(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), Utiles.TextoONulo(l, 4), Utiles.GuidONulo(l, 5), l.GetGuid(6), l.GetString(7), l.GetGuid(8), Utiles.GuidONulo(l, 9), l.GetString(10),
        l.GetBoolean(11), l.GetDecimal(12), l.GetDecimal(13), l.GetDecimal(14), l.GetDecimal(15), l.GetBoolean(16), l.GetDecimal(17), l.GetDecimal(18), l.GetDecimal(19), l.GetDecimal(20),
        l.GetInt32(21), ComandosSql.Fecha(l, 22),
        Utiles.GuidONulo(l, 23) is { } unidad ? new UnidadDelDocumento(unidad, l.GetString(24), l.GetString(25)) : null); // la copia guardada (BR-VEN-007), nunca TER

    public async Task<DocumentoVentaDetalle?> ObtenerAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        (string, object?)[] p = [("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var encabezado = await sql.PrimeroAsync($"SELECT {ColumnasDeEncabezado} FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s", LeerEncabezado, cancelacion, p);
        if (encabezado is null)
        {
            return null;
        }

        const string LineasDelDocumento = "(SELECT id FROM ven_documento_linea WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s)";
        var impuestos = (await sql.ListarAsync(
            $"SELECT linea_id, clave, nombre, tasa, monto FROM ven_documento_linea_impuesto WHERE empresa_id = @e AND linea_id IN {LineasDelDocumento} ORDER BY linea_id, numero",
            l => (Linea: l.GetGuid(0), Impuesto: new ImpuestoCalculado(l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4))), cancelacion, p)).ToLookup(x => x.Linea, x => x.Impuesto);
        var autorizaciones = await sql.ListarAsync(
            $"SELECT linea_id, accion, autorizacion_id, autorizador_id, heredada FROM ven_documento_linea_autorizacion WHERE empresa_id = @e AND linea_id IN {LineasDelDocumento} ORDER BY linea_id, excepcion",
            l => (Linea: l.GetGuid(0), Accion: l.GetString(1), Autorizacion: l.GetGuid(2), Autorizador: Utiles.GuidONulo(l, 3), Heredada: l.GetBoolean(4)), cancelacion, p);
        var personas = await usuarios.ObtenerAsync([encabezado.VendedorId, .. autorizaciones.Where(a => a.Autorizador is not null).Select(a => a.Autorizador!.Value)], cancelacion);
        PersonaNombrada Persona(Guid id) => new(id, personas.TryGetValue(id, out var u) ? u.Nombre : string.Empty);
        var porLinea = autorizaciones.ToLookup(a => a.Linea, a => new AutorizacionDeLinea(a.Accion, a.Autorizacion, a.Autorizador is { } quien ? Persona(quien) : new PersonaNombrada(Guid.Empty, string.Empty), a.Heredada));

        var lineas = await sql.ListarAsync(
            "SELECT id, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, descuento_tipo, descuento_porcentaje, descuento_monto, "
            + "precio_aplicado, base, importe, costo_unitario, almacen_id, surtida_por_origen, cantidad_devuelta, precio_origen FROM ven_documento_linea WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
            l =>
            {
                var id = l.GetGuid(0);
                var cantidad = l.GetDecimal(7);
                var baseGravable = l.GetDecimal(14);
                var costo = Utiles.DecimalONulo(l, 16);
                return new LineaDeDocumento(
                    id, l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetString(4), new UnidadCopiada(l.GetString(5), l.GetString(6)), cantidad, l.GetGuid(8), l.GetDecimal(9),
                    new DescuentoElegido(l.GetString(10), l.GetDecimal(11), l.GetDecimal(12)), l.GetDecimal(13), baseGravable, [.. impuestos[id]], l.GetDecimal(15), costo, Margen(baseGravable, cantidad, costo),
                    Utiles.GuidONulo(l, 17), l.GetBoolean(18), l.GetDecimal(19), [.. porLinea[id]], Utiles.TextoONulo(l, 20));
            },
            cancelacion, p);

        // SPEC-VEN-003 duda T10: la cancelación y lo devuelto, para recuperar una respuesta perdida.
        CancelacionDeDocumento? cancelacionDelDocumento = null;
        if (encabezado.Estado == "cancelado")
        {
            var cancelada = await sql.ListarAsync(
                "SELECT id, motivo_id, creado_en FROM ven_cancelacion WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s",
                l => (Id: l.GetGuid(0), Motivo: l.GetGuid(1), En: ComandosSql.Fecha(l, 2)), cancelacion, p);
            if (cancelada.Count > 0)
            {
                cancelacionDelDocumento = new CancelacionDeDocumento(cancelada[0].Id, await motivos.DescripcionAsync(sesion.EmpresaId, cancelada[0].Motivo, cancelacion) ?? string.Empty, cancelada[0].En);
            }
        }

        var devueltoPorCompleto = encabezado.ImporteDevuelto > 0 && lineas.Count > 0 && lineas.All(x => x.CantidadDevuelta == x.Cantidad);

        return new DocumentoVentaDetalle(
            encabezado.Id, encabezado.Folio, encabezado.Estado, encabezado.Clase,
            encabezado.OrigenTipo is { } tipo && encabezado.OrigenId is { } origen ? new OrigenDeDocumento(tipo, origen) : null,
            new PersonaNombrada(encabezado.ClienteId, encabezado.ClienteNombre), Persona(encabezado.VendedorId), encabezado.TurnoId, encabezado.Moneda, encabezado.PreciosConImpuesto,
            encabezado.Subtotal, encabezado.DescuentoTotal, encabezado.Impuestos, encabezado.Total, encabezado.ACredito, encabezado.ImporteACredito, encabezado.SaldoPorPagar, lineas, cancelacionDelDocumento,
            new DevueltoDeDocumento(encabezado.ImporteDevuelto, devueltoPorCompleto), encabezado.Version, encabezado.CreadoEn, encabezado.Unidad);
    }

    /// <summary>Margen de la línea en porcentaje, sobre el precio sin impuesto ya descontado y con el costo guardado al vender. Nulo si no hay costo.</summary>
    internal static decimal? Margen(decimal baseGravable, decimal cantidad, decimal? costoUnitario)
    {
        if (costoUnitario is not { } costo || baseGravable <= 0 || cantidad <= 0)
        {
            return null;
        }

        var precio = baseGravable / cantidad;
        return Math.Round((precio - costo) * 100m / precio, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>La venta tal como la respondió la confirmación, leída de lo guardado: sirve para repetir la misma respuesta sin volver a calcular.</summary>
    internal async Task<(string Huella, string Folio, VentaConfirmada Venta)?> ConfirmadaAsync(Guid documentoId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        (string, object?)[] p = [("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var filas = await sql.ListarAsync(
            "SELECT huella, folio, estado, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, a_credito, importe_a_credito, importe_pagado, saldo_por_pagar, version "
            + "FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            l => (Huella: l.GetString(0), Folio: l.GetString(1), Estado: l.GetString(2), Moneda: l.GetString(3), ConImpuesto: l.GetBoolean(4), Subtotal: l.GetDecimal(5), Descuento: l.GetDecimal(6),
                Impuestos: l.GetDecimal(7), Total: l.GetDecimal(8), ACredito: l.GetBoolean(9), Credito: l.GetDecimal(10), Pagado: l.GetDecimal(11), Saldo: l.GetDecimal(12), Version: l.GetInt32(13)),
            cancelacion, p);
        if (filas.Count == 0)
        {
            return null;
        }

        var d = filas[0];
        var lineas = await sql.ListarAsync(
            "SELECT id, cantidad, importe FROM ven_documento_linea WHERE documento_id = @d AND empresa_id = @e AND sucursal_id = @s ORDER BY numero",
            l => new LineaConfirmada(l.GetGuid(0), l.GetDecimal(1), l.GetDecimal(2)), cancelacion, p);
        return (d.Huella, d.Folio, new VentaConfirmada(
            documentoId, d.Folio, d.Estado, d.Moneda, d.ConImpuesto, d.Subtotal, d.Descuento, d.Impuestos, d.Total, d.ACredito, d.Credito, d.Pagado, 0m, d.Saldo, lineas, d.Version));
    }

    public async Task<PaginaDeDatos<ElementoDeDocumento>> ListarAsync(FiltroDeDocumentos filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var sesion = contexto.SesionRequerida;
        var condicion = "empresa_id = @e AND sucursal_id = @s";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        void Y(string sqlDeCondicion, string nombre, object? valor)
        {
            condicion += " AND " + sqlDeCondicion;
            p.Add((nombre, valor));
        }

        if (filtro.Folio is { } folio)
        {
            Y("folio = @folio", "@folio", folio);
        }
        else if (filtro.SoloDe is { } vendedor)
        {
            Y("vendedor_id = @vend", "@vend", vendedor);
        }

        if (filtro.ClienteId is { } cliente)
        {
            Y("cliente_id = @cli", "@cli", cliente);
        }

        if (filtro.Estado is { } estado)
        {
            Y("estado = @est", "@est", estado);
        }

        var (inicio, finExcluido) = await DiasCompletos.ResolverAsync(periodos, sesion.EmpresaId, sesion.SucursalId, filtro.DiaDesde, filtro.DiaHasta, cancelacion);
        if (inicio is not null)
        {
            Y("creado_en >= @diaDesde", "@diaDesde", inicio);
        }

        if (finExcluido is not null)
        {
            Y("creado_en < @diaHasta", "@diaHasta", finExcluido);
        }

        if (filtro.Desde is { } desde)
        {
            Y("creado_en >= @desde", "@desde", desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            Y("creado_en <= @hasta", "@hasta", hasta);
        }

        if (filtro.PendienteDeCobro is { } pendiente)
        {
            condicion += pendiente ? $" AND {PendienteDeCobro}" : $" AND NOT ({PendienteDeCobro})";
        }

        if (filtro.ACredito is { } aCredito)
        {
            Y("a_credito = @cred", "@cred", aCredito);
        }

        if (filtro.UnidadId is { } unidadFiltro)
        {
            Y("unidad_id = @uni", "@uni", unidadFiltro);
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_documento WHERE {condicion}", cancelacion, [.. p]);
        var orden = filtro.Ascendente ? "creado_en, id" : "creado_en DESC, id DESC";
        var filas = await sql.ListarAsync(
            // La página se elige primero en el índice (solo identificadores) y después se leen sus filas: una página lejana no ordena ni lee el millón (medido, IT-040 criterio 11).
            "SELECT d.id, d.folio, d.estado, d.cliente_id, d.cliente_nombre, d.vendedor_id, d.total, d.saldo_por_pagar, d.a_credito, d.creado_en, d.unidad_id, d.unidad_identificador, d.unidad_descripcion FROM ven_documento d "
            + $"JOIN (SELECT id FROM ven_documento WHERE {condicion} ORDER BY {orden} LIMIT @tomar OFFSET @saltar) p ON p.id = d.id "
            + $"WHERE d.empresa_id = @e AND d.sucursal_id = @s ORDER BY {(filtro.Ascendente ? "d.creado_en, d.id" : "d.creado_en DESC, d.id DESC")}",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Estado: l.GetString(2), Cliente: new PersonaNombrada(l.GetGuid(3), l.GetString(4)), Vendedor: l.GetGuid(5), Total: l.GetDecimal(6),
                Saldo: l.GetDecimal(7), ACredito: l.GetBoolean(8), CreadoEn: ComandosSql.Fecha(l, 9),
                Unidad: Utiles.GuidONulo(l, 10) is { } unidad ? new UnidadDelDocumento(unidad, l.GetString(11), l.GetString(12)) : null), // la copia guardada (BR-VEN-007), nunca TER
            cancelacion, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.Vendedor).Distinct(), cancelacion);
        return new PaginaDeDatos<ElementoDeDocumento>(
            [.. filas.Select(f => new ElementoDeDocumento(
                f.Id, f.Folio, f.Estado, f.Cliente, new PersonaNombrada(f.Vendedor, personas.TryGetValue(f.Vendedor, out var u) ? u.Nombre : string.Empty), f.Total, f.Saldo, f.ACredito, f.CreadoEn, f.Unidad))],
            pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ContarPendientesDeCobroAsync(IReadOnlyCollection<Guid> capturadosPor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(capturadosPor);
        var sesion = contexto.SesionRequerida;
        var cuentas = new Dictionary<Guid, int>();
        foreach (var lote in capturadosPor.Distinct().Chunk(200))
        {
            var marcadores = string.Join(", ", lote.Select((_, i) => "@v" + i));
            var filas = await sql.ListarAsync(
                $"SELECT vendedor_id, COUNT(*) FROM ven_documento WHERE empresa_id = @e AND sucursal_id = @s AND {PendienteDeCobro} AND vendedor_id IN ({marcadores}) GROUP BY vendedor_id",
                l => (Vendedor: l.GetGuid(0), Cuantos: (int)l.GetInt64(1)),
                cancelacion, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. lote.Select((id, i) => ("@v" + i, (object?)id))]);
            foreach (var fila in filas)
            {
                cuentas[fila.Vendedor] = fila.Cuantos;
            }
        }

        return cuentas;
    }

    public async Task<PaginaDe<PendienteDeCobro>> PendientesDeCobroAsync(FiltroDePendientes filtros, int pagina, int tamano, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(filtros);
        var sesion = contexto.SesionRequerida;
        var normal = ParametrosDePagina.Normalizar(pagina, tamano);
        var condicion = $"empresa_id = @e AND sucursal_id = @s AND {PendienteDeCobro}";
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (!string.IsNullOrWhiteSpace(filtros.Q))
        {
            condicion += " AND (folio LIKE @q OR cliente_nombre LIKE @q)";
            p.Add(("@q", "%" + filtros.Q.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%"));
        }

        if (filtros.ClienteId is { } cliente)
        {
            condicion += " AND cliente_id = @cli";
            p.Add(("@cli", cliente));
        }

        var (inicio, finExcluido) = await DiasCompletos.ResolverAsync(periodos, sesion.EmpresaId, sesion.SucursalId, filtros.DiaDesde, filtros.DiaHasta, cancelacion);
        if (inicio is not null)
        {
            condicion += " AND creado_en >= @diaDesde";
            p.Add(("@diaDesde", inicio));
        }

        if (finExcluido is not null)
        {
            condicion += " AND creado_en < @diaHasta";
            p.Add(("@diaHasta", finExcluido));
        }

        if (filtros.Desde is { } desde)
        {
            condicion += " AND creado_en >= @desde";
            p.Add(("@desde", desde));
        }

        if (filtros.Hasta is { } hasta)
        {
            condicion += " AND creado_en <= @hasta";
            p.Add(("@hasta", hasta));
        }

        if (filtros.CapturadoPor is { } vendedor)
        {
            condicion += " AND vendedor_id = @vend";
            p.Add(("@vend", vendedor));
        }

        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_documento WHERE {condicion}", cancelacion, [.. p]);
        var filas = await sql.ListarAsync(
            $"SELECT id, folio, cliente_id, cliente_nombre, total, saldo_por_pagar, creado_en, vendedor_id, origen_tipo FROM ven_documento WHERE {condicion} ORDER BY creado_en, id LIMIT @tomar OFFSET @saltar",
            l => (Id: l.GetGuid(0), Folio: l.GetString(1), Cliente: new PersonaNombrada(l.GetGuid(2), l.GetString(3)), Total: l.GetDecimal(4), Saldo: l.GetDecimal(5), CreadoEn: ComandosSql.Fecha(l, 6),
                Vendedor: l.GetGuid(7), Origen: Utiles.TextoONulo(l, 8)),
            cancelacion, [.. p, ("@tomar", normal.Tamano), ("@saltar", normal.Saltar)]);
        var personas = await usuarios.ObtenerAsync(filas.Select(f => f.Vendedor).Distinct(), cancelacion);
        return new PaginaDe<PendienteDeCobro>(
            total,
            [.. filas.Select(f => new PendienteDeCobro(
                f.Id, f.Folio, f.Cliente, f.Total, f.Saldo, f.CreadoEn, new PersonaNombrada(f.Vendedor, personas.TryGetValue(f.Vendedor, out var u) ? u.Nombre : string.Empty), f.Origen))]);
    }
}

/// <summary>
/// El saldo del documento, que mueve POS dentro de su transacción (SPEC-VEN-001 §6.1, <c>IPagosDeDocumento</c>). Bloquea la fila del documento, exige que esté confirmado y que el pago
/// quepa en el saldo, y publica <c>ven.documento.saldo_actualizado</c> o, si el saldo llega a cero, <c>ven.documento.pagado</c>: nunca los dos por el mismo cambio. Idempotente por
/// <c>pagoId</c>: VEN no guarda el pago (es de POS), solo el rastro de que ya lo aplicó.
/// </summary>
public sealed class PagosDeDocumento(IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, RegistroDeVentas registro, IReloj reloj) : IPagosDeDocumento
{
    public async Task<Resultado<PagoAplicado>> AplicarAsync(Guid documentoId, Guid pagoId, decimal importe, CancellationToken cancelacion)
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Un pago se aplica dentro de la transacción de quien cobra (SPEC-VEN-001 §6.1).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        if (pagoId == Guid.Empty || importe <= 0 || Utiles.PasaDe(importe, 2))
        {
            return Resultado.Fallo<PagoAplicado>(ErroresVentas.DatoInvalido("importe", "El pago lleva identificador y un importe mayor que cero, con dos decimales como máximo."));
        }

        // Primero el documento, bloqueado: dos pagos del mismo documento se aplican uno tras otro.
        var filas = await sql.ListarAsync(
            "SELECT estado, folio, cliente_id, total, importe_a_credito, importe_pagado, importe_anticipos, importe_saldo_favor, importe_devuelto, saldo_por_pagar, version "
            + "FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
            l => (Estado: l.GetString(0), Folio: l.GetString(1), Cliente: l.GetGuid(2), Total: l.GetDecimal(3), Credito: l.GetDecimal(4), Pagado: l.GetDecimal(5), Anticipos: l.GetDecimal(6),
                SaldoFavor: l.GetDecimal(7), Devuelto: l.GetDecimal(8), Saldo: l.GetDecimal(9), Version: l.GetInt32(10)),
            cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (filas.Count == 0)
        {
            return Resultado.Fallo<PagoAplicado>(ErroresVentas.NoExiste("El documento"));
        }

        var d = filas[0];
        var previos = await sql.ListarAsync(
            "SELECT documento_id, tipo, importe, saldo_resultante FROM ven_documento_pago_aplicado WHERE id = @p AND empresa_id = @e AND sucursal_id = @s",
            l => (Documento: l.GetGuid(0), Tipo: l.GetString(1), Importe: l.GetDecimal(2), Saldo: l.GetDecimal(3)), cancelacion, ("@p", pagoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (previos.Count > 0)
        {
            // El mismo pago otra vez: el mismo resultado, sin volver a restar. Con otro documento u otro importe no es el mismo pago.
            var previo = previos[0];
            return previo.Documento == documentoId && previo.Tipo == "pago" && previo.Importe == importe
                ? Resultado.Correcto(new PagoAplicado(previo.Saldo, previo.Saldo == 0))
                : Resultado.Fallo<PagoAplicado>(ErroresVentas.DatoInvalido("pagoId", "Ese pago ya se aplicó con otro documento u otro importe."));
        }

        if (d.Estado != "confirmado")
        {
            return Resultado.Fallo<PagoAplicado>(ErroresVentas.Cancelado());
        }

        if (d.Saldo == 0)
        {
            return Resultado.Fallo<PagoAplicado>(ErroresVentas.SinSaldo(d.Saldo));
        }

        if (importe > d.Saldo)
        {
            return Resultado.Fallo<PagoAplicado>(ErroresVentas.PagoExcedeSaldo(d.Saldo));
        }

        var saldo = d.Saldo - importe;
        var pagado = d.Pagado + importe;
        var origen = Utiles.Origen(actor, reloj.Ahora);
        _ = await sql.EjecutarAsync(
            $"UPDATE ven_documento SET importe_pagado = @pagado, saldo_por_pagar = @saldo, {Utiles.AsignacionDeCambio} WHERE id = @d AND empresa_id = @e AND sucursal_id = @s",
            cancelacion, origen.Con(("@pagado", pagado), ("@saldo", saldo), ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento_pago_aplicado (id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@p, @e, @s, @d, 'pago', @i, @saldo, @pagado, {Utiles.ValoresDeCreacion})",
                cancelacion, origen.Con(("@p", pagoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@d", documentoId), ("@i", importe), ("@saldo", saldo), ("@pagado", pagado)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // El pagoId ya existe en otra sucursal o empresa (su identificador es único en toda la base): mismo error que otro documento u otro importe, sin decir de quién es.
            return Resultado.Fallo<PagoAplicado>(ErroresVentas.DatoInvalido("pagoId", "Ese pago ya se aplicó con otro documento u otro importe."));
        }

        var causa = new { tipo = "pago", id = pagoId, importe };
        if (saldo == 0)
        {
            await registro.EventoAsync(
                actor, EventosDeVentas.DocumentoPagado,
                new
                {
                    documentoId,
                    folio = d.Folio,
                    clienteId = d.Cliente,
                    total = d.Total,
                    cubiertoConCredito = d.Credito > 0,
                    estado = d.Estado,
                    causa,
                    importeACredito = d.Credito,
                    importePagado = pagado,
                    importeAnticipos = d.Anticipos,
                    importeSaldoFavor = d.SaldoFavor,
                    importeDevuelto = d.Devuelto,
                    saldoPorPagar = saldo,
                    version = d.Version + 1,
                },
                cancelacion);
        }
        else
        {
            await registro.EventoAsync(
                actor, EventosDeVentas.DocumentoSaldoActualizado,
                new
                {
                    documentoId,
                    folio = d.Folio,
                    estado = d.Estado,
                    causa,
                    importeACredito = d.Credito,
                    importePagado = pagado,
                    importeAnticipos = d.Anticipos,
                    importeSaldoFavor = d.SaldoFavor,
                    importeDevuelto = d.Devuelto,
                    saldoPorPagar = saldo,
                    version = d.Version + 1,
                },
                cancelacion);
        }

        return Resultado.Correcto(new PagoAplicado(saldo, saldo == 0));
    }

    /// <summary>
    /// Anota un reembolso de caja contra un documento que la operación en curso (cancelar o devolver) ya bloqueó (SPEC-VEN-003 §5.1). Idempotente por <paramref name="pagoId"/> (el del pago
    /// negativo de POS). El documento no se vuelve a guardar: <c>importe_pagado</c> es lo cobrado en caja y lo devuelto ya quedó en la cancelación o la devolución; aquí solo se comprueba
    /// que lo reembolsado en total nunca pase de lo pagado, y se deja el rastro. Devuelve el saldo y el pagado neto (pagado menos lo reembolsado).
    /// </summary>
    public async Task<Resultado<PagoRevertido>> RevertirAsync(Guid documentoId, Guid pagoId, decimal importe, CancellationToken cancelacion)
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Un reembolso se anota dentro de la transacción de quien reembolsa (SPEC-VEN-003 §5.1).");
        }

        var sesion = contexto.SesionRequerida;
        var actor = Actor.De(sesion);
        if (pagoId == Guid.Empty || importe <= 0 || Utiles.PasaDe(importe, 2))
        {
            return Resultado.Fallo<PagoRevertido>(ErroresVentas.DatoInvalido("importe", "El reembolso lleva identificador y un importe mayor que cero, con dos decimales como máximo."));
        }

        var filas = await sql.ListarAsync(
            "SELECT importe_pagado, saldo_por_pagar FROM ven_documento WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
            l => (Pagado: l.GetDecimal(0), Saldo: l.GetDecimal(1)), cancelacion, ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (filas.Count == 0)
        {
            return Resultado.Fallo<PagoRevertido>(ErroresVentas.NoExiste("El documento"));
        }

        var d = filas[0];
        var previos = await sql.ListarAsync(
            "SELECT documento_id, tipo, importe, saldo_resultante, pagado_resultante FROM ven_documento_pago_aplicado WHERE id = @p AND empresa_id = @e AND sucursal_id = @s",
            l => (Documento: l.GetGuid(0), Tipo: l.GetString(1), Importe: l.GetDecimal(2), Saldo: l.GetDecimal(3), Pagado: l.GetDecimal(4)), cancelacion,
            ("@p", pagoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        if (previos.Count > 0)
        {
            var previo = previos[0];
            return previo.Documento == documentoId && previo.Tipo == "reembolso" && previo.Importe == importe
                ? Resultado.Correcto(new PagoRevertido(previo.Saldo, previo.Pagado))
                : Resultado.Fallo<PagoRevertido>(ErroresVentas.DatoInvalido("pagoId", "Ese reembolso ya se anotó con otro documento u otro importe."));
        }

        var reembolsado = await sql.EscalarAsync(
            "SELECT COALESCE(SUM(importe), 0) FROM ven_documento_pago_aplicado WHERE documento_id = @d AND tipo = 'reembolso' AND empresa_id = @e AND sucursal_id = @s", cancelacion,
            ("@d", documentoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        var yaReembolsado = Convert.ToDecimal(reembolsado, System.Globalization.CultureInfo.InvariantCulture);
        if (yaReembolsado + importe > d.Pagado)
        {
            return Resultado.Fallo<PagoRevertido>(ErroresVentas.ReembolsoExcedePagado(d.Pagado - yaReembolsado));
        }

        var neto = d.Pagado - yaReembolsado - importe;
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ven_documento_pago_aplicado (id, empresa_id, sucursal_id, documento_id, tipo, importe, saldo_resultante, pagado_resultante, "
                + $"{Utiles.ColumnasDeCreacion}) VALUES (@p, @e, @s, @d, 'reembolso', @i, @saldo, @pagado, {Utiles.ValoresDeCreacion})",
                cancelacion,
                Utiles.Origen(actor, reloj.Ahora).Con(("@p", pagoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@d", documentoId), ("@i", importe), ("@saldo", d.Saldo), ("@pagado", neto)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<PagoRevertido>(ErroresVentas.DatoInvalido("pagoId", "Ese reembolso ya se anotó con otro documento u otro importe."));
        }

        return Resultado.Correcto(new PagoRevertido(d.Saldo, neto));
    }
}
