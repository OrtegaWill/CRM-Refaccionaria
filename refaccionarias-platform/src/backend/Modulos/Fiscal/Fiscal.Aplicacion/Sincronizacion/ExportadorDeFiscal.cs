using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Columna = Plataforma.Fiscal.Aplicacion.Sincronizacion.TablasDeFiscalReplicadas.Columna;

namespace Plataforma.Fiscal.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de FIS (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-666), con el patrón de <c>ExportadorDeLineaBaseDeCaja</c>. <c>ExportarAsync</c> (sucursal) lee por la conexión de la
/// operación (la lectura consistente que abre SYN) y entrega las filas de la sucursal en bloques y en orden de carga: comprobantes (por creación, así el original va antes que su sustituto
/// o su reintento), conceptos, impuestos, documentos, relaciones y XML ya timbrado y acuses. <c>CargarAsync</c> (central) solo inserta lo que falta: repetir un bloque no cambia nada.
/// <para>Las columnas son las de <see cref="TablasDeFiscalReplicadas"/> (lista blanca, la misma de los eventos de IT-664) más <c>empresa_id</c>. <b>No viajan</b> (DEC-276, D2): certificados,
/// llaves, contraseñas, credenciales del proveedor, emisor, catálogos, <c>fis_cola</c>, <c>fis_bitacora</c> ni el XML sellado o de solicitud. Un comprobante en cola o por reintentar
/// sube con su estado y el central no lo encola ni lo timbra (D1).</para>
/// <para>Cada bloque de comprobantes lleva las filas de identidad de las versiones de catálogo que cita (DEC-265, como el aplicador): el central inserta la que no tiene, reutiliza la del
/// mismo sha256 (la cargó otra sucursal) y rechaza el mismo sha256 con otro contenido. El certificado que el central no tiene queda nulo y se copia su número.</para>
/// <para>Un bloque con una fila, un identificador o una referencia de otra empresa o sucursal, o que cuelga de un padre que no se ha cargado, se rechaza completo (lanza, y SYN revierte).
/// Los documentos y devoluciones de VEN se comprueban por su llave foránea: FIS no lee tablas de Ventas.</para>
/// </summary>
public sealed class ExportadorDeLineaBaseDeFiscal(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque; el XML, en bloques más chicos. Valores técnicos revisables.</summary>
    private const int FilasPorBloque = 500;

    private const int XmlPorBloque = 100;

    private const string TablaDeVersiones = "fis_catalogo_version";

    private sealed record Tabla(string Nombre, IReadOnlyList<Columna> Columnas, IReadOnlyList<(string Columna, string Tabla)> Padres, string Filtro);

    /// <summary>En orden de carga: las de <see cref="TablasDeFiscalReplicadas.Todas"/> con <c>empresa_id</c>; sus padres son solo los de FIS (certificado y catálogo aparte).</summary>
    private static readonly Tabla[] Tablas =
    [
        .. TablasDeFiscalReplicadas.Todas.Select(t => new Tabla(
            t.Nombre,
            [t.Columnas[0], new Columna("empresa_id", 'g'), .. t.Columnas.Skip(1)],
            [.. t.Referencias.Where(r => r.Tabla.StartsWith("fis_comprobante", StringComparison.Ordinal)).Select(r => (r.Columna, r.Tabla))],
            t.Nombre == "fis_comprobante_xml" ? " AND t.tipo IN ('timbrado', 'acuse')" : string.Empty)),
    ];

    private static readonly IReadOnlyList<Columna> ColumnasDeVersion = TablasDeFiscalReplicadas.VersionDeCatalogoTabla.Columnas;

    public string Modulo => "fis";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            await foreach (var filas in LeerAsync(tabla, empresaId, sucursalId, cancelacion))
            {
                var versiones = tabla.Nombre == "fis_comprobante" ? await VersionesAsync(filas, cancelacion) : null;
                yield return new BloqueDeLineaBase(Modulo, ++numero, Escribir(tabla, filas, versiones));
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var (tabla, filas, versiones) = Interpretar(bloque.Contenido);

        // BR-CORE-001 y 002: todo el bloque es de la sucursal autenticada, o no se escribe nada.
        if (filas.Any(f => Valor(tabla, "empresa_id", f) is not Guid e || e != contexto.EmpresaId || Valor(tabla, "sucursal_id", f) is not Guid s || s != contexto.SucursalId))
        {
            throw Rechazo("trae una fila de otra empresa o sucursal");
        }

        var reasignadas = await VersionesDelBloqueAsync(versiones, cancelacion);
        var comprobados = new HashSet<(string, Guid)>();
        foreach (var fila in filas)
        {
            foreach (var (columna, padre) in tabla.Padres)
            {
                if (Valor(tabla, columna, fila) is Guid id && comprobados.Add((padre, id)))
                {
                    await ComprobarPadreAsync(padre, id, contexto, cancelacion);
                }
            }

            if (await YaEstaAsync(tabla, fila, contexto, cancelacion))
            {
                continue;
            }

            var valores = tabla.Columnas.Select(c => ("@" + c.Nombre, TablasDeFiscalReplicadas.Valor(c, fila))).ToArray();
            if (tabla.Nombre == "fis_comprobante")
            {
                await ReferenciasDelComprobanteAsync(tabla, valores, reasignadas, contexto, cancelacion);
            }

            try
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO {tabla.Nombre} ({string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", tabla.Columnas.Select(c => "@" + c.Nombre))})",
                    cancelacion, valores);
            }
            catch (DbException ex) when (ex.SqlState == "23000" || ex is MySqlException { Number: 3819 or 3140 or 1452 })
            {
                throw new InvalidOperationException("fis.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }
        }
    }

    /// <summary>
    /// Totales para la conciliación (§8.10), por el día local de la sucursal según la creación: comprobantes e importe (total) por estado. De todo el historial (la línea base), además
    /// las filas de cada tabla que viaja y el importe de los conceptos.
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
        totales["comprobantes"] = 0m;
        totales["importeComprobantes"] = 0m;
        foreach (var (estado, numero, importe) in await sql.ListarAsync(
            "SELECT estado, COUNT(*), COALESCE(SUM(total), 0) FROM fis_comprobante WHERE empresa_id = @e AND sucursal_id = @s AND (@i IS NULL OR creado_en >= @i) "
            + "AND (@f IS NULL OR creado_en < @f) GROUP BY estado ORDER BY estado",
            l => (l.GetString(0), Convert.ToDecimal(l.GetValue(1), CultureInfo.InvariantCulture), l.GetDecimal(2)), cancelacion, parametros))
        {
            totales["comprobantes." + estado] = numero;
            totales["importeComprobantes." + estado] = importe;
            totales["comprobantes"] += numero;
            totales["importeComprobantes"] += importe;
        }

        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas)
        {
            totales["filas." + tabla.Nombre] = await sql.ContarAsync(
                $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s" + tabla.Filtro, cancelacion, parametros);
        }

        totales["importeConceptos"] = (await sql.ListarAsync(
            "SELECT COALESCE(SUM(t.importe), 0) FROM fis_comprobante_concepto t WHERE t.empresa_id = @e AND t.sucursal_id = @s", l => l.GetDecimal(0), cancelacion, parametros))[0];
        return new TotalesDeModulo(Modulo, totales);
    }

    /// <summary>
    /// DEC-265 en la carga: la versión que el central ya tiene por su identificador se usa tal cual; la del mismo sha256 con otro identificador se reutiliza (mismo día de publicación y
    /// mismas filas; si no, se rechaza el bloque); la que no tiene se inserta, como <c>reemplazada</c> si el central ya tiene otra vigente. Devuelve las reasignaciones.
    /// </summary>
    private async Task<Dictionary<Guid, Guid>> VersionesDelBloqueAsync(List<JsonElement> versiones, CancellationToken ct)
    {
        var reasignadas = new Dictionary<Guid, Guid>();
        foreach (var version in versiones)
        {
            var id = (Guid)ValorDeVersion("id", version)!;
            if (await sql.ContarAsync($"SELECT COUNT(*) FROM {TablaDeVersiones} WHERE id = @id", ct, ("@id", id)) > 0)
            {
                continue;
            }

            var mismas = await sql.ListarAsync(
                $"SELECT id, publicado_en, filas FROM {TablaDeVersiones} WHERE sha256 = @sha LIMIT 1 FOR UPDATE",
                l => (Id: l.GetGuid(0), Publicado: DateOnly.FromDateTime(l.GetDateTime(1)), Filas: Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)), ct,
                ("@sha", ValorDeVersion("sha256", version)));
            if (mismas.Count > 0)
            {
                reasignadas[id] = mismas[0].Publicado == (DateOnly)ValorDeVersion("publicado_en", version)! && mismas[0].Filas == (long)ValorDeVersion("filas", version)!
                    ? mismas[0].Id
                    : throw Rechazo("trae una versión de catálogo que repite el sha256 de otra con distinto contenido");
                continue;
            }

            var valores = ColumnasDeVersion.Select(c => ("@" + c.Nombre, TablasDeFiscalReplicadas.Valor(c, version))).ToArray();
            if (ValorDeVersion("estado", version) is "vigente" && await sql.ContarAsync($"SELECT COUNT(*) FROM {TablaDeVersiones} WHERE estado = 'vigente'", ct) > 0)
            {
                valores[ColumnasDeVersion.ToList().FindIndex(c => c.Nombre == "estado")] = ("@estado", "reemplazada");
            }

            _ = await sql.EjecutarAsync(
                $"INSERT INTO {TablaDeVersiones} ({string.Join(", ", ColumnasDeVersion.Select(c => c.Nombre))}) VALUES ({string.Join(", ", ColumnasDeVersion.Select(c => "@" + c.Nombre))})",
                ct, valores);
        }

        return reasignadas;
    }

    /// <summary>La versión de catálogo debe estar (o venir reasignada); el certificado que el central no tiene queda nulo (DEC-265 (2)) y uno de otra empresa rechaza el bloque.</summary>
    private async Task ReferenciasDelComprobanteAsync(
        Tabla tabla, (string Nombre, object? Valor)[] valores, Dictionary<Guid, Guid> reasignadas, ContextoDeCarga contexto, CancellationToken ct)
    {
        var v = Indice(tabla, "catalogo_version_id");
        if (valores[v].Valor is Guid version)
        {
            if (reasignadas.TryGetValue(version, out var existente))
            {
                valores[v] = (valores[v].Nombre, existente);
            }
            else if (await sql.ContarAsync($"SELECT COUNT(*) FROM {TablaDeVersiones} WHERE id = @id", ct, ("@id", version)) == 0)
            {
                throw Rechazo("trae un comprobante cuya versión de catálogo no se ha cargado");
            }
        }

        var c = Indice(tabla, "certificado_id");
        if (valores[c].Valor is Guid certificado)
        {
            var empresas = await sql.ListarAsync("SELECT empresa_id FROM fis_certificado WHERE id = @id", l => l.GetGuid(0), ct, ("@id", certificado));
            if (empresas.Count == 0)
            {
                valores[c] = (valores[c].Nombre, null);
            }
            else if (empresas[0] != contexto.EmpresaId)
            {
                throw Rechazo("apunta a un certificado de otra empresa");
            }
        }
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

    /// <summary>Si la fila ya está por su identificador. Mira todas las empresas a propósito: un identificador ajeno no se toca y rechaza el bloque.</summary>
    private async Task<bool> YaEstaAsync(Tabla tabla, JsonElement fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT t.empresa_id, t.sucursal_id FROM {tabla.Nombre} t WHERE t.id = @id", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@id", Valor(tabla, "id", fila)));
        return filas.Count > 0 && (filas[0] == (contexto.EmpresaId, contexto.SucursalId) ? true : throw Rechazo("un identificador ya es de otra empresa o sucursal"));
    }

    /// <summary>Las versiones de catálogo que citan los comprobantes del bloque: solo identidad y vigencia, sin los valores del catálogo.</summary>
    private async Task<IReadOnlyList<JsonObject>> VersionesAsync(IReadOnlyList<JsonObject> comprobantes, CancellationToken ct)
    {
        var ids = comprobantes.Select(f => f["catalogo_version_id"]?.GetValue<string>()).OfType<string>().Distinct(StringComparer.Ordinal).Select(Guid.Parse).ToList();
        var versiones = new List<JsonObject>();
        foreach (var id in ids)
        {
            versiones.AddRange(await sql.ListarAsync(
                $"SELECT {string.Join(", ", ColumnasDeVersion.Select(c => c.Nombre))} FROM {TablaDeVersiones} WHERE id = @id", l => Fila(ColumnasDeVersion, l), ct, ("@id", id)));
        }

        return versiones;
    }

    private static int Indice(Tabla tabla, string columna) => tabla.Columnas.ToList().FindIndex(c => c.Nombre == columna);

    private static object? Valor(Tabla tabla, string columna, JsonElement fila) => TablasDeFiscalReplicadas.Valor(tabla.Columnas[Indice(tabla, columna)], fila);

    private static object? ValorDeVersion(string columna, JsonElement fila) => TablasDeFiscalReplicadas.Valor(ColumnasDeVersion.Single(c => c.Nombre == columna), fila);

    private static (Tabla Tabla, List<JsonElement> Filas, List<JsonElement> Versiones) Interpretar(string contenido)
    {
        try
        {
            var raiz = JsonElement.Parse(contenido);
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? Tablas.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString()) : null;
            if (tabla is null)
            {
                throw new InvalidOperationException("fis.linea_base.formato_no_soportado");
            }

            var filas = raiz.GetProperty("filas").EnumerateArray().ToList();
            var versiones = raiz.TryGetProperty("versiones", out var v) ? v.EnumerateArray().ToList() : [];

            // Lista blanca también al cargar (D2): una columna que no es de la tabla, o que falta, invalida el bloque; todo valor debe poder leerse.
            foreach (var fila in filas)
            {
                if (fila.EnumerateObject().Count() != tabla.Columnas.Count || tabla.Columnas.Any(c => !fila.TryGetProperty(c.Nombre, out _)))
                {
                    throw new FormatException();
                }

                _ = tabla.Columnas.Select(c => TablasDeFiscalReplicadas.Valor(c, fila)).ToList();
            }

            foreach (var version in versiones)
            {
                if (version.EnumerateObject().Count() != ColumnasDeVersion.Count || ColumnasDeVersion.Any(c => !version.TryGetProperty(c.Nombre, out _)))
                {
                    throw new FormatException();
                }

                _ = ColumnasDeVersion.Select(c => TablasDeFiscalReplicadas.Valor(c, version)).ToList();
            }

            return (tabla, filas, versiones);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or ArgumentException or InvalidCastException
            or InvalidOperationException { Message: not "fis.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("fis.linea_base.formato_no_soportado", ex);
        }
    }

    private static InvalidOperationException Rechazo(string motivo) => new("fis.linea_base.rechazada: " + motivo + ".");

    /// <summary>Las filas en bloques, paginadas por creación e identificador: el comprobante original va antes que el que lo sustituye o lo reintenta.</summary>
    private async IAsyncEnumerable<IReadOnlyList<JsonObject>> LeerAsync(
        Tabla tabla, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var tamano = tabla.Nombre == "fis_comprobante_xml" ? XmlPorBloque : FilasPorBloque;
        var columnas = string.Join(", ", tabla.Columnas.Select(c => "t." + c.Nombre));
        var creado = Indice(tabla, "creado_en");
        (DateTime Creado, Guid Id)? desde = null;
        while (true)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {columnas} FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s" + tabla.Filtro
                + (desde is null ? string.Empty : " AND (t.creado_en > @c OR (t.creado_en = @c AND t.id > @k))")
                + " ORDER BY t.creado_en, t.id LIMIT " + tamano.ToString(CultureInfo.InvariantCulture),
                l => (Fila: Fila(tabla.Columnas, l), Llave: (l.GetDateTime(creado), l.GetGuid(0))),
                ct, [("@e", empresaId), ("@s", sucursalId), ("@c", desde?.Creado), ("@k", desde?.Id)]);
            if (filas.Count > 0)
            {
                yield return [.. filas.Select(f => f.Fila)];
            }

            if (filas.Count < tamano)
            {
                yield break;
            }

            desde = filas[^1].Llave;
        }
    }

    /// <summary>Una fila con el mismo formato que las filas de los eventos (<see cref="TablasDeFiscalReplicadas.ConFilasAsync"/>).</summary>
    private static JsonObject Fila(IReadOnlyList<Columna> columnas, DbDataReader l)
    {
        var fila = new JsonObject();
        for (var i = 0; i < columnas.Count; i++)
        {
            var c = columnas[i];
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
                    _ => JsonValue.Create(l.GetValue(i) is byte[] b ? System.Text.Encoding.UTF8.GetString(b) : Convert.ToString(l.GetValue(i), CultureInfo.InvariantCulture)),
                };
        }

        return fila;
    }

    private static string Escribir(Tabla tabla, IReadOnlyList<JsonObject> filas, IReadOnlyList<JsonObject>? versiones)
    {
        var raiz = new JsonObject { ["formato"] = Formato, ["tabla"] = tabla.Nombre };
        if (versiones is not null)
        {
            raiz["versiones"] = new JsonArray([.. versiones]);
        }

        raiz["filas"] = new JsonArray([.. filas]);
        return raiz.ToJsonString();
    }
}
