// Guion de cotizaciones (IT-052). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. El vendedor cotiza con descuento,
// baja el PDF (y se mira como imagen), convierte una parte y la cobra, ve el precio firme con la lista más cara, pierde una
// cotización con motivo y encuentra otra vencida. Nunca `page.goto`.
import { spawnSync } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdirSync, writeFileSync } from 'node:fs';
import { autorizarAqui, entrar, foto, irA, limpio, observado, paso, siembra } from './lib.mjs';

const api = siembra.api;

async function elegirCliente(p) {
  await p.keyboard.press('F3');
  await p.getByLabel('Buscar cliente').fill('Transportes');
  await p.waitForTimeout(900);
  await p.getByRole('button', { name: /Elegir a Transportes/ }).click();
  await p.locator('[data-cliente]', { hasText: 'Transportes' }).waitFor();
}

async function agregar(p, cantidad) {
  await irA(p, 'Venta');
  await p.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
  await p.keyboard.press('F2');
  await p.getByLabel('Buscar producto').fill('BAL-001');
  await p.waitForTimeout(700);
  await p.getByLabel('Buscar producto').press('Enter');
  await p.locator('[data-total-venta]').waitFor();
  await p.getByLabel('Cantidad de BAL-001').fill(String(cantidad));
  await p.getByLabel('Cantidad de BAL-001').press('Tab');
}
const totalEsperado = (p, texto) =>
  p.waitForFunction(
    (t) => document.querySelector('[data-total-venta]')?.textContent.includes(t),
    texto,
  );

/** Cobra en efectivo lo que hay en el ticket y devuelve lo que dijo la pantalla. */
async function cobrar(p, recibido, nombre, ctx = null) {
  const corte = { cortado: false, texto: '' };
  if (ctx)
    await ctx.route('**/api/v1/pos/ventas', async (route) => {
      if (!corte.cortado && route.request().method() === 'POST') {
        corte.cortado = true;
        observado.redCortadaAposta = true;
        await route.fetch(); // el servidor sí registra la venta...
        await route.abort('connectionreset'); // ...pero la respuesta se pierde
      } else await route.continue();
    });
  await p.keyboard.press('F9');
  await p.locator('.cobro').waitFor();
  await p.waitForTimeout(400);
  const campo = p.locator('[data-forma="efectivo"] input');
  await campo.fill(String(recibido));
  await p.locator('[data-cambio]').waitFor();
  const cambio = limpio(await p.locator('[data-cambio]').innerText());
  await foto(p, `${nombre}-cobro`);
  await campo.press('Enter');
  if (ctx) {
    await p.locator('.cobro [data-por-confirmar]').waitFor();
    corte.texto = limpio(await p.locator('.cobro [data-por-confirmar]').innerText());
    await foto(p, `${nombre}-sin-respuesta`);
    await p.locator('.cobro [data-reintentar]').click();
    await ctx.unroute('**/api/v1/pos/ventas');
  }
  await p.locator('.cobro [data-registrado]').waitFor();
  const registrado = limpio(await p.locator('.cobro [data-registrado]').innerText());
  await foto(p, `${nombre}-cobrada`);
  await p.locator('.cobro [data-nueva-venta]').click();
  return { cambio, registrado, corte };
}

async function abrirCotizacion(p, folio) {
  await irA(p, 'Ventas', 'Cotizaciones');
  await p.getByRole('button', { name: `Ver cotización ${folio}` }).click();
  await p.locator('app-cotizacion-detalle [data-folio]').waitFor();
}
const detalle = (p) => p.locator('app-cotizacion-detalle');

