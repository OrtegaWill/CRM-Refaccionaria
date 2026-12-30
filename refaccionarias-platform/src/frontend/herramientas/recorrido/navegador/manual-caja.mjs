// Guion del capítulo de CAJA del recorrido «manual» (IT-1299; DEC-345): las diez capturas de `docs/manual-usuario/caja/`.
// Corre DENTRO del contenedor de Playwright bajo `navegador/manual.mjs`; lo que necesita (personas, cajas, documentos
// pendientes, formas de pago e importes del corte) lo deja `manual-caja.mjs` (`preparar`).
//
// Entran dos personas: `cajero1`, sin turno abierto (abre su turno en «Caja uno» por la pantalla, cobra un documento en
// efectivo y otro con dos formas de pago, abre el formulario de retiro y hace el corte con un faltante), y `supervisor1`
// (Turnos y Cajas, que el cajero no administra). Se llega a cada pantalla con clics (`page.goto` solo en la entrada, dentro
// de `entrar`); cada captura se toma con `capturaManual` con el nombre que ya citan los capítulos.
//
// Antes de cada captura de estado se comprueba por la API (AC-1299-3), con una sesión propia del supervisor abierta desde este
// guion (como `automotriz.mjs` y `crm.mjs`): el turno abierto del cajero, los documentos sin cobrar, lo esperado del turno al
// centavo antes de llenar el corte y la solicitud de autorización de la diferencia. Si un estado no se alcanzó, el paso falla
// y no se fotografía. Lo que el supervisor autoriza por la API es la diferencia del corte (no se fotografía su bandeja).
//
// No importa `playwright-core` ni `lib.mjs` al cargarse, para probarlo en Node (`manual-caja.prueba.mjs`).
import { capturaManual, rutaCoincide } from './captura-manual.mjs';

const CAJA = 'caja';

/**
 * Las capturas del capítulo, en el orden de la ficha IT-1299 (nombre, ruta y el texto alternativo con que la cita su
 * capítulo). La ruta es la de la página que queda a la vista: un cuadro o un panel no la cambia.
 */
export const CAPTURAS = Object.freeze(
  [
    ['01-abrir-turno', '/caja/turno', 'Formulario para abrir el turno'],
    ['02-mi-turno', '/caja/turno', 'Mi turno con sus indicadores'],
    ['03-pendientes-de-cobro', '/caja/pendientes', 'Lista de documentos pendientes de cobro'],
    ['04-cobrar-formas-de-pago', '/caja/pendientes', 'Cuadro de cobro con las formas de pago'],
    ['05-pago-mixto', '/caja/pendientes', 'Cobro con dos formas de pago'],
    ['06-retiro-autorizacion', '/caja/turno', 'Formulario de movimiento de caja'],
    ['07-corte', '/caja/turno', 'Formulario del corte'],
    ['08-corte-diferencia', '/caja/turno', 'Corte que necesita autorización'],
    ['09-turnos', '/caja/turnos', 'Lista de turnos'],
    ['10-cajas', '/caja/cajas', 'Lista de cajas'],
  ].map(([nombre, ruta, alt]) => Object.freeze({ carpeta: CAJA, nombre, ruta, alt })),
);

/**
 * Capturas que esperan otra ficha antes de tomarse (nombre → por qué). Hoy ninguna: al aparecer un defecto de producto que
 * impida una captura, se apaga aquí con su motivo en lugar de rodearlo.
 */
export const ESPERAN_FICHA = Object.freeze({});

/** Las capturas que se toman en esta corrida, en orden. */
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

// ——— Importes: siempre en centavos enteros (nada de sumar flotantes) ———

/** Un importe (número o texto de la pantalla: «$1,234.50», «-$30.00», «−$30.00») en centavos. `null` si no se lee. */
export function centavosDe(x) {
  if (typeof x === 'number') return Number.isFinite(x) ? Math.round(x * 100) : null;
  const t = String(x ?? '')
    .replace(/\u2212/g, '-')
    .replace(/[$,\s]/g, '');
  if (!/^-?\d+(\.\d{1,2})?$/.test(t)) return null;
  return Math.round(Number(t) * 100);
}

/** Centavos → texto como lo pide una captura: dos decimales, punto y sin separador de miles. */
export const textoDeCentavos = (c) =>
  `${c < 0 ? '-' : ''}${Math.floor(Math.abs(c) / 100)}.${String(Math.abs(c) % 100).padStart(2, '0')}`;

