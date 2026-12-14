using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Plataforma.Compartido.Datos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>Tipo de una columna del bloque de CAT: cómo se lee de la base, cómo se escribe en el JSON canónico y cómo se lee de vuelta.</summary>
internal enum TipoCat
{
    Guid,
    GuidONulo,
    Texto,
    TextoONulo,
    Logico,
    EnteroONulo,
    Decimal2,
    Decimal2ONulo,
    Decimal4,
    Decimal4ONulo,
    Decimal6,
    Fecha,
    FechaONula,
}

/// <summary>Una columna: nombre en el JSON, nombre en la tabla y tipo.</summary>
/// <remarks><see cref="Opcional"/>: columna agregada a <c>formato: 1</c> (SPEC-CAT-003 T-1): nula no se escribe y ausente se lee nula.</remarks>
internal sealed record ColumnaCat(string Json, string Db, TipoCat Tipo, bool Opcional = false)
{
    public bool Nula => Tipo is TipoCat.GuidONulo or TipoCat.TextoONulo or TipoCat.EnteroONulo or TipoCat.Decimal2ONulo or TipoCat.Decimal4ONulo or TipoCat.FechaONula;
}

/// <summary>
/// Una lista del bloque y su tabla. La columna 0 es siempre <c>id</c> y la 1 <c>empresaId</c>. <see cref="Reemplaza"/>: la tabla que CAT reemplaza por
/// conjunto (códigos, impuestos por concepto, conversiones): al activar se quitan las filas locales del padre que el bloque trae y que el central ya no tiene.
/// <see cref="Opcional"/>: lista agregada a <c>formato: 1</c> (IT-607): si el bloque no la trae se lee vacía. <see cref="DeSucursal"/>: dato de una sucursal (columna 2,
/// <c>sucursalId</c>); solo viaja en la línea base de esa sucursal, nunca en la versión.
/// </summary>
internal sealed record TablaCat(string Lista, string Tabla, ColumnaCat[] Columnas, string? Reemplaza = null, bool Opcional = false, bool DeSucursal = false)
{
    public int Indice(string json) => Array.FindIndex(Columnas, c => c.Json == json);

    public string Consulta =>
        $"SELECT {string.Join(", ", Columnas.Select(c => c.Db))} FROM {Tabla} WHERE empresa_id = @e{(DeSucursal ? " AND sucursal_id = @s" : string.Empty)} ORDER BY id";
}

/// <summary>
/// Formato y lectura de la sección de CAT de la versión de ámbito <c>empresa</c> (SPEC-SYN-002 §5, §8.5; IT-518). El JSON es canónico, como el de CORE: sin
/// espacios, listas ordenadas por identificador, importes con dos decimales, porcentajes y costos con cuatro, factores con seis, fechas de vigencia en hora
/// universal con milisegundos, y sin columnas de origen ni el número de versión de fila. Mismos datos, mismos bytes. No lleva <c>cat_importacion</c> (es
/// operación de quien importa), imágenes (§8.5: van aparte y no detienen la activación) ni <c>cat_producto_detalle</c>,
/// que CAT nunca escribe (la cuenta de operar solo puede leerla, <c>TablasDeCatalogo</c>).
/// </summary>
internal static class CapturaDeCatalogo
{
    public const int Formato = 1;
    public const string Seccion = "cat";

    private static ColumnaCat C(string json, string db, TipoCat tipo) => new(json, db, tipo);

    private static readonly ColumnaCat Id = C("id", "id", TipoCat.Guid);
    private static readonly ColumnaCat Empresa = C("empresaId", "empresa_id", TipoCat.Guid);

    private static ColumnaCat[] Clasificacion(params ColumnaCat[] extra) =>
        [Id, Empresa, C("clave", "clave", TipoCat.Texto), C("nombre", "nombre", TipoCat.Texto), .. extra, C("activo", "activo", TipoCat.Logico)];

