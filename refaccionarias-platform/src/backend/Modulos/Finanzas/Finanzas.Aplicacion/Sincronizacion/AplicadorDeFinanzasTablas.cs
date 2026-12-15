using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de FIN que viajan al central y qué filas toca cada evento (SPEC-SYN-002 §7.3 «regla del evento completo», §8.3; IT-658). Lo usan la sucursal, al publicar, y el central, al
/// aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila: es la del sobre.
/// <para><b>No viajan</b>: los candados (<c>fin_cliente_candado</c>, <c>fin_proveedor_candado</c>), la carga y las partidas de saldos iniciales y su operación de reversa (son el control de
/// la importación de cada sucursal; viajan los documentos y saldos a favor que crean y las aplicaciones que los revierten), <c>fin_devolucion_de_abono</c> (guarda de la sucursal para no
/// revertir un abono devuelto) y <c>fin_verificacion</c>.</para>
/// </summary>
public static class TablasDeFinanzasReplicadas
{
    /// <summary>Columna: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal, <c>D</c> día.</summary>
    public sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla: sus columnas (sin <c>empresa_id</c>), si guarda <c>version</c> (gana la mayor o igual; sin versión, la fila es inmutable: se inserta una vez), si es de sucursal y sus
    /// referencias (columna → tabla y tipo de referencia para <c>Falta</c>).
    /// </summary>
    public sealed record Tabla(string Nombre, Columna[] Columnas, IReadOnlyList<(string Columna, string Tabla, string Tipo)> Referencias)
    {
        public bool Versionada { get; } = Columnas.Any(c => c.Nombre == "version");

        public bool DeSucursal { get; } = Columnas.Any(c => c.Nombre == "sucursal_id");
    }

    public const string Tercero = "ter.tercero";
    public const string DocumentoCobrar = "fin.documento_cobrar";
    public const string DocumentoPagar = "fin.documento_pagar";

    private const string Creacion = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Auditoria = Creacion + " actualizado_en:f actualizado_por:g version:n";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    private static readonly (string, string, string) AlTercero = ("tercero_id", "ter_tercero", Tercero);
    private static readonly (string, string, string) AlProveedor = ("proveedor_id", "ter_tercero", Tercero);

