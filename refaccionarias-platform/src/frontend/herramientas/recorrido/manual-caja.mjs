// Capítulo de CAJA del recorrido «manual» (IT-1299; DEC-345): las diez capturas de `docs/manual-usuario/caja/`. Se pide con
// `recorrido.mjs manual --capitulo caja`. El guion está en `navegador/manual-caja.mjs` (y ahí, la lista de capturas:
// `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: «Refaccionaria Sucursal Centro», `cajero1`, `cajero2`,
// `supervisor1`, las cajas «Caja uno» y «Caja dos», dos turnos cerrados de `cajero2` en «Caja dos» —uno cuadrado y otro con
// diferencia— y tres documentos pendientes de cobro que esa siembra deja para este capítulo) y agrega por la API, con datos
// inventados, solo lo que piden los estados de la ficha: una caja inactiva. No abre turnos: `cajero1` queda sin turno y
// «Caja uno» libre (la primera captura es el formulario de apertura); el turno, los cobros y el corte los hace el guion por
// la pantalla. Antes de entregar al guion comprueba cada estado por la API (AC-1299-3) y calcula, al centavo, lo que el corte
// debe esperar por forma de pago según lo que el guion va a cobrar.
//
// Con el capítulo de Ventas en la misma pasada: Ventas abre el turno de `cajero2` en «Caja dos» y deja un documento
// pendiente más; este capítulo no usa ni a `cajero2` ni ese documento, y no depende de que Ventas haya corrido.
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual`; este capítulo la
// repite antes de tocar la API, por si se llama solo.
import { comprueba, igual, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';
import {
  CAPTURAS,
  capturasHabilitadas,
  centavosDe,
  problemasDeLaTablaDelCorte,
  problemasDelEsperado,
  textoDeCentavos,
} from './navegador/manual-caja.mjs';

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  cajaInactiva: Object.freeze({ clave: 'C3', nombre: 'Caja tres' }),
  observacionesDelRetiro: 'Lo recoge la gerencia antes del cierre',
  motivoDeLaAutorizacion: 'Faltante revisado con el cajero al cierre',
  folioDeAprobacion: '604817',
});

/** Fondo con que el cajero abre su turno en la pantalla, en pesos. */
export const FONDO = 500;
/** Lo que falta en el efectivo contado del corte (provoca la diferencia que pide autorización), en pesos. */
export const FALTANTE = 30;
/** Importe que se escribe en el formulario de retiro (no se registra: el cajero no tiene el permiso). */
export const IMPORTE_DEL_RETIRO = 700;

/**
 * Los tres documentos pendientes de cobro de la siembra común (`historialDelDia`: uno por cliente de `plan.clientes`
 * 4, 5 y 6), por su uso: el que se cobra en efectivo, el que se cobra con dos formas de pago y el que queda sin cobrar.
 */
export const PENDIENTES = Object.freeze({ efectivo: 4, mixto: 5, sinCobrar: 6 });

/** Lo que el cajero debe poder hacer y lo que no (el retiro y la diferencia piden a otra persona). */
export const PERMISOS_DEL_CAJERO = Object.freeze({
  tiene: Object.freeze([
    'pos.turno.abrir',
    'pos.cobro.registrar',
    'pos.movimiento.registrar',
    'pos.corte.realizar',
  ]),
  noTiene: Object.freeze(['pos.movimiento.autorizar_retiro', 'pos.corte.autorizar_diferencia']),
});
/** Lo que el supervisor necesita: leer pendientes, ver lo esperado, autorizar la diferencia y administrar cajas. */
export const PERMISOS_DEL_SUPERVISOR = Object.freeze([
  'pos.cobro.registrar',
  'pos.corte.autorizar_diferencia',
  'core.sucursal.administrar',
]);

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual caja');

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1299-1). */
export function textosDelCapitulo() {
  return textosDelPlan({ TEXTOS, FONDO, FALTANTE, IMPORTE_DEL_RETIRO, PENDIENTES });
}

// ——— Importes del cobro y del corte, al centavo ———

/** La parte del pago mixto que va en la forma electrónica: 60 % redondeado hacia abajo a 10 pesos; el resto, en efectivo. */
export function parteElectronica(total) {
  const t = centavosDe(total);
  const e = Math.floor((t * 0.6) / 1000) * 1000;
  if (!(e > 0 && e < t))
    throw new Error(`Manual caja: el documento de ${total} no admite pago mixto`);
  return { electronica: e / 100, efectivo: (t - e) / 100 };
}

/**
 * Lo que el corte debe esperar y lo que el cajero declara, por forma de pago (`formas`: las del catálogo, en su orden), en
 * pesos y en centavos exactos: el efectivo es el fondo, el documento cobrado en efectivo y la parte en efectivo del mixto; la
 * forma electrónica, su parte del mixto; las demás, cero. Se declara todo lo esperado menos el faltante en efectivo.
 */
export function planDelCorte({
  formas,
  efectivo,
  electronica,
  fondo,
  cobroEnEfectivo,
  mixto,
  faltante,
}) {
  const cts = centavosDe;
  const esperado = new Map(formas.map((f) => [f.clave, 0]));
  esperado.set(efectivo.clave, cts(fondo) + cts(cobroEnEfectivo) + cts(mixto.efectivo));
  esperado.set(electronica.clave, cts(mixto.electronica));
  return {
    faltante,
    formas: formas.map((f) => {
      const e = esperado.get(f.clave);
      const d = f.clave === efectivo.clave ? e - cts(faltante) : e;
      return {
        clave: f.clave,
        descripcion: f.descripcion,
        esperado: e / 100,
        declarado: d / 100,
        declaradoTexto: textoDeCentavos(d),
      };
    }),
  };
}

// ——— Comprobación de lo que deja la siembra (AC-1299-3) ———

/** Lo que debe estar antes de entrar al navegador. `l` es lo leído por la API (ver `leerEstados`); lista de problemas. */
export function verificarEstados(l) {
  const p = [];
  if (l.turnoDelCajero !== null)
    p.push(`cajero1: ya tiene un turno abierto (${todo(l.turnoDelCajero)})`);
  const permisos = new Set((l.permisosDelCajero ?? []).map((x) => x.permiso));
  for (const x of PERMISOS_DEL_CAJERO.tiene) if (!permisos.has(x)) p.push(`cajero1: le falta ${x}`);
  for (const x of PERMISOS_DEL_CAJERO.noTiene)
    if (permisos.has(x))
      p.push(`cajero1: tiene ${x} (el retiro o la diferencia no pedirían a otra persona)`);
  const delSupervisor = new Map((l.permisosDelSupervisor ?? []).map((x) => [x.permiso, x]));
  for (const x of PERMISOS_DEL_SUPERVISOR)
    if (!delSupervisor.has(x)) p.push(`supervisor1: le falta ${x}`);
  const limite = delSupervisor.get('pos.corte.autorizar_diferencia')?.limite;
  if (typeof limite === 'number' && limite < FALTANTE)
    p.push(`supervisor1: su límite (${limite}) no alcanza el faltante (${FALTANTE})`);
  const caja = (clave) => (l.cajas ?? []).find((x) => x.clave === clave);
  const c1 = caja('C1');
  if (!c1?.activa) p.push('Caja uno: no está activa');
  if (c1?.turnoAbierto) p.push('Caja uno: tiene un turno abierto');
  const c3 = caja(TEXTOS.cajaInactiva.clave);
  if (!c3) p.push(`${TEXTOS.cajaInactiva.nombre}: no existe`);
  else if (c3.activa !== false) p.push(`${TEXTOS.cajaInactiva.nombre}: sigue activa`);
  for (const [uso, d] of Object.entries(l.pendientes ?? {})) {
    if (!d) p.push(`documento pendiente (${uso}): no está en Pendientes de cobro`);
    else if (
      !(centavosDe(d.saldoPorPagar) > 0) ||
      centavosDe(d.saldoPorPagar) !== centavosDe(d.total)
    )
      p.push(`documento pendiente (${uso}): por cobrar ${d.saldoPorPagar} de ${d.total}`);
  }
  if (!(l.turnosCerrados >= 2))
    p.push(`turnos cerrados: ${l.turnosCerrados ?? 0} (se esperaban 2)`);
  if (!l.formas?.efectivo) p.push('formas de pago: ninguna de efectivo');
  if (!l.formas?.electronica) p.push('formas de pago: ninguna electrónica con folio de aprobación');
  if (!l.motivoDeRetiro) p.push('motivo de retiro: no existe');
  return p;
}

/** Lee por la API lo que `verificarEstados` revisa. `t` es el administrador; `tc` el cajero y `ts` el supervisor. */
export async function leerEstados(c, { t, tc, ts }, { clientes, motivoDeRetiro }) {
  const get = (ruta, token = t) => c.exigir([200], 'GET', ruta, { token });
  const actual = await c.llamar('GET', '/pos/turnos/actual', { token: tc });
  if (actual.estado !== 200 && actual.estado !== 404)
    throw new Error(`GET /pos/turnos/actual -> ${actual.estado}`);
  const pendientes = (await get('/pos/pendientes-cobro?pagina=1&tamano=100')).datos ?? [];
  // Las mismas formas que pide la pantalla (`listarFormasDePago`: activas, en el orden del catálogo).
  const formas =
    (await get('/core/catalogos/formas-pago?pagina=1&tamano=200&activo=true')).datos ?? [];
  const activas = formas.filter((f) => f.activo !== false);
  return {
    turnoDelCajero: actual.estado === 200 ? (actual.cuerpo?.id ?? 'sin id') : null,
    permisosDelCajero: (await get('/core/sesiones/permisos', tc)).permisos ?? [],
    permisosDelSupervisor: (await get('/core/sesiones/permisos', ts)).permisos ?? [],
    cajas: (await get('/pos/cajas?pagina=1&tamano=50')).datos ?? [],
    pendientes: Object.fromEntries(
      Object.entries(clientes).map(([uso, nombre]) => [
        uso,
        pendientes.find((d) => d.cliente?.nombre === nombre) ?? null,
      ]),
    ),
    turnosCerrados: ((await get('/pos/turnos?estado=cerrado&pagina=1&tamano=50')).datos ?? [])
      .length,
    formas: {
      todas: activas,
      efectivo: activas.find((f) => f.tipo === 'efectivo') ?? null,
      electronica: activas.find((f) => f.tipo !== 'efectivo' && f.requiereReferencia) ?? null,
    },
    motivoDeRetiro: Boolean(motivoDeRetiro),
  };
}

// ——— Siembra del capítulo ———

/** El parámetro del corte que perdona diferencias por forma de pago (BR-POS-003). */
export const PARAMETRO_TOLERANCIA = 'pos.tolerancia_diferencia';

export async function preparar(c, s, { estado, plan = planDeSiembra() } = {}) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const { cajero1: cajero, supervisor1: supervisor } = s.usuarios;
  const sesion = async (u) => (await c.iniciarSesion(u.acceso, u.contrasena)).token;
  const tc = await sesion(cajero);
  const ts = await sesion(supervisor);

  // 0. Tolerancia del corte en 0 (DEC del coordinador, 01:48 CDMX): la captura 08 necesita que la diferencia pida autorización.
  // Sin valor del negocio ya rige 0 (migración pos/0001), pero se fija para no depender de lo que otro capítulo o la siembra hagan.
  await c.exigir([200], 'PUT', `/core/parametros/${PARAMETRO_TOLERANCIA}`, {
    token: t,
    cuerpo: { nivel: 'sucursal', valor: '0' },
  });

  // 1. Una caja inactiva para la lista de Cajas (se da de alta y se desactiva, como en la pantalla).
  const alta = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { ...TEXTOS.cajaInactiva },
  });
  await c.exigir([200], 'PUT', `/pos/cajas/${alta.id}`, {
    token: t,
    cuerpo: { activa: false, version: alta.version },
  });

  // 2. AC-1299-3: cada estado, por la API, antes de fotografiar.
  const retiro = plan.motivos.find((m) => m.clave === 'RET');
  const clientes = Object.fromEntries(
    Object.entries(PENDIENTES).map(([uso, i]) => [uso, plan.clientes[i].nombre]),
  );
  const estados = await leerEstados(
    c,
    { t, tc, ts },
    { clientes, motivoDeRetiro: retiro && s.motivos?.RET ? retiro : null },
  );
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual caja: estados no alcanzados: ' + problemas.join(' | '));

  // 3. Lo que el guion cobra y lo que el corte debe esperar, al centavo.
  const doc = (uso) => {
    const d = estados.pendientes[uso];
    return {
      documentoId: d.documentoId,
      folio: d.folio,
      cliente: d.cliente.nombre,
      total: Number(d.total),
    };
  };
  const pendientes = [doc('efectivo'), doc('mixto'), doc('sinCobrar')];
  const mixto = parteElectronica(pendientes[1].total);
  const soloClave = (f) => ({ clave: f.clave, descripcion: f.descripcion });
  const formas = {
    efectivo: soloClave(estados.formas.efectivo),
    electronica: soloClave(estados.formas.electronica),
  };
  const corte = planDelCorte({
    formas: estados.formas.todas.map(soloClave),
    ...formas,
    fondo: FONDO,
    cobroEnEfectivo: pendientes[0].total,
    mixto,
    faltante: FALTANTE,
  });
  const c1 = estados.cajas.find((x) => x.clave === 'C1');
  const persona = (u) => ({ acceso: u.acceso, contrasena: u.contrasena, nombre: u.nombre });
  return {
    // El guion abre su propia sesión del supervisor por la API (dentro del contenedor no está `cliente-api.mjs`).
    tokenTerminal: estado.tokenTerminal,
    personas: { cajero: persona(cajero), supervisor: persona(supervisor) },
    caja: { clave: c1.clave, nombre: c1.nombre, etiqueta: `${c1.clave} · ${c1.nombre}` },
    cajaInactiva: { ...TEXTOS.cajaInactiva },
    fondo: textoDeCentavos(centavosDe(FONDO)),
    pendientes,
    formas,
    cobros: {
      mixto: {
        electronica: textoDeCentavos(centavosDe(mixto.electronica)),
        efectivo: textoDeCentavos(centavosDe(mixto.efectivo)),
      },
    },
    folioDeAprobacion: TEXTOS.folioDeAprobacion,
    retiro: {
      importe: textoDeCentavos(centavosDe(IMPORTE_DEL_RETIRO)),
      motivo: retiro.descripcion,
      observaciones: TEXTOS.observacionesDelRetiro,
    },
    corte,
    motivoDeLaAutorizacion: TEXTOS.motivoDeLaAutorizacion,
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const d = extra.pendientes ?? [];
  const f = extra.formas ?? {};
  const cajero = extra.personas?.cajero?.nombre;
  return {
    '01-abrir-turno': [
      'No tiene un turno abierto',
      'Fondo inicial',
      'Abrir turno',
      extra.caja?.nombre,
    ],
    '02-mi-turno': [
      'Turno abierto',
      extra.caja?.nombre,
      'Cobros del turno',
      'Registrar movimiento',
    ],
    '03-pendientes-de-cobro': [
      'Pendientes de cobro',
      ...(d.length ? d : [undefined]).flatMap((x) => [x?.folio, x?.cliente]),
    ],
    '04-cobrar-formas-de-pago': [
      d[0]?.folio,
      f.efectivo?.descripcion,
      f.electronica?.descripcion,
      'Poner lo que falta',
    ],
    '05-pago-mixto': [d[1]?.folio, `Folio de aprobación (${f.electronica?.descripcion})`, 'Pagado'],
    '06-retiro-autorizacion': [
      'Movimiento de caja',
      'Retiro',
      'necesita el permiso de autorizar retiros',
      extra.retiro?.motivo,
    ],
    '07-corte': [
      'Cerrar turno',
      ...(extra.corte?.formas ?? [undefined]).map((x) => x && `Contado en ${x.descripcion}`),
    ],
    '08-corte-diferencia': ['Otra persona debe autorizar esta operación', 'Esperar a otra persona'],
    '09-turnos': ['Turnos', cajero, 'Cerrado', extra.caja?.nombre],
    '10-cajas': ['Cajas', extra.caja?.nombre, extra.cajaInactiva?.nombre, 'Inactiva'],
  };
}

/** Los estados que el guion comprobó por la API antes de fotografiar (cada lista, vacía). */
export const ESTADOS_DEL_GUION = Object.freeze([
  'turno abierto',
  'documentos sin cobrar',
  'esperado del turno',
  'corte con diferencia',
  'tabla del corte',
]);

export async function comprobar({ c, s, v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1299-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual caja: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual caja · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1299-3: lo comprobado antes de fotografiar (en `preparar` y en el guion).
  igual(
    'Manual caja: estados de la siembra alcanzados',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
  const delGuion = v.datos?.estados ?? {};
  for (const e of ESTADOS_DEL_GUION)
    igual(
      `Manual caja: estado «${e}» comprobado por la API`,
      todo(delGuion[e] ?? ['no se comprobó']),
      todo([]),
    );
  igual(
    'Manual caja: la tabla «Turno cerrado» cuadra al centavo con lo cobrado',
    todo(problemasDeLaTablaDelCorte(v.datos?.tablaDelCorte, extra.corte)),
    todo([]),
  );
  // Después del recorrido, por la API: el turno quedó cerrado con lo esperado al centavo, y se cobró lo que se cobró.
  const turnoId = v.datos?.turnoId;
  comprueba('Manual caja: el guion anotó el turno del cajero', Boolean(turnoId), todo(turnoId));
  if (!turnoId || !c || !s?.admin) return;
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: s.admin });
  const turno = await get(`/pos/turnos/${turnoId}`);
  igual('Manual caja: el turno del cajero quedó cerrado', todo(turno.estado), todo('cerrado'));
  igual(
    'Manual caja: lo esperado del turno cerrado cuadra al centavo con lo cobrado',
    todo(
      problemasDelEsperado(
        turno,
        (extra.corte?.formas ?? []).map((f) => ({ clave: f.clave, importe: f.esperado })),
      ),
    ),
    todo([]),
  );
  const saldo = async (d) =>
    centavosDe((await get(`/ven/documentos/${d.documentoId}`)).saldoPorPagar);
  const [efectivo, mixto, sinCobrar] = extra.pendientes ?? [];
  igual(
    'Manual caja: los dos documentos cobrados quedaron sin saldo y el tercero, sin cobrar',
    todo([await saldo(efectivo), await saldo(mixto), await saldo(sinCobrar)]),
    todo([0, 0, centavosDe(sinCobrar.total)]),
  );
}
