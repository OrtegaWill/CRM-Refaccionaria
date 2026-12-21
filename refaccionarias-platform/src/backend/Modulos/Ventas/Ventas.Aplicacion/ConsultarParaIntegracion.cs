using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Implementa <see cref="IDocumentosParaIntegracion"/> (SPEC-FIS-001 §6.1, C1). No lee la sesión: toda consulta filtra por la empresa y la sucursal recibidas. Todo es la copia
/// guardada al vender o al devolver (BR-VEN-007). El detalle del documento es el de <see cref="ConsultarDocumentos"/>, sin costo y leído por lotes.
/// </summary>
public sealed class ConsultarParaIntegracion(ComandosSql sql, IUsuarios usuarios, IMotivos motivos) : IDocumentosParaIntegracion
{
    private sealed record Encabezado(DocumentoVentaDetalle Documento, Guid VendedorId, decimal ImporteDevuelto, DateOnly FechaLocal, decimal SaldoFavor, decimal Anticipos);

    /// <summary>Los parámetros del alcance y de una lista de identificadores, y el texto para su <c>IN</c>.</summary>
    private static (string Lista, (string, object?)[] Parametros) EnLista(Guid empresaId, Guid sucursalId, IEnumerable<Guid> ids)
    {
        var nombrados = ids.Distinct().Select((id, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)id)).ToList();
        return (string.Join(", ", nombrados.Select(p => p.Item1)), [("@e", empresaId), ("@s", sucursalId), .. nombrados]);
    }

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    public async Task<DocumentoParaIntegracion?> ObtenerAsync(Guid empresaId, Guid sucursalId, Guid documentoId, CancellationToken cancelacion) =>
        (await DocumentosAsync(empresaId, sucursalId, [documentoId], cancelacion)) is [var uno] ? uno : null;

    public async Task<IReadOnlyList<DocumentoParaIntegracion>> PorFechaLocalAsync(
        Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, Guid? despuesDe, int tomar, CancellationToken cancelacion)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tomar);
        var condicion = "empresa_id = @e AND sucursal_id = @s AND fecha_local >= @desde AND fecha_local <= @hasta";
        var p = new List<(string, object?)> { ("@e", empresaId), ("@s", sucursalId), ("@desde", desde), ("@hasta", hasta), ("@tomar", tomar) };
        if (despuesDe is { } cursor)
        {
            var fechas = await sql.ListarAsync(
                "SELECT fecha_local FROM ven_documento WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
                l => DateOnly.FromDateTime(l.GetDateTime(0)), cancelacion, ("@c", cursor), ("@e", empresaId), ("@s", sucursalId));
            if (fechas.Count == 0)
            {
                return [];
            }

            condicion += " AND (fecha_local > @f OR (fecha_local = @f AND id > @c))";
            p.Add(("@f", fechas[0]));
            p.Add(("@c", cursor));
        }

        var ids = await sql.ListarAsync($"SELECT id FROM ven_documento WHERE {condicion} ORDER BY fecha_local, id LIMIT @tomar", l => l.GetGuid(0), cancelacion, [.. p]);
        return ids.Count == 0 ? [] : await DocumentosAsync(empresaId, sucursalId, ids, cancelacion);
    }

    /// <summary>Los documentos de esos identificadores que son de la sucursal, en orden (FechaLocal, Id).</summary>
    private async Task<IReadOnlyList<DocumentoParaIntegracion>> DocumentosAsync(Guid empresaId, Guid sucursalId, IReadOnlyList<Guid> ids, CancellationToken cancelacion)
    {
        var (lista, p) = EnLista(empresaId, sucursalId, ids);
        var encabezados = await sql.ListarAsync(
            "SELECT id, folio, estado, clase, origen_tipo, origen_id, cliente_id, cliente_nombre, vendedor_id, turno_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, a_credito, "
            + "importe_a_credito, saldo_por_pagar, importe_devuelto, version, creado_en, fecha_local, importe_saldo_favor, importe_anticipos, unidad_id, unidad_identificador, unidad_descripcion "
            + $"FROM ven_documento WHERE id IN ({lista}) AND empresa_id = @e AND sucursal_id = @s ORDER BY fecha_local, id",
            l => new Encabezado(
                new DocumentoVentaDetalle(
                    l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3),
                    Utiles.TextoONulo(l, 4) is { } tipo && Utiles.GuidONulo(l, 5) is { } origen ? new OrigenDeDocumento(tipo, origen) : null,
                    new PersonaNombrada(l.GetGuid(6), l.GetString(7)), new PersonaNombrada(l.GetGuid(8), string.Empty), Utiles.GuidONulo(l, 9), l.GetString(10), l.GetBoolean(11),
                    l.GetDecimal(12), l.GetDecimal(13), l.GetDecimal(14), l.GetDecimal(15), l.GetBoolean(16), l.GetDecimal(17), l.GetDecimal(18), [], null,
                    new DevueltoDeDocumento(l.GetDecimal(19), false), l.GetInt32(20), ComandosSql.Fecha(l, 21),
                    Utiles.GuidONulo(l, 25) is { } unidad ? new UnidadDelDocumento(unidad, l.GetString(26), l.GetString(27)) : null),
                l.GetGuid(8), l.GetDecimal(19), DateOnly.FromDateTime(l.GetDateTime(22)), l.GetDecimal(23), l.GetDecimal(24)),
            cancelacion, p);
        if (encabezados.Count == 0)
        {
            return [];
        }

        // A partir de aquí solo los que sí son de la sucursal.
        (lista, p) = EnLista(empresaId, sucursalId, encabezados.Select(e => e.Documento.Id));
        var delDocumento = $"(SELECT id FROM ven_documento_linea WHERE documento_id IN ({lista}) AND empresa_id = @e AND sucursal_id = @s)";
        var impuestos = (await sql.ListarAsync(
            $"SELECT linea_id, clave, nombre, tasa, monto FROM ven_documento_linea_impuesto WHERE empresa_id = @e AND linea_id IN {delDocumento} ORDER BY linea_id, numero",
            l => (Linea: l.GetGuid(0), Impuesto: new ImpuestoCalculado(l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4))), cancelacion, p)).ToLookup(x => x.Linea, x => x.Impuesto);
        var autorizaciones = await sql.ListarAsync(
            $"SELECT linea_id, accion, autorizacion_id, autorizador_id, heredada FROM ven_documento_linea_autorizacion WHERE empresa_id = @e AND linea_id IN {delDocumento} ORDER BY linea_id, excepcion",
            l => (Linea: l.GetGuid(0), Accion: l.GetString(1), Autorizacion: l.GetGuid(2), Autorizador: Utiles.GuidONulo(l, 3), Heredada: l.GetBoolean(4)), cancelacion, p);
        var personas = await usuarios.ObtenerAsync(
            [.. encabezados.Select(e => e.VendedorId), .. autorizaciones.Where(a => a.Autorizador is not null).Select(a => a.Autorizador!.Value)], cancelacion);
        PersonaNombrada Persona(Guid id) => new(id, personas.TryGetValue(id, out var u) ? u.Nombre : string.Empty);
        var porLinea = autorizaciones.ToLookup(a => a.Linea, a => new AutorizacionDeLinea(a.Accion, a.Autorizacion, a.Autorizador is { } quien ? Persona(quien) : new PersonaNombrada(Guid.Empty, string.Empty), a.Heredada));
        var lineas = (await sql.ListarAsync(
            "SELECT documento_id, id, concepto_id, tipo_concepto, codigo, descripcion, unidad_clave, unidad_nombre, cantidad, lista_precio_id, precio_lista, descuento_tipo, descuento_porcentaje, descuento_monto, "
            + $"precio_aplicado, base, importe, almacen_id, surtida_por_origen, cantidad_devuelta, precio_origen FROM ven_documento_linea WHERE documento_id IN ({lista}) AND empresa_id = @e AND sucursal_id = @s ORDER BY documento_id, numero",
            l =>
            {
                var id = l.GetGuid(1);
                return (Documento: l.GetGuid(0), Linea: new LineaDeDocumento(
                    id, l.GetGuid(2), l.GetString(3), l.GetString(4), l.GetString(5), new UnidadCopiada(l.GetString(6), l.GetString(7)), l.GetDecimal(8), l.GetGuid(9), l.GetDecimal(10),
                    new DescuentoElegido(l.GetString(11), l.GetDecimal(12), l.GetDecimal(13)), l.GetDecimal(14), l.GetDecimal(15), [.. impuestos[id]], l.GetDecimal(16), null, null,
                    Utiles.GuidONulo(l, 17), l.GetBoolean(18), l.GetDecimal(19), [.. porLinea[id]], Utiles.TextoONulo(l, 20)));
            },
            cancelacion, p)).ToLookup(x => x.Documento, x => x.Linea);
        var canceladas = await sql.ListarAsync(
            $"SELECT documento_id, id, motivo_id, creado_en FROM ven_cancelacion WHERE documento_id IN ({lista}) AND empresa_id = @e AND sucursal_id = @s",
            l => (Documento: l.GetGuid(0), Id: l.GetGuid(1), Motivo: l.GetGuid(2), En: ComandosSql.Fecha(l, 3)), cancelacion, p);
        var descripciones = new Dictionary<Guid, string>();
        foreach (var motivo in canceladas.Select(c => c.Motivo).Distinct())
        {
            descripciones[motivo] = await motivos.DescripcionAsync(empresaId, motivo, cancelacion) ?? string.Empty;
        }

        var cancelaciones = canceladas.ToDictionary(c => c.Documento, c => new CancelacionDeDocumento(c.Id, descripciones[c.Motivo], c.En));
        return [.. encabezados.Select(e =>
        {
            var suyas = lineas[e.Documento.Id].ToList();
            return new DocumentoParaIntegracion(
                e.Documento with
                {
                    Vendedor = Persona(e.VendedorId),
                    Lineas = suyas,
                    Cancelacion = e.Documento.Estado == "cancelado" ? cancelaciones.GetValueOrDefault(e.Documento.Id) : null,
                    Devuelto = new DevueltoDeDocumento(e.ImporteDevuelto, e.ImporteDevuelto > 0 && suyas.Count > 0 && suyas.All(x => x.CantidadDevuelta == x.Cantidad)),
                },
                e.FechaLocal, e.SaldoFavor, e.Anticipos);
        })];
    }

    public async Task<IReadOnlyList<DevolucionDeDocumento>> DevolucionesAsync(
        Guid empresaId, Guid sucursalId, IReadOnlyCollection<Guid> documentoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(documentoIds);
        if (documentoIds.Count == 0)
        {
            return [];
        }

        var (lista, p) = EnLista(empresaId, sucursalId, documentoIds);
        return await LeerDevolucionesAsync(empresaId, sucursalId, $"documento_id IN ({lista}) AND empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id", p, cancelacion);
    }

    public async Task<IReadOnlyList<DevolucionDeDocumento>> DevolucionesDesdeAsync(
        Guid empresaId, Guid sucursalId, DateTimeOffset desde, Guid? despuesDe, int tomar, CancellationToken cancelacion)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tomar);
        var condicion = "empresa_id = @e AND sucursal_id = @s AND creado_en >= @desde";
        var p = new List<(string, object?)> { ("@e", empresaId), ("@s", sucursalId), ("@desde", Truncar(desde)), ("@tomar", tomar) };
        if (despuesDe is { } cursor)
        {
            var momentos = await sql.ListarAsync(
                "SELECT creado_en FROM ven_devolucion WHERE id = @c AND empresa_id = @e AND sucursal_id = @s",
                l => ComandosSql.Fecha(l, 0), cancelacion, ("@c", cursor), ("@e", empresaId), ("@s", sucursalId));
            if (momentos.Count == 0)
            {
                return [];
            }

            condicion += " AND (creado_en > @f OR (creado_en = @f AND id > @c))";
            p.Add(("@f", momentos[0]));
            p.Add(("@c", cursor));
        }

        return await LeerDevolucionesAsync(empresaId, sucursalId, condicion + " ORDER BY creado_en, id LIMIT @tomar", [.. p], cancelacion);
    }

    /// <summary>Los encabezados que cumplen <paramref name="resto"/> (que ya lleva el alcance), en su orden, con sus líneas e impuestos.</summary>
    private async Task<IReadOnlyList<DevolucionDeDocumento>> LeerDevolucionesAsync(
        Guid empresaId, Guid sucursalId, string resto, (string, object?)[] parametros, CancellationToken cancelacion)
    {
        var devoluciones = await sql.ListarAsync(
            "SELECT id, folio, documento_id, importe, importe_reembolsado, importe_saldo_favor, importe_credito, importe_saldo_pendiente, creado_en "
            + $"FROM ven_devolucion WHERE {resto}",
            l => new DevolucionDeDocumento(
                l.GetGuid(0), l.GetString(1), l.GetGuid(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7), [], ComandosSql.Fecha(l, 8)),
            cancelacion, parametros);
        if (devoluciones.Count == 0)
        {
            return [];
        }

        var (lista, p) = EnLista(empresaId, sucursalId, devoluciones.Select(d => d.Id));
        var impuestos = (await sql.ListarAsync(
            "SELECT i.devolucion_linea_id, i.clave, i.nombre, i.tasa, i.monto FROM ven_devolucion_linea_impuesto i JOIN ven_devolucion_linea x ON x.id = i.devolucion_linea_id "
            + $"WHERE x.devolucion_id IN ({lista}) AND x.empresa_id = @e AND x.sucursal_id = @s AND i.empresa_id = @e ORDER BY i.devolucion_linea_id, i.numero",
            l => (Linea: l.GetGuid(0), Impuesto: new ImpuestoCalculado(l.GetString(1), l.GetString(2), l.GetDecimal(3), l.GetDecimal(4))), cancelacion, p)).ToLookup(x => x.Linea, x => x.Impuesto);
        var lineas = (await sql.ListarAsync(
            $"SELECT devolucion_id, id, linea_id, cantidad, importe, base FROM ven_devolucion_linea WHERE devolucion_id IN ({lista}) AND empresa_id = @e AND sucursal_id = @s ORDER BY devolucion_id, numero",
            l => (Devolucion: l.GetGuid(0), Linea: new LineaDevueltaDeDocumento(l.GetGuid(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), [.. impuestos[l.GetGuid(1)]])),
            cancelacion, p)).ToLookup(x => x.Devolucion, x => x.Linea);
        return [.. devoluciones.Select(d => d with { Lineas = [.. lineas[d.Id]] })];
    }
}
