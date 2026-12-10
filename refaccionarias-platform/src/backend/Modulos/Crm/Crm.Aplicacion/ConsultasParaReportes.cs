using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>
/// <see cref="IConsultasSeguimiento"/> sobre las tablas de CRM (SPEC-REP-002 §5.4). Sin sesión: empresa y sucursales llegan como datos y toda consulta las lleva. Solo lectura: sin transacción propia,
/// bitácora ni evento.
/// </summary>
public sealed class ConsultasDeSeguimientoParaReportes(
    ComandosSql sql, ICriteriosDeSegmento terceros, IEnumerable<IComprasDeTerceros> compras, IModulosDeEmpresa modulos, LimitesDeRecorrido limites) : IConsultasSeguimiento
{
    public async Task<IReadOnlyList<OportunidadesDeEtapaParaReporte>> OportunidadesPorEtapaAsync(AlcanceDeIndicadoresDeSeguimiento alcance, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        var filas = new List<(Guid EtapaId, string Moneda, int Oportunidades, decimal Monto)>();
        foreach (var sucursal in alcance.SucursalIds)
        {
            filas.AddRange(await sql.ListarAsync(
                "SELECT etapa_id, moneda, COUNT(*), SUM(monto_estimado) FROM crm_oportunidad WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' GROUP BY etapa_id, moneda",
                l => (l.GetGuid(0), l.GetString(1), Convert.ToInt32(l.GetValue(2)), l.GetDecimal(3)), cancelacion,
                ("@e", alcance.EmpresaId), ("@s", sucursal)));
        }

        var etapas = await ConsultasDeEmbudo.EtapasAbiertasAsync(sql, alcance.EmpresaId, [.. filas.Select(f => f.EtapaId).Distinct()], cancelacion);
        var resultado = new List<OportunidadesDeEtapaParaReporte>();
        foreach (var etapa in etapas)
        {
            var porMoneda = filas.Where(f => f.EtapaId == etapa.Id).GroupBy(f => f.Moneda, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            if (porMoneda.Count == 0)
            {
                resultado.Add(new OportunidadesDeEtapaParaReporte(etapa.Id, etapa.Nombre, etapa.Orden, null, 0, 0m));
                continue;
            }

            resultado.AddRange(porMoneda.Select(g => new OportunidadesDeEtapaParaReporte(etapa.Id, etapa.Nombre, etapa.Orden, g.Key, g.Sum(f => f.Oportunidades), g.Sum(f => f.Monto))));
        }

        return resultado;
    }

    public async Task<Resultado<IReadOnlyList<ClienteSinCompraParaReporte>?>> ClientesSinCompraAsync(AlcanceDeIndicadoresDeSeguimiento alcance, DateOnly hoy, int dias, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        IComprasDeTerceros? fuente = null;
        foreach (var candidata in compras.OrderBy(c => c.Modulo, StringComparer.Ordinal))
        {
            if (await modulos.EstaHabilitadoAsync(alcance.EmpresaId, candidata.Modulo, cancelacion))
            {
                fuente = candidata;
                break;
            }
        }

        if (fuente is null)
        {
            return Resultado.Correcto<IReadOnlyList<ClienteSinCompraParaReporte>?>(null);
        }

        var limite = hoy.AddDays(-dias);
        var cumplen = await RecorridoDeTerceros.RecorrerAsync<ClienteSinCompraParaReporte>(terceros, alcance.EmpresaId, new CriteriosDeTer(null, [ReglasDeProspectos.RolCliente], null), limites, async lote =>
        {
            var ids = lote.Select(t => t.TerceroId).ToList();
            var ultimas = new Dictionary<Guid, CompraDeTercero>();
            foreach (var sucursal in alcance.SucursalIds)
            {
                foreach (var (id, compra) in await fuente.UltimasComprasAsync(new AlcanceDeCompras(alcance.EmpresaId, sucursal), ids, cancelacion))
                {
                    if (!ultimas.TryGetValue(id, out var previa) || compra.Fecha > previa.Fecha)
                    {
                        ultimas[id] = compra;
                    }
                }
            }

            return lote.Where(c => ultimas.TryGetValue(c.TerceroId, out var u) && u.Fecha <= limite)
                .Select(c => (c, new ClienteSinCompraParaReporte(c.TerceroId, c.Nombre, ultimas[c.TerceroId])))
                .ToList();
        }, cancelacion);
        return cumplen.EsCorrecto
            ? Resultado.Correcto<IReadOnlyList<ClienteSinCompraParaReporte>?>(cumplen.Valor)
            : Resultado.Fallo<IReadOnlyList<ClienteSinCompraParaReporte>?>(cumplen.Error!);
    }

    public async Task<IReadOnlyList<ActividadesDeResponsableParaReporte>> ActividadesPorVencerAsync(AlcanceDeIndicadoresDeSeguimiento alcance, DateOnly hoy, int dias, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        var filas = new List<ActividadesDeResponsableParaReporte>();
        foreach (var sucursal in alcance.SucursalIds)
        {
            filas.AddRange(await sql.ListarAsync(
                "SELECT responsable_id, COUNT(*), SUM(fecha_compromiso = @hoy), MIN(fecha_compromiso) FROM crm_tarea WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta' AND fecha_compromiso >= @hoy AND fecha_compromiso <= @fin GROUP BY responsable_id",
                l => new ActividadesDeResponsableParaReporte(l.GetGuid(0), Convert.ToInt32(l.GetValue(1)), Convert.ToInt32(l.GetValue(2)), DateOnly.FromDateTime(l.GetDateTime(3))), cancelacion,
                ("@e", alcance.EmpresaId), ("@s", sucursal), ("@hoy", Utiles.Dia(hoy)), ("@fin", Utiles.Dia(hoy.AddDays(dias)))));
        }

        return [.. filas.GroupBy(f => f.ResponsableId).Select(g => new ActividadesDeResponsableParaReporte(g.Key, g.Sum(f => f.Actividades), g.Sum(f => f.VencenHoy), g.Min(f => f.ProximoVencimiento)))];
    }
}
