// Capítulo de INVENTARIOS del recorrido «manual» (IT-1297; DEC-345): capturas de `docs/manual-usuario/existencias/` y
// `docs/manual-usuario/conteos-y-ajustes/`. Se pide con `recorrido.mjs manual --capitulo inventarios`. El guion está en
// `navegador/manual-inventarios.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: «Almacén principal» y «Bodega trasera», 24 productos con
// existencia inicial, tres umbrales —dos por debajo del punto de reorden—, ventas del día) y agrega por la API, con datos
// inventados, solo lo que piden los estados de la ficha: ubicaciones del almacén principal; un negativo pendiente; una
// reserva abierta (la deja una orden de Taller con presupuesto autorizado: `sembrarReserva`); un ajuste
// ya solicitado (y otro autorizado, para que la lista no tenga una sola fila); traspasos solicitado, autorizado, enviado y
// recibido con faltante; dos productos de la bodega sin movimiento (la API no admite fechas pasadas: su entrada se fecha
// 120 días atrás en la base, como `cotizaciones.mjs`); una verificación de saldos; el conteo abierto del almacén principal;
// y el archivo `existencia-inicial-sucursal-centro.csv` (bueno y con una fila con error), que el guion sube y solo simula.
// Antes de entregar al guion comprueba cada estado por la API (AC-1297-3): si alguno no se alcanzó, falla.
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual` (`entornoDesechable`);
// este capítulo la repite antes de tocar la API, por si se llama solo.
import { randomUUID } from 'node:crypto';
import { comprueba, igual, sql as sqlDelEntorno, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  PENDIENTES_DE_SIEMBRA,
  capturasHabilitadas,
} from './navegador/manual-inventarios.mjs';

/** Textos que siembra este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  archivo: 'existencia-inicial-sucursal-centro.csv',
  ubicaciones: Object.freeze([
    { clave: 'Z01', nombre: 'Zona de mostrador', nivel: 'zona', padre: null },
    { clave: 'P01', nombre: 'Pasillo de filtros', nivel: 'pasillo', padre: 'Z01' },
    { clave: 'P02', nombre: 'Pasillo de frenos', nivel: 'pasillo', padre: 'Z01' },
    { clave: 'A01', nombre: 'Anaquel de bujías', nivel: 'anaquel', padre: 'P01' },
  ]),
  observacionDelAjuste: 'Pieza con empaque roto en el anaquel',
  observacionDelAjusteAutorizado: 'Piezas encontradas en la bodega de recepción',
  motivoDelTraspaso: 'Surtir la bodega trasera',
  motivoDelCierre: 'Faltaron dos piezas al recibir',
  autorizacion: 'Revisado por la gerencia',
  // La orden de Taller cuyo presupuesto autorizado deja la reserva abierta (`03-reservas-lista`).
  taller: Object.freeze({
    tipoUnidad: { clave: 'TRC', nombre: 'Tractocamión', medidaUso: 'kilometros' },
    unidad: { identificador: 'ECO-214', descripcion: 'Tractocamión blanco de cinco ejes' },
    motivoIngreso: 'Juego en la dirección al dar vuelta',
    sinAceptacion: 'El cliente dejó la unidad y autorizó la recepción por teléfono',
    autorizo: 'Rogelio Medina Ortiz',
    observaciones: 'Autorizó por teléfono el cambio de las dos terminales',
  }),
});

/** Días del filtro de «Sin movimiento» y cuántos días atrás se fecha la entrada de esos productos. */
export const DIAS_SIN_MOVIMIENTO = 90;
export const DIAS_ATRAS = 120;

/** Umbrales que se escriben en el formulario «Definir umbrales» (no se guardan). */
export const UMBRAL_DEL_FORMULARIO = Object.freeze({ minimo: 4, puntoReorden: 8, maximo: 20 });

/**
 * Qué producto del plan (`planDeSiembra().productos`, por índice) sirve a cada estado. Los índices múltiplos de 3 tienen
 * existencia también en la bodega; el 3 tiene solo 2 piezas en el principal (el negativo); 1 y 5 están por debajo de su
 * punto de reorden (resurtido); los de la existencia inicial no tienen movimientos en la bodega.
 */
export const USO = Object.freeze({
  negativo: 3,
  kardex: 6,
  traspasoConDiferencia: 6,
  traspasoEnviado: 9,
  traspasoSolicitado: 18,
  traspasoAutorizado: 21,
  traspasoNuevo: 12,
  ajusteSolicitado: 12,
  ajusteAutorizado: 15,
  ajuste: 2,
  umbral: 12,
  sinMovimiento: [12, 15],
  apertura: [1, 2, 4],
  conError: 5,
  reserva: 16,
  clienteDeTaller: 9,
});

/** Cantidades de los documentos sembrados (piezas enteras). */
export const CANTIDADES = Object.freeze({
  negativo: 3, // de más sobre la existencia: el negativo pendiente
  traspasoSolicitado: 3,
  traspasoAutorizado: 4,
  traspasoEnviado: 5,
  traspasoConDiferencia: 6,
  recibidoConDiferencia: 4,
  ajusteSolicitado: 1,
  ajusteAutorizado: 2,
  reserva: 2, // piezas de la refacción del presupuesto de Taller (todas en existencia: la reserva no queda parcial)
});

/** Si esta corrida siembra la reserva: solo cuando la captura que la usa está habilitada. */
export const conReserva = (pendientes = PENDIENTES_DE_SIEMBRA) =>
  capturasHabilitadas({ pendientes }).some((x) => x.requiere === 'reserva');

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual inventarios');

// ——— Archivo de existencia inicial ———

/** Las dos versiones del archivo: tres filas buenas, y las mismas más una con cantidad negativa (la fila con error). */
export function archivosDeApertura(plan) {
  const fila = (p, cantidad) => `${p.codigo},${cantidad},${p.costo}`;
  const buenas = USO.apertura.map((i, k) => fila(plan.productos[i], 4 + k * 2));
  const encabezado = 'codigo,cantidad,costo_unitario';
  return {
    nombre: TEXTOS.archivo,
    bueno: [encabezado, ...buenas].join('\n') + '\n',
    conError: [encabezado, ...buenas, fila(plan.productos[USO.conError], -2)].join('\n') + '\n',
  };
}

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1297-1). */
export function textosDelCapitulo(plan = planDeSiembra()) {
  return textosDelPlan({ TEXTOS, archivo: archivosDeApertura(plan), UMBRAL_DEL_FORMULARIO });
}

// ——— Comprobación de estados por la API (AC-1297-3) ———

/**
 * Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); devuelve la lista de problemas
 * (vacía: todo alcanzado). Con `daga` incluye el conteo cerrado de la captura †; con `reserva`, la orden de Taller con su
 * presupuesto autorizado y la reserva activa que dejó.
 */
export function verificarEstados(l, { daga = false, reserva = false } = {}) {
  const p = [];
  const es = (que, real, esperado) => {
    if (real !== esperado) p.push(`${que}: ${real ?? 'sin leer'} (se esperaba ${esperado})`);
  };
  es('conteo del almacén principal', l.conteoAbierto?.estado, 'abierto');
  if (daga) {
    es('conteo de la bodega', l.conteoCerrado?.estado, 'cerrado');
    if (!(l.conteoCerrado?.conDiferencia > 0)) p.push('el conteo de la bodega no tiene diferencia');
  }
  es('ajuste solicitado', l.ajusteSolicitado?.estado, 'solicitado');
  es('ajuste autorizado', l.ajusteAutorizado?.estado, 'autorizado');
  es('traspaso solicitado', l.traspasos?.solicitado?.estado, 'solicitado');
  es('traspaso autorizado', l.traspasos?.autorizado?.estado, 'autorizado');
  es('traspaso enviado', l.traspasos?.enviado?.estado, 'enviado');
  es('traspaso con diferencia', l.traspasos?.conDiferencia?.estado, 'recibidoParcial');
  if (!(l.traspasos?.conDiferencia?.faltante > 0))
    p.push('el traspaso con diferencia no tiene faltante');
  if (!(l.resurtidoConSugerida > 0))
    p.push('resurtido: ningún producto con cantidad sugerida en el almacén principal');
  if (!(l.negativosPendientes > 0)) p.push('negativos: ninguno pendiente');
  if (!(l.sinMovimiento >= USO.sinMovimiento.length))
    p.push(`sin movimiento: ${l.sinMovimiento ?? 0} productos en la bodega`);
  if (!(l.ubicaciones >= TEXTOS.ubicaciones.length))
    p.push(`ubicaciones: ${l.ubicaciones ?? 0} en el almacén principal`);
  if (!(l.umbrales >= 3)) p.push(`mínimos y máximos: ${l.umbrales ?? 0} en el almacén principal`);
  if (!l.verificacion) p.push('verificación de saldos: ninguna hecha');
  if (reserva) {
    es('orden de Taller', l.ordenDeTaller?.presupuesto, 'autorizado');
    if (!(l.reservasAbiertas > 0))
      p.push('reservas: ninguna activa de Taller en el almacén principal');
  }
  return p;
}

const lineasDe = (x) => x?.lineas ?? [];
const faltanteDe = (t) =>
  lineasDe(t).reduce(
    (suma, l) =>
      suma +
      Math.max(
        0,
        Number(l.cantidadEnviada) - Number(l.cantidadRecibida) - Number(l.cantidadDanada ?? 0),
      ),
    0,
  );

/** Lee por la API (con el administrador) lo que `verificarEstados` revisa. */
export async function leerEstados(c, t, ids) {
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: t });
  const traspaso = async (id) => {
    const x = await get(`/inv/traspasos/${id}`);
    return { estado: x.estado, faltante: faltanteDe(x) };
  };
  const l = {
    conteoAbierto: {
      estado: (await get(`/inv/conteos/${ids.conteoAbierto}?pagina=1&tamano=1`)).estado,
    },
    ajusteSolicitado: { estado: (await get(`/inv/ajustes/${ids.ajusteSolicitado}`)).estado },
    ajusteAutorizado: { estado: (await get(`/inv/ajustes/${ids.ajusteAutorizado}`)).estado },
    traspasos: {},
  };
  for (const [k, id] of Object.entries(ids.traspasos)) l.traspasos[k] = await traspaso(id);
  if (ids.conteoCerrado) {
    const x = await get(`/inv/conteos/${ids.conteoCerrado}?pagina=1&tamano=100`);
    l.conteoCerrado = {
      estado: x.estado,
      conDiferencia: lineasDe(x).filter((y) => Number(y.diferencia ?? 0) !== 0).length,
    };
  }
  const { principal, bodega } = ids.almacenes;
  l.resurtidoConSugerida = (
    (await get(`/inv/resurtido?almacenId=${principal}&pagina=1&tamano=100`)).datos ?? []
  ).filter((x) => Number(x.cantidadSugerida ?? 0) > 0).length;
  l.negativosPendientes = (
    (await get(`/inv/negativos?estado=pendiente&pagina=1&tamano=100`)).datos ?? []
  ).length;
  l.sinMovimiento = (
    (
      await get(
        `/inv/sin-movimiento?dias=${DIAS_SIN_MOVIMIENTO}&almacenId=${bodega}&pagina=1&tamano=100`,
      )
    ).datos ?? []
  ).length;
  l.ubicaciones = (
    (await get(`/inv/ubicaciones?almacenId=${principal}&pagina=1&tamano=100`)).datos ?? []
  ).length;
  l.umbrales = (
    (await get(`/inv/productos-almacen?almacenId=${principal}&pagina=1&tamano=100`)).datos ?? []
  ).length;
  l.verificacion = Boolean(await get('/inv/verificaciones/ultima'));
  if (ids.ordenDeTaller) {
    const { orden, version } = ids.ordenDeTaller;
    l.ordenDeTaller = {
      presupuesto: (await get(`/tal/ordenes/${orden}/presupuestos/${version}`)).estado,
    };
    l.reservasAbiertas = (
      (
        await get(
          `/inv/reservas?estado=activa&almacenId=${principal}&origenTipo=${ORIGEN_DE_RESERVA}&pagina=1&tamano=100`,
        )
      ).datos ?? []
    ).filter((x) => Number(x.pendiente ?? 0) > 0).length;
  }
  return l;
}

// ——— Siembra del capítulo ———

/** El origen con que Taller reserva en INV cada refacción autorizada (`EsperaDeRefacciones.OrigenDeReserva`). */
export const ORIGEN_DE_RESERVA = 'tal.orden_linea';

/**
 * La reserva abierta: Taller es el único que llama `IReservas.ReservarAsync` de INV (ni la venta ni la cotización reservan).
 * Por la API y con el administrador: vigencia del presupuesto, tipo de unidad y unidad de un cliente de la siembra común,
 * orden abierta (sin firma de aceptación, con su motivo), presupuesto con una refacción del almacén principal, enviado y
 * autorizado por teléfono; al autorizarlo, Taller reserva la refacción. Devuelve la orden, su folio y la versión autorizada.
 */
export async function sembrarReserva(
  c,
  t,
  { cliente, conceptoId, almacenId, cantidad, ids = randomUUID },
) {
  const T = TEXTOS.taller;
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: t });
  await c.exigir([200, 201], 'PUT', '/core/parametros/tal.presupuesto_vigencia_dias', {
    token: t,
    cuerpo: { nivel: 'empresa', valor: '15' },
  });
  const tipo = await c.exigir([201], 'POST', '/ter/tipos-unidad', {
    token: t,
    cuerpo: { ...T.tipoUnidad },
  });
  const unidad = await c.exigir([201], 'POST', '/ter/unidades', {
    token: t,
    cuerpo: { tipoUnidadId: tipo.id, ...T.unidad, propietarioId: cliente },
  });
  const orden = await c.exigir([200, 201], 'POST', '/tal/ordenes', {
    token: t,
    cuerpo: {
      ordenId: ids(),
      clienteId: cliente,
      unidadId: unidad.id,
      motivoIngreso: T.motivoIngreso,
    },
  });
  const ruta = `/tal/ordenes/${orden.id}`;
  const version = async () => (await get(ruta)).version;
  await c.exigir([200, 201], 'POST', `${ruta}/recepcion/aceptacion`, {
    token: t,
    cuerpo: { sinAceptacionMotivo: T.sinAceptacion, version: await version() },
  });
  const borrador = await c.exigir([200, 201], 'POST', `${ruta}/presupuestos`, {
    token: t,
    cuerpo: { presupuestoId: ids(), esComplementario: false, version: await version() },
  });
  const lineaId = ids();
  const conLinea = await c.exigir([200, 201], 'POST', `${ruta}/lineas`, {
    token: t,
    cuerpo: {
      lineaId,
      tipo: 'refaccion',
      conceptoId,
      cantidad,
      almacenId,
      version: await version(),
    },
  });
  if (conLinea.total == null) throw new Error('Taller: el presupuesto no trae su total');
  await conAutorizaciones(
    c,
    t,
    `${ruta}/presupuestos/${borrador.version}/enviar`,
    t,
    { totalEsperado: conLinea.total, version: await version() },
    [200, 201],
  );
  const enviado = await get(`${ruta}/presupuestos/${borrador.version}`);
  await c.exigir([200, 201], 'POST', `${ruta}/autorizaciones`, {
    token: t,
    cuerpo: {
      autorizacionId: ids(),
      presupuestoVersion: borrador.version,
      presupuestoHuella: enviado.huella,
      resultado: 'total',
      lineasAutorizadas: (enviado.lineas ?? []).map((l) => l.id),
      lineasRechazadas: [],
      autorizo: T.autorizo,
      medio: 'telefono',
      observaciones: T.observaciones,
      version: await version(),
    },
  });
  return { orden: orden.id, folio: orden.folio, version: borrador.version };
}

/** Una escritura que puede pedir autorización (428, una o dos veces): la aprueba el administrador y se repite. */
async function conAutorizaciones(c, admin, ruta, token, cuerpo, esperados) {
  const clave = randomUUID();
  let actual = cuerpo;
  for (let i = 0; i < 3; i++) {
    const r = await c.llamar('POST', ruta, { token, cuerpo: actual, clave });
    if (r.estado !== 428) {
      if (!esperados.includes(r.estado))
        throw new Error(`POST ${ruta} -> ${r.estado}: ${String(r.texto ?? '').slice(0, 400)}`);
      return r.cuerpo;
    }
    const solicitud = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud}/aprobar`, {
      token: admin,
      cuerpo: { motivo: TEXTOS.autorizacion },
    });
    actual = { ...cuerpo, autorizacionId: solicitud };
  }
  throw new Error(`POST ${ruta}: siguió pidiendo autorización`);
}

