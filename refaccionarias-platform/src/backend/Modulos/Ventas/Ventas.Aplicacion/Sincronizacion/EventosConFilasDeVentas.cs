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
