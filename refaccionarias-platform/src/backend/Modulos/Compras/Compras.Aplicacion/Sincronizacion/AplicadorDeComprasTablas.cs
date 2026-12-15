using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Compras.Contratos;
using Plataforma.Core.Contratos;

namespace Plataforma.Compras.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de COM que viajan al central y qué filas toca cada evento (SPEC-SYN-002 §7.3 «regla del evento completo», §8.3; IT-659). Las usan la sucursal, al publicar, y el central,
/// al aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila: es la del sobre; las columnas generadas (<c>documento_vigente</c>,
/// <c>folio_vigente</c>) tampoco.
/// <para><b>Producto por proveedor</b> (IT-662): es de la empresa (sin <c>sucursal_id</c>) y no tiene evento propio. Viaja en las <c>filas</c> del evento de la compra cuyas líneas lo
/// citan (<see cref="ProductoProveedor"/>) y en la línea base. Si en el central ya hay otro con el mismo proveedor y producto, código o principal, queda el del central (D1), y la
/// línea apunta al del central solo si coinciden proveedor y producto (<see cref="ResolverProductoProveedorAsync"/>); si no, nulo.</para>
/// </summary>
public static class TablasDeComprasReplicadas
{
    /// <summary>Columna: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal, <c>D</c> día.</summary>
    public sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla: sus columnas (sin <c>empresa_id</c>), su padre (columna que lo cita y tabla: sus filas se reemplazan con las del padre), sus referencias de COM (columna → tabla y tipo
    /// para <c>Falta</c>) y las columnas que solo suben (de 0 a 1; <c>corregido</c> del historial de costos). Con <c>version</c>, gana la mayor o igual; sin ella ni padre versionado, la
    /// fila se inserta una vez.
    /// </summary>
    public sealed record Tabla(string Nombre, Columna[] Columnas, (string Columna, string Tabla)? Padre, IReadOnlyList<(string Columna, string Tabla, string Tipo)> Referencias, string[]? QueSoloSuben = null,
        HijaDeDocumento Hija = HijaDeDocumento.Inmutable)
    {
        public bool Versionada { get; } = Columnas.Any(c => c.Nombre == "version");

        public Columna Col(string nombre) => Columnas.Single(c => c.Nombre == nombre);
    }

    /// <summary>
    /// Qué se hace con una línea ya guardada cuando su documento se reescribe, según lo que la cuenta de operar puede hacer en la tabla (<c>TablasDeCompras</c>): <c>Inmutable</c>, nada;
    /// <c>Reemplazable</c>, se borra si el documento ya no la trae (un cambio reemplaza las líneas con otros identificadores); <c>Mutable</c>, se reescribe (la vigencia de un origen).
    /// </summary>
    public enum HijaDeDocumento
    {
        Inmutable,
        Reemplazable,
        Mutable,
    }

    public const string Tercero = "ter.tercero";
    public const string Concepto = "cat.concepto";
    public const string Compra = "com.compra";
    public const string Orden = "com.orden";
    public const string Requisicion = "com.requisicion";
    public const string Cotizacion = "com.cotizacion_proveedor";
    public const string Recepcion = "com.recepcion";
    public const string Devolucion = "com.devolucion";
    public const string DocumentoProveedor = "com.documento_proveedor";

    private const string Creacion = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Auditoria = Creacion + " actualizado_en:f actualizado_por:g version:n";
    private const string Folio = " folio_serie:t folio_numero:n folio:t";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    /// <summary>En el orden en que se escriben (llaves foráneas primero). Todas son de sucursal.</summary>
    public static readonly Tabla[] Todas =
    [
        new("com_requisicion", Columnas("id:g sucursal_id:g" + Folio + " area:t observaciones:t estado_accion:t motivo_id:g motivo:t huella:t" + Auditoria), null, []),
        new(
            "com_requisicion_linea", Columnas("id:g sucursal_id:g requisicion_id:g orden:n concepto_id:g cantidad:d fecha_requerida:D nota:t creado_en:f"),
            ("requisicion_id", "com_requisicion"), [], Hija: HijaDeDocumento.Reemplazable),
        new(
            "com_cotizacion_proveedor",
            Columnas("id:g sucursal_id:g proveedor_id:g requisicion_id:g referencia_proveedor:t fecha:D vigente_hasta:D plazo_entrega_dias:n moneda:t descartada:b huella:t" + Auditoria),
            null, [("requisicion_id", "com_requisicion", Requisicion)]),
        new(
            "com_cotizacion_proveedor_linea",
            Columnas("id:g sucursal_id:g cotizacion_id:g orden:n concepto_id:g cantidad:d costo_unitario:d requisicion_linea_id:g creado_en:f"),
            ("cotizacion_id", "com_cotizacion_proveedor"), []),
        new(
            "com_compra",
            Columnas(
                "id:g sucursal_id:g" + Folio + " proveedor_id:g documento_proveedor:t fecha_documento:D almacen_id:g estado:t importe_total:d moneda:t observaciones:t cerrada_motivo:t "
                + "cancelada_motivo:t huella:t orden_id:g" + Auditoria),
            null, [("orden_id", "com_orden", Orden)]),
        new(
            "com_compra_linea",
            Columnas("id:g sucursal_id:g compra_id:g orden:n concepto_id:g cantidad:d costo_unitario:d importe:d producto_proveedor_id:g creado_en:f"),
            ("compra_id", "com_compra"), [], Hija: HijaDeDocumento.Reemplazable),
        new(
            "com_orden",
            Columnas(
                "id:g sucursal_id:g" + Folio + " proveedor_id:g cotizacion_id:g almacen_id:g fecha_entrega_esperada:D observaciones:t importe_total:d moneda:t estado:t autorizacion_id:g "
                + "huella_autorizada:t autorizado_por:g autorizado_en:f compra_id:g motivo_id:g motivo:t huella:t" + Auditoria),
            null, [("cotizacion_id", "com_cotizacion_proveedor", Cotizacion), ("compra_id", "com_compra", Compra)]),
        new(
            "com_orden_linea",
            Columnas("id:g sucursal_id:g orden_id:g orden:n concepto_id:g cantidad:d costo_unitario:d importe:d requisicion_linea_id:g cotizacion_linea_id:g creado_en:f"),
            ("orden_id", "com_orden"), [], Hija: HijaDeDocumento.Reemplazable),
        new(
            "com_recepcion",
            Columnas("id:g sucursal_id:g" + Folio + " compra_id:g tipo:t corrige_a_id:g almacen_id:g observaciones:t motivo_id:g autorizacion_id:g huella:t" + Creacion),
            null, [("compra_id", "com_compra", Compra), ("corrige_a_id", "com_recepcion", Recepcion)]),
        new(
            "com_recepcion_linea",
            Columnas(
                "id:g sucursal_id:g recepcion_id:g compra_linea_id:g recepcion_linea_origen_id:g cantidad_recibida:d cantidad_danada:d costo_unitario:d movimiento_id:g "
                + "movimiento_danados_id:g almacen_danados_id:g exceso:d acumulada_resultante:d costo_promedio_resultante:d autorizacion_id:g creado_en:f"),
            ("recepcion_id", "com_recepcion"), [("compra_linea_id", "com_compra_linea", "com.compra_linea"), ("recepcion_linea_origen_id", "com_recepcion_linea", "com.recepcion_linea")]),
        new(
            "com_costo_historial", Columnas("id:g sucursal_id:g proveedor_id:g concepto_id:g costo_unitario:d recepcion_linea_id:g corregido:b creado_en:f"), null,
            [("recepcion_linea_id", "com_recepcion_linea", "com.recepcion_linea")], ["corregido"]),
        new(
            "com_devolucion", Columnas("id:g sucursal_id:g" + Folio + " recepcion_id:g motivo_id:g observaciones:t autorizacion_id:g huella:t" + Creacion), null,
            [("recepcion_id", "com_recepcion", Recepcion)]),
        new(
            "com_devolucion_linea",
            Columnas("id:g sucursal_id:g devolucion_id:g recepcion_linea_id:g origen:t cantidad:d almacen_id:g movimiento_id:g costo_unitario:d costo_recepcion:d creado_en:f"),
            ("devolucion_id", "com_devolucion"), [("recepcion_linea_id", "com_recepcion_linea", "com.recepcion_linea")]),
        new(
            "com_documento_proveedor",
            Columnas(
                "id:g sucursal_id:g tipo:t proveedor_id:g folio_proveedor:t fecha_documento:D vence:D subtotal:d impuestos:d total:d importe_referencia:d diferencia:d moneda:t "
                + "observaciones:t autorizacion_id:g por_pagar_id:g estado:t motivo_id:g motivo:t huella:t" + Auditoria),
            null, []),
        new(
            "com_documento_proveedor_origen", Columnas("id:g sucursal_id:g documento_id:g origen_tipo:t origen_id:g importe_referencia:d vigente:b creado_en:f"),
            ("documento_id", "com_documento_proveedor"), [], Hija: HijaDeDocumento.Mutable),
    ];

    /// <summary>El producto por proveedor (IT-662): de la empresa, sin <c>sucursal_id</c>; no está en <see cref="Todas"/> porque no es de sucursal. Se escribe antes que las líneas.</summary>
    public static readonly Tabla ProductoProveedor = new(
        "com_producto_proveedor", Columnas("id:g proveedor_id:g concepto_id:g codigo_proveedor:t es_principal:b activo:b" + Auditoria), null, []);

    /// <summary>
    /// D1 (IT-662): el producto por proveedor que el central ya tiene para el proveedor de la compra y el producto de la línea, o nulo. Por la llave única (empresa, proveedor,
    /// producto) hay uno a lo más: si es el mismo que traía la línea, queda; si es otro (dado de alta en otra sucursal), la línea apunta a él; nunca a uno de otro proveedor o producto.
    /// </summary>
    public static async Task<Guid?> ResolverProductoProveedorAsync(ComandosSql sql, Guid empresaId, Guid compraId, Guid conceptoId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var ids = await sql.ListarAsync(
            "SELECT pp.id FROM com_producto_proveedor pp JOIN com_compra c ON c.proveedor_id = pp.proveedor_id "
            + "WHERE c.id = @c AND c.empresa_id = @e AND pp.empresa_id = @e AND pp.concepto_id = @k LIMIT 1",
            l => l.GetGuid(0), ct, ("@c", compraId), ("@e", empresaId), ("@k", conceptoId));
        return ids.Count == 0 ? null : ids[0];
    }

    /// <summary>
    /// D1 (IT-662): si el central ya tiene OTRO producto por proveedor con el mismo proveedor y producto, el mismo proveedor y código, o principal del mismo producto (las tres llaves
    /// únicas de la tabla). Entonces queda el del central y el que llega no se escribe.
    /// </summary>
    public static async Task<bool> ProductoProveedorChocaAsync(ComandosSql sql, Guid empresaId, JsonElement fila, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var t = ProductoProveedor;
        var principal = Valor(t.Col("es_principal"), fila) is true && Valor(t.Col("activo"), fila) is true;
        return await sql.ContarAsync(
            "SELECT COUNT(*) FROM com_producto_proveedor WHERE empresa_id = @e AND id <> @id AND ((proveedor_id = @p AND (concepto_id = @k OR codigo_proveedor = @codigo)) "
            + "OR (@principal = 1 AND principal_clave = @k))",
            ct, ("@e", empresaId), ("@id", Valor(t.Col("id"), fila)), ("@p", Valor(t.Col("proveedor_id"), fila)), ("@k", Valor(t.Col("concepto_id"), fila)),
            ("@codigo", Valor(t.Col("codigo_proveedor"), fila)), ("@principal", principal ? 1 : 0)) > 0;
    }

    public static readonly IReadOnlyDictionary<string, Tabla> PorNombre = Todas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Los tipos que llevan filas: todos los de COM.</summary>
    public static readonly IReadOnlyList<string> TiposConFilas =
    [
        EventosDeCompras.CompraRegistrada, EventosDeCompras.CompraActualizada, EventosDeCompras.CompraCancelada, EventosDeCompras.CompraCerrada, EventosDeCompras.RecepcionRegistrada,
        EventosDeCompras.RecepcionCorregida, EventosDeCompras.DevolucionRegistrada, EventosDeCompras.RequisicionRegistrada, EventosDeCompras.RequisicionActualizada,
        EventosDeCompras.RequisicionCancelada, EventosDeCompras.RequisicionRechazada, EventosDeCompras.CotizacionProveedorRegistrada, EventosDeCompras.CotizacionProveedorDescartada,
        EventosDeCompras.OrdenRegistrada, EventosDeCompras.OrdenActualizada, EventosDeCompras.OrdenAutorizada, EventosDeCompras.OrdenEnviada, EventosDeCompras.OrdenCancelada,
        EventosDeCompras.OrdenCerrada, EventosDeCompras.DocumentoProveedorRegistrado, EventosDeCompras.DocumentoProveedorCancelado,
    ];

    /// <summary>La fila raíz de cada familia de eventos: tabla, propiedad del cuerpo con su identificador y tipo de referencia.</summary>
    public static (string Tabla, string Propiedad, string Tipo)? Raiz(string tipo) => tipo switch
    {
        _ when tipo.StartsWith("com.compra.", StringComparison.Ordinal) => ("com_compra", "compraId", Compra),
        _ when tipo.StartsWith("com.recepcion.", StringComparison.Ordinal) => ("com_recepcion", "recepcionId", Recepcion),
        _ when tipo.StartsWith("com.devolucion.", StringComparison.Ordinal) => ("com_devolucion", "devolucionId", Devolucion),
        _ when tipo.StartsWith("com.requisicion.", StringComparison.Ordinal) => ("com_requisicion", "requisicionId", Requisicion),
        _ when tipo.StartsWith("com.cotizacion_proveedor.", StringComparison.Ordinal) => ("com_cotizacion_proveedor", "cotizacionId", Cotizacion),
        _ when tipo.StartsWith("com.orden.", StringComparison.Ordinal) => ("com_orden", "ordenId", Orden),
        _ when tipo.StartsWith("com.documento_proveedor.", StringComparison.Ordinal) => ("com_documento_proveedor", "documentoId", DocumentoProveedor),
        _ => null,
    };

    private static Guid? Uno(JsonElement c, string propiedad) =>
        c.ValueKind == JsonValueKind.Object && c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String ? v.GetGuid() : null;

    /// <summary>
    /// Lee las filas que tocó el hecho, ya escritas en la transacción: la raíz (y, en una recepción, su compra, cuyo estado cambió), la compra de una orden, las hijas completas de cada
    /// documento leído y, en una recepción, el historial de costos de sus líneas y de las que corrige. Solo de la empresa; por tabla y en orden de escritura.
    /// </summary>
    public static async Task<JsonObject> LeerAsync(ComandosSql sql, Guid empresaId, string tipo, JsonElement c, CancellationToken ct)
    {
        var filas = new Dictionary<string, Dictionary<Guid, JsonObject>>(StringComparer.Ordinal);
        async Task<IReadOnlyList<JsonObject>> LeerUnaAsync(string nombre, string columna, IReadOnlyCollection<Guid> valores)
        {
            var tabla = nombre == ProductoProveedor.Nombre ? ProductoProveedor : PorNombre[nombre];
            var lista = valores.Distinct().ToList();
            if (lista.Count == 0)
            {
                return [];
            }

            var leidas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(x => x.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND {columna} IN ({string.Join(", ", lista.Select((_, i) => $"@v{i}"))})",
                l => Fila(tabla, l), ct, [("@e", empresaId), .. lista.Select((v, i) => ($"@v{i}", (object?)v))]);
            var destino = filas.TryGetValue(nombre, out var d) ? d : filas[nombre] = [];
            foreach (var fila in leidas)
            {
                destino[Id(fila, "id")!.Value] = fila;
            }

            return leidas;
        }

        if (Raiz(tipo) is not { } raiz || Uno(c, raiz.Propiedad) is not { } id)
        {
            return [];
        }

        var raices = await LeerUnaAsync(raiz.Tabla, "id", [id]);
        if (raiz.Tabla == "com_recepcion")
        {
            _ = await LeerUnaAsync("com_compra", "id", [.. raices.Select(f => Id(f, "compra_id")).OfType<Guid>()]);
        }
        else if (raiz.Tabla == "com_orden")
        {
            _ = await LeerUnaAsync("com_compra", "id", [.. raices.Select(f => Id(f, "compra_id")).OfType<Guid>()]);
        }

        foreach (var hija in Todas.Where(t => t.Padre is not null))
        {
            var (columna, padre) = hija.Padre!.Value;
            if (filas.TryGetValue(padre, out var padres))
            {
                _ = await LeerUnaAsync(hija.Nombre, columna, padres.Keys);
            }
        }

        if (filas.TryGetValue("com_recepcion_linea", out var lineas))
        {
            _ = await LeerUnaAsync(
                "com_costo_historial", "recepcion_linea_id", [.. lineas.Keys.Concat(lineas.Values.Select(f => Id(f, "recepcion_linea_origen_id")).OfType<Guid>())]);
        }

        // El producto por proveedor que citan las líneas de compra (IT-662): sin evento propio, viaja con la compra (creado o cambiado después del enlace).
        if (filas.TryGetValue("com_compra_linea", out var lineasDeCompra))
        {
            _ = await LeerUnaAsync(ProductoProveedor.Nombre, "id", [.. lineasDeCompra.Values.Select(f => Id(f, "producto_proveedor_id")).OfType<Guid>()]);
        }

        var resultado = new JsonObject();
        foreach (var tabla in Todas.Prepend(ProductoProveedor).Where(t => filas.TryGetValue(t.Nombre, out var f) && f.Count > 0))
        {
            resultado[tabla.Nombre] = new JsonArray([.. filas[tabla.Nombre].OrderBy(f => f.Key).Select(f => (JsonNode)f.Value)]);
        }

        return resultado;
    }

    private static Guid? Id(JsonObject fila, string columna) => fila[columna] is { } v ? Guid.Parse(v.GetValue<string>()) : null;

    /// <summary>Las columnas de la tabla, en su orden, como fila JSON (también la usa la línea base de COM).</summary>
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
            'D' => DateOnly.ParseExact(v.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => v.GetString(),
        };
    }
}

