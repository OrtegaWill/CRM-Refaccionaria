import type { SurtidoServicio } from './surtido.servicio';
import type { LineaDeOrden } from './surtido.tipos';

export type RefaccionDeOrden = LineaDeOrden;

export type LecturaDeRefacciones =
  | { readonly tipo: 'ok'; readonly lineas: readonly RefaccionDeOrden[] }
  | { readonly tipo: 'error'; readonly mensaje: string };

/**
 * Las refacciones de una orden, de la lectura sin importes (`tal.orden.consultar`): trae también las ya surtidas
 * completas y las sustitutas. Aquí se quitan mano de obra, conceptos y lo que el cliente no ha autorizado.
 */
export async function leerRefacciones(
  surtido: SurtidoServicio,
  ordenId: string,
): Promise<LecturaDeRefacciones> {
  const r = await surtido.lineas(ordenId);
  if (!r.ok) return { tipo: 'error', mensaje: r.error.mensaje };
  return {
    tipo: 'ok',
    lineas: r.valor.elementos.filter(
      (l) => l.tipo === 'refaccion' && l.estado !== 'propuesta' && l.estado !== 'rechazada',
    ),
  };
}
