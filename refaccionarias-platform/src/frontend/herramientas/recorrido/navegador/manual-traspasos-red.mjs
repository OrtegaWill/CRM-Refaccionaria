// Guion del capítulo de TRASPASOS ENTRE SUCURSALES del recorrido «manual» (IT-1332; DEC-345): las capturas de
// `docs/manual-usuario/traspasos-entre-sucursales/`. Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo
// que necesita (el almacenista y el supervisor de la siembra común, la segunda sucursal y lo que se leyó por la API) lo deja
// `manual-traspasos-red.mjs` (`preparar`).
//
// El recorrido corre SIN servidor central. Lo que cruza de una sucursal a otra (la solicitud que otra sucursal nos hace, el
// traspaso que llega, la existencia que publican las demás) solo viaja como evento por el central (SPEC-INV-003; en el servidor
// lo escriben los aplicadores de eventos, `SolicitudRedAplicar`, `TraspasoEntranteAplicar` y `ExistenciaRedAplicar`). Con el
// visto bueno del coordinador (31-dic), esas tres capturas (`SIMULAN_EL_CENTRAL`) se toman con la segunda sucursal: el
// navegador recibe, solo para tres lecturas (`GET` de las solicitudes recibidas, de los traspasos por recibir y de la
// existencia en red), un ejemplo inventado con la otra sucursal, el almacén y los productos de la siembra
// (`respuestasDelCentral`, `rutaDelCentral`). Nada se escribe en la base ni en el servidor: cualquier otra petición a esas tres
// rutas se corta y la corrida falla; antes de cada captura se comprueba por la API que el servidor sigue sin ninguna.
//
// Pedir o enviar a otra sucursal exige otra sucursal activa de la empresa (`inv.traspaso.sucursal_no_valida`). Con el visto
// bueno del coordinador (Q-038), `preparar` da de alta una segunda sucursal inventada por la API (`POST /core/sucursales`, en la
// base desechable de la corrida) SOLO si `traspasos-red` es el único capítulo pedido; entonces este guion llena los dos paneles
// nuevos sin guardar y, después de fotografiar vacías las cuatro listas, siembra por la API dos traspasos a esa sucursal (uno
// autorizado y uno enviado) para el detalle, la hoja de envío (la vista de impresión en pantalla) y el seguimiento. Sin la
// segunda sucursal (corrida con otros capítulos) esas seis quedan pendientes (`PIDEN_SEGUNDA_SUCURSAL`) y solo se toman las
// cuatro listas vacías.
//
// Entra el almacenista (pide, envía y ve las cinco pestañas); el cierre del 12 lo abre el supervisor (cerrar un traspaso a
// sucursal pide `inv.traspaso.autorizar`). Se llega a cada pestaña con clics por el menú de Existencias (`page.goto` solo en
// `entrar`). Antes de cada captura se comprueba por la API, con una sesión propia del almacenista abierta desde este guion, el
// estado que se fotografía; si no, el paso falla y no se fotografía.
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
 * Capturas que esperan otra ficha (nombre → por qué). Desde el 31-dic ninguna: las tres que solo llegan por el central se
 * toman con un ejemplo inventado (`SIMULAN_EL_CENTRAL`).
 */
export const ESPERAN_FICHA = Object.freeze({});

/**
 * IT-1332 (paso 4) y visto bueno del coordinador (31-dic): las tres que solo llegan por el central (nombre → por qué esperan
 * sin la segunda sucursal). Con ella se toman con un ejemplo inventado que recibe solo el navegador; el servidor no tiene
 * ninguna (`inv_solicitud_red_recibida`, `inv_traspaso_entrante` e `inv_existencia_red` las escriben solo los aplicadores de
 * eventos del central).
 */
export const SIMULAN_EL_CENTRAL = Object.freeze({
  '03-solicitud-recibida': `el ejemplo de una solicitud recibida lleva la otra sucursal, que solo se da de alta cuando \`traspasos-red\` es el único capítulo de la corrida; sin central, el servidor no tiene ninguna (la escribe solo \`SolicitudRedAplicar\`)`,
  '09-recibir-traspaso': `el ejemplo de un traspaso por recibir lleva la otra sucursal, que solo se da de alta cuando \`traspasos-red\` es el único capítulo de la corrida; sin central, el servidor no tiene ninguno (lo escribe solo \`TraspasoEntranteAplicar\`)`,
  '13-existencia-otras-sucursales': `el ejemplo de la existencia en red lleva la otra sucursal, que solo se da de alta cuando \`traspasos-red\` es el único capítulo de la corrida; sin central, nadie la publica (la escribe solo \`ExistenciaRedAplicar\`)`,
});

const SOLO_ESTE_CAPITULO =
  'la segunda sucursal (Q-038) solo se da de alta cuando `traspasos-red` es el único capítulo pedido en la corrida (`--capitulo traspasos-red`), y en esta corrida hay otros capítulos';