/// <summary>
/// Publica los eventos de COM con sus filas (SPEC-SYN-002 §7.3; IT-659): a cada tipo de <see cref="TablasDeComprasReplicadas.TiposConFilas"/> le agrega el campo opcional <c>filas</c>
/// (tabla → filas completas, tal como quedaron en la transacción), sin subir la versión. El central las copia sin recalcular. Lo registra <c>ComprasModulo</c> solo para el
/// <c>RegistroDeCambios</c> de COM: los demás módulos publican sin cambio.
/// </summary>
public sealed class EventosConFilasDeCompras(IEventos eventos, ComandosSql sql) : IEventos
{
    public async Task<long> PublicarAsync(EventoNuevo evento, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (!TablasDeComprasReplicadas.TiposConFilas.Contains(evento.Tipo, StringComparer.Ordinal))
        {
            return await eventos.PublicarAsync(evento, cancelacion);
        }

        var cuerpo = JsonNode.Parse(evento.Cuerpo)!.AsObject();
        cuerpo["filas"] = await TablasDeComprasReplicadas.LeerAsync(sql, evento.EmpresaId, evento.Tipo, JsonElement.Parse(evento.Cuerpo), cancelacion);
        return await eventos.PublicarAsync(evento with { Cuerpo = cuerpo.ToJsonString(RespuestasApi.OpcionesJson) }, cancelacion);
    }
}
