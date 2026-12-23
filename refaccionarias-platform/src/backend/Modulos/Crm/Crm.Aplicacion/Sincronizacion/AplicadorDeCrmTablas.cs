using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Plataforma.Compartido.Datos;
using Plataforma.Crm.Contratos;

namespace Plataforma.Crm.Aplicacion.Sincronizacion;

/// <summary>
/// Las tablas de CRM que viajan al central y qué filas lleva cada evento (SPEC-SYN-002 §7.3 «regla del evento completo», §8.3; IT-753). Las usan la sucursal, al publicar
/// (<see cref="RegistroDeCrm.EventoAsync"/>), y el central, al aplicar: las dos vías leen la misma lista de columnas. <c>empresa_id</c> no viaja en la fila (es la del sobre).
/// <para>Un evento de interacción, tarea, prospecto o segmento lleva su fila. Uno de oportunidad lleva la oportunidad y las etapas que cita; si avanza, gana o pierde, también todo su
/// historial y las etapas que el historial cita. La etapa no tiene evento propio (D1): viaja dentro de los de oportunidad.</para>
/// </summary>
public static class TablasDeCrmReplicadas
{
    /// <summary>Columna: <c>g</c> identificador, <c>t</c> texto, <c>j</c> JSON, <c>d</c> decimal, <c>n</c> entero, <c>b</c> sí o no, <c>f</c> fecha y hora universal, <c>D</c> día.</summary>
    public sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla: sus columnas (sin <c>empresa_id</c>), su llave (<c>id</c>; el prospecto usa <c>tercero_id</c>), sus referencias a otras de CRM (columna → tabla y tipo para <c>Falta</c>),
    /// si es de la empresa y no de la sucursal (<c>DeEmpresa</c>), el orden en que se leen y, si su nombre es único en la empresa, el ancho de esa columna (D2).
    /// </summary>
    public sealed record Tabla(
        string Nombre, Columna[] Columnas, IReadOnlyList<(string Columna, string Tabla, string Tipo)> Referencias, string Llave = "id", bool DeEmpresa = false, string Orden = "creado_en, id",
        int AnchoDelNombre = 0)
    {
        /// <summary>Lo que la cuenta de operar puede hacer en ella (<see cref="TablasDeCrm"/>): sin actualizar, la fila se inserta una vez y no se toca más.</summary>
        public bool Mutable { get; } = TablasDeCrm.Declaracion.Tablas.Single(t => t.Nombre == Nombre).Operaciones.HasFlag(OperacionesDeTabla.Actualizar);

        public bool Versionada { get; } = Columnas.Any(c => c.Nombre == "version");

        public Columna Col(string nombre) => Columnas.Single(c => c.Nombre == nombre);
    }

    /// <summary>La fila raíz de un evento: su tabla, su identificador, el tipo con que se declara como clave y si el evento lleva el historial completo.</summary>
    public sealed record RaizDeEvento(string Tabla, Guid Id, string Tipo, bool Completa);

    public const string Interaccion = "crm.interaccion";
    public const string Tarea = "crm.tarea";
    public const string Oportunidad = "crm.oportunidad";
    public const string Etapa = "crm.etapa";
    public const string Prospecto = "crm.prospecto";
    public const string Segmento = "crm.segmento";

    private const string Auditoria = " creado_en:f creado_por:g dispositivo_id:g actualizado_en:f actualizado_por:g version:n";
    private const string DeSucursal = "id:g sucursal_id:g ";