/** Enciende o apaga un parámetro lógico de la sucursal (con la versión vigente, como el generador del historial). */
async function parametroDeSucursal(c, t, codigo, valor) {
  const todos =
    (await c.exigir([200], 'GET', '/core/parametros?tamano=200', { token: t })).datos ?? [];
  const fila = todos.find((x) => x.codigo === codigo);
  const vigente = (fila?.valores ?? []).find((v) => v.nivel === 'sucursal');
  await c.exigir([200, 201], 'PUT', `/core/parametros/${codigo}`, {
    token: t,
    cuerpo: { nivel: 'sucursal', valor, version: vigente?.version ?? null },
  });
}

/** El conteo cerrado de la bodega solo se siembra si la captura † que lo usa tiene visto bueno. */
export const conConteoCerrado = (aprobadas = DAGA_CON_VISTO_BUENO) =>
  aprobadas.includes('04-conteo-diferencias');

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export async function preparar(c, s, { estado, plan = planDeSiembra(), sql = sqlDelEntorno } = {}) {
  exigirEntornoDesechable(estado);
  const daga = conConteoCerrado();
  const reserva = conReserva();
  const t = s.admin;
  const producto = (i) => s.productos[plan.productos[i].codigo];
  const almacen = (clave) => {
    const a = plan.almacenes.find((x) => x.clave === clave);
    return { id: s.almacenes[clave], nombre: a.nombre, etiqueta: `${a.clave} · ${a.nombre}` };
  };
  const principal = almacen('PRINCIPAL');
  const bodega = almacen('BODEGA');
  const { almacenista1: almacenista, supervisor1: supervisor } = s.usuarios;
  const sesion = async (u) => (await c.iniciarSesion(u.acceso, u.contrasena)).token;
  const ta = await sesion(almacenista);
  const ts = await sesion(supervisor);
  const motivo = (clave) => {
    const m = plan.motivos.find((x) => x.clave === clave);
    if (!m || !s.motivos[clave]) throw new Error(`Falta el motivo ${clave} de la siembra común`);
    return { id: s.motivos[clave], descripcion: m.descripcion };
  };

  // 1. Ubicaciones del almacén principal.
  const ubicaciones = {};
  for (const u of TEXTOS.ubicaciones)
    ubicaciones[u.clave] = (
      await c.exigir([200, 201], 'POST', '/inv/ubicaciones', {
        token: t,
        cuerpo: {
          almacenId: principal.id,
          nivel: u.nivel,
          clave: u.clave,
          nombre: u.nombre,
          ...(u.padre ? { padreId: ubicaciones[u.padre] } : {}),
        },
      })
    ).id;

  // 2. Un negativo pendiente: con el parámetro encendido, una merma de más que el administrador autoriza; se vuelve a apagar.
  await parametroDeSucursal(c, t, 'inv.negativo_permitido', true);
  try {
    const p = plan.productos[USO.negativo];
    await conAutorizaciones(
      c,
      t,
      '/inv/movimientos',
      ts,
      {
        tipo: 'salida_merma',
        conceptoId: producto(USO.negativo).id,
        almacenId: principal.id,
        cantidad: p.principal + CANTIDADES.negativo,
        motivoId: motivo('MER').id,
        observaciones: TEXTOS.observacionDelAjuste,
      },
      [200, 201],
    );
  } finally {
    await parametroDeSucursal(c, t, 'inv.negativo_permitido', false);
  }

  // 3. Ajustes: uno solicitado por el almacenista y otro ya autorizado por el supervisor.
  const ajuste = (i, sentido, cantidad, observaciones, claveMotivo) =>
    c.exigir([201], 'POST', '/inv/ajustes', {
      token: ta,
      cuerpo: {
        clase: claveMotivo === 'MER' ? 'merma' : 'ajuste',
        almacenId: principal.id,
        motivoId: motivo(claveMotivo).id,
        observaciones,
        lineas: [{ conceptoId: producto(i).id, sentido, cantidad }],
      },
    });
  const ajusteAutorizado = await ajuste(
    USO.ajusteAutorizado,
    1,
    CANTIDADES.ajusteAutorizado,
    TEXTOS.observacionDelAjusteAutorizado,
    'AJU',
  );
  await conAutorizaciones(
    c,
    t,
    `/inv/ajustes/${ajusteAutorizado.id}/autorizar`,
    ts,
    { motivo: TEXTOS.autorizacion, version: ajusteAutorizado.version },
    [200, 201],
  );
  const ajusteSolicitado = await ajuste(
    USO.ajusteSolicitado,
    -1,
    CANTIDADES.ajusteSolicitado,
    TEXTOS.observacionDelAjuste,
    'MER',
  );

  // 4. Traspasos del principal a la bodega: solicitado, autorizado, enviado y recibido con faltante.
  const leerTraspaso = (id) => c.exigir([200], 'GET', `/inv/traspasos/${id}`, { token: t });
  const accion = async (id, nombre, token, extra = {}) => {
    const x = await leerTraspaso(id);
    return c.exigir([200, 201], 'POST', `/inv/traspasos/${id}/${nombre}`, {
      token,
      cuerpo: { ...(typeof extra === 'function' ? extra(x) : extra), version: x.version },
    });
  };
  const traspaso = async (i, cantidad, hasta) => {
    const alta = await c.exigir([201], 'POST', '/inv/traspasos', {
      token: ta,
      cuerpo: {
        almacenOrigenId: principal.id,
        almacenDestinoId: bodega.id,
        motivo: TEXTOS.motivoDelTraspaso,
        lineas: [{ conceptoId: producto(i).id, cantidad }],
      },
    });
    const pasos = ['autorizar', 'enviar', 'recibir'];
    for (const paso of pasos.slice(0, pasos.indexOf(hasta) + 1)) {
      if (paso === 'autorizar') await accion(alta.id, 'autorizar', ts);
      if (paso === 'enviar') await accion(alta.id, 'enviar', ta);
      if (paso === 'recibir')
        await accion(alta.id, 'recibir', ta, (x) => ({
          lineas: lineasDe(x).map((l) => ({
            lineaId: l.id,
            cantidadRecibida: CANTIDADES.recibidoConDiferencia,
          })),
        }));
    }
    return { id: alta.id, folio: (await leerTraspaso(alta.id)).folio };
  };
  const traspasos = {
    solicitado: await traspaso(USO.traspasoSolicitado, CANTIDADES.traspasoSolicitado, null),
    autorizado: await traspaso(USO.traspasoAutorizado, CANTIDADES.traspasoAutorizado, 'autorizar'),
    enviado: await traspaso(USO.traspasoEnviado, CANTIDADES.traspasoEnviado, 'enviar'),
    conDiferencia: await traspaso(
      USO.traspasoConDiferencia,
      CANTIDADES.traspasoConDiferencia,
      'recibir',
    ),
  };

  // 5. Sin movimiento: la única entrada en la bodega de dos productos se fecha 120 días atrás (la API no admite fechas pasadas).
  const sinMovimiento = USO.sinMovimiento.map((i) => producto(i).id);
  for (const id of [bodega.id, ...sinMovimiento])
    if (!UUID.test(String(id))) throw new Error(`Identificador inesperado: ${id}`);
  sql(
    `UPDATE inv_movimiento SET creado_en = DATE_SUB(creado_en, INTERVAL ${DIAS_ATRAS} DAY) ` +
      `WHERE almacen_id = UUID_TO_BIN('${bodega.id}') AND concepto_id IN (${sinMovimiento
        .map((id) => `UUID_TO_BIN('${id}')`)
        .join(', ')})`,
  );

  // 6. † (solo con visto bueno): un conteo de la bodega contado con una pieza de menos y cerrado.
  let conteoCerrado = null;
  if (daga) {
    const abierto = await c.exigir([201], 'POST', '/inv/conteos', {
      token: ta,
      cuerpo: { almacenId: bodega.id, tipo: 'completo' },
    });
    const saldos =
      (
        await c.exigir([200], 'GET', `/inv/saldos?almacenId=${bodega.id}&pagina=1&tamano=100`, {
          token: t,
        })
      ).datos ?? [];
    const existencia = new Map(saldos.map((x) => [x.conceptoId, Number(x.existencia)]));
    const leido = await c.exigir([200], 'GET', `/inv/conteos/${abierto.id}?pagina=1&tamano=100`, {
      token: ta,
    });
    const lineas = lineasDe(leido).map((l, k) => ({
      conceptoId: l.conceptoId,
      cantidad: Math.max(0, (existencia.get(l.conceptoId) ?? 0) - (k === 0 ? 1 : 0)),
    }));
    const capturado = await c.exigir([200, 201], 'POST', `/inv/conteos/${abierto.id}/capturar`, {
      token: ta,
      cuerpo: { lineas, version: leido.version },
    });
    await c.exigir([200, 201], 'POST', `/inv/conteos/${abierto.id}/cerrar`, {
      token: ta,
      cuerpo: { version: capturado.version },
    });
    conteoCerrado = { id: abierto.id, folio: abierto.folio };
  }

  // 7. La reserva abierta: una orden de Taller con presupuesto autorizado reserva una refacción del almacén principal.
  let ordenDeTaller = null;
  if (reserva) {
    const cliente = s.clientes?.find((x) => x.nombre === plan.clientes[USO.clienteDeTaller].nombre);
    if (!cliente) throw new Error('Falta el cliente de Taller en la siembra común');
    ordenDeTaller = await sembrarReserva(c, t, {
      cliente: cliente.id,
      conceptoId: producto(USO.reserva).id,
      almacenId: principal.id,
      cantidad: CANTIDADES.reserva,
    });
  }

  // 8. Verificación de saldos (la pantalla muestra la última) y, al final, el conteo abierto del almacén principal.
  await c.exigir([200, 201, 202], 'POST', '/inv/verificaciones', { token: t });
  const conteo = await c.exigir([201], 'POST', '/inv/conteos', {
    token: ta,
    cuerpo: { almacenId: principal.id, tipo: 'completo' },
  });

  // AC-1297-3: cada estado, por la API, antes de fotografiar.
  const ids = {
    conteoAbierto: conteo.id,
    conteoCerrado: conteoCerrado?.id ?? null,
    ajusteSolicitado: ajusteSolicitado.id,
    ajusteAutorizado: ajusteAutorizado.id,
    traspasos: Object.fromEntries(Object.entries(traspasos).map(([k, x]) => [k, x.id])),
    almacenes: { principal: principal.id, bodega: bodega.id },
    ordenDeTaller,
  };
  const estados = await leerEstados(c, t, ids);
  const problemas = verificarEstados(estados, { daga, reserva });
  if (problemas.length)
    throw new Error('Manual inventarios: estados no alcanzados: ' + problemas.join(' | '));

  const datosDe = (i) => ({ codigo: producto(i).codigo, nombre: producto(i).nombre });
  return {
    supervisor: { acceso: supervisor.acceso, contrasena: supervisor.contrasena },
    almacenista: { acceso: almacenista.acceso, contrasena: almacenista.contrasena },
    almacenes: { principal, bodega },
    productos: {
      kardex: datosDe(USO.kardex),
      negativo: datosDe(USO.negativo),
      umbral: datosDe(USO.umbral),
      ajuste: datosDe(USO.ajuste),
      traspasoNuevo: datosDe(USO.traspasoNuevo),
      reserva: datosDe(USO.reserva),
    },
    umbral: { ...UMBRAL_DEL_FORMULARIO },
    diasSinMovimiento: DIAS_SIN_MOVIMIENTO,
    motivoDelAjuste: motivo('AJU').descripcion,
    motivoDelCierre: TEXTOS.motivoDelCierre,
    folios: {
      conteoAbierto: conteo.folio,
      conteoCerrado: conteoCerrado?.folio ?? null,
      ajusteSolicitado: ajusteSolicitado.folio,
      traspasoSolicitado: traspasos.solicitado.folio,
      traspasoAutorizado: traspasos.autorizado.folio,
      traspasoEnviado: traspasos.enviado.folio,
      traspasoConDiferencia: traspasos.conDiferencia.folio,
      ordenDeTaller: ordenDeTaller?.folio ?? null,
    },
    csv: archivosDeApertura(plan),
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const f = extra.folios ?? {};
  const p = extra.productos ?? {};
  const { principal, bodega } = extra.almacenes ?? {};
  return {
    '01-existencias-lista': ['Existencias', principal?.nombre],
    '02-existencias-kardex': [p.kardex?.nombre, 'Existencia'],
    '03-reservas-lista': ['Reservas', p.reserva?.nombre, ORIGEN_DE_RESERVA],
    '04-negativos-lista': ['Negativos pendientes', p.negativo?.nombre, 'Pendiente'],
    '05-existencia-inicial-simulada': ['Resultado de la simulación', '0 con error'],
    '06-existencia-inicial-errores': ['Resultado de la simulación', '1 con error'],
    '07-minimos-lista': ['Mínimos y máximos'],
    '08-minimos-definir': ['Punto de reorden', p.umbral?.nombre],
    '09-resurtido-lista': ['Resurtido', 'Cantidad sugerida'],
    '10-sin-movimiento-lista': ['Sin movimiento', bodega?.nombre],
    '11-valuacion': ['Valuación', 'Valor total'],
    '12-almacenes-lista': [principal?.nombre, bodega?.nombre],
    '13-almacen-ubicaciones': ['Nueva ubicación', TEXTOS.ubicaciones[0].nombre],
    '14-verificacion-saldos': ['Verificación de saldos'],
    '01-conteos-lista': ['Conteos', f.conteoAbierto],
    '02-conteo-abrir': ['Abrir conteo', 'Tipo de conteo'],
    '03-conteo-captura-ciega': ['a ciegas', f.conteoAbierto],
    '04-conteo-diferencias': ['Existencia al abrir', 'Movimientos hasta la captura', 'Diferencia'],
    '05-ajustes-lista': ['Ajustes y mermas', f.ajusteSolicitado],
    '06-ajuste-solicitar': ['Solicitar ajuste', p.ajuste?.nombre],
    '07-ajuste-autorizar': [f.ajusteSolicitado, 'Autorizar'],
    '08-traspasos-lista': ['Traspasos', f.traspasoSolicitado, f.traspasoConDiferencia],
    '09-traspaso-solicitar': ['Solicitar traspaso', p.traspasoNuevo?.nombre],
    '10-traspaso-enviar': ['Enviar ahora', f.traspasoAutorizado],
    '11-traspaso-recibir': ['Recibida ahora', 'Dañada ahora', f.traspasoEnviado],
    '12-traspaso-diferencia': ['Cerrar traspaso', 'Motivo', f.traspasoConDiferencia],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1297-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta (el guion las toma por persona,
  // no en el orden de la ficha: se comparan ordenadas).
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual inventarios: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  comprueba(
    'Manual inventarios: ninguna captura † sin visto bueno',
    capturas.every(
      (x) =>
        !CAPTURAS.find((y) => y.nombre === x.nombre)?.daga ||
        DAGA_CON_VISTO_BUENO.includes(x.nombre),
    ),
    todo(capturas.map((x) => x.nombre)),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual inventarios · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1297-3: los estados que se leyeron por la API antes de fotografiar.
  igual(
    'Manual inventarios: estados alcanzados antes de fotografiar',
    todo(
      verificarEstados(extra.estados ?? {}, { daga: conConteoCerrado(), reserva: conReserva() }),
    ),
    todo([]),
  );
}
