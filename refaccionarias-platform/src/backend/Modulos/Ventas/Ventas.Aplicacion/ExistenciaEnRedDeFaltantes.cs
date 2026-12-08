using System.Text.Json.Serialization;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Una sucursal distinta de la de la sesión que dice tener el concepto. <see cref="Cantidad"/> solo existe si INV la entregó (permiso <c>inv.existencia.consultar_red_cantidad</c>); nunca hay precio, costo ni fecha prometida.</summary>
public sealed record SucursalConPiezaParaFaltante(
    Guid SucursalId,
    string Nombre,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Cantidad,
    DateTimeOffset FechaCorte,
    string EstadoDato);

/// <summary>Lo que el faltante de un concepto muestra del resto de la red: «hay» o «no hay» en otra sucursal y de cuándo es el dato (SPEC-INV-003 §5.3, FR-VEN-006).</summary>
public sealed record FaltanteEnRedDeConcepto(Guid ConceptoId, bool HayEnOtraSucursal, IReadOnlyList<SucursalConPiezaParaFaltante> Sucursales);

/// <summary>
/// <see cref="Consultada"/> es falso cuando no se pudo preguntar (INV ausente, deshabilitado o con error): el faltante sigue igual y la pantalla no dice «no hay», porque no lo sabe.
/// </summary>
public sealed record FaltanteEnRed(bool Consultada, IReadOnlyList<FaltanteEnRedDeConcepto> Conceptos)
{
    public static FaltanteEnRed SinDato { get; } = new(false, []);
}

/// <summary>
/// Existencia en otras sucursales para el faltante de VEN (IT-457, FR-VEN-006, SPEC-INV-003 §5.3). Solo lee por <see cref="IExistenciaEnRed"/> (VEN → INV, sin tablas ajenas) y nunca
/// decide ni retrasa la venta: ante cualquier falla de la consulta responde <see cref="FaltanteEnRed.SinDato"/>. La sucursal de la sesión se descarta aunque INV la enviara (defensa de BR-CORE-001/002).
/// </summary>
public sealed class ExistenciaEnRedDeFaltantes(IIntegracionOpcional<IExistenciaEnRed> existenciaEnRed, IContextoOperacion contexto, IPermisos permisos)
{
    public async Task<FaltanteEnRed> ConsultarAsync(IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var ids = conceptoIds.Distinct().ToList();
        if (ids.Count == 0 || contexto.Sesion is not { } sesion)
        {
            return FaltanteEnRed.SinDato;
        }

        try
        {
            // IT-460 (MENOR-3): como la ficha de AUT, la consulta exige inv.existencia.consultar; sin él no se llama a INV y el faltante sigue sin dato de red.
            if (!await permisos.TieneAsync(PermisosDeInventarios.ExistenciaConsultar, cancelacion))
            {
                return FaltanteEnRed.SinDato;
            }

            if (await existenciaEnRed.ObtenerAsync(cancelacion) is not { } contrato)
            {
                return FaltanteEnRed.SinDato;
            }

            var red = await contrato.ConsultarAsync(ids, cancelacion);
            var conceptos = red.Where(c => ids.Contains(c.ConceptoId)).Select(c =>
            {
                var conPieza = c.Sucursales
                    .Where(s => s.HayExistencia && s.SucursalId != sesion.SucursalId)
                    .Select(s => new SucursalConPiezaParaFaltante(s.SucursalId, s.Nombre, s.Disponible, s.FechaCorte, s.EstadoDato))
                    .ToList();
                return new FaltanteEnRedDeConcepto(c.ConceptoId, conPieza.Count > 0, conPieza);
            }).ToList();
            return new FaltanteEnRed(true, conceptos);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return FaltanteEnRed.SinDato;
        }
    }
}
