using System.Text.Json.Serialization;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>Lo que una sucursal de la red dice tener de un concepto, como lo muestra la ficha (SPEC-INV-003 §5.3). Sin precio ni costo (RP-INV-07).</summary>
public sealed record SucursalEnRedDeFichaDto(
    Guid SucursalId, string Nombre, bool HayExistencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Disponible,
    DateTimeOffset FechaCorte, int AntiguedadMin, string EstadoDato);

/// <summary>Existencia de otras sucursales del concepto de la ficha: hay o no hay, con el corte más viejo de los que informan y el detalle por sucursal.</summary>
public sealed record ExistenciaEnRedDeFichaDto(
    bool HayEnOtrasSucursales,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? FechaCorte,
    IReadOnlyList<SucursalEnRedDeFichaDto> Sucursales);

/// <summary>Resumen para una alternativa: hay o no hay en otras sucursales y desde cuándo se sabe.</summary>
public sealed record ExistenciaEnRedResumenDto(
    bool HayEnOtrasSucursales,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? FechaCorte);

/// <summary>Existencia en otras sucursales para la ficha. Nulo si no se conoce: sin permiso, sin INV, INV deshabilitado o una consulta que falla.</summary>
public interface IExistenciaEnRedDeFicha
{
    Task<IReadOnlyDictionary<Guid, ExistenciaEnRedDeFichaDto>?> ConsultarAsync(SesionActual sesion, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion);
}

/// <summary>
/// La ficha de parte muestra si otras sucursales de la empresa tienen el concepto (SPEC-INV-003 §5.3, FR-INV-016; SPEC-AUT-001 §5.1; BR-AUT-006). Pide una sola vez a
/// <see cref="IExistenciaEnRed"/> de INV y nunca lee sus tablas. Exige <c>inv.existencia.consultar</c>; la cantidad exacta solo con <c>inv.existencia.consultar_red_cantidad</c>
/// (SC-035); nunca precio, costo ni tiempo de entrega; nunca la sucursal propia como «red». Cualquier falla (sin permiso, sin INV, INV deshabilitado, excepción) devuelve nulo:
/// la ficha responde igual y omite el campo (columna «Si falta» de la matriz de arquitectura-modular).
/// </summary>
public sealed class ExistenciaEnRedDeFicha(IPermisos permisos, IIntegracionOpcional<IExistenciaEnRed> inventario) : IExistenciaEnRedDeFicha
{
    public const string PermisoDeCantidad = "inv.existencia.consultar_red_cantidad";

    public async Task<IReadOnlyDictionary<Guid, ExistenciaEnRedDeFichaDto>?> ConsultarAsync(SesionActual sesion, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(conceptoIds);
        try
        {
            if (!await permisos.TieneAsync(PermisosDeLectura.ExistenciaConsultar, cancelacion) || await inventario.ObtenerAsync(cancelacion) is not { } red)
            {
                return null;
            }

            var veCantidad = await permisos.TieneAsync(PermisoDeCantidad, cancelacion);
            var datos = await red.ConsultarAsync(conceptoIds, cancelacion);
            var resultado = new Dictionary<Guid, ExistenciaEnRedDeFichaDto>();
            foreach (var concepto in datos)
            {
                // La propia sucursal no es «red» (SPEC-INV-003 §5.3): el contrato ya la excluye y AUT lo vuelve a garantizar.
                var otras = concepto.Sucursales.Where(s => s.SucursalId != sesion.SucursalId)
                    .Select(s => new SucursalEnRedDeFichaDto(s.SucursalId, s.Nombre, s.HayExistencia, veCantidad ? s.Disponible : null, s.FechaCorte, s.AntiguedadMin, s.EstadoDato))
                    .ToList();
                resultado[concepto.ConceptoId] = new ExistenciaEnRedDeFichaDto(otras.Exists(s => s.HayExistencia), otras.Count == 0 ? null : otras.Min(s => s.FechaCorte), otras);
            }

            return resultado;
        }
#pragma warning disable CA1031 // La existencia en red es complementaria: si INV falla, la ficha sigue sin ella (degradación).
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
