using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Taller.Contratos;

namespace Plataforma.Taller.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de TAL que viajan al central y qué filas lleva cada evento (SPEC-SYN-002 §7.3 «regla del evento completo», §8.3; IT-661). Las usan la sucursal, al publicar
/// (<see cref="RegistroDeTaller.EventoAsync"/>), y el central, al aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila (es la del sobre) ni
/// las columnas generadas (<c>vigente_clave</c>, <c>abierto_clave</c>, <c>en_curso_tecnico</c>).
/// <para>Un evento de una orden lleva la orden completa: ella, su bitácora y todo lo que cuelga de ella, más las listas de verificación que cita y los campos obligatorios de su tipo
/// de unidad (que no tienen evento propio). Un evento de técnico o de bahía lleva su fila. <b>No viajan</b>: <c>tal_recepcion_borrador</c> y <c>tal_cita</c>.</para>
/// </summary>
public static class TablasDeTallerReplicadas
{
    /// <summary>Columna: <c>g</c> identificador, <c>t</c> texto, <c>j</c> JSON, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal, <c>D</c> día.</summary>
    public sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla: sus columnas (sin <c>empresa_id</c>), sus referencias a otras de TAL (columna → tabla y tipo para <c>Falta</c>), el filtro con que se leen sus filas de una orden
    /// (<c>@o</c>, <c>@e</c>) y, si es de la empresa y no de la sucursal, <c>DeEmpresa</c>. <c>Diferida</c>: la columna que cierra un ciclo de llaves y se escribe al final.
    /// </summary>
    public sealed record Tabla(string Nombre, Columna[] Columnas, IReadOnlyList<(string Columna, string Tabla, string Tipo)> Referencias, string? PorOrden, bool DeEmpresa = false,
        string? Diferida = null)
    {
        /// <summary>Lo que la cuenta de operar puede hacer en ella (<see cref="TablasDeTaller"/>): sin actualizar, la fila se inserta una vez y no se toca más.</summary>
        public bool Mutable { get; } = TablasDeTaller.Declaracion.Tablas.Single(t => t.Nombre == Nombre).Operaciones.HasFlag(OperacionesDeTabla.Actualizar);

        public bool Versionada { get; } = Columnas.Any(c => c.Nombre == "version");

        public Columna Col(string nombre) => Columnas.Single(c => c.Nombre == nombre);
    }

    public const string Orden = "tal.orden";
    public const string Tecnico = "tal.tecnico";
    public const string Bahia = "tal.bahia";
    public const string Tercero = "ter.tercero";

    private const string Creacion = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Auditoria = Creacion + " actualizado_en:f actualizado_por:g version:n";
    private const string Insercion = Creacion + " version:n";
    private const string DeSucursal = "id:g sucursal_id:g ";
    private const string DeLaOrden = "orden_id = @o";
    private const string Listas =
        "id IN (SELECT lista_id FROM tal_recepcion WHERE orden_id = @o UNION SELECT lista_id FROM tal_control_calidad WHERE orden_id = @o "
        + "UNION SELECT p.lista_id FROM tal_lista_verificacion_punto p JOIN tal_verificacion_respuesta r ON r.punto_id = p.id WHERE r.orden_id = @o)";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    private static (string, string, string) A(string columna, string tabla) => (columna, tabla, tabla.Replace("tal_", "tal.", StringComparison.Ordinal));

    private static (string, string, string) AOrden(string columna = "orden_id") => (columna, "tal_orden", Orden);

    private static (string, string, string) ATecnico => ("tecnico_id", "tal_tecnico", Tecnico);

