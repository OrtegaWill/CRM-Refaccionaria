// Guion del capítulo de TRASPASOS ENTRE SUCURSALES del recorrido «manual» (IT-1332; DEC-345): las capturas de
// `docs/manual-usuario/traspasos-entre-sucursales/`. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo
// que necesita (el almacenista de la siembra común y lo que se leyó por la API) lo deja `manual-traspasos-red.mjs` (`preparar`).
//
// El recorrido corre con UNA sola sucursal y SIN servidor central. Lo que cruza de una sucursal a otra (la solicitud que otra
// sucursal nos hace, el traspaso que llega, la existencia que publican las demás) solo viaja como evento por el central
// (SPEC-INV-003; en el servidor lo escriben los aplicadores de eventos, `SolicitudRedAplicar`, `TraspasoEntranteAplicar` y
// `ExistenciaRedAplicar`), y pedir o enviar a otra sucursal exige que exista otra sucursal activa de la empresa
// (`inv.traspaso.sucursal_no_valida`). Aquí no se simula el central ni otra sucursal: se toman solo las cuatro listas, vacías,
// y las demás capturas quedan en `ESPERAN_FICHA` con su motivo.
//
// Entra el almacenista (tiene los permisos de pedir, enviar y recibir, y el de consultar existencias). Se llega a cada pestaña
// con clics por el menú de Existencias (`page.goto` solo en `entrar`). Antes de cada captura se comprueba por la API, con una
// sesión propia del almacenista abierta desde este guion, que la lista que se fotografía está vacía y que no hay otra
// sucursal; si no, el paso falla y no se fotografía. El guion solo mira: no crea ni cambia nada.
//
// No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node (`manual-traspasos-red.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';
import { clienteApi } from './manual-caja.mjs';

const CARPETA = 'traspasos-entre-sucursales';
const SOLICITUDES = '/existencias/solicitudes-red';
const TRASPASOS = '/existencias/traspasos-red';
const RECEPCION = '/existencias/recepcion-red';
const SEGUIMIENTO = '/existencias/cierre-red';
const EXISTENCIA = '/existencias/existencia-red';

/**
 * Las capturas del capítulo, en el orden de la ficha (nombre, ruta y el texto alternativo con que la cita su capítulo
 * numerado). La ruta es la de la página que queda a la vista: un panel no la cambia.
 */
export const CAPTURAS = Object.freeze(
  [
    ['01-solicitudes-lista', SOLICITUDES, 'Lista de solicitudes a otras sucursales'],
    ['02-solicitud-nueva', SOLICITUDES, 'Panel Nueva solicitud a otra sucursal con dos productos'],
    ['03-solicitud-recibida', SOLICITUDES, 'Detalle de una solicitud recibida con Crear traspaso'],
    ['04-traspasos-lista', TRASPASOS, 'Lista de traspasos a sucursal'],
    ['05-traspaso-nuevo', TRASPASOS, 'Panel Nuevo traspaso a sucursal con productos'],
    [
      '06-traspaso-detalle',
      TRASPASOS,
      'Detalle de un traspaso a sucursal autorizado con el botón Enviar',
    ],
    ['07-hoja-de-envio', TRASPASOS, 'Vista de impresión de la hoja de envío'],
    ['08-por-recibir-lista', RECEPCION, 'Lista de traspasos por recibir'],
    [
      '09-recibir-traspaso',
      RECEPCION,
      'Recepción de un traspaso con cantidades en buen estado y dañadas',
    ],
    ['10-seguimiento-lista', SEGUIMIENTO, 'Lista de seguimiento de traspasos a sucursal'],
    [
      '11-seguimiento-enviar',
      SEGUIMIENTO,
      'Seguimiento de un traspaso autorizado con la columna Enviar',
    ],
    ['12-seguimiento-cerrar', SEGUIMIENTO, 'Cierre de un traspaso con diferencia y su motivo'],
    [
      '13-existencia-otras-sucursales',
      EXISTENCIA,
      'Existencia de un producto en otras sucursales, con la fecha de cada dato',
    ],
  ].map(([nombre, ruta, alt]) => Object.freeze({ carpeta: CARPETA, nombre, ruta, alt })),
);

const SIN_OTRA =
  'el recorrido tiene una sola sucursal y sin central: `GET /inv/sucursales-red` responde vacío';

/**
 * Capturas que esperan otra ficha (nombre → por qué): la que dé al recorrido el central y una segunda sucursal, o la decisión
 * del coordinador. Comprobado en el servidor (IT-1332, paso 4): ninguna se alcanza con una sola sucursal sin simular el
 * central ni otra sucursal, y la ficha prohíbe simularlos.
 */
