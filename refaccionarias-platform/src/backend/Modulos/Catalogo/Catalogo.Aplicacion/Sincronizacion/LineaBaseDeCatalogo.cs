using System.Globalization;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base de CAT (SPEC-SYN-002 §7.2 y §8.6 pasos 3 a 5; IT-524). <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación, así que ve la lectura
/// consistente que abre SYN, y entrega el catálogo de la empresa en bloques <c>{ formato, seccion: "cat", lista, empresaId, filas }</c> con las 14 listas y la forma
/// canónica de la versión (<see cref="CapturaDeCatalogo"/>): lo referido antes que quien lo refiere, y categorías y conceptos en orden topológico (el padre y el
/// sustituto antes). Al final, solo aquí y nunca en la versión, <c>preciosSucursal</c> de la sucursal que exporta (IT-607); el central exige que cada fila sea de
/// la sucursal autenticada. <c>CargarAsync</c> (central) solo inserta lo que falta: repetir un bloque no cambia nada. Un bloque con una fila de otra empresa, o con un
/// identificador que en el central ya es de otra empresa, se rechaza completo (BR-CORE-001): lanza y SYN revierte toda la línea base.
/// </summary>
public sealed class LineaBaseDeCatalogo(ComandosSql sql, IReloj reloj, ISucursales sucursales) : IExportadorDeLineaBase
{
    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    /// <summary>Filas por sentencia al insertar en el central. Valor técnico.</summary>
    private const int Lote = 100;

