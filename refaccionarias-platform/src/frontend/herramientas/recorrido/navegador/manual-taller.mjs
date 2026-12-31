// Guion del capítulo de TALLER del recorrido «manual» (IT-1328; DEC-345): las 21 capturas de `docs/manual-usuario/taller/`.
// Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que necesita (personas, cliente, unidades, piezas,
// técnicos, bahías, listas y las dos órdenes sembradas) lo deja `manual-taller.mjs` (`preparar`).
//
// Entran cuatro personas: el asesor de servicio (recibe la unidad, presupuesta, registra la autorización y entrega), el jefe de
// taller (asigna, revisa la calidad, cierra, abre el reingreso y la cancelación, y ve tablero, órdenes, técnicos, bahías y
// configuración), el mecánico (diagnostica y trabaja en «Mis trabajos») y el almacenista de la siembra común (surte). La orden
// del capítulo (la «A») se recorre de punta a punta por la pantalla; la «B» (recibida) y la «C» (presupuestada) vienen de la
// API para el tablero, la lista y la cancelación. Se llega a cada pantalla con clics (`page.goto` solo en `entrar`).
//
// Antes de cada captura se comprueba por la API (AC-1328-3), con una sesión propia del jefe de taller abierta desde este guion
// (como `manual-caja.mjs`), el estado que la captura enseña: si no se alcanzó, el paso falla y no se fotografía. Ninguna captura
// muestra un comprobante impreso ni su vista previa (D-T5, DEC-235): el de recepción aparece en el asistente después de la
// captura 03 y no se fotografía; el de entrega solo se descarga. La cancelación y el reingreso se fotografían con su
// formulario lleno y se cierran sin registrar. La firma es un trazo inventado del propio guion; la fotografía de ingreso, un
// PNG de un punto, sin rostros ni placas.
//
// No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node (`manual-taller.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';
import { clienteApi } from './manual-caja.mjs';

const TALLER = 'taller';
const ORDEN = '/taller/ordenes/:id';
const RECEPCION = '/taller/recepcion';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1328 (nombre, ruta y el texto alternativo con que la cita su capítulo
 * numerado; la 21 solo la cita `referencia.md`). La ruta es la de la página que queda a la vista: un panel no la cambia.
 */
export const CAPTURAS = Object.freeze(
  [
    [
      '01-recibir-unidad-cliente',
      RECEPCION,
      'Asistente para recibir una unidad, en el paso Cliente y unidad',
    ],
    ['02-recibir-unidad-lista', RECEPCION, 'Paso Lista de verificación con puntos obligatorios'],
    ['03-recibir-unidad-firma', RECEPCION, 'Aceptación del cliente con la firma en pantalla'],
    ['04-orden-diagnostico', ORDEN, 'Pestaña Diagnóstico con un hallazgo nuevo'],
    ['05-orden-presupuesto', ORDEN, 'Presupuesto en borrador con sus líneas y totales'],
    [
      '06-autorizacion-del-cliente',
      ORDEN,
      'Autorización del cliente con las líneas y el total autorizado',
    ],
    ['07-asignacion', ORDEN, 'Asignación de la orden con técnico, bahía y actividades'],
    [
      '08-mis-trabajos',
      '/taller/mis-trabajos',
      'Mis trabajos con un trabajo en curso y su tiempo trabajado',
    ],
    ['09-orden-trabajo-refacciones', ORDEN, 'Pestaña Trabajo con las refacciones de la orden'],
    ['10-surtido', '/taller/surtido', 'Surtido del taller con refacciones pendientes'],
    ['11-control-de-calidad', ORDEN, 'Control de calidad con la lista, las pruebas y el resultado'],
    ['12-cierre', ORDEN, 'Pestaña Entrega con las condiciones de cierre y lo que se cobra'],
    ['13-entrega', ORDEN, 'Entrega de la unidad con el estado del pago, la lectura y la firma'],
    ['14-cancelar-orden', ORDEN, 'Cancelación de la orden con el motivo'],
    ['15-reingreso', ORDEN, 'Reingreso de una pieza con su entrega, cantidad y condición'],
    ['16-tablero', '/taller/tablero', 'Tablero del taller con sus columnas por estado'],
    [
      '17-ordenes',
      '/taller/ordenes',
      'Lista de órdenes de servicio con la búsqueda y el filtro de estado',
    ],
    [
      '18-expediente',
      '/taller/unidades/:id',
      'Expediente de la unidad con garantías, recomendaciones e historial',
    ],
    ['19-tecnicos-bahias', '/taller/tecnicos-bahias', 'Técnicos y bahías con sus listas'],
    [
      '20-configuracion',
      '/taller/configuracion',
      'Configuración del taller con listas y campos obligatorios',
    ],
    ['21-orden-recepcion', ORDEN, 'Orden de servicio en la pestaña Recepción'],
  ].map(([nombre, ruta, alt]) => Object.freeze({ carpeta: TALLER, nombre, ruta, alt })),
);

/**
 * En qué orden las toma el guion: cada paso deja el estado del siguiente (la orden A se recorre una sola vez), así que la 21
 * va justo después de la aceptación, el surtido antes de «Mis trabajos» y la entrega y el expediente al final.
 */
export const ORDEN_DEL_GUION = Object.freeze([
  '01-recibir-unidad-cliente',
  '02-recibir-unidad-lista',
  '03-recibir-unidad-firma',
  '21-orden-recepcion',
  '04-orden-diagnostico',
  '05-orden-presupuesto',
  '06-autorizacion-del-cliente',
  '07-asignacion',
  '09-orden-trabajo-refacciones',
  '10-surtido',
  '08-mis-trabajos',
  '11-control-de-calidad',
  '12-cierre',
  '15-reingreso',
  '16-tablero',
  '17-ordenes',
  '14-cancelar-orden',
  '19-tecnicos-bahias',
  '20-configuracion',
  '13-entrega',
  '18-expediente',
]);

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué). Hoy ninguna: ninguna de las 21 necesita el comprobante
 * impreso (con su marca provisional, D-T5) ni su vista previa. Si una llegara a necesitarlo, o un defecto de producto impidiera
 * una, se apaga aquí con su motivo en lugar de rodearlo.
 */
