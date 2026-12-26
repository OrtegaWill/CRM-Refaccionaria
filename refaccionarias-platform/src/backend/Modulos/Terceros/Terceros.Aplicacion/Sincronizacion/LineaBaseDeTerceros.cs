using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Terceros.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de TER (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-657), con el patrón de <c>ExportadorDeLineaBaseDeCaja</c>. TER es de la empresa, no de la sucursal: sus
/// tablas no llevan <c>sucursal_id</c> y el aislamiento es por empresa. <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación, así que ve la lectura consistente que
/// abre SYN, y entrega en bloques y en orden de carga: clasificaciones, terceros, roles, contactos, direcciones, condiciones, tipos de unidad, unidades y propietarios.
/// <c>CargarAsync</c> (central) solo inserta lo que falta: lo que ya llegó por los eventos (IT-657) no se pisa y repetir un bloque no cambia nada. Un bloque con una fila, un
/// identificador o una referencia de otra empresa, o a un padre que no se ha cargado, se rechaza completo (lanza, y SYN revierte). No viajan las importaciones.
/// </summary>
public sealed class ExportadorDeLineaBaseDeTerceros(ComandosSql sql, ISucursales sucursales) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    /// <summary>Columnas: <c>g</c> identificador, <c>t</c> texto, <c>d</c> decimal, <c>n</c> entero (también sí o no), <c>f</c> fecha y hora universal.</summary>
    private sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla que viaja: sus columnas (lista cerrada: ningún nombre de columna sale de lo recibido; sin las generadas), a qué filas de TER apunta y, si la tiene, su llave
    /// natural además del identificador. Todas llevan <c>empresa_id</c>.
    /// </summary>
    private sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, IReadOnlyList<(string Columna, string Tabla)> Padres, IReadOnlyList<string> Natural);

    private const string Auditoria = " creado_en:f creado_por:g dispositivo_id:g actualizado_en:f actualizado_por:g version:n";
    private const string DeEmpresa = "id:g empresa_id:g ";

    /// <summary>En orden de carga.</summary>
    private static readonly Tabla[] Tablas =
    [
        Nueva("ter_clasificacion", DeEmpresa + "clave:t nombre:t activa:n" + Auditoria, ""),
        Nueva(
            "ter_tercero",
            DeEmpresa + "tipo_persona:t nombre:t nombre_comercial:t identificador_fiscal:t identificador_fiscal_clave:t clave_externa:t clasificacion_id:g estado:t bloqueado_ventas:n "
            + "bloqueado_compras:n es_publico_general:n incompleto:n posible_duplicado:n nombre_busqueda:t" + Auditoria,
            "clasificacion_id:ter_clasificacion"),

        // El central da id propio a los roles que aplica de un evento (la foto no trae el suyo): el mismo rol se reconoce también por tercero y rol.
        Nueva("ter_tercero_rol", DeEmpresa + "tercero_id:g rol:t desde:f" + Auditoria, "tercero_id:ter_tercero", "tercero_id rol"),
        Nueva(
            "ter_contacto",
            DeEmpresa + "tercero_id:g nombre:t puesto:t telefono:t telefono_alterno:t correo:t preferencia_contacto:t es_principal:n consentimiento_comunicaciones:n consentimiento_en:f activo:n"
            + Auditoria,
            "tercero_id:ter_tercero"),
        Nueva(
            "ter_direccion",
            DeEmpresa + "tercero_id:g tipo:t calle:t numero_exterior:t numero_interior:t colonia:t municipio:t estado:t codigo_postal:t pais:t referencias:t activo:n" + Auditoria,
            "tercero_id:ter_tercero"),
        Nueva(
            "ter_condicion_cliente",
            DeEmpresa + "tercero_id:g lista_precio_id:g descuento_porcentaje:d descuento_desde:f descuento_hasta:f descuento_tope:d vendedor_id:g exige_unidad:n" + Auditoria,
            "tercero_id:ter_tercero"),
        Nueva("ter_condicion_proveedor", DeEmpresa + "tercero_id:g condiciones_pago:t plazo_entrega_dias:n moneda_id:g" + Auditoria, "tercero_id:ter_tercero"),
        Nueva("ter_tipo_unidad", DeEmpresa + "clave:t nombre:t medida_uso:t activo:n" + Auditoria, ""),
        Nueva(
            "ter_unidad", DeEmpresa + "tipo_unidad_id:g identificador:t descripcion:t medida_uso:t lectura_uso:d estado:t" + Auditoria, "tipo_unidad_id:ter_tipo_unidad"),
        Nueva(
            "ter_unidad_propietario", DeEmpresa + "unidad_id:g tercero_id:g desde:f hasta:f motivo:t" + Auditoria, "unidad_id:ter_unidad tercero_id:ter_tercero"),
    ];

    public string Modulo => "ter";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            await foreach (var filas in LeerAsync(tabla, empresaId, cancelacion))
            {
                yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, filas));
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var (tabla, filas) = Interpretar(bloque.Contenido);

        // BR-CORE-001: todo el bloque es de la empresa autenticada, o no se escribe nada.
        if (filas.Any(f => f["empresa_id"] is not Guid e || e != contexto.EmpresaId))
        {
            throw Rechazo("trae una fila de otra empresa");
        }

        var comprobados = new HashSet<(string, Guid)>();
        foreach (var fila in filas)
        {
            foreach (var (columna, padre) in tabla.Padres)
            {
                if (fila[columna] is Guid id && !comprobados.Contains((padre, id)))
                {
                    await ComprobarPadreAsync(padre, id, contexto, cancelacion);
                    _ = comprobados.Add((padre, id));
                }
            }

            if (await YaEstaAsync(tabla, fila, contexto, cancelacion) is { } presente)
            {
                Anotar(tabla, presente);
                continue;
            }

            // DEC-265: lo que llega de otra sucursal de la empresa conserva su identificador; la clave repetida lleva sufijo y el segundo «público en general» queda como común.
            if (tabla.Nombre is "ter_clasificacion" or "ter_tipo_unidad" && fila["clave"] is string clave && fila["id"] is Guid propio)
            {
                fila["clave"] = await ClavesDelCentral.SinChoqueAsync(sql, tabla.Nombre, contexto.EmpresaId, propio, clave, cancelacion);
            }

            if (tabla.Nombre == "ter_tercero" && fila["es_publico_general"] is long and not 0 && fila["id"] is Guid tercero
                && await ClavesDelCentral.HayOtroPublicoAsync(sql, contexto.EmpresaId, tercero, cancelacion))
            {
                fila["es_publico_general"] = 0L;
            }

            // DEC-305 P8: un tercero cuyo identificador fiscal ya tiene otro de la empresa entra con la marca de revisión; no rechaza el bloque ni se une. El central la recalcula al cargar.
            if (tabla.Nombre == "ter_tercero" && fila["identificador_fiscal_clave"] is string fiscal && fila["id"] is Guid propioId
                && (await sql.ListarAsync(
                    "SELECT 1 FROM ter_tercero WHERE empresa_id = @e AND identificador_fiscal_clave = @c AND id <> @id LIMIT 1", l => l.GetInt32(0), cancelacion,
                    ("@e", contexto.EmpresaId), ("@c", fiscal), ("@id", propioId))).Count > 0)
            {
                fila["posible_duplicado"] = 1L;
            }

            try
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})",
                    cancelacion, [.. tabla.Columnas.Select(c => ("@" + c.Nombre, fila[c.Nombre]))]);
            }
            catch (DbException ex) when (ex.SqlState == "23000" || ex is MySqlException { Number: 3819 or 3140 })
            {
                throw new InvalidOperationException("ter.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }

            Anotar(tabla, (Guid)fila["id"]!);
        }
    }

    /// <summary>En el central, las filas de esta línea base que quedaron (insertadas o ya presentes), por tabla.</summary>
    private readonly Dictionary<string, HashSet<Guid>> _cargadas = new(StringComparer.Ordinal);

    private void Anotar(Tabla tabla, Guid id)
    {
        if (!_cargadas.TryGetValue(tabla.Nombre, out var ids))
        {
            _cargadas[tabla.Nombre] = ids = [];
        }

        _ = ids.Add(id);
    }

    /// <summary>
    /// Totales para la conciliación (§8.10): TER es un maestro sin importes ni día de operación, así que solo de todo el historial (la línea base) da las filas de cada tabla de la
    /// empresa de la sucursal. Para un día da una lista vacía.
    /// </summary>
    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var totales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        if (desde != DateOnly.MinValue || hasta != DateOnly.MaxValue || (await sucursales.ListarTodasAsync(cancelacion)).FirstOrDefault(s => s.Id == sucursalId) is not { } sucursal)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas)
        {
            totales["filas." + tabla.Nombre] = _cargadas.Count == 0
                ? await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e", cancelacion, ("@e", sucursal.EmpresaId))
                : await CargadasAsync(tabla, sucursal.EmpresaId, cancelacion);
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    /// <summary>
    /// En el central, tras cargar: TER es de la empresa y el central guarda también lo de las otras sucursales, así que se cuentan, en la base, las filas de esta línea base (por
    /// su identificador; un rol que ya estaba con otro identificador cuenta por él).
    /// </summary>
    private async Task<decimal> CargadasAsync(Tabla tabla, Guid empresaId, CancellationToken ct)
    {
        var total = 0L;
        foreach (var lote in (_cargadas.GetValueOrDefault(tabla.Nombre) ?? []).Chunk(FilasPorBloque))
        {
            total += await sql.ContarAsync(
                $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.id IN ({string.Join(", ", lote.Select((_, i) => "@i" + i.ToString(CultureInfo.InvariantCulture)))})",
                ct, [("@e", empresaId), .. lote.Select((g, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)g))]);
        }

        return total;
    }

    /// <summary>El padre ya está cargado y es de la empresa: si no, lo que cuelga de él no entra.</summary>
    private async Task ComprobarPadreAsync(string padre, Guid id, ContextoDeCarga contexto, CancellationToken ct)
    {
        var filas = await sql.ListarAsync($"SELECT t.empresa_id FROM {padre} t WHERE t.id = @id", l => l.GetGuid(0), ct, ("@id", id));
        if (filas.Count == 0)
        {
            throw Rechazo("trae una fila cuyo origen en " + padre + " no se ha cargado");
        }

        if (filas[0] != contexto.EmpresaId)
        {
            throw Rechazo("apunta a una fila de otra empresa");
        }
    }

    /// <summary>
    /// El identificador con que la fila ya está, por el suyo o por su llave natural; nulo si no está. Mira todas las empresas a propósito: un identificador ajeno no se toca y rechaza el bloque. La llave
    /// natural cuelga de un padre ya comprobado, así que solo puede ser de la empresa.
    /// </summary>
    private async Task<Guid?> YaEstaAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var filas = await sql.ListarAsync($"SELECT t.empresa_id FROM {tabla.Nombre} t WHERE t.id = @id", l => l.GetGuid(0), ct, ("@id", fila["id"]));
        if (filas.Count > 0)
        {
            return filas[0] == contexto.EmpresaId ? (Guid)fila["id"]! : throw Rechazo("un identificador ya es de otra empresa");
        }

        if (tabla.Natural.Count == 0)
        {
            return null;
        }

        var natural = await sql.ListarAsync(
                $"SELECT t.id FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND " + string.Join(" AND ", tabla.Natural.Select(c => $"t.{c} = @{c}")) + " LIMIT 1",
                l => l.GetGuid(0), ct, [("@e", contexto.EmpresaId), .. tabla.Natural.Select(c => ("@" + c, fila[c]))]);
        return natural.Count == 0 ? null : natural[0];
    }

    private static (Tabla Tabla, List<Dictionary<string, object?>> Filas) Interpretar(string contenido)
    {
        try
        {
            var raiz = JsonElement.Parse(contenido);
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? Tablas.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString()) : null;
            return tabla is null
                ? throw new InvalidOperationException("ter.linea_base.formato_no_soportado")
                : (tabla, [.. raiz.GetProperty("filas").EnumerateArray().Select(f => tabla.Columnas.ToDictionary(c => c.Nombre, c => ValorDeLaFila(c, f), StringComparer.Ordinal))]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException { Message: not "ter.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("ter.linea_base.formato_no_soportado", ex);
        }
    }

    /// <summary>Un archivo de una sucursal anterior a ter/0005 no trae <c>posible_duplicado</c> (orden de despliegue: el central se migra primero): es 0 y el central lo calcula al cargar.</summary>
    private static object? ValorDeLaFila(Columna columna, JsonElement fila) =>
        columna.Nombre == "posible_duplicado" && (!fila.TryGetProperty(columna.Nombre, out var v) || v.ValueKind == JsonValueKind.Null) ? 0L : Valor(columna, fila.GetProperty(columna.Nombre));

    private static object? Valor(Columna columna, JsonElement e) => e.ValueKind == JsonValueKind.Null
        ? null
        : columna.Tipo switch
        {
            'g' => e.GetGuid(),
            'd' => e.GetDecimal(),
            'n' => e.GetInt64(),
            'f' => Utiles.Truncar(e.GetDateTimeOffset().ToUniversalTime()),
            _ => e.GetString(),
        };

    private static InvalidOperationException Rechazo(string motivo) => new("ter.linea_base.rechazada: " + motivo + ".");

    /// <summary>Las filas en bloques, paginadas por identificador (BINARY(16): el orden es estable).</summary>
    private async IAsyncEnumerable<IReadOnlyList<object?[]>> LeerAsync(
        Tabla tabla, Guid empresaId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var columnas = string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre));
        object? desde = null;
        while (true)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {columnas} FROM {tabla.Nombre} t WHERE t.empresa_id = @e" + (desde is null ? string.Empty : " AND t.id > @k")
                + " ORDER BY t.id LIMIT " + FilasPorBloque.ToString(CultureInfo.InvariantCulture),
                l => tabla.Columnas.Select((c, i) => l.IsDBNull(i)
                    ? null
                    : c.Tipo switch
                    {
                        'g' => l.GetGuid(i),
                        'd' => l.GetDecimal(i),
                        'n' => Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture),
                        'f' => new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc)),
                        _ => (object)l.GetString(i),
                    }).ToArray(),
                ct, [("@e", empresaId), ("@k", desde)]);
            if (filas.Count > 0)
            {
                yield return filas;
            }

            if (filas.Count < FilasPorBloque)
            {
                yield break;
            }

            desde = filas[^1][0];
        }
    }

    private static string Escribir(Tabla tabla, IReadOnlyList<object?[]> filas)
    {
        using var memoria = new MemoryStream();
        using (var json = new Utf8JsonWriter(memoria))
        {
            json.WriteStartObject();
            json.WriteNumber("formato", Formato);
            json.WriteString("tabla", tabla.Nombre);
            json.WriteStartArray("filas");
            foreach (var fila in filas)
            {
                json.WriteStartObject();
                for (var i = 0; i < tabla.Columnas.Count; i++)
                {
                    json.WritePropertyName(tabla.Columnas[i].Nombre);
                    switch (fila[i])
                    {
                        case null: json.WriteNullValue(); break;
                        case Guid g: json.WriteStringValue(g); break;
                        case decimal d: json.WriteNumberValue(d); break;
                        case long n: json.WriteNumberValue(n); break;
                        case DateTimeOffset f: json.WriteStringValue(f); break;
                        case string t: json.WriteStringValue(t); break;
                        default: throw new InvalidOperationException("Tipo de columna sin conversión.");
                    }
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    private static Tabla Nueva(string nombre, string columnas, string padres, string natural = "") => new(
        nombre,
        [.. columnas.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(c => new Columna(c[..c.IndexOf(':', StringComparison.Ordinal)], c[^1]))],
        [.. padres.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(r => (r[..r.IndexOf(':', StringComparison.Ordinal)], r[(r.IndexOf(':', StringComparison.Ordinal) + 1)..]))],
        natural.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
