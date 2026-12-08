using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;

namespace Plataforma.Crm.Aplicacion;

/// <summary>Lo de una moneda dentro de una etapa. Nunca se suman monedas distintas ni se convierten (SPEC-CRM-002 §6 punto 5). <c>Ponderado</c> es una estimación: Σ monto × probabilidad ÷ 100, sin redondear (redondeo: pendiente de dato).</summary>
public sealed record TotalDeEmbudoDto(string Moneda, int Oportunidades, decimal MontoEstimado, decimal Ponderado);

public sealed record EtapaDeEmbudoDto(EtapaResumenDto Etapa, int Orden, IReadOnlyList<TotalDeEmbudoDto> Totales);

public sealed record EmbudoDto(IReadOnlyList<EtapaDeEmbudoDto> Etapas, string RotuloDelPonderado);

internal sealed record FilaDeEmbudo(Guid EtapaId, string Moneda, int Oportunidades, decimal Monto, decimal MontoPorProbabilidad);

/// <summary>Las oportunidades abiertas agrupadas por etapa y moneda, de la empresa y la sucursal de la sesión; sin ver todas, solo las que la persona tiene a cargo (T-09).</summary>
internal static class ConsultasDeEmbudo
{
    public static Task<IReadOnlyList<FilaDeEmbudo>> AbiertasPorEtapaAsync(ComandosSql sql, SesionActual sesion, bool verTodas, CancellationToken cancelacion) =>
        sql.ListarAsync(
            "SELECT etapa_id, moneda, COUNT(*), SUM(monto_estimado), SUM(monto_estimado * probabilidad) FROM crm_oportunidad WHERE empresa_id = @e AND sucursal_id = @s AND estado = 'abierta'"
            + (verTodas ? string.Empty : " AND responsable_id = @u") + " GROUP BY etapa_id, moneda",
            l => new FilaDeEmbudo(l.GetGuid(0), l.GetString(1), Convert.ToInt32(l.GetValue(2)), l.GetDecimal(3), l.GetDecimal(4)), cancelacion,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId));

    /// <summary>Las etapas de tipo abierta que se muestran: las activas y las desactivadas que aún tienen oportunidades abiertas; por <c>orden</c> e <c>id</c>.</summary>
    public static async Task<IReadOnlyList<FilaDeEtapa>> EtapasAbiertasAsync(ComandosSql sql, Guid empresaId, IReadOnlyCollection<Guid> conOportunidades, CancellationToken cancelacion)
    {
        var etapas = await sql.ListarAsync(
            $"SELECT {LectorDeEtapas.Columnas} FROM crm_etapa WHERE empresa_id = @e AND tipo = 'abierta' AND activa = 1 ORDER BY orden, id", LectorDeEtapas.Leer, cancelacion, ("@e", empresaId));
        var faltan = conOportunidades.Except(etapas.Select(x => x.Id)).ToList();
        var inactivas = await LectorDeEtapas.PorIdsAsync(sql, empresaId, faltan, cancelacion);
        return [.. etapas.Concat(inactivas.Values.Where(x => x.Tipo == "abierta")).OrderBy(x => x.Orden).ThenBy(x => x.Id)];
    }
}

/// <summary>
/// Embudo (SPEC-CRM-002 §5 y §6 punto 5; FR-CRM-011; AC-CRM-06): por etapa abierta y por moneda, cuántas oportunidades abiertas, su monto estimado y, aparte, el ponderado rotulado como estimación.
/// Las cerradas no entran. Empresa y sucursal de la sesión; sin <c>consultar_todas</c>, solo lo que se tiene a cargo (filtrado en el SQL). Lectura: sin bitácora ni evento.
/// </summary>
public sealed class ConsultarEmbudo(ComandosSql sql, IPermisos permisos, ApoyoDeSeguimiento apoyo)
{
    public const string Rotulo = "Estimación: monto estimado de cada oportunidad por su probabilidad. No es un ingreso comprometido.";

    public async Task<Resultado<EmbudoDto>> EjecutarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var verTodas = await apoyo.PuedeVerTodasAsync(cancelacion);
        if (!verTodas && !await permisos.TieneAsync(PermisosDeCrm.OportunidadAdministrar, cancelacion))
        {
            return Resultado.Fallo<EmbudoDto>(ErroresCrm.PermisoDenegado());
        }

        var filas = await ConsultasDeEmbudo.AbiertasPorEtapaAsync(sql, sesion, verTodas, cancelacion);
        var etapas = await ConsultasDeEmbudo.EtapasAbiertasAsync(sql, sesion.EmpresaId, [.. filas.Select(f => f.EtapaId).Distinct()], cancelacion);
        return Resultado.Correcto(new EmbudoDto(
            [
                .. etapas.Select(e => new EtapaDeEmbudoDto(
                    new EtapaResumenDto(e.Id, e.Nombre, e.Tipo), e.Orden,
                    [.. filas.Where(f => f.EtapaId == e.Id).OrderBy(f => f.Moneda, StringComparer.Ordinal).Select(f => new TotalDeEmbudoDto(f.Moneda, f.Oportunidades, f.Monto, f.MontoPorProbabilidad / 100m))])),
            ],
            Rotulo));
    }
}