/**
 * Las que piden otra sucursal activa de la empresa (nombre → por qué esperan sin ella). `preparar` la da de alta por la API
 * SOLO cuando `traspasos-red` es el único capítulo pedido (Q-038); si la corrida trae otros capítulos no la da de alta (la
 * sucursal saldría en sus capturas, p. ej. Administración) y estas seis quedan pendientes con este motivo, sin fallar.
 */
export const PIDEN_SEGUNDA_SUCURSAL = Object.freeze({
  '02-solicitud-nueva': `${SOLO_ESTE_CAPITULO}; ${SIN_OTRA}, y el panel muestra «No hay otras sucursales.» en lugar del selector de «Pedir a la sucursal»`,
  '05-traspaso-nuevo': `${SOLO_ESTE_CAPITULO}; ${SIN_OTRA}, y el panel muestra «No hay otras sucursales.» en lugar del selector de «Sucursal de destino»`,
  '06-traspaso-detalle': `${SOLO_ESTE_CAPITULO}; crear un traspaso a sucursal exige otra sucursal activa de la empresa (\`POST /inv/traspasos\` con \`sucursalDestinoId\`; si no, \`inv.traspaso.sucursal_no_valida\`)`,
  '07-hoja-de-envio': `${SOLO_ESTE_CAPITULO}; la hoja de envío es de un traspaso a sucursal ya enviado, y crearlo exige otra sucursal activa (\`inv.traspaso.sucursal_no_valida\`)`,
  '11-seguimiento-enviar': `${SOLO_ESTE_CAPITULO}; pide un traspaso a sucursal autorizado, y crearlo exige otra sucursal activa (\`inv.traspaso.sucursal_no_valida\`)`,
  '12-seguimiento-cerrar': `${SOLO_ESTE_CAPITULO}; pide un traspaso a sucursal enviado, y crearlo exige otra sucursal activa (\`inv.traspaso.sucursal_no_valida\`)`,
});

/** Todo lo que queda pendiente en una corrida (nombre → motivo): lo del central y, sin la segunda sucursal, lo que la pide. */
export function motivosDeEspera({ esperan = ESPERAN_FICHA, segundaSucursal = false } = {}) {
  return segundaSucursal
    ? { ...esperan }
    : { ...PIDEN_SEGUNDA_SUCURSAL, ...SIMULAN_EL_CENTRAL, ...esperan };
}

/** Las capturas que se toman en esta corrida, en el orden de la ficha. */
export function capturasHabilitadas({ esperan = ESPERAN_FICHA, segundaSucursal = false } = {}) {
  const motivos = motivosDeEspera({ esperan, segundaSucursal });
  return CAPTURAS.filter((x) => !Object.hasOwn(motivos, x.nombre));
}

/** Las que quedan pendientes, con su motivo. */
export function capturasPendientes({ esperan = ESPERAN_FICHA, segundaSucursal = false } = {}) {
  const motivos = motivosDeEspera({ esperan, segundaSucursal });
  return CAPTURAS.filter((x) => Object.hasOwn(motivos, x.nombre)).map((x) => ({
    carpeta: x.carpeta,
    nombre: x.nombre,
    motivo: motivos[x.nombre],
  }));
}

/**
 * Cada lista que se fotografía: la pestaña de Existencias, su componente, la lectura de la API que la llena (sin filtro:
 * ninguna fila en ningún estado) y su captura. Las cuatro se fotografían vacías, antes de sembrar los traspasos.
 * `deTraspasos`: la llenan los traspasos a sucursal que el guion siembra después (con la segunda sucursal).
 */
export const LISTAS = Object.freeze([
  Object.freeze({
    captura: '01-solicitudes-lista',
    que: 'solicitudes enviadas',
    pestana: 'Solicitudes a sucursales',
    componente: 'app-solicitudes-red',
    api: '/inv/solicitudes-red?direccion=enviadas&pagina=1&tamano=1',
    deTraspasos: false,
  }),
  Object.freeze({
    captura: '04-traspasos-lista',
    que: 'traspasos a sucursal',
    pestana: 'Traspasos a sucursal',
    componente: 'app-traspasos-red',
    api: '/inv/traspasos?destino=sucursal&pagina=1&tamano=1',
    deTraspasos: true,
  }),
  Object.freeze({
    captura: '08-por-recibir-lista',
    que: 'traspasos por recibir',
    pestana: 'Traspasos por recibir',
    componente: 'app-recepcion-red',
    api: '/inv/traspasos-entrantes?pagina=1&tamano=1',
    deTraspasos: false,
  }),
  Object.freeze({
    captura: '10-seguimiento-lista',
    que: 'seguimiento de traspasos a sucursal',
    pestana: 'Seguimiento de traspasos a sucursal',
    componente: 'app-cierre-red',
    api: '/inv/traspasos?destino=sucursal&pagina=1&tamano=1',
    deTraspasos: true,
  }),
]);

/** La lectura de los traspasos a sucursal que quedan al final (los dos sembrados caben en una página). */
export const TRASPASOS_A_SUCURSAL = '/inv/traspasos?destino=sucursal&pagina=1&tamano=20';

