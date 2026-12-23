using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Columna = Plataforma.Crm.Aplicacion.Sincronizacion.TablasDeCrmReplicadas.Columna;

namespace Plataforma.Crm.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de CRM (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-783), con el patrón de <c>ExportadorDeLineaBaseDeTaller</c> y las mismas tablas y columnas que viajan en los
/// eventos (<see cref="TablasDeCrmReplicadas"/>, IT-753), más <c>empresa_id</c>. Toda la historia (D1). <c>ExportarAsync</c> (sucursal) lee por la conexión de la operación (la
/// lectura consistente que abre SYN) y entrega en bloques de 500 filas y en orden de carga: etapas, oportunidades, historial, interacciones, tareas, prospectos y segmentos.
/// <c>CargarAsync</c> (central) valida todo el bloque y solo inserta lo que falta: repetir un bloque no cambia nada. Un bloque con una fila de otra empresa o sucursal, un
/// identificador ya de otra empresa o sucursal, una referencia interna que no se ha cargado o un módulo o formato desconocido se rechaza completo (lanza, y SYN revierte). El texto del
/// rechazo no lleva datos del cliente (resumen, asunto, resultado, interés ni criterios; D5).
/// <para><b>Filas de la empresa</b> (etapas y segmentos, sin <c>sucursal_id</c>): viajan con la sucursal que adopta. Un nombre que la empresa ya tiene en el central con otro
/// identificador entra con el mismo sufijo <c>nombre~&lt;últimos 12 dígitos del id&gt;</c> que los eventos (D3). La misma fila (mismo identificador) no se toca y cuenta como de
/// esta línea base. En los totales se cuentan solo las de esta línea base.</para>
/// <para>La línea base solo sube: no se baja CRM a otras sucursales ni se reenvía la de las ya enlazadas (D8). No abre transacción, no publica y no escribe bitácora.</para>
/// </summary>
public sealed class ExportadorDeLineaBaseDeCrm(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    /// <summary>Una tabla que viaja: sus columnas (las de <see cref="TablasDeCrmReplicadas"/> más <c>empresa_id</c>), si es de la empresa y a qué filas de CRM apunta.</summary>
    private sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, bool DeEmpresa, string Llave, int AnchoDelNombre, IReadOnlyList<(string Columna, string Tabla)> Padres);

    /// <summary>En orden de carga (el de <see cref="TablasDeCrmReplicadas.Todas"/>).</summary>
    private static readonly Tabla[] Tablas =
    [
        .. TablasDeCrmReplicadas.Todas.Select(t => new Tabla(
            t.Nombre,
            [t.Columnas[0], new Columna("empresa_id", 'g'), .. t.Columnas.Skip(1)],
            t.DeEmpresa,
            t.Llave,
            t.AnchoDelNombre,
            [.. t.Referencias.Select(r => (r.Columna, r.Tabla))])),
    ];

    private static readonly Dictionary<string, Tabla> PorNombre = Tablas.ToDictionary(t => t.Nombre, StringComparer.Ordinal);

    /// <summary>Las filas de la empresa de esta línea base, por tabla: las exportadas (sucursal) o las cargadas o ya presentes (central).</summary>
    private readonly Dictionary<string, HashSet<Guid>> _deEstaLineaBase = new(StringComparer.Ordinal);

    public string Modulo => "crm";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            var ids = await sql.ListarAsync(
                $"SELECT t.{tabla.Llave} FROM {tabla.Nombre} t WHERE {Filtro(tabla)} ORDER BY t.{tabla.Llave}", l => l.GetGuid(0), cancelacion, ("@e", empresaId), ("@s", sucursalId));
            foreach (var lote in ids.Chunk(FilasPorBloque))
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

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        if (bloque.Modulo != Modulo)
        {
            throw Rechazo("el bloque no es de crm");
        }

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
                if (fila[columna] is Guid id && comprobados.Add((padre, id)))
                {
                    await ComprobarPadreAsync(PorNombre[padre], id, contexto, cancelacion);
                }
            }

            try
            {
                if (await YaEstaAsync(tabla, fila, contexto, cancelacion) is { } presente)
                {
                    Anotar(tabla, presente);
                    continue;
                }

                await InsertarAsync(tabla, fila, contexto, cancelacion);
            }
            catch (DbException ex) when (ex.SqlState is "23000" or "HY000")
            {
                throw new InvalidOperationException("crm.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }

            Anotar(tabla, (Guid)fila[tabla.Llave]!);
        }
    }

    private async Task InsertarAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var valores = tabla.Columnas.Select(c => ("@" + c.Nombre, fila[c.Nombre])).ToList();
        if (tabla.AnchoDelNombre > 0)
        {
            // D3: otra fila de la empresa ya tiene ese nombre (llave única de la empresa): esta entra con el sufijo de su identificador, el mismo de los eventos.
            var i = tabla.Columnas.ToList().FindIndex(c => c.Nombre == "nombre");
            var nombre = (string)fila["nombre"]!;
            if (await sql.ContarAsync(
                $"SELECT COUNT(*) FROM {tabla.Nombre} WHERE empresa_id = @e AND nombre = @n AND {tabla.Llave} <> @id", ct,
                ("@e", contexto.EmpresaId), ("@n", nombre), ("@id", fila[tabla.Llave])) > 0)
            {
                valores[i] = ("@nombre", TablasDeCrmReplicadas.NombreConSufijo(nombre, (Guid)fila[tabla.Llave]!, tabla.AnchoDelNombre));
            }
        }

        _ = await sql.EjecutarAsync(
            $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})",
            ct, [.. valores]);
    }

    /// <summary>
    /// Totales para la conciliación (§8.10), por el día local de la sucursal (fecha de alta): oportunidades y por estado, tareas y por estado e interacciones. De todo el historial (la
    /// línea base), además las filas de cada tabla; las de la empresa, solo las de esta línea base.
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
        foreach (var (clave, tabla) in new[] { ("oportunidades", "crm_oportunidad"), ("tareas", "crm_tarea") })
        {
            totales[clave] = 0m;
            foreach (var (estado, numero) in await sql.ListarAsync(
                $"SELECT estado, COUNT(*) FROM {tabla} WHERE {Rango} GROUP BY estado ORDER BY estado", l => (l.GetString(0), Numero(l, 1)), cancelacion, parametros))
            {
                totales[clave + "." + estado] = numero;
                totales[clave] += numero;
            }
        }

        totales["interacciones"] = await ContarAsync($"SELECT COUNT(*) FROM crm_interaccion WHERE {Rango}", cancelacion, parametros);
        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas)
        {
            decimal filas = 0;
            if (tabla.DeEmpresa)
            {
                foreach (var lote in (_deEstaLineaBase.GetValueOrDefault(tabla.Nombre) ?? []).Chunk(FilasPorBloque))
                {
                    filas += await ContarAsync(
                        $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.{tabla.Llave} IN ({Lista(lote.Length)})", cancelacion,
                        [("@e", sucursal.EmpresaId), .. lote.Select((g, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)g))]);
                }
            }
            else
            {
                filas = await ContarAsync($"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE {Filtro(tabla)}", cancelacion, parametros);
            }

            totales["filas." + tabla.Nombre] = filas;
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    private static decimal Numero(DbDataReader l, int i) => Convert.ToDecimal(l.GetValue(i), CultureInfo.InvariantCulture);

    private static string Lista(int n) => string.Join(", ", Enumerable.Range(0, n).Select(i => "@i" + i.ToString(CultureInfo.InvariantCulture)));

    private async Task<decimal> ContarAsync(string consulta, CancellationToken ct, params (string, object?)[] parametros) =>
        (await sql.ListarAsync(consulta, l => Numero(l, 0), ct, parametros))[0];

    /// <summary>Las filas de la sucursal (<c>@e</c>, <c>@s</c>), con alias <c>t</c>; las de la empresa, de toda la empresa.</summary>
    private static string Filtro(Tabla tabla) => tabla.DeEmpresa ? "t.empresa_id = @e" : "t.empresa_id = @e AND t.sucursal_id = @s";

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
            $"SELECT t.empresa_id, {(tabla.DeEmpresa ? "NULL" : "t.sucursal_id")} FROM {tabla.Nombre} t WHERE t.{tabla.Llave} = @id",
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
    /// El identificador con que la fila ya está; nulo si no está. Mira todas las empresas a propósito: un identificador ajeno no se toca y rechaza el bloque (el prospecto, por
    /// su <c>tercero_id</c>).
    /// </summary>
    private async Task<Guid?> YaEstaAsync(Tabla tabla, Dictionary<string, object?> fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var id = (Guid)fila[tabla.Llave]!;
        if (await DuenoAsync(tabla, id, ct) is not { } dueno)
        {
            return null;
        }

        return dueno.Empresa == contexto.EmpresaId && (dueno.Sucursal is null || dueno.Sucursal == contexto.SucursalId)
            ? id
            : throw Rechazo("un identificador ya es de otra empresa o sucursal");
    }

    private static (Tabla Tabla, List<Dictionary<string, object?>> Filas) Interpretar(string contenido)
    {
        try
        {
            var raiz = JsonElement.Parse(contenido);
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? PorNombre.GetValueOrDefault(raiz.GetProperty("tabla").GetString()!) : null;
            return tabla is null
                ? throw new InvalidOperationException("crm.linea_base.formato_no_soportado")
                : (tabla, [.. raiz.GetProperty("filas").EnumerateArray().Select(f => tabla.Columnas.ToDictionary(
                    c => c.Nombre, c => f.TryGetProperty(c.Nombre, out _) ? TablasDeCrmReplicadas.Valor(c, f) : throw new KeyNotFoundException(c.Nombre), StringComparer.Ordinal))]);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException { Message: not "crm.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("crm.linea_base.formato_no_soportado", ex);
        }
    }

    private static InvalidOperationException Rechazo(string motivo) => new("crm.linea_base.rechazada: " + motivo + ".");

    private async Task<IReadOnlyList<object?[]>> LeerAsync(Tabla tabla, Guid[] ids, Guid empresaId, Guid sucursalId, CancellationToken ct) =>
        await sql.ListarAsync(
            $"SELECT {string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre))} FROM {tabla.Nombre} t WHERE {Filtro(tabla)} AND t.{tabla.Llave} IN ({Lista(ids.Length)}) ORDER BY t.{tabla.Llave}",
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
