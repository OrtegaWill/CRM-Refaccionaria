import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import type { PosServicio } from '@nucleo/pos';

/**
 * El abono y su reversa son pagos de caja con otro cuerpo (`POST /pos/cobros` con `fin.abono` y `POST /pos/reembolsos`),
 * pero necesitan lo mismo que un cobro: envío congelado con su clave, diario local, latido y consulta de «¿ya se registró el
 * dinero?» por `GET /pos/pagos/{pagoId}`. En lugar de repetir ese controlador, el de ventas se arma con este adaptador, que
 * le entrega a `ControladorDeCobro` solo los dos métodos de `PosServicio` que usa. Si algún día `ControladorDeCobro` pide una
 * interfaz en lugar de la clase, este archivo desaparece (propuesta para el coordinador).
 */
export function adaptadorDePos(
  pos: PosServicio,
  enviar: (cuerpo: unknown, clave: string) => Promise<ResultadoApi<unknown>>,
): PosServicio {
  return {
    cobrarDocumento: (cuerpo: unknown, clave: string) => enviar(cuerpo, clave),
    consultarPago: (id: string) => pos.consultarPago(id),
  } as unknown as PosServicio;
}
