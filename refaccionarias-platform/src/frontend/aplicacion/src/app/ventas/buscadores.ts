import { inject } from '@angular/core';
import { ENTORNO } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import { CatalogoServicio } from '@nucleo/catalogo';
import type { BuscadorDeMostrador } from '@nucleo/ventas';
import { razonDeBusqueda } from '../automotriz/comun-aut';

/** Cuántos resultados se muestran bajo la búsqueda: el mostrador actúa sobre el primero. */
export const TAMANO_DE_RESULTADOS = 8;

/** La búsqueda de mostrador del catálogo comercial: la venta no depende de ninguna extensión (DEC-125). */
export function buscadorDeCatalogo(api: CatalogoServicio): BuscadorDeMostrador {
  return {
    async buscar(q) {
      const r = await api.listarConceptos({
        pagina: 1,
        tamano: TAMANO_DE_RESULTADOS,
        q,
        estado: 'activo',
      });
      return r.ok
        ? {
            ok: true,
            valor: {
              total: r.valor.total,
              datos: r.valor.datos.map((c) => ({
                conceptoId: c.id,
                codigo: c.codigo,
                nombre: c.nombre,
              })),
            },
          }
        : r;
    },
  };
}

/**
 * La búsqueda de la extensión automotriz, que solo se conecta si su bandera está encendida. Está aquí, en la aplicación, y
 * no en las bibliotecas de ventas: estas no conocen el giro (regla dura 2).
 */
export function buscadorDeExtension(api: AutomotrizServicio): BuscadorDeMostrador {
  return {
    async buscar(q) {
      const r = await api.buscar({ pagina: 1, tamano: TAMANO_DE_RESULTADOS, q });
      return r.ok
        ? {
            ok: true,
            valor: {
              total: r.valor.total,
              datos: r.valor.datos.map((x) => ({
                conceptoId: x.conceptoId,
                codigo: x.codigo,
                nombre: x.nombre,
                ...(x.existencia !== undefined ? { existencia: x.existencia } : {}),
                ...(x.precio !== undefined ? { precio: x.precio } : {}),
                ...(razonDeBusqueda(x) ? { nota: razonDeBusqueda(x) } : {}),
              })),
            },
          }
        : r;
    },
  };
}

/** El buscador de la pantalla: el de la extensión con su bandera encendida; si no, el del catálogo. */
export function crearBuscador(): BuscadorDeMostrador {
  return inject(ENTORNO).banderas?.aut === true
    ? buscadorDeExtension(inject(AutomotrizServicio))
    : buscadorDeCatalogo(inject(CatalogoServicio));
}
