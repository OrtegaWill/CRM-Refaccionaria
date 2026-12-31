using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de FIS que viajan al central y qué filas lleva cada evento <c>fis.comprobante.*</c> (SPEC-SYN-002 §7.3 «regla del evento completo» y §8.3; IT-664). Las usan la sucursal, al
/// publicar (<see cref="ConFilasAsync"/>, campo <c>filas</c> opcional, sin subir la versión del evento), y el central, al aplicar: las dos vías leen la misma lista de columnas.
/// <c>empresa_id</c> no viaja en la fila (es la del sobre) ni las columnas generadas (<c>sustituto_vivo</c>, <c>global_viva_sucursal</c>, <c>ampara_activo</c>,
/// <c>devolucion_activa</c>, <c>timbrado_unico</c>).
/// <para><c>registrado</c> lleva el comprobante completo: él, conceptos, impuestos, documentos y relaciones. Los cambios de estado llevan el comprobante y sus documentos (que se liberan
/// con <c>activo = 0</c>), también los de su sustituto, y, según D1, <c>timbrado</c> el XML timbrado y <c>cancelado</c> el acuse. <b>No viajan</b>: <c>fis_cola</c>, <c>fis_bitacora</c>, el XML sellado o de
/// solicitud, ni nada de configuración (emisor, certificados, credenciales, catálogos).</para>
/// </summary>
public static class TablasDeFiscalReplicadas
{
    /// <summary>
    /// Columna: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal (como texto: la columna JSON de MySQL guarda números como coma flotante), <c>n</c> entero, <c>b</c> sí o no,
    /// <c>f</c> fecha y hora universal, <c>h</c> fecha y hora local sin milésimas, <c>D</c> día, <c>x</c> bytes (Base64).
    /// </summary>
    public sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla: sus columnas (sin <c>empresa_id</c>), sus referencias (columna → tabla y tipo para <c>Falta</c>), el filtro de sus filas en el registro (<c>@c</c> = comprobante) y,
    /// si viaja en los cambios de estado, el de esos eventos.
    /// </summary>
    public sealed record Tabla(string Nombre, Columna[] Columnas, IReadOnlyList<(string Columna, string Tabla, string Tipo)> Referencias, string Filtro, string? EnCambios)
    {
        public bool Versionada { get; } = Columnas.Any(c => c.Nombre == "version");

        public Columna Col(string nombre) => Columnas.Single(c => c.Nombre == nombre);
    }

    public const string Comprobante = "fis.comprobante";
    public const string Certificado = "fis.certificado";
    public const string VersionDeCatalogo = "fis.catalogo_version";
    public const string Documento = "ven.documento";

    private const string Creacion = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Auditoria = Creacion + " actualizado_en:f actualizado_por:g version:n";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    /// <summary>
    /// Al acuse de una cancelación por sustitución, el documento del sustituto pasa a amparar y su atención se limpia: el evento del original lleva también al sustituto (y sus
    /// documentos), para que el central no se quede con el papel viejo.
    /// </summary>
    private const string DelComprobanteOSuSustituto = "(id = @c OR sustituye_a_id = @c)";

    private static (string, string, string) AComprobante(string columna) => (columna, "fis_comprobante", Comprobante);

