// Guion del capítulo de HUMO del recorrido «manual» (IT-1150, parte B): entra el vendedor de la siembra, va a Venta con clics y
// toma `/venta` sin productos con `capturaManual`. La carpeta es absoluta y queda fuera de `manual-usuario`: no va al manual.
import { capturaManual } from './captura-manual.mjs';

export const CARPETA = '/fotos/humo-manual';

export async function recorrer({ navegador, siembra, datos }) {
  const { entrar, irA, paso } = await import('./lib.mjs');
  const { p } = await entrar(navegador, 'humo', siembra.usuarios.vendedor1);
  await paso('humo: venta vacía', async () => {
    await irA(p, 'Venta');
    await p.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
    const c = await capturaManual(p, {
      perfil: 'escritorio',
      ruta: '/venta',
      nombre: '01-venta-vacia',
      carpeta: CARPETA,
    });
    datos.temaClaro = await p.evaluate(
      () =>
        document.documentElement.classList.contains('theme-light') &&
        !document.documentElement.classList.contains('theme-dark'),
    );
    datos.archivo = c.archivo;
    datos.textoVisible = await p.evaluate(() => document.body.innerText);
  });
}