export const ESPERAN_FICHA = Object.freeze({});

/** La marca provisional del comprobante (D-T5, DEC-235): ninguna captura ni su `.txt` la trae (AC-1328-4). */
export const MARCA_PROVISIONAL = 'DOCUMENTO DE PRUEBA';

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

/** Importe en centavos enteros (número o texto con «$» y comas); `null` si no se lee. */
export function centavosDe(x) {
  if (typeof x === 'number') return Number.isFinite(x) ? Math.round(x * 100) : null;
  const t = String(x ?? '').replace(/[$,\s]/g, '');
  if (!/^-?\d+(\.\d{1,2})?$/.test(t)) return null;
  return Math.round(Number(t) * 100);
}

/** Los renglones de una respuesta de la API: `datos` (páginas) o `elementos` (listas de una orden). */
export const renglones = (r) =>
  Array.isArray(r) ? r : Array.isArray(r?.datos) ? r.datos : (r?.elementos ?? []);

// ——— Comprobaciones por la API (AC-1328-3): funciones puras sobre lo leído; devuelven la lista de problemas ———

/** La unidad de la orden del capítulo no tiene ninguna orden (la recepción abre la primera). */
export function problemasDeUnidadLibre(expediente, identificador) {
  if (!expediente) return [`unidad ${identificador}: no se leyó su expediente`];
  const total = Number(expediente.ordenes?.total ?? renglones(expediente.ordenes).length);
  return total === 0 ? [] : [`unidad ${identificador}: ya tiene ${total} orden(es)`];
}

/** La lista de verificación vigente del capítulo, con sus puntos (la del ingreso o la de calidad). */
export function problemasDeLaLista(listas, { nombre, momento, puntos }) {
  const suyas = renglones(listas).filter((l) => l.nombre === nombre && l.momento === momento);
  if (suyas.length !== 1) return [`lista «${nombre}»: ${suyas.length} (se esperaba 1)`];
  const l = suyas[0];
  const p = [];
  if (l.activa === false) p.push(`lista «${nombre}»: no está activa`);
  const activos = (l.puntos ?? []).filter((x) => x.activo !== false).map((x) => x.texto);
  const faltan = (puntos ?? []).map((x) => x.texto).filter((t) => !activos.includes(t));
  if (faltan.length) p.push(`lista «${nombre}»: le faltan ${faltan.join(', ')}`);
  return p;
}

/** La orden recién abierta, todavía sin la aceptación del cliente (la firma se está capturando). */
export function problemasSinAceptar(orden, { identificador }) {
  const p = [];
  if (!orden) return ['orden recién abierta: no está'];
  if (orden.estado !== 'recibida') p.push(`orden recién abierta: estado ${orden.estado}`);
  if (orden.sinAceptacion !== true) p.push('orden recién abierta: ya tiene aceptación');
  if (orden.unidad?.identificador !== identificador)
    p.push(`orden recién abierta: unidad ${orden.unidad?.identificador}`);
  return p;
}

/** La recepción guardada: aceptada por quien firmó, con el motivo de ingreso. */
export function problemasDeLaRecepcion(orden, recepcion, { firmante, motivo }) {
  const p = [];
  if (orden?.estado !== 'recibida') p.push(`recepción: estado ${orden?.estado}`);
  if (orden?.sinAceptacion !== false) p.push('recepción: sin aceptación');
  if (orden?.motivoIngreso !== motivo) p.push(`recepción: motivo ${orden?.motivoIngreso}`);
  if (recepcion?.aceptacionNombre !== firmante)
    p.push(`recepción: aceptó ${recepcion?.aceptacionNombre ?? 'nadie'}`);
  return p;
}

/** El diagnóstico: la recomendación ya guardada (la captura enseña el hallazgo nuevo que se está escribiendo). */
export function problemasDelDiagnostico(orden, hallazgos, { recomendacion }) {
  const p = [];
  if (orden?.estado !== 'enDiagnostico') p.push(`diagnóstico: estado ${orden?.estado}`);
  const r = renglones(hallazgos).filter((h) => h.descripcion === recomendacion);
  if (r.length !== 1) p.push(`diagnóstico: recomendación guardada ${r.length} (se esperaba 1)`);
  else if (r[0].clase !== 'recomendacion' || r[0].estado !== 'abierto')
    p.push(`diagnóstico: la recomendación es ${r[0].clase} y está ${r[0].estado}`);
  return p;
}

/** El presupuesto en borrador: dos líneas y el total al centavo (precios de lista con impuesto incluido). */
export function problemasDelBorrador(presupuesto, { lineas, total }) {
  if (!presupuesto) return ['presupuesto: no se leyó'];
  const p = [];
  const n = (presupuesto.lineas ?? []).length;
  if (n !== lineas) p.push(`presupuesto: ${n} líneas (se esperaban ${lineas})`);
  if (centavosDe(presupuesto.total) !== centavosDe(total))
    p.push(`presupuesto: total ${presupuesto.total} (se esperaba ${total})`);
  return p;
}

/** La orden con el presupuesto presentado, esperando la decisión del cliente. */
export const problemasDelPresentado = (orden) =>
  orden?.estado === 'presupuestada' ? [] : [`presupuesto presentado: estado ${orden?.estado}`];