    public string Modulo => CapturaDeCatalogo.Seccion;

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in CapturaDeCatalogo.TablasDeLineaBase)
        {
            await foreach (var filas in LeerAsync(tabla, empresaId, sucursalId, cancelacion))
            {
                yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, empresaId, filas));
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var (tabla, filas) = Leer(bloque.Contenido, contexto.EmpresaId, contexto.SucursalId);
        if (filas.Count == 0)
        {
            return;
        }

        // BR-CORE-001: un identificador que en el central ya es de otra empresa no se toca; el bloque entero se rechaza.
        var ids = filas.Select(f => (Guid)f[0]!).ToList();
        var existentes = new HashSet<Guid>();
        foreach (var grupo in ids.Chunk(Lote))
        {
            var nombres = grupo.Select((_, i) => "@i" + i.ToString(CultureInfo.InvariantCulture)).ToArray();
            var duenos = await sql.ListarAsync(
                $"SELECT id, empresa_id FROM {tabla.Tabla} WHERE id IN ({string.Join(", ", nombres)})",
                l => (Id: l.GetGuid(0), Empresa: l.GetGuid(1)), cancelacion, [.. grupo.Select((id, i) => (nombres[i], (object?)id))]);
            if (duenos.Any(d => d.Empresa != contexto.EmpresaId))
            {
                throw Rechazo("un identificador ya es de otra empresa");
            }

            existentes.UnionWith(duenos.Select(d => d.Id));
        }

        var ahora = reloj.Ahora;
        try
        {
            foreach (var lote in filas.Where(f => !existentes.Contains((Guid)f[0]!)).Chunk(Lote))
            {
                await InsertarAsync(tabla, lote, ahora, cancelacion);
            }
        }
        catch (MySqlException ex) when (ex.Number is 1062 or 1451 or 1452 or 3819)
        {
            // Llave repetida, referencia rota o regla de la tabla: es un rechazo de la línea base, no una falla que se reintente.
            throw new InvalidOperationException("cat.linea_base.rechazada: " + tabla.Lista + ": " + ex.Message, ex);
        }
    }

    /// <summary>
    /// Totales de todo el historial (la línea base): filas de cada lista e importes de los precios, todos y los activos, y el de los precios de la sucursal (IT-607).
    /// No lleva costo ni margen (solo salen con el permiso de costos). El catálogo no tiene día: la conciliación de un día o rango no trae totales de CAT.
    /// </summary>
    public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        var totales = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        var todo = desde == DateOnly.MinValue && hasta == DateOnly.MaxValue;
        var empresa = todo ? (await sucursales.ListarTodasAsync(cancelacion)).FirstOrDefault(s => s.Id == sucursalId)?.EmpresaId : null;
        if (empresa is { } e)
        {
            foreach (var tabla in CapturaDeCatalogo.TablasDeLineaBase)
            {
                totales["filas." + tabla.Lista] = await sql.ContarAsync(
                    $"SELECT COUNT(*) FROM {tabla.Tabla} WHERE empresa_id = @e" + (tabla.DeSucursal ? " AND sucursal_id = @s" : string.Empty), cancelacion, ("@e", e), ("@s", sucursalId));
            }

            totales["importePrecios"] = await SumarAsync("SELECT COALESCE(SUM(importe), 0) FROM cat_precio WHERE empresa_id = @e", e, sucursalId, cancelacion);
            totales["importePreciosActivos"] = await SumarAsync("SELECT COALESCE(SUM(importe), 0) FROM cat_precio WHERE empresa_id = @e AND estado = 'activo'", e, sucursalId, cancelacion);
            totales["importePreciosSucursal"] = await SumarAsync(
                "SELECT COALESCE(SUM(importe), 0) FROM cat_precio_sucursal WHERE empresa_id = @e AND sucursal_id = @s", e, sucursalId, cancelacion);
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    private async Task<decimal> SumarAsync(string consulta, Guid empresaId, Guid sucursalId, CancellationToken ct) =>
        Convert.ToDecimal(await sql.EscalarAsync(consulta, ct, ("@e", empresaId), ("@s", sucursalId)), CultureInfo.InvariantCulture);

    private static InvalidOperationException Rechazo(string motivo) => new("cat.linea_base.rechazada: " + motivo + ".");

    /// <summary>
    /// Las filas de la empresa en bloques. Las tablas que se apuntan a sí mismas (categorías y conceptos) se leen completas y salen en orden topológico; las demás se
    /// paginan por identificador. Las de sucursal, solo las de <paramref name="sucursalId"/>.
    /// </summary>
    private async IAsyncEnumerable<object?[][]> LeerAsync(TablaCat tabla, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        if (ReglasDelBloque.AutoReferencias.TryGetValue(tabla.Lista, out var columna))
        {
            var todas = (await CapturaDeCatalogo.LeerAsync(sql, tabla, empresaId, ct)).ToList();
            var orden = ReglasDelBloque.Ordenar(tabla, todas, columna, out var ciclo)
                ?? throw new InvalidOperationException($"cat.linea_base.ciclo: {tabla.Lista} {ciclo}");
            foreach (var bloque in orden.Chunk(FilasPorBloque))
            {
                yield return bloque;
            }

            yield break;
        }

        var columnas = string.Join(", ", tabla.Columnas.Select(c => c.Db));
        object? desde = null;
        while (true)
        {
            var leidas = await sql.ListarAsync(
                $"SELECT {columnas} FROM {tabla.Tabla} WHERE empresa_id = @e" + (tabla.DeSucursal ? " AND sucursal_id = @s" : string.Empty) + (desde is null ? string.Empty : " AND id > @k")
                + $" ORDER BY id LIMIT {FilasPorBloque.ToString(CultureInfo.InvariantCulture)}",
                l => CapturaDeCatalogo.Leer(l, tabla.Columnas), ct, ("@e", empresaId), ("@s", sucursalId), ("@k", desde));
            if (leidas.Count > 0)
            {
                yield return [.. leidas];
            }

            if (leidas.Count < FilasPorBloque)
            {
                yield break;
            }

            desde = leidas[^1][0];
        }
    }

    private static string Escribir(TablaCat tabla, Guid empresaId, IReadOnlyList<object?[]> filas)
    {
        using var memoria = new MemoryStream();
        using (var w = CapturaDeCatalogo.Escritor(memoria))
        {
            w.WriteStartObject();
            w.WriteNumber("formato", CapturaDeCatalogo.Formato);
            w.WriteString("seccion", CapturaDeCatalogo.Seccion);
            w.WriteString("lista", tabla.Lista);
            w.WriteString("empresaId", empresaId.ToString("D", CultureInfo.InvariantCulture));
            w.WriteStartArray("filas");
            foreach (var fila in filas)
            {
                CapturaDeCatalogo.EscribirFila(w, tabla.Columnas, fila);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    /// <summary>
    /// Lee y valida un bloque contra la empresa y la sucursal autenticadas: formato, lista conocida, empresa del bloque y de cada fila, sucursal de cada fila en las
    /// listas de sucursal (BR-CORE-001; IT-607), e identificadores sin repetir.
    /// </summary>
    private static (TablaCat Tabla, List<object?[]> Filas) Leer(string contenido, Guid empresaId, Guid sucursalId)
    {
        TablaCat? tabla;
        List<object?[]> filas;
        Guid empresaDelBloque;
        try
        {
            var raiz = JsonElement.Parse(contenido);
            tabla = raiz.GetProperty("formato").GetInt32() == CapturaDeCatalogo.Formato && raiz.GetProperty("seccion").GetString() == CapturaDeCatalogo.Seccion
                ? CapturaDeCatalogo.TablasDeLineaBase.FirstOrDefault(t => t.Lista == raiz.GetProperty("lista").GetString())
                : null;
            if (tabla is null)
            {
                throw new InvalidOperationException("cat.linea_base.formato_no_soportado");
            }

            empresaDelBloque = Guid.ParseExact(raiz.GetProperty("empresaId").GetString()!, "D");
            filas = [.. raiz.GetProperty("filas").EnumerateArray().Select(f => CapturaDeCatalogo.DesdeJson(tabla.Columnas, f))];
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or JsonException or ArgumentNullException or OverflowException)
        {
            throw new InvalidOperationException("cat.linea_base.formato_no_soportado", ex);
        }

        if (empresaDelBloque != empresaId || filas.Any(f => (Guid)f[1]! != empresaId))
        {
            throw Rechazo("trae una fila de otra empresa");
        }

        if (tabla.DeSucursal && filas.Any(f => (Guid)f[2]! != sucursalId))
        {
            throw Rechazo("trae una fila de otra sucursal");
        }

        if (filas.GroupBy(f => (Guid)f[0]!).Any(g => g.Count() > 1))
        {
            throw Rechazo("repite un identificador");
        }

        return (tabla, filas);
    }

    private async Task InsertarAsync(TablaCat t, object?[][] filas, DateTimeOffset ahora, CancellationToken ct)
    {
        var columnas = string.Join(", ", t.Columnas.Select(c => c.Db));
        var parametros = new List<(string, object?)> { ("@ahora", ahora) };
        var valores = new List<string>(filas.Length);
        for (var n = 0; n < filas.Length; n++)
        {
            var nombres = new string[t.Columnas.Length];
            for (var i = 0; i < t.Columnas.Length; i++)
            {
                nombres[i] = $"@p{n.ToString(CultureInfo.InvariantCulture)}_{i.ToString(CultureInfo.InvariantCulture)}";
                parametros.Add((nombres[i], filas[n][i]));
            }

            valores.Add($"({string.Join(", ", nombres)}, @ahora, 1)");
        }

        _ = await sql.EjecutarAsync($"INSERT INTO {t.Tabla} ({columnas}, creado_en, version) VALUES {string.Join(", ", valores)}", ct, [.. parametros]);
    }
}
