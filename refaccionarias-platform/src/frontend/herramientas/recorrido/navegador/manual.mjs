// Guion «manual» (IT-1150), dentro del contenedor de Playwright: corre el `manual-<m>.mjs` de cada capítulo pedido. Cada uno
// exporta `recorrer(ayudas)` y deja sus capturas con `captura(p, { nombre, … })` en `/fotos/manual/<m>/imagenes`. Sin capítulos,
// corre uno mínimo de humo (`/venta` vacía), que no forma parte del manual. No importa `lib.mjs` al cargarse.
import { capturaManual } from './captura-manual.mjs';

async function humo({ navegador, siembra, entrar, irA, captura }) {
  const { p } = await entrar(navegador, 'cajero', siembra.cajero);
  await irA(p, 'Venta');
  await p.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
  await captura(p, { nombre: '01-venta-vacia' });
}

export async function recorrer({ navegador, siembra }) {
  const lib = await import('./lib.mjs');
  lib.observado.datos.capturas = [];
  const capitulos = siembra.capitulos?.length ? siembra.capitulos : ['humo'];
  for (const m of capitulos) {
    const carpeta = `/fotos/manual/${m}/imagenes`;
    const captura = async (p, opciones) => {
      const texto = await capturaManual(p, { carpeta, ...opciones });
      lib.observado.datos.capturas.push({ nombre: `${m}/${opciones.nombre}`, texto });
    };
    const f = m === 'humo' ? humo : (await import(`./manual-${m}.mjs`)).recorrer;
    await lib.paso(`manual: ${m}`, () => f({ ...lib, navegador, siembra, carpeta, captura }));
  }
}