/** Lo que se comprueba por la API en el guion antes de cada lista (las claves de `datos.estados`). */
export const ESTADOS_DEL_GUION = Object.freeze(LISTAS.map((x) => `${x.que} sin filas`));

/** Con la segunda sucursal, lo que se comprueba por la API antes de cada captura que la pide (captura → clave de `datos.estados`). */
export const ESTADOS_CON_SEGUNDA_SUCURSAL = Object.freeze({
  '02-solicitud-nueva': 'la otra sucursal se puede elegir para pedir',
  '05-traspaso-nuevo': 'la otra sucursal se puede elegir como destino',
  '06-traspaso-detalle': 'traspaso a la otra sucursal autorizado',
  '07-hoja-de-envio': 'traspaso a la otra sucursal enviado',
  '11-seguimiento-enviar': 'traspaso autorizado en el seguimiento',
  '12-seguimiento-cerrar': 'traspaso enviado sin recibir, con diferencia',
});

/**
 * Con la segunda sucursal, lo que se comprueba por la API antes de cada captura con el ejemplo del central (captura → clave de
 * `datos.estados`): que el servidor siga sin ninguna, y que el navegador solo haya pedido lecturas.
 */
export const ESTADOS_DEL_CENTRAL = Object.freeze({
  '03-solicitud-recibida': 'solicitud recibida de ejemplo; el servidor no tiene ninguna',
  '09-recibir-traspaso': 'traspaso por recibir de ejemplo; el servidor no tiene ninguno',
  '13-existencia-otras-sucursales': 'existencia en red de ejemplo; nada escrito en el servidor',
});

/** Lo que el servidor tiene de verdad, por la API, antes de cada captura con el ejemplo del central. */
export const LECTURAS_DEL_CENTRAL = Object.freeze({
  '03-solicitud-recibida': '/inv/solicitudes-red?direccion=recibidas&pagina=1&tamano=1',
  '09-recibir-traspaso': '/inv/traspasos-entrantes?pagina=1&tamano=1',
});

/** Los ids del ejemplo del central (inventados, con forma de UUID v7). */
export const IDS_DEL_CENTRAL = Object.freeze({
  solicitud: '019b6a10-0000-7000-8000-000000000301',
  entrante: '019b6a10-0000-7000-8000-000000000901',
  lineas: Object.freeze([
    '019b6a10-0000-7000-8000-000000000911',
    '019b6a10-0000-7000-8000-000000000912',
  ]),
});

/** Los textos del ejemplo del central (inventados; la prueba los revisa con la regla 1). */
export const TEXTOS_DEL_CENTRAL = Object.freeze({
  folioSolicitud: 'S2S-000004',
  folioTraspaso: 'S2T-000007',
  motivoSolicitud: 'Reponer piezas para un pedido de flotilla',
  motivoTraspaso: 'Envío de la solicitud de esta semana',
  disponible: 6,
  antiguedadMin: 25,
});

const haceMinutos = (ahora, min) => new Date(ahora - min * 60_000).toISOString();

/**
 * Lo que el navegador recibe en lugar del central (con la segunda sucursal): una solicitud que la otra sucursal nos hizo
 * (sin almacén: el que manda el central es el de la otra sucursal y la pantalla mostraría su id; hallazgo de producto, ficha
 * después del demo), un traspaso que nos envió (por recibir, al almacén principal) y la existencia que publicó del primer
 * producto. Todo con la otra sucursal, el almacén y los productos de la siembra.
 */
export function respuestasDelCentral(s, ahora = Date.now()) {
  const otra = s.segundaSucursal;
  const red = s.red;
  if (!otra?.id || !red?.lineas || !red.almacen?.id || !s.sucursalId)
    throw new Error('Manual traspasos-red: el ejemplo del central pide la otra sucursal y la red');
  const T = TEXTOS_DEL_CENTRAL;
  const nombre = (l) => red.nombres?.[l.codigo] ?? l.codigo;
  const solicitud = {
    id: IDS_DEL_CENTRAL.solicitud,
    folio: T.folioSolicitud,
    direccion: 'recibidas',
    sucursalOrigenId: s.sucursalId,
    sucursalDestinoId: otra.id,
    almacenDestinoId: null,
    estado: 'solicitada',
    motivo: T.motivoSolicitud,
    rechazoMotivo: null,
    cancelacionMotivo: null,
    solicitadaEn: haceMinutos(ahora, 90),
    resueltaEn: null,
    lineas: red.lineas.solicitud.map((l) => ({
      conceptoId: l.conceptoId,
      codigo: l.codigo,
      nombre: nombre(l),
      cantidad: l.cantidad,
    })),
    version: 1,
  };
  const entrante = {
    id: IDS_DEL_CENTRAL.entrante,
    folio: T.folioTraspaso,
    sucursalOrigenId: otra.id,
    solicitudId: null,
    almacenDestinoId: red.almacen.id,
    estado: 'enviado',
    motivo: T.motivoTraspaso,
    enviadoEn: haceMinutos(ahora, 240),
    recibidoEn: haceMinutos(ahora, 230),
    lineas: red.lineas.autorizado.map((l, i) => ({
      id: IDS_DEL_CENTRAL.lineas[i],
      conceptoId: l.conceptoId,
      codigo: l.codigo,
      nombre: nombre(l),
      cantidadEnviada: l.cantidad,
      cantidadRecibida: 0,
      cantidadDanada: 0,
      enTransito: l.cantidad,
    })),
    version: 1,
  };
  const [primera] = red.lineas.autorizado;
  const existencia = {
    conceptoId: primera.conceptoId,
    codigo: primera.codigo,
    nombre: nombre(primera),
    disponibleEnRed: true,
    sucursales: [
      {
        sucursalId: otra.id,
        nombre: otra.nombre,
        hayExistencia: true,
        disponible: T.disponible,
        fechaCorte: haceMinutos(ahora, T.antiguedadMin),
        antiguedadMin: T.antiguedadMin,
        estadoDato: 'vigente',
      },
    ],
  };
  return { solicitud, entrante, existencia };
}

