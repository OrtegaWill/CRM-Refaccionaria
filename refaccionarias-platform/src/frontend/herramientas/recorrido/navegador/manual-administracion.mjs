// Guion del capítulo de ADMINISTRACIÓN del recorrido «manual» (IT-1313; DEC-345): capturas de los capítulos `administracion/` y
// `reportes/` del manual de usuario. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que necesita (el
// supervisor, la persona desactivada, el rol con límite, la sucursal, el producto y la persona de la solicitud) lo deja
// `manual-administracion.mjs` (`preparar`). Entra el supervisor (copia del Administrador de empresa: administra usuarios, roles
// y sucursales, resuelve autorizaciones, consulta la bitácora y todos los reportes); se llega a cada pantalla con clics, como un
// usuario (`page.goto` solo en la entrada, dentro de `entrar`), y cada captura se toma con `capturaManual` con el nombre que ya
// citan los capítulos.
//
// Administración se MUESTRA sin cambiar nada que usen los demás capítulos (este corre primero, por orden alfabético): el alta
// del usuario y el rol se abren y se cierran sin guardar. La bandeja de autorizaciones necesita una solicitud pendiente: justo
// antes de fotografiarla, `vendedor1` pide por la API un descuento a mano sobre su límite (su rol lo tiene en cero, así que la
// venta responde 428 y no se crea ningún documento); tras la captura el supervisor la rechaza por la API, así que ningún otro
// capítulo la ve pendiente. Reportes: la lista, «Ventas por periodo» de hoy (con datos), de un día sin ventas (sin datos) y una exportación
// de 120 días (pasa de los 93 de fábrica, así que se prepara en «Mis exportaciones»); la exportación es del supervisor y solo él
// la ve.
//
// `06-pcs` y `07-pc-codigo-de-alta` (IT-1406): Administración > PCs solo existe con la bandera `pcConParDeClaves`, que la copia del
// recorrido `manual` lleva solo con `--capitulo administracion` (`banderas-recorrido.mjs`, `manualConPc`). Entonces `preparar`
// registra dos PCs y deja en `siembra.pc` el código de la del navegador: el guion primero activa el navegador como esa PC (el
// mismo paso que `navegador/pcs.mjs`, «El navegador se activa como PC y entra con la prueba de posesión») y después toma las 14
// capturas. Sin `siembra.pc` (cualquier otra lista de capítulos) las dos siguen apagadas con su motivo (`ESPERAN_FICHA`).
// No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node (`manual-administracion.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';
import { clienteApi } from './manual-caja.mjs';

const ADM = 'administracion';
const REP = 'reportes';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1313 (carpeta, nombre, ruta y el texto alternativo con que la cita su
 * capítulo). La ruta es la de la página que queda a la vista: un cuadro o un panel no la cambian.
 */
export const CAPTURAS = Object.freeze(
  [
    [ADM, '01-usuarios', '/administracion/usuarios', 'Lista de usuarios con su estado'],
    [ADM, '02-usuario-nuevo', '/administracion/usuarios', 'Cuadro de nuevo usuario'],
    [ADM, '03-roles', '/administracion/roles', 'Lista de roles con su origen'],
    [ADM, '04-rol-permisos', '/administracion/roles', 'Permisos de un rol con sus límites'],
    [ADM, '05-sucursal', '/administracion/sucursales', 'Lista de sucursales'],
    [ADM, '06-pcs', '/administracion/pcs', 'Lista de PCs con su estado, método y protección'],
    [ADM, '07-pc-codigo-de-alta', '/administracion/pcs', 'Cuadro con el código de una PC'],
    [
      ADM,
      '08-autorizaciones',
      '/administracion/autorizaciones',
      'Bandeja de autorizaciones pendientes',
    ],
    [ADM, '09-bitacora', '/administracion/bitacora', 'Registros de la bitácora'],
    [REP, '01-lista-de-reportes', '/reportes', 'Lista de reportes agrupados, con el buscador'],
    [
      REP,
      '02-reporte-con-filtros',
      '/reportes/ventas',
      'Reporte con sus filtros y el botón Consultar',
    ],
    [
      REP,
      '03-reporte-sin-datos',
      '/reportes/ventas',
      'Reporte sin datos con el botón Consultar de nuevo',
    ],
    [REP, '04-exportar', '/reportes/ventas', 'Botones de exportación de un reporte'],
    [
      REP,
      '05-mis-exportaciones',
      '/reportes/ventas',
      'Panel Mis exportaciones con el estado de cada archivo',
    ],
  ].map(([carpeta, nombre, ruta, alt, extra = {}]) =>
    Object.freeze({ carpeta, nombre, ruta, alt, daga: false, ...extra }),
  ),
);

