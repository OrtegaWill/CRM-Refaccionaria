// Capítulo de HUMO del recorrido «manual» (IT-1150, parte B): una sola captura, `/venta` vacía, para la corrida única que
// comprueba la infraestructura (PNG de 1366×768 en tema claro y su `.txt`). Sus capturas van a `<capturas>/humo-manual`, fuera
// de `manual-usuario`: no se suben al manual. No siembra nada propio; las comprobaciones comunes (tamaño, `.txt`, palabras
// prohibidas, correos) las hace `manual.mjs`. Se pide con `recorrido.mjs manual --capitulo humo`.
import { comprueba, igual, todo } from './comun.mjs';

export async function preparar() {
  return {};
}

export async function comprobar({ v }) {
  igual(
    'Manual humo: una captura',
    todo(v.datos.capturas.map((x) => x.nombre)),
    todo(['01-venta-vacia']),
  );
  comprueba(
    'Manual humo: la captura es de tema claro',
    v.datos.temaClaro === true,
    todo(v.datos.temaClaro),
  );
  comprueba(
    'Manual humo: el encabezado muestra «Refaccionaria Centro» o «Refaccionaria Sucursal Centro» y no «de prueba»',
    /Refaccionaria (Sucursal )?Centro/.test(v.datos.textoVisible ?? '') &&
      !/de prueba/i.test(v.datos.textoVisible ?? ''),
    todo((v.datos.textoVisible ?? '').slice(0, 200)),
  );
}