/** Lo esperado por forma de pago de un turno (`resumen.esperado`), en centavos; la forma que no viene vale 0. */
export function esperadoDe(turno) {
  const m = new Map();
  for (const e of turno?.resumen?.esperado ?? []) m.set(e.formaPagoId, centavosDe(e.importe));
  return m;
}

// ——— Comprobaciones por la API (AC-1299-3): funciones puras sobre lo leído; devuelven la lista de problemas ———

/** El turno abierto del cajero, en su caja y con el fondo que escribió en la pantalla. */
export function problemasDelTurnoAbierto(turnos, { cajero, caja, fondo }) {
  const suyos = (turnos ?? []).filter((t) => t.cajero?.nombre === cajero && t.estado === 'abierto');
  if (suyos.length !== 1) return [`turno abierto de ${cajero}: ${suyos.length} (se esperaba 1)`];
  const t = suyos[0];
  const p = [];
  if (t.caja?.clave !== caja) p.push(`turno abierto: caja ${t.caja?.clave} (se esperaba ${caja})`);
  if (centavosDe(t.fondoInicial) !== centavosDe(fondo))
    p.push(`turno abierto: fondo ${t.fondoInicial} (se esperaba ${fondo})`);
  return p;
}

/** Los documentos que se cobran siguen sin cobrar: por cobrar todo su total. */
export function problemasDePendientes(pendientes, esperados) {
  const p = [];
  for (const d of esperados ?? []) {
    const x = (pendientes ?? []).find((y) => y.documentoId === d.documentoId);
    if (!x) p.push(`documento sin cobrar ${d.folio}: no está en Pendientes de cobro`);
    else if (
      !(centavosDe(x.saldoPorPagar) > 0) ||
      centavosDe(x.saldoPorPagar) !== centavosDe(d.total)
    )
      p.push(`documento sin cobrar ${d.folio}: por cobrar ${x.saldoPorPagar} (total ${d.total})`);
  }
  return p;
}

/**
 * Lo que el turno debe tener por forma de pago, al centavo, contra lo cobrado (`esperado`: `[{ clave, importe }]` en pesos).
 * Lo lee quien puede autorizar la diferencia (el cajero, con el corte a ciegas, no lo ve).
 */
export function problemasDelEsperado(turno, esperado) {
  if (!turno) return ['turno: no se leyó'];
  const leido = esperadoDe(turno);
  const p = [];
  for (const e of esperado ?? []) {
    const real = leido.get(e.clave) ?? 0;
    if (real !== centavosDe(e.importe))
      p.push(`esperado en ${e.clave}: ${textoDeCentavos(real)} (lo cobrado da ${e.importe})`);
  }
  for (const [clave, c] of leido)
    if (c !== 0 && !(esperado ?? []).some((e) => e.clave === clave))
      p.push(`esperado en ${clave}: ${textoDeCentavos(c)} (no se cobró nada en esa forma)`);
  return p;
}

/** La solicitud pendiente de la diferencia del corte, del cajero y por el faltante. Devuelve `{ problemas, id }`. */
export function solicitudDelCorte(solicitudes, { cajero, faltante }) {
  const suyas = (solicitudes ?? []).filter(
    (a) =>
      a.accion === 'pos.corte.autorizar_diferencia' &&
      a.documentoTipo === 'pos.turno' &&
      a.estado === 'pendiente' &&
      a.solicitante?.nombre === cajero,
  );
  if (suyas.length !== 1)
    return {
      problemas: [
        `solicitud de la diferencia del corte: ${suyas.length} pendientes (se esperaba 1)`,
      ],
      id: null,
    };
  const a = suyas[0];
  const problemas = [];
  if (!a.reservada)
    problemas.push('solicitud de la diferencia: no está reservada (corte a ciegas)');
  if (centavosDe(a.valorSolicitado) !== centavosDe(faltante))
    problemas.push(`solicitud de la diferencia: ${a.valorSolicitado} (el faltante es ${faltante})`);
  return { problemas, id: a.id };
}

/**
 * La tabla «Turno cerrado» de la pantalla (`filas`: el texto de cada renglón) contra el corte que se preparó: por forma, lo
 * esperado, lo contado y la diferencia, al centavo.
 */
