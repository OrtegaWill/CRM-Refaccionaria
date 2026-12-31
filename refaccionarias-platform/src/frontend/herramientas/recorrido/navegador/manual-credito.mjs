// Guion del capítulo de CRÉDITO del recorrido «manual» (IT-1314; DEC-345): capturas de los capítulos `credito-y-cobranza/` y
// `cuentas-por-pagar/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que
// necesita (el cliente a crédito con sus documentos, el cliente con saldo a favor, el archivo de saldos iniciales, el
// proveedor con sus facturas, su nota de crédito y un pago) lo deja `manual-credito.mjs` (`preparar`). Entra una sola persona,
// el supervisor (copia del Administrador de empresa: crédito, abonos, cobro, saldos iniciales y cuentas por pagar). Se llega a
// cada pantalla con clics (`page.goto` solo en la entrada, dentro de `entrar`) y cada captura se toma con `capturaManual`
// con el nombre que ya citan los capítulos.
//
// El guion no registra dinero: el abono y el pago a proveedor se llenan, se fotografían y se cierran con «Cancelar». Lo único
// que guarda es la simulación de saldos iniciales (no escribe saldos: deja una carga «simulada», como en el producto). Por eso
// ningún 4xx es provocado y no se disculpa ninguno en la consola.
//
// Ninguna captura de la ficha IT-1314 es † ni espera otra ficha: `DAGA_CON_VISTO_BUENO` y `ESPERAN_FICHA` quedan vacías, con
// el mismo mecanismo de los demás capítulos para apagar una si aparece un defecto de producto. No importa `playwright-core` ni
// `lib.mjs` al cargarse, para probarlo en Node (`manual-credito.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const CRE = 'credito-y-cobranza';
const CXP = 'cuentas-por-pagar';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1314 (carpeta, nombre, ruta y el texto alternativo con que la cita el
 * capítulo). La ruta es la de la página que queda a la vista: el panel del abono y el del pago no la cambian.
 */