/** Tras la autorización y la asignación: una actividad de la mano de obra, del técnico que se eligió. */
export function problemasDeLaAsignacion(orden, actividades, { tecnico }) {
  const p = [];
  if (!['autorizada', 'enProceso'].includes(orden?.estado))
    p.push(`asignación: estado ${orden?.estado}`);
  const a = renglones(actividades);
  if (a.length !== 1) p.push(`asignación: ${a.length} actividades (se esperaba 1)`);
  else if (a[0].tecnico?.nombre !== tecnico)
    p.push(`asignación: la actividad es de ${a[0].tecnico?.nombre}`);
  return p;
}

/** La refacción del presupuesto: autorizada y todavía sin entregar al técnico. */
export function problemasDeLaRefaccion(lineas, { codigo, cantidad, consumida }) {
  const l = renglones(lineas).find((x) => x.codigo === codigo);
  if (!l) return [`refacción ${codigo}: no está en la orden`];
  const p = [];
  if (Number(l.autorizada) !== cantidad)
    p.push(`refacción ${codigo}: autorizada ${l.autorizada} (se esperaba ${cantidad})`);
  if (Number(l.consumida) !== consumida)
    p.push(`refacción ${codigo}: entregada ${l.consumida} (se esperaba ${consumida})`);
  return p;
}

/** El trabajo del técnico, en curso. */
export function problemasDelTrabajoEnCurso(actividades) {
  const a = renglones(actividades);
  const enCurso = a.filter((x) => x.estado === 'enCurso');
  return enCurso.length === 1
    ? []
    : [`mis trabajos: ${enCurso.length} actividades en curso (se esperaba 1)`];
}

/** Lista para la revisión: el trabajo terminado y ninguna ronda registrada. */
export function problemasDeLaCalidad(orden, rondas) {
  const p = [];
  if (orden?.estado !== 'enControlCalidad') p.push(`calidad: estado ${orden?.estado}`);
  const n = renglones(rondas).length;
  if (n !== 0) p.push(`calidad: ${n} rondas ya registradas`);
  return p;
}

/** Lista para cerrar: la última ronda pasó y la orden admite el cierre. */
export function problemasDelCierre(orden, rondas) {
  const p = [];
  if (orden?.estado !== 'enControlCalidad') p.push(`cierre: estado ${orden?.estado}`);
  if (!(orden?.acciones ?? []).includes('cerrar')) p.push('cierre: la orden no admite cerrar');
  const ultima = [...renglones(rondas)].sort((a, b) => a.ronda - b.ronda).pop();
  if (ultima?.resultado !== 'pasa') p.push(`cierre: la última ronda es ${ultima?.resultado}`);
  return p;
}

/** Cerrada y lista para entrega, con la pieza consumida (lo que el reingreso deja regresar). */
export function problemasDelReingreso(orden, lineas, { codigo, cantidad }) {
  const p = [];
  if (orden?.estado !== 'listaEntrega') p.push(`reingreso: estado ${orden?.estado}`);
  p.push(
    ...problemasDeLaRefaccion(lineas, { codigo, cantidad, consumida: cantidad }).map(
      (x) => `reingreso: ${x}`,
    ),
  );
  return p;
}

/** El tablero: cada orden del capítulo en la columna de su estado. `esperado`: `{ folio: estado }`. */
export function problemasDelTablero(tablero, esperado) {
  const donde = new Map();
  for (const c of tablero?.columnas ?? [])
    for (const t of c.tarjetas ?? []) donde.set(t.folio, c.estado);
  return Object.entries(esperado ?? {})
    .filter(([folio, estado]) => donde.get(folio) !== estado)
    .map(
      ([folio, estado]) => `tablero: ${folio} en ${donde.get(folio) ?? 'ninguna'} (no ${estado})`,
    );
}

/** La lista de órdenes abiertas: trae las tres del capítulo. */
export function problemasDeLasOrdenes(ordenes, folios) {
  const hay = new Set(renglones(ordenes).map((o) => o.folio));
  return (folios ?? []).filter((f) => !hay.has(f)).map((f) => `órdenes: falta ${f}`);
}

/** La orden que se cancela en la captura: recibida y con la acción de cancelar (no se registra la cancelación). */
export function problemasDeLaCancelacion(orden) {
  const p = [];
  if (orden?.estado !== 'recibida') p.push(`cancelación: estado ${orden?.estado}`);
  if (!(orden?.acciones ?? []).includes('cancelar'))
    p.push('cancelación: la orden no admite cancelar');
  return p;
}

/** Técnicos y bahías del capítulo, con su estado. `esperado`: `{ tecnicos: { nombre: activo }, bahias: { codigo: activa } }`. */
export function problemasDeTecnicosYBahias(tecnicos, bahias, esperado) {
  const p = [];
  const t = new Map(renglones(tecnicos).map((x) => [x.usuario?.nombre, x.activo]));
  for (const [nombre, activo] of Object.entries(esperado?.tecnicos ?? {}))
    if (t.get(nombre) !== activo) p.push(`técnico ${nombre}: activo ${t.get(nombre)}`);
  const b = new Map(renglones(bahias).map((x) => [x.codigo, x.activa]));
  for (const [codigo, activa] of Object.entries(esperado?.bahias ?? {}))
    if (b.get(codigo) !== activa) p.push(`bahía ${codigo}: activa ${b.get(codigo)}`);
  return p;
}

/** Lista para entrega, pasada a crédito y con garantías por línea. */
export function problemasDeLaEntrega(orden, previa) {
  const p = [];
  if (orden?.estado !== 'listaEntrega') p.push(`entrega: estado ${orden?.estado}`);
  if (previa?.condicionPago !== 'credito') p.push(`entrega: pago ${previa?.condicionPago}`);
  if (!((previa?.lineasConGarantia ?? []).length > 0))
    p.push('entrega: ninguna línea con garantía');
  return p;
}

