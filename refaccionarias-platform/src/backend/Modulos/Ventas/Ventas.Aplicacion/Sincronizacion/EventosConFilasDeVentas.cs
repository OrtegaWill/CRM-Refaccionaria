using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de VEN que viajan con los eventos <c>ven.documento.*</c> (SPEC-SYN-002 §7.3 «regla del evento completo»; IT-835, DEC-304): el documento y sus hijos. Las usan la sucursal, al
/// publicar, y el central, al aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila (es la del sobre) y las columnas generadas (<c>origen_vigente</c>)
/// tampoco. Cotizaciones, anticipos y devoluciones van en otra ficha (R4b).
/// </summary>
public static class TablasDeVentasReplicadas
{
    /// <summary>Columna: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal, <c>D</c> día.</summary>
    public sealed record Columna(string Nombre, char Tipo);

    public sealed record Tabla(string Nombre, Columna[] Columnas)
    {
        public Columna Col(string nombre) => Columnas.Single(c => c.Nombre == nombre);
    }

    private static Columna[] Cols(string especificacion) =>
        [.. especificacion.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => new Columna(p[2..], p[0]))];

    public const string Documento = "ven_documento";
    public const string Linea = "ven_documento_linea";
    public const string Impuesto = "ven_documento_linea_impuesto";
    public const string Autorizacion = "ven_documento_linea_autorizacion";
    public const string PagoAplicado = "ven_documento_pago_aplicado";
    public const string Cancelacion = "ven_cancelacion";

    /// <summary>Tope de bytes UTF-8 de <c>filas</c> de un evento: el de un lote completo (IT-680; SPEC-SYN-002 §12). Por encima, error: nunca se trunca.</summary>
    public const int MaximoDeBytes = 1024 * 1024;

    /// <summary>Tope de filas de <c>filas</c> de un evento (IT-680).</summary>
    public const int MaximoDeFilas = 5_000;

    public const string CodigoDelTope = "ven.evento.filas_excede_el_tope";

    // Los prefijos dicen el tipo (ver Columna). El orden es el de la tabla.
    public static readonly IReadOnlyDictionary<string, Tabla> PorNombre = new[]
    {
        new Tabla(Documento, Cols(
            "g:id g:sucursal_id t:folio_serie n:folio_numero t:folio g:cliente_id t:cliente_nombre g:unidad_id t:unidad_identificador t:unidad_descripcion t:estado t:clase t:origen_tipo g:origen_id "
            + "g:vendedor_id g:turno_id t:moneda b:precios_con_impuesto d:subtotal d:descuento_total d:impuestos d:total b:a_credito d:importe_a_credito d:importe_pagado d:importe_anticipos "
            + "d:importe_saldo_favor d:importe_devuelto d:saldo_por_pagar D:fecha_local g:autorizacion_credito_id t:observaciones t:huella f:creado_en g:creado_por g:dispositivo_id "
            + "f:actualizado_en g:actualizado_por n:version")),
        new Tabla(Linea, Cols(
            "g:id g:sucursal_id g:documento_id n:numero g:concepto_id t:tipo_concepto t:codigo t:descripcion t:unidad_clave t:unidad_nombre t:categoria_nombre t:marca_nombre d:cantidad "
            + "g:lista_precio_id d:precio_lista t:precio_origen d:precio_manual d:precio_aplicado t:descuento_tipo d:descuento_porcentaje d:descuento_monto g:descuento_regla_id d:base d:importe "
            + "d:costo_unitario b:surtida_por_origen g:almacen_id d:cantidad_devuelta g:origen_linea_id f:creado_en")),
        new Tabla(Impuesto, Cols("g:id g:linea_id n:numero t:clave t:nombre d:tasa d:monto")),
        new Tabla(Autorizacion, Cols("g:id g:linea_id t:accion t:excepcion g:autorizacion_id g:autorizador_id b:heredada")),
        new Tabla(PagoAplicado, Cols("g:id g:sucursal_id g:documento_id t:tipo d:importe d:saldo_resultante d:pagado_resultante f:creado_en g:creado_por g:dispositivo_id")),
        new Tabla(Cancelacion, Cols(
            "g:id g:sucursal_id g:documento_id g:motivo_id g:autorizacion_id d:importe d:importe_reembolsado d:saldo_favor_generado t:observaciones f:creado_en g:creado_por g:dispositivo_id")),
    }.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Los tipos que llevan filas: los de la vida del documento. La devolución queda para otra ficha.</summary>
    public static readonly IReadOnlyList<string> TiposConFilas =
        [EventosDeVentas.DocumentoConfirmado, EventosDeVentas.DocumentoSaldoActualizado, EventosDeVentas.DocumentoPagado, EventosDeVentas.DocumentoCancelado];

    private static Guid? Uno(JsonElement c, string propiedad) =>
        c.ValueKind == JsonValueKind.Object && c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetGuid() : null;

    /// <summary>
    /// Lee las filas que tocó el hecho, ya escritas en la transacción: el documento (siempre), en <c>confirmado</c> sus líneas con impuestos y autorizaciones, en <c>saldo_actualizado</c> y
    /// <c>pagado</c> el pago anotado y en <c>cancelado</c> la cancelación. Solo de la empresa; por tabla y en orden de escritura.
    /// </summary>
    public static async Task<JsonObject> LeerAsync(ComandosSql sql, Guid empresaId, string tipo, JsonElement c, CancellationToken ct, int maximoDeBytes = MaximoDeBytes, int maximoDeFilas = MaximoDeFilas)
    {
        var resultado = new JsonObject();
        var cuantas = 0;
        async Task<IReadOnlyList<JsonObject>> LeerUnaAsync(string nombre, string columna, IReadOnlyCollection<Guid> valores, string orden)
        {
            var lista = valores.Distinct().ToList();
            if (lista.Count == 0)
            {
                return [];
            }

            var tabla = PorNombre[nombre];
            var leidas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(x => x.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND {columna} IN ({string.Join(", ", lista.Select((_, i) => $"@v{i}"))}) ORDER BY {orden}",
                l => Fila(tabla, l), ct, [("@e", empresaId), .. lista.Select((v, i) => ($"@v{i}", (object?)v))]);
            if (leidas.Count > 0)
            {
                resultado[nombre] = new JsonArray([.. leidas.Select(f => (JsonNode)f)]);
                cuantas += leidas.Count;
            }

            return leidas;
        }

        if (Uno(c, "documentoId") is not { } id)
        {
            return resultado;
        }

        _ = await LeerUnaAsync(Documento, "id", [id], "id");
        switch (tipo)
        {
            case EventosDeVentas.DocumentoConfirmado:
                var lineas = await LeerUnaAsync(Linea, "documento_id", [id], "numero");
                var ids = lineas.Select(l => Guid.Parse(l["id"]!.GetValue<string>())).ToList();
                _ = await LeerUnaAsync(Impuesto, "linea_id", ids, "linea_id, numero");
                _ = await LeerUnaAsync(Autorizacion, "linea_id", ids, "linea_id, autorizacion_id, accion");
                break;
            case EventosDeVentas.DocumentoCancelado:
                _ = await LeerUnaAsync(Cancelacion, "id", [.. new[] { Uno(c, "cancelacionId") }.OfType<Guid>()], "id");
                break;
            default:
                if (c.TryGetProperty("causa", out var causa) && Uno(causa, "id") is { } pago)
                {
                    _ = await LeerUnaAsync(PagoAplicado, "id", [pago], "id");
                }

                break;
        }

        if (cuantas > maximoDeFilas || Encoding.UTF8.GetByteCount(resultado.ToJsonString(RespuestasApi.OpcionesJson)) > maximoDeBytes)
        {
            throw new InvalidOperationException($"{CodigoDelTope}: {tipo} lleva más de {maximoDeFilas} filas o {maximoDeBytes} bytes; no se trunca.");
        }

        return resultado;
    }

    /// <summary>Las columnas de la tabla, en su orden, como fila JSON.</summary>
    public static JsonObject Fila(Tabla tabla, DbDataReader l)
    {
        ArgumentNullException.ThrowIfNull(tabla);
        ArgumentNullException.ThrowIfNull(l);
        var fila = new JsonObject();
        for (var i = 0; i < tabla.Columnas.Length; i++)
        {
            var c = tabla.Columnas[i];
            fila[c.Nombre] = l.IsDBNull(i)
                ? null
                : c.Tipo switch
                {
                    'g' => JsonValue.Create(l.GetGuid(i).ToString()),
                    'd' => JsonValue.Create(l.GetDecimal(i)),
                    'n' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture)),
                    'b' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture) != 0),
                    'f' => JsonValue.Create(ComandosSql.Fecha(l, i)),
                    'D' => JsonValue.Create(DateOnly.FromDateTime(l.GetDateTime(i)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    _ => JsonValue.Create(l.GetString(i)),
                };
        }

        return fila;
    }

    /// <summary>El valor de una columna de la fila del evento, con el tipo que espera la base.</summary>
    public static object? Valor(Columna columna, JsonElement fila)
    {
        ArgumentNullException.ThrowIfNull(columna);
        if (!fila.TryGetProperty(columna.Nombre, out var v) || v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return columna.Tipo switch
        {
            'g' => v.GetGuid(),
            'd' => v.GetDecimal(),
            'n' => v.GetInt64(),
            'b' => v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() != 0),
            'f' => Utiles.Truncar(v.GetDateTimeOffset().ToUniversalTime()),
            'D' => DateOnly.ParseExact(v.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue),
            _ => v.GetString(),
        };
    }
}

