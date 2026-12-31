using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Cierra las sesiones abiertas de una PC revocada (IT-846; ADR-018 decisión 7). Corre en la conexión y la transacción de quien llama
/// (<see cref="ComandosSql"/>). Solo cierra, no borra: lo capturado se conserva (DEC-090). Filtra por la PC que abrió la sesión.
/// </summary>
public sealed class CierreDeSesionesDePc(ComandosSql sql) : ICierreDeSesionesDePc
{
    public async Task<int> CerrarAsync(Guid dispositivoId, DateTimeOffset ahora, CancellationToken cancelacion) =>
        await sql.EjecutarAsync(
            "UPDATE core_sesion SET estado = 'cerrada', motivo = @m, cerrada_en = @t, actualizado_en = @t, "
            + "token_acceso_resumen = NULL, token_renovacion_resumen = NULL, token_renovacion_anterior_resumen = NULL, version = version + 1 "
            + "WHERE dispositivo_id = @d AND estado = 'activa'",
            cancelacion, ("@m", MotivosDeSesion.PcRevocada), ("@t", ahora), ("@d", dispositivoId));
}
