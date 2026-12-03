import type { LineaDeCompra } from '@nucleo/compras';
import type { BuscadorDeMostrador, ResultadoApi } from '@nucleo/ventas';
import type { CatalogoServicio } from '@nucleo/catalogo';

/**
 * El buscador de la cola de lectura de una recepción (IT-038, L29). Un código se busca primero entre las líneas de la compra
 * (el código del producto, sin importar mayúsculas): es instantáneo y no sale a la red. Si no está, y la persona puede consultar
 * el catálogo, se busca allí por código de barras o alterno y **solo cuentan los productos que están en esta compra**. Lo que
 * no está en la compra no se suma: el resultado queda a la vista como «sin resultados».
 */
export function lectorDeRecepcion(
  lineas: () => readonly LineaDeCompra[],
  catalogo: CatalogoServicio,
  puedeConsultarCatalogo: () => boolean,
): BuscadorDeMostrador {
  return {
    async buscar(q) {
      const texto = q.trim().toLowerCase();
      const propias = lineas();
      const directa = propias.find((l) => l.codigo.toLowerCase() === texto);
      if (directa)
        return ok([
          { conceptoId: directa.conceptoId, codigo: directa.codigo, nombre: directa.nombre },
        ]);
      if (!puedeConsultarCatalogo()) return ok([]);
      const r = await catalogo.listarConceptos({ pagina: 1, tamano: 10, q: q.trim() });
      if (!r.ok) return r;
      const enLaCompra = new Set(propias.map((l) => l.conceptoId));
      return ok(
        r.valor.datos
          .filter((c) => enLaCompra.has(c.id))
          .map((c) => ({ conceptoId: c.id, codigo: c.codigo, nombre: c.nombre })),
      );
    },
  };
}

function ok<T>(datos: T[]): ResultadoApi<{ datos: T[]; total: number }> {
  return { ok: true, valor: { datos, total: datos.length } };
}
