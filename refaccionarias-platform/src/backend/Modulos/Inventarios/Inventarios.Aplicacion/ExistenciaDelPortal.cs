using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Una sucursal con dato de saldo para el concepto. <c>Disponible</c> es nulo sin <c>inv.existencia.consultar_red_cantidad</c> con alcance de empresa (DEC-243).</summary>
public sealed record SucursalConExistenciaDelPortal(Guid SucursalId, string Nombre, decimal? Disponible, bool HayExistencia, DateTimeOffset ActualizadoEn);

/// <summary>Un concepto con su existencia por sucursal.</summary>
public sealed record ConceptoConExistenciaDelPortal(Guid ConceptoId, string Codigo, string Nombre, IReadOnlyList<SucursalConExistenciaDelPortal> Sucursales);

/// <summary>La respuesta: la página de conceptos y, aparte, la frescura de cada sucursal visible (SPEC-SYN-003 §6, NFR-SIN-03; IT-761). Misma forma que <see cref="PaginaDeDatos{T}"/> más <c>frescura</c>.</summary>
public sealed record ExistenciaEnRedDelPortal(
    IReadOnlyList<ConceptoConExistenciaDelPortal> Datos, int Pagina, int Tamano, int Total, IReadOnlyList<FrescuraDeSucursalDto> Frescura);

/// <summary>
/// Existencia en red vista desde el portal central (SPEC-SYN-003 §6 y §7.4; SPEC-INV-003 §5.3, FR-INV-016; IT-741). Solo lectura sobre las copias de <c>inv_saldo</c> que el central
/// recibe. <c>disponible</c> = existencia menos reservado de los almacenes vendibles y activos, sin lo que está en tránsito y nunca negativo (la fórmula de <see cref="PublicarExistenciaRed"/>,
/// BR-INV-007). La empresa y la sucursal se cruzan con el alcance de la sesión (<see cref="IPermisosDelPortal"/>): lo ajeno es 404, lo visible sin el permiso es 403. Una sola consulta de
/// saldos para todos los conceptos. Nunca costos. Trae <c>frescura</c> de las sucursales visibles (contrato <see cref="IFrescuraDeSucursales"/>; IT-761). La sucursal sin saldo para el concepto no aparece: sin dato no es cero.
/// </summary>
public sealed class ExistenciaDelPortal(ComandosSql sql, IConceptos conceptos, IPermisosDelPortal permisos, IFrescuraDeSucursales frescuras)
{
    public const int TopeDeBusqueda = 50;

