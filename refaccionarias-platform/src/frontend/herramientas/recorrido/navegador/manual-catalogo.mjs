// Guion del capítulo de CATÁLOGO del recorrido «manual» (IT-1310; DEC-345): capturas de los capítulos `catalogo/` y
// `busqueda-por-vehiculo/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que
// necesita (la persona, productos, clasificaciones, listas, el vehículo, las partes y el paquete de la versión 2) lo deja
// `manual-catalogo.mjs` (`preparar`). Entra el supervisor (copia del Administrador de empresa: administra el catálogo, los
// precios, la política por sucursal, las compatibilidades y las versiones); se llega a cada pantalla con clics, como un usuario
// (`page.goto` solo en la entrada, dentro de `entrar`), y cada captura se toma con `capturaManual` con el nombre que ya citan
// los capítulos. Lo que se abre solo para fotografiar (el formulario del concepto nuevo y la ficha de la parte) se cierra sin
// guardar. La única escritura del guion es la que describe el capítulo junto a `08-versiones`: «Cargar versión» con el paquete
// de la versión 2, que queda validada y sin activar (no cambia lo que se busca ni toca dinero, existencias ni autorizaciones).
//
// Ninguna captura de la ficha IT-1310 es † ni espera otra ficha: `DAGA_CON_VISTO_BUENO` y `ESPERAN_FICHA` quedan vacías, con el
// mismo mecanismo de los demás capítulos para apagar una si aparece un defecto de producto. No importa `playwright-core` ni
// `lib.mjs` al cargarse, para probarlo en Node (`manual-catalogo.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const CAT = 'catalogo';
const BPV = 'busqueda-por-vehiculo';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1310 (carpeta, nombre, ruta y el texto alternativo con que la cita la
 * referencia por pantalla de su capítulo). La ruta es la de la página que queda a la vista: un panel no la cambia (el
 * formulario del concepto se abre en `/catalogo/conceptos`; la ficha de la parte, en `/catalogo/vehiculos`).
 */