const pagina = (datos) => ({ datos, pagina: 1, tamano: 50, total: datos.length });

/**
 * El manejador de `page.route('**\/api/v1/inv/**')`: responde las tres lecturas del central con el ejemplo y deja pasar lo
 * demás. Cualquier otra petición a esas tres rutas (recibir, cancelar, rechazar) se corta y se anota en `registro.cortadas`.
 * `registro.servidas` cuenta lo que se respondió. Las solicitudes ENVIADAS siguen yendo al servidor.
 */
export function rutaDelCentral(respuestas, registro) {
  registro.servidas ??= [];
  registro.cortadas ??= [];
  const json = (r, cuerpo, que) => {
    registro.servidas.push(que);
    return r.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(cuerpo),
    });
  };
  return async (r) => {
    const req = r.request();
    const u = new URL(req.url());
    const ruta = u.pathname.replace(/^.*\/api\/v1/, '');
    const del = /^\/inv\/(solicitudes-red|traspasos-entrantes|existencia-red)(\/|$)/.exec(ruta);
    const recibidas =
      ruta === '/inv/solicitudes-red' && u.searchParams.get('direccion') === 'recibidas';
    if (!del || (del[1] === 'solicitudes-red' && !recibidas && req.method() === 'GET'))
      return r.continue();
    if (req.method() !== 'GET') {
      registro.cortadas.push(`${req.method()} ${ruta}`);
      return r.abort();
    }
    if (recibidas) return json(r, pagina([respuestas.solicitud]), 'solicitudes recibidas');
    if (ruta === '/inv/traspasos-entrantes')
      return json(r, pagina([respuestas.entrante]), 'traspasos por recibir');
    if (ruta === `/inv/traspasos-entrantes/${respuestas.entrante.id}`)
      return json(r, respuestas.entrante, 'traspaso por recibir');
    if (ruta === '/inv/existencia-red') return json(r, respuestas.existencia, 'existencia en red');
    registro.cortadas.push(`GET ${ruta}`);
    return r.abort();
  };
}

/** Los traspasos que el guion siembra por la API (con la segunda sucursal): uno autorizado y uno enviado. */
export const SIEMBRA_DE_TRASPASOS = 'traspasos sembrados por la API';
const PIDEN_TRASPASOS = Object.freeze([
  '06-traspaso-detalle',
  '07-hoja-de-envio',
  '11-seguimiento-enviar',
  '12-seguimiento-cerrar',
]);

/** Todas las claves de `datos.estados` que la corrida debe traer, en orden, según las capturas que se toman. */
export function estadosDelGuion({ capturas = capturasHabilitadas() } = {}) {
  const n = new Set(capturas.map((x) => x.nombre));
  return [
    ...ESTADOS_DEL_GUION,
    ...(PIDEN_TRASPASOS.some((x) => n.has(x)) ? [SIEMBRA_DE_TRASPASOS] : []),
    ...Object.entries(ESTADOS_DEL_CENTRAL)
      .filter(([c]) => n.has(c))
      .map(([, e]) => e),
    ...Object.entries(ESTADOS_CON_SEGUNDA_SUCURSAL)
      .filter(([c]) => n.has(c))
      .map(([, e]) => e),
  ];
}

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

/**
 * Las otras sucursales activas de la empresa son exactamente `esperadas` (por id y nombre): ninguna sin la segunda
 * sucursal, y solo ella con la segunda sucursal (Q-038).
 */
