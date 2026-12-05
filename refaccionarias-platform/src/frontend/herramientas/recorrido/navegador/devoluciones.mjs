// Guion de devoluciones (IT-054, parte 2). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Dos cajeros (copias del rol de
// origen Cajero) y un supervisor que autoriza en la terminal de quien pide. Nunca `page.goto`. Todo lo vendido lo dejó la siembra
// por la API; aquí se cancela, se devuelve y se reembolsa por pantalla.
import { autorizarAqui, entrar, foto, irA, limpio, observado, paso } from './lib.mjs';

const elegirEn = async (p, etiqueta, opcion) => {
  await p.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion }).first().click();
};

/** Cierra el panel del documento que haya quedado abierto (Escape) antes de navegar. */
const cerrarPanel = async (p) => {
  await p.keyboard.press('Escape');
  await p.waitForTimeout(500);
};
const dinero = (t) => (t.match(/\d[\d,]*\.\d\d/)?.[0] ?? '').replace(/,/g, '');

async function abrirDocumento(p, folio) {
  await cerrarPanel(p);
  await irA(p, 'Ventas', 'Documentos');
  await p.getByLabel('Folio', { exact: true }).fill(folio);
  const ver = p.getByRole('button', { name: `Ver documento ${folio}` });
  await ver.waitFor();
  await ver.click();
  await p.locator('[data-total-documento]').waitFor();
}

/** Pide la autorización de otra persona (el supervisor la escribe en esta terminal) y la envía. */
async function autorizar(p, R, motivo) {
  await autorizarAqui(p, R.supervisor, motivo);
  R.cuentaAut += 1;
  R.autorizaciones = R.cuentaAut;
  await p.locator('[data-autorizar]').click();
}