export const CAPTURAS = Object.freeze(
  [
    [CAT, '01-conceptos', '/catalogo/conceptos', 'Lista de conceptos'],
    [CAT, '02-concepto-nuevo', '/catalogo/conceptos', 'Formulario de concepto nuevo'],
    [CAT, '03-clasificaciones', '/catalogo/clasificaciones', 'Clasificaciones'],
    [CAT, '04-impuestos', '/catalogo/impuestos', 'Impuestos'],
    [CAT, '05-margen-minimo', '/catalogo/margenes', 'Márgenes mínimos'],
    [CAT, '06-listas', '/catalogo/listas', 'Listas de precios'],
    [CAT, '07-precios', '/catalogo/precios', 'Precios'],
    [CAT, '08-politica-sucursal', '/catalogo/politicas-sucursal', 'Política por sucursal'],
    [CAT, '09-precios-sucursal', '/catalogo/precios-sucursal', 'Precios de sucursal'],
    [CAT, '10-importacion', '/catalogo/importacion', 'Importación del catálogo'],
    [
      BPV,
      '01-buscar-partes',
      '/catalogo/buscar',
      'Pantalla Buscar partes con el campo de búsqueda, el botón Elegir vehículo y la lista de precios',
    ],
    [
      BPV,
      '02-partes-por-vehiculo',
      '/catalogo/vehiculos',
      'Pantalla Partes por vehículo con los selectores de marca, modelo, año y motor',
    ],
    [
      BPV,
      '03-resultados',
      '/catalogo/vehiculos',
      'Lista de partes compatibles con el vehículo elegido, con las columnas de compatibilidad y disponible',
    ],
    [
      BPV,
      '04-ficha-de-la-parte',
      '/catalogo/vehiculos',
      'Ficha de la parte con compatibilidad, disponible, partes de referencia, alternativas y aplicaciones',
    ],
    [
      BPV,
      '05-aplicaciones',
      '/catalogo/aplicaciones',
      'Pantalla Aplicaciones filtrada por vehículo con las acciones Revisar, Editar y Retirar',
    ],
    [
      BPV,
      '06-referencias-cruzadas',
      '/catalogo/referencias-cruzadas',
      'Pantalla Referencias cruzadas con los números de origen y destino y el tipo de cada una',
    ],
    [
      BPV,
      '07-vinculos',
      '/catalogo/vinculos',
      'Pantalla Vínculos y números alternos con las partes vinculadas y los números alternos de un producto',
    ],
    [
      BPV,
      '08-versiones',
      '/catalogo/versiones',
      'Pantalla Versiones del catálogo con el resumen de la carga y la lista de versiones',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/** Las capturas † que el coordinador aprobó por escrito (nombres de `CAPTURAS`). La ficha IT-1310 no tiene ninguna †. */
export const DAGA_CON_VISTO_BUENO = Object.freeze([]);

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué). Hoy ninguna: al aparecer un defecto de producto que
 * impida una captura, se apaga aquí con su motivo en lugar de rodearlo.
 */
export const ESPERAN_FICHA = Object.freeze({});

/** Las capturas que se toman en esta corrida, en orden. */
export function capturasHabilitadas({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (!x.daga || daga.includes(x.nombre)) && !Object.hasOwn(esperan, x.nombre),
  );
}

/** Las que quedan pendientes (preparadas y apagadas), con su motivo. */
export function capturasPendientes({ daga = DAGA_CON_VISTO_BUENO, esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter(
    (x) => (x.daga && !daga.includes(x.nombre)) || Object.hasOwn(esperan, x.nombre),
  ).map((x) => ({
    carpeta: x.carpeta,
    nombre: x.nombre,
    motivo: Object.hasOwn(esperan, x.nombre)
      ? esperan[x.nombre]
      : '† espera el visto bueno del coordinador',
  }));
}

// ——— Ayudas de pantalla ———

/** Las filas de datos de una `ui-tabla` (también las de `app-lista-inv`). */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p
    .getByRole('option', { name: opcion, exact: typeof opcion === 'string' })
    .first()
    .click();
}

/** Busca el producto por código en `app-selector-concepto` y lo elige (como el capítulo de Inventarios). */
async function elegirProducto(zona, p, codigo, etiqueta = 'Producto') {
  const caja = zona.getByPlaceholder('Código, código de barras o nombre');
  await caja.fill(codigo);
  await Promise.all([
    p.waitForResponse((r) => r.url().includes('/cat/conceptos') && r.request().method() === 'GET'),
    caja.press('Enter'),
  ]);
  await elegirEn(zona, p, etiqueta, new RegExp(codigo));
}

/** Los cuatro pasos del vehículo (`app-pasos-de-vehiculo`) dentro de `zona`; sin `motor` se detiene con el motor por elegir. */
async function elegirVehiculo(zona, p, v, { conMotor = true } = {}) {
  await elegirEn(zona, p, 'Marca', v.marca);
  await elegirEn(zona, p, 'Modelo', v.modelo);
  await elegirEn(zona, p, 'Año', v.anio);
  if (conMotor) await elegirEn(zona, p, 'Motor', v.motor);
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

/** Cierra el diálogo o panel de encima con la X de su encabezado; si pregunta por lo capturado, descarta. */
async function cerrarCapa(p) {
  const capas = p.locator(CAPAS);
  const antes = await capas.count();
  await capas
    .last()
    .locator('.ui-superposicion__encabezado')
    .getByRole('button', { name: 'Cerrar', exact: true })
    .click();
  await descartarSiPregunta(p);
  await p.waitForFunction(([sel, n]) => document.querySelectorAll(sel).length < n, [CAPAS, antes]);
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla se
 * salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira), y
 * `capturas` también.
 */
export async function recorrerCatalogo({
  navegador,
  siembra: s,
  datos,
  lib,
  capturas = capturasHabilitadas(),
}) {
  const { entrar, irA, paso } = lib;
  const habilitadas = new Map(capturas.map((x) => [x.nombre, x]));
  datos.habilitadas = [...habilitadas.keys()];
  datos.capturadas = [];
  const hay = (...nombres) => nombres.some((n) => habilitadas.has(n));
  const tomar = async (p, nombre) => {
    const x = CAPTURAS.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Captura desconocida en el guion: ${nombre}`);
    if (!habilitadas.has(nombre)) return false;
    await capturaManual(p, { perfil: 'escritorio', ruta: x.ruta, nombre, carpeta: x.carpeta });
    datos.capturadas.push(nombre);
    return true;
  };
  /** Catálogo > subsección (pestaña o «Más opciones»), con clics, y espera a estar en su ruta. */
  const ir = async (p, subseccion, ruta) => {
    await irA(p, 'Catálogo', subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  const P = s.productos;
  const L = s.listas;
  const V = s.vehiculo;
  const N = s.partes;

  const sp = (await entrar(navegador, 'supervisor', s.supervisor)).p;

  // ——— Catálogo de productos y precios ———
  await paso('manual catálogo: conceptos y concepto nuevo', async () => {
    if (!hay('01-conceptos', '02-concepto-nuevo')) return;
    await irA(sp, 'Catálogo');
    await sp.waitForURL((u) => rutaCoincide('/catalogo/conceptos', u.href));
    const lista = sp.locator('app-conceptos');
    await filas(lista).first().waitFor();
    await tomar(sp, '01-conceptos');
    if (!hay('02-concepto-nuevo')) return;
    await lista.locator('[data-nuevo]').click();
    const f = sp.locator('app-concepto-formulario');
    await f.waitFor();
    const n = s.conceptoNuevo;
    await f.getByLabel('Código interno', { exact: true }).fill(n.codigo);
    await f.getByLabel('Nombre', { exact: true }).fill(n.nombre);
    await elegirEn(f, sp, 'Categoría', n.categoria);
    await elegirEn(f, sp, 'Marca', n.marca);
    await elegirEn(f, sp, 'Unidad de medida', n.unidad);
    await f.locator(`[data-impuesto="${n.impuesto}"]`).check();
    await tomar(sp, '02-concepto-nuevo');
    await cerrarCapa(sp);
  });

  await paso('manual catálogo: clasificaciones', async () => {
    if (!hay('03-clasificaciones')) return;
    await ir(sp, 'Clasificaciones', '/catalogo/clasificaciones');
    await filas(sp.locator('app-clasificaciones'))
      .filter({ hasText: s.clasificaciones.hija })
      .first()
      .waitFor();
    await tomar(sp, '03-clasificaciones');
  });

  await paso('manual catálogo: impuestos', async () => {
    if (!hay('04-impuestos')) return;
    await ir(sp, 'Impuestos', '/catalogo/impuestos');
    await filas(sp.locator('app-impuestos')).filter({ hasText: s.impuesto }).first().waitFor();
    await tomar(sp, '04-impuestos');
  });

  await paso('manual catálogo: margen mínimo', async () => {
    if (!hay('05-margen-minimo')) return;
    await ir(sp, 'Margen mínimo', '/catalogo/margenes');
    const lista = sp.locator('app-margenes');
    await filas(lista).filter({ hasText: s.margenes.categoria }).first().waitFor();
    await filas(lista).filter({ hasText: s.margenes.producto }).first().waitFor();
    await tomar(sp, '05-margen-minimo');
  });

  await paso('manual catálogo: listas de precios', async () => {
    if (!hay('06-listas')) return;
    await ir(sp, 'Listas de precios', '/catalogo/listas');
    const lista = sp.locator('app-listas');
    for (const l of [L.mostrador, L.mayoreo])
      await filas(lista).filter({ hasText: l }).first().waitFor();
    await tomar(sp, '06-listas');
  });

  await paso('manual catálogo: precios', async () => {
    if (!hay('07-precios')) return;
    await ir(sp, 'Precios', '/catalogo/precios');
    const pagina = sp.locator('app-precios');
    await elegirEn(pagina, sp, 'Lista de precios', L.mostrador);
    await filas(pagina).first().waitFor();
    await tomar(sp, '07-precios');
  });

  await paso('manual catálogo: política por sucursal', async () => {
    if (!hay('08-politica-sucursal')) return;
    await ir(sp, 'Política por sucursal', '/catalogo/politicas-sucursal');
    const lista = sp.locator('app-politicas-sucursal');
    for (const l of [L.mostrador, L.mayoreo])
      await filas(lista).filter({ hasText: l }).first().waitFor();
    await tomar(sp, '08-politica-sucursal');
  });

  await paso('manual catálogo: precios de sucursal', async () => {
    if (!hay('09-precios-sucursal')) return;
    await ir(sp, 'Precios de sucursal', '/catalogo/precios-sucursal');
    const pagina = sp.locator('app-precios-sucursal');
    await elegirEn(pagina, sp, 'Lista de precios', L.mayoreo);
    await filas(pagina).filter({ hasText: P.balata.codigo }).first().waitFor();
    await tomar(sp, '09-precios-sucursal');
  });

  await paso('manual catálogo: importación', async () => {
    if (!hay('10-importacion')) return;
    await ir(sp, 'Importación', '/catalogo/importacion');
    await sp.locator('app-importacion [data-columnas]').waitFor();
    await tomar(sp, '10-importacion');
  });

  // ——— Búsqueda por vehículo y compatibilidad ———
  await paso('manual catálogo: buscar partes', async () => {
    if (!hay('01-buscar-partes')) return;
    await ir(sp, 'Buscar partes', '/catalogo/buscar');
    const pagina = sp.locator('app-busqueda-mostrador');
    await pagina.getByLabel('Buscar parte', { exact: true }).waitFor();
    await elegirEn(pagina, sp, 'Lista de precios', L.mostrador);
    await pagina.getByLabel('Buscar parte', { exact: true }).fill(s.busqueda.texto);
    for (const codigo of s.busqueda.codigos)
      await filas(pagina).filter({ hasText: codigo }).first().waitFor();
    await pagina.locator('[data-lista]').waitFor();
    await tomar(sp, '01-buscar-partes');
  });

  await paso('manual catálogo: partes por vehículo, resultados y ficha', async () => {
    if (!hay('02-partes-por-vehiculo', '03-resultados', '04-ficha-de-la-parte')) return;
    await ir(sp, 'Partes por vehículo', '/catalogo/vehiculos');
    const pagina = sp.locator('app-navegacion-por-vehiculo');
    const pasos = pagina.locator('app-pasos-de-vehiculo');
    await elegirVehiculo(pasos, sp, V, { conMotor: false });
    // Con marca, modelo y año elegidos, la lista de motores abierta: así se ven los cuatro selectores y el motor por elegir.
    await pasos.getByRole('combobox', { name: 'Motor', exact: true }).click();
    const motor = sp.getByRole('option', { name: V.motor, exact: true }).first();
    await motor.waitFor();
    await tomar(sp, '02-partes-por-vehiculo');
    await motor.click();
    await pagina.locator('[data-vehiculo]').waitFor();
    if (!hay('03-resultados', '04-ficha-de-la-parte')) return;
    // «Abrir» el grupo y esperar a que la línea de ubicación lo muestre antes de «Ver partes» de su tipo.
    await pagina.getByRole('button', { name: `Elegir ${s.tipos.grupo}`, exact: true }).click();
    await pagina.locator('nav.migas').filter({ hasText: s.tipos.grupo }).waitFor();
    await pagina.getByRole('button', { name: `Elegir ${s.tipos.tipo}`, exact: true }).click();
    const resultados = pagina.locator('app-resultados-de-partes');
    for (const codigo of s.resultados.codigos)
      await filas(resultados).filter({ hasText: codigo }).first().waitFor();
    await filas(resultados).filter({ hasText: 'Verificar' }).first().waitFor();
    await tomar(sp, '03-resultados');
    if (!hay('04-ficha-de-la-parte')) return;
    await resultados
      .getByRole('button', { name: `Ver la ficha de ${P.balata.nombre}`, exact: true })
      .first()
      .click();
    const ficha = sp.locator('app-ficha-parte');
    await ficha.locator('[data-ficha]').waitFor();
    await ficha.locator('[data-compat]').waitFor();
    await ficha.locator('[data-alternativa]').first().waitFor();
    await ficha.locator('[data-aplicacion]').first().waitFor();
    await tomar(sp, '04-ficha-de-la-parte');
    await cerrarCapa(sp);
  });

  await paso('manual catálogo: aplicaciones de un vehículo', async () => {
    if (!hay('05-aplicaciones')) return;
    await ir(sp, 'Aplicaciones', '/catalogo/aplicaciones');
    const pagina = sp.locator('app-aplicaciones');
    await pagina.locator('[data-elegir-vehiculo]').click();
    const d = sp.locator('app-dialogo-de-vehiculo');
    await d.waitFor();
    await elegirVehiculo(d, sp, V);
    await d.waitFor({ state: 'detached' });
    await filas(pagina).filter({ hasText: N.sinRevisar }).first().waitFor();
    await tomar(sp, '05-aplicaciones');
  });

  await paso('manual catálogo: referencias cruzadas', async () => {
    if (!hay('06-referencias-cruzadas')) return;
    await ir(sp, 'Referencias cruzadas', '/catalogo/referencias-cruzadas');
    const lista = sp.locator('app-referencias-cruzadas');
    for (const numero of [N.anterior, N.equivalente])
      await filas(lista).filter({ hasText: numero }).first().waitFor();
    await tomar(sp, '06-referencias-cruzadas');
  });

  await paso('manual catálogo: vínculos y números alternos', async () => {
    if (!hay('07-vinculos')) return;
    await ir(sp, 'Vínculos y números alternos', '/catalogo/vinculos');
    const pagina = sp.locator('app-vinculos-y-numeros');
    await elegirProducto(pagina, sp, P.balata.codigo);
    await pagina.locator('[data-vinculo]').filter({ hasText: N.original }).waitFor();
    await pagina.locator('[data-alterno]').filter({ hasText: s.alternos[0] }).waitFor();
    await tomar(sp, '07-vinculos');
  });

  // Al final: la carga deja la versión 2 validada y sin activar (no cambia lo que se busca).
  await paso('manual catálogo: cargar la versión 2', async () => {
    if (!hay('08-versiones')) return;
    await ir(sp, 'Versiones del catálogo', '/catalogo/versiones');
    const pagina = sp.locator('app-versiones');
    await filas(pagina).first().waitFor();
    await pagina.locator('[data-abrir-carga]').click();
    await pagina.locator('[data-archivo]').waitFor();
    await pagina.locator('[data-archivo]').setInputFiles({
      name: s.paquete.nombre,
      mimeType: 'application/zip',
      buffer: Buffer.from(s.paquete.base64, 'base64'),
    });
    await pagina.getByLabel('Número de versión', { exact: true }).fill(String(s.paquete.numero));
    await pagina.locator('[data-cargar]').click();
    await pagina
      .locator('[data-resultado]')
      .filter({ hasText: `Versión ${s.paquete.numero}` })
      .waitFor();
    await filas(pagina).nth(1).waitFor();
    await tomar(sp, '08-versiones');
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerCatalogo({ navegador, siembra, datos, lib });
}
