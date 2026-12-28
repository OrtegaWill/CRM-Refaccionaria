// Guion de «detalles-rediseno» (IT-1076). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Solo mira: Inicio, el detalle
// de la venta y del anticipo que dejó la siembra, Administración > Exportaciones y la misma sección para quien no tiene el
// permiso de exportaciones. Anota lo que ve; las comprobaciones contra la API y el cálculo propio las hace `detalles-rediseno.mjs`.
// Nunca `page.goto`.
import { entrar, foto, irA, limpio, observado, paso } from './lib.mjs';

/** Pestañas de la sección abierta y lo que hay en «Más opciones», sin cambiar de pantalla. */
async function pestanas(p) {
  await p.locator('nav.subsecciones').waitFor();
  const visibles = await p.$$eval('nav.subsecciones a', (as) =>
    as.filter((a) => !a.closest('[data-menu-mas]')).map((a) => a.textContent.trim()),
  );
  let mas = [];
  const boton = p.locator('[data-mas-opciones]');
  if (await boton.count()) {
    if (!(await p.locator('[data-menu-mas]').count())) await boton.first().click();
    await p.locator('[data-menu-mas]').waitFor({ timeout: 5000 });
    mas = await p.$$eval('[data-menu-mas] a', (as) => as.map((a) => a.textContent.trim()));
    await p.keyboard.press('Escape');
    await p.waitForTimeout(200);
  }
  return { visibles, mas };
}

