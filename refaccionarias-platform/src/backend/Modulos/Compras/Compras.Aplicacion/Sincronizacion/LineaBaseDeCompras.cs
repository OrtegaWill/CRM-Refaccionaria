using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MySqlConnector;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using static Plataforma.Compras.Aplicacion.Sincronizacion.TablasDeComprasReplicadas;

namespace Plataforma.Compras.Aplicacion.Sincronizacion;

/// <summary>
/// Línea base y conciliación de COM (SPEC-SYN-002 §7.2, §8.6 y §8.10; IT-662, DEC-274), con el patrón de <c>ExportadorDeLineaBaseDeCaja</c>. <c>ExportarAsync</c> (sucursal) lee por la
/// conexión de la operación (la lectura consistente que abre SYN) y entrega, en bloques y en orden de carga, el producto por proveedor de la empresa y las tablas de
/// <see cref="TablasDeComprasReplicadas.Todas"/> de la sucursal; de las recepciones y sus líneas, primero las originales y después las correcciones (solo se corrige una recepción
/// original, así que dos pasadas bastan). <c>CargarAsync</c> (central) solo inserta lo
/// que falta: repetir un bloque no cambia nada. Única excepción: una línea de compra ya copiada por un evento con <c>producto_proveedor_id</c> nulo lo recibe (D2). Un bloque con una
/// fila o una referencia de otra empresa o sucursal, o sin su padre, o que rompe una llave (el folio de un documento del proveedor que ya tiene otra sucursal, D3), se rechaza
/// completo (lanza, y SYN revierte).
/// <para><b>Producto por proveedor</b> (D1): si el central ya tiene otro con la misma llave, queda el del central y el que llega no se escribe; la línea apunta al del central solo si
/// coinciden proveedor y producto (<see cref="TablasDeComprasReplicadas.ResolverProductoProveedorAsync"/>), y si no, nulo.</para>
/// <para><c>com_compra.orden_id</c> no se comprueba como padre: no tiene llave foránea (la orden cita a su compra y se carga después, con <c>compra_id</c> comprobado).</para>
/// </summary>
public sealed class ExportadorDeLineaBaseDeCompras(ComandosSql sql, ISucursales sucursales, IPeriodosDeReporte periodos) : IExportadorDeLineaBase
{
    private const int Formato = 1;

    /// <summary>Filas por bloque. Valor técnico revisable.</summary>
    private const int FilasPorBloque = 500;

    /// <summary>Una tabla de la línea base: sus columnas con <c>empresa_id</c>, si es de sucursal, sus padres (columna → tabla) y su llave natural además del identificador.</summary>
    private sealed record TablaBase(Tabla Tabla, bool DeSucursal, IReadOnlyList<(string Columna, string Tabla)> Padres, IReadOnlyList<string> Natural)
    {
        public string Nombre => Tabla.Nombre;
    }

    /// <summary>En orden de carga.</summary>
    private static readonly TablaBase[] Tablas =
    [
        Base(ProductoProveedor, deSucursal: false),
        .. Todas.Select(t => Base(t, deSucursal: true)),
    ];

    private static TablaBase Base(Tabla t, bool deSucursal)
    {
        var padres = new List<(string, string)>();
        if (t.Padre is { } p)
        {
            padres.Add(p);
        }

        padres.AddRange(t.Referencias.Where(r => !(t.Nombre == "com_compra" && r.Columna == "orden_id")).Select(r => (r.Columna, r.Tabla)));

        // Las líneas que un cambio reemplaza (otro identificador, mismo renglón): el central que ya tiene el renglón por un evento no lo duplica.
        string[] natural = t.Hija == HijaDeDocumento.Reemplazable && t.Padre is { } padre ? [padre.Columna, "orden"] : [];
        return new TablaBase(t with { Columnas = [new Columna("empresa_id", 'g'), .. t.Columnas] }, deSucursal, padres, natural);
    }

    public string Modulo => "com";

