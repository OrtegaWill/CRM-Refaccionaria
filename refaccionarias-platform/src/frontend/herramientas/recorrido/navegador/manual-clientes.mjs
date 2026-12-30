// Guion del capítulo de CLIENTES del recorrido «manual» (IT-1311; DEC-345): capturas de los capítulos `clientes/` y
// `seguimiento/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que necesita
// (las personas, el cliente de la ficha, las unidades, el archivo de la importación, las tareas, cotizaciones, prospectos,
// oportunidades, etapas y segmentos) lo deja `manual-clientes.mjs` (`preparar`). Entran dos personas: el supervisor (copia del
// Administrador de empresa: terceros, unidades, importación, consumos, etapas, equipo e indicadores) y `vendedor2` (copia del
// Vendedor: sus tareas, sus cotizaciones por seguir, prospectos, oportunidades y embudo). Se llega a cada pantalla con clics,
// como un usuario (`page.goto` solo en la entrada, dentro de `entrar`), y cada captura se toma con `capturaManual` con el nombre
// que ya citan los capítulos.
//
// El guion no guarda nada: el alta de un tercero, el aviso de fichas parecidas (lo da la búsqueda de duplicados, que responde
// 200 y no crea la ficha) y el cambio de propietario se fotografían y se cierran con «Cancelar»; en la importación solo se
// elige el archivo (no se simula ni se aplica). Por eso ningún 4xx es provocado y no se disculpa ninguno en la consola.
//
// Ninguna captura de la ficha IT-1311 es † ni espera otra ficha: `DAGA_CON_VISTO_BUENO` y `ESPERAN_FICHA` quedan vacías, con el
// mismo mecanismo de los demás capítulos para apagar una si aparece un defecto de producto. No importa `playwright-core` ni
// `lib.mjs` al cargarse, para probarlo en Node (`manual-clientes.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const CLI = 'clientes';
const SEG = 'seguimiento';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1311 (carpeta, nombre, ruta y el texto alternativo con que la cita el
 * capítulo). La ruta es la de la página que queda a la vista: un cuadro no la cambia (el alta y el aviso se abren en
 * `/clientes/terceros`; el cambio de propietario, en `/clientes/unidades`).
 */
