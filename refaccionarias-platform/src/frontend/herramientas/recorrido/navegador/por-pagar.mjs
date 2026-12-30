// Guion de por pagar (IT-1230; SPEC-FIN-002 §6 flujos 1 a 5). Corre DENTRO del contenedor de Playwright: ver `guion.mjs`. Quien paga
// (copia de Administrativo) programa, paga, intenta pagar de más, intenta cancelar en Compras, pide la reversa y consulta el estado de
// cuenta; quien autoriza escribe su acceso en la terminal de quien paga. Solo clics y teclado: nunca `page.goto`.
// Tras cada paso se LEE la API con la misma sesión de la pantalla (las cabeceras que la propia aplicación manda) para que
// `comprobar` compare pantalla, API y cálculo propio en el mismo momento; esas lecturas no navegan ni escriben nada.
import { autorizarAqui, entrar, foto, irA, limpio, observado, paso } from './lib.mjs';

/** El 422 que el guion provoca a propósito (pagar de más, cancelar con aplicaciones, autorizarse a sí mismo) no es un error de consola. */
const CONSOLA_422 = /\b422 \(Unprocessable/;

export async function recorrer({ navegador, siembra: s }) {
  const R = (observado.datos = { api: {}, pantalla: {} });
  const quien = await entrar(navegador, 'pagador', s.pagador);
  const p = quien.p;
  const [d1, d2] = s.documentos;

  // Las cabeceras de la sesión tal como la aplicación las manda (la renovación del token las actualiza).
  const cabeceras = {};
  p.on('request', (r) => {
    if (!r.url().startsWith(s.api)) return;
    const h = r.headers();
    if (h.authorization) cabeceras.authorization = h.authorization;
    if (h['x-dispositivo']) cabeceras['x-dispositivo'] = h['x-dispositivo'];
  });
  async function leer(ruta) {
    const r = await quien.ctx.request.get(s.api + ruta, { headers: cabeceras });
    if (r.status() !== 200) throw new Error(`GET ${ruta} -> ${r.status()}`);
    return r.json();
  }
  /** Lo que dice la API en este momento: los dos documentos (con su libro), los pagos del proveedor y el documento 1 de COM. */
  async function fotoApi(nombre) {
    try {
      const docs = [];
      for (const d of s.documentos) docs.push(await leer(`/fin/por-pagar/${d.porPagarId}`));
      const pagos = (
        await leer(`/fin/pagos-proveedor?proveedorId=${s.proveedor.id}&pagina=1&tamano=50`)
      ).datos;
      const com1 = await leer(`/com/documentos-proveedor/${d1.comId}`);
      R.api[nombre] = { docs, pagos, com1: { estado: com1.estado, version: com1.version } };
    } catch (e) {
      R.api[nombre] = { error: String(e?.message ?? e) };
    }
  }
  /** Espera una respuesta de la API mientras hace `accion`; devuelve estado y cuerpo. */
  async function respuesta(metodo, patron, accion, condicion = () => true) {
    const [r] = await Promise.all([
      p.waitForResponse(
        (x) => x.request().method() === metodo && patron.test(x.url()) && condicion(x),
      ),
      accion(),
    ]);
    let cuerpo = null;
    try {
      cuerpo = await r.json();
    } catch {
      /* sin cuerpo */
    }
    return { estado: r.status(), cuerpo };
  }
  /** Cuenta las peticiones de un tipo mientras dura `accion` (para saber que la pantalla no mandó nada). */
  async function envios(metodo, patron, accion) {
    let n = 0;
    const contar = (r) => {
      if (r.method() === metodo && patron.test(r.url())) n++;
    };
    p.on('request', contar);
    await accion();
    await p.waitForTimeout(800);
    p.off('request', contar);
    return n;
  }
  const filaDe = (folio) => p.locator('[role=row].fila:not(.encabezado)', { hasText: folio });
  const panel = (selector) => p.locator(selector);

  /** Por pagar, recién abierta: importe y saldo de cada documento como los pinta la lista. */
  async function leerPorPagar(nombre) {
    await irA(p, 'Crédito', 'Por pagar');
    await p.getByRole('heading', { name: 'Por pagar', level: 2, exact: true }).waitFor();
    const pantalla = {};
    for (const d of s.documentos) {
      await filaDe(d.folio).first().waitFor();
      const importes = limpio(await filaDe(d.folio).first().innerText()).match(
        /-?\$[\d,]+\.\d{2,4}/g,
      );
      pantalla[d.folio] = { importe: importes?.[0] ?? null, saldo: importes?.[1] ?? null };
    }
    R.pantalla[nombre] = pantalla;
  }

  /** Elige un proveedor en un formulario (buscador y lista aparte). */
  async function elegirProveedor(zona) {
    const buscar = zona.getByPlaceholder('Nombre, teléfono o identificador');
    await buscar.fill('Proveedora de Cuentas');
    await buscar.press('Enter');
    await p.waitForTimeout(900);
    await zona.getByRole('combobox', { name: 'Proveedor', exact: true }).click();
    await p.getByRole('option', { name: s.proveedor.nombre }).first().click();
  }
  async function elegirEn(zona, etiqueta, opcion) {
    await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
    await p.getByRole('option', { name: opcion }).first().click();
  }
  /** Abre «Registrar pago» con el proveedor y la forma de pago; espera a que carguen sus documentos abiertos. */
  async function abrirPago() {
    await irA(p, 'Crédito', 'Pagos a proveedores');
    await p.locator('[data-nuevo]').click();
    const f = panel('app-pago-proveedor-formulario');
    await f.waitFor();
    await elegirProveedor(f.locator('app-selector-tercero'));
    await f.getByText('Documentos abiertos').waitFor();
    await f.getByLabel(new RegExp(`^A ${d2.folio} `)).waitFor();
    await elegirEn(f, 'Forma de pago', s.formaPago);
    return f;
  }

  await paso('A. Lo que se debe al empezar y la programación del documento 1', async () => {
    await leerPorPagar('inicio');
    await fotoApi('inicio');
    await foto(p, 'PP1-por-pagar');
    await filaDe(d1.folio).first().dblclick();
    const det = panel('app-por-pagar-detalle');
    await det.locator('[data-documento]').waitFor();
    const campo = det.getByLabel('Fecha de pago programada (AAAA-MM-DD; vacía la quita)');
    // Una fecha imposible no se manda: la pantalla la marca.
    await campo.fill('2026-02-31');
    const intentos = await envios('PUT', /\/fin\/por-pagar\/[^/]+\/programacion$/, () =>
      det.locator('[data-guardar]').click(),
    );
    R.programacion = {
      envioConImposible: intentos,
      errorImposible:
        limpio(await det.innerText()).match(/Escrib[ae] una fecha real[^.]*\./)?.[0] ?? '',
      // Falla de producto pendiente (al coordinador): la fecha programada se escribe sin calendario. Se anota, no se arregla.
      calendarioEnDetalle: await det.locator('input[data-calendario]').count(),
    };
    await foto(p, 'PP2-fecha-imposible');
    await campo.fill(s.fechaProgramada);
    await respuesta('PUT', /\/fin\/por-pagar\/[^/]+\/programacion$/, () =>
      det.locator('[data-guardar]').click(),
    );
    await det.waitFor({ state: 'detached' });
    // El detalle, abierto de nuevo, dice la fecha guardada.
    await filaDe(d1.folio).first().dblclick();
    await det.locator('[data-programada]').waitFor();
    R.programacion.enDetalle = limpio(await det.locator('[data-programada]').innerText());
    await foto(p, 'PP3-programado');
    await det.locator('[data-cerrar]').click();
    await det.waitFor({ state: 'detached' });
    // El filtro «Programado hasta» con el calendario; al vaciarlo vuelven los dos (volver a «Todos»).
    const filtro = p.locator('app-campo-fecha', { hasText: 'Programado hasta' });
    await respuesta(
      'GET',
      /\/fin\/por-pagar\?/,
      () => filtro.locator('input[data-calendario]').fill(s.fechaProgramada),
      (x) => x.url().includes('programadoHasta='),
    );
    R.programacion.calendarioEscribe = await filtro
      .locator('input:not([data-calendario])')
      .first()
      .inputValue();
    await filaDe(d1.folio).first().waitFor();
    await p.waitForTimeout(500);
    R.programacion.conFiltro = await folios();
    await foto(p, 'PP4-filtro-programado');
    await respuesta(
      'GET',
      /\/fin\/por-pagar\?/,
      () => filtro.locator('input:not([data-calendario])').first().fill(''),
      (x) => !x.url().includes('programadoHasta='),
    );
    await filaDe(d2.folio).first().waitFor();
    R.programacion.sinFiltro = await folios();
    await leerPorPagar('programado');
    await fotoApi('programado');
  });

  async function folios() {
    const textos = await p.locator('[role=row].fila:not(.encabezado)').allInnerTexts();
    return [d1.folio, d2.folio].filter((f) => textos.some((t) => t.includes(f)));
  }

  await paso('B. Un pago: el documento 1 completo y el 2 en parte', async () => {
    const f = await abrirPago();
    await f.getByLabel('Importe del pago (pesos, con punto decimal)').fill(s.montos.pago);
    await f.getByLabel('Referencia (opcional)').fill('REF-INVENTADA-1230');
    await f.getByLabel(new RegExp(`^A ${d1.folio} `)).fill(d1.importe);
    await f.getByLabel(new RegExp(`^A ${d2.folio} `)).fill(s.montos.parcial);
    await foto(p, 'PP5-pago-repartido');
    R.registro = await respuesta('POST', /\/fin\/pagos-proveedor$/, () =>
      f.locator('[data-guardar]').click(),
    );
    await f.waitFor({ state: 'detached' });
    await filaDe('REF-INVENTADA-1230').first().waitFor();
    await foto(p, 'PP6-pago-registrado');
    await leerPorPagar('pagado');
    await fotoApi('pagado');
    await foto(p, 'PP7-por-pagar-tras-pago');
  });

  await paso(
    'C. Un pago mayor que lo que se debe: la pantalla y el servidor lo rechazan',
    async () => {
      const f = await abrirPago();
      // Falla de producto pendiente (al coordinador): «Fecha del pago» se escribe sin calendario. Se anota, no se arregla.
      R.calendarioEnPago = await f.locator('input[data-calendario]').count();
      await f.getByLabel('Importe del pago (pesos, con punto decimal)').fill(s.montos.excedido);
      // 1) Repartido a mano más que el saldo: lo frena la pantalla y no sale nada.
      const reparto = f.getByLabel(new RegExp(`^A ${d2.folio} `));
      await reparto.fill(s.montos.excedido);
      const local = await envios('POST', /\/fin\/pagos-proveedor$/, () =>
        f.locator('[data-guardar]').click(),
      );
      R.excedido = {
        local: {
          envios: local,
          texto:
            limpio(await f.innerText()).match(/No puede ser mayor que su saldo[^)]*\)/)?.[0] ?? '',
        },
      };
      await foto(p, 'PP8-reparto-mayor-que-saldo');
      // 2) Sin reparto, el servidor aplica a lo más antiguo y rechaza el excedente (422 con lo que se debe).
      await reparto.fill('');
      await fotoApi('antesExcedido');
      observado.esperadoConsola = CONSOLA_422;
      const r = await respuesta('POST', /\/fin\/pagos-proveedor$/, () =>
        f.locator('[data-guardar]').click(),
      );
      await f.locator('[data-error]').waitFor();
      observado.esperadoConsola = null;
      Object.assign(R.excedido, r, {
        pantalla: limpio(await f.locator('[data-error]').innerText()),
      });
      await foto(p, 'PP9-pago-excedido');
      await fotoApi('excedido');
      await f.locator('[data-cancelar]').click();
      await p.getByRole('button', { name: 'Descartar', exact: true }).click();
      await f.waitFor({ state: 'detached' });
      await leerPorPagar('excedido');
    },
  );

  await paso('D. Cancelar en Compras el documento 1, que tiene aplicaciones', async () => {
    await irA(p, 'Compras', 'Documentos del proveedor');
    await p
      .getByRole('button', { name: `Ver documento ${d1.folio}` })
      .first()
      .click();
    const det = panel('app-documento-proveedor-detalle');
    await det.locator('[data-cancelar-documento]').click();
    await elegirEn(det, 'Motivo', s.motivoCancelacion);
    await fotoApi('antesCancelacion');
    observado.esperadoConsola = CONSOLA_422;
    const r = await respuesta('POST', /\/com\/documentos-proveedor\/[^/]+\/cancelar$/, () =>
      det.locator('[data-confirmar]').click(),
    );
    await det.locator('[data-error]').first().waitFor();
    observado.esperadoConsola = null;
    R.cancelacion = {
      ...r,
      pantalla: limpio(await det.locator('[data-error]').first().innerText()),
    };
    await foto(p, 'PP10-cancelar-con-aplicaciones');
    await fotoApi('cancelacion');
    await det.locator('[data-volver]').click();
    await p.keyboard.press('Escape');
    await det.waitFor({ state: 'detached' });
    await leerPorPagar('cancelacion');
  });

  await paso(
    'E. Revertir el pago: quien paga no se autoriza; otra persona sí, y es total',
    async () => {
      await irA(p, 'Crédito', 'Pagos a proveedores');
      await filaDe('REF-INVENTADA-1230').first().locator('[data-revertir]').click();
      const f = panel('app-pago-proveedor-reversa');
      await f.waitFor();
      await elegirEn(f, 'Motivo de la reversa', s.motivoReversa);
      await fotoApi('antesReversa');
      R.reversaPedida = await respuesta('POST', /\/fin\/pagos-proveedor\/[^/]+\/revertir$/, () =>
        f.locator('[data-revertir]').click(),
      );
      const dialogo = panel('app-dialogo-autorizacion');
      // Quien paga escribe su propio acceso: BR-CORE-011 lo rechaza.
      await autorizarAqui(p, s.pagador, 'Lo capturé mal');
      observado.esperadoConsola = CONSOLA_422;
      R.reversaPropia = await respuesta('POST', /\/core\/autorizaciones\/[^/]+\/aprobar$/, () =>
        dialogo.locator('[data-autorizar]').click(),
      );
      await dialogo.locator('[data-error]').waitFor();
      observado.esperadoConsola = null;
      R.reversaPropia.pantalla = limpio(await dialogo.locator('[data-error]').innerText());
      await foto(p, 'PP11-reversa-sin-otra-persona');
      await fotoApi('reversaPropia');
      // Otra persona, en la misma terminal.
      await autorizarAqui(p, s.autorizador, 'Pago capturado por error');
      const hecha = p.waitForResponse(
        (x) =>
          x.request().method() === 'POST' &&
          /\/fin\/pagos-proveedor\/[^/]+\/revertir$/.test(x.url()) &&
          x.status() !== 428,
      );
      R.reversaAutorizada = await respuesta('POST', /\/core\/autorizaciones\/[^/]+\/aprobar$/, () =>
        dialogo.locator('[data-autorizar]').click(),
      );
      R.reversaHecha = { estado: (await hecha).status() };
      await f.waitFor({ state: 'detached' });
      await filaDe('REF-INVENTADA-1230').filter({ hasText: 'Revertido' }).first().waitFor();
      await foto(p, 'PP12-pago-revertido');
      await leerPorPagar('revertido');
      await fotoApi('revertido');
    },
  );

  await paso('F. Estado de cuenta del proveedor, sin periodo y con periodo', async () => {
    await irA(p, 'Crédito', 'Estado de cuenta de proveedores');
    const pagina = panel('app-estado-cuenta-proveedor');
    const combo = pagina
      .locator('app-selector-tercero ui-selector')
      .first()
      .locator('input, [role=combobox]')
      .first();
    await combo.click();
    await respuesta(
      'GET',
      /\/ter\/terceros/,
      () => combo.fill('Proveedora de Cuentas'),
      (x) => x.url().includes('Proveedora'),
    );
    await p.waitForTimeout(500);
    await p.getByRole('option', { name: s.proveedor.nombre, exact: true }).click();
    R.estadoCuenta = {};
    const consultar = async (clave) => {
      const pedida = p.waitForRequest((r) => r.url().includes('/fin/por-pagar/estado-cuenta/'));
      await pagina.locator('[data-consultar]').click();
      const ruta = (await pedida).url().replace(s.api, '');
      await pagina.locator('[data-resumen]').waitFor();
      const filas = [];
      for (const fila of await pagina.locator('tr[data-movimiento]').all()) {
        const [fecha, tipo, folio, referencia, cargo, abono, saldo] = (
          await fila.locator('td').allInnerTexts()
        ).map(limpio);
        filas.push({ fecha, tipo, folio, referencia, cargo, abono, saldo });
      }
      R.estadoCuenta[clave] = {
        ruta,
        saldoInicial: limpio(await pagina.locator('[data-saldo-inicial]').innerText()),
        saldoFinal: limpio(await pagina.locator('[data-saldo-final]').innerText()),
        filas,
      };
    };
    await consultar('sinPeriodo');
    await foto(p, 'PP13-estado-de-cuenta');
    // «Desde» con el calendario y «Hasta» escrito: hoy en los dos.
    await pagina
      .locator('app-campo-fecha', { hasText: 'Desde' })
      .locator('input[data-calendario]')
      .fill(s.hoy);
    await pagina
      .locator('app-campo-fecha', { hasText: 'Hasta' })
      .locator('input:not([data-calendario])')
      .first()
      .fill(s.hoy);
    await consultar('conPeriodo');
    await foto(p, 'PP14-estado-de-cuenta-periodo');
  });
}