    /// <summary>En el orden en que se escriben (llaves foráneas primero).</summary>
    public static readonly Tabla[] Todas =
    [
        new("fin_linea_credito", Columnas("id:g tercero_id:g limite:d dias_plazo:n estado:t bloqueo_vencido:b" + Auditoria), [AlTercero]),
        new(
            "fin_documento_cobrar",
            Columnas("id:g sucursal_id:g tercero_id:g documento_venta_id:g origen_tipo:t folio_serie:t folio_numero:n folio:t fecha_documento:D importe:d saldo:d vence:D estado:t" + Auditoria),
            [AlTercero]),
        new("fin_saldo_favor", Columnas("id:g tercero_id:g origen_tipo:t origen_id:g importe:d saldo:d motivo:t" + Auditoria), [AlTercero]),
        new(
            "fin_abono",
            Columnas(
                "id:g sucursal_id:g folio_serie:t folio_numero:n folio:t tercero_id:g importe:d excedente_tipo:t saldo_favor_id:g estado:t turno_id:g observaciones:t cambio:d "
                + "saldo_restante_cliente:d reversa_id:g reversa_motivo_id:g reversa_autorizacion_id:g revertido_en:f" + Auditoria),
            [AlTercero, ("saldo_favor_id", "fin_saldo_favor", "fin.saldo_favor")]),
        new(
            "fin_abono_aplicacion",
            Columnas("id:g sucursal_id:g documento_cobrar_id:g origen_tipo:t origen_id:g tipo:t importe:d compensa_a_id:g saldo_despues:d" + Creacion),
            [("documento_cobrar_id", "fin_documento_cobrar", DocumentoCobrar), ("compensa_a_id", "fin_abono_aplicacion", "fin.aplicacion")]),
        new(
            "fin_saldo_favor_aplicacion",
            Columnas("id:g saldo_favor_id:g destino_tipo:t destino_id:g importe:d compensa_a_id:g" + Creacion),
            [("saldo_favor_id", "fin_saldo_favor", "fin.saldo_favor"), ("compensa_a_id", "fin_saldo_favor_aplicacion", "fin.saldo_favor_aplicacion")]),
        new(
            "fin_documento_pagar",
            Columnas("id:g sucursal_id:g proveedor_id:g origen_tipo:t origen_id:g folio_proveedor:t fecha_documento:D vence:D fecha_programada:D importe:d saldo:d estado:t moneda:t" + Auditoria),
            [AlProveedor]),
        new(
            "fin_saldo_favor_proveedor",
            Columnas("id:g sucursal_id:g proveedor_id:g origen_tipo:t origen_id:g importe:d saldo:d estado:t" + Auditoria),
            [AlProveedor]),
        new(
            "fin_pago_proveedor",
            Columnas(
                "id:g sucursal_id:g folio_serie:t folio_numero:n folio:t proveedor_id:g fecha_pago:D forma_pago_id:g referencia:t importe:d estado:t observaciones:t reversa_operacion_id:g "
                + "reversa_motivo_id:g reversa_autorizacion_id:g reversa_en:f" + Auditoria),
            [AlProveedor]),
        new(
            "fin_pago_proveedor_aplicacion",
            Columnas("id:g sucursal_id:g documento_pagar_id:g tipo:t origen_tipo:t origen_id:g importe:d compensa_a_id:g saldo_despues:d" + Creacion),
            [("documento_pagar_id", "fin_documento_pagar", DocumentoPagar), ("compensa_a_id", "fin_pago_proveedor_aplicacion", "fin.pago_proveedor_aplicacion")]),
        new(
            "fin_saldo_favor_proveedor_aplicacion",
            Columnas("id:g saldo_favor_id:g documento_pagar_id:g importe:d compensa_a_id:g operacion_id:g motivo_id:g autorizacion_id:g" + Creacion),
            [
                ("saldo_favor_id", "fin_saldo_favor_proveedor", "fin.saldo_favor_proveedor"), ("documento_pagar_id", "fin_documento_pagar", DocumentoPagar),
                ("compensa_a_id", "fin_saldo_favor_proveedor_aplicacion", "fin.saldo_favor_proveedor_aplicacion"),
            ]),
    ];

    public static readonly IReadOnlyDictionary<string, Tabla> PorNombre = Todas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Los tipos que llevan filas. Los de saldos iniciales (<c>aplicado</c>, <c>revertido</c>) son el resumen de la carga: sus filas viajan en los eventos de documento, saldo y aplicación.</summary>
    public static readonly IReadOnlyList<string> TiposConFilas =
    [
        EventosDeFinanzas.LineaCreditoActualizada, EventosDeFinanzas.CreditoBloqueado, EventosDeFinanzas.DocumentoCobrarRegistrado, EventosDeFinanzas.AplicacionRegistrada,
        EventosDeFinanzas.SaldoFavorMovido, EventosDeFinanzas.AbonoRegistrado, EventosDeFinanzas.AbonoRevertido, EventosDeFinanzas.DocumentoPagarRegistrado,
        EventosDeFinanzas.DocumentoPagarCancelado, EventosDeFinanzas.DocumentoPagarProgramado, EventosDeFinanzas.SaldoFavorProveedorMovido, EventosDeFinanzas.PagoProveedorRegistrado,
        EventosDeFinanzas.PagoProveedorRevertido,
    ];

    /// <summary>Filas que se leen: de <paramref name="Tabla"/>, las que tienen <paramref name="Columna"/> igual a alguno de los <paramref name="Valores"/>.</summary>
    public sealed record LecturaDeFilas(string Tabla, string Columna, IReadOnlyList<Guid> Valores);

    private static Guid[] Uno(JsonElement c, string propiedad) =>
        c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? [v.GetGuid()] : [];

