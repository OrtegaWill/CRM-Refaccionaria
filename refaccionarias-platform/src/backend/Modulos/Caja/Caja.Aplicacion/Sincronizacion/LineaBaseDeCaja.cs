using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de CAJA (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-655), con el patrón de <c>ExportadorDeLineaBaseDeVentas</c>. <c>ExportarAsync</c> (sucursal) lee por
/// la conexión de la operación, así que ve la lectura consistente que abre SYN, y entrega las filas de la sucursal en bloques y en orden de carga: cajas, turnos, movimientos,
/// cortes, renglones del corte, pagos (los que compensan después de los originales), abonos y anticipos cobrados. <c>CargarAsync</c> (central) solo inserta lo que falta:
/// repetir un bloque no cambia nada. Un bloque con una fila, un identificador o una referencia de otra empresa o sucursal, o a un padre que no se ha cargado, se rechaza
/// completo (lanza, y SYN revierte). No viajan las ventas en espera ni los intentos de corte (fuera de IT-655).
/// </summary>
public sealed class ExportadorDeLineaBaseDeCaja(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    /// <summary>Columnas: <c>g</c> identificador, <c>t</c> texto (también JSON), <c>d</c> decimal, <c>n</c> entero, <c>f</c> fecha y hora universal.</summary>
    private sealed record Columna(string Nombre, char Tipo);

    /// <summary>
    /// Una tabla que viaja: sus columnas (lista cerrada: ningún nombre de columna sale de lo recibido; sin las calculadas), a qué filas de CAJA apunta y, si la tiene, su llave
    /// natural además del identificador. Todas las tablas de CAJA llevan <c>empresa_id</c> y <c>sucursal_id</c>.
    /// </summary>
    private sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, IReadOnlyList<(string Columna, string Tabla)> Padres, IReadOnlyList<string> Natural);

    private const string Alta = " creado_en:f creado_por:g dispositivo_id:g";
    private const string Cambio = " actualizado_en:f actualizado_por:g version:n";
    private const string DeSucursal = "id:g empresa_id:g sucursal_id:g ";

    /// <summary>En orden de carga.</summary>
    private static readonly Tabla[] Tablas =
    [
        Nueva("pos_caja", DeSucursal + "clave:t nombre:t pc_id:g activa:n" + Alta + Cambio, ""),
        Nueva("pos_turno", DeSucursal + "caja_id:g usuario_id:g estado:t abierto_en:f cerrado_en:f fondo_inicial:d reaperturas:n" + Alta + Cambio, "caja_id:pos_caja"),
        Nueva("pos_movimiento_caja", DeSucursal + "turno_id:g tipo:t importe:d motivo_id:g observaciones:t" + Alta, "turno_id:pos_turno"),
        Nueva(
            "pos_corte",
            DeSucursal + "turno_id:g tipo:t estado:t diferencia_total:d tolerancia:d autorizacion_id:g declaraciones:n observaciones:t motivo:t anulado_por:g anulado_en:f anulado_motivo:t" + Alta + Cambio,
            "turno_id:pos_turno"),

        // El central da id propio a los renglones que aplica de un evento (IT-653): el mismo renglón se reconoce también por corte y forma.
        Nueva("pos_corte_forma", DeSucursal + "corte_id:g forma_pago_id:t declarado:d esperado:d diferencia:d", "corte_id:pos_corte", "corte_id forma_pago_id"),
        Nueva(
            "pos_pago",
            DeSucursal + "turno_id:g forma_pago_id:t importe:d cambio:d referencia:t estado:t pagado_tipo:t pagado_id:g compensa_a_id:g" + Alta,
            "turno_id:pos_turno compensa_a_id:pos_pago"),
        Nueva(
            "pos_abono_cobrado",
            DeSucursal + "turno_id:g folio:t tercero_id:g tercero_nombre:t moneda:t importe:d cambio:d saldo_restante:d aplicaciones:t" + Alta,
            "turno_id:pos_turno"),
        Nueva(
            "pos_anticipo_cobrado",
            DeSucursal + "turno_id:g folio:t cliente_id:g cliente_nombre:t moneda:t importe:d cambio:d origen_tipo:t origen_id:g" + Alta,
            "turno_id:pos_turno"),
    ];

    public string Modulo => "pos";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            // Un reembolso apunta al pago que compensa: los originales van primero.
            string[] pasadas = tabla.Nombre == "pos_pago" ? [" AND t.compensa_a_id IS NULL", " AND t.compensa_a_id IS NOT NULL"] : [string.Empty];
            foreach (var pasada in pasadas)
            {
                await foreach (var filas in LeerAsync(tabla, pasada, empresaId, sucursalId, cancelacion))
                {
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

        // BR-CORE-001 y 002: todo el bloque es de la sucursal autenticada, o no se escribe nada.
        if (filas.Any(f => f["empresa_id"] is not Guid e || e != contexto.EmpresaId || f["sucursal_id"] is not Guid s || s != contexto.SucursalId))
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
                    await ComprobarPadreAsync(padre, id, contexto, cancelacion);
                    _ = comprobados.Add((padre, id));
                }
            }

            if (await YaEstaAsync(tabla, fila, contexto, cancelacion))
            {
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
                throw new InvalidOperationException("pos.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }
        }
    }

    /// <summary>
    /// Totales para la conciliación (§8.10), por el día local de la sucursal: número e importe de los pagos por forma (el importe es lo recibido menos el cambio; los
    /// reembolsos restan) y de los movimientos por tipo. De todo el historial (la línea base), además las filas de cada tabla y sus importes.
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
        totales["pagos"] = 0m;
        totales["importePagos"] = 0m;
        foreach (var (forma, numero, importe) in await sql.ListarAsync(
            $"SELECT forma_pago_id, COUNT(*), COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE {Rango} GROUP BY forma_pago_id ORDER BY forma_pago_id",
            l => (l.GetString(0), Convert.ToDecimal(l.GetValue(1), CultureInfo.InvariantCulture), l.GetDecimal(2)), cancelacion, parametros))
        {
            totales["pagos." + forma] = numero;
            totales["importePagos." + forma] = importe;
            totales["pagos"] += numero;
            totales["importePagos"] += importe;
        }

        totales["movimientos"] = 0m;
        foreach (var (tipo, numero, importe) in await sql.ListarAsync(
            $"SELECT tipo, COUNT(*), COALESCE(SUM(importe), 0) FROM pos_movimiento_caja WHERE {Rango} GROUP BY tipo ORDER BY tipo",
            l => (l.GetString(0), Convert.ToDecimal(l.GetValue(1), CultureInfo.InvariantCulture), l.GetDecimal(2)), cancelacion, parametros))
        {
            totales["movimientos." + tipo] = numero;
            totales["importeMovimientos." + tipo] = importe;
            totales["movimientos"] += numero;
        }

        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas)
        {
            totales["filas." + tabla.Nombre] = await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s", cancelacion, parametros);
        }

        foreach (var (nombre, tabla, columna) in new[]
        {
            ("fondoInicial", "pos_turno", "fondo_inicial"), ("declaradoEnCortes", "pos_corte_forma", "declarado"), ("importeAbonosCobrados", "pos_abono_cobrado", "importe"),
            ("importeAnticiposCobrados", "pos_anticipo_cobrado", "importe"),
        })
        {
            totales[nombre] = (await sql.ListarAsync(
                $"SELECT COALESCE(SUM(t.{columna}), 0) FROM {tabla} t WHERE t.empresa_id = @e AND t.sucursal_id = @s", l => l.GetDecimal(0), cancelacion, parametros))[0];
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    /// <summary>El padre ya está cargado y es de la sucursal: si no, lo que cuelga de él no entra.</summary>
    private async Task ComprobarPadreAsync(string padre, Guid id, ContextoDeCarga contexto, CancellationToken ct)
    {
        var filas = await sql.ListarAsync($"SELECT t.empresa_id, t.sucursal_id FROM {padre} t WHERE t.id = @id", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@id", id));
        if (filas.Count == 0)
        {
            throw Rechazo("trae una fila cuyo origen en " + padre + " no se ha cargado");
        }

        if (filas[0] != (contexto.EmpresaId, contexto.SucursalId))
        {
            throw Rechazo("apunta a una fila de otra empresa o sucursal");
        }
    }

    /// <summary>
    /// Si la fila ya está, por su identificador o por su llave natural. Mira todas las empresas a propósito: un identificador ajeno no se toca y rechaza el bloque. La llave
    /// natural cuelga de un padre ya comprobado, así que solo puede ser de la sucursal.
    /// </summary>
    private async Task<bool> YaEstaAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT t.empresa_id, t.sucursal_id FROM {tabla.Nombre} t WHERE t.id = @id", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@id", fila["id"]));
        if (filas.Count > 0)
        {
            return filas[0] == (contexto.EmpresaId, contexto.SucursalId) ? true : throw Rechazo("un identificador ya es de otra empresa o sucursal");
        }

        return tabla.Natural.Count > 0 && await sql.ContarAsync(
            $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s AND " + string.Join(" AND ", tabla.Natural.Select(c => $"t.{c} = @{c}")),
            ct, [("@e", contexto.EmpresaId), ("@s", contexto.SucursalId), .. tabla.Natural.Select(c => ("@" + c, fila[c]))]) > 0;
    }

    private static (Tabla Tabla, List<Dictionary<string, object?>> Filas) Interpretar(string contenido)
    {
        try
        {
            var raiz = JsonElement.Parse(contenido);
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? Tablas.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString()) : null;
            return tabla is null
                ? throw new InvalidOperationException("pos.linea_base.formato_no_soportado")
                : (tabla, [.. raiz.GetProperty("filas").EnumerateArray().Select(f => tabla.Columnas.ToDictionary(c => c.Nombre, c => Valor(c, f.GetProperty(c.Nombre)), StringComparer.Ordinal))]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException { Message: not "pos.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("pos.linea_base.formato_no_soportado", ex);
        }
    }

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

    private static InvalidOperationException Rechazo(string motivo) => new("pos.linea_base.rechazada: " + motivo + ".");

    /// <summary>Las filas en bloques, paginadas por identificador (BINARY(16): el orden es estable).</summary>
    private async IAsyncEnumerable<IReadOnlyList<object?[]>> LeerAsync(
        Tabla tabla, string pasada, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var columnas = string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre));
        object? desde = null;
        while (true)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {columnas} FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s" + pasada + (desde is null ? string.Empty : " AND t.id > @k")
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
