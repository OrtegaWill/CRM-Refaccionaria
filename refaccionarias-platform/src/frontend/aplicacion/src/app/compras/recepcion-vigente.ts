import type { Recepcion } from '@nucleo/compras';
import { sumar } from '@nucleo/comun/decimal';

/**
 * La recepción con lo que hoy queda capturado: lo original más sus correcciones anteriores, cuyas líneas traen la diferencia
 * (negativa) y apuntan a la original con `recepcionLineaOrigenId`. Es contra lo que el servidor valida «solo hacia menos».
 */
export function conCorrecciones(original: Recepcion, todas: readonly Recepcion[]): Recepcion {
  const correctivas = todas.filter((r) => r.tipo === 'correccion').flatMap((r) => r.lineas);
  return {
    ...original,
    lineas: original.lineas.map((l) =>
      correctivas
        .filter((x) => x.recepcionLineaOrigenId === l.recepcionLineaId)
        .reduce(
          (n, x) => ({
            ...n,
            cantidadRecibida: sumar(n.cantidadRecibida, x.cantidadRecibida),
            cantidadDanada: sumar(n.cantidadDanada, x.cantidadDanada),
          }),
          l,
        ),
    ),
  };
}