    /// <summary>Las tablas en orden de activación: lo referido antes que quien lo refiere («un precio nunca llega antes que su producto», §8.5).</summary>
    public static readonly TablaCat[] Tablas =
    [
        new("unidades", "cat_unidad_medida", Clasificacion()),
        new("conversiones", "cat_conversion_unidad",
            [Id, Empresa, C("desdeUnidadId", "desde_unidad_id", TipoCat.Guid), C("haciaUnidadId", "hacia_unidad_id", TipoCat.Guid), C("factor", "factor", TipoCat.Decimal6)],
            Reemplaza: "desdeUnidadId"),
        new("impuestos", "cat_impuesto", Clasificacion(C("tasa", "tasa", TipoCat.Decimal4))),
        new("marcas", "cat_marca", Clasificacion()),
        new("categorias", "cat_categoria", Clasificacion(C("padreId", "padre_id", TipoCat.GuidONulo))),
        new("conceptos", "cat_concepto",
        [
            Id, Empresa, C("tipo", "tipo", TipoCat.Texto), C("codigo", "codigo", TipoCat.Texto), C("nombre", "nombre", TipoCat.Texto),
            C("descripcion", "descripcion", TipoCat.TextoONulo), C("categoriaId", "categoria_id", TipoCat.GuidONulo), C("marcaId", "marca_id", TipoCat.GuidONulo),
            C("unidadMedidaId", "unidad_medida_id", TipoCat.Guid), C("manejaExistencias", "maneja_existencias", TipoCat.Logico),
            C("costoReferencia", "costo_referencia", TipoCat.Decimal4ONulo), C("estado", "estado", TipoCat.Texto), C("sustitutoId", "sustituto_id", TipoCat.GuidONulo),
            C("revisionEstado", "revision_estado", TipoCat.TextoONulo) with { Opcional = true }, C("altaSucursalId", "alta_sucursal_id", TipoCat.GuidONulo) with { Opcional = true },
        ]),
        new("servicios", "cat_servicio_detalle",
            [Id, Empresa, C("conceptoId", "concepto_id", TipoCat.Guid), C("precioMinimo", "precio_minimo", TipoCat.Decimal2ONulo), C("duracionEstimadaMinutos", "duracion_estimada_minutos", TipoCat.EnteroONulo)]),
        new("codigos", "cat_codigo", [Id, Empresa, C("conceptoId", "concepto_id", TipoCat.Guid), C("valor", "valor", TipoCat.Texto), C("tipo", "tipo", TipoCat.Texto)], Reemplaza: "conceptoId"),
        new("conceptoImpuestos", "cat_concepto_impuesto", [Id, Empresa, C("conceptoId", "concepto_id", TipoCat.Guid), C("impuestoId", "impuesto_id", TipoCat.Guid)], Reemplaza: "conceptoId"),
        new("listas", "cat_lista_precio",
        [
            Id, Empresa, C("clave", "clave", TipoCat.Texto), C("nombre", "nombre", TipoCat.Texto), C("descripcion", "descripcion", TipoCat.TextoONulo),
            C("monedaId", "moneda_id", TipoCat.Guid), C("incluyeImpuesto", "incluye_impuesto", TipoCat.Logico), C("activa", "activa", TipoCat.Logico),
        ]),

        // Política de precio de sucursal (SPEC-CAT-002 §4; IT-607): dato de la empresa, después de categorías y listas. Si falta, vacía (sigue formato 1).
        new("politicas", "cat_politica_precio_sucursal",
        [
            Id, Empresa, C("listaPrecioId", "lista_precio_id", TipoCat.Guid), C("categoriaId", "categoria_id", TipoCat.GuidONulo),
            C("variacionMinPct", "variacion_min_pct", TipoCat.Decimal4), C("variacionMaxPct", "variacion_max_pct", TipoCat.Decimal4), C("activa", "activa", TipoCat.Logico),
            C("vigenteDesde", "vigente_desde", TipoCat.Fecha),
        ], Opcional: true),
        new("precios", "cat_precio",
        [
            Id, Empresa, C("conceptoId", "concepto_id", TipoCat.Guid), C("listaPrecioId", "lista_precio_id", TipoCat.Guid), C("importe", "importe", TipoCat.Decimal2),
            C("vigenteDesde", "vigente_desde", TipoCat.Fecha), C("vigenteHasta", "vigente_hasta", TipoCat.FechaONula), C("estado", "estado", TipoCat.Texto),
            C("motivo", "motivo", TipoCat.TextoONulo), C("canceladoEn", "cancelado_en", TipoCat.FechaONula), C("canceladoPor", "cancelado_por", TipoCat.GuidONulo),
            C("motivoCancelacion", "motivo_cancelacion", TipoCat.TextoONulo),
        ]),
        new("margenes", "cat_margen_minimo",
            [Id, Empresa, C("conceptoId", "concepto_id", TipoCat.GuidONulo), C("categoriaId", "categoria_id", TipoCat.GuidONulo), C("porcentaje", "porcentaje", TipoCat.Decimal4)]),
        new("equivalencias", "cat_equivalencia",
        [
            Id, Empresa, C("conceptoId", "concepto_id", TipoCat.Guid), C("equivalenteId", "equivalente_id", TipoCat.Guid), C("direccion", "direccion", TipoCat.Texto),
            C("nota", "nota", TipoCat.TextoONulo), C("activa", "activa", TipoCat.Logico),
        ]),
    ];