/** Las capturas † que el coordinador aprobó por escrito (nombres de `CAPTURAS`). La ficha IT-1313 no tiene ninguna †. */
export const DAGA_CON_VISTO_BUENO = Object.freeze([]);

const SIN_PCS =
  'Administración > PCs solo existe con la bandera pcConParDeClaves, que el recorrido manual enciende solo con ' +
  '--capitulo administracion (banderas-recorrido.mjs, IT-1406): con otra lista de capítulos esta captura no se toma';

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué): la pantalla existe en el producto, pero no en el
 * entorno del recorrido `manual`. Se apagan aquí en lugar de fotografiar otra pantalla.
 */
export const ESPERAN_FICHA = Object.freeze({
  '06-pcs': SIN_PCS,
  '07-pc-codigo-de-alta': SIN_PCS,
});

/** Las capturas de Administración > PCs: solo con la bandera `pcConParDeClaves` (IT-1406). */
export const DE_PCS = Object.freeze(['06-pcs', '07-pc-codigo-de-alta']);

/** Lo que espera ficha según la bandera: con ella encendida, las de PCs ya no esperan (las demás de `esperan`, sí). */
export function esperanCon({ pcConParDeClaves = false, esperan = ESPERAN_FICHA } = {}) {
  if (!pcConParDeClaves) return esperan;
  return Object.freeze(
    Object.fromEntries(Object.entries(esperan).filter(([n]) => !DE_PCS.includes(n))),
  );
}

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

// ——— La solicitud de la bandeja (por la API, dentro del guion) ———

/**
 * La solicitud pendiente que pidió `vendedor1` (descuento a mano sobre su límite). Devuelve `{ problemas, id }`: exactamente una
 * con ese id, pendiente, de esa acción y de esa persona.
 */
export function solicitudPendiente(solicitudes, { id, solicitante }) {
  const suya = (solicitudes ?? []).filter((a) => a.id === id);
  const p = [];
  if (suya.length !== 1)
    p.push(`la solicitud ${id ?? 'sin id'} no está entre las pendientes (${suya.length})`);
  else {
    const a = suya[0];
    if (a.estado !== 'pendiente') p.push(`la solicitud está ${a.estado}, no pendiente`);
    if (a.accion !== 'ven.descuento.autorizar')
      p.push(`la solicitud es de ${a.accion}, no de un descuento`);
    if (a.solicitante?.nombre !== solicitante)
      p.push(`la pidió ${a.solicitante?.nombre ?? 'nadie'}, no ${solicitante}`);
  }
  return { problemas: p, id: suya.length === 1 ? id : null };
}

/**
 * `vendedor1` pide la venta con el descuento a mano: primero el cálculo (sin autorización, solo lectura) para mandar el total que
 * da el servidor, luego la venta, que debe responder 428. Devuelve el id de la solicitud. Si la venta se guardara (201), lo dice:
 * habría quedado un documento pendiente de cobro que vería Caja.
 */