    public async IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelacion)
    {
        var numero = 0;
        foreach (var tabla in Tablas)
        {
            // Una corrección apunta a la recepción (y a la línea) que corrige: las originales van primero.
            var propia = tabla.Nombre switch { "com_recepcion" => "corrige_a_id", "com_recepcion_linea" => "recepcion_linea_origen_id", _ => null };
            string[] pasadas = propia is null ? [string.Empty] : [$" AND t.{propia} IS NULL", $" AND t.{propia} IS NOT NULL"];
            foreach (var pasada in pasadas)
            {
                await foreach (var filas in LeerAsync(tabla, pasada, empresaId, sucursalId, cancelacion))
                {
                    var contenido = new JsonObject { ["formato"] = Formato, ["tabla"] = tabla.Nombre, ["filas"] = new JsonArray([.. filas]) };
                    yield return new BloqueDeLineaBase(Modulo, ++numero, contenido.ToJsonString());
                }
            }
        }
    }

    public async Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(bloque);
        ArgumentNullException.ThrowIfNull(contexto);
        var (tabla, filas) = Interpretar(bloque.Contenido);
        var columnas = tabla.Tabla.Columnas;

        // BR-CORE-001 y 002: todo el bloque es de la empresa y, si la tabla es de sucursal, de la sucursal autenticada; o no se escribe nada.
        if (filas.Any(f => Valor(tabla.Tabla.Col("empresa_id"), f) is not Guid e || e != contexto.EmpresaId
            || (tabla.DeSucursal && (Valor(tabla.Tabla.Col("sucursal_id"), f) is not Guid s || s != contexto.SucursalId))))
        {
            throw Rechazo("trae una fila de otra empresa o sucursal");
        }

        var comprobados = new HashSet<(string, Guid)>();
        foreach (var fila in filas)
        {
            foreach (var (columna, padre) in tabla.Padres)
            {
                if (Valor(tabla.Tabla.Col(columna), fila) is Guid id && !comprobados.Contains((padre, id)))
                {
                    await ComprobarPadreAsync(padre, id, contexto, cancelacion);
                    _ = comprobados.Add((padre, id));
                }
            }

            if (await YaEstaAsync(tabla, fila, contexto, cancelacion))
            {
                continue;
            }

            if (!tabla.DeSucursal && await ProductoProveedorChocaAsync(sql, contexto.EmpresaId, fila, cancelacion))
            {
                continue; // D1: queda el del central.
            }

            var valores = columnas.Select(c => ("@" + c.Nombre, Valor(c, fila))).ToList();
            if (tabla.Nombre == "com_compra_linea" && Valor(tabla.Tabla.Col("producto_proveedor_id"), fila) is Guid)
            {
                valores[columnas.ToList().FindIndex(c => c.Nombre == "producto_proveedor_id")] = ("@producto_proveedor_id", await ResolverAsync(tabla, fila, contexto, cancelacion));
            }

            try
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO {tabla.Nombre} ({string.Join(", ", columnas.Select(c => c.Nombre))}) VALUES ({string.Join(", ", columnas.Select(c => "@" + c.Nombre))})",
                    cancelacion, [.. valores]);
            }
            catch (DbException ex) when (ex.SqlState == "23000" || ex is MySqlException { Number: 3819 or 3140 })
            {
                throw new InvalidOperationException("com.linea_base.rechazada: una fila rompe una llave o una regla de " + tabla.Nombre + ".", ex);
            }
        }
    }

    /// <summary>
    /// Totales para la conciliación (§8.10), por el día local de la sucursal según la fecha de alta: número e importe de las compras por estado, recepciones y devoluciones. De todo el
    /// historial (la línea base), además las filas de cada tabla de sucursal e importes de órdenes, documentos del proveedor y cantidad recibida. El producto por proveedor no cuenta:
    /// es de la empresa y el central puede tener el de otra sucursal en su lugar (D1).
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
        totales["compras"] = 0m;
        totales["importeCompras"] = 0m;
        foreach (var (estado, numero, importe) in await sql.ListarAsync(
            $"SELECT estado, COUNT(*), COALESCE(SUM(importe_total), 0) FROM com_compra WHERE {Rango} GROUP BY estado ORDER BY estado",
            l => (l.GetString(0), Convert.ToDecimal(l.GetValue(1), CultureInfo.InvariantCulture), l.GetDecimal(2)), cancelacion, parametros))
        {
            totales["compras." + estado] = numero;
            totales["importeCompras." + estado] = importe;
            totales["compras"] += numero;
            totales["importeCompras"] += importe;
        }

        totales["recepciones"] = await sql.ContarAsync($"SELECT COUNT(*) FROM com_recepcion WHERE {Rango}", cancelacion, parametros);
        totales["devoluciones"] = await sql.ContarAsync($"SELECT COUNT(*) FROM com_devolucion WHERE {Rango}", cancelacion, parametros);
        if (!todo)
        {
            return new TotalesDeModulo(Modulo, totales);
        }

        foreach (var tabla in Tablas.Where(t => t.DeSucursal))
        {
            totales["filas." + tabla.Nombre] = await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s", cancelacion, parametros);
        }

        foreach (var (nombre, tabla, columna) in new[]
        {
            ("importeOrdenes", "com_orden", "importe_total"), ("totalDocumentosProveedor", "com_documento_proveedor", "total"), ("importeLineasDeCompra", "com_compra_linea", "importe"),
            ("cantidadRecibida", "com_recepcion_linea", "cantidad_recibida"),
        })
        {
            totales[nombre] = (await sql.ListarAsync(
                $"SELECT COALESCE(SUM(t.{columna}), 0) FROM {tabla} t WHERE t.empresa_id = @e AND t.sucursal_id = @s", l => l.GetDecimal(0), cancelacion, parametros))[0];
        }

        return new TotalesDeModulo(Modulo, totales);
    }

    /// <summary>D1: el producto por proveedor del central con el proveedor de la compra y el producto de la línea, o nulo.</summary>
    private Task<Guid?> ResolverAsync(TablaBase tabla, JsonElement fila, ContextoDeCarga contexto, CancellationToken ct) =>
        ResolverProductoProveedorAsync(sql, contexto.EmpresaId, (Guid)Valor(tabla.Tabla.Col("compra_id"), fila)!, (Guid)Valor(tabla.Tabla.Col("concepto_id"), fila)!, ct);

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
    /// Si la fila ya está, por su identificador (en todas las empresas: uno ajeno rechaza el bloque) o por su llave natural. Una línea de compra ya copiada con
    /// <c>producto_proveedor_id</c> nulo lo recibe aquí (D2): es lo único que la carga cambia.
    /// </summary>
    private async Task<bool> YaEstaAsync(TablaBase tabla, JsonElement fila, ContextoDeCarga contexto, CancellationToken ct)
    {
        var id = fila.GetProperty("id").GetGuid();
        var filas = await sql.ListarAsync(
            $"SELECT t.empresa_id, {(tabla.DeSucursal ? "t.sucursal_id" : "t.empresa_id")} FROM {tabla.Nombre} t WHERE t.id = @id",
            l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@id", id));
        if (filas.Count > 0)
        {
            if (filas[0].Empresa != contexto.EmpresaId || (tabla.DeSucursal && filas[0].Sucursal != contexto.SucursalId))
            {
                throw Rechazo("un identificador ya es de otra empresa o sucursal");
            }

            if (tabla.Nombre == "com_compra_linea" && Valor(tabla.Tabla.Col("producto_proveedor_id"), fila) is Guid
                && await ResolverAsync(tabla, fila, contexto, ct) is Guid resuelto)
            {
                // Solo si la línea guardada es de la misma compra y el mismo producto que dice la fila (con los que se resolvió).
                _ = await sql.EjecutarAsync(
                    "UPDATE com_compra_linea SET producto_proveedor_id = @p WHERE id = @id AND empresa_id = @e AND sucursal_id = @s AND compra_id = @c AND concepto_id = @k "
                    + "AND producto_proveedor_id IS NULL",
                    ct, ("@p", resuelto), ("@id", id), ("@e", contexto.EmpresaId), ("@s", contexto.SucursalId),
                    ("@c", Valor(tabla.Tabla.Col("compra_id"), fila)), ("@k", Valor(tabla.Tabla.Col("concepto_id"), fila)));
            }

            return true;
        }

        return tabla.Natural.Count > 0 && await sql.ContarAsync(
            $"SELECT COUNT(*) FROM {tabla.Nombre} t WHERE t.empresa_id = @e AND t.sucursal_id = @s AND " + string.Join(" AND ", tabla.Natural.Select(c => $"t.{c} = @{c}")),
            ct, [("@e", contexto.EmpresaId), ("@s", contexto.SucursalId), .. tabla.Natural.Select(c => ("@" + c, Valor(tabla.Tabla.Col(c), fila)))]) > 0;
    }

    private static (TablaBase Tabla, List<JsonElement> Filas) Interpretar(string contenido)
    {
        try
        {
            var raiz = JsonElement.Parse(contenido);
            var tabla = raiz.GetProperty("formato").GetInt32() == Formato ? Tablas.FirstOrDefault(t => t.Nombre == raiz.GetProperty("tabla").GetString()) : null;
            if (tabla is null)
            {
                throw new InvalidOperationException("com.linea_base.formato_no_soportado");
            }

            var filas = raiz.GetProperty("filas").EnumerateArray().ToList();

            // Cada fila trae exactamente sus columnas y con el tipo que espera la base (lista cerrada: ningún nombre de columna sale de lo recibido).
            foreach (var fila in filas)
            {
                if (fila.EnumerateObject().Count() != tabla.Tabla.Columnas.Length || fila.GetProperty("id").ValueKind != JsonValueKind.String)
                {
                    throw new InvalidOperationException("com.linea_base.formato_no_soportado");
                }

                foreach (var c in tabla.Tabla.Columnas)
                {
                    _ = fila.GetProperty(c.Nombre);
                    _ = Valor(c, fila);
                }
            }

            return (tabla, filas);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException { Message: not "com.linea_base.formato_no_soportado" })
        {
            throw new InvalidOperationException("com.linea_base.formato_no_soportado", ex);
        }
    }

    private static InvalidOperationException Rechazo(string motivo) => new("com.linea_base.rechazada: " + motivo + ".");

    /// <summary>Las filas en bloques, por fecha de alta e identificador (el orden es estable).</summary>
    private async IAsyncEnumerable<IReadOnlyList<JsonObject>> LeerAsync(
        TablaBase tabla, string pasada, Guid empresaId, Guid sucursalId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var columnas = tabla.Tabla.Columnas;
        var lista = string.Join(", ", columnas.Select(c => "t." + c.Nombre));
        var deSucursal = tabla.DeSucursal ? " AND t.sucursal_id = @s" : string.Empty;
        (DateTime En, Guid Id)? desde = null;
        while (true)
        {
            var filas = await sql.ListarAsync(
                $"SELECT {lista}, t.creado_en, t.id FROM {tabla.Nombre} t WHERE t.empresa_id = @e{deSucursal}{pasada}"
                + (desde is null ? string.Empty : " AND (t.creado_en > @c OR (t.creado_en = @c AND t.id > @k))")
                + " ORDER BY t.creado_en, t.id LIMIT " + FilasPorBloque.ToString(CultureInfo.InvariantCulture),
                l => (Fila: Fila(tabla.Tabla, l), En: l.GetDateTime(columnas.Length), Id: l.GetGuid(columnas.Length + 1)),
                ct, [("@e", empresaId), ("@s", sucursalId), ("@c", desde?.En), ("@k", desde?.Id)]);
            if (filas.Count > 0)
            {
                yield return [.. filas.Select(f => f.Fila)];
            }

            if (filas.Count < FilasPorBloque)
            {
                yield break;
            }

            desde = (filas[^1].En, filas[^1].Id);
        }
    }
}
