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
/// Nunca editan un movimiento: una diferencia se registra en <c>inv_verificacion</c> y la corrige quien tiene el permiso de recalcular (<see cref="RecalcularSaldos"/>).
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

    /// <summary>Verifica toda sucursal con saldos o con movimientos y deja el resultado en <c>inv_verificacion</c>.</summary>
    public async Task<IReadOnlyList<ResultadoDeVerificacion>> VerificarSaldosAsync(CancellationToken cancelacion)
    {
        var sucursales = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                "SELECT DISTINCT empresa_id, sucursal_id FROM inv_saldo UNION SELECT DISTINCT empresa_id, sucursal_id FROM inv_movimiento",
                l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct)),
            cancelacion)).Valor;
        var resultados = new List<ResultadoDeVerificacion>();
        foreach (var (empresa, sucursal) in sucursales)
        {
            var resultado = await operacion.EjecutarAsync(async ct => Resultado.Correcto(await VerificarSucursalAsync(empresa, sucursal, ct)), cancelacion);
            resultados.Add(resultado.Valor);
        }

        return resultados;
    }

    /// <summary>Compara una sucursal y guarda la fila: <c>diferencias</c> es el total real y <c>detalle</c>, como mucho cien. Se llama dentro de una transacción.</summary>
    internal async Task<ResultadoDeVerificacion> VerificarSucursalAsync(Guid empresa, Guid sucursal, CancellationToken ct)
    {
        var inicio = Utiles.Truncar(reloj.Ahora);
        var (revisados, total, diferencias) = await CompararSaldosAsync(empresa, sucursal, false, ct);
        var id = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            "INSERT INTO inv_verificacion (id, empresa_id, sucursal_id, iniciada_en, terminada_en, saldos_revisados, diferencias, detalle) VALUES (@id, @e, @s, @i, @t, @r, @d, @det)",
            ct, ("@id", id), ("@e", empresa), ("@s", sucursal), ("@i", inicio), ("@t", Utiles.Truncar(reloj.Ahora)), ("@r", revisados), ("@d", total),
            ("@det", total == 0 ? null : JsonSerializer.Serialize(diferencias)));
        return new ResultadoDeVerificacion(id, sucursal, revisados, total);
    }

    /// <summary>
    /// La parte de la verificación que solo lee: los pares producto y almacén de una sucursal cuyo saldo no es la suma de su origen. Un par con suma distinta de cero
    /// y sin fila de saldo también lo es, salvo que se pida <paramref name="soloConSaldo"/>. Devuelve el total y como mucho cien. Se llama dentro de una transacción.
    /// </summary>
    internal async Task<(int Revisados, int Total, IReadOnlyList<DiferenciaDeSaldo> Diferencias)> CompararSaldosAsync(Guid empresa, Guid sucursal, bool soloConSaldo, CancellationToken ct)
    {
        var revisados = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s", ct, ("@e", empresa), ("@s", sucursal));
        var filas = await sql.ListarAsync(
            """
            SELECT u.concepto_id, u.almacen_id, SUM(u.existencia), SUM(u.movimientos), SUM(u.reservado), SUM(u.reservas), SUM(u.transito), SUM(u.traspasos), COUNT(*) OVER ()
            FROM (
              SELECT concepto_id, almacen_id, existencia, 0 AS movimientos, reservado, 0 AS reservas, en_transito AS transito, 0 AS traspasos, 1 AS con_saldo
                FROM inv_saldo WHERE empresa_id = @e AND sucursal_id = @s
              UNION ALL
              SELECT concepto_id, almacen_id, 0, SUM(sentido * cantidad), 0, 0, 0, 0, 0
                FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s GROUP BY concepto_id, almacen_id
              UNION ALL
              SELECT concepto_id, almacen_id, 0, 0, 0, SUM(cantidad - cantidad_consumida), 0, 0, 0
                FROM inv_reserva WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'activa' GROUP BY concepto_id, almacen_id
              UNION ALL
              SELECT l.concepto_id, t.almacen_destino_id, 0, 0, 0, 0, 0, SUM(l.cantidad_enviada - l.cantidad_recibida - l.cantidad_danada - l.cantidad_liberada), 0
                FROM inv_traspaso_linea l JOIN inv_traspaso t ON t.id = l.traspaso_id WHERE t.empresa_id = @e AND t.sucursal_id = @s AND t.sucursal_destino_id IS NULL GROUP BY l.concepto_id, t.almacen_destino_id
            ) u
            GROUP BY u.concepto_id, u.almacen_id
            HAVING (@solo = 0 OR MAX(u.con_saldo) = 1)
              AND (SUM(u.existencia) <> SUM(u.movimientos) OR SUM(u.reservado) <> SUM(u.reservas) OR SUM(u.transito) <> SUM(u.traspasos))
            ORDER BY u.concepto_id, u.almacen_id LIMIT 100
            """,
            l => (
                Diferencia: new DiferenciaDeSaldo(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetDecimal(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), l.GetDecimal(7)),
                Total: Convert.ToInt32(l.GetValue(8), System.Globalization.CultureInfo.InvariantCulture)),
            ct, ("@e", empresa), ("@s", sucursal), ("@solo", soloConSaldo ? 1 : 0));
        return (revisados, filas.Count == 0 ? 0 : filas[0].Total, [.. filas.Select(f => f.Diferencia)]);
    }
}