export function problemasDeSucursalesRed(sucursales, esperadas = []) {
  if (!Array.isArray(sucursales)) return ['otras sucursales: no se leyó la lista'];
  if (esperadas.length === 0)
    return sucursales.length === 0
      ? []
      : [
          `otras sucursales: ${sucursales.length} (se esperaba ninguna; revisar ESPERAN_FICHA con el coordinador)`,
        ];
  const clave = (x) => `${x?.id} ${x?.nombre}`;
  const hay = sucursales.map(clave).sort();
  const debe = esperadas.map(clave).sort();
  return JSON.stringify(hay) === JSON.stringify(debe)
    ? []
    : [
        `otras sucursales: ${sucursales.length} (${sucursales.map((x) => x?.nombre).join(', ') || 'ninguna'}); se esperaba solo ${esperadas.map((x) => `«${x.nombre}»`).join(', ')}`,
      ];
}

/** Lo que debe ser cada traspaso sembrado: estado, sucursal de destino y cantidades por línea (sin nada recibido). */
export function problemasDeTraspaso(que, t, { estado, sucursalDestinoId, lineas }) {
  if (!t || typeof t !== 'object') return [`${que}: no se leyó el traspaso`];
  const p = [];
  if (t.estado !== estado) p.push(`${que}: estado ${t.estado} (se esperaba ${estado})`);
  if (t.sucursalDestinoId !== sucursalDestinoId)
    p.push(`${que}: la sucursal de destino no es la otra sucursal`);
  const suyas = Array.isArray(t.lineas) ? t.lineas : [];
  if (suyas.length !== lineas.length)
    p.push(`${que}: ${suyas.length} producto(s) (se esperaban ${lineas.length})`);
  const enviado = estado === 'enviado';
  for (const l of lineas) {
    const x = suyas.find((y) => y.conceptoId === l.conceptoId);
    if (!x) {
      p.push(`${que}: falta ${l.codigo}`);
      continue;
    }
    if (Number(x.cantidadSolicitada) !== l.cantidad)
      p.push(`${que}: ${l.codigo} solicitado ${x.cantidadSolicitada} (se esperaba ${l.cantidad})`);
    if (Number(x.cantidadEnviada) !== (enviado ? l.cantidad : 0))
      p.push(`${que}: ${l.codigo} enviado ${x.cantidadEnviada}`);
    if (Number(x.cantidadRecibida) !== 0 || Number(x.cantidadDanada) !== 0)
      p.push(`${que}: ${l.codigo} ya trae algo recibido`);
  }
  return p;
}

/** Los traspasos a sucursal que quedan son exactamente los sembrados, cada uno en su estado (`esperados`: id → estado). */
export function problemasDeTraspasosFinales(pagina, esperados = {}) {
  const filas = Array.isArray(pagina?.datos) ? pagina.datos : null;
  if (!filas) return ['traspasos a sucursal: no se leyó la lista'];
  const hay = filas.map((t) => `${t.id} ${t.estado}`).sort();
  const debe = Object.entries(esperados)
    .map(([id, e]) => `${id} ${e}`)
    .sort();
  const total = totalDe(pagina);
  return JSON.stringify(hay) === JSON.stringify(debe) && total === debe.length
    ? []
    : [
        `traspasos a sucursal: ${total} (${hay.join(', ') || 'ninguno'}); se esperaban ${debe.join(', ') || 'ninguno'}`,
      ];
}

/** Lanza con los problemas (el paso falla y la captura no se toma). */
function exigirSinProblemas(que, problemas) {
  if (problemas.length) throw new Error(`Manual traspasos-red: ${que}: ${problemas.join(' | ')}`);
}

/** El token de una persona por la API; lo renueva cada 10 minutos (vive 15). */
function sesionDe(api, persona, ahora = Date.now) {
  let token = null;
  let desde = 0;
  return async () => {
    if (!token || ahora() - desde > 10 * 60_000) {
      token = await api.sesion(persona);
      desde = ahora();
    }
    return token;
  };
}

/** Lectura de la API con una persona; renueva su sesión cada 10 minutos (el token vive 15). */
export function lectorDe(api, persona, ahora = Date.now) {
  const token = sesionDe(api, persona, ahora);
  return async (ruta) => api.exigir([200], 'GET', ruta, { token: await token() });
}

/** Escritura de la API con una persona (la siembra de los traspasos; `clienteApi` pone la clave de idempotencia). */
export function escritorDe(api, persona, ahora = Date.now) {
  const token = sesionDe(api, persona, ahora);
  return async (esperados, ruta, cuerpo) =>
    api.exigir(esperados, 'POST', ruta, { token: await token(), cuerpo });
}

// ——— Ayudas de pantalla (las mismas formas que el guion de inventarios) ———

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p
    .getByRole('option', { name: opcion, exact: typeof opcion === 'string' })
    .first()
    .click();
}

/** Busca el producto por código en `app-selector-concepto` y lo elige. */
async function elegirProducto(zona, p, codigo) {
  const caja = zona.getByPlaceholder('Código, código de barras o nombre');
  await caja.fill(codigo);
  await Promise.all([
    p.waitForResponse((r) => r.url().includes('/cat/conceptos') && r.request().method() === 'GET'),
    caja.press('Enter'),
  ]);
  await elegirEn(zona, p, 'Producto', new RegExp(codigo));
}