/** El expediente de la unidad entregada: garantías vigentes, la recomendación pendiente y la orden en su historial. */
export function problemasDelExpediente(expediente, { folio, recomendacion }) {
  if (!expediente) return ['expediente: no se leyó'];
  const p = [];
  if (!(expediente.garantias ?? []).some((g) => g.activa !== false))
    p.push('expediente: sin garantías activas');
  if (!(expediente.recomendaciones ?? []).some((r) => r.descripcion === recomendacion))
    p.push('expediente: sin la recomendación pendiente');
  const o = renglones(expediente.ordenes).find((x) => x.folio === folio);
  if (o?.estado !== 'entregada') p.push(`expediente: la orden ${folio} está ${o?.estado}`);
  return p;
}

// ——— Ayudas de pantalla ———

/** Un PNG válido de 1 × 1 (inventado, sin rostros ni placas): la fotografía de ingreso. */
const PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==',
  'base64',
);

/** El trazo inventado de la firma: puntos en fracciones del lienzo (una línea ondulada, sin letras de nadie). */
export const TRAZO = Object.freeze([
  [0.12, 0.62],
  [0.22, 0.38],
  [0.34, 0.66],
  [0.46, 0.4],
  [0.58, 0.64],
  [0.7, 0.42],
  [0.84, 0.56],
]);

/** Pixeles con tinta en el lienzo de la firma (más de cero: el trazo quedó). */
const tinta = (lienzo) =>
  lienzo.evaluate((c) => {
    const d = c.getContext('2d')?.getImageData(0, 0, c.width, c.height).data ?? [];
    let n = 0;
    for (let i = 3; i < d.length; i += 4) if (d[i]) n++;
    return n;
  });

/** Firma con el ratón en el lienzo abierto: el trazo de `TRAZO`. Lanza si no quedó tinta. */
async function firmar(p) {
  const lienzo = p.locator('app-taller-firma [data-lienzo]');
  await lienzo.waitFor();
  await p.waitForTimeout(400); // el lienzo toma su tamaño después de dibujarse (y al tomarlo se borra)
  const c = await lienzo.boundingBox();
  const punto = ([fx, fy]) => [c.x + c.width * fx, c.y + c.height * fy];
  const [x0, y0] = punto(TRAZO[0]);
  await p.mouse.move(x0, y0);
  await p.mouse.down();
  for (const q of TRAZO.slice(1)) {
    const [x, y] = punto(q);
    await p.mouse.move(x, y, { steps: 4 });
  }
  await p.mouse.up();
  if (!((await tinta(lienzo)) > 0)) throw new Error('Manual taller: la firma no dejó trazo');
}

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

/** Un selector con búsqueda de la biblioteca (combobox con su etiqueta). */
async function elegirEnSelector(p, etiqueta, opcion) {
  await p.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion }).first().click();
}

/** Una opción de un selector segmentado (`ui-segmentado`: un `radiogroup` con su etiqueta). */
const segmento = (zona, grupo, opcion) =>
  zona
    .getByRole('radiogroup', { name: grupo, exact: true })
    .getByRole('radio', { name: opcion, exact: true });

const pestana = (p, nombre) => p.getByRole('tab', { name: nombre, exact: true }).click();

/** Lanza con los problemas (el paso falla y la captura no se toma). */
function exigirSinProblemas(que, problemas) {
  if (problemas.length) throw new Error(`Manual taller: ${que}: ${problemas.join(' | ')}`);
}

/** El identificador de la orden en la dirección de su ficha (`/taller/ordenes/<id>`). */
export const ordenDeLaDireccion = (url) =>
  new URL(url, 'http://x').pathname.split('/').filter(Boolean).pop();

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
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada; los pasos se recorren siempre, porque cada uno
 * deja el estado del siguiente. `lib` y `api` se pasan desde fuera (en las pruebas, de mentira).
 */
