import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import type { RutaDeSonda } from '@nucleo/comun/sonda-de-clave';
import type { PosServicio } from '@nucleo/pos';

/**
 * El abono y su reversa son pagos de caja con otro cuerpo (`POST /pos/cobros` con `fin.abono` y `POST /pos/reembolsos`),
 * pero necesitan lo mismo que un cobro: envío congelado con su clave, diario local, latido y consulta de «¿ya se registró el
 * dinero?» por `GET /pos/pagos/{pagoId}`. En lugar de repetir ese controlador, el de ventas se arma con este adaptador, que
 * le entrega a `ControladorDeCobro` solo los métodos de `PosServicio` que usa. Si algún día `ControladorDeCobro` pide una
 * interfaz en lugar de la clase, este archivo desaparece (propuesta para el coordinador).
 *
 * Sonda de la clave (H8, DEC-214): solo con `ruta`, la del envío original (C4: otra ruta da un «no» falso). El controlador
 * sondearía `/pos/cobros` para todo lo que no es venta ni documento; aquí se ignora esa ruta y se usa la fija del
 * adaptador: abono `{ tipo: 'cobro' }`, reversa `{ tipo: 'reembolso' }`. Sin `ruta` no hay sonda y todo sigue como antes.
 * `rutaDelEnvio` le dice al controlador qué anotar en el diario: sin `ruta` es `null` y otra pantalla (el mostrador) no
 * sondea esa entrada (B1 de la revisión: la reversa anotada como `documento` se sondeaba en `/pos/cobros`).
 */
export function adaptadorDePos(
  pos: PosServicio,
  enviar: (cuerpo: unknown, clave: string) => Promise<ResultadoApi<unknown>>,
  ruta?: RutaDeSonda,
): PosServicio {
  const base = {
    cobrarDocumento: (cuerpo: unknown, clave: string) => enviar(cuerpo, clave),
    consultarPago: (id: string) => pos.consultarPago(id),
    rutaDelEnvio: ruta ?? null,
  };
  if (!ruta) return base as unknown as PosServicio;
  return {
    ...base,
    sondar: (_rutaDelControlador: RutaDeSonda, clave: string) => pos.sondar(ruta, clave),
  } as unknown as PosServicio;
}