export function problemasDeLaTablaDelCorte(filas, corte) {
  const p = [];
  for (const f of corte?.formas ?? []) {
    const fila = (filas ?? []).find((t) => String(t).trim().startsWith(f.descripcion));
    if (!fila) {
      p.push(`tabla del corte: falta ${f.descripcion}`);
      continue;
    }
    const cifras = (String(fila).match(/[-\u2212]?\$[\d,]+\.\d{2}/g) ?? []).map(centavosDe);
    const [esperado, contado] = [centavosDe(f.esperado), centavosDe(f.declarado)];
    const debe = [esperado, contado, contado - esperado];
    if (cifras.join(' ') !== debe.join(' '))
      p.push(
        `tabla del corte, ${f.descripcion}: ${cifras.map(textoDeCentavos).join(' / ')} (se esperaba ${debe.map(textoDeCentavos).join(' / ')})`,
      );
  }
  return p;
}

// ——— La API desde el guion ———

/** Cliente mínimo de la API con `fetch` (dentro del contenedor no está `cliente-api.mjs`). */
export function clienteApi({ api, tokenTerminal, fetch: f = globalThis.fetch }) {
  const llamar = async (metodo, ruta, { token, cuerpo } = {}) => {
    const cabeceras = { 'Content-Type': 'application/json', 'X-Dispositivo': tokenTerminal };
    if (token) cabeceras.Authorization = `Bearer ${token}`;
    if (metodo !== 'GET') cabeceras['Idempotency-Key'] = globalThis.crypto.randomUUID();
    const r = await f(api + ruta, {
      method: metodo,
      headers: cabeceras,
      body: cuerpo === undefined ? undefined : JSON.stringify(cuerpo),
    });
    const texto = await r.text();
    let json = null;
    try {
      json = texto ? JSON.parse(texto) : null;
    } catch {
      /* no era JSON */
    }
    return { estado: r.status, cuerpo: json, texto };
  };
  const exigir = async (esperados, metodo, ruta, opciones) => {
    const r = await llamar(metodo, ruta, opciones);
    if (!esperados.includes(r.estado))
      throw new Error(`${metodo} ${ruta} -> ${r.estado}: ${String(r.texto ?? '').slice(0, 300)}`);
    return r.cuerpo;
  };
  return {
    llamar,
    exigir,
    /** Inicia sesión y devuelve el token. Nunca escribe la contraseña en un error. */
    async sesion({ acceso, contrasena }) {
      const r = await llamar('POST', '/core/sesiones', {
        cuerpo: { nombreAcceso: acceso, contrasena },
      });
      if (r.estado !== 200)
        throw new Error(`Inicio de sesión de ${acceso} por la API: ${r.estado}`);
      return r.cuerpo.tokens.tokenAcceso;
    },
  };
}

// ——— Ayudas de pantalla ———

/** Las filas de datos de una `ui-tabla` (las listas de `app-lista-inv`). */
const filas = (zona) => zona.locator('[role=row].fila:not(.encabezado)');

