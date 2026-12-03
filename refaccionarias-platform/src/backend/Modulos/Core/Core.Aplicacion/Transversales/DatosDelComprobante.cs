using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IDatosDelComprobante"/> con la razón social y el identificador fiscal de la empresa y el código y nombre de la sucursal de la sesión. No hay dirección: no se captura.</summary>
public sealed class ServicioDeDatosDelComprobante(ComandosSql sql, IContextoOperacion contexto) : IDatosDelComprobante
{
    public async Task<DatosDelComprobante> ObtenerAsync(CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT e.razon_social, e.identificador_fiscal, s.codigo, s.nombre FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s AND s.empresa_id = @e AND e.id = @e",
            l => (Razon: l.GetString(0), Fiscal: l.GetString(1), Codigo: l.GetString(2), Nombre: l.GetString(3)), cancelacion, ("@s", sesion.SucursalId), ("@e", sesion.EmpresaId));
        return filas is [var f]
            ? new DatosDelComprobante(new EmpresaDelComprobante(f.Razon, f.Fiscal, null), new SucursalDelComprobante(f.Codigo, f.Nombre, null))
            : new DatosDelComprobante(null, null);
    }
}
