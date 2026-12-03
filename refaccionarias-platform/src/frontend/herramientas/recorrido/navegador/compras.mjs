// Guion de compras (IT-052). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Un comprador (ve costos), un almacenista
// (no los ve) y un autorizador que escribe su acceso en la terminal del almacenista. Nunca `page.goto`.
import { autorizarAqui, entrar, foto, irA, limpio, observado, paso, texto } from './lib.mjs';

/** Busca y elige en un selector con búsqueda (`app-selector-tercero` o `app-selector-concepto`). */
async function elegir(zona, busqueda, texto, opcion) {
  await zona.getByPlaceholder(busqueda).fill(texto);
  await zona.getByPlaceholder(busqueda).press('Enter');
  await zona.page().waitForTimeout(900);
  await zona.locator('ui-selector').locator('button, [role=combobox]').first().click();
  await zona.page().getByRole('option', { name: opcion }).first().click();
}

/** Corta la respuesta de la PRIMERA escritura que no sea una petición de autorización (428): el servidor la registra y la respuesta se pierde. */
async function cortarUnaVez(ctx, patron) {
  const estado = { cortado: false };
  await ctx.route(patron, async (route) => {
    if (estado.cortado || route.request().method() !== 'POST') return route.continue();
    const r = await route.fetch();
    if (r.status() === 428) return route.fulfill({ response: r });
    estado.cortado = true;
    observado.redCortadaAposta = true;
    return route.abort('connectionreset');
  });
  return estado;
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { pantallasDelAlmacenista: [] });
  const comprador = await entrar(navegador, 'comprador', s.comprador);
  const almacen = await entrar(navegador, 'almacenista', s.almacenista);
  const c = comprador.p;
  const a = almacen.p;
  const detalle = (p) => p.locator('app-compra-detalle');

  async function abrirCompra(p) {
    await irA(p, 'Compras', 'Compras');
    await p
      .getByRole('button', { name: /^Ver compra / })
      .first()
      .waitFor();
    await p
      .getByRole('button', { name: /^Ver compra / })
      .first()
      .click();
    await detalle(p).locator('[data-datos]').waitFor();
  }
  const vistaDelAlmacenista = async () =>
    R.pantallasDelAlmacenista.push(limpio(await texto(a, 6000)));

  await paso('A. El comprador registra la compra: 10 piezas a 47.31 sin IVA', async () => {
    await irA(c, 'Compras', 'Compras');
    await c.locator('[data-nuevo]').click();
    const f = c.locator('app-compra-formulario');
    await f.waitFor();
    await elegir(
      f.locator('app-selector-tercero'),
      'Nombre, teléfono o identificador',
      'Refacciones',
      /Refacciones Ficticias/,
    );
    await f.getByLabel('Documento del proveedor (factura o remisión)').fill(s.documento);
    await elegir(
      f.locator('app-selector-concepto'),
      'Código, código de barras o nombre',
      'BAL-001',
      /BAL-001/,
    );
    await f.getByLabel('Cantidad', { exact: true }).fill('10');
    await f.getByLabel('Costo unitario sin IVA').fill(String(s.costo));
    await f.locator('[data-agregar-linea]').click();
    await f.locator('[data-linea]').waitFor();
    await foto(c, 'K1-compra-capturada');
    await f.locator('[data-registrar]').click();
    await f.waitFor({ state: 'detached' });
    await c
      .getByRole('button', { name: /^Ver compra / })
      .first()
      .waitFor();
    R.totalEnLista = limpio(
      await c.getByRole('row').filter({ hasText: s.documento }).first().innerText(),
    ).match(/\$[\d,]+\.\d{2}/)?.[0];
    await foto(c, 'K2-compra-en-lista');
    await abrirCompra(c);
    R.totalEnDetalle = limpio(await detalle(c).locator('[data-total]').innerText());
    await foto(c, 'K3-compra-detalle');
    await detalle(c).locator('[data-cerrar-panel]').click();
  });

  await paso(
    'B. El almacenista recibe 6 y 1 dañada, sin ver costos, con un corte de red',
    async () => {
      await irA(a, 'Compras');
      await vistaDelAlmacenista(); // la sección: no hay subsección de costos
      await abrirCompra(a);
      await vistaDelAlmacenista();
      await foto(a, 'L1-compra-sin-costo');
      await a.locator('[data-recibir]').click();
      await a.getByLabel(/^Cantidad recibida ahora de/).fill('6');
      await a.getByLabel(/^Cantidad dañada ahora de/).fill('1');
      await foto(a, 'L2-recibir');
      let cortado = false;
      await almacen.ctx.route('**/api/v1/com/compras/*/recepciones', async (route) => {
        if (!cortado && route.request().method() === 'POST') {
          cortado = true;
          observado.redCortadaAposta = true;
          await route.fetch(); // el servidor sí registra la recepción...
          await route.abort('connectionreset'); // ...pero la respuesta se pierde
        } else await route.continue();
      });
      await a.locator('[data-confirmar-recepcion]').click();
      await a.locator('[data-reintentar]').waitFor();
      R.cortePantalla = limpio(await detalle(a).innerText());
      await foto(a, 'L3-sin-respuesta');
      await a.locator('[data-reintentar]').click();
      await detalle(a).locator('[data-recepcion]').first().waitFor();
      await almacen.ctx.unroute('**/api/v1/com/compras/*/recepciones');
      R.corteDeRed = { cortado };
      await vistaDelAlmacenista();
      await foto(a, 'L4-recibida-parcial');
    },
  );

  await paso('C. Recibe 6 más: 2 de excedente que autoriza otra persona', async () => {
    await a.locator('[data-recibir]').click();
    await a.getByLabel(/^Cantidad recibida ahora de/).fill('6');
    await a.locator('[data-exceso]').waitFor();
    R.excedenteTexto = limpio(await a.locator('[data-exceso]').innerText());
    await a.locator('[data-confirmar-recepcion]').click();
    await a.locator('[data-autorizar]').waitFor();
    await foto(a, 'M1-pide-autorizacion');
    await vistaDelAlmacenista();
    await autorizarAqui(a, s.autorizador, 'Llegó mercancía de más que sí se queda');
    await a.locator('[data-autorizar]').click();
    await detalle(a).locator('[data-recepcion]').nth(1).waitFor();
    await foto(a, 'M2-excedente-recibido');
    await detalle(a).locator('[data-cerrar-panel]').click();
  });

  await paso('D. El comprador corrige la segunda recepción de 6 a 4', async () => {
    await abrirCompra(c);
    await c.getByRole('button', { name: /Corregir la recepción .*000002/ }).click();
    const f = c.locator('app-correccion-formulario');
    await f.waitFor();
    await f.locator('[data-recibida-correcta]').fill('4');
    await f.locator('ui-selector').locator('button, [role=combobox]').first().click();
    await c.getByRole('option', { name: /Error de captura/ }).click();
    await foto(c, 'N1-corregir');
    const corteCorreccion = await cortarUnaVez(
      comprador.ctx,
      '**/api/v1/com/recepciones/*/corregir',
    );
    await f.locator('[data-corregir]').click();
    await autorizarAqui(c, s.autorizador, 'Se contó mal al descargar');
    await c.locator('[data-autorizar]').click();
    await c.locator('[data-reintentar]').first().waitFor();
    R.corteCorreccion = {
      cortado: corteCorreccion.cortado,
      texto: limpio(await f.innerText()),
    };
    await foto(c, 'N1b-correccion-sin-respuesta');
    await c.locator('[data-reintentar]').first().click();
    await f.waitFor({ state: 'detached' });
    await comprador.ctx.unroute('**/api/v1/com/recepciones/*/corregir');
    await detalle(c).locator('[data-recepcion]').nth(2).waitFor();
    await foto(c, 'N2-corregida');
  });

  await paso('E. Devuelve 2 piezas de la primera recepción al proveedor', async () => {
    await c.getByRole('button', { name: /Devolver a proveedor de la recepción .*000001/ }).click();
    const f = c.locator('app-devolucion-formulario');
    await f.waitFor();
    await f.locator('[data-devolver-vendible]').fill('2');
    await f.locator('ui-selector').locator('button, [role=combobox]').first().click();
    await c.getByRole('option', { name: /Defecto de fábrica/ }).click();
    await foto(c, 'O1-devolver');
    const corteDevolucion = await cortarUnaVez(comprador.ctx, '**/api/v1/com/devoluciones');
    await f.locator('[data-devolver]').click();
    await c.locator('[data-reintentar]').first().waitFor();
    R.corteDevolucion = {
      cortado: corteDevolucion.cortado,
      texto: limpio(await f.innerText()),
    };
    await foto(c, 'O1b-devolucion-sin-respuesta');
    await c.locator('[data-reintentar]').first().click();
    await f.locator('[data-devuelta]').waitFor();
    await comprador.ctx.unroute('**/api/v1/com/devoluciones');
    R.aFavorEnPantalla = limpio(await f.locator('[data-a-favor]').innerText());
    await foto(c, 'O2-devuelta');
    await f.locator('[data-listo]').click();
    await detalle(c).locator('[data-cerrar-panel]').click();
  });

  await paso('F. Historial de costos del comprador; el almacenista no lo tiene', async () => {
    await irA(c, 'Compras', 'Historial de costos');
    // La lista de compras (pestaña anterior) también tiene filas: se espera a la pantalla nueva y a sus recepciones.
    await c.getByRole('heading', { name: 'Historial de costos', level: 2 }).waitFor();
    await c.locator('[role=row].fila:not(.encabezado)', { hasText: /S1R-/ }).first().waitFor();
    // La primera «fila» puede ser el esqueleto de carga: se espera a que ya no diga «Cargando».
    await c.waitForFunction(() => !document.body.innerText.includes('Cargando'));
    R.historial = limpio(await texto(c, 6000));
    await foto(c, 'P1-historial-de-costos');
    await vistaDelAlmacenista();
  });
}