    private static Columna[] Columnas(string texto) =>
        [.. texto.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))];

    /// <summary>En el orden en que se escriben (llaves foráneas primero).</summary>
    public static readonly Tabla[] Todas =
    [
        new("crm_etapa", Columnas("id:g nombre:t orden:n probabilidad_base:n tipo:t activa:b" + Auditoria), [], DeEmpresa: true, AnchoDelNombre: 80),
        new(
            "crm_oportunidad",
            Columnas(
                DeSucursal + "tercero_id:g titulo:t monto_estimado:d moneda:t etapa_id:g probabilidad:n fecha_esperada:D responsable_id:g estado:t motivo_cierre_id:g cerrada_en:f "
                + "relacionado_tipo:t relacionado_id:g relacionado_folio:t por_vencer_avisada_para:D vencida_avisada_para:D" + Auditoria),
            [("etapa_id", "crm_etapa", Etapa)]),
        new(
            "crm_oportunidad_historial",
            Columnas(DeSucursal + "oportunidad_id:g version_resultante:n etapa_anterior_id:g etapa_nueva_id:g momento:f usuario_id:g dispositivo_id:g"),
            [("oportunidad_id", "crm_oportunidad", Oportunidad), ("etapa_anterior_id", "crm_etapa", Etapa), ("etapa_nueva_id", "crm_etapa", Etapa)], Orden: "version_resultante, id"),
        new(
            "crm_interaccion",
            Columnas(
                DeSucursal + "tercero_id:g contacto_id:g tipo:t momento:f resumen:t relacionado_tipo:t relacionado_id:g relacionado_folio:t creado_en:f creado_por:g dispositivo_id:g"),
            []),
        new(
            "crm_tarea",
            Columnas(
                DeSucursal + "tercero_id:g asunto:t responsable_id:g fecha_compromiso:D estado:t resultado:t cerrada_en:f cerrada_por:g origen:t origen_clave:t relacionado_tipo:t "
                + "relacionado_id:g relacionado_folio:t vencida_avisada_para:D por_vencer_avisada_para:D" + Auditoria),
            []),
        new(
            "crm_prospecto_dato",
            Columnas("tercero_id:g sucursal_id:g origen:t interes:t calificacion:t convertido_en:f convertido_por:g" + Auditoria),
            [], Llave: "tercero_id", Orden: "tercero_id"),
        new("crm_segmento", Columnas("id:g nombre:t criterios:j" + Auditoria), [], DeEmpresa: true, AnchoDelNombre: 120),
    ];

    public static readonly IReadOnlyDictionary<string, Tabla> PorNombre = Todas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Los tipos que aplica el central y que llevan filas: todos los <c>crm.*</c> que se publican hoy.</summary>
    public static readonly IReadOnlyList<string> TiposConFilas =
    [
        EventosDeCrm.InteraccionRegistrada, EventosDeCrm.TareaCreada, EventosDeCrm.TareaActualizada, EventosDeCrm.TareaCerrada, EventosDeCrm.TareaVencida,
        EventosDeCrm.OportunidadCreada, EventosDeCrm.OportunidadActualizada, EventosDeCrm.OportunidadAvanzada, EventosDeCrm.OportunidadGanada, EventosDeCrm.OportunidadPerdida,
        EventosDeCrm.ProspectoRegistrado, EventosDeCrm.ProspectoActualizado, EventosDeCrm.ProspectoConvertido, EventosDeCrm.SegmentoGuardado,
    ];

    /// <summary>La fila raíz del evento: la interacción, la tarea, la oportunidad o el segmento (propiedad <c>id</c>) o el prospecto (<c>terceroId</c>).</summary>
    public static RaizDeEvento? Raiz(string tipo, JsonElement c)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        (string Tabla, string Clave, string Propiedad, bool Completa)? destino =
            tipo.StartsWith("crm.interaccion.", StringComparison.Ordinal) ? ("crm_interaccion", Interaccion, "id", false)
            : tipo.StartsWith("crm.tarea.", StringComparison.Ordinal) ? ("crm_tarea", Tarea, "id", false)
            : tipo is EventosDeCrm.OportunidadCreada or EventosDeCrm.OportunidadActualizada ? ("crm_oportunidad", Oportunidad, "id", false)
            : tipo.StartsWith("crm.oportunidad.", StringComparison.Ordinal) ? ("crm_oportunidad", Oportunidad, "id", true)
            : tipo.StartsWith("crm.prospecto.", StringComparison.Ordinal) ? ("crm_prospecto_dato", Prospecto, "terceroId", false)
            : tipo.StartsWith("crm.segmento.", StringComparison.Ordinal) ? ("crm_segmento", Segmento, "id", false)
            : null;
        return destino is { } d && Uno(c, d.Propiedad) is { } id ? new RaizDeEvento(d.Tabla, id, d.Clave, d.Completa) : null;
    }

    /// <summary>El tipo con que se declara como clave una fila de la tabla (el historial es de su oportunidad).</summary>
    public static string TipoDe(string tabla) => tabla switch
    {
        "crm_etapa" => Etapa,
        "crm_interaccion" => Interaccion,
        "crm_tarea" => Tarea,
        "crm_prospecto_dato" => Prospecto,
        "crm_segmento" => Segmento,
        _ => Oportunidad,
    };

    private static Guid? Uno(JsonElement c, string propiedad) =>
        c.ValueKind == JsonValueKind.Object && c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String && Guid.TryParse(v.GetString(), out var g) ? g : null;

    /// <summary>El filtro (<c>@o</c> es el identificador de la raíz) con que se lee una tabla para el evento de esa raíz; nulo si el evento no lleva filas de ella.</summary>
    private static string? Filtro(Tabla tabla, RaizDeEvento raiz)
    {
        if (raiz.Tabla == "crm_oportunidad" && tabla.Nombre == "crm_etapa")
        {
            return raiz.Completa
                ? "id IN (SELECT etapa_id FROM crm_oportunidad WHERE id = @o UNION SELECT etapa_anterior_id FROM crm_oportunidad_historial WHERE oportunidad_id = @o "
                    + "UNION SELECT etapa_nueva_id FROM crm_oportunidad_historial WHERE oportunidad_id = @o)"
                : "id IN (SELECT etapa_id FROM crm_oportunidad WHERE id = @o)";
        }

        if (raiz.Tabla == "crm_oportunidad" && tabla.Nombre == "crm_oportunidad_historial")
        {
            return raiz.Completa ? "oportunidad_id = @o" : null;
        }

        return tabla.Nombre == raiz.Tabla ? tabla.Llave + " = @o" : null;
    }

    /// <summary>Lee las filas que deja el hecho, ya escritas en la transacción (ver la clase). Solo de la empresa; por tabla, en orden de escritura.</summary>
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
            if (Filtro(tabla, raiz) is not { } filtro)
            {
                continue;
            }

            var filas = await sql.ListarAsync(
                $"SELECT {string.Join(", ", tabla.Columnas.Select(x => x.Nombre))} FROM {tabla.Nombre} WHERE empresa_id = @e AND {filtro} ORDER BY {tabla.Orden}", l => Fila(tabla, l), ct,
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

    /// <summary>El nombre con el sufijo de D2 de IT-753: <c>~</c> y los últimos 12 dígitos del identificador, recortando el nombre para que quepa en <paramref name="ancho"/>. Lo usan el aplicador y la línea base.</summary>
    internal static string NombreConSufijo(string nombre, Guid id, int ancho)
    {
        var sufijo = "~" + id.ToString("N")[^12..];
        return nombre[..Math.Min(nombre.Length, ancho - sufijo.Length)] + sufijo;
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