/** Convierte el PDF en imagen dentro del contenedor (poppler se instala aquí, no en el sistema) y saca su texto. */
function miraElPdf(ruta, destino) {
  const sh = (c) => spawnSync('sh', ['-c', c], { encoding: 'utf8' });
  if (sh('command -v pdftoppm').status !== 0)
    sh(
      'apt-get update -qq >/dev/null 2>&1 && apt-get install -y -qq poppler-utils >/dev/null 2>&1',
    );
  const img = sh(`pdftoppm -png -r 80 -f 1 -l 1 '${ruta}' '${destino}'`);
  const txt = sh(`pdftotext -layout '${ruta}' -`);
  return { imagen: img.status === 0, texto: txt.stdout ?? '' };
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = {});
  const v = await entrar(navegador, 'vendedor', s.vendedor);
  const p = v.p;

  await paso(
    'A. Cotiza 4 piezas al cliente con 10 % de descuento y guarda la cotización',
    async () => {
      await agregar(p, 4);
      await elegirCliente(p);
      await p.locator('[data-ajuste]').first().click();
      await p.getByLabel('Descuento (%)').fill(String(s.descuento));
      await foto(p, 'Q1-ajuste');
      await p.locator('[data-aplicar-ajuste]').click();
      await totalEsperado(p, '$417.60');
      R.totalDelTicket = limpio(await p.locator('[data-total-venta]').innerText());
      await foto(p, 'Q2-ticket-con-descuento');
      await p.locator('[data-guardar-cotizacion]').click();
      // El descuento sale de la política del vendedor: lo autoriza otra persona en esta terminal.
      await autorizarAqui(p, s.jefe, 'Cliente de flotilla con volumen');
      await foto(p, 'Q1b-autorizacion');
      await p.locator('[data-autorizar]').click();
      await p.locator('[data-cotizacion-guardada]').waitFor();
      R.folio = limpio(await p.locator('[data-cotizacion-guardada] code').innerText());
      await foto(p, 'Q3-cotizacion-guardada');
    },
  );

  await paso('B. Baja el PDF, lo convierte a imagen y lo lee', async () => {
    const [respuesta] = await Promise.all([
      p.waitForResponse((r) => /\/ven\/cotizaciones\/[^/]+\/pdf$/.test(r.url())),
      p.locator('[data-pdf-cotizacion]').click(),
    ]);
    R.pdfEstado = respuesta.status();
    mkdirSync('/fotos/pdf', { recursive: true });
    writeFileSync('/pw/cotizacion.pdf', await respuesta.body());
    const m = miraElPdf('/pw/cotizacion.pdf', '/fotos/pdf/cotizacion');
    R.pdfImagen = m.imagen;
    R.pdfTexto = m.texto;
    await p.waitForTimeout(500);
    await foto(p, 'Q4-tras-descargar');
  });

  await paso('C. Convierte 1 pieza en venta y la cobra', async () => {
    await abrirCotizacion(p, R.folio);
    R.totalEnDetalle = limpio(await detalle(p).locator('[data-total-cotizacion]').innerText());
    await foto(p, 'Q5-detalle');
    await detalle(p).locator('[data-convertir]').click();
    await p.locator('app-aviso-conversion [data-convertir]').waitFor();
    await foto(p, 'Q6-aviso-de-conversion');
    await p.locator('app-aviso-conversion [data-convertir]').click();
    await p.locator('[data-origen-cotizacion]').waitFor();
    await p.getByLabel('Cantidad de BAL-001').fill('1');
    await p.getByLabel('Cantidad de BAL-001').press('Tab');
    await totalEsperado(p, '$104.40');
    await foto(p, 'Q7-una-pieza-de-la-cotizacion');
    R.primeraVenta = { total: limpio(await p.locator('[data-total-venta]').innerText()) };
    Object.assign(R.primeraVenta, await cobrar(p, 200, 'Q8', v.ctx));
    R.primeraVenta.cambio = R.primeraVenta.cambio;
  });

  await paso(
    'D. La lista sube a 130.00: el aviso dice el precio firme y la venta sale a 104.40',
    async () => {
      const r = await fetch(`${api}/cat/precios`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Authorization: `Bearer ${s.admin.token}`,
          'X-Dispositivo': s.admin.terminal,
          'Idempotency-Key': randomUUID(),
        },
        body: JSON.stringify({
          conceptoId: s.productoId,
          listaPrecioId: s.listaId,
          importe: Number(s.precioNuevo),
        }),
      });
      R.precioNuevoEstado = r.status;
      await abrirCotizacion(p, R.folio);
      await detalle(p).locator('[data-convertir]').click();
      await p.locator('[data-precios-cambiados]').waitFor();
      R.avisoDePrecios = limpio(await p.locator('[data-precios-cambiados]').innerText());
      await foto(p, 'Q9-precios-cambiaron');
      await p.locator('app-aviso-conversion [data-convertir]').click();
      await p.locator('[data-origen-cotizacion]').waitFor();
      await totalEsperado(p, '$313.20');
      R.totalDeLaSegunda = limpio(await p.locator('[data-total-venta]').innerText());
      await foto(p, 'Q10-resto-a-precio-firme');
      R.segundaVenta = await cobrar(p, 320, 'Q11');
    },
  );

  await paso('E. Pierde una cotización con motivo', async () => {
    await abrirCotizacion(p, s.aPerder);
    await detalle(p).locator('[data-perder]').click();
    await detalle(p).locator('ui-selector').locator('button, [role=combobox]').first().click();
    await p.getByRole('option', { name: /Precio alto/ }).click();
    await detalle(p)
      .getByLabel(/^Comentario/)
      .fill('Compró en otro lado');
    await foto(p, 'Q12-perder');
    await detalle(p).locator('[data-confirmar-perdida]').click();
    await detalle(p).locator('[data-perdida]').waitFor();
    R.perdida = limpio(await detalle(p).locator('[data-perdida]').innerText());
    await foto(p, 'Q13-perdida');
    // El botón de cerrar es del encabezado del panel, fuera del detalle.
    await p.getByRole('button', { name: 'Cerrar', exact: true }).click();
  });

  await paso('F. Una vencida no se convierte sin avisar', async () => {
    await abrirCotizacion(p, s.vencida);
    await detalle(p).locator('[data-convertir]').click();
    await p.locator('[data-vencida]').waitFor();
    R.vencida = {
      avisa: true,
      ofreceConvertir: (await p.locator('app-aviso-conversion [data-convertir]').count()) > 0,
      ofreceHoy: (await p.locator('app-aviso-conversion [data-precios-de-hoy]').count()) > 0,
    };
    await foto(p, 'Q14-vencida');
    await p.locator('[data-no-convertir]').click();
  });

  await paso(
    'G. Otra sesión edita la cotización mientras se corrige: se dice y se vuelve a leer',
    async () => {
      await abrirCotizacion(p, s.aEditar.folio);
      await detalle(p).locator('[data-editar]').click();
      await p.locator('[data-origen-cotizacion]').waitFor();
      const cab = {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${s.admin.token}`,
        'X-Dispositivo': s.admin.terminal,
      };
      const d = await (
        await fetch(`${api}/ven/cotizaciones/${s.aEditar.id}`, { headers: cab })
      ).json();
      const r = await fetch(`${api}/ven/cotizaciones/${s.aEditar.id}`, {
        method: 'PUT',
        headers: { ...cab, 'Idempotency-Key': randomUUID() },
        body: JSON.stringify({
          lineas: d.lineas.map((l) => ({
            lineaId: l.lineaId ?? l.id,
            conceptoId: l.conceptoId,
            cantidad: l.cantidad,
          })),
          totalEsperado:
            Number(s.precioNuevo) * d.lineas.reduce((n, l) => n + Number(l.cantidad), 0),
          observaciones: 'Editada por otra sesión',
          version: d.version,
        }),
      });
      observado.conflictoAposta = true; // el 409 de versión vieja lo provoca el guion
      R.ediciónAjena = {
        estado: r.status,
        cuerpo: r.status === 200 ? '' : (await r.text()).slice(0, 300),
        total: d.total,
        lineas: d.lineas?.length,
      };
      await p.locator('[data-guardar-cotizacion]').click();
      await p.locator('[data-error-accion]').waitFor();
      R.versionVieja = limpio(await p.locator('[data-error-accion]').innerText());
      await foto(p, 'Q15-editada-por-otra-sesion');
    },
  );
}
