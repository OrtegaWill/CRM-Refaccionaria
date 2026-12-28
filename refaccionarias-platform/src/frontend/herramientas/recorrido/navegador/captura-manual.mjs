// La captura de escritorio del manual de usuario (IT-1150): PNG en tema claro y, a su lado, el texto visible (`<nombre>.txt`),
// que `comprobar-manual.mjs` revisa contra las palabras prohibidas. Corre dentro del contenedor de Playwright; no importa
// `lib.mjs` al cargarse (lee la siembra del contenedor), para poder probarse en Node.
import { mkdir, writeFile } from 'node:fs/promises';

export const PERFILES = {
  escritorio: { width: 1366, height: 768 },
  'escritorio-grande': { width: 1920, height: 1080 },
};

/** Sin cargas a la vista: ni esqueletos ni nada marcado como ocupado. */
async function sinCargasPendientes(p) {
  await p.waitForLoadState('networkidle').catch(() => {});
  await p.waitForFunction(() => !document.querySelector('ui-esqueleto, [aria-busy="true"]'), null, {
    timeout: 15000,
  });
  await p.evaluate(() => document.fonts?.ready.then(() => true));
}

/**
 * Captura la pantalla actual (o la de `ruta`, sin recargar: `goto` perdería la sesión) en `carpeta/nombre.png` y `.txt`.
 * Devuelve el texto visible.
 */
export async function capturaManual(
  p,
  { perfil = 'escritorio', ruta, nombre, carpeta, revisarDesborde },
) {
  const medidas = PERFILES[perfil];
  if (!medidas) throw new Error(`Perfil de captura desconocido: ${perfil}`);
  if (!/^\d{2}-[a-z0-9-]+$/.test(nombre ?? ''))
    throw new Error(`El nombre de la captura es NN-<pantalla>-<estado>: ${nombre}`);
  const revisar = revisarDesborde ?? (await import('./lib.mjs')).sinDesbordeHorizontal;
  await p.setViewportSize(medidas);
  if (ruta)
    await p.evaluate((r) => {
      history.pushState({}, '', r);
      dispatchEvent(new PopStateEvent('popstate'));
    }, ruta);
  await p.evaluate(() => {
    const l = document.documentElement.classList;
    l.remove('theme-dark');
    l.add('theme-light');
  });
  await sinCargasPendientes(p);
  await p.mouse.move(0, 0);
  await p.waitForTimeout(700); // las transiciones terminan
  await revisar(p, nombre);
  await mkdir(carpeta, { recursive: true });
  await p.screenshot({ path: `${carpeta}/${nombre}.png`, animations: 'disabled', caret: 'hide' });
  const texto = await p.locator('body').innerText();
  await writeFile(`${carpeta}/${nombre}.txt`, texto);
  return texto;
}
