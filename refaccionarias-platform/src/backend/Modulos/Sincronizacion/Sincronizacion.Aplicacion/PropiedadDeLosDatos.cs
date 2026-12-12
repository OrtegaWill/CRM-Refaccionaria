using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Escritura cerrada (SPEC-SYN-002 §5 y §8.6 paso 2; IT-511, D-503-2): el central administra los datos de empresa mientras haya un enlace
/// vigente (no revocado) de la empresa. Con «adoptar» la sucursal cierra la edición antes de tomar la línea base (paso 2 antes del 3) y
/// sigue cerrada después de pasar la propiedad (paso 6); revocar el enlace antes del paso 6 la reabre. Con «nueva» la sucursal nunca fue
/// dueña. Lee en la transacción de la operación si hay una.
/// </summary>
public sealed class PropiedadDeLosDatos(IConexionOperacion operacion) : IPropiedadDeLosDatos
{
    public async Task<bool> LoAdministraElCentralAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var resultado = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ContarAsync(
                "SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND empresa_id = @e", ct, ("@e", empresaId))),
            cancelacion);
        return resultado.Valor > 0;
    }
}