    private static ErrorRegla SinPermiso { get; } = new(RespuestasApi.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal.");

    public async Task<Resultado<ExistenciaEnRedDelPortal>> ConsultarAsync(
        SesionDePortal sesion, Guid? empresaId, Guid? sucursalId, Guid? conceptoId, string? q, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(pagina);
        var texto = q?.Trim();
        if (conceptoId is null && (texto is null || texto.Length < 2))
        {
            return Fallo(ErroresInventarios.DatoInvalido("q", "Indique un concepto o un texto de dos caracteres o más."));
        }

        if ((empresaId ?? sesion.EmpresaId) is not { } empresa)
        {
            return Fallo(ErroresInventarios.DatoInvalido("empresaId", "Es obligatoria."));
        }

        var deEmpresa = await permisos.EnEmpresaAsync(sesion, empresa, PermisosDeInventarios.ExistenciaConsultar, cancelacion);
        if (deEmpresa.Acceso == AccesoDelPortal.NoExiste)
        {
            return Fallo(ErroresInventarios.NoExiste());
        }

        var visibles = new List<(Guid Id, string Nombre)>();
        if (sucursalId is { } pedida)
        {
            var alcance = await permisos.EnSucursalAsync(sesion, pedida, PermisosDeInventarios.ExistenciaConsultar, cancelacion);
            if (alcance.Acceso == AccesoDelPortal.NoExiste || alcance.EmpresaId != empresa)
            {
                return Fallo(ErroresInventarios.NoExiste());
            }

            if (alcance.Acceso != AccesoDelPortal.Permitido)
            {
                return Fallo(SinPermiso);
            }

            visibles.Add((pedida, alcance.NombreDeSucursal ?? string.Empty));
        }
        else
        {
            foreach (var id in sesion.SucursalesPermitidas.Distinct())
            {
                var alcance = await permisos.EnSucursalAsync(sesion, id, PermisosDeInventarios.ExistenciaConsultar, cancelacion);
                if (alcance.Acceso == AccesoDelPortal.Permitido && alcance.EmpresaId == empresa)
                {
                    visibles.Add((id, alcance.NombreDeSucursal ?? string.Empty));
                }
            }
        }

        if (visibles.Count == 0)
        {
            return Fallo(SinPermiso);
        }

        var veCantidad = (await permisos.EnEmpresaAsync(sesion, empresa, PermisosDeInventarios.ExistenciaConsultarRedCantidad, cancelacion)).Acceso == AccesoDelPortal.Permitido;
        var frescura = await frescuras.ConsultarAsync(empresa, [.. visibles.Select(v => v.Id)], cancelacion);
        IReadOnlyCollection<Guid> ids = conceptoId is { } uno ? [uno] : await conceptos.BuscarIdsPorTextoAsync(empresa, texto!, TopeDeBusqueda, cancelacion);
        var resumenes = ids.Count == 0 ? new Dictionary<Guid, ConceptoResumen>() : (await conceptos.ObtenerVariosAsync(empresa, ids, cancelacion)).ToDictionary(p => p.Key, p => p.Value);
        if (resumenes.Count == 0)
        {
            return Resultado.Correcto(new ExistenciaEnRedDelPortal([], pagina.Pagina, pagina.Tamano, 0, frescura));
        }

        List<(string, object?)> pars = [("@e", empresa)];
        pars.AddRange(visibles.Select((v, i) => ($"@s{i}", (object?)v.Id)));
        pars.AddRange(resumenes.Keys.Select((c, i) => ($"@c{i}", (object?)c)));
        var filas = await sql.ListarAsync(
            "SELECT s.concepto_id, s.sucursal_id, GREATEST(SUM(s.existencia - s.reservado), 0), MAX(s.actualizado_en) FROM inv_saldo s "
            + "JOIN inv_almacen a ON a.id = s.almacen_id AND a.empresa_id = s.empresa_id AND a.sucursal_id = s.sucursal_id AND a.tipo = 'vendible' AND a.activo = 1 "
            + "WHERE s.empresa_id = @e AND s.sucursal_id IN (" + string.Join(", ", visibles.Select((_, i) => $"@s{i}")) + ") AND s.concepto_id IN ("
            + string.Join(", ", resumenes.Keys.Select((_, i) => $"@c{i}")) + ") GROUP BY s.concepto_id, s.sucursal_id",
            l => (Concepto: l.GetGuid(0), Sucursal: l.GetGuid(1), Disponible: Utiles.Cuatro(l.GetDecimal(2)), Fecha: ComandosSql.Fecha(l, 3)), cancelacion, [.. pars]);

        var nombres = visibles.ToDictionary(v => v.Id, v => v.Nombre);
        var completos = filas
            .GroupBy(f => f.Concepto)
            .Select(g => new ConceptoConExistenciaDelPortal(
                g.Key,
                resumenes[g.Key].Codigo,
                resumenes[g.Key].Nombre,
                [.. g.OrderBy(f => nombres[f.Sucursal], StringComparer.Ordinal).ThenBy(f => f.Sucursal)
                    .Select(f => new SucursalConExistenciaDelPortal(f.Sucursal, nombres[f.Sucursal], veCantidad ? f.Disponible : null, f.Disponible > 0, f.Fecha))]))
            .OrderBy(c => c.Codigo, StringComparer.Ordinal).ThenBy(c => c.ConceptoId)
            .ToList();
        return Resultado.Correcto(new ExistenciaEnRedDelPortal([.. completos.Skip(pagina.Saltar).Take(pagina.Tamano)], pagina.Pagina, pagina.Tamano, completos.Count, frescura));
    }

    private static Resultado<ExistenciaEnRedDelPortal> Fallo(ErrorRegla error) => Resultado.Fallo<ExistenciaEnRedDelPortal>(error);
}
