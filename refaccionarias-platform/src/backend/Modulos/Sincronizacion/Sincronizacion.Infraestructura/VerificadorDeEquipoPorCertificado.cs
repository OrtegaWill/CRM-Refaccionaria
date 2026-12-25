using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Infraestructura;

/// <summary>
/// Implementa el puerto de CORE que identifica el equipo por la huella del certificado de la conexión TLS (ADR-018, decisiones 4 y 5). Primero
/// la PC no revocada con esa huella; si no hay, una revocada da <c>revocada</c>; si no hay ninguna, <c>no-reconocida</c>. Un certificado de
/// otra sucursal no está en esta base: <c>no-reconocida</c> (CA-314-10). Consulta la base en cada llamada, sin caché.
/// </summary>
internal sealed class VerificadorDeEquipoPorCertificado(IRepositorioDispositivos dispositivos) : IVerificadorDeEquipoPorCertificado
{
    public async Task<ResultadoDeEquipo> VerificarAsync(HuellaDeConexion huella, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(huella);
        if (HuellaDeEquipo.Crear(huella.Bytes) is not { } deEquipo || await dispositivos.BuscarPorHuellaAsync(deEquipo, cancelacion) is not { } pc)
        {
            return ResultadoDeEquipo.Rechazado(MotivosDeDispositivo.NoReconocida);
        }

        return pc.Estado switch
        {
            EstadoDePc.Activa => ResultadoDeEquipo.Activo(new DispositivoVerificado(pc.Id, pc.SucursalId, EstadoDeDispositivo.Activo)),
            EstadoDePc.Suspendida => ResultadoDeEquipo.Rechazado(MotivosDeDispositivo.Suspendida, new PcConocida(pc.Id, pc.SucursalId)),
            EstadoDePc.Revocada => ResultadoDeEquipo.Rechazado(MotivosDeDispositivo.Revocada, new PcConocida(pc.Id, pc.SucursalId)),
            _ => ResultadoDeEquipo.Rechazado(MotivosDeDispositivo.NoReconocida),
        };
    }
}
