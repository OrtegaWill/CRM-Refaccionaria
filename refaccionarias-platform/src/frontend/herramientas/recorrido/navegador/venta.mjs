// Guion de venta y caja (IT-049). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`.
import { entrar, foto, irA, limpio, observado, paso, texto } from './lib.mjs';

async function agregarProducto(p, cantidad) {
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
}

async function elegirCliente(p) {
  await p.keyboard.press('F3');
  await p.getByLabel('Buscar cliente').fill('Transportes');
  await p.waitForTimeout(900);
  await p.getByRole('button', { name: /Elegir a Transportes/ }).click();
  await p.locator('[data-cliente]', { hasText: 'Transportes' }).waitFor();
}

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = {}); // lo observado en pantalla, por paso
  const cajero = await entrar(navegador, 'cajero', s.cajero);
  const sup = await entrar(navegador, 'supervisor', s.supervisor);
  const p = cajero.p;

  await paso('A. Abrir turno con fondo de 500.00', async () => {
    await irA(p, 'Caja', 'Mi turno');
    await p.getByText('Abrir turno').first().waitFor();
    await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
    await p.getByRole('option', { name: /C1/ }).click();
    await p.getByLabel('Fondo inicial').fill('500');
    await foto(p, 'A1-abrir-turno');
    await p.getByRole('button', { name: 'Abrir turno' }).click();
    await p.locator('[data-turno-abierto]').waitFor();
    R.fondoEnPantalla = limpio(await p.locator('[data-fondo]').innerText());
    await foto(p, 'A2-turno-abierto');
  });

  await paso('B. Venta de contado: 2 piezas, paga 300.00, cambio 68.00', async () => {
    await agregarProducto(p, 2);
    await foto(p, 'B1-ticket');
    await p.keyboard.press('F9');
    await p.locator('.cobro').waitFor();
    await p.waitForTimeout(400);
    await foto(p, 'B2-cobro');
    const campo = p.locator('[data-forma="efectivo"] input');
    await campo.fill('300');
    await p.locator('[data-cambio]').waitFor();
    R.ventaContado = { cambioPantalla: limpio(await p.locator('[data-cambio]').innerText()) };
    await foto(p, 'B3-cambio');
    await campo.press('Enter');
    await p.locator('.cobro [data-registrado]').waitFor();
    R.ventaContado.registrado = limpio(await p.locator('.cobro [data-registrado]').innerText());
    R.ventaContado.cambioRegistrado = limpio(
      await p.locator('[data-cambio-registrado]').innerText(),
    );
    await foto(p, 'B4-registrado');
    await p.locator('.cobro [data-nueva-venta]').click();
  });

  await paso('C. Venta con el corte de red en mitad del cobro (sin duplicar)', async () => {
    let cortado = false;
    await cajero.ctx.route('**/api/v1/pos/ventas', async (route) => {
      if (!cortado && route.request().method() === 'POST') {
        cortado = true;
        observado.redCortadaAposta = true;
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
    R.ventaCorteDeRed = {
      cortado,
      texto: limpio(await p.locator('.cobro [data-registrado]').innerText()),
    };
    await foto(p, 'C2-repetido-registrado');
    await p.locator('.cobro [data-nueva-venta]').click();
    await cajero.ctx.unroute('**/api/v1/pos/ventas');
  });

  await paso(
    'D. Venta a crédito por pantalla: 3 piezas al cliente con línea de 5,000.00',
    async () => {
      await agregarProducto(p, 3);
      await p.locator('[data-a-credito]').waitFor();
      R.creditoPublico = await p.locator('[data-a-credito]').isDisabled(); // sin cliente: apagado
      R.creditoPublicoTexto = limpio(await p.locator('[data-credito-publico]').innerText());
      await foto(p, 'D1-credito-sin-cliente');
      await elegirCliente(p);
      await p.waitForFunction(() => !document.querySelector('[data-a-credito]')?.disabled);
      await foto(p, 'D2-credito-con-cliente');
      await p.locator('[data-a-credito]').click();
      await p.locator('[data-ultima-venta]').waitFor();
      R.ventaACredito = {
        aviso: limpio(await p.locator('[data-ultima-venta]').innerText()),
        abrioCobro: (await p.locator('.cobro').count()) > 0,
      };
      await foto(p, 'D3-credito-registrado');
    },
  );

  await paso('D2. El supervisor ve la línea y el saldo del cliente antes de vender', async () => {
    await agregarProducto(sup.p, 1);
    await elegirCliente(sup.p);
    await sup.p.locator('[data-linea-credito]').waitFor();
    R.lineaVistaPorSupervisor = limpio(await sup.p.locator('[data-linea-credito]').innerText());
    await foto(sup.p, 'D4-linea-de-credito');
    // El ticket del supervisor no se vende: se cancela (sin dejar nada).
    await sup.p.getByRole('button', { name: 'Cancelar venta' }).click();
    await sup.p.locator('.ui-dialogo').getByRole('button', { name: 'Cancelar venta' }).click();
    await sup.p.locator('[data-ticket-vacio]').waitFor();
  });

  await paso('E. Abono de 100.00 por caja', async () => {
    await irA(p, 'Crédito', 'Abonos');
    await p.waitForTimeout(1000);
    await foto(p, 'E1-abonos');
    await p.getByRole('button', { name: 'Registrar abono' }).click();
    await p.waitForTimeout(800);
    await p.getByPlaceholder('Nombre, teléfono o identificador').last().fill('Transportes');
    await p.waitForTimeout(1200);
    await p.locator('ui-selector').last().locator('button, [role=combobox]').first().click();
    await p.getByRole('option', { name: /Transportes/ }).click();
    await p.waitForTimeout(1000);
    await foto(p, 'E2-cliente');
    await p.getByLabel('Importe del abono (pesos, con punto decimal)').fill('100');
    await p.getByRole('button', { name: 'Cobrar abono' }).click();
    await p.locator('.cobro [data-forma="efectivo"] input').waitFor();
    await foto(p, 'E3-cobro-abono');
    await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
    await p.locator('.cobro [data-nueva-venta]').waitFor();
    await p.locator('.cobro [data-nueva-venta]').click();
    await p.locator('[data-abono-registrado]').waitFor();
    R.abono = limpio(await p.locator('[data-abono-registrado]').innerText());
    await foto(p, 'E4-abono-registrado');
    await p.locator('[data-listo]').click();
    await p.locator('[data-abono-registrado]').waitFor({ state: 'detached' });
  });

  await paso('F. Retiro de 150.00', async () => {
    await irA(p, 'Caja', 'Mi turno');
    await p.locator('[data-turno-abierto]').waitFor();
    await p.locator('[data-movimiento]').click();
    await p.locator('app-movimiento-dialogo').waitFor();
    await p.getByLabel('Importe').fill('150');
    await p
      .locator('app-movimiento-dialogo ui-selector')
      .locator('button, [role=combobox]')
      .first()
      .click();
    await p.getByRole('option', { name: /Retiro/ }).click();
    await foto(p, 'F1-retiro');
    await p.getByRole('button', { name: 'Registrar', exact: true }).click();
    await p.locator('app-movimiento-dialogo').waitFor({ state: 'detached' });
    await p.waitForTimeout(800);
    R.movimientos = limpio(await p.locator('[data-turno-abierto]').innerText());
    await foto(p, 'F2-movimiento-registrado');
  });

  await paso('G. Arqueo a ciegas: cuenta 798.00 y no ve lo esperado', async () => {
    await p.locator('[data-arqueo]').click();
    await p.locator('app-arqueo-dialogo').waitFor();
    await p
      .getByLabel(/^Contado en/)
      .first()
      .fill('798');
    await foto(p, 'G1-arqueo');
    await p.locator('[data-guardar-arqueo]').click();
    await p.locator('[data-arqueo-registrado]').waitFor();
    R.arqueoTexto = limpio(await p.locator('app-arqueo-dialogo').innerText());
    R.pantallaDelCajeroAntesDelCierre = [limpio(await texto(p, 6000))];
    await foto(p, 'G2-arqueo-registrado');
    await p
      .locator('app-arqueo-dialogo')
      .getByRole('button', { name: 'Cerrar', exact: true })
      .click();
    await p.locator('app-arqueo-dialogo').waitFor({ state: 'detached' });
  });

  await paso(
    'H. Corte con diferencia de 2.00: autoriza el supervisor desde su sesión',
    async () => {
      await p.locator('[data-corte]').click();
      await p.locator('app-corte-dialogo').waitFor();
      await p
        .getByLabel(/^Contado en/)
        .first()
        .fill('796');
      // Las formas sin importe se declaran en cero: vacías, el cierre pide confirmación (IT-348).
      for (const c of await p.getByLabel(/^Contado en/).all())
        if (!(await c.inputValue())) await c.fill('0');
      await foto(p, 'H1-corte');
      await p.locator('[data-cerrar-turno]').click();
      await p.locator('[data-reservada]').waitFor();
      R.reservadaTexto = limpio(await p.locator('[data-reservada]').innerText());
      R.pantallaDelCajeroAntesDelCierre.push(limpio(await texto(p, 6000)));
      await foto(p, 'H2-otra-persona-debe-autorizar');
      await p.locator('[data-reservada] [data-pendiente]').click();
      await p.locator('[data-corte-pendiente]').waitFor();
      R.pantallaDelCajeroAntesDelCierre.push(limpio(await texto(p, 6000)));
      await foto(p, 'H3-corte-pendiente');
      // El supervisor, en su propia sesión: Administración > Autorizaciones.
      const q = sup.p;
      await irA(q, 'Administración', 'Autorizaciones');
      await q
        .getByRole('button', { name: /Abrir la solicitud de Cajero/ })
        .first()
        .waitFor();
      R.bandejaDelSupervisor = limpio(await texto(q, 2000));
      await foto(q, 'H4-bandeja-del-supervisor');
      await q
        .getByRole('button', { name: /Abrir la solicitud de Cajero/ })
        .first()
        .click();
      await q.locator('[data-datos]').waitFor();
      R.solicitudDelSupervisor = limpio(await q.locator('[data-datos]').innerText());
      await foto(q, 'H5-solicitud');
      const motivo = q.getByLabel(/^Motivo/);
      if (await motivo.count()) await motivo.first().fill('Faltante de monedas, revisado en caja');
      await q.locator('[data-aprobar]').click();
      await q.waitForTimeout(1200);
      await foto(q, 'H6-aprobada');
      await q.keyboard.press('Escape');
      await q.locator('[data-datos]').waitFor({ state: 'detached' });
      // El cajero repite el cierre con los mismos datos.
      await p.locator('[data-cerrar-turno]').click();
      await p.locator('[data-corte-cerrado]').waitFor();
      R.corteCerradoDelCajero = limpio(await p.locator('[data-corte-cerrado]').innerText());
      R.cajeroDiferencias = await p.locator('[data-diferencia]').allInnerTexts();
      await foto(p, 'H7-turno-cerrado');
      await p.locator('[data-cerrar-corte]').click();
    },
  );

  await paso('I. El supervisor corta el turno de otro, con motivo', async () => {
    const q = sup.p;
    await irA(q, 'Caja', 'Turnos');
    await q.locator('[data-cortar-ajeno]').first().waitFor();
    await foto(q, 'I1-turnos');
    await q.locator('[data-cortar-ajeno]').first().click();
    await q.locator('app-corte-dialogo').waitFor();
    await q.getByLabel(/Motivo del corte/).fill('El cajero no se presentó al cierre');
    await q
      .getByLabel(/^Contado en/)
      .first()
      .fill('200');
    // Las formas sin importe se declaran en cero: vacías, el cierre pide confirmación (IT-348).
    for (const c of await q.getByLabel(/^Contado en/).all())
      if (!(await c.inputValue())) await c.fill('0');
    await foto(q, 'I2-corte-ajeno');
    await q.locator('[data-cerrar-turno]').click();
    await q.locator('[data-corte-cerrado]').waitFor();
    R.corteAjeno = limpio(await q.locator('[data-corte-cerrado]').innerText());
    await foto(q, 'I3-corte-ajeno-cerrado');
    await q.locator('[data-cerrar-corte]').click();
  });

  // IT-1246 (SPEC-FIN-001 §15): sin cobrar. El cobro pasa por el turno antes de pedir la autorización, y el del cajero ya se
  // cerró en H: se abre otro con fondo 0.00 (no es un turno cerrado ni mueve dinero). La autorización se cancela: no queda
  // abono, pago ni corte, y los totales del recorrido no cambian.
  // Va al final y no antes de H (decisión del 2026-12-29): el 428 deja en la bandeja del supervisor una solicitud pendiente
  // «de Cajero», y H abre la primera solicitud de Cajero de esa bandeja para aprobar el corte (y `comprobar` exige que sea la
  // de la diferencia). Antes de H, H podría abrir y aprobar la del descuento.
  await paso('J. Liquidar con descuento: resumen y 428 de autorización, sin cobrar', async () => {
    await irA(p, 'Caja', 'Mi turno');
    await p.waitForTimeout(800);
    if (!(await p.locator('[data-turno-abierto]').count())) {
      await p.locator('ui-selector button, ui-selector [role=combobox]').first().click();
      await p.getByRole('option', { name: /C1/ }).click();
      await p.getByLabel('Fondo inicial').fill('0');
      await p.getByRole('button', { name: 'Abrir turno' }).click();
      await p.locator('[data-turno-abierto]').waitFor();
    }
    await irA(p, 'Crédito', 'Abonos');
    await p.waitForTimeout(1000);
    await p.getByRole('button', { name: 'Registrar abono' }).click();
    await p.waitForTimeout(800);
    await p.getByPlaceholder('Nombre, teléfono o identificador').last().fill('Transportes');
    await p.waitForTimeout(1200);
    await p.locator('ui-selector').last().locator('button, [role=combobox]').first().click();
    await p.getByRole('option', { name: /Transportes/ }).click();
    await p.locator('[data-liquidar-con-descuento]').waitFor();
    await p.locator('[data-liquidar-con-descuento]').check();
    await p.locator('[data-descuento]').getByRole('radio', { name: 'Monto' }).click();
    await p.getByLabel('Monto del descuento (pesos, con punto decimal)').fill('10');
    await p.waitForFunction(() =>
      document.querySelector('[data-descuento-total]')?.textContent.includes('$10.00'),
    );
    const resumen = {
      saldo: limpio(await p.locator('[data-saldo-total]').innerText()),
      descuento: limpio(await p.locator('[data-descuento-total]').innerText()),
      aCobrar: limpio(await p.locator('[data-a-cobrar]').innerText()),
    };
    const cts = (t) => Math.round(Number(t.replace(/[^\d.]/g, '')) * 100);
    R.liquidacion = {
      ...resumen,
      cuadra: cts(resumen.saldo) - cts(resumen.descuento) === cts(resumen.aCobrar),
      avisoAutorizacion: limpio(await p.locator('[data-aviso-autorizacion]').innerText()),
    };
    await foto(p, 'J1-liquidar-con-descuento');
    await p.getByRole('button', { name: 'Cobrar abono' }).click();
    await p.locator('.cobro [data-forma="efectivo"] input').waitFor();
    await p.locator('.cobro [data-forma="efectivo"] input').press('Enter');
    // El servidor pide la autorización del descuento (428): se abre el diálogo y se cancela sin autorizar.
    const autorizacion = p.locator('.ui-dialogo', { hasText: 'Acceso del autorizador' });
    await autorizacion.waitFor();
    R.liquidacion.dialogoDeAutorizacion = limpio(await autorizacion.innerText());
    await foto(p, 'J2-autorizacion-del-descuento');
    await autorizacion.getByRole('button', { name: 'Cancelar' }).click();
    await autorizacion.waitFor({ state: 'detached' });
    await p.locator('.cobro').waitFor({ state: 'detached' });
    R.liquidacion.sinAutorizar = limpio(await p.locator('[data-aviso]').first().innerText());
    await foto(p, 'J3-descuento-sin-autorizar');
    await p.keyboard.press('Escape');
    const descartar = p
      .locator('.ui-dialogo')
      .getByRole('button', { name: /Descartar|Salir|Cerrar/ });
    if (await descartar.count()) await descartar.first().click();
  });
}
