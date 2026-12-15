using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using static Plataforma.Finanzas.Aplicacion.Sincronizacion.TablasDeFinanzasReplicadas;

namespace Plataforma.Finanzas.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>fin.*</c> (SPEC-SYN-002 §7.3, §8.3 y §8.4; IT-658). Cada evento trae en <c>filas</c> las filas que su hecho escribió
/// (<see cref="EventosConFilasDeFinanzas"/>): el central las copia tal cual, sin recalcular saldos, fechas ni formas de pago. Corre en la transacción que abre SYN; no abre otra ni publica.
/// <para><b>Idempotente.</b> Una fila del libro (sin <c>version</c>) se inserta una vez; una fila con <c>version</c> se escribe si la del evento es mayor o igual: aplicar dos veces o
/// una foto vieja no cambia nada.</para>
/// <para><b>Referencias</b> (§8.3 punto 6): tercero (por su llave foránea), documento, saldo a favor y fila compensada deben estar; si no, <c>Falta</c> (D1: un documento anterior al enlace lo trae la línea base de
/// FIN, sin relleno). De otra empresa, o una fila de otra sucursal: <c>OtraEmpresa</c>. Mira todas las empresas a propósito: un identificador ajeno no se toca.</para>
/// <para><b>Línea de crédito</b>: la administra el central (§5). Si la empresa ya tiene línea para el cliente con otro identificador (la de otra sucursal), se conserva la del central y la
/// del evento no se escribe. Otra llave de negocio repetida (folio de la sucursal): <c>Error</c>, a revisión (§8.4).</para>
/// <para>Un evento sin <c>filas</c> (publicado antes de IT-658) solo comprueba que lo que nombra ya esté (lo trae la línea base): si falta, <c>Falta</c>.</para>
/// </summary>
public sealed class AplicadorDeFinanzas(ComandosSql sql) : IAplicadorDeEvento
{
    private static readonly string[] ColumnasDeTercero = ["tercero_id", "proveedor_id"];

    public IReadOnlyList<string> Tipos { get; } = [.. TiposConFilas, EventosDeFinanzas.SaldoInicialAplicado, EventosDeFinanzas.SaldoInicialRevertido];

