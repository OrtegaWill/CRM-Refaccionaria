using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Parámetros de la purga de avisos (SPEC-CORE-003 §6.5). Sin valor por omisión: el dato lo fija el dueño (pendiente de dato).</summary>
public static class ParametrosDeAvisos
{
    /// <summary>Días que se conservan los avisos leídos por todos, desde la última lectura. Vacío: solo se purgan los caducados.</summary>
    public const string DiasLeidos = "core.avisos.dias_leidos";
}

/// <summary>
/// La tarea <c>core.avisos.purgar</c> (SPEC-CORE-003 §6.5 y §8; SC-035, T-04). Por empresa borra (a) los avisos caducados, leídos o no, y (b) con N definido, los leídos
/// por todos sus destinatarios cuya última lectura es anterior a N días. N es el parámetro de la empresa <c>core.avisos.dias_leidos</c> y no tiene valor por omisión:
/// vacío o ausente, solo caducados. Es el único archivo que borra de <c>core_aviso</c> y <c>core_aviso_lectura</c> (privilegio <c>Borrar</c>). Cada lote va en su transacción.
/// </summary>
public sealed class PurgarAvisos(IConexionOperacion operacion, ComandosSql sql, IParametros parametros, IReloj reloj)
{
    public const string Tarea = "core.avisos.purgar";

    private const int Lote = 500;
    private const int DiasMaximos = 100_000;

    // Un destinatario por rol: usuario activo con una asignación de ese rol en la sucursal del aviso, en su empresa o en su organización (misma regla que VisibilidadDeAvisos).
    private const string TieneElRol =
        "EXISTS (SELECT 1 FROM core_asignacion_rol ar WHERE ar.usuario_id = u.id AND ar.rol_id = a.destino_rol_id AND ((ar.tipo_alcance = 'sucursal' AND ar.alcance_id = a.sucursal_id) "
        + "OR (ar.tipo_alcance = 'empresa' AND ar.alcance_id = a.empresa_id) "
        + "OR (ar.tipo_alcance = 'organizacion' AND ar.alcance_id = (SELECT m.organizacion_id FROM core_empresa m WHERE m.id = a.empresa_id))))";

    private const string LeidoPorTodos =
        "((a.destino_usuario_id IS NOT NULL AND EXISTS (SELECT 1 FROM core_aviso_lectura l WHERE l.aviso_id = a.id AND l.usuario_id = a.destino_usuario_id)) "
        + "OR (a.destino_rol_id IS NOT NULL "
        + "AND EXISTS (SELECT 1 FROM core_usuario u WHERE u.estado = 'activo' AND " + TieneElRol + ") "
        + "AND NOT EXISTS (SELECT 1 FROM core_usuario u WHERE u.estado = 'activo' AND " + TieneElRol
        + " AND NOT EXISTS (SELECT 1 FROM core_aviso_lectura l WHERE l.aviso_id = a.id AND l.usuario_id = u.id))))";

    private const string Caducado = "(a.vence_en IS NOT NULL AND a.vence_en <= @ahora)";

    private const string LeidoHaceMasDeN = LeidoPorTodos + " AND (SELECT MAX(l.leido_en) FROM core_aviso_lectura l WHERE l.aviso_id = a.id) < @corte";

    /// <summary>Purga todas las empresas que tienen avisos y devuelve cuántos avisos borró. Una empresa con falla no detiene a las demás; al final la falla se propaga para que la tarea quede «fallida».</summary>
    public async Task<int> EjecutarAsync(CancellationToken cancelacion)
    {
        var ahora = reloj.Ahora;
        var empresas = await sql.ListarAsync(
            "SELECT e.id, (SELECT s.id FROM core_sucursal s WHERE s.empresa_id = e.id ORDER BY s.id LIMIT 1) FROM core_empresa e "
            + "WHERE EXISTS (SELECT 1 FROM core_aviso a WHERE a.empresa_id = e.id)",
            l => (Empresa: l.GetGuid(0), Sucursal: l.IsDBNull(1) ? (Guid?)null : l.GetGuid(1)),
            cancelacion);

        var total = 0;
        var fallas = 0;
        foreach (var (empresa, sucursal) in empresas)
        {
#pragma warning disable CA1031 // Una empresa con falla no detiene a las demás; se cuenta y se reintenta en la siguiente vuelta.
            try
            {
                total += await PurgarEmpresaAsync(empresa, sucursal, ahora, cancelacion);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallas++;
            }
#pragma warning restore CA1031
        }

        return fallas > 0
            ? throw new InvalidOperationException($"La purga de avisos falló en {fallas} empresa(s); se reintenta en la siguiente vuelta ({total} avisos purgados en las demás).")
            : total;
    }

    private async Task<int> PurgarEmpresaAsync(Guid empresa, Guid? sucursal, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        var dias = await DiasAsync(sucursal, cancelacion);
        // Sin N no hay condición de lectura: solo caducados (SPEC-CORE-003 §6.5: el sistema no trae valor por omisión).
        var condicion = dias is null ? Caducado : $"({Caducado} OR ({LeidoHaceMasDeN}))";
        var corte = dias is { } n ? ahora - TimeSpan.FromDays(n) : (DateTimeOffset?)null;
        var seleccion = "SELECT a.id FROM core_aviso a WHERE a.empresa_id = @e AND " + condicion + " LIMIT " + Lote;

        var borrados = 0;
        while (true)
        {
            var lote = (await operacion.EjecutarAsync(
                async ct =>
                {
                    var ids = await sql.ListarAsync(seleccion, l => l.GetGuid(0), ct, [("@e", empresa), ("@ahora", ahora), .. corte is { } c ? new[] { ("@corte", (object?)c) } : []]);
                    if (ids.Count == 0)
                    {
                        return Resultado.Correcto(0);
                    }

                    var marcas = string.Join(", ", ids.Select((_, i) => "@i" + i.ToString(CultureInfo.InvariantCulture)));
                    var porId = ids.Select((id, i) => ("@i" + i.ToString(CultureInfo.InvariantCulture), (object?)id)).ToArray();
                    _ = await sql.EjecutarAsync("DELETE FROM core_aviso_lectura WHERE aviso_id IN (" + marcas + ")", ct, porId);
                    var avisos = await sql.EjecutarAsync("DELETE FROM core_aviso WHERE empresa_id = @e AND id IN (" + marcas + ")", ct, [("@e", empresa), .. porId]);
                    return Resultado.Correcto(avisos);
                },
                cancelacion)).Valor;
            borrados += lote;
            if (lote == 0)
            {
                break;
            }
        }

        if (borrados > 0)
        {
            // Bitácora: solo la purga (SPEC-CORE-003 §9). Sin textos de avisos: cuántos y con qué regla.
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    await EscritorDeBitacora.EscribirAsync(
                        operacion, "core_aviso", empresa, "purgar", null,
                        EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["borrados"] = borrados, ["diasLeidos"] = dias }),
                        null, null, null, ct, empresa, null, ahora);
                    return Resultado.Correcto(0);
                },
                cancelacion);
        }

        return borrados;
    }

    /// <summary>N de la empresa, o nulo si el parámetro está vacío, no existe o no es un entero válido: en esos casos no se purga por lectura.</summary>
    private async Task<int?> DiasAsync(Guid? sucursal, CancellationToken cancelacion)
    {
        if (sucursal is null)
        {
            return null;
        }

        var r = await parametros.ObtenerAsync(ParametrosDeAvisos.DiasLeidos, sucursal.Value, cancelacion);
        return r.EsCorrecto && int.TryParse(r.Valor.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= DiasMaximos ? n : null;
    }
}