/// <summary>
/// Publica los eventos <c>ven.documento.*</c> con sus filas (SPEC-SYN-002 §7.3; IT-835): a cada tipo de <see cref="TablasDeVentasReplicadas.TiposConFilas"/> le agrega el campo opcional
/// <c>filas</c> (tabla → filas completas, tal como quedaron en la transacción del hecho), sin subir la versión. El central las copia sin recalcular. Lo registra <c>VentasModulo</c> solo
/// para el <c>RegistroDeVentas</c>: los demás módulos publican sin cambio. Si <c>filas</c> pasa del tope, lanza: el hecho no se confirma con un evento truncado.
/// </summary>
public sealed class EventosConFilasDeVentas(
    IEventos eventos, ComandosSql sql, int maximoDeBytes = TablasDeVentasReplicadas.MaximoDeBytes, int maximoDeFilas = TablasDeVentasReplicadas.MaximoDeFilas) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (!TablasDeVentasReplicadas.TiposConFilas.Contains(evento.Tipo, StringComparer.Ordinal))
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        var cuerpo = JsonNode.Parse(evento.Cuerpo)!.AsObject();
        cuerpo["filas"] = await TablasDeVentasReplicadas.LeerAsync(sql, evento.EmpresaId, evento.Tipo, JsonElement.Parse(evento.Cuerpo), cancelacion, maximoDeBytes, maximoDeFilas);
        return await eventos.PublicarAsync(evento with { Cuerpo = cuerpo.ToJsonString(RespuestasApi.OpcionesJson) }, cancelacion);
    }
}

