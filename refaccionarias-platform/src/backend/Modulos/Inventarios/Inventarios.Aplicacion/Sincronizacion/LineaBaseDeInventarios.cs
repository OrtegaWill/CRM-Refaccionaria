using System.Globalization;
using System.Text;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de INV (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-507). <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación, así que ve la lectura
/// consistente que abre SYN, y entrega las filas de la sucursal en bloques, en el orden en que se pueden cargar; el libro va en el orden de su secuencia.
/// <c>CargarAsync</c> (central) solo inserta lo que falta: repetir un bloque no cambia nada y un movimiento nunca se edita (BR-INV-001). Un bloque con una fila, un
/// identificador o una referencia de otra empresa o sucursal se rechaza completo (lanza, y SYN revierte). El central asigna su propia secuencia de movimiento.
/// </summary>
public sealed class ExportadorDeLineaBaseDeInventarios(ComandosSql sql, IConceptos conceptos, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    public string Modulo => "inv";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in TablasReplicadas.EnOrdenDeCarga)
        {
            await foreach (var filas in LeerAsync(tabla, empresaId, sucursalId, cancelacion))
            {
                yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, tabla.Columnas, false, filas));
            }
        }

        // Las columnas que se apuntan entre sí (traspaso y conteo con su ajuste) se llenan cuando ya están las dos filas.
        foreach (var tabla in TablasReplicadas.EnOrdenDeCarga.Where(t => t.Diferida is not null))
        {
            Columna[] columnas = [tabla.Columna("id"), tabla.Columna("empresa_id"), tabla.Columna("sucursal_id"), tabla.Columna(tabla.Diferida!)];
            await foreach (var filas in LeerAsync(tabla, empresaId, sucursalId, cancelacion))
            {
                var posiciones = columnas.Select(c => tabla.Columnas.ToList().IndexOf(c)).ToArray();
                var enlaces = filas.Where(f => f[posiciones[3]] is not null).Select(f => posiciones.Select(p => f[p]).ToArray()).ToList();
                if (enlaces.Count > 0)
                {
                    yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, columnas, true, enlaces));
                }
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var raiz = JsonElement.Parse(bloque.Contenido);
        var tabla = raiz.GetProperty("formato").GetInt32() == Formato
            ? TablasReplicadas.EnOrdenDeCarga.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString())
            : null;
        if (tabla is null)
        {
            throw new InvalidOperationException("inv.linea_base.formato_no_soportado");
        }

        var enlace = raiz.GetProperty("enlace").GetBoolean();
        IReadOnlyList<Columna> columnas = enlace
            ? [tabla.Columna("id"), tabla.Columna("empresa_id"), tabla.Columna("sucursal_id"), tabla.Columna(tabla.Diferida ?? throw Rechazo("la tabla no tiene enlaces"))]
            : tabla.Columnas;
        var filas = raiz.GetProperty("filas").EnumerateArray()
            .Select(f => columnas.ToDictionary(c => c.Nombre, c => Filas.Valor(c, f.GetProperty(c.Nombre)), StringComparer.Ordinal))
            .ToList();

        // BR-CORE-001 y 002: todo el bloque es de la sucursal autenticada, o no se escribe nada.
        if (filas.Any(f => f["empresa_id"] is not Guid e || e != contexto.EmpresaId || f["sucursal_id"] is not Guid s || s != contexto.SucursalId))
        {
            throw Rechazo("trae una fila de otra empresa o sucursal");
        }

        await ComprobarConceptosAsync(columnas, filas, contexto.EmpresaId, cancelacion);
        var ids = new List<Guid>(filas.Count);
        foreach (var fila in filas)
        {
            var id = (Guid)fila["id"]!;
            ids.Add(id);
            var dueno = await Filas.DuenoAsync(sql, tabla, id, cancelacion);
            if (dueno is { } d && (d.Empresa != contexto.EmpresaId || d.Sucursal != contexto.SucursalId))
            {
                throw Rechazo("un identificador ya es de otra empresa o sucursal");
            }

            if (enlace)
            {
                if (dueno is null)
                {
                    throw Rechazo("enlaza una fila que no se cargó");
                }

                var columna = tabla.Diferida!;
                _ = await sql.EjecutarAsync(
                    $"UPDATE {tabla.Nombre} SET {columna} = @v WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND {columna} IS NULL",
                    cancelacion, ("@v", fila[columna]), ("@id", id), ("@e", contexto.EmpresaId), ("@s", contexto.SucursalId));
            }
            else if (dueno is null)
            {
                if (tabla.Diferida is { } diferida)
                {
                    fila[diferida] = null;
                }

                _ = await Filas.InsertarAsync(sql, tabla, fila, cancelacion);
            }
        }

        if (await Filas.ApuntaAFueraAsync(sql, tabla, ids, contexto.EmpresaId, contexto.SucursalId, cancelacion))
        {
            throw Rechazo("apunta a una fila de otra empresa o sucursal");
        }
    }

    /// <summary>
    /// Totales para la conciliación. Del día o rango (cortado con la zona de la sucursal): movimientos, cantidades, valor y la existencia al cierre, todo desde el libro,
    /// más movimientos y cantidad por tipo (IT-836). <c>saldoExistencia</c> sale de <c>inv_saldo</c> menos lo que el libro registró después del periodo.
    /// De todo el historial (la línea base), además las filas de cada tabla y las sumas de los saldos.
    /// </summary>
    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var todo = desde == DateOnly.MinValue && hasta == DateOnly.MaxValue;
        DateTimeOffset? inicio = null;
        DateTimeOffset? fin = null;
        if (!todo && await sql.EscalarAsync("SELECT empresa_id FROM inv_almacen WHERE sucursal_id = @s LIMIT 1", cancelacion, ("@s", sucursalId)) is Guid empresa)
        {
            var periodo = await periodos.ResolverAsync(empresa, sucursalId, desde, hasta, cancelacion);
            (inicio, fin) = (periodo.Inicio, periodo.FinExcluido);
        }

        var totales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        var del = await sql.ListarAsync(
            "SELECT COUNT(*), COALESCE(SUM(IF(sentido > 0, cantidad, 0)), 0), COALESCE(SUM(IF(sentido < 0, cantidad, 0)), 0), "
            + "COALESCE(SUM(IF(sentido > 0, ROUND(cantidad * costo_unitario, 4), 0)), 0), COALESCE(SUM(IF(sentido < 0, ROUND(cantidad * costo_unitario, 4), 0)), 0) "
            + "FROM inv_movimiento WHERE sucursal_id = @s AND (@i IS NULL OR creado_en >= @i) AND (@f IS NULL OR creado_en < @f)",
            l => new[] { l.GetInt64(0), l.GetDecimal(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4) },
            cancelacion, ("@s", sucursalId), ("@i", inicio), ("@f", fin));
        (totales["movimientos"], totales["cantidadEntradas"], totales["cantidadSalidas"], totales["valorEntradas"], totales["valorSalidas"]) =
            (del[0][0], del[0][1], del[0][2], del[0][3], del[0][4]);
        totales["existenciaAlCierre"] = await SumarAsync(
            "SELECT COALESCE(SUM(sentido * cantidad), 0) FROM inv_movimiento WHERE sucursal_id = @s AND (@f IS NULL OR creado_en < @f)", sucursalId, fin, cancelacion);

        // El saldo llevado atrás hasta el cierre del periodo (sin periodo no se le quita nada). Sano, coincide con existenciaAlCierre; un inv_saldo dañado o vacío (una
        // restauración a medias), no. En una sola sentencia: las dos sumas son de la misma foto aunque haya ventas a la vez.
        totales["saldoExistencia"] = await SumarAsync(
            "SELECT (SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo WHERE sucursal_id = @s) "
            + "- (SELECT COALESCE(SUM(sentido * cantidad), 0) FROM inv_movimiento WHERE sucursal_id = @s AND creado_en >= @f)", sucursalId, fin, cancelacion);

        // Por tipo solo en el periodo: los totales de la línea base no cambian.
        if (!todo)
        {
            foreach (var (tipo, veces, cantidad) in await sql.ListarAsync(
                "SELECT tipo, COUNT(*), SUM(cantidad) FROM inv_movimiento WHERE sucursal_id = @s AND (@i IS NULL OR creado_en >= @i) AND (@f IS NULL OR creado_en < @f) GROUP BY tipo",
                l => (l.GetString(0), l.GetInt64(1), l.GetDecimal(2)), cancelacion, ("@s", sucursalId), ("@i", inicio), ("@f", fin)))
            {
                (totales["movimientos." + tipo], totales["cantidad." + tipo]) = (veces, cantidad);
            }
        }

        if (todo)
        {
            foreach (var tabla in TablasReplicadas.EnOrdenDeCarga)
            {
                totales["filas." + tabla.Nombre] = await sql.ContarAsync(tabla.Leer("COUNT(*)") + " WHERE sucursal_id = @s", cancelacion, ("@s", sucursalId));
            }

            totales["saldoReservado"] = await SumarAsync("SELECT COALESCE(SUM(reservado), 0) FROM inv_saldo WHERE sucursal_id = @s", sucursalId, null, cancelacion);
            totales["saldoEnTransito"] = await SumarAsync("SELECT COALESCE(SUM(en_transito), 0) FROM inv_saldo WHERE sucursal_id = @s", sucursalId, null, cancelacion);
            totales["costoPromedio"] = await SumarAsync("SELECT COALESCE(SUM(costo_promedio), 0) FROM inv_costo WHERE sucursal_id = @s", sucursalId, null, cancelacion);
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    private async Task<decimal> SumarAsync(string consulta, Guid sucursalId, DateTimeOffset? fin, CancellationToken ct) =>
        Convert.ToDecimal(await sql.EscalarAsync(consulta, ct, ("@s", sucursalId), ("@f", fin)), CultureInfo.InvariantCulture);

    private async Task ComprobarConceptosAsync(IReadOnlyList<Columna> columnas, List<Dictionary<string, object?>> filas, Guid empresaId, CancellationToken ct)
    {
        if (!columnas.Any(c => c.Nombre == "concepto_id"))
        {
            return;
        }

        var pedidos = filas.Select(f => f["concepto_id"]).OfType<Guid>().Distinct().ToList();
        var conocidos = await conceptos.ObtenerVariosAsync(empresaId, pedidos, ct);
        if (pedidos.Any(p => !conocidos.ContainsKey(p)))
        {
            throw Rechazo("trae un producto que no es de la empresa");
        }
    }

    private static InvalidOperationException Rechazo(string motivo) => new("inv.linea_base.rechazada: " + motivo + ".");

    /// <summary>
    /// Las filas de la sucursal en bloques. Se pagina por llave (la secuencia del libro, o el identificador); las ubicaciones, que son pocas y se apuntan entre sí, salen en
    /// una sola lectura ordenadas por nivel para que el padre llegue antes que el hijo.
    /// </summary>
    private async IAsyncEnumerable<List<object?[]>> LeerAsync(Tabla tabla, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var columnas = string.Join(", ", tabla.Columnas.Select(c => c.Tipo == 'j' ? $"CAST({c.Nombre} AS CHAR) AS {c.Nombre}" : c.Nombre));
        var enUnaVez = tabla == TablasReplicadas.Ubicacion;
        var llave = tabla == TablasReplicadas.Movimiento ? "secuencia" : "id";
        object? desde = null;
        while (true)
        {
            var consulta = tabla.Leer($"{columnas}, {llave}") + " WHERE empresa_id = @e AND sucursal_id = @s"
                + (desde is null ? string.Empty : $" AND {llave} > @k")
                + (enUnaVez
                    ? " ORDER BY FIELD(nivel, 'zona', 'pasillo', 'anaquel', 'nivel', 'posicion'), id"
                    : $" ORDER BY {llave} LIMIT {FilasPorBloque.ToString(CultureInfo.InvariantCulture)}");
            var leidas = await sql.ListarAsync(
                consulta,
                l =>
                {
                    var fila = tabla.Columnas.Select((c, i) => l.IsDBNull(i)
                        ? null
                        : c.Tipo switch
                        {
                            'g' => l.GetGuid(i),
                            'd' => l.GetDecimal(i),
                            'n' => Convert.ToInt64(l.GetValue(i), CultureInfo.InvariantCulture),
                            'f' => (object)new DateTimeOffset(DateTime.SpecifyKind(l.GetDateTime(i), DateTimeKind.Utc)),
                            _ => l.GetString(i),
                        }).ToArray();
                    return (Fila: fila, Llave: l.GetValue(tabla.Columnas.Count));
                },
                ct, [("@e", empresaId), ("@s", sucursalId), ("@k", desde)]);
            foreach (var bloque in leidas.Select(x => x.Fila).Chunk(FilasPorBloque))
            {
                yield return [.. bloque];
            }

            if (enUnaVez || leidas.Count < FilasPorBloque)
            {
                yield break;
            }

            // El identificador se lee como Guid y vuelve como parámetro en el mismo formato binario de la conexión.
            desde = leidas[^1].Llave;
        }
    }

    private static string Escribir(Tabla tabla, IReadOnlyList<Columna> columnas, bool enlace, IReadOnlyList<object?[]> filas)
    {
        using var memoria = new MemoryStream();
        using (var json = new Utf8JsonWriter(memoria))
        {
            json.WriteStartObject();
            json.WriteNumber("formato", Formato);
            json.WriteString("tabla", tabla.Nombre);
            json.WriteBoolean("enlace", enlace);
            json.WriteStartArray("filas");
            foreach (var fila in filas)
            {
                json.WriteStartObject();
                for (var i = 0; i < columnas.Count; i++)
                {
                    json.WritePropertyName(columnas[i].Nombre);
                    switch (fila[i])
                    {
                        case null: json.WriteNullValue(); break;
                        case Guid g: json.WriteStringValue(g); break;
                        case decimal d: json.WriteNumberValue(d); break;
                        case long n: json.WriteNumberValue(n); break;
                        case DateTimeOffset f: json.WriteStringValue(f); break;
                        case string t when columnas[i].Tipo == 'j': json.WriteRawValue(t); break;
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