    /// <summary>En el orden en que se escriben (lo citado antes que quien lo cita).</summary>
    public static readonly Tabla[] Todas =
    [
        new(
            "fis_comprobante",
            Columnas(
                "id:g sucursal_id:g tipo:t estado:t requiere_atencion:b atencion_motivo:t ambiente:t proveedor:t proveedor_documento_id:t serie:t folio:t fecha:h zona_horaria:t "
                + "emisor_rfc:t emisor_nombre:t emisor_regimen:t lugar_expedicion:t receptor_tercero_id:g receptor_rfc:t receptor_nombre:t receptor_regimen:t receptor_codigo_postal:t "
                + "uso_cfdi:t forma_pago:t forma_pago_origen:t forma_pago_elegida_por:g forma_pago_elegida_en:f global_partes_retenidas:t metodo_pago:t moneda:t subtotal:d descuento:d impuestos:d total:d ajuste_total:d certificado_id:g certificado_numero:t catalogo_version_id:g "
                + "armado_numero:n periodo_desde:D periodo_hasta:D periodicidad:t parte:n sustituye_a_id:g reintento_de_id:g uuid:t timbrado_en:f certificado_sat:t rechazo_codigo:t "
                + "rechazo_mensaje:t cancelacion_motivo:t cancelacion_id:g cancelacion_sustituto_uuid:t cancelacion_solicitada_en:f cancelado_en:f cancelacion_rechazo:t" + Auditoria),
            [
                AComprobante("sustituye_a_id"), AComprobante("reintento_de_id"), ("certificado_id", "fis_certificado", Certificado),
                ("catalogo_version_id", "fis_catalogo_version", VersionDeCatalogo),
            ],
            "id = @c", EnCambios: DelComprobanteOSuSustituto),
        new(
            "fis_comprobante_concepto",
            Columnas(
                "id:g sucursal_id:g comprobante_id:g numero:n documento_linea_id:g documento_id:g clave_producto:t no_identificacion:t cantidad:d clave_unidad:t unidad:t descripcion:t "
                + "valor_unitario:d importe:d descuento:d base:d objeto_impuesto:t ajuste:d" + Creacion),
            [AComprobante("comprobante_id")], "comprobante_id = @c", EnCambios: null),
        new(
            "fis_comprobante_impuesto",
            Columnas("id:g sucursal_id:g concepto_id:g numero:n base:d impuesto_sat:t tipo_factor:t tasa_o_cuota:d importe:d" + Creacion),
            [("concepto_id", "fis_comprobante_concepto", "fis.comprobante_concepto")], "concepto_id IN (SELECT id FROM fis_comprobante_concepto WHERE comprobante_id = @c)",
            EnCambios: null),
        new(
            "fis_comprobante_documento",
            Columnas("id:g sucursal_id:g comprobante_id:g documento_venta_id:g documento_folio:t papel:t devolucion_id:g total:d activo:b" + Auditoria),
            [AComprobante("comprobante_id")], "comprobante_id = @c",
            EnCambios: "comprobante_id IN (SELECT id FROM fis_comprobante WHERE empresa_id = @e AND sucursal_id = @s AND " + DelComprobanteOSuSustituto + ")"),
        new(
            "fis_comprobante_relacion", Columnas("id:g sucursal_id:g comprobante_id:g relacionado_id:g uuid_relacionado:t tipo_relacion:t" + Creacion),
            [AComprobante("comprobante_id"), AComprobante("relacionado_id")], "comprobante_id = @c", EnCambios: null),
        new(
            "fis_comprobante_xml", Columnas("id:g sucursal_id:g comprobante_id:g tipo:t numero:n contenido:x sha256:x" + Creacion),
            [AComprobante("comprobante_id")], "comprobante_id = @c AND tipo = @x", EnCambios: "comprobante_id = @c AND tipo = @x"),
    ];

    /// <summary>
    /// DEC-265 (1): la versión de catálogo que cita el comprobante viaja en el registro como referencia, solo su fila de identidad y vigencia (sin los valores del catálogo). Es del
    /// producto, sin empresa ni sucursal; el central la inserta si no la tiene. Los certificados nunca viajan (DEC-265 (2)).
    /// </summary>
    public static readonly Tabla VersionDeCatalogoTabla = new(
        "fis_catalogo_version", Columnas("id:g nombre_archivo:t sha256:x publicado_en:D cargado_en:f estado:t filas:n creado_en:f actualizado_en:f version:n"), [],
        "id = (SELECT catalogo_version_id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s)", null);

    public static readonly IReadOnlyDictionary<string, Tabla> PorNombre = Todas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Los siete tipos que aplica el central.</summary>
    public static readonly IReadOnlyList<string> Tipos =
    [
        EventosFiscales.Registrado, EventosFiscales.Timbrado, EventosFiscales.Rechazado, EventosFiscales.Descartado, EventosFiscales.CancelacionSolicitada,
        EventosFiscales.CancelacionRechazada, EventosFiscales.Cancelado,
    ];

    /// <summary>D1: el XML que lleva cada tipo (solo <c>timbrado</c> y <c>cancelado</c>).</summary>
    public static string? XmlDe(string tipo) => tipo switch
    {
        EventosFiscales.Timbrado => "timbrado",
        EventosFiscales.Cancelado => "acuse",
        _ => null,
    };