/// <summary>
/// Comprueba que las <c>filas</c> de un evento <c>ven.documento.*</c> dicen lo mismo que su cuerpo (IT-835). El cuerpo sigue siendo el contrato versionado: un evento publicado por la
/// sucursal siempre coincide; si no coincide, o al cuerpo le falta un campo obligatorio, el aplicador ignora las filas y sigue por su ruta de siempre (que valida forma, referencias y empresa).
/// </summary>
public static class CoherenciaConFilas
{
    // (propiedad del cuerpo, columna de la fila, tipo: s texto, d decimal, n entero, b sí o no)
    private static readonly (string Cuerpo, string Columna, char Tipo)[] DocumentoCompleto =
    [
        ("documentoId", "id", 's'), ("folioSerie", "folio_serie", 's'), ("folioNumero", "folio_numero", 'n'), ("folio", "folio", 's'), ("clienteId", "cliente_id", 's'),
        ("clienteNombre", "cliente_nombre", 's'), ("estado", "estado", 's'), ("clase", "clase", 's'), ("vendedorId", "vendedor_id", 's'), ("moneda", "moneda", 's'),
        ("preciosConImpuesto", "precios_con_impuesto", 'b'), ("subtotal", "subtotal", 'd'), ("descuentoTotal", "descuento_total", 'd'), ("impuestos", "impuestos", 'd'), ("total", "total", 'd'),
        ("aCredito", "a_credito", 'b'), ("importeACredito", "importe_a_credito", 'd'), ("importePagado", "importe_pagado", 'd'), ("importeAnticipos", "importe_anticipos", 'd'),
        ("importeSaldoFavor", "importe_saldo_favor", 'd'), ("importeDevuelto", "importe_devuelto", 'd'), ("saldoPorPagar", "saldo_por_pagar", 'd'), ("version", "version", 'n'),
        ("fechaLocal", "fecha_local", 's'),
    ];

    private static readonly (string Cuerpo, string Columna, char Tipo)[] DocumentoOpcional =
    [
        ("turnoId", "turno_id", 's'), ("autorizacionCreditoId", "autorizacion_credito_id", 's'), ("unidadId", "unidad_id", 's'), ("unidadIdentificador", "unidad_identificador", 's'),
        ("unidadDescripcion", "unidad_descripcion", 's'),
    ];

