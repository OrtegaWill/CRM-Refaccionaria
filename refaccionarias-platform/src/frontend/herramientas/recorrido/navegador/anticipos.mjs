// Guion de anticipos (IT-104). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`.
import { autorizarAqui, entrar, foto, irA, limpio, observado, paso } from './lib.mjs';

const CLIENTE = 'Transportes Ficticios SA';

async function abrirTurno(p) {
  await irA(p, 'Caja', 'Mi turno');
  await p.getByText('Abrir turno').first().waitFor();
  await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
  await p.getByRole('option', { name: /C1/ }).click();
  await p.getByLabel('Fondo inicial').fill('500');
  await p.getByRole('button', { name: 'Abrir turno' }).click();
  await p.locator('[data-turno-abierto]').waitFor();
}

async function elegirCliente(p) {
  await p.getByLabel('Buscar cliente').fill('Transportes');
  await p.waitForTimeout(900);
  await p.getByRole('button', { name: /Elegir a Transportes/ }).click();
}

async function ticket(p, cantidad) {
  await irA(p, 'Venta');
  await p.getByRole('heading', { name: 'Venta de mostrador' }).waitFor();
  await p.keyboard.press('F2');
  await p.getByLabel('Buscar producto').fill('BAL-001');
  await p.waitForTimeout(700);
  await p.getByLabel('Buscar producto').press('Enter');
  await p.locator('[data-total-venta]').waitFor();
  if (cantidad !== 1) {
    await p.getByLabel('Cantidad de BAL-001').fill(String(cantidad));
    await p.getByLabel('Cantidad de BAL-001').press('Tab');
  }
  await p.waitForFunction(
    (t) => document.querySelector('[data-total-venta]')?.textContent.includes(t),
    '$' + (116 * cantidad).toFixed(2),
  );
  await p.keyboard.press('F3');
  await elegirCliente(p);
  await p.locator('[data-cliente]', { hasText: 'Transportes' }).waitFor();
}

/** En el diálogo «Anticipos para <folio>»: aplica `importe` del único anticipo y lee lo que falta por cobrar. */
async function aplicar(p, importe, nombre) {
  const d = p.locator('app-aplicar-anticipo-dialogo');
  await d.locator('ui-selector').locator('button, [role=combobox]').first().click();
  await p.getByRole('option', { name: /saldo/ }).first().click();
  await d.getByLabel('Importe a aplicar').fill(importe);
  await foto(p, nombre + '-aplicar');
  await d.locator('[data-aplicar]').click();
  await d.locator('[data-aplicado]').waitFor();
  // El aviso sale antes de que termine la relectura; hasta entonces las cifras son las viejas y «Cobrar» está apagado.
  await d.locator('[data-cobrar-resto]:not([disabled])').waitFor();
  const porCobrar = limpio(await d.locator('[data-por-cobrar]').innerText());
  await foto(p, nombre + '-aplicado');
  await d.locator('[data-cobrar-resto]').click();
  await p.locator('app-cobro-dialogo [data-total] strong').waitFor();
  const totalDelCobro = limpio(
    await p.locator('app-cobro-dialogo [data-total] strong').innerText(),
  );
  await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
  await p.locator('.cobro [data-registrado]').waitFor();
  await p.locator('.cobro [data-nueva-venta]').click();
  await p.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
  return { porCobrar, totalDelCobro };
}

/** Lee el papel del comprobante abierto y lo cierra. */
async function papel(p, nombre) {
  const c = p.locator('app-comprobante');
  await c.locator('[data-papel]').waitFor();
  const t = await c.locator('[data-papel]').innerText();
  await foto(p, nombre);
  await c.locator('[data-cerrar]').click();
  await c.waitFor({ state: 'detached' });
  return t;
}

async function abrirAnticipo(p, folio) {
  await irA(p, 'Ventas', 'Anticipos');
  await p.getByRole('button', { name: `Ver ${folio}` }).click();
  await p.locator('app-anticipo-detalle [data-saldo]').waitFor();
  return p.locator('app-anticipo-detalle');
}

async function cerrarDetalle(p) {
  await p
    .locator('app-anticipo-detalle')
    .getByRole('button', { name: 'Cerrar', exact: true })
    .click();
  await p.locator('app-anticipo-detalle').waitFor({ state: 'detached' });
}

