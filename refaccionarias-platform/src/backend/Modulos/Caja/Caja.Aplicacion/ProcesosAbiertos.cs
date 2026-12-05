using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>
/// <see cref="IProcesosAbiertos"/> de POS (SPEC-CORE-002 §6.4, BR-CORE-008; arquitectura-modular §6; IT-232, CM-1): con turnos de caja abiertos POS no se deshabilita.
/// Deshabilitar es de la empresa: se cuentan todas sus sucursales. Solo lectura.
/// </summary>
public sealed class ProcesosDeCajaAbiertos(ComandosSql sql) : IProcesosAbiertos
{
    public string Modulo => DeclaracionCaja.Codigo;

    public async Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var turnos = await sql.ContarAsync("SELECT COUNT(*) FROM pos_turno WHERE empresa_id = @e AND estado = 'abierto'", cancelacion, ("@e", empresaId));
        return turnos > 0 ? [$"{turnos} turno(s) de caja abierto(s)."] : [];
    }
}