    /// <summary>El documento de venta de <c>fin.documento_cobrar.registrado</c> va en versión 2 (SPEC-FIN-001 §14.4); el resto, en 1.</summary>
    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento, RegistroDeCambios.VersionDeDocumentoRegistrado];

    /// <summary>Terceros y documentos que toca (de sus filas o, sin ellas, de su cuerpo); la carga, en los de saldos iniciales. Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            var claves = new List<ReferenciaDeEvento>();
            foreach (var propiedad in new[] { "terceroId", "proveedorId" })
            {
                if (c.TryGetProperty(propiedad, out var t) && t.ValueKind == JsonValueKind.String)
                {
                    claves.Add(new ReferenciaDeEvento(Tercero, t.GetGuid()));
                }
            }

            if (c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object)
            {
                foreach (var (tabla, columna, tipo) in new[]
                {
                    ("fin_documento_cobrar", "id", DocumentoCobrar), ("fin_abono_aplicacion", "documento_cobrar_id", DocumentoCobrar), ("fin_documento_pagar", "id", DocumentoPagar),
                    ("fin_pago_proveedor_aplicacion", "documento_pagar_id", DocumentoPagar), ("fin_saldo_favor_proveedor_aplicacion", "documento_pagar_id", DocumentoPagar),
                })
                {
                    if (filas.TryGetProperty(tabla, out var lista))
                    {
                        claves.AddRange(lista.EnumerateArray().Select(f => new ReferenciaDeEvento(tipo, f.GetProperty(columna).GetGuid())));
                    }
                }
            }
            else
            {
                claves.AddRange(Directas(sobre.Tipo, c).Where(l => l.Tabla is "fin_documento_cobrar" or "fin_documento_pagar" && l.Columna == "id")
                    .SelectMany(l => l.Valores.Select(v => new ReferenciaDeEvento(l.Tabla == "fin_documento_cobrar" ? DocumentoCobrar : DocumentoPagar, v))));
            }

            if (claves.Count == 0 && c.TryGetProperty("cargaId", out var carga))
            {
                claves.Add(new ReferenciaDeEvento("fin.saldo_inicial", carga.GetGuid()));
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
        var version = sobre.Tipo == EventosDeFinanzas.DocumentoCobrarRegistrado ? RegistroDeCambios.VersionDeDocumentoRegistrado : RegistroDeCambios.VersionDeEvento;
        if (!Tipos.Contains(sobre.Tipo) || sobre.Version != version)
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que FIN no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            return c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object
                ? await CopiarAsync(sobre, filas, cancelacion)
                : await ComprobarAsync(sobre, Directas(sobre.Tipo, c), cancelacion);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
        catch (DbException ex) when (ex.SqlState is "23000" or "HY000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Una referencia sin evento de FIN que el central aún no tiene (un usuario): el evento espera.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("fin.referencia", sobre.Id));
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una llave de negocio repetida con otro identificador (folio de la sucursal): revisión, sin unir (§8.4).
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private sealed record Escrita(Guid Empresa, Guid? Sucursal, int? Version);

    private async Task<Escrita?> EscritaAsync(Tabla tabla, string columna, Guid valor, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT empresa_id, {(tabla.DeSucursal ? "sucursal_id" : "NULL")}, {(tabla.Versionada ? "version" : "NULL")} FROM {tabla.Nombre} WHERE {columna} = @v LIMIT 1{(bloquear ? " FOR UPDATE" : string.Empty)}",
            l => new Escrita(l.GetGuid(0), l.IsDBNull(1) ? null : l.GetGuid(1), l.IsDBNull(2) ? null : Convert.ToInt32(l.GetValue(2), CultureInfo.InvariantCulture)), ct, ("@v", valor));
        return filas.Count == 0 ? null : filas[0];
    }

    /// <summary>Un evento sin filas: lo que nombra ya debe estar en el central y ser de su empresa y sucursal.</summary>
    private async Task<ResultadoDeAplicacion> ComprobarAsync(SobreDeEvento sobre, IReadOnlyList<LecturaDeFilas> lecturas, CancellationToken ct)
    {
        foreach (var l in lecturas)
        {
            var tabla = PorNombre[l.Tabla];
            foreach (var valor in l.Valores)
            {
                var escrita = await EscritaAsync(tabla, l.Columna, valor, bloquear: false, ct);
                var referencia = new ReferenciaDeEvento("fin." + l.Tabla[4..], valor);
                if (escrita is null)
                {
                    return ResultadoDeAplicacion.Falta(referencia);
                }

                if (escrita.Empresa != sobre.EmpresaId || (escrita.Sucursal is { } s && s != sobre.SucursalId))
                {
                    return ResultadoDeAplicacion.OtraEmpresa(referencia);
                }
            }
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task<ResultadoDeAplicacion> CopiarAsync(SobreDeEvento sobre, JsonElement filas, CancellationToken ct)
    {
        foreach (var propiedad in filas.EnumerateObject())
        {
            if (!PorNombre.ContainsKey(propiedad.Name))
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que FIN no aplica: {propiedad.Name}.");
            }
        }

        // Primero se revisa todo (empresa, sucursal y referencias) y después se escribe: un evento detenido no deja nada a medias.
        var porEscribir = new List<(Tabla Tabla, JsonElement Fila, Guid Id, Escrita? Escrita)>();
        foreach (var tabla in Todas)
        {
            if (!filas.TryGetProperty(tabla.Nombre, out var lista))
            {
                continue;
            }

            // La fila compensada antes que su reversa.
            foreach (var fila in lista.EnumerateArray().OrderBy(f => f.TryGetProperty("compensa_a_id", out var x) && x.ValueKind != JsonValueKind.Null))
            {
                var id = fila.GetProperty("id").GetGuid();
                if (tabla.DeSucursal && fila.GetProperty("sucursal_id").GetGuid() != sobre.SucursalId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tabla.Nombre, id));
                }

                var escrita = await EscritaAsync(tabla, "id", id, bloquear: true, ct);
                if (escrita is not null && (escrita.Empresa != sobre.EmpresaId || (escrita.Sucursal is { } s && s != sobre.SucursalId)))
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tabla.Nombre, id));
                }

                foreach (var (columna, destino, tipo) in tabla.Referencias)
                {
                    if (Valor(tabla.Columnas.Single(x => x.Nombre == columna), fila) is not Guid referida
                        || porEscribir.Any(p => p.Tabla.Nombre == destino && p.Id == referida))
                    {
                        continue;
                    }

                    var suya = await EscritaAsync(PorNombre.TryGetValue(destino, out var t) ? t : new Tabla(destino, [], []), "id", referida, bloquear: false, ct);
                    if (suya is null)
                    {
                        return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, referida));
                    }

                    if (suya.Empresa != sobre.EmpresaId)
                    {
                        return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, referida));
                    }
                }

                porEscribir.Add((tabla, fila, id, escrita));
            }
        }

        foreach (var (tabla, fila, id, escrita) in porEscribir)
        {
            if (escrita is null)
            {
                if (tabla.Nombre == "fin_linea_credito" && await OtraLineaAsync(sobre.EmpresaId, id, (Guid)Valor(tabla.Columnas[1], fila)!, ct))
                {
                    continue;
                }

                if (await EscribirAsync(sobre, tabla, fila, id, existe: false, ct) is { } falta)
                {
                    return falta;
                }
            }
            else if (tabla.Versionada && (int)(long)Valor(tabla.Columnas.Single(x => x.Nombre == "version"), fila)! >= escrita.Version
                && await EscribirAsync(sobre, tabla, fila, id, existe: true, ct) is { } falta)
            {
                return falta;
            }
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>La empresa ya tiene línea para el cliente con otro identificador: la del central se conserva (§5). Bloquea por la llave única, para que dos sucursales a la vez no choquen.</summary>
    private async Task<bool> OtraLineaAsync(Guid empresaId, Guid id, Guid terceroId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT id FROM fin_linea_credito WHERE empresa_id = @e AND tercero_id = @t FOR UPDATE", l => l.GetGuid(0), ct, ("@e", empresaId), ("@t", terceroId))).Any(otra => otra != id);

    /// <summary>
    /// Inserta o reescribe la fila. Un tercero que el central no tiene lo dice la llave foránea de <c>tercero_id</c> o <c>proveedor_id</c>: <c>Falta(ter.tercero)</c> (SYN revierte la
    /// transacción). Uno de otra empresa no se distingue sin leer TER: como en VEN y POS, la llave es el identificador global.
    /// </summary>
    private async Task<ResultadoDeAplicacion?> EscribirAsync(SobreDeEvento sobre, Tabla tabla, JsonElement fila, Guid id, bool existe, CancellationToken ct)
    {
        try
        {
            await EscribirFilaAsync(tabla, fila, id, existe, sobre.EmpresaId, ct);
            return null;
        }
        catch (DbException ex) when (ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal)
            && ColumnasDeTercero.FirstOrDefault(c => ex.Message.Contains($"_{c}`", StringComparison.Ordinal)) is { } columna)
        {
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(Tercero, (Guid)Valor(tabla.Columnas.Single(x => x.Nombre == columna), fila)!));
        }
    }

    private async Task EscribirFilaAsync(Tabla tabla, JsonElement fila, Guid id, bool existe, Guid empresaId, CancellationToken ct)
    {
        var columnas = tabla.Columnas.Where(c => c.Nombre != "id").ToList();
        (string, object?)[] parametros = [("@id", id), ("@e", empresaId), .. columnas.Select(c => ("@" + c.Nombre, Valor(c, fila)))];
        _ = existe
            ? await sql.EjecutarAsync(
                $"UPDATE {tabla.Nombre} SET {string.Join(", ", columnas.Select(c => $"{c.Nombre} = @{c.Nombre}"))} WHERE id = @id AND empresa_id = @e", ct, parametros)
            : await sql.EjecutarAsync(
                $"INSERT INTO {tabla.Nombre} (id, empresa_id, {string.Join(", ", columnas.Select(c => c.Nombre))}) VALUES (@id, @e, {string.Join(", ", columnas.Select(c => "@" + c.Nombre))})",
                ct, parametros);
    }
}