    /// <summary>En el orden en que se escriben (llaves foráneas primero; <c>tal_orden_linea.presupuesto_linea_id</c> cierra un ciclo y va al final).</summary>
    public static readonly Tabla[] Todas =
    [
        new("tal_tecnico", Columnas(DeSucursal + "usuario_id:g especialidades:t activo:b" + Auditoria), [], null),
        new("tal_bahia", Columnas(DeSucursal + "codigo:t nombre:t tipos_unidad:j activa:b" + Auditoria), [], null),
        new(
            "tal_orden",
            Columnas(
                DeSucursal + "folio_serie:t folio_numero:n folio:t tipo:t estado:t estado_desde:f cliente_id:g cliente_nombre:t unidad_id:g unidad_tipo_id:g unidad_identificador:t "
                + "unidad_descripcion:t unidad_vehiculo:t unidad_placa:t unidad_numero_serie:t cita_id:g orden_original_id:g motivo_ingreso:t sintomas:t asesor_id:g fecha_prometida:f "
                + "complementario_pendiente:b sin_aceptacion:b documento_venta_id:g documento_venta_folio:t terminada_en:f lista_entrega_en:f pagada_en:f entregada_en:f cancelada_en:f "
                + "motivo_cancelacion:t cancelacion_autorizacion_id:g" + Auditoria),
            [AOrden("orden_original_id")], "id = @o"),
        new(
            "tal_orden_evento",
            Columnas(DeSucursal + "orden_id:g numero:n accion:t estado_anterior:t estado_nuevo:t detalle:j nota:t autorizacion_id:g usuario_id:g dispositivo_id:g momento:f"),
            [AOrden()], DeLaOrden),
        new("tal_lista_verificacion", Columnas("id:g nombre:t momento:t tipo_unidad_id:g activa:b" + Auditoria), [], Listas, DeEmpresa: true),
        new(
            "tal_lista_verificacion_punto", Columnas("id:g lista_id:g numero:n texto:t tipo_respuesta:t obligatorio:b activo:b" + Auditoria),
            [A("lista_id", "tal_lista_verificacion")], "lista_id IN (SELECT id FROM tal_lista_verificacion WHERE " + Listas + ")", DeEmpresa: true),
        new(
            "tal_recepcion_campo", Columnas("id:g tipo_unidad_id:g campo:t obligatorio:b" + Auditoria), [], "tipo_unidad_id = (SELECT unidad_tipo_id FROM tal_orden WHERE id = @o)",
            DeEmpresa: true),
        new(
            "tal_recepcion",
            Columnas(
                DeSucursal + "orden_id:g lectura_uso:d medida_uso:t lectura_anterior:d lectura_menor_nota:t nivel_combustible:t condiciones:t observaciones:t recibio_id:g recibida_en:f "
                + "lista_id:g aceptacion_archivo_id:g aceptacion_nombre:t aceptacion_momento:f aceptacion_huella:t sin_aceptacion_motivo:t" + Auditoria),
            [AOrden(), A("lista_id", "tal_lista_verificacion")], DeLaOrden),
        new(
            "tal_verificacion_respuesta",
            Columnas(DeSucursal + "orden_id:g momento:t punto_id:g numero:n punto_texto:t tipo_respuesta:t obligatorio:b respuesta:t nota:t ronda:n" + Auditoria),
            [AOrden(), A("punto_id", "tal_lista_verificacion_punto")], DeLaOrden),
        new("tal_pertenencia", Columnas(DeSucursal + "orden_id:g numero:n clase:t descripcion:t retirada:b" + Auditoria), [AOrden()], DeLaOrden),
        new(
            "tal_hallazgo",
            Columnas(DeSucursal + "orden_id:g numero:n descripcion:t gravedad:t clase:t origen:t estado:t motivo_descarte:t registro_id:g atendido_orden_id:g" + Auditoria),
            [AOrden(), AOrden("atendido_orden_id")], DeLaOrden),
        new(
            "tal_presupuesto",
            Columnas(
                DeSucursal + "orden_id:g version_numero:n es_complementario:b estado:t vigente_hasta:D moneda:t precios_con_impuesto:b subtotal:d descuento_total:d impuestos:d total:d "
                + "observaciones:t huella:t enviado_en:f enviado_por:g motivo_descarte:t" + Auditoria),
            [AOrden()], DeLaOrden),
        new(
            "tal_orden_linea",
            Columnas(
                DeSucursal + "orden_id:g numero:n presupuesto_id:g presupuesto_linea_id:g tipo:t concepto_id:g libre:b codigo:t descripcion:t unidad_clave:t unidad_nombre:t "
                + "maneja_existencias:b almacen_id:g tecnico_id:g tiempo_estimado_min:n hallazgo_id:g sustituye_a_id:g aporta_cliente:b compatibilidad:t lista_precio_id:g precio_lista:d "
                + "precio_origen:t precio_convenido:d descuento_manual:d descuento_tipo:t descuento_porcentaje:d descuento_monto:d precio_aplicado:d base:d impuestos:d importe:d "
                + "cantidad_presupuestada:d cantidad_autorizada:d cantidad_consumida:d cantidad_cobrada:d cantidad_no_requerida:d no_requerida_motivo:t estado:t motivo_cancelacion:t"
                + Auditoria),
            [AOrden(), A("presupuesto_id", "tal_presupuesto"), ATecnico, A("hallazgo_id", "tal_hallazgo"), A("sustituye_a_id", "tal_orden_linea")], DeLaOrden,
            Diferida: "presupuesto_linea_id"),
        new(
            "tal_presupuesto_linea",
            Columnas(
                DeSucursal + "presupuesto_id:g orden_linea_id:g numero:n cantidad:d tipo:t concepto_id:g libre:b codigo:t descripcion:t unidad_clave:t unidad_nombre:t maneja_existencias:b "
                + "almacen_id:g lista_precio_id:g precio_lista:d precio_origen:t precio_convenido:d descuento_manual:d descuento_tipo:t descuento_porcentaje:d descuento_monto:d "
                + "precio_aplicado:d base:d impuestos:d importe:d" + Insercion),
            [A("presupuesto_id", "tal_presupuesto"), A("orden_linea_id", "tal_orden_linea")], "presupuesto_id IN (SELECT id FROM tal_presupuesto WHERE orden_id = @o)"),
        new(
            "tal_presupuesto_linea_impuesto", Columnas(DeSucursal + "presupuesto_linea_id:g clave:t nombre:t tasa:d monto:d creado_en:f version:n"),
            [A("presupuesto_linea_id", "tal_presupuesto_linea")], PorPresupuestoLinea),
        new(
            "tal_presupuesto_linea_autorizacion", Columnas(DeSucursal + "presupuesto_linea_id:g accion:t autorizacion_id:g autorizador_id:g creado_en:f version:n"),
            [A("presupuesto_linea_id", "tal_presupuesto_linea")], PorPresupuestoLinea),
        new(
            "tal_autorizacion",
            Columnas(
                DeSucursal + "orden_id:g presupuesto_id:g presupuesto_huella:t resultado:t autorizo_nombre:t medio:t evidencia_archivo_id:g registro_id:g autorizada_en:f total_autorizado:d "
                + "observaciones:t corrige_id:g motivo_correccion:t" + Insercion),
            [AOrden(), A("presupuesto_id", "tal_presupuesto"), A("corrige_id", "tal_autorizacion")], DeLaOrden),
        new(
            "tal_autorizacion_linea",
            Columnas(DeSucursal + "autorizacion_id:g orden_linea_id:g presupuesto_linea_id:g decision:t cantidad_autorizada:d creado_en:f version:n"),
            [A("autorizacion_id", "tal_autorizacion"), A("orden_linea_id", "tal_orden_linea"), A("presupuesto_linea_id", "tal_presupuesto_linea")],
            "autorizacion_id IN (SELECT id FROM tal_autorizacion WHERE orden_id = @o)"),
        new(
            "tal_linea_surtido", Columnas(DeSucursal + "orden_id:g solicitada_en:f solicitada_por:g solicitud_nota:t" + Auditoria),
            [AOrden(), A("id", "tal_orden_linea")], DeLaOrden),
        new(
            "tal_entrega_refaccion",
            Columnas(
                DeSucursal + "orden_id:g orden_linea_id:g sentido:t cantidad:d almacen_id:g tecnico_id:g almacenista_id:g movimiento_id:g costo_unitario:d entrega_original_id:g motivo:t "
                + "condicion:t reponer:b nota:t" + Insercion),
            [AOrden(), A("orden_linea_id", "tal_orden_linea"), ATecnico, A("entrega_original_id", "tal_entrega_refaccion")], DeLaOrden),
        new(
            "tal_sustitucion",
            Columnas(DeSucursal + "orden_id:g linea_original_id:g linea_nueva_id:g cantidad:d motivo:t hereda:b precios_con_impuesto:b" + Insercion),
            [AOrden(), A("linea_original_id", "tal_orden_linea"), A("linea_nueva_id", "tal_orden_linea")], DeLaOrden),
        new(
            "tal_sustitucion_impuesto", Columnas(DeSucursal + "sustitucion_id:g clave:t nombre:t tasa:d monto:d creado_en:f version:n"),
            [A("sustitucion_id", "tal_sustitucion")], "sustitucion_id IN (SELECT id FROM tal_sustitucion WHERE orden_id = @o)"),
        new(
            "tal_control_calidad",
            Columnas(DeSucursal + "orden_id:g ronda:n lista_id:g resultado:t motivo:t observaciones:t reviso_id:g revision_independiente:b momento:f" + Insercion),
            [AOrden(), A("lista_id", "tal_lista_verificacion")], DeLaOrden),
        new(
            "tal_control_calidad_prueba", Columnas(DeSucursal + "control_id:g numero:n descripcion:t resultado:t medicion:t nota:t" + Insercion),
            [A("control_id", "tal_control_calidad")], "control_id IN (SELECT id FROM tal_control_calidad WHERE orden_id = @o)"),
        new(
            "tal_actividad",
            Columnas(
                DeSucursal + "orden_id:g orden_linea_id:g control_calidad_id:g clase:t descripcion:t tecnico_id:g estado:t tiempo_estimado_min:n inicio:f fin:f minutos_reales:n "
                + "observaciones:t archivos:j motivo_cancelacion:t" + Auditoria),
            [AOrden(), A("orden_linea_id", "tal_orden_linea"), A("control_calidad_id", "tal_control_calidad"), ATecnico], DeLaOrden),
        new(
            "tal_actividad_tramo", Columnas(DeSucursal + "actividad_id:g tecnico_id:g inicio:f fin:f motivo_pausa:t corregido_motivo:t" + Auditoria),
            [A("actividad_id", "tal_actividad"), ATecnico], "actividad_id IN (SELECT id FROM tal_actividad WHERE orden_id = @o)"),
        new(
            "tal_asignacion", Columnas(DeSucursal + "orden_id:g actividad_id:g papel:t tecnico_id:g bahia_id:g desde:f hasta:f motivo_cambio:t" + Auditoria),
            [AOrden(), A("actividad_id", "tal_actividad"), ATecnico, ("bahia_id", "tal_bahia", Bahia)], DeLaOrden),
        new(
            "tal_cierre",
            Columnas(DeSucursal + "orden_id:g numero:n clase:t estado:t documento_id:g documento_folio:t total:d autorizacion_id:g cerro_id:g momento:f" + Auditoria),
            [AOrden()], DeLaOrden),
        new(
            "tal_cierre_linea", Columnas(DeSucursal + "cierre_id:g orden_linea_id:g documento_linea_id:g cantidad:d" + Insercion),
            [A("cierre_id", "tal_cierre"), A("orden_linea_id", "tal_orden_linea")], "cierre_id IN (SELECT id FROM tal_cierre WHERE orden_id = @o)"),
        new(
            "tal_consumo_no_cobrado",
            Columnas(DeSucursal + "orden_id:g orden_linea_id:g cierre_id:g cantidad:d clasificacion:t motivo:t autorizacion_id:g" + Insercion),
            [AOrden(), A("orden_linea_id", "tal_orden_linea"), A("cierre_id", "tal_cierre")], DeLaOrden),
        new(
            "tal_entrega",
            Columnas(
                DeSucursal + "orden_id:g lectura_uso_salida:d recibio_nombre:t aceptacion_archivo_id:g sin_aceptacion_motivo:t condicion_pago:t saldo_al_entregar:d autorizacion_saldo_id:g "
                + "entrego_id:g momento:f" + Insercion),
            [AOrden()], DeLaOrden),
        new(
            "tal_garantia",
            Columnas(DeSucursal + "orden_id:g orden_linea_id:g unidad_id:g tipo:t desde:D vigente_hasta_fecha:D uso_inicial:d vigente_hasta_uso:d condiciones:t" + Insercion),
            [AOrden(), A("orden_linea_id", "tal_orden_linea")], DeLaOrden),
    ];