export const ESPERAN_FICHA = Object.freeze({
  '02-solicitud-nueva': `${SIN_OTRA}; el panel abre, pero en «Pedir a la sucursal» muestra «No hay otras sucursales.» en lugar del selector, y la captura contradiría el paso que ilustra (elegir la sucursal). Se puede encender si el coordinador acepta ese aviso a la vista`,
  '03-solicitud-recibida': `una solicitud recibida es la copia que el central entrega desde otra sucursal (\`inv_solicitud_red_recibida\`, la escribe solo \`SolicitudRedAplicar\` al aplicar el evento); ${SIN_OTRA}`,
  '05-traspaso-nuevo': `${SIN_OTRA}; el panel abre, pero en «Sucursal de destino» muestra «No hay otras sucursales.» en lugar del selector, y la captura contradiría el paso que ilustra (elegir la sucursal de destino). Se puede encender si el coordinador acepta ese aviso a la vista`,
  '06-traspaso-detalle': `crear un traspaso a sucursal exige otra sucursal activa de la empresa (\`POST /inv/traspasos\` con \`sucursalDestinoId\`; si no, \`inv.traspaso.sucursal_no_valida\`); ${SIN_OTRA}`,
  '07-hoja-de-envio': `la hoja de envío es de un traspaso a sucursal ya enviado, y crearlo exige otra sucursal activa (\`inv.traspaso.sucursal_no_valida\`); ${SIN_OTRA}`,
  '09-recibir-traspaso': `un traspaso por recibir es el que el central entrega desde otra sucursal (\`inv_traspaso_entrante\`, lo escribe solo \`TraspasoEntranteAplicar\` al aplicar el evento); ${SIN_OTRA}`,
  '11-seguimiento-enviar': `pide un traspaso a sucursal autorizado, y crearlo exige otra sucursal activa (\`inv.traspaso.sucursal_no_valida\`); ${SIN_OTRA}`,
  '12-seguimiento-cerrar': `pide un traspaso a sucursal enviado con lo recibido por la otra sucursal, que llega solo por evento del central; crearlo exige otra sucursal activa (\`inv.traspaso.sucursal_no_valida\`); ${SIN_OTRA}`,
  '13-existencia-otras-sucursales': `la existencia de otras sucursales es la que cada una publica por el central (\`inv_existencia_red\`, la escribe solo \`ExistenciaRedAplicar\`); sin ella la pantalla dice «No hay otras sucursales con datos de este producto.» y no muestra ninguna sucursal ni fecha, que es lo que la captura ilustra`,
});

