// Guion del capítulo de COMPRAS del recorrido «manual» (IT-1405; DEC-345): las capturas de `docs/manual-usuario/compras/`.
// Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que necesita (el proveedor nuevo con sus dos
// productos, la requisición, las dos cotizaciones, la orden enviada, la compra recibida en parte, la segunda compra con su
// factura) lo deja `manual-compras.mjs` (`preparar`). Entra una sola persona, el supervisor (copia del Administrador de
// empresa: compras, costos, requisiciones y documentos del proveedor). Se llega a cada pantalla con clics (`page.goto` solo
// en la entrada, dentro de `entrar`) y cada captura se toma con `capturaManual`, 1366×768 y tema claro.
//
// El guion no registra nada: solo abre listas, elige filtros, compara (una consulta) y abre el detalle de una compra, que
// cierra con «Cerrar». Ningún 4xx es provocado y no se disculpa ninguno en la consola.
//
// Ninguna captura de la ficha IT-1405 es † ni espera otra ficha: `DAGA_CON_VISTO_BUENO` y `ESPERAN_FICHA` quedan vacías, con
// el mismo mecanismo de los demás capítulos para apagar una si aparece un defecto de producto. No importa `playwright-core` ni
// `lib.mjs` al cargarse, para probarlo en Node (`manual-compras.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const COM = 'compras';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1405 (carpeta, nombre, ruta y el texto alternativo con que la cita el
 * capítulo). La ruta es la de la página que queda a la vista: el detalle de la compra es un panel y no la cambia.
 */