export const CAPTURAS = Object.freeze(
  [
    [CRE, '01-por-cobrar', '/credito/por-cobrar', 'Documentos por cobrar con su vencimiento'],
    [
      CRE,
      '02-credito-del-cliente',
      '/credito/clientes',
      'Crédito de un cliente con límite, plazo, saldo y disponible',
    ],
    [CRE, '03-abono', '/credito/abonos', 'Formulario de abono con los documentos del cliente'],
    [CRE, '04-estado-de-cuenta', '/credito/estado-cuenta', 'Estado de cuenta de un cliente'],
    [CRE, '05-saldos-a-favor', '/credito/saldos-favor', 'Saldos a favor de un cliente'],
    [
      CRE,
      '06-saldos-iniciales',
      '/credito/saldos-iniciales',
      'Carga de saldos iniciales con su simulación',
    ],
    [CXP, '01-por-pagar', '/credito/por-pagar', 'Lista de documentos por pagar con sus filtros'],
    [
      CXP,
      '02-pago-a-proveedor',
      '/credito/pagos-proveedor',
      'Formulario para registrar un pago a proveedor',
    ],
    [
      CXP,
      '03-saldos-a-favor-proveedor',
      '/credito/saldos-favor-proveedor',
      'Lista de saldos a favor de proveedores',
    ],
    [
      CXP,
      '04-estado-de-cuenta-proveedor',
      '/credito/estado-cuenta-proveedor',
      'Estado de cuenta de un proveedor',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/** Las capturas † que el coordinador aprobó por escrito (`carpeta/nombre`). La ficha IT-1314 no tiene ninguna †. */
export const DAGA_CON_VISTO_BUENO = Object.freeze([]);

/**
 * Capturas que esperan otra ficha antes de tomarse (`carpeta/nombre` → por qué). Hoy ninguna: al aparecer un defecto de
 * producto que impida una captura, se apaga aquí con su motivo en lugar de rodearlo.
 */
export const ESPERAN_FICHA = Object.freeze({});

const claveDe = (x) => `${x.carpeta}/${x.nombre}`;

/** Las capturas que se toman en esta corrida, en orden. */
export function capturasHabilitadas({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (!x.daga || daga.includes(claveDe(x))) && !Object.hasOwn(esperan, claveDe(x)),
  );
}

/** Las que quedan pendientes (preparadas y apagadas), con su motivo. */
export function capturasPendientes({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (x.daga && !daga.includes(claveDe(x))) || Object.hasOwn(esperan, claveDe(x)),
  ).map((x) => ({
    carpeta: x.carpeta,
    nombre: x.nombre,
    motivo: Object.hasOwn(esperan, claveDe(x))
      ? esperan[claveDe(x)]
      : '† espera el visto bueno del coordinador',
  }));
}

// ——— Ayudas de pantalla ———

/** Las filas de datos de una `ui-tabla` (también las de `app-lista-inv`). */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
}

/** El combo con búsqueda en el servidor (`app-selector-tercero combo`): se escribe y se elige la coincidencia. */
async function escribirYElegir(zona, p, etiqueta, texto, opcion) {
  const combo = zona.getByRole('combobox', { name: etiqueta, exact: true });
  await combo.click();
  await combo.fill(texto);
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
}

/** El selector de tercero de los formularios (buscador «Buscar …» y lista aparte): se busca y se elige. */
async function buscarYElegir(zona, p, etiqueta, texto, opcion) {
  const buscar = zona.getByLabel(`Buscar ${etiqueta.toLowerCase()}`, { exact: true });
  await buscar.fill(texto);
  await Promise.all([
    p.waitForResponse((r) => r.url().includes('/ter/terceros') && r.request().method() === 'GET'),
    buscar.press('Enter'),
  ]);
  await elegirEn(zona, p, etiqueta, opcion);
}

/** Los diálogos y paneles abiertos (`SuperposicionServicio`: `.ui-dialogo` y `.ui-panel-lateral`). */
const CAPAS = '.ui-dialogo, .ui-panel-lateral';

/** Si se abre la confirmación de descartar lo capturado, la acepta (su botón de enviar es el de confirmar). */
async function descartarSiPregunta(p) {
  const pregunta = p.locator('app-confirmacion');
  try {
    await pregunta.waitFor({ timeout: 1500 });
    await pregunta.locator('button[type=submit]').click();
    await pregunta.waitFor({ state: 'detached' });
  } catch {
    /* no preguntó: no había nada capturado */
  }
}

/** Cierra el panel de encima con su «Cancelar» (no guarda nada); si pregunta por lo capturado, descarta. */
async function cancelarCapa(p) {
  const capas = p.locator(CAPAS);
  const antes = await capas.count();
  await capas.last().getByRole('button', { name: 'Cancelar', exact: true }).click();
  await descartarSiPregunta(p);
  await p.waitForFunction(([sel, n]) => document.querySelectorAll(sel).length < n, [CAPAS, antes]);
}

/**
 * Lo que se recorre. `tomar(p, clave)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla se
 * salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira), y
 * `capturas` también.
 */
export async function recorrerCredito({
  navegador,
  siembra: s,
  datos,
  lib,
  capturas = capturasHabilitadas(),
}) {
  const { entrar, irA, paso } = lib;
  const habilitadas = new Map(capturas.map((x) => [claveDe(x), x]));
  datos.habilitadas = [...habilitadas.keys()];
  datos.capturadas = [];
  const hay = (...claves) => claves.some((n) => habilitadas.has(n));
  const tomar = async (p, clave) => {
    const x = CAPTURAS.find((y) => claveDe(y) === clave);
    if (!x) throw new Error(`Captura desconocida en el guion: ${clave}`);
    if (!habilitadas.has(clave)) return false;
    await capturaManual(p, {
      perfil: 'escritorio',
      ruta: x.ruta,
      nombre: x.nombre,
      carpeta: x.carpeta,
    });
    datos.capturadas.push(clave);
    return true;
  };
  /** Crédito > subsección (pestaña o «Más opciones»), con clics, y espera a estar en su ruta. */
  const ir = async (p, subseccion, ruta) => {
    await irA(p, 'Crédito', subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  if (!capturas.length) return;
  const sp = (await entrar(navegador, 'supervisor', s.supervisor)).p;
  const cc = s.clienteCredito;
  const pv = s.proveedor;

  // ——— Crédito y cobranza ———
  await paso('manual crédito: por cobrar del cliente', async () => {
    if (!hay(`${CRE}/01-por-cobrar`)) return;
    await ir(sp, 'Por cobrar', '/credito/por-cobrar');
    const pagina = sp.locator('app-por-cobrar');
    await escribirYElegir(pagina, sp, 'Cliente', cc.busqueda, cc.nombre);
    for (const folio of cc.folios) await filas(pagina).filter({ hasText: folio }).first().waitFor();
    await tomar(sp, `${CRE}/01-por-cobrar`);
  });

  await paso('manual crédito: crédito del cliente', async () => {
    if (!hay(`${CRE}/02-credito-del-cliente`)) return;
    await ir(sp, 'Crédito de clientes', '/credito/clientes');
    const pagina = sp.locator('app-linea-credito');
    await escribirYElegir(pagina, sp, 'Cliente', cc.busqueda, cc.nombre);
    await pagina.locator('[data-linea]').filter({ hasText: cc.nombre }).waitFor();
    await tomar(sp, `${CRE}/02-credito-del-cliente`);
  });

  await paso('manual crédito: formulario de abono (sin cobrar)', async () => {
    if (!hay(`${CRE}/03-abono`)) return;
    await ir(sp, 'Abonos', '/credito/abonos');
    await sp.locator('app-abonos [data-nuevo]').click();
    const f = sp.locator('app-abono-formulario');
    await f.waitFor();
    await buscarYElegir(f, sp, 'Cliente', cc.busqueda, cc.nombre);
    for (const folio of cc.folios)
      await f.locator('[data-documento]').filter({ hasText: folio }).first().waitFor();
    await f
      .getByLabel('Importe del abono (pesos, con punto decimal)', { exact: true })
      .fill(s.abono.importe);
    await tomar(sp, `${CRE}/03-abono`);
    await cancelarCapa(sp);
  });

  await paso('manual crédito: estado de cuenta del cliente', async () => {
    if (!hay(`${CRE}/04-estado-de-cuenta`)) return;
    await ir(sp, 'Estado de cuenta', '/credito/estado-cuenta');
    const pagina = sp.locator('app-estado-cuenta');
    await escribirYElegir(pagina, sp, 'Cliente', cc.busqueda, cc.nombre);
    await pagina.locator('[data-consultar]').click();
    await pagina.locator('[data-resumen]').waitFor();
    for (const folio of cc.folios)
      await pagina.locator('[data-abierto]').filter({ hasText: folio }).first().waitFor();
    await tomar(sp, `${CRE}/04-estado-de-cuenta`);
  });

  await paso('manual crédito: saldos a favor de un cliente', async () => {
    if (!hay(`${CRE}/05-saldos-a-favor`)) return;
    await ir(sp, 'Saldos a favor', '/credito/saldos-favor');
    const pagina = sp.locator('app-saldos-favor');
    await escribirYElegir(pagina, sp, 'Cliente', s.saldoFavor.busqueda, s.saldoFavor.cliente);
    await filas(pagina).first().waitFor();
    await pagina.locator('[data-saldo-total]').waitFor();
    await tomar(sp, `${CRE}/05-saldos-a-favor`);
  });

  await paso('manual crédito: saldos iniciales simulados', async () => {
    if (!hay(`${CRE}/06-saldos-iniciales`)) return;
    const si = s.saldosIniciales;
    await ir(sp, 'Saldos iniciales', '/credito/saldos-iniciales');
    const pagina = sp.locator('app-saldos-iniciales');
    await pagina.getByLabel('Fecha de corte (AAAA-MM-DD)', { exact: true }).fill(si.corte);
    await pagina.locator('[data-archivo]').setInputFiles({
      name: si.archivo,
      mimeType: 'text/csv',
      buffer: Buffer.from(si.contenido, 'utf8'),
    });
    await pagina.locator('[data-simular]').click();
    const resultado = pagina.locator('[data-resultado]');
    await resultado.waitFor();
    // AC-1314-3 en la pantalla: el resumen de la simulación es el que se esperaba del archivo.
    datos.simulacion = await pagina.locator('[data-resumen]').first().innerText();
    await tomar(sp, `${CRE}/06-saldos-iniciales`);
  });

  // ——— Cuentas por pagar ———
  await paso('manual crédito: por pagar', async () => {
    if (!hay(`${CXP}/01-por-pagar`)) return;
    await ir(sp, 'Por pagar', '/credito/por-pagar');
    const pagina = sp.locator('app-por-pagar');
    for (const folio of pv.facturas)
      await filas(pagina).filter({ hasText: folio }).first().waitFor();
    await tomar(sp, `${CXP}/01-por-pagar`);
  });

  await paso('manual crédito: formulario de pago a proveedor (sin registrar)', async () => {
    if (!hay(`${CXP}/02-pago-a-proveedor`)) return;
    await ir(sp, 'Pagos a proveedores', '/credito/pagos-proveedor');
    await sp.locator('app-pagos-proveedor [data-nuevo]').click();
    const f = sp.locator('app-pago-proveedor-formulario');
    await f.waitFor();
    await buscarYElegir(f, sp, 'Proveedor', pv.busqueda, pv.nombre);
    await f.getByText('Documentos abiertos', { exact: true }).waitFor();
    for (const folio of pv.facturas) await f.getByLabel(new RegExp(`^A ${folio} `)).waitFor();
    await elegirEn(f, sp, 'Forma de pago', pv.formaPago);
    await tomar(sp, `${CXP}/02-pago-a-proveedor`);
    await cancelarCapa(sp);
  });

  await paso('manual crédito: saldos a favor de proveedores', async () => {
    if (!hay(`${CXP}/03-saldos-a-favor-proveedor`)) return;
    await ir(sp, 'Saldos a favor de proveedores', '/credito/saldos-favor-proveedor');
    const pagina = sp.locator('app-saldos-favor-proveedor');
    await filas(pagina).filter({ hasText: pv.nombre }).first().waitFor();
    await tomar(sp, `${CXP}/03-saldos-a-favor-proveedor`);
  });

  await paso('manual crédito: estado de cuenta del proveedor', async () => {
    if (!hay(`${CXP}/04-estado-de-cuenta-proveedor`)) return;
    await ir(sp, 'Estado de cuenta de proveedores', '/credito/estado-cuenta-proveedor');
    const pagina = sp.locator('app-estado-cuenta-proveedor');
    await escribirYElegir(pagina, sp, 'Proveedor', pv.busqueda, pv.nombre);
    await pagina.locator('[data-consultar]').click();
    await pagina.locator('[data-resumen]').waitFor();
    await pagina.locator('[data-movimiento]').first().waitFor();
    for (const folio of pv.facturas)
      await pagina.locator('[data-abierto]').filter({ hasText: folio }).first().waitFor();
    await tomar(sp, `${CXP}/04-estado-de-cuenta-proveedor`);
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerCredito({ navegador, siembra, datos, lib });
}