/** Agrega cada línea (producto y cantidad) en un panel de solicitud o de traspaso, sin guardar. */
async function agregarLineas(zona, p, lineas) {
  for (const [i, l] of lineas.entries()) {
    await elegirProducto(zona, p, l.codigo);
    await zona.getByLabel('Cantidad', { exact: true }).fill(String(l.cantidad));
    await zona.locator('[data-agregar-linea]').click();
    await zona.locator('[data-linea]').nth(i).waitFor();
  }
}

/** Cierra un panel sin guardar; si pregunta por lo capturado, descarta. */
async function cancelar(p, zona, boton = 'Cancelar') {
  await zona.getByRole('button', { name: boton, exact: true }).last().click();
  const pregunta = p.locator('app-confirmacion');
  try {
    await pregunta.waitFor({ timeout: 1500 });
    await pregunta.getByRole('button').last().click();
    await pregunta.waitFor({ state: 'detached' });
  } catch {
    /* no preguntó: no había nada capturado */
  }
  await zona.waitFor({ state: 'detached' });
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada; cada lista se visita y se comprueba siempre.
 * Con la segunda sucursal (`siembra.segundaSucursal`, que deja `preparar` solo si este es el único capítulo de la corrida):
 * los dos paneles nuevos se llenan sin guardar y, después de fotografiar las cuatro listas vacías, se siembran por la API dos
 * traspasos a esa sucursal (uno autorizado y uno enviado) para el detalle, la hoja de envío y el seguimiento. Nada más se
 * guarda: lo que se abre para fotografiar se cierra sin guardar. `lib` y `api` se pasan desde fuera (en las pruebas, de mentira).
 */
export async function recorrerTraspasosRed({
  navegador,
  siembra: s,
  datos,
  lib,
  api = clienteApi({ api: s.api, tokenTerminal: s.tokenTerminal }),
  capturas = capturasHabilitadas({ segundaSucursal: Boolean(s.segundaSucursal) }),
}) {
  const { entrar, irA, paso } = lib;
  const segunda = s.segundaSucursal ?? null;
  const habilitadas = new Map(capturas.map((x) => [x.nombre, x]));
  const hay = (...n) => n.some((x) => habilitadas.has(x));
  if (!segunda && hay(...Object.keys(PIDEN_SEGUNDA_SUCURSAL)))
    throw new Error(
      'Manual traspasos-red: hay capturas que piden la segunda sucursal y la corrida no la tiene',
    );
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
  const leer = lectorDe(api, s.almacenista);
  const esperadas = segunda ? [segunda] : [];
  const red = async () => problemasDeSucursalesRed(await leer('/inv/sucursales-red'), esperadas);
  const a = (await entrar(navegador, 'almacenista', s.almacenista)).p;
  const lineas = s.red?.lineas ?? {};

  /** Los paneles nuevos (con la segunda sucursal): se llenan, se fotografían y se cierran sin guardar. */
  const paneles = {
    '01-solicitudes-lista': async (lista) => {
      if (!hay('02-solicitud-nueva')) return;
      await lista.locator('[data-nuevo]').click();
      const f = a.locator('app-solicitud-red-formulario');
      await f.waitFor();
      await elegirEn(f, a, 'Pedir a la sucursal', segunda.nombre);
      await elegirEn(f, a, 'Almacén que recibirá', s.red.almacen.etiqueta);
      await f.getByLabel('Motivo (opcional)', { exact: true }).fill(s.red.motivos.solicitud);
      await agregarLineas(f, a, lineas.solicitud);
      anotar(ESTADOS_CON_SEGUNDA_SUCURSAL['02-solicitud-nueva'], await red());
      await tomar(a, '02-solicitud-nueva');
      await cancelar(a, f);
    },
    '04-traspasos-lista': async (lista) => {
      if (!hay('05-traspaso-nuevo')) return;
      await lista.locator('[data-nuevo]').click();
      const f = a.locator('app-traspaso-red-formulario');
      await f.waitFor();
      await elegirEn(f, a, 'Almacén de origen', s.red.almacen.etiqueta);
      await elegirEn(f, a, 'Sucursal de destino', segunda.nombre);
      await f.getByLabel('Motivo (opcional)', { exact: true }).fill(s.red.motivos.traspaso);
      await agregarLineas(f, a, lineas.nuevo);
      anotar(ESTADOS_CON_SEGUNDA_SUCURSAL['05-traspaso-nuevo'], await red());
      await tomar(a, '05-traspaso-nuevo');
      await cancelar(a, f);
    },
  };

  for (const x of LISTAS) {
    const ruta = CAPTURAS.find((y) => y.nombre === x.captura).ruta;
    await paso(`manual traspasos-red: ${x.que}`, async () => {
      await irA(a, 'Existencias', x.pestana);
      await a.waitForURL((u) => rutaCoincide(ruta, u.href));
      const lista = a.locator(x.componente);
      // La tabla vacía (no el aviso de «sin permiso», que también es un `ui-estado-vacio`, fuera de la tabla).
      await lista.locator('ui-tabla ui-estado-vacio').first().waitFor();
      anotar(`${x.que} sin filas`, [
        ...(await red()),
        ...problemasDeListaVacia(x.que, await leer(x.api)),
      ]);
      await tomar(a, x.captura);
      await paneles[x.captura]?.(lista);
    });
  }

  // ——— Con la segunda sucursal: lo que solo llega por el central, con el ejemplo inventado (solo en el navegador) ———
  if (hay(...Object.keys(SIMULAN_EL_CENTRAL))) {
    const respuestas = respuestasDelCentral(s);
    const registro = {};
    const manejador = rutaDelCentral(respuestas, registro);
    datos.delCentral = registro;
    await a.route('**/api/v1/inv/**', manejador);
    /** Antes de fotografiar: el servidor sigue sin ninguna y el navegador no intentó escribir. */
    const sinEscribir = () =>
      registro.cortadas.length
        ? [
            `el navegador intentó escribir en el central de ejemplo: ${registro.cortadas.join(', ')}`,
          ]
        : [];
    const delCentral = async (captura) =>
      anotar(ESTADOS_DEL_CENTRAL[captura], [
        ...(await red()),
        ...sinEscribir(),
        ...(LECTURAS_DEL_CENTRAL[captura]
          ? problemasDeListaVacia(captura, await leer(LECTURAS_DEL_CENTRAL[captura]))
          : []),
      ]);
    try {
      await paso('manual traspasos-red: solicitud recibida (ejemplo del central)', async () => {
        if (!hay('03-solicitud-recibida')) return;
        await irA(a, 'Existencias', 'Solicitudes a sucursales');
        await a.waitForURL((u) => rutaCoincide(SOLICITUDES, u.href));
        const lista = a.locator('app-solicitudes-red');
        await elegirEn(lista, a, 'Tipo', 'Recibidas (nos las pidieron)');
        await a
          .getByRole('button', { name: `Ver solicitud ${respuestas.solicitud.folio}` })
          .click();
        const d = a.locator('app-solicitud-red-detalle');
        await d.locator('[data-crear-traspaso]').waitFor();
        await delCentral('03-solicitud-recibida');
        await tomar(a, '03-solicitud-recibida');
        await cancelar(a, d, 'Cerrar');
      });

      await paso('manual traspasos-red: recibir un traspaso (ejemplo del central)', async () => {
        if (!hay('09-recibir-traspaso')) return;
        await irA(a, 'Existencias', 'Traspasos por recibir');
        await a.waitForURL((u) => rutaCoincide(RECEPCION, u.href));
        await a
          .getByRole('button', { name: `Recibir traspaso ${respuestas.entrante.folio}` })
          .click();
        const d = a.locator('app-recepcion-red-detalle');
        await d.locator('[data-datos]').waitFor();
        // Llegó todo menos una pieza del primero, que llegó dañada. No se registra.
        for (const [i, l] of respuestas.entrante.lineas.entries()) {
          const danada = i === 0 ? 1 : 0;
          await d
            .getByLabel(`En buen estado de ${l.codigo}`, { exact: true })
            .fill(String(l.cantidadEnviada - danada));
          if (danada)
            await d.getByLabel(`Dañado de ${l.codigo}`, { exact: true }).fill(String(danada));
        }
        await delCentral('09-recibir-traspaso');
        await tomar(a, '09-recibir-traspaso');
        await cancelar(a, d, 'Cerrar');
      });

      await paso(
        'manual traspasos-red: existencia en otras sucursales (ejemplo del central)',
        async () => {
          if (!hay('13-existencia-otras-sucursales')) return;
          await irA(a, 'Existencias', 'Existencia en otras sucursales');
          await a.waitForURL((u) => rutaCoincide(EXISTENCIA, u.href));
          const pagina = a.locator('app-existencia-red');
          await elegirProducto(pagina, a, respuestas.existencia.codigo);
          await pagina.locator('[data-consultar]').click();
          await pagina.locator('[data-sucursal]').first().waitFor();
          await delCentral('13-existencia-otras-sucursales');
          await tomar(a, '13-existencia-otras-sucursales');
        },
      );
    } finally {
      await a.unroute('**/api/v1/inv/**', manejador);
    }
  }

  if (!hay(...PIDEN_TRASPASOS)) return;

  // ——— Con la segunda sucursal: dos traspasos a ella por la API (el almacenista solicita y envía; el supervisor autoriza) ———
  const traspasos = {};
  await paso('manual traspasos-red: siembra de los traspasos a la otra sucursal', async () => {
    const almacenista = escritorDe(api, s.almacenista);
    const supervisor = escritorDe(api, s.supervisor);
    const crear = async (cual) => {
      const t = await almacenista([201], '/inv/traspasos', {
        almacenOrigenId: s.red.almacen.id,
        sucursalDestinoId: segunda.id,
        motivo: s.red.motivos.traspaso,
        lineas: lineas[cual].map((l) => ({ conceptoId: l.conceptoId, cantidad: l.cantidad })),
      });
      return supervisor([200], `/inv/traspasos/${t.id}/autorizar`, { version: t.version });
    };
    traspasos.autorizado = await crear('autorizado');
    const porEnviar = await crear('enviado');
    traspasos.enviado = await almacenista([200], `/inv/traspasos/${porEnviar.id}/enviar`, {
      version: porEnviar.version,
    });
    datos.sembrados = Object.fromEntries(
      Object.entries(traspasos).map(([e, t]) => [e, { id: t.id, folio: t.folio }]),
    );
    anotar(SIEMBRA_DE_TRASPASOS, [
      ...problemasDeTraspaso('traspaso autorizado', traspasos.autorizado, {
        estado: 'autorizado',
        sucursalDestinoId: segunda.id,
        lineas: lineas.autorizado,
      }),
      ...problemasDeTraspaso('traspaso enviado', traspasos.enviado, {
        estado: 'enviado',
        sucursalDestinoId: segunda.id,
        lineas: lineas.enviado,
      }),
    ]);
  });
  /** El traspaso sembrado, leído por la API justo antes de fotografiarlo. */
  const comprobarTraspaso = async (captura, cual) =>
    anotar(ESTADOS_CON_SEGUNDA_SUCURSAL[captura], [
      ...(await red()),
      ...problemasDeTraspaso(cual, await leer(`/inv/traspasos/${traspasos[cual].id}`), {
        estado: cual,
        sucursalDestinoId: segunda.id,
        lineas: lineas[cual],
      }),
    ]);

  await paso('manual traspasos-red: detalle y hoja de envío', async () => {
    if (!hay('06-traspaso-detalle', '07-hoja-de-envio')) return;
    await irA(a, 'Existencias', 'Traspasos a sucursal');
    await a.waitForURL((u) => rutaCoincide(TRASPASOS, u.href));
    const abrir = async (cual) => {
      await a.getByRole('button', { name: `Ver traspaso ${traspasos[cual].folio}` }).click();
      const d = a.locator('app-traspaso-red-detalle');
      await d.locator('[data-datos]').waitFor();
      return d;
    };
    if (hay('06-traspaso-detalle')) {
      const d = await abrir('autorizado');
      await d.locator('[data-enviar]').waitFor();
      await comprobarTraspaso('06-traspaso-detalle', 'autorizado');
      await tomar(a, '06-traspaso-detalle');
      await cancelar(a, d, 'Cerrar');
    }
    if (hay('07-hoja-de-envio')) {
      // La vista de impresión es la pantalla (no el documento que arma «Imprimir»): no lleva marca provisional.
      const d = await abrir('enviado');
      await d.locator('[data-vista]').click();
      await d.locator('[data-vista-impresion]').waitFor();
      await comprobarTraspaso('07-hoja-de-envio', 'enviado');
      await tomar(a, '07-hoja-de-envio');
      await cancelar(a, d, 'Cerrar');
    }
  });

  const seguimiento = async (p, cual) => {
    await irA(p, 'Existencias', 'Seguimiento de traspasos a sucursal');
    await p.waitForURL((u) => rutaCoincide(SEGUIMIENTO, u.href));
    const lista = p.locator('app-cierre-red');
    // La lista abre con «Estado» en «Enviado».
    if (cual === 'autorizado') await elegirEn(lista, p, 'Estado', 'Autorizado');
    await p
      .getByRole('button', { name: `Dar seguimiento al traspaso ${traspasos[cual].folio}` })
      .click();
    const d = p.locator('app-cierre-red-detalle');
    await d.locator('[data-datos]').waitFor();
    return d;
  };

  await paso('manual traspasos-red: seguimiento, enviar', async () => {
    if (!hay('11-seguimiento-enviar')) return;
    const d = await seguimiento(a, 'autorizado');
    await d.locator('[data-enviar-parcial]').waitFor();
    await comprobarTraspaso('11-seguimiento-enviar', 'autorizado');
    await tomar(a, '11-seguimiento-enviar');
    await cancelar(a, d, 'Cerrar ventana');
  });

  await paso('manual traspasos-red: seguimiento, cerrar con diferencia', async () => {
    if (!hay('12-seguimiento-cerrar')) return;
    // Cerrar un traspaso a otra sucursal pide `inv.traspaso.autorizar`: lo hace el supervisor. Se escribe el motivo y no se cierra.
    const sup = (await entrar(navegador, 'supervisor', s.supervisor)).p;
    const d = await seguimiento(sup, 'enviado');
    await d.locator('[data-con-diferencia]').waitFor();
    await d.getByLabel('Motivo del cierre', { exact: true }).fill(s.red.motivos.cierre);
    await comprobarTraspaso('12-seguimiento-cerrar', 'enviado');
    await tomar(sup, '12-seguimiento-cerrar');
    await cancelar(sup, d, 'Cerrar ventana');
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerTraspasosRed({ navegador, siembra, datos, lib });
}
