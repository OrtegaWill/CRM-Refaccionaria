using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Una diferencia que encontró la verificación entre un saldo y lo que suman sus movimientos, sus reservas o sus traspasos en tránsito.</summary>
public sealed record DiferenciaDeSaldo(
    Guid ConceptoId, Guid AlmacenId, decimal Existencia, decimal SumaDeMovimientos, decimal Reservado, decimal SumaDeReservas, decimal EnTransito, decimal SumaDeTransito);

public sealed record ResultadoDeVerificacion(Guid Id, Guid SucursalId, int SaldosRevisados, int Diferencias);

/// <summary>
/// Tareas programadas de INV (SPEC-INV-001 §9, BR-INV-012): liberar las reservas vencidas y verificar que cada saldo sea la suma de sus movimientos. Corren sin sesión, por sucursal.
/// Nunca editan un movimiento: una diferencia se registra en <c>inv_verificacion</c> y la corrige un administrador recalculando el saldo desde los movimientos.
/// </summary>
public sealed class TareasDeInventarios(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, Reservas reservas, IGeneradorIdentificador identificadores)
{
    private const int LoteDeReservas = 200;

    public const string TareaDeVencidas = "inv.reservas.liberar_vencidas";

    public const string TareaDeVerificacion = "inv.saldos.verificar";

    /// <summary>Libera, con el motivo <c>vencida</c>, toda reserva activa cuya vigencia ya pasó, de todas las sucursales. Devuelve cuántas liberó.</summary>
    public async Task<int> LiberarReservasVencidasAsync(CancellationToken cancelacion)
    {
        var ahora = Utiles.Truncar(reloj.Ahora);
        var sucursales = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT DISTINCT empresa_id, sucursal_id FROM inv_reserva WHERE estado = 'activa' AND vigente_hasta IS NOT NULL AND vigente_hasta <= @ahora", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@ahora", ahora))),
            cancelacion)).Valor;
        var total = 0;
        foreach (var (empresa, sucursal) in sucursales)
        {
            while (true)
            {
                var liberadas = await operacion.EjecutarAsync(
                    async ct =>
                    {
                        var ids = await sql.ListarAsync(
                            "SELECT id FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'activa' AND vigente_hasta IS NOT NULL AND vigente_hasta <= @ahora ORDER BY vigente_hasta, id LIMIT " + LoteDeReservas,
                            l => l.GetGuid(0), ct, ("@e", empresa), ("@s", sucursal), ("@ahora", ahora));
                        return ids.Count == 0 ? Resultado.Correcto(0) : await reservas.LiberarAsync(new Actor(empresa, sucursal, null, null), ids, "vencida", null, ct);
                    },
                    cancelacion);
                if (!liberadas.EsCorrecto || liberadas.Valor == 0)
                {
                    break;
                }

                total += liberadas.Valor;
            }
        }

        return total;
    }

    /// <summary>Compara cada saldo con la suma de sus movimientos, de sus reservas activas y de su mercancía en tránsito, por sucursal, y deja el resultado en <c>inv_verificacion</c>.</summary>
    public async Task<IReadOnlyList<ResultadoDeVerificacion>> VerificarSaldosAsync(CancellationToken cancelacion)
    {
        var sucursales = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync("SELECT DISTINCT empresa_id, sucursal_id FROM inv_saldo", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct)),
            cancelacion)).Valor;
        var resultados = new List<ResultadoDeVerificacion>();
        foreach (var (empresa, sucursal) in sucursales)
        {
            var inicio = Utiles.Truncar(reloj.Ahora);
            var resultado = await operacion.EjecutarAsync(
                async ct =>
                {
                    var (revisados, diferencias) = await CompararSaldosAsync(empresa, sucursal, ct);
                    var id = identificadores.Nuevo();
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_verificacion (id, empresa_id, sucursal_id, iniciada_en, terminada_en, saldos_revisados, diferencias, detalle) VALUES (@id, @e, @s, @i, @t, @r, @d, @det)",
                        ct, ("@id", id), ("@e", empresa), ("@s", sucursal), ("@i", inicio), ("@t", Utiles.Truncar(reloj.Ahora)), ("@r", revisados), ("@d", diferencias.Count),
                        ("@det", diferencias.Count == 0 ? null : JsonSerializer.Serialize(diferencias)));
                    return Resultado.Correcto(new ResultadoDeVerificacion(id, sucursal, revisados, diferencias.Count));
                },
                cancelacion);
            resultados.Add(resultado.Valor);
        }

        return resultados;
    }

    /// <summary>La parte de la verificación que solo lee: los saldos de una sucursal que no son la suma de su origen (como mucho cien). Se llama dentro de una transacción.</summary>
    internal async Task<(int Revisados, IReadOnlyList<DiferenciaDeSaldo> Diferencias)> CompararSaldosAsync(Guid empresa, Guid sucursal, CancellationToken ct)
    {
        var revisados = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s", ct, ("@e", empresa), ("@s", sucursal));
        var diferencias = await sql.ListarAsync(
            "SELECT s.concepto_id, s.almacen_id, s.existencia, COALESCE(m.suma, 0), s.reservado, COALESCE(r.suma, 0), s.en_transito, COALESCE(t.suma, 0) FROM inv_saldo s "
            + "LEFT JOIN (SELECT concepto_id, almacen_id, SUM(sentido * cantidad) AS suma FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s GROUP BY concepto_id, almacen_id) m "
            + "ON m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id "
            + "LEFT JOIN (SELECT concepto_id, almacen_id, SUM(cantidad - cantidad_consumida) AS suma FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'activa' GROUP BY concepto_id, almacen_id) r "
            + "ON r.concepto_id = s.concepto_id AND r.almacen_id = s.almacen_id "
            + "LEFT JOIN (SELECT l.concepto_id, t.almacen_destino_id AS almacen_id, SUM(l.cantidad_enviada - l.cantidad_recibida - l.cantidad_danada - l.cantidad_liberada) AS suma "
            + "FROM inv_traspaso_linea l JOIN inv_traspaso t ON t.id = l.traspaso_id WHERE t.empresa_id = @e AND t.sucursal_id = @s GROUP BY l.concepto_id, t.almacen_destino_id) t "
            + "ON t.concepto_id = s.concepto_id AND t.almacen_id = s.almacen_id "
            + "WHERE s.empresa_id = @e AND s.sucursal_id = @s AND (s.existencia <> COALESCE(m.suma, 0) OR s.reservado <> COALESCE(r.suma, 0) OR s.en_transito <> COALESCE(t.suma, 0)) LIMIT 100",
            l => new DiferenciaDeSaldo(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7)),
            ct, ("@e", empresa), ("@s", sucursal));
        return (revisados, diferencias);
    }
}
