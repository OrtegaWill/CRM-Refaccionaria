using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Implementa <see cref="IFormasDePago"/> sobre <c>core_forma_pago</c>. Si la empresa y la plataforma tienen la misma clave, gana la de la empresa.</summary>
public sealed class ConsultaDeFormasDePago(ComandosSql sql) : IFormasDePago
{
    private const string Columnas = "clave, descripcion, tipo, requiere_referencia, activo";

    private static FormaDePagoInfo Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetString(0), l.GetString(1), l.IsDBNull(2) ? FormaDePagoInfo.TipoOtro : l.GetString(2), l.GetBoolean(3), l.GetBoolean(4));

    public async Task<FormaDePagoInfo?> ObtenerAsync(Guid empresaId, string clave, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            $"SELECT {Columnas} FROM core_forma_pago WHERE clave = @c AND (empresa_id IS NULL OR empresa_id = @e) ORDER BY empresa_id IS NULL LIMIT 1", Mapa, cancelacion, ("@c", clave), ("@e", empresaId)))
        .SingleOrDefault();

    public async Task<string?> ClaveDeEfectivoAsync(Guid empresaId, CancellationToken cancelacion) =>
        (await sql.ListarAsync(
            "SELECT f.clave FROM core_forma_pago f WHERE f.tipo = 'efectivo' AND (f.empresa_id = @e OR (f.empresa_id IS NULL AND NOT EXISTS "
            + "(SELECT 1 FROM core_forma_pago x WHERE x.empresa_id = @e AND x.clave = f.clave))) ORDER BY f.activo DESC, f.clave LIMIT 1", l => l.GetString(0), cancelacion, ("@e", empresaId)))
        .SingleOrDefault();
}