export const CAPTURAS = Object.freeze(
  [
    [CLI, '01-terceros', '/clientes/terceros', 'Lista de terceros'],
    [CLI, '02-tercero-nuevo', '/clientes/terceros', 'Cuadro de alta'],
    [CLI, '03-ficha-del-tercero', '/clientes/terceros/:id', 'Ficha del tercero'],
    [CLI, '04-posible-duplicado', '/clientes/terceros', 'Aviso de fichas parecidas'],
    [CLI, '05-unidades', '/clientes/unidades', 'Lista de unidades'],
    [CLI, '06-cambio-de-propietario', '/clientes/unidades', 'Cuadro para cambiar el propietario'],
    [CLI, '07-clasificaciones', '/clientes/clasificaciones', 'Clasificaciones y tipos de unidad'],
    [CLI, '08-importacion', '/clientes/importacion', 'Pantalla de importación'],
    [CLI, '09-consumos-por-unidad', '/clientes/consumos', 'Consumos por unidad'],
    [
      SEG,
      '01-mis-tareas',
      '/seguimiento/tareas',
      'Lista de mis tareas con los filtros de estado y situación',
    ],
    [
      SEG,
      '02-por-seguir',
      '/seguimiento/cotizaciones',
      'Lista por seguir con las cotizaciones, su vigencia y el último seguimiento',
    ],
    [
      SEG,
      '03-prospectos',
      '/seguimiento/prospectos',
      'Lista de prospectos con origen, calificación y estado',
    ],
    [
      SEG,
      '04-oportunidades',
      '/seguimiento/oportunidades',
      'Lista de oportunidades abiertas con etapa, monto y fecha esperada',
    ],
    [
      SEG,
      '05-embudo',
      '/seguimiento/embudo',
      'Embudo con una tarjeta por etapa y sus totales por moneda',
    ],
    [SEG, '06-segmentos', '/seguimiento/segmentos', 'Lista de segmentos con sus criterios'],
    [
      SEG,
      '07-etapas',
      '/seguimiento/etapas',
      'Lista de etapas del embudo con su orden, probabilidad y tipo',
    ],
    [SEG, '08-equipo', '/seguimiento/equipo', 'Tareas del equipo con el responsable de cada una'],
    [
      SEG,
      '09-indicadores',
      '/seguimiento/indicadores',
      'Indicadores de tareas vencidas, conversión de cotizaciones y clientes sin compra',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/** Las capturas † que el coordinador aprobó por escrito (`carpeta/nombre`). La ficha IT-1311 no tiene ninguna †. */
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

/**
 * El enlace del riel de «Seguimiento»: su nombre lleva el número de pendientes («Seguimiento, 3 pendientes»), así que se
 * busca con una expresión y no con el nombre exacto (como `crm.mjs`).
 */
export const SEGUIMIENTO = /^Seguimiento(, \d+ pendientes?)?$/;

/** Las filas de datos de una `ui-tabla` (también las de `app-lista-inv`). */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
}

/** Un `ui-selector` con búsqueda en el servidor (`app-selector-tercero combo`): se escribe y se elige la coincidencia. */
async function escribirYElegir(zona, p, etiqueta, texto, opcion) {
  const combo = zona.getByRole('combobox', { name: etiqueta, exact: true });
  await combo.click();
  await combo.fill(texto);
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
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

/** Cierra el cuadro de encima con su «Cancelar» (no guarda nada); si pregunta por lo capturado, descarta. */
async function cancelarCapa(p) {
  const capas = p.locator(CAPAS);
  const antes = await capas.count();
  await capas.last().getByRole('button', { name: 'Cancelar', exact: true }).click();
  await descartarSiPregunta(p);
  await p.waitForFunction(([sel, n]) => document.querySelectorAll(sel).length < n, [CAPAS, antes]);
}

/**
 * Lo que se recorre. `tomar(p, carpeta, nombre)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de
 * pantalla se salta entero si ninguna de sus capturas está habilitada. `lib` se pasa desde fuera (en las pruebas, de mentira),
 * y `capturas` también.
 */
export async function recorrerClientes({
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
  /** Sección > subsección (pestaña o «Más opciones»), con clics, y espera a estar en su ruta. */
  const ir = async (p, seccion, subseccion, ruta) => {
    await irA(p, seccion, subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };

  const sp = (await entrar(navegador, 'supervisor', s.supervisor)).p;

  // ——— Clientes, proveedores y unidades (el supervisor) ———
  await paso('manual clientes: terceros, alta y posible duplicado', async () => {
    if (!hay('clientes/01-terceros', 'clientes/02-tercero-nuevo', 'clientes/04-posible-duplicado'))
      return;
    await irA(sp, 'Clientes');
    await sp.waitForURL((u) => rutaCoincide('/clientes/terceros', u.href));
    const lista = sp.locator('app-terceros');
    await filas(lista).first().waitFor();
    await lista.locator('app-indicadores-terceros').waitFor();
    await tomar(sp, 'clientes/01-terceros');
    if (!hay('clientes/02-tercero-nuevo', 'clientes/04-posible-duplicado')) return;
    // El alta rápida con nombre y teléfono, sin «Crear tercero».
    await lista.locator('[data-nuevo]').click();
    const f = sp.locator('app-tercero-formulario');
    await f.waitFor();
    await f.getByLabel('Nombre', { exact: true }).fill(s.terceroNuevo.nombre);
    await f.getByLabel('Teléfono', { exact: true }).fill(s.terceroNuevo.telefono);
    await tomar(sp, 'clientes/02-tercero-nuevo');
    if (hay('clientes/04-posible-duplicado')) {
      // Con el nombre y el teléfono del cliente de la ficha, «Crear tercero» busca duplicados (200) y muestra el aviso: no crea.
      await f.getByLabel('Nombre', { exact: true }).fill(s.duplicado.nombre);
      await f.getByLabel('Teléfono', { exact: true }).fill(s.duplicado.telefono);
      await f.getByRole('button', { name: 'Crear tercero', exact: true }).click();
      const aviso = f.locator('[data-duplicados]');
      await aviso.waitFor();
      await aviso.getByText(s.ficha.nombre).first().waitFor();
      await tomar(sp, 'clientes/04-posible-duplicado');
    }
    await cancelarCapa(sp);
  });

  await paso('manual clientes: ficha del tercero', async () => {
    if (!hay('clientes/03-ficha-del-tercero')) return;
    await irA(sp, 'Clientes');
    await sp.waitForURL((u) => rutaCoincide('/clientes/terceros', u.href));
    const lista = sp.locator('app-terceros');
    await lista.getByLabel('Buscar tercero', { exact: true }).fill(s.ficha.busqueda);
    await lista
      .getByRole('button', { name: `Abrir la ficha de ${s.ficha.nombre}`, exact: true })
      .first()
      .click();
    await sp.waitForURL((u) => rutaCoincide('/clientes/terceros/:id', u.href));
    const ficha = sp.locator('app-tercero-ficha');
    await ficha.getByRole('heading', { name: s.ficha.nombre, level: 2 }).waitFor();
    await ficha.locator('[data-datos]').filter({ hasText: s.ficha.clasificacion }).waitFor();
    await tomar(sp, 'clientes/03-ficha-del-tercero');
  });

  await paso('manual clientes: unidades y cambio de propietario', async () => {
    if (!hay('clientes/05-unidades', 'clientes/06-cambio-de-propietario')) return;
    await ir(sp, 'Clientes', 'Unidades', '/clientes/unidades');
    const lista = sp.locator('app-unidades');
    for (const u of s.unidades) await filas(lista).filter({ hasText: u }).first().waitFor();
    await tomar(sp, 'clientes/05-unidades');
    if (!hay('clientes/06-cambio-de-propietario')) return;
    const cp = s.cambioDePropietario;
    await lista
      .getByRole('button', { name: `Más acciones de la unidad ${cp.unidad}`, exact: true })
      .click();
    await sp
      .getByRole('button', { name: `Cambiar propietario de la unidad ${cp.unidad}`, exact: true })
      .click();
    const cuadro = sp.locator('app-cambio-propietario');
    await cuadro.waitFor();
    const buscar = cuadro.getByLabel('Buscar al cliente nuevo', { exact: true });
    await buscar.fill(cp.busqueda);
    await Promise.all([
      sp.waitForResponse(
        (r) => r.url().includes('/ter/terceros') && r.request().method() === 'GET',
      ),
      buscar.press('Enter'),
    ]);
    await elegirEn(cuadro, sp, 'Cliente nuevo', cp.cliente);
    await cuadro.getByLabel('Motivo (opcional)', { exact: true }).fill(cp.motivo);
    await tomar(sp, 'clientes/06-cambio-de-propietario');
    await cancelarCapa(sp);
  });

  await paso('manual clientes: clasificaciones', async () => {
    if (!hay('clientes/07-clasificaciones')) return;
    await ir(sp, 'Clientes', 'Clasificaciones', '/clientes/clasificaciones');
    await filas(sp.locator('app-clasificaciones-ter'))
      .filter({ hasText: s.clasificacion })
      .first()
      .waitFor();
    await tomar(sp, 'clientes/07-clasificaciones');
  });

  await paso('manual clientes: importación con un archivo elegido', async () => {
    if (!hay('clientes/08-importacion')) return;
    await ir(sp, 'Clientes', 'Importación', '/clientes/importacion');
    const pagina = sp.locator('app-importacion-de-terceros');
    await pagina.locator('[data-archivo]').setInputFiles({
      name: s.importacion.nombre,
      mimeType: 'text/csv',
      buffer: Buffer.from(s.importacion.contenido, 'utf8'),
    });
    await pagina.locator('[data-elegido]').filter({ hasText: s.importacion.nombre }).waitFor();
    await tomar(sp, 'clientes/08-importacion');
  });

  await paso('manual clientes: consumos por unidad', async () => {
    if (!hay('clientes/09-consumos-por-unidad')) return;
    await ir(sp, 'Clientes', 'Consumos por unidad', '/clientes/consumos');
    const pagina = sp.locator('app-consumos-por-unidad');
    await escribirYElegir(pagina, sp, 'Cliente', s.ficha.busqueda, s.ficha.nombre);
    await pagina.getByLabel('Desde (AAAA-MM-DD)', { exact: true }).fill(s.desde);
    await pagina.getByLabel('Hasta (AAAA-MM-DD)', { exact: true }).fill(s.hoy);
    await pagina.locator('[data-totales]').waitFor();
    for (const folio of s.consumos.folios)
      await filas(pagina).filter({ hasText: folio }).first().waitFor();
    await tomar(sp, 'clientes/09-consumos-por-unidad');
  });

  // ——— Seguimiento comercial: lo del vendedor ———
  const hayDelVendedor = hay(
    'seguimiento/01-mis-tareas',
    'seguimiento/02-por-seguir',
    'seguimiento/03-prospectos',
    'seguimiento/04-oportunidades',
    'seguimiento/05-embudo',
  );
  const vp = hayDelVendedor ? (await entrar(navegador, 'vendedor', s.vendedor)).p : null;

  await paso('manual clientes: mis tareas', async () => {
    if (!hay('seguimiento/01-mis-tareas')) return;
    await ir(vp, SEGUIMIENTO, 'Mis tareas', '/seguimiento/tareas');
    const pagina = vp.locator('app-crm-tareas');
    await filas(pagina).filter({ hasText: s.tareas.vencida }).first().waitFor();
    await filas(pagina).filter({ hasText: s.tareas.hoy }).first().waitFor();
    await pagina.getByRole('radio', { name: /^Vencidas \(\d+\)$/ }).waitFor();
    await tomar(vp, 'seguimiento/01-mis-tareas');
  });

  await paso('manual clientes: por seguir', async () => {
    if (!hay('seguimiento/02-por-seguir')) return;
    await ir(vp, SEGUIMIENTO, 'Por seguir', '/seguimiento/cotizaciones');
    const pagina = vp.locator('app-crm-cotizaciones');
    for (const folio of s.cotizaciones)
      await filas(pagina).filter({ hasText: folio }).first().waitFor();
    await tomar(vp, 'seguimiento/02-por-seguir');
  });

  await paso('manual clientes: prospectos', async () => {
    if (!hay('seguimiento/03-prospectos')) return;
    await ir(vp, SEGUIMIENTO, 'Prospectos', '/seguimiento/prospectos');
    const pagina = vp.locator('app-crm-prospectos');
    for (const n of s.prospectos) await filas(pagina).filter({ hasText: n }).first().waitFor();
    await tomar(vp, 'seguimiento/03-prospectos');
  });

  await paso('manual clientes: oportunidades y embudo', async () => {
    if (!hay('seguimiento/04-oportunidades', 'seguimiento/05-embudo')) return;
    if (hay('seguimiento/04-oportunidades')) {
      await ir(vp, SEGUIMIENTO, 'Oportunidades', '/seguimiento/oportunidades');
      const pagina = vp.locator('app-crm-oportunidades');
      for (const n of s.oportunidades) await filas(pagina).filter({ hasText: n }).first().waitFor();
      await tomar(vp, 'seguimiento/04-oportunidades');
    }
    if (hay('seguimiento/05-embudo')) {
      await ir(vp, SEGUIMIENTO, 'Embudo', '/seguimiento/embudo');
      const pagina = vp.locator('app-crm-embudo');
      for (const e of s.etapas.slice(0, 4))
        await pagina.locator('[data-etapa]').filter({ hasText: e }).first().waitFor();
      await pagina.locator('[data-moneda]').first().waitFor();
      await tomar(vp, 'seguimiento/05-embudo');
    }
  });

  // ——— Seguimiento comercial: lo del gerente (el supervisor) ———
  await paso('manual clientes: segmentos', async () => {
    if (!hay('seguimiento/06-segmentos')) return;
    await ir(sp, SEGUIMIENTO, 'Segmentos', '/seguimiento/segmentos');
    const pagina = sp.locator('app-crm-segmentos');
    for (const n of s.segmentos) await filas(pagina).filter({ hasText: n }).first().waitFor();
    await tomar(sp, 'seguimiento/06-segmentos');
  });

  await paso('manual clientes: etapas', async () => {
    if (!hay('seguimiento/07-etapas')) return;
    await ir(sp, SEGUIMIENTO, 'Etapas', '/seguimiento/etapas');
    const pagina = sp.locator('app-crm-etapas');
    for (const n of s.etapas) await filas(pagina).filter({ hasText: n }).first().waitFor();
    await tomar(sp, 'seguimiento/07-etapas');
  });

  await paso('manual clientes: equipo', async () => {
    if (!hay('seguimiento/08-equipo')) return;
    await ir(sp, SEGUIMIENTO, 'Equipo', '/seguimiento/equipo');
    const pagina = sp.locator('app-crm-tareas');
    await filas(pagina).filter({ hasText: s.tareas.vencida }).first().waitFor();
    await filas(pagina).filter({ hasText: s.tareaDelSupervisor }).first().waitFor();
    await tomar(sp, 'seguimiento/08-equipo');
  });

  await paso('manual clientes: indicadores con clientes sin compra', async () => {
    if (!hay('seguimiento/09-indicadores')) return;
    await ir(sp, SEGUIMIENTO, 'Indicadores', '/seguimiento/indicadores');
    const pagina = sp.locator('app-crm-indicadores');
    await pagina.locator('[data-tarjeta-conversion]').waitFor();
    await pagina
      .getByLabel('Clientes sin compra en (días; vacío: no se consulta)', { exact: true })
      .fill(String(s.diasSinCompra));
    await pagina.getByRole('button', { name: 'Consultar', exact: true }).click();
    await pagina.locator('[data-sin-compra-resumen]').waitFor();
    await filas(pagina.locator('[data-sin-compra]')).first().waitFor();
    await tomar(sp, 'seguimiento/09-indicadores');
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerClientes({ navegador, siembra, datos, lib });
}
