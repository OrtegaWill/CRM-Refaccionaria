using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Implementación de <see cref="IAlmacenes"/>: lectura sin bloqueo de <c>inv_almacen</c> con la empresa y la sucursal de la sesión.</summary>
public sealed class ContratoDeAlmacenes(IContextoOperacion contexto, ComandosSql sql) : IAlmacenes
{
    public async Task<AlmacenConsultado?> ObtenerAsync(Guid almacenId, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        return await sql.PrimeroAsync(
            "SELECT id, activo, tipo FROM inv_almacen WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            l => new AlmacenConsultado(l.GetGuid(0), l.GetBoolean(1), l.GetString(2) == "vendible"), cancelacion,
            ("@id", almacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
    }

    public Task<Guid?> UnicoVendibleAsync(CancellationToken cancelacion) => UnicoDeTipoAsync("vendible", cancelacion);

    public Task<Guid?> UnicoNoVendibleAsync(CancellationToken cancelacion) => UnicoDeTipoAsync("no_vendible", cancelacion);

    private async Task<Guid?> UnicoDeTipoAsync(string tipo, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var ids = await sql.ListarAsync(
            "SELECT id FROM inv_almacen WHERE empresa_id = @e AND sucursal_id = @s AND activo = 1 AND tipo = @t LIMIT 2", l => l.GetGuid(0), cancelacion,
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@t", tipo));
        return ids.Count == 1 ? ids[0] : null;
    }
}
