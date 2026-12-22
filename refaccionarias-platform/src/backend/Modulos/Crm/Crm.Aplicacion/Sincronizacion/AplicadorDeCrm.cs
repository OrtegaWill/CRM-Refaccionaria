using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using static Plataforma.Crm.Aplicacion.Sincronizacion.TablasDeCrmReplicadas;

namespace Plataforma.Crm.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen los eventos <c>crm.*</c> (SPEC-SYN-002 §7.3 y §8.3; SPEC-CRM-001 §7; SPEC-CRM-002 §6; IT-753). Cada evento trae en <c>filas</c> la fila que
/// cambió (<see cref="TablasDeCrmReplicadas"/>): el central la copia tal cual, sin recalcular. Corre en la transacción que abre SYN; no abre otra, no publica ni escribe bitácora (en el
/// central no hay eco) y no toca tablas de otros módulos.
/// <para><b>Idempotente.</b> Una fila de una tabla que la cuenta de operar puede actualizar (<see cref="Contratos.TablasDeCrm"/>) se reescribe si su <c>version</c> es mayor o
/// igual que la guardada; una foto vieja no la toca. Igual (y no solo mayor) porque <c>crm.tarea.vencida</c> deja la versión como estaba (D3). La interacción y el historial de
/// etapas son de solo inserción: se insertan una vez. Nada se borra.</para>
/// <para><b>Referencias.</b> La etapa y la oportunidad que se citan deben venir en el evento o estar; si no, <c>Falta</c>. Un tercero o usuario que aún no llega (llave foránea) también
/// es <c>Falta</c>. De otra empresa u otra sucursal: <c>OtraEmpresa</c>.</para>
/// <para><b>Nombre repetido de la empresa</b> (D2): una etapa o un segmento con el nombre de otro de la empresa se guarda con su identificador y el nombre con el sufijo
/// <c>~</c> y los últimos 12 dígitos del identificador. Los textos del cliente (resumen, asunto, resultado, interés, criterios) viajan en <c>filas</c> pero nunca en un
/// resultado de error (D7).</para>
/// </summary>
public sealed class AplicadorDeCrm(ComandosSql sql) : IAplicadorDeEvento
{
    public IReadOnlyList<string> Tipos { get; } = TiposConFilas;

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCrm.VersionDeEvento];

    /// <summary>
    /// La raíz del evento y, en oportunidades, cada etapa que cita (§8.3 punto 5). El tercero no se declara: CRM lo cita, no lo cambia, y su evento de TER quedaría detrás de uno de CRM
    /// que a su vez lo espera (D4). Un cuerpo ilegible no declara nada.
    /// </summary>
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
                if (raiz.Tabla == "crm_oportunidad")
                {
                    if (c.TryGetProperty("etapaId", out var etapa) && etapa.ValueKind == JsonValueKind.String && etapa.TryGetGuid(out var id))
                    {
                        claves.Add(new ReferenciaDeEvento(Etapa, id));
                    }

                    if (c.TryGetProperty("filas", out var filas) && filas.ValueKind == JsonValueKind.Object && filas.TryGetProperty("crm_etapa", out var etapas))
                    {
                        claves.AddRange(etapas.EnumerateArray().Select(f => new ReferenciaDeEvento(Etapa, f.GetProperty("id").GetGuid())));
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
            return ResultadoDeAplicacion.Error($"Tipo o versión que CRM no aplica: {sobre.Tipo} v{sobre.Version}.");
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
            // Un tercero o un usuario que el central aún no tiene (sus eventos son de TER y CORE): el evento espera.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("crm.referencia", sobre.Id));
        }
        catch (DbException ex) when (ex.SqlState == "23000")
        {
            // Una llave única repetida que D2 no cubre (la clave de una tarea automática): revisión, sin unir y sin repetir el valor.
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} repite una llave que ya existe.");
        }
    }

    private sealed record Escrita(Guid Empresa, Guid? Sucursal, long? Version);

    private async Task<Escrita?> EscritaAsync(Tabla tabla, Guid id, bool bloquear, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT empresa_id, {(tabla.DeEmpresa ? "NULL" : "sucursal_id")}, {(tabla.Versionada ? "version" : "NULL")} FROM {tabla.Nombre} WHERE {tabla.Llave} = @v LIMIT 1"
            + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new Escrita(l.GetGuid(0), l.IsDBNull(1) ? null : l.GetGuid(1), l.IsDBNull(2) ? null : Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture)), ct, ("@v", id));
        return filas.Count == 0 ? null : filas[0];
    }

    private static bool Ajena(Escrita e, SobreDeEvento sobre) => e.Empresa != sobre.EmpresaId || (e.Sucursal is { } s && s != sobre.SucursalId);

    /// <summary>Un evento sin filas (publicado antes de IT-753; D6): su raíz ya debe estar en el central y ser de su empresa y sucursal.</summary>
    private async Task<ResultadoDeAplicacion> ComprobarAsync(SobreDeEvento sobre, JsonElement c, CancellationToken ct)
    {
        if (Raiz(sobre.Tipo, c) is not { } raiz)
        {
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} no nombra su registro.");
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
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que CRM no aplica: {propiedad.Name}.");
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
                var id = fila.GetProperty(tabla.Llave).GetGuid();
                var referencia = new ReferenciaDeEvento(TipoDe(tabla.Nombre), id);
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

        foreach (var (tabla, fila, id, escrita) in porEscribir)
        {
            if (escrita is not null && (!tabla.Mutable || !tabla.Versionada || (long)Valor(tabla.Col("version"), fila)! < escrita.Version))
            {
                continue; // de solo inserción (el mismo identificador es la misma fila) o foto vieja: un evento atrasado no regresa nada
            }

            await EscribirFilaAsync(sobre, tabla, fila, id, escrita is not null, ct);
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private async Task EscribirFilaAsync(SobreDeEvento sobre, Tabla tabla, JsonElement fila, Guid id, bool existe, CancellationToken ct)
    {
        var columnas = tabla.Columnas.Where(c => c.Nombre != tabla.Llave).ToList();
        var valores = columnas.Select(c => ("@" + c.Nombre, Valor(c, fila))).ToList();
        var e = sobre.EmpresaId;
        if (tabla.AnchoDelNombre > 0)
        {
            // D2: otra fila de la empresa ya tiene ese nombre (llave única de la empresa): esta entra con el sufijo de su identificador, el mismo en cada evento.
            var i = columnas.FindIndex(c => c.Nombre == "nombre");
            var nombre = (string)valores[i].Item2!;
            if (await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla.Nombre} WHERE empresa_id = @e AND nombre = @n AND {tabla.Llave} <> @id FOR UPDATE", ct, ("@e", e), ("@n", nombre), ("@id", id)) > 0)
            {
                var sufijo = "~" + id.ToString("N")[^12..];
                valores[i] = ("@nombre", nombre[..Math.Min(nombre.Length, tabla.AnchoDelNombre - sufijo.Length)] + sufijo);
            }
        }

        (string, object?)[] parametros = [("@id", id), ("@e", e), .. valores];
        _ = existe
            ? await sql.EjecutarAsync(
                $"UPDATE {tabla.Nombre} SET {string.Join(", ", columnas.Select(c => $"{c.Nombre} = @{c.Nombre}"))} WHERE {tabla.Llave} = @id AND empresa_id = @e", ct, parametros)
            : await sql.EjecutarAsync(
                $"INSERT INTO {tabla.Nombre} ({tabla.Llave}, empresa_id, {string.Join(", ", columnas.Select(c => c.Nombre))}) VALUES (@id, @e, {string.Join(", ", columnas.Select(c => "@" + c.Nombre))})",
                ct, parametros);
    }
}