    /// <summary>
    /// Precio de sucursal (SPEC-CAT-002 §4, DV2-10; IT-607): dato de la sucursal. Solo en la línea base de la sucursal que lo creó (SPEC-SYN-002 §8.6), nunca en la
    /// versión: lo demás sube por su evento. Sin <c>creado_por</c> (columna de origen), como las otras listas.
    /// </summary>
    public static readonly TablaCat PreciosSucursal = new("preciosSucursal", "cat_precio_sucursal",
    [
        Id, Empresa, C("sucursalId", "sucursal_id", TipoCat.Guid), C("conceptoId", "concepto_id", TipoCat.Guid), C("listaPrecioId", "lista_precio_id", TipoCat.Guid),
        C("importe", "importe", TipoCat.Decimal2), C("vigenteDesde", "vigente_desde", TipoCat.Fecha), C("vigenteHasta", "vigente_hasta", TipoCat.FechaONula),
        C("estado", "estado", TipoCat.Texto), C("motivo", "motivo", TipoCat.Texto), C("autorizacionId", "autorizacion_id", TipoCat.GuidONulo),
        C("canceladoEn", "cancelado_en", TipoCat.FechaONula), C("canceladoPor", "cancelado_por", TipoCat.GuidONulo), C("motivoCancelacion", "motivo_cancelacion", TipoCat.TextoONulo),
    ], DeSucursal: true);

    /// <summary>Las listas de la línea base: las de la versión y, al final, las de la sucursal.</summary>
    public static readonly TablaCat[] TablasDeLineaBase = [.. Tablas, PreciosSucursal];

    public static TablaCat Tabla(string lista) => Tablas.Single(t => t.Lista == lista);

    /// <summary>Las filas de la empresa (y de la sucursal, si la tabla es de sucursal) en una tabla, en el orden del bloque.</summary>
    public static Task<IReadOnlyList<object?[]>> LeerAsync(ComandosSql sql, TablaCat tabla, Guid empresaId, CancellationToken ct, Guid? sucursalId = null) =>
        sql.ListarAsync(tabla.Consulta, l => Leer(l, tabla.Columnas), ct, ("@e", empresaId), ("@s", sucursalId));

