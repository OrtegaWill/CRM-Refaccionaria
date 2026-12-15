using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using static Plataforma.Taller.Aplicacion.Sincronizacion.TablasDeTallerReplicadas;

namespace Plataforma.Taller.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>tal.*</c> (SPEC-SYN-002 §7.3, §8.3 y §8.4; IT-661). Cada evento trae en <c>filas</c> la orden completa, o el técnico o la bahía
/// (<see cref="TablasDeTallerReplicadas"/>): el central las copia tal cual, sin recalcular existencias, documentos ni deudas (son de INV, VEN y FIN, con sus eventos). Corre en la
/// transacción que abre SYN; no abre otra ni publica.
/// <para><b>Idempotente.</b> Una fila de una tabla que la cuenta de operar puede actualizar (<see cref="Taller.Contratos.TablasDeTaller"/>) se reescribe si su <c>version</c> es mayor o
/// igual que la guardada; una foto vieja no la toca. Las de solo inserción (bitácora, entregas de refacción, copias del presupuesto, autorizaciones, cierres de línea…) se insertan una
/// vez. Nada se borra.</para>
/// <para><b>Referencias</b> (§8.3 punto 6): la orden, el técnico, la bahía y lo que se cita de TAL deben venir en el evento o estar; si no, <c>Falta</c> (D1: una orden anterior al
/// enlace la trae la línea base, IT-663). De otra empresa u otra sucursal: <c>OtraEmpresa</c>.</para>
/// <para><b>Llaves únicas de la empresa</b> (D2, como DEC-273): una lista de verificación vigente de otra sucursal para el mismo momento y tipo de unidad entra como no vigente; un campo
/// obligatorio que otra sucursal ya definió para el mismo tipo de unidad se omite.</para>
/// </summary>
public sealed class AplicadorDeTaller(ComandosSql sql) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = TiposConFilas;

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeTaller.VersionDeEvento];

    /// <summary>Orden, técnico, bahía y tercero (cliente), del cuerpo y de las filas (§8.3 punto 5). Un cuerpo ilegible no declara nada.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var c = JsonElement.Parse(sobre.Datos);
            var claves = new List<ReferenciaDeEvento>();
            if (Raiz(sobre.Tipo, c) is { } raiz)
            {
                claves.Add(new ReferenciaDeEvento(raiz.Tipo, raiz.Id));
            }

            foreach (var (propiedad, tipo) in new[] { ("tecnicoId", Tecnico), ("bahiaId", Bahia), ("clienteId", Tercero) })
            {
                if (Buscar(c, propiedad) is { } id)
                {
                    claves.Add(new ReferenciaDeEvento(tipo, id));
                }
            }

            if (c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object)
            {
                foreach (var (tabla, columna, tipo) in new[] { ("tal_orden", "id", Orden), ("tal_orden", "cliente_id", Tercero), ("tal_tecnico", "id", Tecnico), ("tal_bahia", "id", Bahia) })
                {
                    if (filas.TryGetProperty(tabla, out var lista))
                    {
                        claves.AddRange(lista.EnumerateArray().Select(f => new ReferenciaDeEvento(tipo, f.GetProperty(columna).GetGuid())));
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
            return ResultadoDeAplicacion.Error($"Tipo o versión que TAL no aplica: {sobre.Tipo} v{sobre.Version}.");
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
            // Una referencia sin evento de TAL que el central aún no tiene (un usuario): el evento espera.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("tal.referencia", sobre.Id));
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una llave de negocio repetida con otro identificador (folio de la sucursal, código de bahía): revisión, sin unir (§8.4).
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private sealed record Escrita(Guid Empresa, Guid? Sucursal, long? Version);

    private async Task<Escrita?> EscritaAsync(Tabla tabla, Guid id, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT empresa_id, {(tabla.DeEmpresa ? "NULL" : "sucursal_id")}, {(tabla.Versionada ? "version" : "NULL")} FROM {tabla.Nombre} WHERE id = @v LIMIT 1"
            + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new Escrita(l.GetGuid(0), l.IsDBNull(1) ? null : l.GetGuid(1), l.IsDBNull(2) ? null : Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)), ct, ("@v", id));
        return filas.Count == 0 ? null : filas[0];
    }

    private static bool Ajena(Escrita e, SobreDeEvento sobre) => e.Empresa != sobre.EmpresaId || (e.Sucursal is { } s && s != sobre.SucursalId);

    /// <summary>Un evento sin filas (publicado antes de IT-661): su orden, técnico o bahía ya debe estar en el central y ser de su empresa y sucursal.</summary>
    private async Task<ResultadoDeAplicacion> ComprobarAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        if (Raiz(sobre.Tipo, c) is not { } raiz)
        {
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} no nombra su orden.");
        }

        var escrita = await EscritaAsync(PorNombre[raiz.Tabla], raiz.Id, bloquear: false, ct);
        return escrita is null ? ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(raiz.Tipo, raiz.Id))
            : Ajena(escrita, sobre) ? ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(raiz.Tipo, raiz.Id))
            : ResultadoDeAplicacion.Aplicado;
    }

    private sealed record PorEscribir(Tabla Tabla, JsonElement Fila, Guid Id, Escrita? Escrita);

    private async Task<ResultadoDeAplicacion> CopiarAsync(SobreDeEvento sobre, JsonElement filas, CancellationToken ct)
    {
        foreach (var propiedad in filas.EnumerateObject())
        {
            if (!PorNombre.ContainsKey(propiedad.Name))
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que TAL no aplica: {propiedad.Name}.");
            }
        }

        // Primero se revisa todo (empresa, sucursal y referencias) y después se escribe: un evento detenido no deja nada a medias.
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
                if (!tabla.DeEmpresa && fila.GetProperty("sucursal_id").GetGuid() != sobre.SucursalId)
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
                    if (Valor(tabla.Col(columna), fila) is not Guid referida || porEscribir.Any(p => p.Tabla.Nombre == destino && p.Id == referida)
                        || (destino == tabla.Nombre && referida == id))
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

        // La versión de la orden manda sobre el resto de la foto: una foto vieja de la orden no toca nada de ella (un evento atrasado no regresa una línea ni un estado).
        var vieja = porEscribir.FirstOrDefault(p => p.Tabla.Nombre == "tal_orden") is { Escrita: { } guardada } orden && (long)Valor(orden.Tabla.Col("version"), orden.Fila)! < guardada.Version;
        var diferidas = new List<(Tabla Tabla, Guid Id, object Valor)>();
        foreach (var (tabla, fila, id, escrita) in porEscribir)
        {
            if (escrita is not null && (vieja || !tabla.Mutable || !tabla.Versionada || (long)Valor(tabla.Col("version"), fila)! < escrita.Version))
            {
                continue; // inmutable (el mismo identificador es la misma fila) o foto vieja
            }

            if (tabla.Diferida is { } diferida && Valor(tabla.Col(diferida), fila) is { } valor)
            {
                diferidas.Add((tabla, id, valor));
            }

            await EscribirFilaAsync(sobre, tabla, fila, id, escrita is not null, ct);
        }

        foreach (var (tabla, id, valor) in diferidas)
        {
            _ = await sql.EjecutarAsync($"UPDATE {tabla.Nombre} SET {tabla.Diferida} = @v WHERE id = @id AND empresa_id = @e", ct, ("@v", valor), ("@id", id), ("@e", sobre.EmpresaId));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task EscribirFilaAsync(SobreDeEvento sobre, Tabla tabla, JsonElement fila, Guid id, bool existe, CancellationToken ct)
    {
        var columnas = tabla.Columnas.Where(c => c.Nombre != "id").ToList();
        var valores = columnas.Select(c => ("@" + c.Nombre, c.Nombre == tabla.Diferida ? null : Valor(c, fila))).ToList();
        var e = sobre.EmpresaId;
        if (tabla.Nombre == "tal_recepcion_campo" && await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_recepcion_campo WHERE empresa_id = @e AND tipo_unidad_id = @t AND campo = @c AND id <> @id", ct,
            ("@e", e), ("@t", Valor(tabla.Col("tipo_unidad_id"), fila)), ("@c", Valor(tabla.Col("campo"), fila)), ("@id", id)) > 0)
        {
            return; // D2: el campo ya lo definió otra sucursal para ese tipo de unidad (llave de la empresa): se omite.
        }

        if (tabla.Nombre == "tal_lista_verificacion" && Valor(tabla.Col("activa"), fila) is true && await sql.ContarAsync(
            "SELECT COUNT(*) FROM tal_lista_verificacion WHERE empresa_id = @e AND momento = @m AND activa = 1 AND id <> @id AND tipo_unidad_id <=> @t", ct,
            ("@e", e), ("@m", Valor(tabla.Col("momento"), fila)), ("@t", Valor(tabla.Col("tipo_unidad_id"), fila)), ("@id", id)) > 0)
        {
            // D2: otra sucursal tiene vigente una lista para el mismo momento y tipo de unidad (única en la empresa): esta entra como no vigente.
            valores[columnas.FindIndex(c => c.Nombre == "activa")] = ("@activa", false);
        }

        (string, object?)[] parametros = [("@id", id), ("@e", e), .. valores];
        _ = existe
            ? await sql.EjecutarAsync(
                $"UPDATE {tabla.Nombre} SET {string.Join(", ", columnas.Select(c => $"{c.Nombre} = @{c.Nombre}"))} WHERE id = @id AND empresa_id = @e", ct, parametros)
            : await sql.EjecutarAsync(
                $"INSERT INTO {tabla.Nombre} (id, empresa_id, {string.Join(", ", columnas.Select(c => c.Nombre))}) VALUES (@id, @e, {string.Join(", ", columnas.Select(c => "@" + c.Nombre))})",
                ct, parametros);
    }
}
