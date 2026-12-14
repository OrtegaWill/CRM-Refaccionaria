using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// En el central: la PC y la emergencia abierta para la sesión de emergencia (IT-609 puntos 4 y 6; SPEC-SYN-005 §7 fila 2; ADR-016). La firma se verifica con la
/// clave pública que replicó la sucursal (<see cref="PcsEnElCentral"/>) y con el mismo <see cref="VerificadorDePosesion"/> de la sucursal: el desafío se consume
/// antes de mirar la firma. Solo cuenta la emergencia en estado <c>emergencia</c> (no <c>conciliando</c> ni <c>cerrada</c>) de la sucursal de la PC.
/// </summary>
public sealed class IdentidadDeEmergenciaEnSyn(IConexionOperacion operacion, IRepositorioDispositivos dispositivos, IRepositorioDesafios desafios, IReloj reloj)
    : IIdentidadDeEmergencia
{
    public async Task<VerificacionDePcEnEmergencia> VerificarAsync(PruebaDePosesion prueba, CancellationToken cancelacion)
    {
        var posesion = await new VerificadorDePosesion(dispositivos, desafios, reloj).VerificarAsync(prueba, cancelacion);
        if (posesion.Dispositivo is not { } pc)
        {
            return new VerificacionDePcEnEmergencia(null, posesion.MotivoInterno);
        }

        var abierta = await EmergenciaAbiertaAsync(new ComandosSql(operacion), pc.DispositivoId, cancelacion);
        return abierta is null
            ? new VerificacionDePcEnEmergencia(null, VerificacionDePcEnEmergencia.SinEmergencia)
            : new VerificacionDePcEnEmergencia(abierta, "ok");
    }

    public async Task<bool> SigueVigenteAsync(Guid empresaId, Guid sucursalId, Guid dispositivoId, Guid emergenciaId, CancellationToken cancelacion) =>
        await new ComandosSql(operacion).ContarAsync(
            "SELECT COUNT(*) FROM syn_dispositivo d JOIN syn_emergencia m ON m.sucursal_abierta = d.sucursal_id AND m.empresa_id = d.empresa_id "
            + "WHERE d.id = @d AND d.empresa_id = @e AND d.sucursal_id = @s AND d.estado = 'activa' AND m.id = @m AND m.estado = 'emergencia'",
            cancelacion, ("@d", dispositivoId), ("@e", empresaId), ("@s", sucursalId), ("@m", emergenciaId)) > 0;

    /// <summary>La emergencia abierta (<c>emergencia</c>) de la sucursal de una PC activa, o nulo.</summary>
    internal static Task<PcEnEmergencia?> EmergenciaAbiertaAsync(ComandosSql sql, Guid dispositivoId, CancellationToken ct) =>
        sql.PrimeroAsync(
            "SELECT d.id, m.organizacion_id, m.empresa_id, m.sucursal_id, m.id FROM syn_dispositivo d "
            + "JOIN syn_emergencia m ON m.sucursal_abierta = d.sucursal_id AND m.empresa_id = d.empresa_id "
            + "WHERE d.id = @d AND d.estado = 'activa' AND m.estado = 'emergencia'",
            l => new PcEnEmergencia(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetGuid(4)), ct, ("@d", dispositivoId));
}

/// <summary>
/// En el central: el desafío de la sesión de emergencia (<c>POST /syn/emergencia/sesion/desafio</c>, la ruta va en otra ficha; IT-609 punto 4). Solo se emite si la
/// PC está activa en el central y su sucursal está en emergencia; si no, la misma respuesta que a una PC no reconocida. Lo demás (límite por origen, 60
/// segundos, un solo uso, 20 vivos por PC) es el <see cref="EmitirDesafio"/> de siempre, sobre <c>syn_desafio</c> del central (no hizo falta <c>syn/0019</c>).
/// </summary>
public sealed class EmitirDesafioDeEmergencia(IConexionOperacion operacion, EmitirDesafio emitir)
{
    public async Task<Resultado<ResultadoDeDesafio>> EjecutarAsync(Guid dispositivoId, string origen, CancellationToken cancelacion)
    {
        var abierta = await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await IdentidadDeEmergenciaEnSyn.EmergenciaAbiertaAsync(new ComandosSql(operacion), dispositivoId, ct)), cancelacion);
        return abierta.Valor is null
            ? Resultado.Correcto(new ResultadoDeDesafio(null, MotivosDeDispositivo.NoReconocida))
            : await emitir.EjecutarAsync(dispositivoId, origen, cancelacion);
    }
}
