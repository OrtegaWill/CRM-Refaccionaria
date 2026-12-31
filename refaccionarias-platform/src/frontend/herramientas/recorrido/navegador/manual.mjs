// Guion «manual» (IT-1150, parte B): corre DENTRO del contenedor de Playwright (ver `guion.mjs`) y encadena los guiones de
// capítulo que pidió el orquestador (`siembra.capitulos`, de `--capitulo`). Cada capítulo es `navegador/manual-<m>.mjs` y exporta
//   recorrer({ navegador, siembra, capitulo, datos })
// donde `siembra` es la común (usuarios, ids de `sembrar-manual.mjs`) más lo que dejó el `preparar` de su `manual-<m>.mjs`, y
// `datos` es un objeto propio del capítulo que su `comprobar` recibe después. Las capturas se toman con `capturaManual` de
// `captura-manual.mjs`; aquí se anota cuáles salieron por capítulo. Un capítulo que falla se anota y se sigue con el siguiente.
// No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node (`manual.prueba.mjs`).
import { registro } from './captura-manual.mjs';

/** Carga el guion de un capítulo (se reemplaza en las pruebas). */
export const cargarCapitulo = (m) => import(`./manual-${m}.mjs`);

/** Lo de un capítulo: la siembra común más la propia de su `preparar` (la propia gana). */
export function siembraDeCapitulo(siembra, m) {
  const { porCapitulo = {}, ...comun } = siembra;
  return { ...comun, ...(porCapitulo[m] ?? {}) };
}

/** Lo que se entrega al orquestador de una captura: sin la ruta del contenedor. */
const anotada = ({ archivo: _archivo, ...c }) => c;

/**
 * Recorre los capítulos pedidos, en orden, y deja en `datos.capitulos[m]` sus casos, sus capturas y lo que el capítulo anotó.
 * `cargar` existe para las pruebas; el guion real usa el de por omisión.
 */
export async function recorrerCapitulos({ navegador, siembra, cargar = cargarCapitulo, datos }) {
  const capitulos = {};
  datos.capitulos = capitulos;
  for (const m of siembra.capitulos ?? []) {
    const propio = { casos: [], capturas: [], datos: {}, error: null };
    capitulos[m] = propio;
    const desde = registro.length;
    try {
      const modulo = await cargar(m);
      if (typeof modulo.recorrer !== 'function')
        throw new Error(`navegador/manual-${m}.mjs no exporta recorrer()`);
      await modulo.recorrer({
        navegador,
        siembra: siembraDeCapitulo(siembra, m),
        capitulo: m,
        datos: propio.datos,
      });
    } catch (e) {
      propio.error = String(e?.message ?? e).slice(0, 1500);
    }
    propio.capturas = registro.slice(desde).map(anotada);
  }
  return capitulos;
}

export async function recorrer({ navegador, siembra }) {
  const lib = await import('./lib.mjs');
  await recorrerCapitulos({ navegador, siembra, datos: lib.observado.datos });
}