    private static readonly (string Cuerpo, string Columna, char Tipo)[] DocumentoDeSaldo =
    [
        ("documentoId", "id", 's'), ("estado", "estado", 's'), ("importeACredito", "importe_a_credito", 'd'), ("importePagado", "importe_pagado", 'd'), ("importeAnticipos", "importe_anticipos", 'd'),
        ("importeSaldoFavor", "importe_saldo_favor", 'd'), ("importeDevuelto", "importe_devuelto", 'd'), ("saldoPorPagar", "saldo_por_pagar", 'd'), ("version", "version", 'n'),
    ];

    private static readonly (string Cuerpo, string Columna, char Tipo)[] LineaCompleta =
    [
        ("lineaId", "id", 's'), ("conceptoId", "concepto_id", 's'), ("tipo", "tipo_concepto", 's'), ("codigo", "codigo", 's'), ("descripcion", "descripcion", 's'), ("cantidad", "cantidad", 'd'),
        ("listaPrecioId", "lista_precio_id", 's'), ("precioLista", "precio_lista", 'd'), ("precioAplicado", "precio_aplicado", 'd'), ("base", "base", 'd'), ("importe", "importe", 'd'),
        ("surtidaPorOrigen", "surtida_por_origen", 'b'),
    ];

    private static readonly (string Cuerpo, string Columna, char Tipo)[] LineaOpcional =
    [
        ("categoriaNombre", "categoria_nombre", 's'), ("marcaNombre", "marca_nombre", 's'), ("origenPrecio", "precio_origen", 's'), ("costoUnitario", "costo_unitario", 'd'),
        ("almacenId", "almacen_id", 's'), ("origenLineaId", "origen_linea_id", 's'),
    ];