export const CAPTURAS = Object.freeze(
  [
    [
      COM,
      '01-compras-directas',
      '/compras/directas',
      'Lista de compras con una compra recibida en parte',
    ],
    [
      COM,
      '02-sugerencia',
      '/compras/sugerencia',
      'Sugerencia de compra con productos por resurtir',
    ],
    [COM, '03-requisiciones', '/compras/requisiciones', 'Lista de requisiciones'],
    [COM, '04-ordenes', '/compras/ordenes', 'Lista de órdenes de compra con una orden enviada'],
    [COM, '05-cotizaciones', '/compras/cotizaciones', 'Lista de cotizaciones de proveedor'],
    [
      COM,
      '06-comparacion',
      '/compras/comparacion',
      'Comparación de dos cotizaciones con el menor costo y el menor plazo marcados',
    ],
    [
      COM,
      '07-recepcion-parcial',
      '/compras/directas',
      'Detalle de una compra con lo recibido y lo pendiente',
    ],
    [
      COM,
      '08-documentos-proveedor',
      '/compras/documentos-proveedor',
      'Lista de documentos del proveedor',
    ],
    [
      COM,
      '09-productos-proveedor',
      '/compras/productos-proveedor',
      'Productos que surte un proveedor',
    ],
    [COM, '10-historial-costos', '/compras/costos', 'Historial de costos de un producto'],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/** Las capturas † que el coordinador aprobó por escrito (`carpeta/nombre`). La ficha IT-1405 no tiene ninguna †. */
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

/** Las pestañas (o entradas de «Más opciones») de Compras que abre el guion, con su ruta (`compras/rutas.ts`). */
export const SUBSECCIONES = Object.freeze({
  directas: Object.freeze(['Compras', '/compras/directas']),
  sugerencia: Object.freeze(['Sugerencia de compra', '/compras/sugerencia']),
  requisiciones: Object.freeze(['Requisiciones', '/compras/requisiciones']),
  ordenes: Object.freeze(['Órdenes de compra', '/compras/ordenes']),
  cotizaciones: Object.freeze(['Cotizaciones de proveedor', '/compras/cotizaciones']),
  comparacion: Object.freeze(['Comparar cotizaciones', '/compras/comparacion']),
  documentos: Object.freeze(['Documentos del proveedor', '/compras/documentos-proveedor']),
  productos: Object.freeze(['Productos por proveedor', '/compras/productos-proveedor']),
  costos: Object.freeze(['Historial de costos', '/compras/costos']),
});

// ——— Ayudas de pantalla (las mismas formas que los capítulos de crédito e inventarios) ———

/** Las filas de datos de una `ui-tabla` (también las de `app-lista-inv`). */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Espera a que la lista tenga una fila con cada texto. */
async function conFilas(zona, ...textos) {
  for (const t of textos) await filas(zona).filter({ hasText: t }).first().waitFor();
}

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p
    .getByRole('option', { name: opcion, exact: typeof opcion === 'string' })
    .first()
    .click();
}

/** El combo con búsqueda en el servidor (`app-selector-tercero combo`): se escribe y se elige la coincidencia. */
async function escribirYElegir(zona, p, etiqueta, texto, opcion) {
  const combo = zona.getByRole('combobox', { name: etiqueta, exact: true });
  await combo.click();
  await combo.fill(texto);
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
}

/** Busca el producto por código en `app-selector-concepto` y lo elige. */
async function elegirProducto(zona, p, codigo, etiqueta = 'Producto') {
  const caja = zona.getByPlaceholder('Código, código de barras o nombre');
  await caja.fill(codigo);
  await Promise.all([
    p.waitForResponse((r) => r.url().includes('/cat/conceptos') && r.request().method() === 'GET'),
    caja.press('Enter'),
  ]);
  await elegirEn(zona, p, etiqueta, new RegExp(codigo));
}

/**
 * Lo que se recorre. `tomar(p, clave)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla se
 * salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira), y
 * `capturas` también.
 */
export async function recorrerCompras({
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
  const hay = (...nombres) => nombres.some((n) => habilitadas.has(`${COM}/${n}`));
  const tomar = async (p, nombre) => {
    const clave = `${COM}/${nombre}`;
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
  /** Compras > subsección (pestaña o «Más opciones»), con clics, y espera a estar en su ruta. */
  const ir = async (p, cual) => {
    const [titulo, ruta] = SUBSECCIONES[cual];
    await irA(p, 'Compras', titulo);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  if (!capturas.length) return;
  const sp = (await entrar(navegador, 'supervisor', s.supervisor)).p;
  const f = s.folios;
  const pv = s.proveedor;
  const pc = s.proveedorComun;

  await paso(
    'manual compras: lista de compras y detalle de la compra recibida en parte',
    async () => {
      if (!hay('01-compras-directas', '07-recepcion-parcial')) return;
      await ir(sp, 'directas');
      const pagina = sp.locator('app-compras');
      await conFilas(pagina, f.compraParcial);
      await tomar(sp, '01-compras-directas');
      if (!hay('07-recepcion-parcial')) return;
      await pagina
        .getByRole('button', { name: `Ver compra ${f.compraParcial}`, exact: true })
        .click();
      const detalle = sp.locator('app-compra-detalle');
      await detalle.locator('[data-datos]').waitFor();
      await detalle.locator('[data-linea]').filter({ hasText: s.productos.a.nombre }).waitFor();
      await detalle.locator('[data-recepcion]').first().waitFor();
      await tomar(sp, '07-recepcion-parcial');
      await detalle.locator('[data-cerrar-panel]').click();
      await detalle.waitFor({ state: 'detached' });
    },
  );

  await paso('manual compras: sugerencia de compra', async () => {
    if (!hay('02-sugerencia')) return;
    await ir(sp, 'sugerencia');
    await conFilas(sp.locator('app-sugerencia-de-compra'), s.sugerencia.producto);
    await tomar(sp, '02-sugerencia');
  });

  await paso('manual compras: requisiciones', async () => {
    if (!hay('03-requisiciones')) return;
    await ir(sp, 'requisiciones');
    await conFilas(sp.locator('app-requisiciones'), s.requisicion.folio);
    await tomar(sp, '03-requisiciones');
  });

  await paso('manual compras: órdenes de compra', async () => {
    if (!hay('04-ordenes')) return;
    await ir(sp, 'ordenes');
    await conFilas(sp.locator('app-ordenes'), f.orden);
    await tomar(sp, '04-ordenes');
  });

  await paso('manual compras: cotizaciones de proveedor', async () => {
    if (!hay('05-cotizaciones')) return;
    await ir(sp, 'cotizaciones');
    await conFilas(sp.locator('app-cotizaciones'), pv.nombre, pc.nombre);
    await tomar(sp, '05-cotizaciones');
  });

  await paso('manual compras: comparar las dos cotizaciones de la requisición', async () => {
    if (!hay('06-comparacion')) return;
    await ir(sp, 'comparacion');
    const pagina = sp.locator('app-cotizacion-comparacion');
    await elegirEn(pagina, sp, 'Requisición', s.requisicion.etiqueta);
    await pagina.locator('[data-comparar]').click();
    const renglones = pagina.locator('[data-renglones] [data-renglon]');
    await renglones.filter({ hasText: pv.nombre }).first().waitFor();
    await renglones.filter({ hasText: pc.nombre }).first().waitFor();
    await tomar(sp, '06-comparacion');
  });

  await paso('manual compras: documentos del proveedor', async () => {
    if (!hay('08-documentos-proveedor')) return;
    await ir(sp, 'documentos');
    await conFilas(sp.locator('app-documentos-proveedor'), f.factura);
    await tomar(sp, '08-documentos-proveedor');
  });

  await paso('manual compras: productos del proveedor nuevo', async () => {
    if (!hay('09-productos-proveedor')) return;
    await ir(sp, 'productos');
    const pagina = sp.locator('app-productos-proveedor');
    await escribirYElegir(pagina, sp, 'Proveedor', pv.busqueda, pv.nombre);
    await conFilas(pagina, s.productos.a.nombre, s.productos.b.nombre);
    await tomar(sp, '09-productos-proveedor');
  });

  await paso('manual compras: historial de costos de un producto', async () => {
    if (!hay('10-historial-costos')) return;
    await ir(sp, 'costos');
    const pagina = sp.locator('app-costos-historial');
    await elegirProducto(pagina, sp, s.productos.a.codigo);
    // Dos renglones del producto: las dos recepciones, cada una a su costo.
    await filas(pagina).filter({ hasText: s.productos.a.codigo }).nth(1).waitFor();
    await tomar(sp, '10-historial-costos');
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerCompras({ navegador, siembra, datos, lib });
}
