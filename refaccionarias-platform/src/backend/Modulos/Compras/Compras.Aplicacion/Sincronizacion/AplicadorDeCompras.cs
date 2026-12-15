using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using static Plataforma.Compras.Aplicacion.Sincronizacion.TablasDeComprasReplicadas;

namespace Plataforma.Compras.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>com.*</c> (SPEC-SYN-002 §7.3, §8.3 y §8.4; IT-659). Cada evento trae en <c>filas</c> las filas que su hecho escribió
/// (<see cref="EventosConFilasDeCompras"/>): el central las copia tal cual, sin recalcular costos, cantidades ni existencias (eso lo hacen INV y FIN con sus eventos). Corre en la
/// transacción que abre SYN; no abre otra ni publica.
/// <para><b>Idempotente.</b> Un documento con <c>version</c> se escribe si la del evento es mayor o igual, y con él sus líneas (las que ya no trae se borran: un cambio reemplaza las
/// líneas); una foto vieja no toca ni el documento ni sus líneas. Recepciones, devoluciones y sus líneas se insertan una vez; del historial de costos solo sube <c>corregido</c>.</para>
/// <para><b>Referencias</b> (§8.3 punto 6): la compra, la orden, la requisición, la cotización, la recepción y las líneas que se citan deben estar; si no, <c>Falta</c> (D1: una
/// anterior al enlace la trae la línea base de COM). De otra empresa u otra sucursal: <c>OtraEmpresa</c>. Proveedor y producto los dice su llave foránea (frontera de módulos).</para>
/// <para><b>Llaves únicas.</b> El producto por proveedor es de la empresa y cada sucursal da de alta el suyo sin evento: llega en las filas de la compra que lo cita (IT-662) y se
/// inserta, o se reescribe si su versión es mayor o igual, salvo que el central ya tenga otro con la misma llave (D1: queda el del central). La línea apunta al producto por proveedor
/// del central con su proveedor y su producto, o a ninguno. El
/// folio vigente de un documento del proveedor es de la empresa: el mismo folio desde dos sucursales es <c>Error</c>, a revisión (§8.4).</para>
/// </summary>
public sealed partial class AplicadorDeCompras(ComandosSql sql) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = TiposConFilas;

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento];

    /// <summary>Proveedor, documento raíz y, si los trae, compra y orden (§8.3 punto 5). Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            var claves = new List<ReferenciaDeEvento>();
            void Agregar(string propiedad, string tipo)
            {
                if (c.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String)
                {
                    claves.Add(new ReferenciaDeEvento(tipo, v.GetGuid()));
                }
            }

            Agregar("proveedorId", Tercero);
            if (Raiz(sobre.Tipo) is { } raiz)
            {
                Agregar(raiz.Propiedad, raiz.Tipo);
            }

            Agregar("compraId", Compra);
            Agregar("ordenId", Orden);
            if (c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object && filas.TryGetProperty("com_compra", out var compras))
            {
                foreach (var compra in compras.EnumerateArray())
                {
                    claves.Add(new ReferenciaDeEvento(Compra, compra.GetProperty("id").GetGuid()));
                    if (Valor(PorNombre["com_compra"].Col("orden_id"), compra) is Guid orden)
                    {
                        claves.Add(new ReferenciaDeEvento(Orden, orden));
                    }
                }
            }

            return [.. claves.Distinct()];
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || !Versiones.Contains(sobre.Version))
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que COM no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            return c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object
                ? await CopiarAsync(sobre, filas, cancelacion)
                : await ComprobarAsync(sobre, c, cancelacion);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState is "23000" or "HY000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Una referencia sin evento de COM que el central aún no tiene (un usuario): el evento espera.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("com.referencia", sobre.Id));
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una llave de negocio repetida con otro identificador (folio de la sucursal, folio del proveedor de otra sucursal): revisión, sin unir (§8.4).
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private sealed record Escrita(Guid Empresa, Guid Sucursal, long? Version);

    private async Task<Escrita?> EscritaAsync(Tabla tabla, Guid id, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT empresa_id, sucursal_id, {(tabla.Versionada ? "version" : "NULL")} FROM {tabla.Nombre} WHERE id = @v LIMIT 1{(bloquear ? " FOR UPDATE" : string.Empty)}",
            l => new Escrita(l.GetGuid(0), l.GetGuid(1), l.IsDBNull(2) ? null : Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)), ct, ("@v", id));
        return filas.Count == 0 ? null : filas[0];
    }

    private static bool Ajena(Escrita e, SobreDeEvento sobre) => e.Empresa != sobre.EmpresaId || e.Sucursal != sobre.SucursalId;

    /// <summary>Un evento sin filas: su documento ya debe estar en el central y ser de su empresa y sucursal.</summary>
    private async Task<ResultadoDeAplicacion> ComprobarAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        if (Raiz(sobre.Tipo) is not { } raiz)
        {
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} no nombra su documento.");
        }

        var id = c.GetProperty(raiz.Propiedad).GetGuid();
        var escrita = await EscritaAsync(PorNombre[raiz.Tabla], id, bloquear: false, ct);
        return escrita is null ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(raiz.Tipo, id))
            : Ajena(escrita, sobre) ? ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(raiz.Tipo, id))
            : ResultadoDeAplicacion.Aplicado;
    }

    private sealed record PorEscribir(Tabla Tabla, JsonElement Fila, Guid Id, Escrita? Escrita);

    private async Task<ResultadoDeAplicacion> CopiarAsync(SobreDeEvento sobre, JsonElement filas, CancellationToken ct)
    {
        foreach (var propiedad in filas.EnumerateObject())
        {
            if (!PorNombre.ContainsKey(propiedad.Name) && propiedad.Name != ProductoProveedor.Nombre)
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que COM no aplica: {propiedad.Name}.");
            }
        }

        // Primero se revisa todo (empresa, sucursal y referencias) y después se escribe: un evento detenido no deja nada a medias.
        var productos = new List<(JsonElement Fila, Guid Id, long? Version)>();
        if (filas.TryGetProperty(ProductoProveedor.Nombre, out var deProductos))
        {
            foreach (var fila in deProductos.EnumerateArray())
            {
                var id = fila.GetProperty("id").GetGuid();
                var guardado = await sql.ListarAsync(
                    "SELECT empresa_id, version FROM com_producto_proveedor WHERE id = @v LIMIT 1 FOR UPDATE",
                    l => (Empresa: l.GetGuid(0), Version: Convert.ToInt64(l.GetValue(1), CultureInfo.InvariantCulture)), ct, ("@v", id));
                if (guardado.Count > 0 && guardado[0].Empresa != sobre.EmpresaId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(ProductoProveedor.Nombre, id));
                }

                productos.Add((fila, id, guardado.Count == 0 ? null : guardado[0].Version));
            }
        }

        var porEscribir = new List<PorEscribir>();
        foreach (var tabla in Todas)
        {
            if (!filas.TryGetProperty(tabla.Nombre, out var lista))
            {
                continue;
            }

            foreach (var fila in lista.EnumerateArray())
            {
                var id = fila.GetProperty("id").GetGuid();
                var referencia = new ReferenciaDeEvento(tabla.Nombre, id);
                if (fila.GetProperty("sucursal_id").GetGuid() != sobre.SucursalId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(referencia);
                }

                var escrita = await EscritaAsync(tabla, id, bloquear: true, ct);
                if (escrita is not null && Ajena(escrita, sobre))
                {
                    return ResultadoDeAplicacion.OtraEmpresa(referencia);
                }

                foreach (var (columna, destino, tipo) in tabla.Referencias)
                {
                    if (Valor(tabla.Col(columna), fila) is not Guid referida || porEscribir.Any(p => p.Tabla.Nombre == destino && p.Id == referida))
                    {
                        continue;
                    }

                    var suya = await EscritaAsync(PorNombre[destino], referida, bloquear: false, ct);
                    if (suya is null)
                    {
                        return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, referida));
                    }

                    if (Ajena(suya, sobre))
                    {
                        return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, referida));
                    }
                }

                porEscribir.Add(new PorEscribir(tabla, fila, id, escrita));
            }
        }

        // Los documentos versionados que se reescriben (la foto es igual o más nueva) y los que se saltan (foto vieja): sus líneas siguen la misma suerte.
        var reescritos = new HashSet<(string, Guid)>();
        var viejos = new HashSet<(string, Guid)>();
        foreach (var p in porEscribir.Where(p => p.Tabla.Versionada))
        {
            var version = (long)Valor(p.Tabla.Col("version"), p.Fila)!;
            _ = p.Escrita is null || version >= p.Escrita.Version ? reescritos.Add((p.Tabla.Nombre, p.Id)) : viejos.Add((p.Tabla.Nombre, p.Id));
        }

        // Las líneas (reemplazables) que el documento reescrito ya no trae se borran antes de escribir (la llave única de documento y renglón).
        foreach (var hija in Todas.Where(t => t.Padre is not null && t.Hija == HijaDeDocumento.Reemplazable))
        {
            var (columna, padre) = hija.Padre!.Value;
            foreach (var (_, documento) in reescritos.Where(r => r.Item1 == padre))
            {
                var traidas = porEscribir.Where(p => p.Tabla == hija && Valor(hija.Col(columna), p.Fila) is Guid g && g == documento).Select(p => p.Id).ToHashSet();
                var guardadas = await sql.ListarAsync(
                    $"SELECT id FROM {hija.Nombre} WHERE {columna} = @p AND empresa_id = @e AND sucursal_id = @s", l => l.GetGuid(0), ct,
                    ("@p", documento), ("@e", sobre.EmpresaId), ("@s", sobre.SucursalId));
                foreach (var sobra in guardadas.Where(g => !traidas.Contains(g)))
                {
                    _ = await sql.EjecutarAsync($"DELETE FROM {hija.Nombre} WHERE id = @id AND empresa_id = @e", ct, ("@id", sobra), ("@e", sobre.EmpresaId));
                }
            }
        }

        // El producto por proveedor antes que las líneas que lo citan: nuevo o con versión mayor o igual, y sin chocar con otro del central (D1).
        foreach (var (fila, id, version) in productos)
        {
            if ((version is null || (long)Valor(ProductoProveedor.Col("version"), fila)! >= version) && !await ProductoProveedorChocaAsync(sql, sobre.EmpresaId, fila, ct)
                && await EscribirAsync(sobre, ProductoProveedor, fila, id, version is not null, ct) is { } falta)
            {
                return falta;
            }
        }

        foreach (var (tabla, fila, id, escrita) in porEscribir)
        {
            var padre = tabla.Padre is { } p && Valor(tabla.Col(p.Columna), fila) is Guid g ? (p.Tabla, g) : default;
            if (tabla.Versionada ? viejos.Contains((tabla.Nombre, id)) : padre != default && viejos.Contains(padre))
            {
                continue;
            }

            var actualizar = escrita is not null;
            if (actualizar && !tabla.Versionada && !(tabla.Hija == HijaDeDocumento.Mutable && padre != default && reescritos.Contains(padre)))
            {
                // Inmutable (también una línea ya guardada: el mismo identificador es la misma línea): ya está. Solo suben sus marcas (el historial corregido).
                foreach (var marca in tabla.QueSoloSuben ?? [])
                {
                    if (Valor(tabla.Col(marca), fila) is true)
                    {
                        _ = await sql.EjecutarAsync($"UPDATE {tabla.Nombre} SET {marca} = 1 WHERE id = @id AND empresa_id = @e", ct, ("@id", id), ("@e", sobre.EmpresaId));
                    }
                }

                continue;
            }

            if (await EscribirAsync(sobre, tabla, fila, id, actualizar, ct) is { } falta)
            {
                return falta;
            }
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    [GeneratedRegex("FOREIGN KEY \\(`([a-z_]+)`\\)")]
    private static partial Regex LlaveForanea();

    /// <summary>
    /// Inserta o reescribe la fila. Un proveedor o un producto que el central no tiene lo dice su llave foránea: <c>Falta(ter.tercero)</c> o <c>Falta(cat.concepto)</c> (SYN revierte la
    /// transacción). Uno de otra empresa no se distingue sin leer TER o CAT: como en FIN, la llave es el identificador global.
    /// </summary>
    private async Task<ResultadoDeAplicacion?> EscribirAsync(SobreDeEvento sobre, Tabla tabla, JsonElement fila, Guid id, bool existe, CancellationToken ct)
    {
        try
        {
            await EscribirFilaAsync(tabla, fila, id, existe, sobre.EmpresaId, ct);
            return null;
        }
        catch (DbException ex) when (ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal)
            && LlaveForanea().Match(ex.Message) is { Success: true } m && m.Groups[1].Value is "proveedor_id" or "concepto_id")
        {
            var columna = m.Groups[1].Value;
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(columna == "proveedor_id" ? Tercero : Concepto, (Guid)Valor(tabla.Col(columna), fila)!));
        }
    }

    private async Task EscribirFilaAsync(Tabla tabla, JsonElement fila, Guid id, bool existe, Guid empresaId, CancellationToken ct)
    {
        var columnas = tabla.Columnas.Where(c => c.Nombre != "id").ToList();
        var valores = columnas.Select(c => ("@" + c.Nombre, Valor(c, fila))).ToList();
        if (tabla.Nombre == "com_compra_linea" && Valor(tabla.Col("producto_proveedor_id"), fila) is Guid)
        {
            // D1 (IT-662): el del central con el proveedor de la compra y el producto de la línea, o ninguno.
            valores[columnas.FindIndex(c => c.Nombre == "producto_proveedor_id")] = ("@producto_proveedor_id", await ResolverProductoProveedorAsync(
                sql, empresaId, (Guid)Valor(tabla.Col("compra_id"), fila)!, (Guid)Valor(tabla.Col("concepto_id"), fila)!, ct));
        }

        (string, object?)[] parametros = [("@id", id), ("@e", empresaId), .. valores];
        _ = existe
            ? await sql.EjecutarAsync(
                $"UPDATE {tabla.Nombre} SET {string.Join(", ", columnas.Select(c => $"{c.Nombre} = @{c.Nombre}"))} WHERE id = @id AND empresa_id = @e", ct, parametros)
            : await sql.EjecutarAsync(
                $"INSERT INTO {tabla.Nombre} (id, empresa_id, {string.Join(", ", columnas.Select(c => c.Nombre))}) VALUES (@id, @e, {string.Join(", ", columnas.Select(c => "@" + c.Nombre))})",
                ct, parametros);
    }
}