/** Cierra el panel o diálogo que haya quedado abierto antes de navegar. */
const cerrarPanel = async (p) => {
  await p.keyboard.press('Escape');
  await p.waitForTimeout(500);
};

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos.detalles = { pendiente: 'A' });
  const { p } = await entrar(navegador, 'detalles-admin', s.personas.admin);
  const consultas = [];
  p.on('request', (q) => {
    if (/\/api\/v1\//.test(q.url())) consultas.push(q.url());
  });

  await paso('A. Inicio: indicadores y lo que pide atención', async () => {
    const t = p.locator('app-tablero-de-inicio');
    for (const id of ['vendido', 'cobrar', 'agotarse'])
      await t.locator(`[data-indicador="${id}"]`).waitFor();
    // Cada indicador llega con su tarjeta de atención; el turno y las cotizaciones pueden tardar un poco más.
    await p.waitForLoadState('networkidle').catch(() => {});
    await t.locator('[data-atencion], [data-sin-atencion]').first().waitFor();
    R.indicadores = await t.locator('[data-indicador]').evaluateAll((as) =>
      as.map((a) => ({
        id: a.getAttribute('data-indicador'),
        titulo: (a.querySelector('.titulo')?.textContent ?? '').trim(),
        cifra: (a.querySelector('.cifra')?.textContent ?? '').trim(),
        nota: (a.querySelector('.nota')?.textContent ?? '').trim(),
      })),
    );
    R.atencion = await t.locator('.tarjeta[data-atencion]').evaluateAll((ts) =>
      ts.map((x) => ({
        id: x.getAttribute('data-atencion'),
        titulo: (x.querySelector('.tarjeta-titulo')?.textContent ?? '').trim(),
        texto: (x.querySelector('.tarjeta-texto')?.textContent ?? '').trim(),
        boton: (x.querySelector('.tarjeta-boton')?.textContent ?? '').trim(),
      })),
    );
    await foto(p, 'DR1-inicio');
    R.pendiente = 'B';
  });

  await paso('B. Ventas > Documentos: detalle de la venta a crédito', async () => {
    await irA(p, 'Ventas', 'Documentos');
    await p.getByLabel('Folio', { exact: true }).fill(s.folioVenta);
    const ver = p.getByRole('button', { name: `Ver documento ${s.folioVenta}` });
    await ver.waitFor();
    const desde = consultas.length;
    await ver.click();
    const d = p.locator('app-documento-detalle');
    await d.locator('[data-total-documento]').waitFor();
    await p.waitForLoadState('networkidle').catch(() => {});
    R.venta = await d.evaluate((el) => {
      const txt = (e) => (e?.textContent ?? '').replace(/\s+/g, ' ').trim();
      const tabla = el.querySelector('table[data-lineas-detalle]');
      const resumen = {};
      for (const dt of el.querySelectorAll('dl.resumen dt'))
        resumen[txt(dt)] = txt(dt.nextElementSibling);
      return {
        columnas: [...(tabla?.querySelectorAll('thead th') ?? [])].map(txt),
        filas: [...(tabla?.querySelectorAll('tbody tr') ?? [])].map((tr) =>
          [...tr.querySelectorAll('td')].map(txt),
        ),
        resumen,
        insignias: [...el.querySelectorAll('p.fila-acciones ui-insignia')].map(txt),
        estadoFiscal: el.querySelectorAll('[data-estado-fiscal]').length,
      };
    });
    R.venta.consultasFiscales = consultas
      .slice(desde)
      .filter((u) => /\/api\/v1\/fis\//.test(u))
      .map((u) => u.replace(/^.*\/api\/v1/, ''));
    await foto(p, 'DR2-detalle-venta');
    await cerrarPanel(p);
    R.pendiente = 'C';
  });

  await paso('C. Ventas > Anticipos: detalle y reimpresión del comprobante', async () => {
    await irA(p, 'Ventas', 'Anticipos');
    await p.getByLabel('Folio', { exact: true }).fill(s.folioAnticipo);
    const ver = p.getByRole('button', { name: `Ver ${s.folioAnticipo}`, exact: true });
    await ver.waitFor();
    await ver.click();
    const d = p.locator('app-anticipo-detalle');
    await d.locator('[data-saldo]').waitFor();
    await d.locator('[data-movimientos] li').first().waitFor();
    const leer = async (sel) => limpio(await d.locator(sel).innerText());
    R.anticipo = {
      importe: await leer('[data-importe]'),
      aplicado: await leer('[data-aplicado]'),
      devuelto: await leer('[data-ya-devuelto]'),
      saldo: await leer('[data-saldo]'),
      movimientos: (await d.locator('[data-movimientos] li').allInnerTexts()).map(limpio),
      reimprimir: (await d.locator('[data-reimprimir]').count())
        ? limpio(await d.locator('[data-reimprimir]').innerText())
        : null,
    };
    await foto(p, 'DR3-detalle-anticipo');
    if (R.anticipo.reimprimir) {
      await d.locator('[data-reimprimir]').click();
      const c = p.locator('app-comprobante');
      await c.locator('[data-papel]').waitFor();
      R.anticipo.comprobante = await c.locator('[data-papel]').innerText();
      await foto(p, 'DR4-reimpresion-anticipo');
      await c.locator('[data-cerrar]').click();
      await c.waitFor({ state: 'detached' });
    }
    await d.getByRole('button', { name: 'Cerrar', exact: true }).click();
    await d.waitFor({ state: 'detached' });
    R.pendiente = 'D';
  });

  await paso('D. Administración > Exportaciones: solo la lista', async () => {
    const respuestas = [];
    const alResponder = (r) => {
      if (r.request().method() === 'GET' && /\/rep\/administracion\/exportaciones\?/.test(r.url()))
        respuestas.push(r);
    };
    p.on('response', alResponder);
    const desde = consultas.length;
    await irA(p, 'Administración', 'Exportaciones');
    const x = p.locator('app-exportaciones-de-la-empresa');
    await x.locator('.cuerpo [role="row"]').first().waitFor();
    await p.waitForLoadState('networkidle').catch(() => {});
    // Los nombres de personas y sucursales llegan aparte: hasta entonces la fila dice «no disponible».
    await p
      .waitForFunction(
        (n) => document.querySelector('app-exportaciones-de-la-empresa')?.textContent.includes(n),
        'Detalles administrador',
        { timeout: 10000 },
      )
      .catch(() => {});
    p.off('response', alResponder);
    const ultima = respuestas.at(-1);
    R.exportaciones = {
      url: ultima ? ultima.url().replace(/^.*\/api\/v1/, '') : null,
      estado: ultima?.status() ?? null,
      cuerpo: ultima ? await ultima.json().catch(() => null) : null,
      // Por su texto, no por `innerText`: el estilo muestra los encabezados en mayúsculas (como en IT-1072).
      columnas: (await x.locator('[role="columnheader"]').allTextContents()).map(limpio),
      filas: await x
        .locator('.cuerpo [role="row"]')
        .evaluateAll((rs) =>
          rs
            .slice(0, 5)
            .map((r) =>
              [...r.querySelectorAll('[role="gridcell"]')].map((c) =>
                (c.textContent ?? '').replace(/\s+/g, ' ').trim(),
              ),
            ),
        ),
      descargas: await x.evaluate(
        (el) =>
          el.querySelectorAll('[data-descargar]').length +
          [...el.querySelectorAll('button, a')].filter((b) => /descarg/i.test(b.textContent ?? ''))
            .length,
      ),
      archivos: consultas.slice(desde).filter((u) => /\/archivo(\?|$)/.test(u)),
    };
    await foto(p, 'DR5-exportaciones');
    R.exportaciones.pestanas = await pestanas(p);
    R.pendiente = 'E';
  });

  await paso(
    'E. Sin `rep.exportaciones.administrar`: Administración no ofrece «Exportaciones»',
    async () => {
      const sin = await entrar(navegador, 'detalles-sin-exportaciones', s.personas.sinExp);
      await irA(sin.p, 'Administración');
      R.sinExportaciones = await pestanas(sin.p);
      await foto(sin.p, 'DR6-administracion-sin-exportaciones');
      await sin.ctx.close();
      R.pendiente = null;
      R.terminado = true;
    },
  );
}
