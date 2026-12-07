using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>
/// Comprobaciones de los datos de FIN después de migrar o restaurar (PI-PLA-06 y 07): saldos contra su libro (BR-FIN-004), referencias huérfanas y folios de
/// abono. Solo lee: usa la misma comparación que la tarea diaria, sin escribir en <c>fin_verificacion</c>.
/// </summary>
public sealed class VerificacionDeDatosDeFinanzas(IConexionOperacion operacion, ComandosSql sql, TareasDeFinanzas tareas, ISeriesParaVerificacion series) : IVerificacionDeDatos
{
    private static readonly RelacionInterna[] Relaciones =
    [
        new("fin_abono", "saldo_favor_id", "fin_saldo_favor"),
        new("fin_abono_aplicacion", "documento_cobrar_id", "fin_documento_cobrar"),
        new("fin_abono_aplicacion", "compensa_a_id", "fin_abono_aplicacion"),
        new("fin_devolucion_de_abono", "documento_cobrar_id", "fin_documento_cobrar"),
        new("fin_saldo_favor_aplicacion", "saldo_favor_id", "fin_saldo_favor"),
        new("fin_saldo_favor_aplicacion", "compensa_a_id", "fin_saldo_favor_aplicacion"),
        new("fin_saldo_inicial_partida", "carga_id", "fin_saldo_inicial_carga"),
        new("fin_saldo_inicial_partida", "documento_cobrar_id", "fin_documento_cobrar"),
        new("fin_saldo_inicial_partida", "saldo_favor_id", "fin_saldo_favor"),
        new("fin_saldo_inicial_reversa_operacion", "carga_id", "fin_saldo_inicial_carga"),
        new("fin_pago_proveedor_aplicacion", "documento_pagar_id", "fin_documento_pagar"),
        new("fin_pago_proveedor_aplicacion", "compensa_a_id", "fin_pago_proveedor_aplicacion"),
        new("fin_saldo_favor_proveedor_aplicacion", "saldo_favor_id", "fin_saldo_favor_proveedor"),
        new("fin_saldo_favor_proveedor_aplicacion", "documento_pagar_id", "fin_documento_pagar"),
        new("fin_saldo_favor_proveedor_aplicacion", "compensa_a_id", "fin_saldo_favor_proveedor_aplicacion"),
    ];

    public string Modulo => "fin";

    public async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var resultados = new List<ComprobacionDeDatos> { await SaldosAsync(ct) };
                resultados.AddRange(await ReferenciasHuerfanas.ComprobarAsync(sql, Modulo, Relaciones, ct));
                resultados.Add(await FoliosAsync(await series.ListarAsync(ct), ct));
                return Resultado.Correcto<IReadOnlyList<ComprobacionDeDatos>>(resultados);
            },
            cancelacion)).Valor;

    private async Task<ComprobacionDeDatos> SaldosAsync(CancellationToken ct)
    {
        var empresas = await sql.ListarAsync("SELECT empresa_id FROM fin_documento_cobrar UNION SELECT empresa_id FROM fin_saldo_favor UNION SELECT empresa_id FROM fin_documento_pagar UNION SELECT empresa_id FROM fin_saldo_favor_proveedor", l => l.GetGuid(0), ct);
        long revisados = 0;
        var diferencias = new List<DiferenciaDeCobranza>();
        foreach (var empresa in empresas)
        {
            var comparados = await tareas.CompararSaldosAsync(empresa, ct);
            revisados += comparados.Revisados;
            diferencias.AddRange(comparados.Diferencias);
        }

        return new ComprobacionDeDatos(
            "fin.saldos", revisados, diferencias.Count, [.. diferencias.Take(ReferenciasHuerfanas.Muestras).Select(d => $"{d.Tipo} {d.Id}")]);
    }

    /// <summary>Folios de abono repetidos en una sucursal, sin serie, o que la serie volvería a entregar (BR-CORE-006).</summary>
    private async Task<ComprobacionDeDatos> FoliosAsync(IReadOnlyList<SerieParaVerificacion> guardadas, CancellationToken ct)
    {
        const string Tipo = Abonos.TipoDeFolio;
        var revisados = await sql.ContarAsync("SELECT COUNT(*) FROM fin_abono", ct);
        var malos = new List<string>(await sql.ListarAsync(
            "SELECT MIN(folio) FROM fin_abono GROUP BY sucursal_id, folio_serie, folio_numero HAVING COUNT(*) > 1 LIMIT 100", l => "repetido " + l.GetString(0), ct));
        var sucursales = await sql.ListarAsync("SELECT DISTINCT sucursal_id FROM fin_abono", l => l.GetGuid(0), ct);
        foreach (var sucursal in sucursales)
        {
            if (guardadas.FirstOrDefault(s => s.SucursalId == sucursal && s.TipoDocumento == Tipo) is not { } serie)
            {
                malos.Add($"sin serie {Tipo} en la sucursal {sucursal}");
                continue;
            }

            malos.AddRange(await sql.ListarAsync(
                "SELECT folio FROM fin_abono WHERE sucursal_id = @s AND folio_serie = @p AND folio_numero >= @sig LIMIT 100",
                l => "adelante de la serie " + l.GetString(0), ct, ("@s", sucursal), ("@p", serie.Prefijo), ("@sig", serie.Siguiente)));
        }

        return new ComprobacionDeDatos("fin.folios.fin_abono", revisados, malos.Count, [.. malos.Take(ReferenciasHuerfanas.Muestras)]);
    }
}