/** Elige una opción de un `ui-selector` por su etiqueta, dentro de `zona`. */
async function elegirEn(zona, p, etiqueta, opcion) {
  await zona.getByRole('combobox', { name: etiqueta, exact: true }).click();
  await p.getByRole('option', { name: opcion, exact: true }).first().click();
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

/** Lanza con los problemas (el paso falla y la captura no se toma). */
function exigirSinProblemas(que, problemas) {
  if (problemas.length) throw new Error(`Manual caja: ${que}: ${problemas.join(' | ')}`);
}

/**
 * Lo que se recorre. `tomar(p, nombre)` captura si la captura está habilitada y devuelve si lo hizo; los pasos se recorren
 * siempre, porque cada uno deja el estado del siguiente (el corte necesita los cobros). `lib` y `api` se pasan desde fuera
 * (en las pruebas, de mentira).
 */
export async function recorrerCaja({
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
  /** Sección > subsección, con clics, y espera a estar en su ruta. */
  const ir = async (p, seccion, subseccion, ruta) => {
    await irA(p, seccion, subseccion);
    await p.waitForURL((u) => rutaCoincide(ruta, u.href));
  };
  /** Lo comprobado por la API antes de una captura queda en `datos.estados` (lo revisa `comprobar`) y, si falla, para. */
  const anotar = (que, problemas) => {
    datos.estados[que] = problemas;
    exigirSinProblemas(que, problemas);
  };
  const P = s.personas;
  const [docEfectivo, docMixto] = s.pendientes;

  const c = (await entrar(navegador, 'cajero', P.cajero)).p;
  const sp = (await entrar(navegador, 'supervisor', P.supervisor)).p;
  // La sesión del supervisor por la API: solo lee y autoriza la diferencia del corte (nunca cobra ni corta).
  const ts = await api.sesion(P.supervisor);
  const leer = (ruta) => api.exigir([200], 'GET', ruta, { token: ts });
  const turnoDelCajero = async () => {
    const abiertos = (await leer('/pos/turnos?estado=abierto&pagina=1&tamano=50')).datos ?? [];
    return abiertos.filter((t) => t.cajero?.nombre === P.cajero.nombre);
  };

  // ——— Abrir el turno (cajero1, sin turno) ———
  await paso('manual caja: abrir el turno', async () => {
    await ir(c, 'Caja', 'Mi turno', '/caja/turno');
    const form = c.locator('app-turno-actual [data-abrir-turno]');
    await form.waitFor();
    await elegirEn(form, c, 'Caja', s.caja.etiqueta);
    await form.getByLabel('Fondo inicial', { exact: true }).fill(s.fondo);
    await tomar(c, '01-abrir-turno');
    await form.locator('[data-abrir]').click();
    await c.locator('app-turno-actual [data-turno-abierto]').waitFor();
    const suyos = await turnoDelCajero();
    anotar(
      'turno abierto',
      problemasDelTurnoAbierto(suyos, {
        cajero: P.cajero.nombre,
        caja: s.caja.clave,
        fondo: s.fondo,
      }),
    );
    datos.turnoId = suyos[0].id;
    await c.locator('app-turno-actual [data-indicador="cobros"]').waitFor();
    await tomar(c, '02-mi-turno');
  });

  // ——— Pendientes de cobro y los dos cobros ———
  await paso('manual caja: pendientes de cobro', async () => {
    await ir(c, 'Caja', 'Pendientes de cobro', '/caja/pendientes');
    const lista = c.locator('app-pendientes');
    for (const d of s.pendientes) await filas(lista).filter({ hasText: d.folio }).first().waitFor();
    const pendientes = (await leer('/pos/pendientes-cobro?pagina=1&tamano=100')).datos ?? [];
    anotar('documentos sin cobrar', problemasDePendientes(pendientes, s.pendientes));
    await tomar(c, '03-pendientes-de-cobro');
  });

  const abrirCobro = async (folio) => {
    await c.getByRole('button', { name: `Cobrar ${folio}`, exact: true }).click();
    const d = c.locator('app-cobro-dialogo');
    await d.locator(`[data-forma="${s.formas.efectivo.clave}"] input`).waitFor();
    return d;
  };
  const terminarCobro = async (d) => {
    await d.locator('[data-cobrar]').click();
    await d.locator('[data-registrado]').waitFor();
    await d.locator('[data-nueva-venta]').click();
    await d.waitFor({ state: 'detached' });
  };

  await paso('manual caja: cobro en efectivo', async () => {
    const d = await abrirCobro(docEfectivo.folio);
    // Sin importe escrito, el botón cobra el total en efectivo exacto (la pista lo dice).
    await d.locator('[data-pista-exacto]').waitFor();
    await d.locator(`[data-forma="${s.formas.electronica.clave}"]`).waitFor();
    await tomar(c, '04-cobrar-formas-de-pago');
    await terminarCobro(d);
  });

  await paso('manual caja: cobro con dos formas de pago', async () => {
    const d = await abrirCobro(docMixto.folio);
    const e = s.formas.electronica;
    const renglon = d.locator(`[data-forma="${e.clave}"]`);
    await renglon.getByLabel(e.descripcion, { exact: true }).fill(s.cobros.mixto.electronica);
    await renglon
      .getByLabel(`Folio de aprobación (${e.descripcion})`, { exact: true })
      .fill(s.folioDeAprobacion);
    // «Poner lo que falta» en efectivo completa el resto: el cobro queda exacto, sin cambio.
    await d
      .getByRole('button', {
        name: `Poner lo que falta en ${s.formas.efectivo.descripcion}`,
        exact: true,
      })
      .click();
    await d.locator('[data-falta]').waitFor({ state: 'detached' });
    await d.locator('[data-error-general]').waitFor({ state: 'detached' });
    await tomar(c, '05-pago-mixto');
    await terminarCobro(d);
  });

  // ——— Retiro: el cajero no tiene el permiso de autorizar retiros (lo comprobó `preparar` por la API) ———
  await paso('manual caja: formulario de retiro', async () => {
    await ir(c, 'Caja', 'Mi turno', '/caja/turno');
    await c.locator('app-turno-actual [data-turno-abierto]').waitFor();
    await c.locator('app-turno-actual [data-movimiento]').click();
    const m = c.locator('app-movimiento-dialogo');
    // «Retiro» es el tipo con que abre el formulario; sin el permiso, el aviso lo dice y «Registrar» queda apagado.
    await m.locator('[data-sin-permiso-de-retiro]').waitFor();
    await m.getByLabel('Importe', { exact: true }).fill(s.retiro.importe);
    await elegirEn(m, c, 'Motivo', s.retiro.motivo);
    await m.getByLabel('Observaciones (opcional)', { exact: true }).fill(s.retiro.observaciones);
    await tomar(c, '06-retiro-autorizacion');
    await m.getByRole('button', { name: 'Cancelar', exact: true }).click();
    await descartarSiPregunta(c);
    await m.waitFor({ state: 'detached' });
  });

  // ——— Corte con faltante: pide autorización, el supervisor la da y el cajero cierra con los mismos datos ———
  await paso('manual caja: corte con diferencia', async () => {
    await c.locator('app-turno-actual [data-corte]').click();
    const k = c.locator('app-corte-dialogo');
    await k.locator('[data-declaracion]').waitFor();
    for (const f of s.corte.formas)
      await k.getByLabel(`Contado en ${f.descripcion}`, { exact: true }).fill(f.declaradoTexto);
    // Lo que el turno debe tener, al centavo contra lo cobrado, antes de fotografiar lo contado.
    const abierto = await leer(`/pos/turnos/${datos.turnoId}`);
    anotar(
      'esperado del turno',
      problemasDelEsperado(
        abierto,
        s.corte.formas.map((f) => ({ clave: f.clave, importe: f.esperado })),
      ),
    );
    await tomar(c, '07-corte');

    // El 428 de la diferencia lo atiende el diálogo de autorización: reservada, porque el cajero no puede autorizarla.
    await k.locator('[data-cerrar-turno]').click();
    const a = c.locator('app-dialogo-autorizacion');
    await a.locator('[data-reservada]').waitFor();
    const pendientes = (await leer('/core/autorizaciones?estado=pendiente&pagina=1&tamano=50'))
      .datos;
    const solicitud = solicitudDelCorte(pendientes, {
      cajero: P.cajero.nombre,
      faltante: s.corte.faltante,
    });
    anotar('corte con diferencia', solicitud.problemas);
    await tomar(c, '08-corte-diferencia');
    await a.locator('[data-pendiente]').click();
    await a.waitFor({ state: 'detached' });
    await k.locator('[data-corte-pendiente]').waitFor();

    await api.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud.id}/aprobar`, {
      token: ts,
      cuerpo: { motivo: s.motivoDeLaAutorizacion },
    });
    await k.locator('[data-cerrar-turno]').click();
    await k.locator('[data-corte-cerrado]').waitFor();
    datos.tablaDelCorte = await k.locator('[data-corte-cerrado] tbody tr').allInnerTexts();
    anotar('tabla del corte', problemasDeLaTablaDelCorte(datos.tablaDelCorte, s.corte));
    await k.locator('[data-cerrar-corte]').click();
    await k.waitFor({ state: 'detached' });
    await c.locator('app-turno-actual [data-abrir-turno]').waitFor();
  });

  // ——— Turnos y Cajas (supervisor: ve los turnos de la sucursal y administra las cajas) ———
  await paso('manual caja: turnos', async () => {
    await ir(sp, 'Caja', 'Turnos', '/caja/turnos');
    await filas(sp.locator('app-turnos'))
      .filter({ hasText: P.cajero.nombre })
      .filter({ hasText: 'Cerrado' })
      .first()
      .waitFor();
    await tomar(sp, '09-turnos');
  });

  await paso('manual caja: cajas', async () => {
    await ir(sp, 'Caja', 'Cajas', '/caja/cajas');
    await filas(sp.locator('app-cajas'))
      .filter({ hasText: s.cajaInactiva.nombre })
      .filter({ hasText: 'Inactiva' })
      .first()
      .waitFor();
    await tomar(sp, '10-cajas');
  });
}

export async function recorrer({ navegador, siembra, datos }) {
  const lib = await import('./lib.mjs');
  await recorrerCaja({ navegador, siembra, datos, lib });
}
