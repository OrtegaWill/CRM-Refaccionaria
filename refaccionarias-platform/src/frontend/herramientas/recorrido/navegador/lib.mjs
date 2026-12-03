import { chromium } from 'playwright';
import { readFileSync } from 'node:fs';
export const s = JSON.parse(readFileSync('/pw/siembra.json'));
export const base = s.api.replace('/api/v1', '');
export async function abrir(usuario) {
  const b = await chromium.launch();
  const ctx = await b.newContext({ viewport: { width: 1280, height: 720 } });
  const p = await ctx.newPage();
  p.on('console', (m) => {
    if (m.type() === 'error') console.log('CONSOLA', m.text().slice(0, 300));
  });
  p.on('response', async (r) => {
    if (r.status() >= 400)
      console.log(
        'HTTP',
        r.status(),
        r.request().method(),
        r.url().replace(base, ''),
        (await r.text().catch(() => '')).slice(0, 400),
      );
  });
  await p.goto(base + '/');
  await p.getByLabel('Usuario').fill(usuario.acceso);
  await p.getByLabel('Contraseña').fill(usuario.contrasena);
  await p.getByRole('button', { name: 'Entrar' }).click();
  await p.getByText('Elige una sección del menú').waitFor();
  return { b, ctx, p };
}
export const txt = async (p, n = 900) => (await p.locator('body').innerText()).slice(0, n);
export const foto = (p, n) => p.screenshot({ path: `/fotos/${n}.png` });
