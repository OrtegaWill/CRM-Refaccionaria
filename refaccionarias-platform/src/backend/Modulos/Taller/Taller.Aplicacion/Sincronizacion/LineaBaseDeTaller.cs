using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Columna = Plataforma.Taller.Aplicacion.Sincronizacion.TablasDeTallerReplicadas.Columna;

namespace Plataforma.Taller.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de TAL (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-663), con el patrón de <c>ExportadorDeLineaBaseDeFinanzas</c> y las mismas tablas y columnas que viajan en
/// los eventos (<see cref="TablasDeTallerReplicadas"/>, IT-661): no viajan borradores ni citas, y los archivos adjuntos solo por su identificador. Toda la historia (D1).
/// <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación (la lectura consistente que abre SYN) y entrega en bloques y en orden de carga: listas y campos, técnicos,
/// bahías, órdenes y sus hijas. En las tablas que se citan a sí mismas (orden de garantía, línea sustituta, devolución de refacción, corrección de autorización) la fila citada va en
/// un bloque anterior. El ciclo línea de la orden y copia del presupuesto se carga sin desactivar llaves foráneas: la línea entra sin <c>presupuesto_linea_id</c> y un bloque de
/// enlace, después de las copias, lo completa. <c>CargarAsync</c> (central) solo inserta lo que falta: repetir un bloque no cambia nada. Un bloque con una fila, un identificador o una
/// referencia de otra empresa o sucursal, o con un padre que no se ha cargado, se rechaza completo (lanza, y SYN revierte).
/// <para><b>Filas de la empresa</b> (listas de verificación, sus puntos y campos obligatorios, sin <c>sucursal_id</c>): viajan con la sucursal que adopta. D2 como IT-661: una lista
/// vigente para el mismo momento y tipo de unidad que otra de la empresa entra como no vigente; un campo que la empresa ya tiene para el tipo de unidad no se inserta y cuenta el que
/// está. En los totales se cuentan solo las de esta línea base.</para>
/// </summary>
public sealed class ExportadorDeLineaBaseDeTaller(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    private const string Ciclo = "presupuesto_linea_id";

    /// <summary>
    /// Una tabla que viaja: sus columnas (las de <see cref="TablasDeTallerReplicadas"/> más <c>empresa_id</c>), si es de la empresa, a qué filas de TAL apunta, la columna con que
    /// se cita a sí misma, la que cierra el ciclo (se escribe después) y su llave natural además del identificador. <c>Enlace</c>: el bloque que completa la columna del ciclo.
    /// </summary>
    private sealed record Tabla(
        string Nombre, IReadOnlyList<Columna> Columnas, bool DeEmpresa, IReadOnlyList<(string Columna, string Tabla)> Padres, string? Propia, string? Diferida,
        IReadOnlyList<string> Natural, bool Enlace = false)
    {
        public string Clave => Enlace ? Nombre + "#" + Diferida : Nombre;
    }

    /// <summary>En orden de carga (el de <see cref="TablasDeTallerReplicadas.Todas"/>), con el enlace del ciclo después de las copias del presupuesto.</summary>
    private static readonly Tabla[] Tablas = [.. Construir()];

    private static readonly Dictionary<string, Tabla> PorClave = Tablas.ToDictionary(t => t.Clave, StringComparer.Ordinal);

    /// <summary>Las filas de la empresa de esta línea base, por tabla: las exportadas (sucursal) o las cargadas o ya presentes (central).</summary>
    private readonly Dictionary<string, HashSet<Guid>> _deEstaLineaBase = new(StringComparer.Ordinal);

    public string Modulo => "tal";

    private static IEnumerable<Tabla> Construir()
    {
        foreach (var t in TablasDeTallerReplicadas.Todas)
        {
            var tabla = new Tabla(
                t.Nombre,
                [t.Columnas[0], new Columna("empresa_id", 'g'), .. t.Columnas.Skip(1)],
                t.DeEmpresa,
                [.. t.Referencias.Where(r => r.Columna != t.Diferida).Select(r => (r.Columna, r.Tabla))],
                t.Referencias.Where(r => r.Tabla == t.Nombre && r.Columna != "id").Select(r => r.Columna).SingleOrDefault(),
                t.Diferida,
                t.Nombre == "tal_recepcion_campo" ? ["tipo_unidad_id", "campo"] : []);
            yield return tabla;
            if (t.Nombre == "tal_presupuesto_linea")
            {
                var linea = TablasDeTallerReplicadas.PorNombre["tal_orden_linea"];
                yield return new Tabla(
                    linea.Nombre, [new Columna("id", 'g'), new Columna("empresa_id", 'g'), new Columna("sucursal_id", 'g'), linea.Col(Ciclo)], false,
                    [("id", "tal_orden_linea"), (Ciclo, "tal_presupuesto_linea")], null, Ciclo, [], Enlace: true);
            }
        }
    }

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            foreach (var grupo in await GruposAsync(tabla, empresaId, sucursalId, cancelacion))
            {
                foreach (var lote in grupo.Chunk(FilasPorBloque))
                {
                    var filas = await LeerAsync(tabla, lote, empresaId, sucursalId, cancelacion);
                    if (tabla.DeEmpresa)
                    {
                        foreach (var fila in filas)
                        {
                            Anotar(tabla, (Guid)fila[0]!);
                        }
                    }

                    yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, filas));
                }
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var (tabla, filas) = Interpretar(bloque.Contenido);

        // BR-CORE-001 y 002: todo el bloque es de la empresa autenticada y, si la fila es de sucursal, de la sucursal autenticada; o no se escribe nada.
        if (filas.Any(f => f["empresa_id"] is not Guid e || e != contexto.EmpresaId || (!tabla.DeEmpresa && (f["sucursal_id"] is not Guid s || s != contexto.SucursalId))))
        {
            throw Rechazo("trae una fila de otra empresa o sucursal");
        }

        var comprobados = new HashSet<(string, Guid)>();
        foreach (var fila in filas)
        {
            foreach (var (columna, padre) in tabla.Padres)
            {
                if (fila[columna] is Guid id && !(padre == tabla.Nombre && !tabla.Enlace && id == (Guid)fila["id"]!) && comprobados.Add((padre, id)))
                {
                    await ComprobarPadreAsync(PorClave[padre], id, contexto, cancelacion);
                }
            }

            try
            {
                if (tabla.Enlace)
                {
                    // Solo completa lo que falta: una línea que ya lo tiene no cambia.
                    _ = await sql.EjecutarAsync(
                        $"UPDATE tal_orden_linea SET {Ciclo} = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND {Ciclo} IS NULL", cancelacion,
                        ("@v", fila[Ciclo]), ("@id", fila["id"]), ("@e", contexto.EmpresaId), ("@s", contexto.SucursalId));
                    continue;
                }

                if (await YaEstaAsync(tabla, fila, contexto, cancelacion) is { } presente)
                {
                    Anotar(tabla, presente);
                    continue;
                }

                await InsertarAsync(tabla, fila, contexto, cancelacion);
            }
            catch (DbException ex) when (ex.SqlState is "23000" or "HY000")
            {
                throw new InvalidOperationException("tal.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }

            Anotar(tabla, (Guid)fila["id"]!);
        }
    }

    private async Task InsertarAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var valores = tabla.Columnas.Select(c => ("@" + c.Nombre, c.Nombre == tabla.Diferida ? null : fila[c.Nombre])).ToList();
        if (tabla.Nombre == "tal_lista_verificacion" && fila["activa"] is true && await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_lista_verificacion WHERE empresa_id = @e AND momento = @m AND activa = 1 AND id <> @id AND tipo_unidad_id <=> @t", ct,
            ("@e", contexto.EmpresaId), ("@m", fila["momento"]), ("@t", fila["tipo_unidad_id"]), ("@id", fila["id"])) > 0)
        {
            // D2: la empresa ya tiene vigente una lista para el mismo momento y tipo de unidad (de otra sucursal): esta entra como no vigente.
            valores[tabla.Columnas.ToList().FindIndex(c => c.Nombre == "activa")] = ("@activa", false);
        }

        _ = await sql.EjecutarAsync(
            $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})",
            ct, [.. valores]);
    }

    /// <summary>
    /// Totales para la conciliación (§8.10), por el día local de la sucursal (fecha de alta): órdenes y por estado, entregas de unidad, cierres y refacciones entregadas y devueltas
    /// (número y cantidad). De todo el historial (la línea base), además las filas de cada tabla; las de la empresa, solo las de esta línea base.
    /// </summary>
    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var todo = desde == DateOnly.MinValue && hasta == DateOnly.MaxValue;
        var totales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        if ((await sucursales.ListarTodasAsync(cancelacion)).FirstOrDefault(s => s.Id == sucursalId) is not { } sucursal)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        DateTimeOffset? inicio = null;
        DateTimeOffset? fin = null;
        if (!todo)
        {
            var periodo = await periodos.ResolverAsync(sucursal.EmpresaId, sucursalId, desde, hasta, cancelacion);
            (inicio, fin) = (periodo.Inicio, periodo.FinExcluido);
        }

        (string, object?)[] parametros = [("@e", sucursal.EmpresaId), ("@s", sucursalId), ("@i", inicio), ("@f", fin)];
        const string Rango = "empresa_id = @e AND sucursal_id = @s AND (@i IS NULL OR creado_en >= @i) AND (@f IS NULL OR creado_en < @f)";
        totales["ordenes"] = 0m;
        foreach (var (estado, numero) in await sql.ListarAsync(
            $"SELECT estado, COUNT(*) FROM tal_orden WHERE {Rango} GROUP BY estado ORDER BY estado", l => (l.GetString(0), Numero(l, 1)), cancelacion, parametros))
        {
            totales["ordenes." + estado] = numero;
            totales["ordenes"] += numero;
        }

        totales["entregas"] = await ContarAsync($"SELECT COUNT(*) FROM tal_entrega WHERE {Rango}", cancelacion, parametros);
        totales["cierres"] = await ContarAsync($"SELECT COUNT(*) FROM tal_cierre WHERE {Rango}", cancelacion, parametros);
        foreach (var sentido in new[] { "entrega", "devolucion" })
        {
            var (numero, cantidad) = (await sql.ListarAsync(
                $"SELECT COUNT(*), COALESCE(SUM(cantidad), 0) FROM tal_entrega_refaccion WHERE {Rango} AND sentido = @sentido",
                l => (Numero(l, 0), l.GetDecimal(1)), cancelacion, [.. parametros, ("@sentido", sentido)]))[0];
            totales["refacciones." + sentido] = numero;
            totales["cantidadRefacciones." + sentido] = cantidad;
        }

        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas.Where(t => !t.Enlace))
        {
            decimal filas = 0;
            if (tabla.DeEmpresa)
            {
                foreach (var lote in (_deEstaLineaBase.GetValueOrDefault(tabla.Nombre) ?? []).Chunk(FilasPorBloque))
                {
                    filas += await ContarAsync(
                        $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.id IN ({Lista(lote.Length)})", cancelacion,
                        [("@e", sucursal.EmpresaId), .. lote.Select((g, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)g))]);
                }
            }
            else
            {
                filas = await ContarAsync($"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE {Filtro(tabla)}", cancelacion, parametros);
            }

            totales["filas." + tabla.Nombre] = filas;
        }

        totales["filas.tal_orden_linea." + Ciclo] = await ContarAsync(
            $"SELECT COUNT(*) FROM tal_orden_linea t WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.{Ciclo} IS NOT NULL", cancelacion, parametros);
        return new TotalesDeModulo(Modulo, totales);
    }

    private static decimal Numero(DbDataReader l, int i) => Convert.ToDecimal(l.GetValue(i), CultureInfo.InvariantCulture);

    private static string Lista(int n) => string.Join(", ", Enumerable.Range(0, n).Select(i => "@i" + i.ToString(CultureInfo.InvariantCulture)));

    private async Task<decimal> ContarAsync(string consulta, CancellationToken ct, params (string, object?)[] parametros) =>
        (await sql.ListarAsync(consulta, l => Numero(l, 0), ct, parametros))[0];

    /// <summary>Las filas de la sucursal (<c>@e</c>, <c>@s</c>), con alias <c>t</c>; las de la empresa, de toda la empresa.</summary>
    private static string Filtro(Tabla tabla) =>
        (tabla.DeEmpresa ? "t.empresa_id = @e" : "t.empresa_id = @e AND t.sucursal_id = @s") + (tabla.Enlace ? $" AND t.{Ciclo} IS NOT NULL" : string.Empty);

    private void Anotar(Tabla tabla, Guid id)
    {
        if (!tabla.DeEmpresa)
        {
            return;
        }

        if (!_deEstaLineaBase.TryGetValue(tabla.Nombre, out var ids))
        {
            _deEstaLineaBase[tabla.Nombre] = ids = [];
        }

        _ = ids.Add(id);
    }

    /// <summary>Empresa y, si la tabla la tiene, sucursal de una fila; nulo si no está.</summary>
    private async Task<(Guid Empresa, Guid? Sucursal)?> DuenoAsync(Tabla tabla, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT t.empresa_id, {(tabla.DeEmpresa ? "NULL" : "t.sucursal_id")} FROM {tabla.Nombre} t WHERE t.id = @id",
            l => (l.GetGuid(0), l.IsDBNull(1) ? (Guid?)null : l.GetGuid(1)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>El padre ya está cargado y es de la empresa (y de la sucursal, si la tiene): si no, lo que cuelga de él no entra.</summary>
    private async Task ComprobarPadreAsync(Tabla padre, Guid id, ContextoDeCarga contexto, CancellationToken ct)
    {
        var dueno = await DuenoAsync(padre, id, ct) ?? throw Rechazo("trae una fila cuyo origen en " + padre.Nombre + " no se ha cargado");
        if (dueno.Empresa != contexto.EmpresaId || (dueno.Sucursal is { } s && s != contexto.SucursalId))
        {
            throw Rechazo("apunta a una fila de otra empresa o sucursal");
        }
    }

    /// <summary>
    /// El identificador con que la fila ya está, por el suyo o por su llave natural (el campo obligatorio, por tipo de unidad y campo); nulo si no está. Mira todas las empresas a
    /// propósito: un identificador ajeno no se toca y rechaza el bloque.
    /// </summary>
    private async Task<Guid?> YaEstaAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var id = (Guid)fila["id"]!;
        if (await DuenoAsync(tabla, id, ct) is { } dueno)
        {
            return dueno.Empresa == contexto.EmpresaId && (dueno.Sucursal is null || dueno.Sucursal == contexto.SucursalId)
                ? id
                : throw Rechazo("un identificador ya es de otra empresa o sucursal");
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
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? PorClave.GetValueOrDefault(raiz.GetProperty("tabla").GetString()!) : null;
            return tabla is null
                ? throw new InvalidOperationException("tal.linea_base.formato_no_soportado")
                : (tabla, [.. raiz.GetProperty("filas").EnumerateArray().Select(f => tabla.Columnas.ToDictionary(
                    c => c.Nombre, c => f.TryGetProperty(c.Nombre, out _) ? TablasDeTallerReplicadas.Valor(c, f) : throw new KeyNotFoundException(c.Nombre), StringComparer.Ordinal))]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException { Message: not "tal.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("tal.linea_base.formato_no_soportado", ex);
        }
    }

    private static InvalidOperationException Rechazo(string motivo) => new("tal.linea_base.rechazada: " + motivo + ".");

    /// <summary>
    /// Los identificadores por exportar, en grupos que se cargan en orden: en una tabla que se cita a sí misma, cada grupo cita solo filas de los anteriores (o de fuera de esta línea
    /// base: la carga lo rechaza si no está). Dentro de cada grupo, por identificador.
    /// </summary>
    private async Task<IReadOnlyList<List<Guid>>> GruposAsync(Tabla tabla, Guid empresaId, Guid sucursalId, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT t.id, {(tabla.Propia is null ? "NULL" : "t." + tabla.Propia)} FROM {tabla.Nombre} t WHERE {Filtro(tabla)} ORDER BY t.id",
            l => (Id: l.GetGuid(0), Padre: l.IsDBNull(1) ? (Guid?)null : l.GetGuid(1)), ct, ("@e", empresaId), ("@s", sucursalId));
        if (tabla.Propia is null)
        {
            return filas.Count == 0 ? [] : [[.. filas.Select(f => f.Id)]];
        }

        var padres = filas.ToDictionary(f => f.Id, f => f.Padre);
        var nivel = new Dictionary<Guid, int>();
        int Nivel(Guid id)
        {
            var cadena = new List<Guid>();
            var actual = id;
            int n;
            while (true)
            {
                if (nivel.TryGetValue(actual, out n))
                {
                    break;
                }

                if (padres.GetValueOrDefault(actual) is not { } padre || !padres.ContainsKey(padre) || cadena.Contains(padre))
                {
                    n = 0;
                    nivel[actual] = 0;
                    break;
                }

                cadena.Add(actual);
                actual = padre;
            }

            for (var i = cadena.Count - 1; i >= 0; i--)
            {
                nivel[cadena[i]] = ++n;
            }

            return nivel[id];
        }

        return [.. filas.GroupBy(f => Nivel(f.Id)).OrderBy(g => g.Key).Select(g => g.Select(f => f.Id).ToList())];
    }

    private async Task<IReadOnlyList<object?[]>> LeerAsync(Tabla tabla, Guid[] ids, Guid empresaId, Guid sucursalId, CancellationToken ct) =>
        await sql.ListarAsync(
            $"SELECT {string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre))} FROM {tabla.Nombre} t WHERE {Filtro(tabla)} AND t.id IN ({Lista(ids.Length)}) ORDER BY t.id",
            l => tabla.Columnas.Select((c, i) => l.IsDBNull(i)
                ? null
                : c.Tipo switch
                {
                    'g' => l.GetGuid(i),
                    'd' => l.GetDecimal(i),
                    'n' => Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture),
                    'b' => Convert.ToBoolean(l.GetValue(i), CultureInfo.InvariantCulture),
                    'f' => ComandosSql.Fecha(l, i),
                    'D' => DateOnly.FromDateTime(l.GetDateTime(i)),
                    _ => (object)l.GetString(i),
                }).ToArray(),
            ct, [("@e", empresaId), ("@s", sucursalId), .. ids.Select((g, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)g))]);

    private static string Escribir(Tabla tabla, IReadOnlyList<object?[]> filas)
    {
        using var memoria = new MemoryStream();
        using (var json = new Utf8JsonWriter(memoria))
        {
            json.WriteStartObject();
            json.WriteNumber("formato", Formato);
            json.WriteString("tabla", tabla.Clave);
            json.WriteStartArray("filas");
            foreach (var fila in filas)
            {
                json.WriteStartObject();
                for (var i = 0; i < tabla.Columnas.Count; i++)
                {
                    json.WritePropertyName(tabla.Columnas[i].Nombre);

                    // La columna del ciclo viaja en el bloque de enlace, no en el de la línea.
                    switch (!tabla.Enlace && tabla.Columnas[i].Nombre == tabla.Diferida ? null : fila[i])
                    {
                        case null: json.WriteNullValue(); break;
                        case Guid g: json.WriteStringValue(g); break;
                        case decimal d: json.WriteNumberValue(d); break;
                        case long n: json.WriteNumberValue(n); break;
                        case bool b: json.WriteBooleanValue(b); break;
                        case DateTimeOffset f: json.WriteStringValue(f); break;
                        case DateOnly d: json.WriteStringValue(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); break;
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
}