/** Llena la devolución: cantidades y destinos por línea (la primera), resolución y motivo; deja al servidor calcular. */
async function llenarDevolucion(p, { cantidad, destino = 'Regresa a la venta', resolucion }) {
  await p.locator('[data-devolver]').first().click(); // el botón «Devolver» del detalle
  await p.locator('[data-lineas]').waitFor();
  await p.locator('input[data-devolver]').first().fill(String(cantidad));
  await elegirEn(p, /Destino de/, destino);
  if (resolucion === 'saldoFavor') await p.getByRole('radio', { name: 'Saldo a favor' }).click();
  await p.locator('[data-importe-devolucion]').waitFor();
  await elegirEn(p, 'Motivo de la devolución', 'Devolución de prueba');
}
/** Escribe la referencia de cada reembolso electrónico que la pantalla pida (BR-POS-002). */
const referencias = async (p) => {
  for (const campo of await p.getByLabel(/Referencia del reembolso con/).all())
    await campo.fill('REF-DEV-R');
};
const renglones = async (p) =>
  Promise.all(
    (await p.locator('[data-renglon-reembolso]').all()).map(async (r) => {
      const texto = limpio(await r.innerText());
      return { texto, importe: texto.match(/\$([\d,]+\.\d\d)/)?.[1].replace(/,/g, '') };
    }),
  );

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { autorizaciones: 0, autorizacionesSinConsumir: 0 });
  R.supervisor = s.supervisor;
  R.cuentaAut = 0;
  const c1 = await entrar(navegador, 'cajero1', s.cajero1);
  const c2 = await entrar(navegador, 'cajero2', s.cajero2);
  const p = c1.p;
  const F = s.folios;

  await paso('A. Cancelar la venta del día con reembolso (autoriza otra persona)', async () => {
    await abrirDocumento(p, F.v1);
    await p.locator('[data-cancelar]').click();
    await p.locator('[data-reembolso]').waitFor();
    await elegirEn(p, 'Motivo de la cancelación', 'Cancelación de prueba');
    await foto(p, 'A1-cancelar');
    await p.locator('[data-cancelar-venta]').click();
    await autorizar(p, R, 'Error de captura, se cancela');
    await p.locator('[data-cancelada]').waitFor();
    R.v1 = {
      reembolsadoPantalla: limpio(await p.locator('[data-reembolsado]').innerText()).replace(
        /[^\d.]/g,
        '',
      ),
    };
    await foto(p, 'A2-cancelada');
    await p.locator('[data-listo]').click();
  });

  await paso(
    'B. Devolver una pieza de una venta con tarjeta y efectivo con cambio, y luego el resto',
    async () => {
      await abrirDocumento(p, F.v2);
      await llenarDevolucion(p, { cantidad: 1 });
      await referencias(p);
      await p.locator('[data-reembolso]').waitFor();
      R.v2 = { primera: { renglones: await renglones(p) } };
      await foto(p, 'B1-devolucion-parcial');
      await p.locator('[data-registrar]').click();
      await autorizar(p, R, 'Devolución parcial autorizada');
      await p.locator('[data-devuelta]').waitFor();
      await foto(p, 'B2-devuelta');
      await p.locator('[data-listo]').click();
      await p.locator('[data-total-documento]').waitFor();
      await llenarDevolucion(p, { cantidad: 2 });
      await p.locator('[data-renglon-reembolso]').first().waitFor(); // uno o dos: el servidor no ordena los pagos
      await referencias(p);
      R.v2.segunda = { renglones: await renglones(p) };
      await foto(p, 'B3-devolucion-del-resto');
      await p.locator('[data-registrar]').click();
      await autorizar(p, R, 'Devolución del resto autorizada');
      await p.locator('[data-devuelta]').waitFor();
      await foto(p, 'B4-devuelta-total');
      await p.locator('[data-listo]').click();
    },
  );

  await paso('C. Devolver a saldo a favor y usarlo en otra venta', async () => {
    await abrirDocumento(p, F.v3);
    await llenarDevolucion(p, { cantidad: 1, resolucion: 'saldoFavor' });
    await foto(p, 'C1-saldo-a-favor');
    await p.locator('[data-registrar]').click();
    await autorizar(p, R, 'Devolución a saldo a favor');
    await p.locator('[data-devuelta]').waitFor();
    R.v3 = {
      saldoFavorPantalla: limpio(await p.locator('[data-saldo-favor]').innerText()).replace(
        /[^\d.]/g,
        '',
      ),
    };
    await foto(p, 'C2-saldo-generado');
    await p.locator('[data-listo]').click();
    await cerrarPanel(p);
    await irA(p, 'Caja', 'Pendientes de cobro');
    await p.getByLabel('Folio o cliente').fill(F.v4);
    const aplicar = p.getByRole('button', { name: `Aplicar saldo a favor a ${F.v4}` });
    await aplicar.waitFor();
    await aplicar.click();
    await p.locator('[data-aplicar]').waitFor();
    await p.waitForTimeout(500);
    await foto(p, 'C3-aplicar-saldo');
    await p.getByLabel('Importe a aplicar').fill('116');
    await p.locator('[data-aplicar]').click();
    await p.locator('[data-aplicado]').waitFor();
    R.v4 = { aplicado: '116.00' };
    await foto(p, 'C4-saldo-aplicado');
    await p.locator('[data-listo]').click();
  });

  await paso('D. Venta a crédito ya abonada: solo saldo a favor', async () => {
    await abrirDocumento(p, F.v5);
    await llenarDevolucion(p, { cantidad: 3 });
    await p.locator('[data-no-alcanza]').waitFor();
    R.v5 = { errorReembolso: limpio(await p.locator('[data-no-alcanza]').innerText()) };
    // Con lo que no alcanza, la pantalla no deja registrar en dinero.
    R.v5.registrarDeshabilitado = await p.locator('[data-registrar]').isDisabled();
    await foto(p, 'D1-solo-saldo-a-favor');
    await p.getByRole('radio', { name: 'Saldo a favor' }).click();
    await p.locator('[data-importe-devolucion]').waitFor();
    await p.locator('[data-registrar]').click();
    await autorizar(p, R, 'Devolución de venta a crédito');
    await p.locator('[data-devuelta]').waitFor();
    R.v5.saldoFavorPantalla = limpio(await p.locator('[data-saldo-favor]').innerText()).replace(
      /[^\d.]/g,
      '',
    );
    await foto(p, 'D2-credito-devuelto');
    await p.locator('[data-listo]').click();
  });

  await paso('E. Pieza dañada al almacén no vendible, con reembolso', async () => {
    await abrirDocumento(p, F.v6);
    await llenarDevolucion(p, { cantidad: 1, destino: 'No vendible' });
    await p.locator('[data-reembolso]').waitFor();
    await foto(p, 'E1-pieza-danada');
    await p.locator('[data-registrar]').click();
    await autorizar(p, R, 'Pieza dañada de fábrica');
    await p.locator('[data-devuelta]').waitFor();
    await foto(p, 'E2-danada-registrada');
    await p.locator('[data-listo]').click();
  });

  await paso('F. Corte de red al reembolsar: sin duplicar', async () => {
    await abrirDocumento(p, F.v7);
    R.v7 = { cortado: false, sinRespuesta: false };
    await c1.ctx.route('**/api/v1/pos/reembolsos', async (route) => {
      if (R.v7.cortado || route.request().method() !== 'POST') return route.continue();
      const r = await route.fetch();
      if (r.status() === 428) return route.fulfill({ response: r });
      R.v7.cortado = true;
      observado.redCortadaAposta = true;
      return route.abort('connectionreset'); // el servidor sí registró; la respuesta se pierde
    });
    await llenarDevolucion(p, { cantidad: 1 });
    await p.locator('[data-reembolso]').waitFor();
    await p.locator('[data-registrar]').click();
    await autorizar(p, R, 'Devolución con corte de red');
    await p.locator('[data-por-confirmar]').waitFor();
    R.v7.sinRespuesta = true;
    await foto(p, 'F1-sin-respuesta');
    await p.locator('[data-reintentar]').click();
    await p.locator('[data-devuelta]').waitFor();
    await foto(p, 'F2-reintento-registrado');
    await c1.ctx.unroute('**/api/v1/pos/reembolsos');
    await p.locator('[data-listo]').click();
  });

  await paso('G. La misma devolución por dos cajeros a la vez: solo entra una', async () => {
    const q = c2.p;
    await abrirDocumento(p, F.v8);
    await abrirDocumento(q, F.v8);
    await llenarDevolucion(p, { cantidad: 2 });
    await llenarDevolucion(q, { cantidad: 2 });
    await p.locator('[data-reembolso]').waitFor();
    await q.locator('[data-reembolso]').waitFor();
    await p.locator('[data-registrar]').click();
    await autorizar(p, R, 'Devolución del primer cajero');
    await p.locator('[data-devuelta]').waitFor();
    await foto(p, 'G1-primer-cajero');
    // El segundo cajero tenía el documento viejo: el servidor la rechaza y la pantalla dice qué pasó.
    observado.conflictoAposta = true; // el 409 de la versión vieja lo provoca el guion
    await q.locator('[data-registrar]').click();
    // El servidor revisa la versión del documento y los topes antes de pedir autorización (SPEC-VEN-003 §5.1): el segundo cajero
    // recibe el rechazo sin que nadie tenga que autorizar nada.
    await q.locator('[data-error], [data-topes]').first().waitFor();
    R.v8 = {
      segundoVioAviso: true,
      segundoTexto: limpio(await q.locator('[data-error], [data-topes]').first().innerText()),
    };
    await foto(q, 'G2-segundo-cajero');
    await p.locator('[data-listo]').click();
  });

  await paso('H. Corte de caja que cuadra al centavo', async () => {
    await cerrarPanel(p);
    await irA(p, 'Caja', 'Mi turno');
    await p.locator('[data-turno-abierto]').waitFor();
    await p.locator('[data-corte]').click();
    await p.locator('app-corte-dialogo').waitFor();
    await p
      .getByLabel(/^Contado en/)
      .first()
      .fill(s.declarado);
    // Las formas sin importe se declaran en cero: vacías, el cierre pide confirmación (IT-348).
    for (const c of await p.getByLabel(/^Contado en/).all())
      if (!(await c.inputValue())) await c.fill('0');
    await foto(p, 'H1-corte');
    await p.locator('[data-cerrar-turno]').click();
    await p.locator('[data-corte-cerrado]').waitFor();
    R.corte = { diferencias: await p.locator('[data-diferencia]').allInnerTexts() };
    await foto(p, 'H2-turno-cerrado');
    await p.locator('[data-cerrar-corte]').click();
  });
}
