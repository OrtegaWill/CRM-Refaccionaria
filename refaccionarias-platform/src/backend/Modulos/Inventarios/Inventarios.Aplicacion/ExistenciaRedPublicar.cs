using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Publica el disponible de cada sucursal para las demás (SPEC-INV-003 §5.3, SC-035 D-T04; IT-452). Corre sin sesión, por sucursal: lee el disponible actual de cada concepto
/// (existencia menos reservado de los almacenes vendibles y activos, sin lo que está en tránsito hacia la sucursal, BR-INV-007; nunca negativo), lo compara con lo último que
/// publicó (<c>inv_existencia_publicada</c>) y publica <c>inv.existencia.publicada</c> con los conceptos que cambiaron, por lotes de como mucho <c>tope</c> conceptos y con
/// <c>fechaCorte</c> igual al momento de la lectura. Nunca publica un evento por movimiento ni uno vacío. El evento y la marca de lo publicado van en la misma transacción.
/// Sin costos (RP-INV-07).
/// </summary>
public sealed class PublicarExistenciaRed(IConexionOperacion operacion, ComandosSql sql, IReloj reloj, RegistroDeCambios registro)
{
    public const string Tarea = "inv.existencia.publicar";

    /// <summary>Tope técnico por omisión de conceptos por evento. Lo fija el coordinador tras medir con 200,000 conceptos (D-T04); no es dato del negocio.</summary>
    public const int ConceptosPorEventoPorOmision = 1000;

    /// <summary>Publica toda sucursal con saldos. Devuelve cuántos eventos publicó.</summary>
    public async Task<int> PublicarAsync(int conceptosPorEvento, CancellationToken cancelacion)
    {
        var sucursales = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync("SELECT DISTINCT empresa_id, sucursal_id FROM inv_saldo", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct)),
            cancelacion)).Valor;
        var eventos = 0;
        foreach (var (empresa, sucursal) in sucursales)
        {
            eventos += await PublicarSucursalAsync(empresa, sucursal, conceptosPorEvento, cancelacion);
        }

        return eventos;
    }

    /// <summary>Publica lo que cambió en una sucursal. Devuelve cuántos eventos publicó (cero si nada cambió).</summary>
    public async Task<int> PublicarSucursalAsync(Guid empresa, Guid sucursal, int conceptosPorEvento, CancellationToken cancelacion)
    {
        var tope = Math.Max(conceptosPorEvento, 1);
        var corte = Utiles.Truncar(reloj.Ahora);
        var cambiados = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await sql.ListarAsync(
                """
                SELECT d.concepto_id, d.disponible FROM (
                  SELECT s.concepto_id, GREATEST(SUM(s.existencia - s.reservado), 0) AS disponible
                    FROM inv_saldo s
                    JOIN inv_almacen a ON a.id = s.almacen_id AND a.empresa_id = s.empresa_id AND a.sucursal_id = s.sucursal_id AND a.tipo = 'vendible' AND a.activo = 1
                   WHERE s.empresa_id = @e AND s.sucursal_id = @s
                   GROUP BY s.concepto_id) d
                LEFT JOIN inv_existencia_publicada p ON p.sucursal_id = @s AND p.concepto_id = d.concepto_id
                WHERE (p.concepto_id IS NULL AND d.disponible > 0) OR (p.concepto_id IS NOT NULL AND p.disponible <> d.disponible)
                ORDER BY d.concepto_id
                """,
                l => new ConceptoPublicado(l.GetGuid(0), Utiles.Cuatro(l.GetDecimal(1))), ct, ("@e", empresa), ("@s", sucursal))),
            cancelacion)).Valor;
        var eventos = 0;
        foreach (var lote in cambiados.Chunk(tope))
        {
            var publicado = await operacion.EjecutarAsync(
                async ct =>
                {
                    await registro.EventoAsync(
                        new Actor(empresa, sucursal, null, null), EventosDeInventarios.ExistenciaPublicada, new CargaExistenciaPublicada(sucursal, corte, lote), ct);
                    var valores = string.Join(", ", lote.Select((_, i) => $"(@e, @s, @c{i}, @d{i}, @f)"));
                    var parametros = new List<(string, object?)> { ("@e", empresa), ("@s", sucursal), ("@f", corte) };
                    for (var i = 0; i < lote.Length; i++)
                    {
                        parametros.Add(($"@c{i}", lote[i].ConceptoId));
                        parametros.Add(($"@d{i}", lote[i].Disponible));
                    }

                    _ = await sql.EjecutarAsync(
                        "INSERT INTO inv_existencia_publicada (empresa_id, sucursal_id, concepto_id, disponible, fecha_corte) VALUES " + valores
                        + " AS n ON DUPLICATE KEY UPDATE disponible = n.disponible, fecha_corte = n.fecha_corte",
                        ct, [.. parametros]);
                    return Resultado.Correcto(lote.Length.ToString(CultureInfo.InvariantCulture));
                },
                cancelacion);
            if (publicado.EsCorrecto)
            {
                eventos++;
            }
        }

        return eventos;
    }
}