    /// <summary>Las tablas que lleva un tipo de evento.</summary>
    public static IEnumerable<Tabla> DelTipo(string tipo) =>
        Todas.Where(t => (tipo == EventosFiscales.Registrado || t.EnCambios is not null) && (t.Nombre != "fis_comprobante_xml" || XmlDe(tipo) is not null));

    /// <summary>El comprobante del cuerpo (<c>comprobanteId</c>).</summary>
    public static Guid? ComprobanteDe(JsonElement c) =>
        c.ValueKind == JsonValueKind.Object && c.TryGetProperty("comprobanteId", out var v) && v.ValueKind == JsonValueKind.String && Guid.TryParse(v.GetString(), out var g) ? g : null;

    /// <summary>
    /// El cuerpo del evento con <c>filas</c>: lo que el hecho dejó escrito en la transacción, leído de la empresa y la sucursal. Lo llaman los casos de uso que publican, justo antes de
    /// publicar.
    /// </summary>
    public static async Task<string> ConFilasAsync(ComandosSql sql, Guid empresaId, Guid sucursalId, Guid comprobanteId, string tipo, string cuerpo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var nodo = JsonNode.Parse(cuerpo)!.AsObject();
        var filas = new JsonObject();
        foreach (var tabla in DelTipo(tipo))
        {
            var leidas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(x => x.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND sucursal_id = @s AND {(tipo == EventosFiscales.Registrado ? tabla.Filtro : tabla.EnCambios)} "
                + $"ORDER BY {(tabla.Nombre == "fis_comprobante" ? "id" : "creado_en, id")}",
                l => Fila(tabla, l), ct, ("@e", empresaId), ("@s", sucursalId), ("@c", comprobanteId), ("@x", XmlDe(tipo)));
            if (leidas.Count > 0)
            {
                filas[tabla.Nombre] = new JsonArray([.. leidas.Select(f => (JsonNode)f)]);
            }
        }

        // En todos los tipos: el comprobante de un cambio de estado también cita su versión, y el central puede haberla reasignado (DEC-265).
        {
            var version = VersionDeCatalogoTabla;
            var leidas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", version.Columnas.Select(x => x.Nombre))} FROM {version.Nombre} WHERE {version.Filtro}", l => Fila(version, l), ct,
                ("@e", empresaId), ("@s", sucursalId), ("@c", comprobanteId));
            if (leidas.Count > 0)
            {
                filas[version.Nombre] = new JsonArray([.. leidas.Select(f => (JsonNode)f)]);
            }
        }

        nodo["filas"] = filas;
        return nodo.ToJsonString();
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
                    'd' => JsonValue.Create(l.GetDecimal(i).ToString(CultureInfo.InvariantCulture)),
                    'n' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture)),
                    'b' => JsonValue.Create(Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture) != 0),
                    'f' => JsonValue.Create(ComandosSql.Fecha(l, i)),
                    'h' => JsonValue.Create(l.GetDateTime(i).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
                    'D' => JsonValue.Create(DateOnly.FromDateTime(l.GetDateTime(i)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    'x' => JsonValue.Create(Convert.ToBase64String((byte[])l.GetValue(i))),
                    _ => JsonValue.Create(l.GetValue(i) is byte[] b ? Encoding.UTF8.GetString(b) : Convert.ToString(l.GetValue(i), CultureInfo.InvariantCulture)),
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
            'd' => v.ValueKind == JsonValueKind.String ? decimal.Parse(v.GetString()!, NumberStyles.Number, CultureInfo.InvariantCulture) : v.GetDecimal(),
            'n' => v.GetInt64(),
            'b' => v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.Number && v.GetInt32() != 0),
            'f' => Truncar(v.GetDateTimeOffset().ToUniversalTime()),
            'h' => DateTime.ParseExact(v.GetString()!, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            'D' => DateOnly.ParseExact(v.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            'x' => Convert.FromBase64String(v.GetString()!),
            _ => v.GetString(),
        };
    }

    private static DateTimeOffset Truncar(DateTimeOffset f) => new(f.UtcTicks - (f.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);
}