    private const string PorPresupuestoLinea =
        "presupuesto_linea_id IN (SELECT pl.id FROM tal_presupuesto_linea pl JOIN tal_presupuesto p ON p.id = pl.presupuesto_id WHERE p.orden_id = @o)";

    public static readonly IReadOnlyDictionary<string, Tabla> PorNombre = Todas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Los tipos que aplica el central y que llevan filas: todos los <c>tal.*</c> que se publican hoy (la cita no tiene operación todavía).</summary>
    public static readonly IReadOnlyList<string> TiposConFilas =
    [
        EventosDeTaller.OrdenAbierta, EventosDeTaller.OrdenPresupuestada, EventosDeTaller.OrdenAutorizada, EventosDeTaller.OrdenRechazada, EventosDeTaller.OrdenTerminada,
        EventosDeTaller.OrdenEntregada, EventosDeTaller.OrdenCancelada, EventosDeTaller.RecomendacionRegistrada, EventosDeTaller.OrdenActualizada, EventosDeTaller.HallazgoGuardado,
        EventosDeTaller.PresupuestoDescartado, EventosDeTaller.TecnicoRegistrado, EventosDeTaller.TecnicoActualizado, EventosDeTaller.BahiaRegistrada, EventosDeTaller.BahiaActualizada,
        EventosDeTaller.AsignacionRegistrada, EventosDeTaller.AsignacionCerrada, EventosDeTaller.RefaccionEntregada, EventosDeTaller.RefaccionDevuelta, EventosDeTaller.SurtidoActualizado,
        EventosDeTaller.LineaSustituida, EventosDeTaller.ActividadRegistrada, EventosDeTaller.ActividadActualizada, EventosDeTaller.CalidadRegistrada,
        EventosDeTaller.CobroComplementarioGenerado, EventosDeTaller.ConsumoClasificado, EventosDeTaller.GarantiaOtorgada,
    ];