    private static Guid[] DeLista(JsonElement c, string lista, string propiedad) =>
        c.TryGetProperty(lista, out var v) && v.ValueKind == JsonValueKind.Array
            ? [.. v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).SelectMany(x => Uno(x, propiedad))]
            : [];

    /// <summary>Las filas que nombra el cuerpo del evento (sin las que se deducen de ellas: los documentos y saldos de cada fila del libro).</summary>
    public static IReadOnlyList<LecturaDeFilas> Directas(string tipo, JsonElement c)
    {
        LecturaDeFilas L(string tabla, string columna, Guid[] valores) => new(tabla, columna, valores);
        LecturaDeFilas[] lista = tipo switch
        {
            EventosDeFinanzas.LineaCreditoActualizada => [L("fin_linea_credito", "id", Uno(c, "lineaCreditoId"))],
            EventosDeFinanzas.CreditoBloqueado => [L("fin_linea_credito", "tercero_id", Uno(c, "terceroId"))],
            EventosDeFinanzas.DocumentoCobrarRegistrado => [L("fin_documento_cobrar", "id", Uno(c, "documentoPorCobrarId"))],
            EventosDeFinanzas.AplicacionRegistrada =>
                [L("fin_abono_aplicacion", "id", DeLista(c, "aplicaciones", "aplicacionId")), L("fin_documento_cobrar", "id", DeLista(c, "documentos", "documentoPorCobrarId"))],
            EventosDeFinanzas.SaldoFavorMovido =>
                [L("fin_saldo_favor", "id", DeLista(c, "saldos", "saldoFavorId")), L("fin_saldo_favor_aplicacion", "id", DeLista(c, "aplicaciones", "aplicacionId"))],
            EventosDeFinanzas.AbonoRegistrado or EventosDeFinanzas.AbonoRevertido =>
            [
                L("fin_abono", "id", Uno(c, "abonoId")), L("fin_abono_aplicacion", "id", DeLista(c, "aplicaciones", "aplicacionId")),
                L("fin_documento_cobrar", "id", DeLista(c, "documentos", "documentoPorCobrarId")),
            ],
            EventosDeFinanzas.DocumentoPagarRegistrado or EventosDeFinanzas.DocumentoPagarProgramado => [L("fin_documento_pagar", "id", Uno(c, "documentoPorPagarId"))],
            EventosDeFinanzas.DocumentoPagarCancelado => [L("fin_documento_pagar", "id", Uno(c, "documentoPorPagarId")), L("fin_pago_proveedor_aplicacion", "id", Uno(c, "aplicacionId"))],
            EventosDeFinanzas.SaldoFavorProveedorMovido =>
            [
                L("fin_saldo_favor_proveedor", "id", Uno(c, "saldoFavorId")), L("fin_saldo_favor_proveedor_aplicacion", "id", Uno(c, "aplicacionId")),
                L("fin_pago_proveedor_aplicacion", "origen_id", Uno(c, "aplicacionId")), L("fin_documento_pagar", "id", Uno(c, "documentoPorPagarId")),
            ],
            EventosDeFinanzas.PagoProveedorRegistrado or EventosDeFinanzas.PagoProveedorRevertido =>
                [L("fin_pago_proveedor", "id", Uno(c, "pagoId")), L("fin_pago_proveedor_aplicacion", "origen_id", Uno(c, "pagoId"))],
            _ => [],
        };
        return [.. lista.Where(l => l.Valores.Count > 0)];
    }

    /// <summary>Las filas de las que cuelgan las del libro: su documento y su saldo a favor (su saldo cambió en el mismo hecho).</summary>
    private static readonly (string Tabla, string Columna, string Destino)[] Deducidas =
    [
        ("fin_abono_aplicacion", "documento_cobrar_id", "fin_documento_cobrar"), ("fin_saldo_favor_aplicacion", "saldo_favor_id", "fin_saldo_favor"),
        ("fin_pago_proveedor_aplicacion", "documento_pagar_id", "fin_documento_pagar"), ("fin_saldo_favor_proveedor_aplicacion", "saldo_favor_id", "fin_saldo_favor_proveedor"),
        ("fin_saldo_favor_proveedor_aplicacion", "documento_pagar_id", "fin_documento_pagar"),
    ];

    /// <summary>Lee las filas que tocó el hecho, ya escritas en la transacción, y las devuelve por tabla y en orden de escritura. Solo de la empresa.</summary>
    public static async Task<JsonObject> LeerAsync(ComandosSql sql, Guid empresaId, IReadOnlyList<LecturaDeFilas> lecturas, CancellationToken ct)
    {
        var filas = new Dictionary<string, Dictionary<Guid, JsonObject>>(StringComparer.Ordinal);
        async Task LeerUnaAsync(LecturaDeFilas l)
        {
            var tabla = PorNombre[l.Tabla];
            var valores = l.Valores.Distinct().ToList();
            var leidas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(c => c.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND {l.Columna} IN ({string.Join(", ", valores.Select((_, i) => $"@v{i}"))})",
                lector => Fila(tabla, lector), ct, [("@e", empresaId), .. valores.Select((v, i) => ($"@v{i}", (object?)v))]);
            var destino = filas.TryGetValue(tabla.Nombre, out var d) ? d : filas[tabla.Nombre] = [];
            foreach (var fila in leidas)
            {
                destino[Guid.Parse((string)fila["id"]!)] = fila;
            }
        }

        foreach (var l in lecturas)
        {
            await LeerUnaAsync(l);
        }

        foreach (var (origen, columna, destino) in Deducidas)
        {
            var faltan = filas.TryGetValue(origen, out var deOrigen)
                ? deOrigen.Values.Select(f => f[columna]?.GetValue<string>()).Where(v => v is not null).Select(v => Guid.Parse(v!))
                    .Where(v => !filas.TryGetValue(destino, out var ya) || !ya.ContainsKey(v)).Distinct().ToList()
                : [];
            if (faltan.Count > 0)
            {
                await LeerUnaAsync(new LecturaDeFilas(destino, "id", faltan));
            }
        }

        var resultado = new JsonObject();
        foreach (var tabla in Todas.Where(t => filas.ContainsKey(t.Nombre) && filas[t.Nombre].Count > 0))
        {
            resultado[tabla.Nombre] = new JsonArray([.. filas[tabla.Nombre].OrderBy(f => f.Key).Select(f => (JsonNode)f.Value)]);
        }

        return resultado;
    }

    private static JsonObject Fila(Tabla tabla, DbDataReader l)
    {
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
            'D' => DateOnly.ParseExact(v.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => v.GetString(),
        };
    }
}