export async function recorrerTaller({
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
  datos.ordenes = {};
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
  const P = s.personas;
  const X = s.textos;
  const U = s.unidades;
  const R = s.refaccion;
  // Solo lee: la sesión del jefe de taller por la API (ve todas las órdenes, sus importes, técnicos, bahías y listas).
  const leer = lectorDe(api, P.jefe);
  const orden = (id) => leer(`/tal/ordenes/${id}`);
  const de = (id, que) => leer(`/tal/ordenes/${id}/${que}`);

  const asesor = (await entrar(navegador, 'asesor', P.asesor)).p;
  const jefe = (await entrar(navegador, 'jefe', P.jefe)).p;
  const mecanico = (await entrar(navegador, 'mecanico', P.mecanico)).p;
  const almacen = (await entrar(navegador, 'almacenista', P.almacenista)).p;

  /** Sección > subsección, con clics, y espera a estar en su ruta. */
  const ir = async (p, subseccion, ruta) => {
    await irA(p, 'Taller', subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  /** La ficha de una orden desde «Órdenes»: busca el folio y la abre con doble clic. */
  const abrirOrden = async (p, folio) => {
    await ir(p, 'Órdenes', '/taller/ordenes');
    await p.getByLabel('Buscar orden').fill(folio);
    await p.waitForTimeout(900); // la búsqueda corre al dejar de escribir
    const fila = p.getByRole('row').filter({ hasText: folio }).first();
    await fila.waitFor();
    await fila.dblclick();
    await p.getByRole('heading', { name: `Orden ${folio}` }).waitFor();
  };
  const A = datos.ordenes.A ?? (datos.ordenes.A = {});

  // ——— 1. Recibir la unidad (asesor): cliente y unidad, motivo, ficha, lista, pertenencias, fotografía y firma ———
  await paso('manual taller: recibir la unidad', async () => {
    const p = asesor;
    await ir(p, 'Recibir unidad', RECEPCION);
    await p.locator('[data-paso="cliente"]').waitFor();
    await p.getByLabel('Buscar cliente').fill(s.cliente.busqueda);
    await p.waitForTimeout(900); // la búsqueda espera a que se deje de escribir
    await p
      .getByRole('listitem')
      .filter({ hasText: s.cliente.nombre })
      .locator('[data-elegir-cliente]')
      .first()
      .click();
    await elegirEnSelector(p, 'Unidad', new RegExp(U.A.identificador));
    anotar(
      'unidad sin órdenes',
      problemasDeUnidadLibre(
        await leer(`/tal/unidades/${U.A.id}/expediente?pagina=1&tamano=20`),
        U.A.identificador,
      ),
    );
    await tomar(p, '01-recibir-unidad-cliente');
    await p.locator('[data-siguiente]').click();

    await p.locator('[data-paso="motivo"]').waitFor();
    await p.getByLabel('Motivo de ingreso').fill(X.motivo);
    await p.getByLabel('Síntomas').fill(X.sintomas);
    await p.locator('[data-siguiente]').click();

    await p.locator('[data-paso="ficha"]').waitFor();
    await p.getByLabel('Lectura de uso').fill(X.lecturaIngreso);
    await p.getByLabel('Nivel de combustible').selectOption(X.combustible);
    await p.getByLabel('Condiciones de la unidad').fill(X.condiciones);
    await p.locator('[data-siguiente]').click();

    const zona = p.locator('[data-paso="lista"]');
    await zona.waitFor();
    for (const x of s.listas.ingreso.puntos) {
      const campo = zona.getByLabel(x.etiqueta, { exact: true });
      if (x.tipoRespuesta === 'texto') await campo.fill(x.respuesta);
      else await campo.selectOption({ label: x.respuesta });
    }
    anotar(
      'lista de ingreso vigente',
      problemasDeLaLista(
        await leer('/tal/listas-verificacion?pagina=1&tamano=200'),
        s.listas.ingreso,
      ),
    );
    await tomar(p, '02-recibir-unidad-lista');
    await p.locator('[data-siguiente]').click();

    await p.locator('[data-paso="pertenencias"]').waitFor();
    await p.getByLabel('Descripción').fill(X.pertenencia);
    await p.locator('[data-agregar-pertenencia]').click();
    await p.locator('[data-quitar-pertenencia]').waitFor();
    await p.locator('[data-siguiente]').click();

    await p.locator('[data-paso="revisar"]').waitFor();
    await p.locator('[data-abrir]').click();

    // Abierta la orden: la fotografía inventada y la aceptación con la firma en pantalla.
    await p.locator('[data-paso="fotos"]').waitFor();
    await p
      .locator('input[data-fotos]')
      .first()
      .setInputFiles({ name: X.fotografia, mimeType: 'image/png', buffer: PNG });
    await p.locator('[data-foto="subida"]').first().waitFor();
    await p.locator('[data-siguiente]').click();

    await p.locator('[data-paso="firma"]').waitFor();
    await segmento(p, 'Forma de aceptación', 'Firma en pantalla').click();
    await p.getByLabel('Nombre de quien firma').fill(X.firmante);
    await p.locator('[data-abrir-firma]').click();
    await firmar(p);
    // La orden recién abierta: la única del historial de la unidad (el expediente trae su id y su folio).
    const abiertas = renglones(
      (await leer(`/tal/unidades/${U.A.id}/expediente?pagina=1&tamano=20`))?.ordenes,
    );
    if (abiertas.length !== 1)
      throw new Error(`Manual taller: órdenes de ${U.A.identificador}: ${abiertas.length}`);
    A.id = abiertas[0].id;
    A.folio = abiertas[0].folio;
    anotar(
      'orden sin aceptación',
      problemasSinAceptar(await orden(A.id), { identificador: U.A.identificador }),
    );
    await tomar(p, '03-recibir-unidad-firma');
    await p.locator('[data-guardar-firma]').click();
    await p.locator('[data-firma-lista]').waitFor();
    await p.locator('[data-aceptar]').click();
    // El comprobante de recepción (con su marca provisional) aparece aquí: no se fotografía.
    await p.locator('[data-comprobante]').waitFor();
    await p.locator('[data-terminar]').click();
    await p.waitForURL((u) => rutaCoincide(ORDEN, u.href));
    const id = ordenDeLaDireccion(p.url());
    if (id !== A.id) throw new Error(`Manual taller: la ficha abierta es ${id} y no ${A.id}`);
    await p.locator('[data-ficha-recepcion]').waitFor();
    anotar(
      'recepción aceptada',
      problemasDeLaRecepcion(await orden(A.id), await de(A.id, 'recepcion'), {
        firmante: X.firmante,
        motivo: X.motivo,
      }),
    );
    await tomar(p, '21-orden-recepcion');
  });

  /** El panel de asignación de la ficha: papel, técnico y bahía y guardar (deja el panel abierto). */
  const asignar = async (p, papel) => {
    await p.locator('[data-accion="asignar"]').click();
    const f = p.locator('[data-formulario-asignacion]');
    await f.waitFor();
    await f.locator('[data-papel]').selectOption(papel);
    await f.locator('[data-tecnico]').selectOption({ label: s.tecnicos.activo });
    await f.locator('[data-bahia]').selectOption({ label: s.bahia.etiqueta });
    await f.locator('[data-guardar]').click();
    await p.locator('[data-asignacion] [data-hecho]').waitFor();
  };

  // ——— 2. Diagnóstico: el jefe asigna al mecánico; el mecánico guarda la recomendación y escribe el hallazgo nuevo ———
  await paso('manual taller: diagnóstico', async () => {
    await abrirOrden(jefe, A.folio);
    await asignar(jefe, 'diagnostico');
    await jefe.locator('[data-cerrar-asignacion]').click();

    const m = mecanico;
    await abrirOrden(m, A.folio);
    await pestana(m, 'Diagnóstico');
    const hallazgo = async ({ descripcion, gravedad, clase }) => {
      await m.locator('[data-agregar-hallazgo]').click();
      const f = m.locator('[data-formulario-hallazgo]');
      await f.waitFor();
      await f.locator('[data-descripcion]').fill(descripcion);
      await segmento(f, 'Gravedad', gravedad).click();
      await segmento(f, 'Clase', clase).click();
      return f;
    };
    const guardar = async (f) => {
      await f.locator('[data-guardar-hallazgo]').click();
      await f.waitFor({ state: 'detached' });
    };
    await guardar(await hallazgo(X.recomendacion));
    await m.locator('[data-hallazgo]').filter({ hasText: X.recomendacion.descripcion }).waitFor();
    const f = await hallazgo(X.hallazgo);
    anotar(
      'diagnóstico con la recomendación',
      problemasDelDiagnostico(await orden(A.id), await de(A.id, 'hallazgos'), {
        recomendacion: X.recomendacion.descripcion,
      }),
    );
    await tomar(m, '04-orden-diagnostico');
    await guardar(f);
    await m.locator('[data-hallazgo]').filter({ hasText: X.hallazgo.descripcion }).waitFor();
  });

  // ——— 3. Presupuesto (asesor): la mano de obra y la refacción; se presenta al cliente ———
  await paso('manual taller: presupuesto', async () => {
    const p = asesor;
    await abrirOrden(p, A.folio);
    await pestana(p, 'Presupuesto');
    await p.locator('[data-crear]').click();
    const linea = async (tipo, codigo, cantidad, descripcion) => {
      await p.locator('[data-agregar-linea]').click();
      const f = p.locator('[data-formulario-linea]');
      await f.waitFor();
      await p.getByRole('radio', { name: tipo, exact: true }).click();
      await p.locator('[data-buscar]').fill(codigo);
      await p.locator('[data-buscar]').press('Enter');
      await p.locator('[data-resultado]').first().click();
      if (descripcion) await p.getByLabel('Descripción').fill(descripcion);
      await p.getByLabel('Cantidad', { exact: true }).fill(String(cantidad));
      await p.locator('[data-guardar-linea]').click();
      await f.waitFor({ state: 'detached' });
    };
    await linea('Mano de obra', s.servicio.codigo, 1, s.servicio.descripcion);
    await linea('Refacción', R.codigo, R.cantidad);
    await p.locator('[data-totales] [data-total]').waitFor();
    anotar(
      'presupuesto en borrador',
      problemasDelBorrador(await de(A.id, 'presupuestos/1'), {
        lineas: 2,
        total: s.totales.presupuesto,
      }),
    );
    await tomar(p, '05-orden-presupuesto');
    await p.locator('[data-presentar]').click();
    await p.locator('[data-autorizar]').waitFor();
  });

  // ——— 4. Autorización del cliente por teléfono (asesor): todas las líneas ———
  await paso('manual taller: autorización del cliente', async () => {
    const p = asesor;
    await p.locator('[data-autorizar]').click();
    const a = p.locator('[data-autorizacion]');
    await a.waitFor();
    const todas = a.locator('[data-autoriza]');
    for (let i = 0; i < (await todas.count()); i++) await todas.nth(i).check();
    await p.getByLabel('Nombre de quien autoriza').fill(X.autorizo);
    await p.getByRole('radio', { name: 'Teléfono', exact: true }).click();
    await a.locator('[data-observaciones]').fill(X.conversado);
    await a.locator('[data-total]:not(:has-text("Calculando"))').first().waitFor();
    anotar('presupuesto presentado', problemasDelPresentado(await orden(A.id)));
    await tomar(p, '06-autorizacion-del-cliente');
    await p.locator('[data-registrar]').click();
    await p.locator('[data-resultado]').waitFor();
    await p.locator('[data-resultado] [data-cerrar]').click();
  });

  // ——— 5. Asignación del responsable con su actividad (jefe) y la pestaña Trabajo con el surtido pedido ———
  await paso('manual taller: asignación y refacciones', async () => {
    const p = jefe;
    await abrirOrden(p, A.folio);
    await asignar(p, 'responsable');
    await p.locator('[data-propuesta]').first().waitFor();
    await p.locator('[data-tecnico-actividad]').first().selectOption({ label: s.tecnicos.activo });
    await p.locator('[data-estimado]').first().fill(X.minutos);
    await p.locator('[data-crear-actividad]').first().click();
    await p.locator('[data-actividad]').first().waitFor();
    anotar(
      'asignación con actividad',
      problemasDeLaAsignacion(await orden(A.id), await de(A.id, 'actividades'), {
        tecnico: s.tecnicos.activo,
      }),
    );
    await tomar(p, '07-asignacion');
    await p.locator('[data-cerrar-asignacion]').click();

    await pestana(p, 'Trabajo');
    await p.locator('[data-solicitar-todo]').click();
    await p.locator('[data-refacciones] [data-hecho]').waitFor();
    anotar(
      'refacción por surtir',
      problemasDeLaRefaccion(await de(A.id, 'lineas'), {
        codigo: R.codigo,
        cantidad: R.cantidad,
        consumida: 0,
      }),
    );
    await tomar(p, '09-orden-trabajo-refacciones');
  });

  // ——— 6. Surtido (almacenista): la refacción pendiente y su entrega al técnico ———
  await paso('manual taller: surtido', async () => {
    const a = almacen;
    await ir(a, 'Surtido', '/taller/surtido');
    const fila = a
      .locator('[data-pendiente]')
      .filter({ hasText: `Orden ${A.folio}` })
      .filter({ hasText: R.codigo })
      .first();
    await fila.waitFor();
    anotar(
      'refacción en surtido',
      problemasDeLaRefaccion(await de(A.id, 'lineas'), {
        codigo: R.codigo,
        cantidad: R.cantidad,
        consumida: 0,
      }),
    );
    await tomar(a, '10-surtido');
    await fila.locator('[data-elegir]').click();
    const panel = a.locator('[data-panel-entrega]');
    await panel.waitFor();
    await panel.locator('[data-cantidad]').fill(String(R.cantidad));
    await panel.locator('[data-tecnico]').selectOption({ label: s.tecnicos.activo });
    await panel.locator('[data-entregar]').click();
    await a.locator('[data-hecho]').waitFor();
  });

  // ——— 7. Mis trabajos (mecánico): comienza, se fotografía en curso y lo termina ———
  await paso('manual taller: mis trabajos', async () => {
    const m = mecanico;
    await ir(m, 'Mis trabajos', '/taller/mis-trabajos');
    const tarjeta = m
      .locator('[data-trabajo]')
      .filter({ hasText: `Orden ${A.folio}` })
      .first();
    await tarjeta.waitFor();
    await tarjeta.locator('[data-comenzar]').click();
    await tarjeta.locator('[data-pausar]').waitFor();
    await m.waitForTimeout(3000); // el tiempo trabajado ya corre en la tarjeta
    anotar('trabajo en curso', problemasDelTrabajoEnCurso(await de(A.id, 'actividades')));
    await tomar(m, '08-mis-trabajos');
    await tarjeta.locator('[data-terminar]').click();
    const panel = tarjeta.locator('[data-panel]');
    await panel.waitFor();
    await panel.locator('[data-hecho-si]').check();
    await panel.locator('[data-guardar]').click();
    await m.locator('[data-hecho]', { hasText: 'Trabajo terminado.' }).waitFor();
  });

  // ——— 8. Terminar el trabajo y el control de calidad (jefe): la lista, una prueba y «Pasa» ———
  await paso('manual taller: control de calidad', async () => {
    const p = jefe;
    await abrirOrden(p, A.folio);
    await p.locator('[data-accion="terminarTrabajo"]').click();
    await p.locator('[data-trabajo-terminado]').waitFor();
    await abrirOrden(p, A.folio); // con las acciones del estado nuevo
    await p.locator('[data-accion="registrarCalidad"]').click();
    const panel = p.locator('app-taller-calidad');
    await panel.locator('[data-pasa]').waitFor();
    for (const x of s.listas.calidad.puntos) await segmento(panel, x.texto, x.respuesta).click();
    await panel.locator('[data-agregar-prueba]').click();
    const prueba = panel.locator('[data-prueba]').first();
    await prueba.locator('[data-descripcion-prueba]').fill(X.prueba.descripcion);
    await segmento(prueba, 'Resultado de la prueba 1', 'Correcta').click();
    await prueba.locator('[data-medicion]').fill(X.prueba.medicion);
    await panel.locator('[data-observaciones]').fill(X.observacionesCalidad);
    anotar(
      'orden en control de calidad',
      problemasDeLaCalidad(await orden(A.id), await de(A.id, 'calidad')),
    );
    await tomar(p, '11-control-de-calidad');
    await panel.locator('[data-pasa]').click();
    await panel.locator('[data-hecho]').waitFor();
  });

  // ——— 9. Cierre (jefe): condiciones, lo que se cobra y el documento; después, el reingreso sin registrar ———
  await paso('manual taller: cierre y reingreso', async () => {
    const p = jefe;
    await abrirOrden(p, A.folio);
    await p.locator('[data-accion="cerrar"]').click();
    await p.locator('[data-condiciones]').waitFor();
    await p.locator('[data-totales] [data-total]').waitFor();
    anotar(
      'orden lista para cerrar',
      problemasDelCierre(await orden(A.id), await de(A.id, 'calidad')),
    );
    await tomar(p, '12-cierre');
    await p.locator('[data-cerrar]').click();
    await p.locator('[data-cerrada]').waitFor();

    await abrirOrden(p, A.folio); // lista para entrega: con la acción de reingresar
    await p.locator('[data-accion="reingresar"]').click();
    const r = p.locator('app-taller-reingreso');
    await r.locator('[data-linea]').waitFor();
    await r.locator('[data-linea]').selectOption({ index: 1 });
    await r.locator('input[name="reingreso-entrega"]').first().check();
    await r.locator('[data-cantidad]').fill(X.reingreso.cantidad);
    await r.locator('[data-motivo]').selectOption(X.reingreso.motivo);
    await r.locator('input[name="reingreso-condicion"][value="vendible"]').check();
    anotar(
      'orden lista para entrega con la pieza consumida',
      problemasDelReingreso(await orden(A.id), await de(A.id, 'lineas'), {
        codigo: R.codigo,
        cantidad: R.cantidad,
      }),
    );
    await tomar(p, '15-reingreso');
    await r.locator('[data-cerrar-reingreso]').click();
    await descartarSiPregunta(p);
    await r.waitFor({ state: 'detached' });
  });

  const folios = [A.folio, s.ordenes.B.folio, s.ordenes.C.folio];

  // ——— 10. Tablero y Órdenes (jefe): las tres órdenes del capítulo en su estado ———
  await paso('manual taller: tablero y órdenes', async () => {
    const p = jefe;
    await ir(p, 'Tablero', '/taller/tablero');
    for (const f of folios)
      await p.locator('[data-tarjeta]').filter({ hasText: f }).first().waitFor();
    anotar(
      'tablero con las tres órdenes',
      problemasDelTablero(await leer('/tal/tablero'), {
        [A.folio]: 'listaEntrega',
        [s.ordenes.B.folio]: 'recibida',
        [s.ordenes.C.folio]: 'presupuestada',
      }),
    );
    await tomar(p, '16-tablero');

    await ir(p, 'Órdenes', '/taller/ordenes');
    for (const f of folios) await p.getByRole('row').filter({ hasText: f }).first().waitFor();
    anotar(
      'órdenes abiertas',
      problemasDeLasOrdenes(await leer('/tal/ordenes?abiertas=true&pagina=1&tamano=50'), folios),
    );
    await tomar(p, '17-ordenes');
  });

  // ——— 11. Cancelación de la orden B (jefe): el formulario con el motivo; se sale con «No cancelar» ———
  await paso('manual taller: cancelar una orden', async () => {
    const p = jefe;
    const B = s.ordenes.B;
    await abrirOrden(p, B.folio);
    await p.locator('[data-accion="cancelar"]').click();
    const f = p.locator('[data-formulario-cancelacion]');
    await f.waitFor();
    await f.locator('[data-motivo]').fill(X.motivoCancelacion);
    anotar('orden que admite cancelar', problemasDeLaCancelacion(await orden(B.id)));
    await tomar(p, '14-cancelar-orden');
    await f.locator('[data-cerrar-cancelacion]').click();
    await descartarSiPregunta(p);
    await f.waitFor({ state: 'detached' });
  });

  // ——— 12. Técnicos y bahías, y Configuración (jefe) ———
  await paso('manual taller: técnicos, bahías y configuración', async () => {
    const p = jefe;
    await ir(p, 'Técnicos y bahías', '/taller/tecnicos-bahias');
    for (const n of Object.keys(s.esperado.tecnicos))
      await p.locator('[data-tecnico]').filter({ hasText: n }).first().waitFor();
    for (const b of s.bahias) await p.getByText(b.nombre, { exact: false }).first().waitFor();
    anotar(
      'técnicos y bahías',
      problemasDeTecnicosYBahias(
        await leer('/tal/tecnicos?pagina=1&tamano=100'),
        await leer('/tal/bahias?pagina=1&tamano=100'),
        s.esperado,
      ),
    );
    await tomar(p, '19-tecnicos-bahias');

    await ir(p, 'Configuración', '/taller/configuracion');
    const listas = p.getByRole('list', { name: 'Listas de verificación', exact: true });
    for (const l of [s.listas.ingreso, s.listas.calidad])
      await listas.getByText(l.nombre, { exact: false }).first().waitFor();
    const leidas = await leer('/tal/listas-verificacion?pagina=1&tamano=200');
    anotar('listas de verificación', [
      ...problemasDeLaLista(leidas, s.listas.ingreso),
      ...problemasDeLaLista(leidas, s.listas.calidad),
    ]);
    await tomar(p, '20-configuracion');
  });

  // ——— 13. Entrega (asesor): pasa el saldo a crédito, la lectura, quién recibe y la firma; después, el expediente ———
  await paso('manual taller: entrega y expediente', async () => {
    const p = asesor;
    await abrirOrden(p, A.folio);
    await pestana(p, 'Entrega');
    await p.locator('[data-pasar-a-credito="principal"]').click();
    await p.locator('[data-acreditado]').waitFor();
    await p.locator('[data-lectura]').fill(X.lecturaSalida);
    await p.locator('[data-recibio]').fill(X.recibe);
    await segmento(p, 'Forma de aceptación', 'Firma en pantalla').click();
    await p.locator('[data-abrir-firma]').click();
    await firmar(p);
    await p.locator('[data-guardar-firma]').click();
    await p.locator('[data-firma-lista]').waitFor();
    anotar(
      'orden lista para entrega a crédito',
      problemasDeLaEntrega(await orden(A.id), await de(A.id, 'entrega')),
    );
    await tomar(p, '13-entrega');
    await p.locator('[data-entregar]').click();
    await p.locator('[data-entregada]').waitFor();

    await p.locator('[data-expediente]').click();
    await p.waitForURL((u) => rutaCoincide('/taller/unidades/:id', u.href));
    await p.locator('[data-garantia]').first().waitFor();
    await p.locator('[data-recomendacion]').first().waitFor();
    anotar(
      'expediente con garantías y la recomendación',
      problemasDelExpediente(await leer(`/tal/unidades/${U.A.id}/expediente?pagina=1&tamano=20`), {
        folio: A.folio,
        recomendacion: X.recomendacion.descripcion,
      }),
    );
    await tomar(p, '18-expediente');
  });
}

/** Los estados que el guion comprueba por la API antes de fotografiar (cada uno, sin problemas). */
export const ESTADOS_DEL_GUION = Object.freeze([
  'unidad sin órdenes',
  'lista de ingreso vigente',
  'orden sin aceptación',
  'recepción aceptada',
  'diagnóstico con la recomendación',
  'presupuesto en borrador',
  'presupuesto presentado',
  'asignación con actividad',
  'refacción por surtir',
  'refacción en surtido',
  'trabajo en curso',
  'orden en control de calidad',
  'orden lista para cerrar',
  'orden lista para entrega con la pieza consumida',
  'tablero con las tres órdenes',
  'órdenes abiertas',
  'orden que admite cancelar',
  'técnicos y bahías',
  'listas de verificación',
  'orden lista para entrega a crédito',
  'expediente con garantías y la recomendación',
]);

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerTaller({ navegador, siembra, datos, lib });
}
