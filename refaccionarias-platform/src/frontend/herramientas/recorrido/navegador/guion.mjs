import { abrir, txt, foto, s, base } from './lib.mjs';

const PASOS = {};
const dinero = (n) => n.toFixed(2);

PASOS.A = async () => {
  const { b, p } = await abrir(s.cajero);
  await p.getByRole('link', { name: 'Caja' }).first().click();
  await p.getByText('Abrir turno').first().waitFor();
  await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
  await p.getByRole('option', { name: /C1/ }).click();
  await p.getByLabel('Fondo inicial').fill('500');
  await foto(p, 'A1-abrir-turno');
  await p.getByRole('button', { name: 'Abrir turno' }).click();
  await p.locator('[data-turno-abierto]').waitFor();
  await foto(p, 'A2-turno-abierto');
  console.log(await txt(p, 500));
  await b.close();
};

async function agregarProducto(p, cantidad) {
  await p.getByRole('link', { name: 'Venta' }).first().click();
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
    '$' + dinero(116 * cantidad),
  );
}

PASOS.B = async () => {
  const { b, p } = await abrir(s.cajero);
  await agregarProducto(p, 2);
  await foto(p, 'B1-ticket');
  await p.keyboard.press('F9');
  await p.locator('.cobro').waitFor();
  await p.waitForTimeout(400);
  await foto(p, 'B2-cobro');
  const campo = p.locator('[data-forma="efectivo"] input');
  await campo.fill('300');
  await p.locator('[data-cambio]').waitFor();
  const cambioPantalla = await p.locator('[data-cambio]').innerText();
  await foto(p, 'B3-cambio');
  await campo.press('Enter');
  await p.locator('[data-registrado], [data-error-cobro], [data-error-general]').first().waitFor();
  await foto(p, 'B4-registrado');
  console.log(await txt(p, 900));
  console.log(
    'RESULTADO',
    JSON.stringify({
      cambioPantalla,
      cambioRegistrado: await p.locator('[data-cambio-registrado]').innerText(),
    }),
  );
  await p.locator('.cobro [data-nueva-venta]').click();
  await b.close();
};

PASOS.C = async () => {
  const { b, ctx, p } = await abrir(s.cajero);
  let cortado = false;
  await ctx.route('**/api/v1/pos/ventas', async (route) => {
    if (!cortado && route.request().method() === 'POST') {
      cortado = true;
      await route.fetch(); // el servidor sí registra la venta...
      await route.abort('connectionreset'); // ...pero la respuesta se pierde
    } else await route.continue();
  });
  await agregarProducto(p, 1);
  await p.keyboard.press('F9');
  await p.locator('.cobro').waitFor();
  await p.locator('[data-forma="efectivo"] input').press('Enter');
  await p.locator('.cobro [data-por-confirmar]').waitFor();
  await foto(p, 'C1-sin-respuesta');
  await p.locator('.cobro [data-reintentar]').click();
  await p.locator('.cobro [data-registrado]').waitFor();
  await foto(p, 'C2-repetido-registrado');
  console.log(
    'RESULTADO',
    JSON.stringify({
      cortado,
      texto: (await p.locator('.cobro [data-registrado]').innerText()).replace(/\s+/g, ' '),
    }),
  );
  await p.locator('.cobro [data-nueva-venta]').click();
  await b.close();
};

PASOS.E = async () => {
  const { b, p } = await abrir(s.cajero);
  await p.getByRole('link', { name: 'Crédito' }).first().click();
  await p.waitForTimeout(800);
  console.log(await txt(p, 500));
  await p.getByRole('link', { name: 'Abonos' }).first().click();
  await p.waitForTimeout(1000);
  await foto(p, 'E1-abonos');
  console.log(await txt(p, 900));
  await p.getByRole('button', { name: 'Registrar abono' }).click();
  await p.waitForTimeout(800);
  await foto(p, 'E2-formulario');
  await p.getByPlaceholder('Nombre, teléfono o identificador').last().fill('Transportes');
  await p.waitForTimeout(1200);
  await p.locator('ui-selector').last().locator('button, [role=combobox]').first().click();
  await p.getByRole('option', { name: /Transportes/ }).click();
  await p.waitForTimeout(1000);
  await foto(p, 'E3-cliente');
  console.log(await txt(p, 1500));
  await p.getByLabel('Importe del abono (pesos, con punto decimal)').fill('100');
  await p.getByRole('button', { name: 'Cobrar abono' }).click();
  await p.waitForTimeout(1000);
  await foto(p, 'E4-cobro-abono');
  await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
  await p.waitForTimeout(2500);
  await foto(p, 'E5-abono-registrado');
  console.log(await txt(p, 1500));
  await p.locator('.cobro [data-nueva-venta]').click();
  await p.locator('[data-abono-registrado]').waitFor();
  const registrado = (await p.locator('[data-abono-registrado]').innerText()).replace(/\s+/g, ' ');
  console.log('RESULTADO', JSON.stringify({ registrado }));
  await p
    .locator('[data-imprimir-abono]')
    .click()
    .catch(() => {});
  await p.waitForTimeout(800);
  await foto(p, 'E6-comprobante');
  console.log(await txt(p, 1500));
  await b.close();
};

PASOS.F = async () => {
  const { b, p } = await abrir(s.cajero);
  await p.getByRole('link', { name: 'Caja' }).first().click();
  await p.locator('[data-turno-abierto]').waitFor();
  await p.locator('[data-movimiento]').click();
  await p.waitForTimeout(700);
  await foto(p, 'F1-movimiento');
  console.log(await txt(p, 1200));
  console.log(
    JSON.stringify(
      await p
        .locator('input, select, [role=radio], [role=combobox]')
        .evaluateAll((l) =>
          l.map((i) => [i.tagName, i.type, i.id, i.getAttribute('aria-label'), i.value]),
        ),
    ),
  );
  await b.close();
};

const quiere = process.argv.slice(2);
for (const k of quiere) {
  console.log('=== paso', k);
  await PASOS[k]();
}