/** Captura la devolución; si el servidor pide autorización, la da el supervisor en esta terminal. */
async function devolver(p, d, supervisor, modo, importe, nombre) {
  await d.getByText(modo, { exact: true }).click();
  await d.getByLabel('Importe a devolver').fill(importe);
  await d.locator('ui-selector').locator('button, [role=combobox]').first().click();
  await p.getByRole('option', { name: /El cliente desiste/ }).click();
  await foto(p, nombre + '-captura');
  const saldoAntes = limpio(await d.locator('[data-saldo]').innerText());
  await d.locator('[data-devolver]').click();
  const pide = p.getByLabel('Acceso del autorizador');
  await pide.or(d.locator('[data-devuelto]')).first().waitFor();
  const pidio = await pide.isVisible();
  if (pidio) {
    await autorizarAqui(p, supervisor, 'Autorizado en el recorrido');
    await p.locator('[data-autorizar]').click();
  }
  await d.locator('[data-devuelto]').waitFor();
  const aviso = limpio(await d.locator('[data-devuelto]').innerText());
  // El aviso sale antes de que el panel vuelva a leer el anticipo: se espera (hasta 5 s) a que el saldo cambie.
  let saldo = limpio(await d.locator('[data-saldo]').innerText());
  for (let i = 0; i < 20 && saldo === saldoAntes; i++) {
    await p.waitForTimeout(250);
    saldo = limpio(await d.locator('[data-saldo]').innerText());
  }
  await foto(p, nombre + '-devuelto');
  return { pidio, aviso, saldo };
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = {});
  const cajero = await entrar(navegador, 'cajero', s.cajero);
  const sup = await entrar(navegador, 'supervisor', s.supervisor);
  const p = cajero.p;

  await paso('A. Abrir turno con fondo de 500.00', () => abrirTurno(p));

  await paso('B. Recibir anticipo de 400.00, paga 500.00, comprobante', async () => {
    await irA(p, 'Ventas', 'Anticipos');
    await p.locator('[data-recibir]').click();
    const r = p.locator('app-anticipo-recibir');
    R.continuarApagado = await r.locator('[data-continuar]').isDisabled();
    await r.locator('[data-elegir-cliente]').click();
    await elegirCliente(p);
    await r.locator('[data-cliente]', { hasText: 'Transportes' }).waitFor();
    await r.getByLabel('Importe del anticipo').fill('400');
    await foto(p, 'B1-datos');
    await r.locator('[data-continuar]').click();
    const campo = p.locator('.cobro [data-forma="efectivo"] input');
    await campo.fill('500');
    await p.locator('.cobro [data-cambio]').waitFor();
    R.cambioPantalla = limpio(await p.locator('.cobro [data-cambio]').innerText());
    await foto(p, 'B2-cobro');
    await campo.press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    R.cambioRegistrado = limpio(await p.locator('[data-cambio-registrado]').innerText());
    await foto(p, 'B3-registrado');
    await p.locator('.cobro [data-imprimir]').click();
    R.comprobante = await papel(p, 'B4-comprobante');
    await p.locator('.cobro [data-nueva-venta]').click();
    await p.locator('app-cobro-dialogo').waitFor({ state: 'detached' });
    const ver = p.getByRole('button', { name: /^Ver / }).first();
    await ver.waitFor();
    R.folio = (await ver.getAttribute('aria-label')).replace(/^Ver /, '');
  });

  await paso('C. Copia del comprobante desde Anticipos', async () => {
    const d = await abrirAnticipo(p, R.folio);
    await d.locator('[data-reimprimir]').click();
    R.comprobanteCopia = await papel(p, 'C1-copia');
    await cerrarDetalle(p);
  });

  await paso(
    'D. Venta pendiente de 232.00: aplica 200.00 en Pendientes y cobra 32.00',
    async () => {
      await ticket(p, 2);
      await p.locator('[data-pendiente]').click();
      await p.locator('[data-ultima-venta]').waitFor();
      await irA(p, 'Caja', 'Pendientes de cobro');
      await p
        .getByRole('button', { name: /^Cobrar S/ })
        .first()
        .click();
      R.pendientes = await aplicar(p, '200', 'D');
    },
  );

  await paso('E. Mostrador, 116.00: aplica 50.00 y cobra 66.00', async () => {
    await ticket(p, 1);
    await p.locator('[data-con-anticipo]').click();
    R.mostrador = await aplicar(p, '50', 'E');
  });

  await paso('F. Devolver 60.00 en dinero, con comprobante y copia', async () => {
    const d = await abrirAnticipo(p, R.folio);
    R.saldoTrasAplicar = limpio(await d.locator('[data-saldo]').innerText());
    R.dinero = await devolver(p, d, s.supervisor, 'En dinero', '60', 'F');
    await d.locator('[data-imprimir-reembolso]').click();
    R.reembolso = await papel(p, 'F3-reembolso');
    await d.locator('[data-imprimir-reembolso]').click();
    R.reembolsoCopia = await papel(p, 'F4-reembolso-copia');
    await cerrarDetalle(p);
  });

  await paso('G. Devolver 90.00 a saldo a favor', async () => {
    const d = await abrirAnticipo(p, R.folio);
    R.favor = await devolver(p, d, s.supervisor, 'A saldo a favor', '90', 'G');
    R.favor.botonDevolver = await d.locator('[data-devolver]').count();
    await cerrarDetalle(p);
  });

  await paso('H. Historial del tercero', async () => {
    const q = sup.p;
    await q.locator('nav.riel a.seccion[aria-label="Clientes"]').click();
    await q.getByRole('button', { name: `Abrir la ficha de ${CLIENTE}` }).click();
    await q.getByRole('tab', { name: 'Historial' }).click();
    const sec = q.locator('app-ficha-historial section[aria-label="Anticipos"]');
    await sec.locator('tbody tr').first().waitFor();
    R.historial = limpio(await sec.innerText());
    await foto(q, 'H1-historial');
  });

  await paso('I. Corte: cuenta 938.00 y cierra', async () => {
    await irA(p, 'Caja', 'Mi turno');
    await p.locator('[data-turno-abierto]').waitFor();
    await p.locator('[data-corte]').click();
    await p
      .getByLabel(/^Contado en/)
      .first()
      .fill('938');
    // Las formas sin importe se declaran en cero: vacías, el cierre pide confirmación (IT-348).
    for (const c of await p.getByLabel(/^Contado en/).all())
      if (!(await c.inputValue())) await c.fill('0');
    await foto(p, 'I1-corte');
    await p.locator('[data-cerrar-turno]').click();
    await p.locator('[data-corte-cerrado]').waitFor();
    R.corteCerrado = true;
    R.diferencias = await p.locator('[data-diferencia]').allInnerTexts();
    await foto(p, 'I2-cerrado');
  });
}