export async function pedirDescuento(api, token, { conceptoId, cantidad, descuento }) {
  const linea = {
    lineaId: globalThis.crypto.randomUUID(),
    conceptoId,
    cantidad,
    descuentoManual: descuento,
  };
  const calculo = await api.exigir([200], 'POST', '/ven/precios/calcular', {
    token,
    cuerpo: { lineas: [linea], incluirExistencia: false },
  });
  const total = calculo?.totales?.total;
  if (typeof total !== 'number') throw new Error('El cálculo del descuento no trajo el total');
  const r = await api.llamar('POST', '/ven/documentos', {
    token,
    cuerpo: {
      documentoId: globalThis.crypto.randomUUID(),
      lineas: [linea],
      totalEsperado: total,
      aCredito: false,
    },
  });
  if (r.estado !== 428 || !r.cuerpo?.solicitudId)
    throw new Error(
      `La venta con descuento a mano respondió ${r.estado} y no 428: ${String(r.texto ?? '').slice(0, 300)}`,
    );
  return r.cuerpo.solicitudId;
}

// ——— La PC del navegador (IT-1406) ———

/**
 * Activa el navegador como la PC que registró `preparar` (`siembra.pc`), como el paso A de `navegador/pcs.mjs`: en una
 * página propia escribe el código y el nombre, activa y espera el inicio de sesión. Devuelve un «navegador» cuyo
 * `newContext` entrega ESE contexto (con la identidad de la PC en su IndexedDB), para que `entrar` abra en él la página del
 * supervisor con todo su registro de consola y red. La página de la activación se cierra antes.
 */
export async function activarComoPc(navegador, pc, { base = '', registrar } = {}) {
  if (!pc?.codigo || !pc?.nombre) throw new Error('Manual administración: falta la PC sembrada');
  const ctx = await navegador.newContext({
    viewport: { width: 1280, height: 720 },
    locale: 'es-MX',
  });
  const p = await ctx.newPage();
  registrar?.('activar-pc', p);
  await p.goto(base + '/');
  await p.getByRole('heading', { name: 'Activar esta computadora' }).waitFor();
  await p.getByLabel('Código de activación').fill(pc.codigo);
  await p.getByLabel('Nombre de esta computadora (opcional)').fill(pc.nombre);
  await p.getByRole('button', { name: 'Activar esta computadora' }).click();
  // Activada: la aplicación pasa al inicio de sesión (la prueba de posesión la hace al entrar).
  await p.getByLabel('Usuario').waitFor();
  await p.close();
  return { newContext: async () => ctx };
}

// ——— Ayudas de pantalla ———

/** Las filas de datos de una `ui-tabla`. */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Los diálogos y paneles abiertos (`SuperposicionServicio`: `.ui-dialogo` y `.ui-panel-lateral`). */
const CAPAS = '.ui-dialogo, .ui-panel-lateral';