    /// <summary>El bloque completo de la empresa: <c>{ formato, seccion, empresaId, listas… }</c>.</summary>
    public static async Task<string> EscribirAsync(ComandosSql sql, Guid empresaId, CancellationToken ct)
    {
        using var memoria = new MemoryStream();
        await using (var w = Escritor(memoria))
        {
            w.WriteStartObject();
            w.WriteNumber("formato", Formato);
            w.WriteString("seccion", Seccion);
            w.WriteString("empresaId", empresaId.ToString("D", CultureInfo.InvariantCulture));
            foreach (var tabla in Tablas)
            {
                w.WriteStartArray(tabla.Lista);
                foreach (var fila in await LeerAsync(sql, tabla, empresaId, ct))
                {
                    EscribirFila(w, tabla.Columnas, fila);
                }

                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    /// <summary>Una fila en su forma canónica: dos filas con los mismos datos dan el mismo texto (así se decide qué filas son distintas al activar).</summary>
    public static string Canonica(ColumnaCat[] columnas, object?[] fila)
    {
        using var memoria = new MemoryStream();
        using (var w = Escritor(memoria))
        {
            EscribirFila(w, columnas, fila);
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    /// <summary>Lee una fila del bloque con los mismos tipos que <see cref="Leer"/>. Una propiedad que falta o con otro tipo lanza (formato inválido).</summary>
    public static object?[] DesdeJson(ColumnaCat[] columnas, JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("fila");
        }

        var fila = new object?[columnas.Length];
        for (var i = 0; i < columnas.Length; i++)
        {
            var c = columnas[i];
            if (c.Opcional && !e.TryGetProperty(c.Json, out _))
            {
                continue;
            }

            var v = e.GetProperty(c.Json);
            if (v.ValueKind == JsonValueKind.Null)
            {
                fila[i] = c.Nula ? null : throw new FormatException(c.Json);
                continue;
            }

            fila[i] = c.Tipo switch
            {
                TipoCat.Guid or TipoCat.GuidONulo => Guid.ParseExact(v.GetString()!, "D"),
                TipoCat.Texto or TipoCat.TextoONulo => v.GetString() ?? throw new FormatException(c.Json),
                TipoCat.Logico => v.GetBoolean(),
                TipoCat.EnteroONulo => v.GetInt32(),
                TipoCat.Fecha or TipoCat.FechaONula => DateTime.SpecifyKind(
                    DateTime.ParseExact(v.GetString()!, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None), DateTimeKind.Utc),
                _ => v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : throw new FormatException(c.Json),
            };
        }

        return fila;
    }

    private const string FormatoFecha = "yyyy-MM-dd'T'HH:mm:ss.fff";

    public static Utf8JsonWriter Escritor(Stream destino) => new(destino, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public static object?[] Leer(DbDataReader l, ColumnaCat[] columnas)
    {
        var fila = new object?[columnas.Length];
        for (var i = 0; i < columnas.Length; i++)
        {
            if (l.IsDBNull(i))
            {
                continue;
            }

            fila[i] = columnas[i].Tipo switch
            {
                TipoCat.Guid or TipoCat.GuidONulo => l.GetGuid(i),
                TipoCat.Texto or TipoCat.TextoONulo => l.GetString(i),
                TipoCat.Logico => l.GetBoolean(i),
                TipoCat.EnteroONulo => l.GetInt32(i),
                TipoCat.Fecha or TipoCat.FechaONula => DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc),
                _ => l.GetDecimal(i),
            };
        }

        return fila;
    }

    public static void EscribirFila(Utf8JsonWriter w, ColumnaCat[] columnas, object?[] fila)
    {
        w.WriteStartObject();
        for (var i = 0; i < columnas.Length; i++)
        {
            var c = columnas[i];
            if (c.Opcional && fila[i] is null)
            {
                continue;
            }

            switch (fila[i])
            {
                case null:
                    w.WriteNull(c.Json);
                    break;
                case Guid g:
                    w.WriteString(c.Json, g.ToString("D", CultureInfo.InvariantCulture));
                    break;
                case string s:
                    w.WriteString(c.Json, s);
                    break;
                case bool b:
                    w.WriteBoolean(c.Json, b);
                    break;
                case int n:
                    w.WriteNumber(c.Json, n);
                    break;
                case DateTime f:
                    w.WriteString(c.Json, f.ToString(FormatoFecha, CultureInfo.InvariantCulture));
                    break;
                case decimal d:
                    w.WritePropertyName(c.Json);
                    w.WriteRawValue(d.ToString(c.Tipo switch { TipoCat.Decimal2 or TipoCat.Decimal2ONulo => "F2", TipoCat.Decimal6 => "F6", _ => "F4" }, CultureInfo.InvariantCulture));
                    break;
                default:
                    throw new InvalidOperationException("Tipo de columna no esperado.");
            }
        }

        w.WriteEndObject();
    }
}