    public static bool Coincide(string tipo, JsonElement c, JsonElement filas)
    {
        try
        {
            var documentos = Lista(filas, TablasDeVentasReplicadas.Documento);
            if (documentos.Count != 1)
            {
                return false;
            }

            var documento = documentos[0];
            var confirmado = tipo == EventosDeVentas.DocumentoConfirmado;
            if (!Todos(confirmado ? DocumentoCompleto : DocumentoDeSaldo, c, documento, obligatorio: true)
                || (confirmado && !Todos(DocumentoOpcional, c, documento, obligatorio: false)))
            {
                return false;
            }

            return tipo switch
            {
                EventosDeVentas.DocumentoConfirmado => Confirmado(c, documento, filas),
                EventosDeVentas.DocumentoCancelado => Cancelado(c, filas),
                _ => Pago(c, filas),
            };
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private static bool Confirmado(JsonElement c, JsonElement documento, JsonElement filas)
    {
        var origen = c.GetProperty("origen");
        var tipoOrigen = origen.ValueKind == JsonValueKind.Null ? null : origen.GetProperty("tipo").GetString();
        var idOrigen = origen.ValueKind == JsonValueKind.Null ? null : origen.GetProperty("id").GetString();
        if (tipoOrigen != Texto(documento, "origen_tipo") || !string.Equals(idOrigen, Texto(documento, "origen_id"), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var lineas = c.GetProperty("lineas").EnumerateArray().ToList();
        var deFilas = Lista(filas, TablasDeVentasReplicadas.Linea);
        if (lineas.Count != deFilas.Count)
        {
            return false;
        }

        var impuestos = Lista(filas, TablasDeVentasReplicadas.Impuesto).ToLookup(f => Texto(f, "linea_id")!, StringComparer.OrdinalIgnoreCase);
        var autorizaciones = Lista(filas, TablasDeVentasReplicadas.Autorizacion).ToLookup(f => Texto(f, "linea_id")!, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < lineas.Count; i++)
        {
            var cuerpo = lineas[i];
            var fila = deFilas.Single(f => f.GetProperty("numero").GetInt32() == i + 1);
            var descuento = cuerpo.GetProperty("descuento");
            var unidad = cuerpo.GetProperty("unidad");
            if (!Todos(LineaCompleta, cuerpo, fila, true) || !Todos(LineaOpcional, cuerpo, fila, false)
                || Texto(unidad, "clave") != Texto(fila, "unidad_clave") || Texto(unidad, "nombre") != Texto(fila, "unidad_nombre")
                || Texto(descuento, "tipo") != Texto(fila, "descuento_tipo") || !Igual(descuento, "porcentaje", fila, "descuento_porcentaje", 'd', true) || !Igual(descuento, "monto", fila, "descuento_monto", 'd', true))
            {
                return false;
            }

            var id = Texto(fila, "id")!;
            var misImpuestos = impuestos[id].OrderBy(f => f.GetProperty("numero").GetInt32()).ToList();
            var delCuerpo = cuerpo.GetProperty("impuestos").EnumerateArray().ToList();
            if (delCuerpo.Count != misImpuestos.Count)
            {
                return false;
            }

            for (var j = 0; j < delCuerpo.Count; j++)
            {
                if (!Igual(delCuerpo[j], "clave", misImpuestos[j], "clave", 's', true) || !Igual(delCuerpo[j], "nombre", misImpuestos[j], "nombre", 's', true)
                    || !Igual(delCuerpo[j], "tasa", misImpuestos[j], "tasa", 'd', true) || !Igual(delCuerpo[j], "monto", misImpuestos[j], "monto", 'd', true))
                {
                    return false;
                }
            }

            var susAutorizaciones = autorizaciones[id].ToList();
            var autorizacionesDelCuerpo = cuerpo.GetProperty("autorizaciones").EnumerateArray().ToList();
            if (autorizacionesDelCuerpo.Count != susAutorizaciones.Count)
            {
                return false;
            }

            foreach (var a in autorizacionesDelCuerpo)
            {
                if (!susAutorizaciones.Any(f => Igual(a, "accion", f, "accion", 's', true) && Igual(a, "autorizacionId", f, "autorizacion_id", 's', true)
                    && Igual(a, "autorizadorId", f, "autorizador_id", 's', true) && Igual(a, "heredada", f, "heredada", 'b', true)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool Cancelado(JsonElement c, JsonElement filas)
    {
        var cancelaciones = Lista(filas, TablasDeVentasReplicadas.Cancelacion);
        if (cancelaciones.Count != 1)
        {
            return false;
        }

        var f = cancelaciones[0];
        return Igual(c, "cancelacionId", f, "id", 's', true) && Igual(c, "motivoId", f, "motivo_id", 's', true) && Igual(c, "autorizacionId", f, "autorizacion_id", 's', false)
            && Igual(c, "total", f, "importe", 'd', true) && Igual(c, "importeReembolsado", f, "importe_reembolsado", 'd', true)
            && Igual(c, "saldoFavorGenerado", f, "saldo_favor_generado", 'd', true) && Igual(c, "observaciones", f, "observaciones", 's', false);
    }

    /// <summary><c>saldo_actualizado</c> y <c>pagado</c>: con causa de pago, reembolso o saldo a favor, la fila del pago anotado; sin ella, ninguna.</summary>
    private static bool Pago(JsonElement c, JsonElement filas)
    {
        var pagos = Lista(filas, TablasDeVentasReplicadas.PagoAplicado);
        var causa = c.GetProperty("causa");
        if (causa.ValueKind == JsonValueKind.Null || causa.GetProperty("tipo").GetString() is not ("pago" or "reembolso" or "saldoFavor"))
        {
            return pagos.Count == 0;
        }

        return pagos.Count == 1 && Igual(causa, "id", pagos[0], "id", 's', true) && Igual(causa, "tipo", pagos[0], "tipo", 's', true) && Igual(causa, "importe", pagos[0], "importe", 'd', true);
    }

    private static List<JsonElement> Lista(JsonElement filas, string tabla) =>
        filas.TryGetProperty(tabla, out var l) && l.ValueKind == JsonValueKind.Array ? [.. l.EnumerateArray()] : [];

    private static string? Texto(JsonElement e, string propiedad) =>
        e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static bool Todos((string Cuerpo, string Columna, char Tipo)[] campos, JsonElement cuerpo, JsonElement fila, bool obligatorio) =>
        campos.All(k => Igual(cuerpo, k.Cuerpo, fila, k.Columna, k.Tipo, obligatorio));

    /// <summary>Obligatorio: debe estar en el cuerpo. Opcional: ausente es lo mismo que nulo. Los identificadores se comparan sin mayúsculas ni minúsculas.</summary>
    private static bool Igual(JsonElement cuerpo, string propiedad, JsonElement fila, string columna, char tipo, bool obligatorio)
    {
        var enCuerpo = cuerpo.TryGetProperty(propiedad, out var a) && a.ValueKind != JsonValueKind.Null;
        var enFila = fila.TryGetProperty(columna, out var b) && b.ValueKind != JsonValueKind.Null;
        if (obligatorio && !cuerpo.TryGetProperty(propiedad, out _))
        {
            return false;
        }

        if (!enCuerpo || !enFila)
        {
            return enCuerpo == enFila;
        }

        return tipo switch
        {
            'd' => a.GetDecimal() == b.GetDecimal(),
            'n' => a.GetInt64() == b.GetInt64(),
            'b' => (a.ValueKind == JsonValueKind.True) == (b.ValueKind == JsonValueKind.True),
            _ => string.Equals(a.GetString(), b.GetString(), StringComparison.OrdinalIgnoreCase),
        };
    }
}