/** Si se abre la confirmación de descartar lo capturado, la acepta (su botón de enviar es el de confirmar). */
/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona` (como en `manual-caja.mjs`). */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
}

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

/** Cierra el diálogo o panel de encima con la X de su encabezado, sin guardar; si pregunta por lo capturado, descarta. */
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

/** Lanza si lo comprobado por la API antes de una captura trae problemas. */
function exigirSinProblemas(que, problemas) {
  if (problemas.length) throw new Error(`Manual administración: ${que}: ${problemas.join(' | ')}`);
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada y devuelve si lo hizo; cada paso de pantalla se
 * salta entero si ninguna de sus capturas está habilitada. `lib` y `api` se pasan desde fuera (en las pruebas, de mentira), y
 * `capturas` también.
 */
export async function recorrerAdministracion({
  navegador,
  siembra: s,
  datos,
  lib,
  api = clienteApi({ api: s.api, tokenTerminal: s.tokenTerminal }),
  capturas = capturasHabilitadas({ esperan: esperanCon({ pcConParDeClaves: Boolean(s.pc) }) }),
}) {
  const { entrar, irA, paso, observado } = lib;
  const habilitadas = new Map(capturas.map((x) => [x.nombre, x]));
  datos.habilitadas = [...habilitadas.keys()];
  datos.capturadas = [];
  datos.estados = {};
  const hay = (...nombres) => nombres.some((n) => habilitadas.has(n));
  const tomar = async (p, nombre) => {
    const x = CAPTURAS.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Captura desconocida en el guion: ${nombre}`);
    if (!habilitadas.has(nombre)) return false;
    await capturaManual(p, { perfil: 'escritorio', ruta: x.ruta, nombre, carpeta: x.carpeta });
    datos.capturadas.push(nombre);
    return true;
  };
  /** Administración > subsección (pestaña o «Más opciones»), con clics, y espera a estar en su ruta. */
  const ir = async (p, subseccion, ruta) => {
    await irA(p, 'Administración', subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  /** Lo comprobado por la API antes de una captura queda en `datos.estados` (lo revisa `comprobar`) y, si falla, para. */
  const anotar = (que, problemas) => {
    datos.estados[que] = problemas;
    exigirSinProblemas(que, problemas);
  };

  // IT-1406: con la bandera de PCs la aplicación pide activar la computadora antes del inicio de sesión: primero se activa.
  let entrada = navegador;
  if (s.pc)
    await paso('manual administración: el navegador se activa como PC', async () => {
      entrada = await activarComoPc(navegador, s.pc, { base: lib.base, registrar: lib.registrar });
      datos.pcActivada = s.pc.nombre;
    });
  const sp = (await entrar(entrada, 'supervisor', s.supervisor)).p;

  // ——— Administración ———
  await paso('manual administración: usuarios y usuario nuevo', async () => {
    if (!hay('01-usuarios', '02-usuario-nuevo')) return;
    await ir(sp, 'Usuarios', '/administracion/usuarios');
    const lista = sp.locator('app-usuarios');
    for (const nombre of s.usuariosALaVista)
      await filas(lista).filter({ hasText: nombre }).first().waitFor();
    await lista.locator('[data-indicadores-administracion]').waitFor();
    await tomar(sp, '01-usuarios');
    if (!hay('02-usuario-nuevo')) return;
    await lista.getByRole('button', { name: /^Nuevo usuario/ }).click();
    const d = sp.locator('app-usuario-nuevo');
    await d.waitFor();
    await d.getByLabel('Nombre', { exact: true }).fill(s.usuarioNuevo.nombre);
    await d.getByLabel('Nombre de acceso', { exact: true }).fill(s.usuarioNuevo.acceso);
    await tomar(sp, '02-usuario-nuevo');
    // Sin «Crear usuario»: se cierra y se descarta lo escrito.
    await cerrarCapa(sp);
  });

  await paso('manual administración: roles y permisos de un rol', async () => {
    if (!hay('03-roles', '04-rol-permisos')) return;
    await ir(sp, 'Roles', '/administracion/roles');
    const lista = sp.locator('app-roles');
    await filas(lista).filter({ hasText: s.rol.nombre }).first().waitFor();
    await filas(lista).filter({ hasText: s.rol.otraCopia }).first().waitFor();
    await tomar(sp, '03-roles');
    if (!hay('04-rol-permisos')) return;
    await lista.getByRole('button', { name: `Abrir el rol ${s.rol.nombre}`, exact: true }).click();
    const f = sp.locator('app-rol-formulario');
    const limite = f.locator(`[data-limite="${s.rol.permiso}"]`);
    await limite.waitFor();
    // El panel se desplaza por dentro: se trae a la vista el permiso con límite (su casilla y su número).
    await limite.scrollIntoViewIfNeeded();
    const valor = await limite.inputValue();
    anotar(
      'límite del rol en pantalla',
      valor === String(s.rol.limite) ? [] : [`el límite dice «${valor}» y no ${s.rol.limite}`],
    );
    await tomar(sp, '04-rol-permisos');
    // Sin «Guardar cambios»: no se cambió nada.
    await cerrarCapa(sp);
  });

  await paso('manual administración: sucursales', async () => {
    if (!hay('05-sucursal')) return;
    await ir(sp, 'Sucursales y empresa', '/administracion/sucursales');
    const lista = sp.locator('app-sucursales');
    await filas(lista).filter({ hasText: s.sucursal }).first().waitFor();
    await tomar(sp, '05-sucursal');
  });

  // Solo con la bandera de PCs (IT-1406; sin ella, la pestaña no existe y las dos esperan ficha). La lista muestra la PC del
  // navegador «(esta PC)» y la pendiente; el código de alta se genera para la pendiente (nadie lo usa) y se cierra con «Listo».
  await paso('manual administración: PCs y código de alta', async () => {
    if (!hay(...DE_PCS)) return;
    if (!s.pc) throw new Error('Manual administración: las capturas de PCs piden la PC sembrada');
    await ir(sp, 'PCs', '/administracion/pcs');
    const lista = sp.locator('app-pcs');
    await filas(lista).filter({ hasText: s.pc.nombre }).first().waitFor();
    await filas(lista).filter({ hasText: s.pc.pendiente }).first().waitFor();
    await tomar(sp, '06-pcs');
    if (!hay('07-pc-codigo-de-alta')) return;
    await lista
      .getByRole('button', { name: `Generar código de ${s.pc.pendiente}`, exact: true })
      .click();
    const d = sp.locator('app-codigo-pc');
    await d.locator('[data-codigo]').waitFor();
    await tomar(sp, '07-pc-codigo-de-alta');
    await d.getByRole('button', { name: 'Listo', exact: true }).click();
    await d.waitFor({ state: 'detached' });
  });

  await paso('manual administración: autorizaciones pendientes', async () => {
    if (!hay('08-autorizaciones')) return;
    const supervisor = await api.sesion(s.supervisor);
    const vendedor = await api.sesion(s.solicitud.persona);
    const id = await pedirDescuento(api, vendedor, s.solicitud);
    try {
      const pendientes =
        (
          await api.exigir(
            [200],
            'GET',
            '/core/autorizaciones?estado=pendiente&pagina=1&tamano=100',
            {
              token: supervisor,
            },
          )
        ).datos ?? [];
      anotar(
        'solicitud pendiente',
        solicitudPendiente(pendientes, { id, solicitante: s.solicitud.persona.nombre }).problemas,
      );
      await ir(sp, 'Autorizaciones', '/administracion/autorizaciones');
      const lista = sp.locator('app-autorizaciones');
      await filas(lista).filter({ hasText: s.solicitud.persona.nombre }).first().waitFor();
      await tomar(sp, '08-autorizaciones');
    } finally {
      // Nadie más la ve pendiente: el supervisor la rechaza (con motivo, como pide la pantalla).
      await api.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${id}/rechazar`, {
        token: supervisor,
        cuerpo: { motivo: s.solicitud.motivoDelRechazo },
      });
    }
  });

  await paso('manual administración: bitácora', async () => {
    if (!hay('09-bitacora')) return;
    await ir(sp, 'Bitácora', '/administracion/bitacora');
    const pagina = sp.locator('app-bitacora');
    await filas(pagina).first().waitFor();
    await Promise.all([
      sp.waitForResponse(
        (r) => r.url().includes('/core/bitacora') && r.request().method() === 'GET',
      ),
      pagina.getByRole('button', { name: 'Consultar', exact: true }).click(),
    ]);
    await filas(pagina).first().waitFor();
    await tomar(sp, '09-bitacora');
  });

  // ——— Reportes ———
  await paso('manual reportes: lista de reportes', async () => {
    if (!hay('01-lista-de-reportes')) return;
    await irA(sp, 'Reportes');
    await sp.waitForURL((u) => rutaCoincide('/reportes', u.href));
    const lista = sp.locator('app-lista-reportes');
    await lista.getByLabel('Buscar un reporte', { exact: true }).waitFor();
    for (const grupo of s.reportes.grupos)
      await lista.getByRole('heading', { name: grupo, exact: true }).waitFor();
    await tomar(sp, '01-lista-de-reportes');
  });

  await paso('manual reportes: un reporte, sin datos, exportar y mis exportaciones', async () => {
    if (
      !hay('02-reporte-con-filtros', '03-reporte-sin-datos', '04-exportar', '05-mis-exportaciones')
    )
      return;
    const R = s.reportes;
    if (!hay('01-lista-de-reportes')) {
      await irA(sp, 'Reportes');
      await sp.waitForURL((u) => rutaCoincide('/reportes', u.href));
    }
    const lista = sp.locator('app-lista-reportes');
    await lista.locator('a[data-reporte]').filter({ hasText: R.titulo }).first().click();
    await sp.waitForURL((u) => rutaCoincide(R.ruta, u.href));
    const pagina = sp.locator('app-reporte');
    const tabla = pagina.locator('app-tabla-reporte');
    // Abre con el periodo de hoy y consulta solo: con las ventas del día.
    await tabla.waitFor();
    await tomar(sp, '02-reporte-con-filtros');

    if (hay('03-reporte-sin-datos')) {
      // Un día sin ventas (antes de la instalación), escrito en Desde y Hasta: «Ayer» puede traer ventas de la siembra común.
      await pagina
        .getByLabel(/^Desde/)
        .first()
        .fill(R.diaSinDatos);
      await pagina
        .getByLabel(/^Hasta/)
        .first()
        .fill(R.diaSinDatos);
      // Agrupado por día trae una fila por día aunque no haya ventas; por vendedor, el día sin ventas queda vacío.
      await elegirEn(pagina, sp, 'Agrupar por', R.agruparSinDatos);
      await pagina.locator('[data-consultar]').click();
      await pagina.locator('[data-vacio]').waitFor();
      await tomar(sp, '03-reporte-sin-datos');
      await elegirEn(pagina, sp, 'Agrupar por', R.agruparDeFabrica);
      await pagina.locator('[data-atajo=hoy]').click();
      await pagina.locator('[data-consultar]').click();
      await tabla.waitFor();
    }
    if (!hay('04-exportar', '05-mis-exportaciones')) return;
    // Se exporta lo que está en los filtros, aunque no se haya consultado: 120 días, más de los 93 que se ven en pantalla.
    // Con ese periodo la pantalla pide las opciones de sus filtros y el servidor las rechaza con 422 (periodo largo, corrida
    // 52742708336): el guion lo provoca a propósito, así que esos 422 no cuentan como error de consola mientras dure.
    if (observado) observado.esperadoConsola = /\b422 \(Unprocessable/;
    try {
      await pagina
        .getByLabel(/^Desde/)
        .first()
        .fill(R.desdeExportacion);
      await pagina.locator('[data-vencido]').waitFor();
      await tomar(sp, '04-exportar');
      if (!hay('05-mis-exportaciones')) return;
      const panel = sp.getByRole('region', { name: 'Mis exportaciones' });
      for (const formato of ['xlsx', 'pdf']) {
        await pagina.locator(`[data-exportar=${formato}]`).click();
        await panel.waitFor();
        if (formato === 'xlsx') {
          await sp.keyboard.press('Escape');
          await panel.waitFor({ state: 'detached' });
        }
      }
      // Las dos quedan listas (la tarea de fondo las prepara en segundos).
      await sp.waitForFunction(
        (n) => document.querySelectorAll('li.exportacion[data-estado=lista]').length >= n,
        2,
        { timeout: 60_000 },
      );
      await tomar(sp, '05-mis-exportaciones');
      await sp.keyboard.press('Escape');
      await panel.waitFor({ state: 'detached' });
    } finally {
      if (observado) observado.esperadoConsola = null;
    }
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerAdministracion({ navegador, siembra, datos, lib });
}
