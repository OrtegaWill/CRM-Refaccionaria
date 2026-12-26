// Guion del menú por rol (IT-052). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Cada persona (una por rol de origen,
// con la copia del rol asignada) entra, mira su menú y abre cada sección y cada subsección. Anota lo que ve; las comprobaciones las
// hace `menus.mjs` del orquestador. Nunca `page.goto`.
import { mkdirSync } from 'node:fs';
import { abrirSubseccion, opcionesDeMas } from './mas-opciones.mjs';
import { entrar, foto, limpio, observado, paso, siembra, sinDesbordeHorizontal } from './lib.mjs';

const PENDIENTE = /llega en una entrega|pantalla pendiente|pr[oó]ximamente|en construcci[oó]n/i;

async function cargada(p) {
  await p.waitForLoadState('networkidle').catch(() => {});
  await p
    .waitForFunction(() => !document.querySelector('ui-esqueleto'), null, { timeout: 15000 })
    .catch(() => {});
  await p.waitForTimeout(500);
}

async function mirar(p, donde, etiqueta, ambosTemas = false) {
  await cargada(p);
  // Venta y Reportes titulan con h2 o sin título: sin tope, cada una esperaba 30 s y los nueve roles no cabían en 8 minutos.
  const titulo = limpio(
    await p
      .locator('main h1, main h2')
      .first()
      .innerText({ timeout: 1000 })
      .catch(() => ''),
  );
  const cuerpo = limpio(
    await p
      .locator('main')
      .innerText()
      .catch(() => ''),
  );
  const hallazgo = {
    donde,
    url: new URL(p.url()).pathname,
    titulo,
    caracteres: cuerpo.length,
    pendiente: PENDIENTE.test(cuerpo),
    vacia: cuerpo.length < 40 || /Volver al inicio/.test(cuerpo),
  };
  if (ambosTemas) await foto(p, etiqueta);
  else {
    await sinDesbordeHorizontal(p, etiqueta);
    mkdirSync('/fotos/claro/' + etiqueta.replace(/[^/]+$/, ''), { recursive: true });
    await p.screenshot({ path: `/fotos/claro/${etiqueta}.png` });
  }
  return hallazgo;
}

export async function recorrer({ navegador, siembra: s }) {
  observado.datos.menus = {};
  for (const persona of s.personas) {
    await paso(`menú de ${persona.rol}`, async () => {
      const { ctx, p } = await entrar(navegador, persona.rol, persona);
      const rol = { secciones: [], sinSecciones: false };
      observado.datos.menus[persona.rol] = rol;
      // El riel se pinta cuando llegan los permisos: sin esperar, la primera persona puede salir «sin secciones» (IT-078).
      await p.locator('nav.riel a.seccion, [data-sin-secciones]').first().waitFor();
      const etiquetas = (
        await p
          .locator('nav.riel a.seccion')
          .evaluateAll((as) => as.map((a) => a.getAttribute('aria-label')))
      ).filter(Boolean);
      rol.sinSecciones = (await p.locator('[data-sin-secciones]').count()) > 0;
      await sinDesbordeHorizontal(p, `${persona.rol}-inicio`);
      const slug = persona.rol.replace(/\W+/g, '-');
      for (const nombre of etiquetas) {
        await p
          .locator('nav.riel a.seccion', {
            has: p.locator(`xpath=self::*[@aria-label="${nombre}"]`),
          })
          .first()
          .click()
          .catch(async () => {
            await p.getByRole('link', { name: nombre, exact: true }).first().click();
          });
        const sec = await mirar(p, nombre, `menus/${slug}/${nombre}`, rol.secciones.length === 0);
        // El rótulo del riel (activo, en negrita) cabe en un renglón; solo los que llevan guion blando pueden partirse.
        sec.renglonesDelRotulo = await p
          .locator(`nav.riel a.seccion[aria-label="${nombre}"] .rotulo`)
          .evaluate((e) => {
            const r = document.createRange();
            r.selectNodeContents(e);
            return new Set([...r.getClientRects()].map((x) => Math.round(x.top))).size;
          });
        sec.subsecciones = [];
        const subs = await p
          .locator('nav.subsecciones a:not([data-menu-mas] a)')
          .evaluateAll((as) => as.map((a) => a.textContent.trim()));
        // Diseño 2026-12: lo que no es pestaña está en «Más opciones»; también se abre por cada rol (F6 de la prueba a fondo).
        const mas = await opcionesDeMas(p);
        for (const sub of [...subs, ...mas.filter((m) => !subs.includes(m))]) {
          await abrirSubseccion(p, sub);
          sec.subsecciones.push(
            await mirar(
              p,
              `${nombre} > ${sub}`,
              `menus/${slug}/${nombre}-${sub.replace(/\W+/g, '_')}`,
            ),
          );
        }
        rol.secciones.push(sec);
      }
      await ctx.close();
    });
  }
}