/** Las capturas que se toman en esta corrida, en el orden de la ficha. */
export function capturasHabilitadas({ esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter((x) => !Object.hasOwn(esperan, x.nombre));
}

/** Las que quedan pendientes, con su motivo. */
export function capturasPendientes({ esperan = ESPERAN_FICHA } = {}) {
  return CAPTURAS.filter((x) => Object.hasOwn(esperan, x.nombre)).map((x) => ({
    carpeta: x.carpeta,
    nombre: x.nombre,
    motivo: esperan[x.nombre],
  }));
}

/**
 * Cada lista que se fotografía: la pestaña de Existencias, su componente, la lectura de la API que la llena (sin filtro:
 * ninguna fila en ningún estado) y su captura.
 */
export const LISTAS = Object.freeze([
  Object.freeze({
    captura: '01-solicitudes-lista',
    que: 'solicitudes enviadas',
    pestana: 'Solicitudes a sucursales',
    componente: 'app-solicitudes-red',
    api: '/inv/solicitudes-red?direccion=enviadas&pagina=1&tamano=1',
  }),
  Object.freeze({
    captura: '04-traspasos-lista',
    que: 'traspasos a sucursal',
    pestana: 'Traspasos a sucursal',
    componente: 'app-traspasos-red',
    api: '/inv/traspasos?destino=sucursal&pagina=1&tamano=1',
  }),
  Object.freeze({
    captura: '08-por-recibir-lista',
    que: 'traspasos por recibir',
    pestana: 'Traspasos por recibir',
    componente: 'app-recepcion-red',
    api: '/inv/traspasos-entrantes?pagina=1&tamano=1',
  }),
  Object.freeze({
    captura: '10-seguimiento-lista',
    que: 'seguimiento de traspasos a sucursal',
    pestana: 'Seguimiento de traspasos a sucursal',
    componente: 'app-cierre-red',
    api: '/inv/traspasos?destino=sucursal&pagina=1&tamano=1',
  }),
]);

/** Lo que se comprueba por la API en el guion antes de cada captura (las claves de `datos.estados`). */
export const ESTADOS_DEL_GUION = Object.freeze(LISTAS.map((x) => `${x.que} sin filas`));

// ——— Comprobaciones por la API (funciones puras sobre lo leído; devuelven la lista de problemas) ———

/** El total de una página de la API (`total`, o las filas de `datos` si no lo trae); `null` si no se leyó. */
export function totalDe(pagina) {
  if (!pagina || typeof pagina !== 'object') return null;
  if (Number.isInteger(pagina.total)) return pagina.total;
  return Array.isArray(pagina.datos) ? pagina.datos.length : null;
}

/** Una lista de la API sin ninguna fila. */
export function problemasDeListaVacia(que, pagina) {
  const n = totalDe(pagina);
  if (n === null) return [`${que}: no se leyó la lista`];
  return n === 0 ? [] : [`${que}: ${n} fila(s) (se esperaba la lista vacía)`];
}

/** Ninguna otra sucursal activa de la empresa (la premisa de todo `ESPERAN_FICHA`). */
export function problemasDeSucursalesRed(sucursales) {
  if (!Array.isArray(sucursales)) return ['otras sucursales: no se leyó la lista'];
  return sucursales.length === 0
    ? []
    : [
        `otras sucursales: ${sucursales.length} (se esperaba ninguna; revisar ESPERAN_FICHA con el coordinador)`,
      ];
}

/** Lanza con los problemas (el paso falla y la captura no se toma). */
function exigirSinProblemas(que, problemas) {
  if (problemas.length) throw new Error(`Manual traspasos-red: ${que}: ${problemas.join(' | ')}`);
}

/** Lectura de la API con una persona; renueva su sesión cada 10 minutos (el token vive 15). */
export function lectorDe(api, persona, ahora = Date.now) {
  let token = null;
  let desde = 0;
  return async (ruta) => {
    if (!token || ahora() - desde > 10 * 60_000) {
      token = await api.sesion(persona);
      desde = ahora();
    }
    return api.exigir([200], 'GET', ruta, { token });
  };
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada; cada lista se visita y se comprueba siempre.
 * `lib` y `api` se pasan desde fuera (en las pruebas, de mentira).
 */
export async function recorrerTraspasosRed({
  navegador,
  siembra: s,
  datos,
  lib,
  api = clienteApi({ api: s.api, tokenTerminal: s.tokenTerminal }),
  capturas = capturasHabilitadas(),
}) {
  const { entrar, irA, paso } = lib;
  const habilitadas = new Map(capturas.map((x) => [x.nombre, x]));
  datos.habilitadas = [...habilitadas.keys()];
  datos.capturadas = [];
  datos.estados = {};
  const tomar = async (p, nombre) => {
    const x = CAPTURAS.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Captura desconocida en el guion: ${nombre}`);
    if (!habilitadas.has(nombre)) return false;
    await capturaManual(p, { perfil: 'escritorio', ruta: x.ruta, nombre, carpeta: x.carpeta });
    datos.capturadas.push(nombre);
    return true;
  };
  /** Lo comprobado por la API antes de una captura queda en `datos.estados` (lo revisa `comprobar`) y, si falla, para. */
  const anotar = (que, problemas) => {
    datos.estados[que] = problemas;
    exigirSinProblemas(que, problemas);
  };
  // Solo lee: la sesión del almacenista por la API (ve las cinco pestañas del capítulo).
  const leer = lectorDe(api, s.almacenista);
  const a = (await entrar(navegador, 'almacenista', s.almacenista)).p;

  for (const x of LISTAS) {
    const ruta = CAPTURAS.find((y) => y.nombre === x.captura).ruta;
    await paso(`manual traspasos-red: ${x.que}`, async () => {
      await irA(a, 'Existencias', x.pestana);
      await a.waitForURL((u) => rutaCoincide(ruta, u.href));
      const lista = a.locator(x.componente);
      // La tabla vacía (no el aviso de «sin permiso», que también es un `ui-estado-vacio`, fuera de la tabla).
      await lista.locator('ui-tabla ui-estado-vacio').first().waitFor();
      const problemas = [
        ...problemasDeSucursalesRed(await leer('/inv/sucursales-red')),
        ...problemasDeListaVacia(x.que, await leer(x.api)),
      ];
      anotar(`${x.que} sin filas`, problemas);
      await tomar(a, x.captura);
    });
  }
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerTraspasosRed({ navegador, siembra, datos, lib });
}