    /// <summary>La fila raíz del evento: el técnico o la bahía (propiedad <c>id</c>) o la orden (<c>ordenId</c>, en el cuerpo o en uno de sus objetos).</summary>
    public static (string Tabla, Guid Id, string Tipo)? Raiz(string tipo, JsonElement c)
    {
        if (tipo.StartsWith("tal.tecnico.", StringComparison.Ordinal) || tipo.StartsWith("tal.bahia.", StringComparison.Ordinal))
        {
            var tecnico = tipo.StartsWith("tal.tecnico.", StringComparison.Ordinal);
            return Uno(c, "id") is { } id ? (tecnico ? "tal_tecnico" : "tal_bahia", id, tecnico ? Tecnico : Bahia) : null;
        }

        return Buscar(c, "ordenId") is { } orden ? ("tal_orden", orden, Orden) : null;
    }

    /// <summary>El identificador en la propiedad del cuerpo o, si no está, en la de alguno de sus objetos (<c>actividad</c>, <c>entrega</c>, <c>orden</c>).</summary>
    public static Guid? Buscar(JsonElement c, string propiedad)
    {
        if (Uno(c, propiedad) is { } v)
        {
            return v;
        }

        if (c.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var p in c.EnumerateObject())
        {
            if (p.Name != "filas" && Uno(p.Value, propiedad) is { } anidado)
            {
                return anidado;
            }
        }

        return null;
    }

