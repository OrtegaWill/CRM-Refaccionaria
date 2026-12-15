using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Columna = Plataforma.Finanzas.Aplicacion.Sincronizacion.TablasDeFinanzasReplicadas.Columna;

namespace Plataforma.Finanzas.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de FIN (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-660), con el patrón de <c>ExportadorDeLineaBaseDeCaja</c> y las mismas tablas y columnas que viajan en los
/// eventos (<see cref="TablasDeFinanzasReplicadas"/>, IT-658): tampoco viajan los candados, la carga, las partidas y la operación de reversa de saldos iniciales,
/// <c>fin_devolucion_de_abono</c> ni <c>fin_verificacion</c>. <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación (la lectura consistente que abre SYN) y entrega en
/// bloques y en orden de carga; en las tablas del libro, las filas que compensan van después de sus originales. <c>CargarAsync</c> (central) solo inserta lo que falta, sin recalcular
/// saldos: repetir un bloque no cambia nada. Un bloque con una fila, un identificador o una referencia de otra empresa o sucursal, o con un padre que no se ha cargado, se rechaza
/// completo (lanza, y SYN revierte).
/// <para><b>Filas de la empresa</b> (D3: línea de crédito, saldo a favor de cliente y sus aplicaciones, sin <c>sucursal_id</c>): viajan con la sucursal que adopta y se comprueban por
/// empresa y por su padre. La línea de crédito la administra el central (§5): si la empresa ya tiene una para el cliente con otro identificador (la de otra sucursal), se conserva
/// la del central, como en <see cref="AplicadorDeFinanzas"/>. Entran en los totales de la línea base, no en los diarios, y se cuentan solo las de esta línea base (las exportadas
/// en la sucursal; las cargadas o ya presentes en el central): el central guarda también las de las otras sucursales de la empresa.</para>
/// <para>Las aplicaciones de saldo a favor de proveedor no llevan <c>sucursal_id</c>: son de la sucursal de su saldo a favor.</para>
/// </summary>
public sealed class ExportadorDeLineaBaseDeFinanzas(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    private enum Alcance
    {
        /// <summary>Lleva <c>sucursal_id</c>.</summary>
        Sucursal,

        /// <summary>De la empresa (D3): viaja con la sucursal que adopta y se cuenta por lo que trae esta línea base.</summary>
        Empresa,

        /// <summary>Sin <c>sucursal_id</c>, de la sucursal de su saldo a favor de proveedor.</summary>
        SaldoFavorProveedor,
    }

    /// <summary>
    /// Una tabla que viaja: sus columnas (las de <see cref="TablasDeFinanzasReplicadas"/> más <c>empresa_id</c>; lista cerrada, sin calculadas), su alcance, a qué filas de FIN
    /// apunta, su llave natural además del identificador y si tiene filas que compensan a otras.
    /// </summary>
    private sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, Alcance Alcance, IReadOnlyList<(string Columna, string Tabla)> Padres, IReadOnlyList<string> Natural)
    {
        public bool Compensa { get; } = Columnas.Any(c => c.Nombre == "compensa_a_id");
    }

    /// <summary>En orden de carga (el de <see cref="TablasDeFinanzasReplicadas.Todas"/>: las llaves foráneas primero).</summary>
    private static readonly Tabla[] Tablas = [.. TablasDeFinanzasReplicadas.Todas.Select(t => new Tabla(
        t.Nombre,
        [t.Columnas[0], new Columna("empresa_id", 'g'), .. t.Columnas.Skip(1)],
        t.DeSucursal ? Alcance.Sucursal : t.Nombre == "fin_saldo_favor_proveedor_aplicacion" ? Alcance.SaldoFavorProveedor : Alcance.Empresa,
        [.. t.Referencias.Select(r => (r.Columna, r.Tabla))],
        t.Nombre == "fin_linea_credito" ? ["tercero_id"] : []))];

    private static readonly string[] Sumables = ["importe", "saldo"];

    private static readonly Dictionary<string, Tabla> PorNombre = Tablas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Las filas de la empresa de esta línea base, por tabla: las exportadas (sucursal) o las cargadas o ya presentes (central).</summary>
    private readonly Dictionary<string, HashSet<Guid>> _deEstaLineaBase = new(StringComparer.Ordinal);

    public string Modulo => "fin";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            // Una reversa apunta a la fila que compensa: los originales van primero.
            string[] pasadas = tabla.Compensa ? [" AND t.compensa_a_id IS NULL", " AND t.compensa_a_id IS NOT NULL"] : [string.Empty];
            foreach (var pasada in pasadas)
            {
                await foreach (var filas in LeerAsync(tabla, pasada, empresaId, sucursalId, cancelacion))
                {
                    if (tabla.Alcance == Alcance.Empresa)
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
        if (filas.Any(f => f["empresa_id"] is not Guid e || e != contexto.EmpresaId
            || (tabla.Alcance == Alcance.Sucursal && (f["sucursal_id"] is not Guid s || s != contexto.SucursalId))))
        {
            throw Rechazo("trae una fila de otra empresa o sucursal");
        }

        var comprobados = new HashSet<(string, Guid)>();
        foreach (var fila in filas)
        {
            foreach (var (columna, padre) in tabla.Padres)
            {
                if (fila[columna] is Guid id && !comprobados.Contains((padre, id)))
                {
                    await ComprobarPadreAsync(PorNombre[padre], id, contexto, cancelacion);
                    _ = comprobados.Add((padre, id));
                }
            }

            if (await YaEstaAsync(tabla, fila, contexto, cancelacion) is { } presente)
            {
                Anotar(tabla, presente);
                continue;
            }

            try
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})",
                    cancelacion, [.. tabla.Columnas.Select(c => ("@" + c.Nombre, fila[c.Nombre]))]);
            }
            catch (DbException ex) when (ex.SqlState == "23000" || ex is MySqlException { Number: 3819 or 3140 })
            {
                throw new InvalidOperationException("fin.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }

            Anotar(tabla, (Guid)fila["id"]!);
        }
    }

    /// <summary>
    /// Totales para la conciliación (§8.10), por el día local de la sucursal (fecha de alta): número e importe de los documentos por cobrar y por pagar, de los abonos y de los
    /// pagos a proveedores, estos también por forma de pago (el abono no guarda la forma: la tiene CAJA). De todo el historial (la línea base), además filas, importes y saldos de
    /// cada tabla; las de la empresa, solo las de esta línea base.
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
        foreach (var (nombre, tabla) in new[]
        {
            ("documentosPorCobrar", "fin_documento_cobrar"), ("documentosPorPagar", "fin_documento_pagar"), ("abonos", "fin_abono"),
        })
        {
            var (numero, importe) = (await sql.ListarAsync(
                $"SELECT COUNT(*), COALESCE(SUM(importe), 0) FROM {tabla} WHERE {Rango}",
                l => (Convert.ToDecimal(l.GetValue(0), CultureInfo.InvariantCulture), l.GetDecimal(1)), cancelacion, parametros))[0];
            totales[nombre] = numero;
            totales["importe" + char.ToUpperInvariant(nombre[0]) + nombre[1..]] = importe;
        }

        totales["pagosProveedor"] = 0m;
        totales["importePagosProveedor"] = 0m;
        foreach (var (forma, numero, importe) in await sql.ListarAsync(
            $"SELECT forma_pago_id, COUNT(*), COALESCE(SUM(importe), 0) FROM fin_pago_proveedor WHERE {Rango} GROUP BY forma_pago_id ORDER BY forma_pago_id",
            l => (l.GetGuid(0), Convert.ToDecimal(l.GetValue(1), CultureInfo.InvariantCulture), l.GetDecimal(2)), cancelacion, parametros))
        {
            var clave = forma.ToString("D", CultureInfo.InvariantCulture);
            totales["pagosProveedor." + clave] = numero;
            totales["importePagosProveedor." + clave] = importe;
            totales["pagosProveedor"] += numero;
            totales["importePagosProveedor"] += importe;
        }

        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas)
        {
            // La línea de crédito se cuenta, sin sumar el límite: el central conserva la suya si ya la tenía (§5).
            var sumas = tabla.Nombre == "fin_linea_credito" ? [] : Sumables.Where(c => tabla.Columnas.Any(x => x.Nombre == c)).ToArray();
            var select = string.Join(", ", ["COUNT(*)", .. sumas.Select(c => $"COALESCE(SUM(t.{c}), 0)")]);
            var acumulado = new decimal[sumas.Length + 1];
            if (tabla.Alcance == Alcance.Empresa)
            {
                foreach (var lote in (_deEstaLineaBase.GetValueOrDefault(tabla.Nombre) ?? []).Chunk(FilasPorBloque))
                {
                    Sumar(acumulado, await SumasAsync(
                        $"SELECT {select} FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.id IN ({string.Join(", ", lote.Select((_, i) => "@i" + i.ToString(CultureInfo.InvariantCulture)))})",
                        sumas.Length, cancelacion, [("@e", sucursal.EmpresaId), .. lote.Select((g, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)g))]));
                }
            }
            else
            {
                Sumar(acumulado, await SumasAsync($"SELECT {select} FROM {tabla.Nombre} t WHERE {Filtro(tabla)}", sumas.Length, cancelacion, parametros));
            }

            totales["filas." + tabla.Nombre] = acumulado[0];
            for (var i = 0; i < sumas.Length; i++)
            {
                totales[sumas[i] + "." + tabla.Nombre] = acumulado[i + 1];
            }
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    private static void Sumar(decimal[] acumulado, decimal[] valores)
    {
        for (var i = 0; i < acumulado.Length; i++)
        {
            acumulado[i] += valores[i];
        }
    }

    private async Task<decimal[]> SumasAsync(string consulta, int sumas, CancellationToken ct, params (string, object?)[] parametros) =>
        (await sql.ListarAsync(
            consulta, l => Enumerable.Range(0, sumas + 1).Select(i => i == 0 ? Convert.ToDecimal(l.GetValue(0), CultureInfo.InvariantCulture) : l.GetDecimal(i)).ToArray(), ct, parametros))[0];

    /// <summary>Las filas de la sucursal (<c>@e</c>, <c>@s</c>), con alias <c>t</c>.</summary>
    private static string Filtro(Tabla tabla) => tabla.Alcance switch
    {
        Alcance.Sucursal => "t.empresa_id = @e AND t.sucursal_id = @s",
        Alcance.SaldoFavorProveedor =>
            "t.empresa_id = @e AND EXISTS (SELECT 1 FROM fin_saldo_favor_proveedor p WHERE p.id = t.saldo_favor_id AND p.empresa_id = t.empresa_id AND p.sucursal_id = @s)",
        _ => "t.empresa_id = @e",
    };

    private void Anotar(Tabla tabla, Guid id)
    {
        if (tabla.Alcance != Alcance.Empresa)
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
            $"SELECT t.empresa_id, {(tabla.Alcance == Alcance.Sucursal ? "t.sucursal_id" : "NULL")} FROM {tabla.Nombre} t WHERE t.id = @id",
            l => (l.GetGuid(0), l.IsDBNull(1) ? (Guid?)null : l.GetGuid(1)), ct, ("@id", id));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>
    /// El padre ya está cargado y es de la empresa (y de la sucursal, si la tiene): si no, lo que cuelga de él no entra. El saldo a favor de proveedor es de sucursal: así su
    /// aplicación queda en la sucursal.
    /// </summary>
    private async Task ComprobarPadreAsync(Tabla padre, Guid id, ContextoDeCarga contexto, CancellationToken ct)
    {
        var dueno = await DuenoAsync(padre, id, ct) ?? throw Rechazo("trae una fila cuyo origen en " + padre.Nombre + " no se ha cargado");
        if (dueno.Empresa != contexto.EmpresaId || (dueno.Sucursal is { } s && s != contexto.SucursalId))
        {
            throw Rechazo("apunta a una fila de otra empresa o sucursal");
        }
    }

    /// <summary>
    /// El identificador con que la fila ya está, por el suyo o por su llave natural (la línea de crédito, por cliente); nulo si no está. Mira todas las empresas a propósito: un
    /// identificador ajeno no se toca y rechaza el bloque.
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
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? Tablas.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString()) : null;
            return tabla is null
                ? throw new InvalidOperationException("fin.linea_base.formato_no_soportado")
                : (tabla, [.. raiz.GetProperty("filas").EnumerateArray().Select(f => tabla.Columnas.ToDictionary(
                    c => c.Nombre, c => f.TryGetProperty(c.Nombre, out _) ? TablasDeFinanzasReplicadas.Valor(c, f) : throw new KeyNotFoundException(c.Nombre), StringComparer.Ordinal))]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException { Message: not "fin.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("fin.linea_base.formato_no_soportado", ex);
        }
    }

    private static InvalidOperationException Rechazo(string motivo) => new("fin.linea_base.rechazada: " + motivo + ".");

    /// <summary>Las filas en bloques, paginadas por identificador (BINARY(16): el orden es estable).</summary>
    private async IAsyncEnumerable<IReadOnlyList<object?[]>> LeerAsync(
        Tabla tabla, string pasada, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var columnas = string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre));
        object? desde = null;
        while (true)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {columnas} FROM {tabla.Nombre} t WHERE {Filtro(tabla)}" + pasada + (desde is null ? string.Empty : " AND t.id > @k")
                + " ORDER BY t.id LIMIT " + FilasPorBloque.ToString(CultureInfo.InvariantCulture),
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
                ct, [("@e", empresaId), ("@s", sucursalId), ("@k", desde)]);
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