/// <summary>
/// Publica los eventos de FIN con sus filas (SPEC-SYN-002 §7.3; IT-658): a cada tipo de <see cref="TablasDeFinanzasReplicadas.TiposConFilas"/> le agrega el campo opcional <c>filas</c>
/// (tabla → filas completas, tal como quedaron en la transacción), sin subir la versión. El central las copia sin recalcular. Lo registra <c>FinanzasModulo</c> solo para
/// <c>RegistroDeCambios</c>: los demás módulos publican sin cambio.
/// </summary>
public sealed class EventosConFilasDeFinanzas(IEventos eventos, ComandosSql sql) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (!TablasDeFinanzasReplicadas.TiposConFilas.Contains(evento.Tipo, StringComparer.Ordinal))
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        var cuerpo = JsonNode.Parse(evento.Cuerpo)!.AsObject();
        var lecturas = TablasDeFinanzasReplicadas.Directas(evento.Tipo, JsonElement.Parse(evento.Cuerpo));
        cuerpo["filas"] = await TablasDeFinanzasReplicadas.LeerAsync(sql, evento.EmpresaId, lecturas, cancelacion);
        return await eventos.PublicarAsync(evento with { Cuerpo = cuerpo.ToJsonString(RespuestasApi.OpcionesJson) }, cancelacion);
    }
}