    private static Guid? Uno(JsonElement c, string propiedad) =>
        c.ValueKind == JsonValueKind.Object && c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String && Guid.TryParse(v.GetString(), out var g) ? g : null;

    /// <summary>
    /// Lee las filas que deja el hecho, ya escritas en la transacción: la del técnico o la bahía, o la orden completa (ver la clase). Solo de la empresa; por tabla, en orden de
    /// escritura y, dentro de cada una, por creación (lo citado antes que quien lo cita).
    /// </summary>
    public static async Task<JsonObject> LeerAsync(ComandosSql sql, Guid empresaId, string tipo, JsonElement c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var resultado = new JsonObject();
        if (Raiz(tipo, c) is not { } raiz)
        {
            return resultado;
        }

        foreach (var tabla in Todas)
        {
            string? filtro = raiz.Tabla == "tal_orden" ? tabla.PorOrden : tabla.Nombre == raiz.Tabla ? "id = @o" : null;
            if (filtro is null)
            {
                continue;
            }

            var orden = tabla.Columnas.Any(x => x.Nombre == "creado_en") ? "creado_en, id" : "id";
            var filas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(x => x.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND {filtro} ORDER BY {orden}", l => Fila(tabla, l), ct,
                ("@e", empresaId), ("@o", raiz.Id));
            if (filas.Count > 0)
            {
                resultado[tabla.Nombre] = new JsonArray([.. filas.Select(f => (JsonNode)f)]);
            }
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
