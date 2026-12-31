// Capítulo de CLIENTES del recorrido «manual» (IT-1311; DEC-345): capturas de `docs/manual-usuario/clientes/` y
// `docs/manual-usuario/seguimiento/`. Se pide con `recorrido.mjs manual --capitulo clientes`. El guion está en
// `navegador/manual-clientes.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: 15 clientes con RFC de dígito incorrecto y teléfono inventado,
// 4 proveedores, 24 productos, `supervisor1` con el rol de Administrador de empresa, la copia «Vendedor de Sucursal Centro» del
// rol Vendedor, cotizaciones del día) y agrega por la API, con datos inventados, solo lo que piden los estados de los dos
// capítulos:
//   - clientes: las clasificaciones de clientes (las del generador) puestas en cuatro clientes; tres tipos de unidad (ninguno
//     con la clave ni el nombre del que siembra el capítulo de Inventarios) y tres unidades de dos clientes; y tres documentos
//     a crédito con unidad para «Consumos por unidad» (a crédito: no entran en los pendientes de cobro de Caja);
//   - seguimiento: una persona más, `vendedor2`, con la copia del rol Vendedor, de quien son las tareas, las cotizaciones por
//     seguir, los prospectos y las oportunidades (así el número de pendientes junto a «Seguimiento» solo aparece en sus
//     capturas y no en las de `vendedor1`, `supervisor1` ni los cajeros de los demás capítulos); las seis etapas del embudo
//     del generador; tres segmentos; una tarea del supervisor para la vista de Equipo.
// La API no admite fechas pasadas: la tarea vencida se fecha atrás en la base y la cotización por vencer se fecha a mañana
// (como `crm.mjs` y el capítulo de Ventas). Ningún documento lleva los productos de las reglas de descuento del capítulo de
// Ventas (22 y 23) ni 12 piezas o más de una línea (la regla por volumen). Antes de entregar al guion comprueba cada estado por
// la API (AC-1311-3): si alguno no se alcanzó, falla.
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
import { planDeSiembra, telefonoInventado, textosDelPlan } from './sembrar-manual.mjs';
import { usuarioConClave } from './sembrar.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  capturasHabilitadas,
} from './navegador/manual-clientes.mjs';

/** Qué cliente del plan (`planDeSiembra().clientes`, por índice) sirve a cada estado. Ninguno lo elige en pantalla otro capítulo. */
export const CLIENTE = Object.freeze({
  ficha: 1, // Autotransportes Lomaverde: la ficha, el posible duplicado, dos unidades y sus consumos
  nuevoPropietario: 9, // el que se elige (sin guardar) en «Cambiar propietario»; dueño de la tercera unidad
  taller: 0,
  otroTaller: 2,
  oportunidadUsd: 5,
  porVencer: 5,
});

/** Productos (por índice del plan) de los documentos y cotizaciones: ninguno de las reglas de descuento de Ventas. */
export const PRODUCTO = Object.freeze({ aceite: 10, plafon: 7, manguera: 14 });

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  autorizacion: 'Revisado por la gerencia',
  // Las del generador (`terceros.json`, «clasificaciones»).
  clasificaciones: Object.freeze([
    { clave: 'MOSTRADOR', nombre: 'Público de mostrador' },
    { clave: 'FRECUENTE', nombre: 'Cliente frecuente' },
    { clave: 'TALLER', nombre: 'Taller mecánico' },
    { clave: 'FLOTILLA', nombre: 'Transportista y flotilla' },
  ]),
  // Qué clasificación lleva cada cliente (por índice del plan).
  enClasificacion: Object.freeze({ 1: 'FLOTILLA', 9: 'FLOTILLA', 0: 'TALLER', 2: 'TALLER' }),
  // Distintos del «TRC Tractocamión» que siembra el capítulo de Inventarios (las claves no se repiten).
  tiposDeUnidad: Object.freeze([
    { clave: 'TOR', nombre: 'Camión torton', medidaUso: 'kilometros' },
    { clave: 'RAB', nombre: 'Camión rabón', medidaUso: 'kilometros' },
    { clave: 'MCA', nombre: 'Montacargas', medidaUso: 'horas' },
  ]),
  // [tipo, identificador, descripción, lectura, cliente]
  unidades: Object.freeze([
    ['TOR', 'ECO-301', 'Torton blanco con caja seca de 8 m', 184500, 'ficha'],
    ['TOR', 'ECO-302', 'Torton rojo con plataforma', 92310, 'ficha'],
    ['RAB', 'CPA-12', 'Rabón de reparto con caja de 6 m', 61200, 'nuevoPropietario'],
  ]),
  // Documentos a crédito con unidad: [identificador de la unidad, [[producto, cantidad]]].
  consumos: Object.freeze([
    [
      'ECO-301',
      [
        ['aceite', 3],
        ['plafon', 2],
      ],
    ],
    ['ECO-302', [['aceite', 2]]],
    ['ECO-301', [['plafon', 1]]],
  ]),
  // Lo que el guion escribe en «Nuevo tercero» (no se guarda): una persona del mostrador.
  terceroNuevo: Object.freeze({ nombre: 'Gerardo Salas Montoya', telefono: telefonoInventado(61) }),
  // El alta que da el aviso de fichas parecidas: el nombre comercial y el teléfono del cliente de la ficha (no se guarda).
  duplicado: Object.freeze({ nombre: 'Autotransportes Lomaverde' }),
  cambioDePropietario: Object.freeze({
    unidad: 'ECO-302',
    busqueda: 'Los Altos',
    motivo: 'Venta de la unidad entre flotillas',
  }),
  importacion: Object.freeze({
    archivo: 'clientes-y-proveedores.csv',
    filas: Object.freeze([
      ['clave_externa', 'nombre', 'tipo_persona', 'roles', 'telefono'],
      ['CLI-0101', 'Fletes Express Altiplano', 'moral', 'cliente', telefonoInventado(70)],
      ['CLI-0102', 'Gasera Regional Ruta Sur', 'moral', 'cliente', telefonoInventado(71)],
      ['PRV-0201', 'Lubricantes del Norte Bajío', 'moral', 'proveedor', telefonoInventado(72)],
    ]),
  }),
  // ——— Seguimiento ———
  vendedor: Object.freeze({ acceso: 'vendedor2', nombre: 'Tomás Espinoza Lara' }),
  // Las del generador (`textos.json`, «etapasCrm»): [nombre, orden, probabilidad base, tipo].
  etapas: Object.freeze([
    ['Nuevo contacto', 1, 10, 'abierta'],
    ['Contactado', 2, 25, 'abierta'],
    ['Cotizado', 3, 50, 'abierta'],
    ['En negociación', 4, 75, 'abierta'],
    ['Ganada', 5, 100, 'ganada'],
    ['Perdida', 6, 0, 'perdida'],
  ]),
  // Del generador («prospectos» y «crm.interes»): [nombre, origen, calificación, interés].
  prospectos: Object.freeze([
    [
      'Transportes Mineros Cerro Prieto',
      'Recomendación de un cliente',
      'Alta',
      'Refacciones para flotilla de tractocamiones',
    ],
    [
      'Acarreos y Volteos La Cantera',
      'Visita al mostrador',
      'Media',
      'Frenos y suspensión para volteos',
    ],
    [
      'Lechera del Valle Grande',
      'Llamada entrante',
      'Alta',
      'Mantenimiento preventivo de camiones de reparto',
    ],
    [
      'Mudanzas Puerto Seco',
      'Feria de transportistas',
      'Baja',
      'Filtros y lubricantes por contrato',
    ],
  ]),
  // Del generador («crm.oportunidad»): [título, cliente (clave de CLIENTE o «prospecto»), monto, moneda, días, etapa].
  oportunidades: Object.freeze([
    ['Contrato anual de filtros', 'ficha', 48000, 'MXN', 30, 'Cotizado'],
    ['Surtido de balatas para flotilla', 'nuevoPropietario', 36500, 'MXN', 21, 'En negociación'],
    ['Paquete de afinación para 10 unidades', 'taller', 27800, 'MXN', 45, 'Contactado'],
    ['Kit de suspensión para remolques', 'oportunidadUsd', 3150, 'USD', 60, 'Cotizado'],
    ['Lubricantes por volumen', 'prospecto', 15400, 'MXN', 40, 'Nuevo contacto'],
  ]),
  // Las tareas de `vendedor2`: [asunto, cliente, días desde hoy (negativo: se fecha atrás en la base)].
  tareas: Object.freeze([
    ['Llamar para confirmar pedido', 'nuevoPropietario', -2],
    ['Enviar precios de aceite por cubeta', 'ficha', 0],
    ['Visitar el patio para revisar las unidades', 'porVencer', 1],
    ['Llevar el catálogo de balatas', 'otroTaller', 6],
  ]),
  tareaDelSupervisor: Object.freeze(['Revisar el límite de crédito de la flotilla', 'ficha', 5]),
  // Cotizaciones de `vendedor2`: [cliente, [[producto, cantidad]]]. La segunda vence mañana.
  cotizaciones: Object.freeze([
    [
      'ficha',
      [
        ['aceite', 6],
        ['plafon', 4],
      ],
    ],
    ['nuevoPropietario', [['manguera', 2]]],
    ['taller', [['aceite', 4]]],
  ]),
  // El seguimiento registrado a la primera cotización, con su tarea para hoy.
  interaccion: Object.freeze({
    tipo: 'llamada',
    resumen: 'Pidió precio por volumen para el mantenimiento de su flotilla',
    tarea: 'Confirmar si autorizan la cotización',
  }),
  segmentos: Object.freeze([
    {
      nombre: 'Flotillas con unidades',
      clasificaciones: ['FLOTILLA'],
      roles: ['cliente'],
      conUnidades: true,
    },
    { nombre: 'Talleres mecánicos', clasificaciones: ['TALLER'], roles: ['cliente'] },
    { nombre: 'Prospectos por visitar', roles: ['prospecto'] },
  ]),
  diasSinCompra: 30,
});

/** La cotización que vence mañana (por índice de `TEXTOS.cotizaciones`) y la que lleva el seguimiento registrado. */
export const COTIZACION = Object.freeze({ porVencer: 1, conSeguimiento: 0 });

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual clientes');

// ——— Lo que se siembra, sin llamar a la API (puro: lo prueba `manual-clientes.prueba.mjs`) ———

/** AAAA-MM-DD más `n` días (en UTC: la fecha no tiene hora). */
export function masDias(fecha, n) {
  const d = new Date(`${fecha}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

/** El primer día del mes de `fecha` (con él abre la consulta de consumos). */
export const primeroDelMes = (fecha) => `${String(fecha).slice(0, 8)}01`;

/** El CSV que se elige en la importación (no se simula ni se aplica). */
export const csvDeImportacion = () =>
  TEXTOS.importacion.filas.map((f) => f.join(',')).join('\r\n') + '\r\n';

/** Las líneas de un documento o cotización con su total (precio de la lista de mostrador, con impuesto). */
export function lineasDe(plan, s, lineas) {
  const salida = lineas.map(([uso, cantidad]) => {
    const p = plan.productos[PRODUCTO[uso]];
    const id = s?.productos?.[p.codigo]?.id;
    if (s && !id) throw new Error(`Falta el producto ${p.codigo} de la siembra común`);
    return {
      linea: { lineaId: randomUUID(), conceptoId: id, cantidad },
      importe: p.precio * cantidad,
    };
  });
  return {
    lineas: salida.map((x) => x.linea),
    total: salida.reduce((suma, x) => suma + x.importe, 0),
  };
}

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1311-1). */
export function textosDelCapitulo() {
  return textosDelPlan({ TEXTOS, csv: csvDeImportacion() });
}

// ——— Comprobación de estados por la API (AC-1311-3) ———

/**
 * Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); devuelve la lista de problemas
 * (vacía: todo alcanzado).
 */
export function verificarEstados(l) {
  const p = [];
  const al = (que, n, minimo) => {
    if (!(Number(n) >= minimo)) p.push(`${que}: ${n ?? 'sin leer'} (se esperaban ${minimo} o más)`);
  };
  const T = TEXTOS;
  al('clasificaciones de clientes', l.clasificaciones, T.clasificaciones.length);
  al('tipos de unidad', l.tiposDeUnidad, T.tiposDeUnidad.length);
  if (!l.fichaClasificada) p.push('el cliente de la ficha no tiene su clasificación');
  const faltan = T.unidades.map((u) => u[1]).filter((u) => !(l.unidades ?? []).includes(u));
  if (faltan.length) p.push(`unidades activas que faltan: ${faltan.join(', ')}`);
  if (!l.duplicado) p.push('el alta del aviso no encuentra la ficha parecida');
  al('consumos por unidad del cliente', l.consumos, T.consumos.length);
  al('tareas vencidas de vendedor2', l.pendientes?.vencidas, 1);
  al('tareas de hoy de vendedor2', l.pendientes?.paraHoy, 2);
  al('tareas por vencer de vendedor2', l.pendientes?.porVencer, 1);
  al('cotizaciones por seguir de vendedor2', l.porSeguir?.filas, T.cotizaciones.length);
  al('cotizaciones por vencer', l.porSeguir?.porVencer, 1);
  al('cotizaciones con seguimiento', l.porSeguir?.conSeguimiento, 1);
  al('cotizaciones sin seguimiento', l.porSeguir?.sinSeguimiento, 1);
  al('prospectos', l.prospectos, T.prospectos.length);
  al('oportunidades abiertas', l.oportunidades?.abiertas, T.oportunidades.length);
  al('etapas con oportunidades', l.oportunidades?.etapas, 4);
  al('etapas del embudo con totales', l.embudo?.etapas, 4);
  al('monedas en el embudo', l.embudo?.monedas, 2);
  al('segmentos', l.segmentos, T.segmentos.length);
  al('etapas', l.etapas?.total, T.etapas.length);
  for (const tipo of ['abierta', 'ganada', 'perdida'])
    if (!(l.etapas?.tipos ?? []).includes(tipo)) p.push(`no hay etapa de tipo ${tipo}`);
  al('responsables en las tareas del equipo', l.equipo?.responsables, 2);
  al('indicadores: tareas vencidas', l.indicadores?.vencidas, 1);
  al('indicadores: clientes sin compra', l.indicadores?.sinCompra, 1);
  return p;
}

const datosDe = (r) => r?.datos ?? [];

/** Lee por la API lo que `verificarEstados` revisa (`t`: el administrador; `tv`: `vendedor2`). */
export async function leerEstados(c, t, tv, ids) {
  const get = (ruta, token = t) => c.exigir([200], 'GET', ruta, { token });
  const pag = 'pagina=1&tamano=100';
  const T = TEXTOS;
  const clasificaciones = datosDe(await get(`/ter/clasificaciones?${pag}`));
  const tipos = datosDe(await get(`/ter/tipos-unidad?${pag}`));
  const ficha = await get(`/ter/terceros/${ids.ficha}`);
  const unidades = datosDe(await get(`/ter/unidades?estado=activa&${pag}`));
  const parecidas = async (cuerpo) =>
    (await c.exigir([200], 'POST', '/ter/terceros/buscar-duplicados', { token: t, cuerpo }))
      ?.coincidencias ?? [];
  const duplicado = await parecidas({
    nombre: T.duplicado.nombre,
    telefono: ids.telefonoDeLaFicha,
  });
  const consumos = await get(
    `/ven/consumos-por-unidad?clienteId=${ids.ficha}&desde=${primeroDelMes(ids.hoy)}&hasta=${ids.hoy}&${pag}`,
  );
  const pendientes = await get('/crm/pendientes', tv);
  const seguimiento = await get(
    `/crm/seguimiento?tipo=ven.cotizacion&vista=abiertos&pagina=1&tamano=50`,
    tv,
  );
  const prospectos = datosDe(await get(`/crm/prospectos?${pag}`, tv));
  const oportunidades = datosDe(await get(`/crm/oportunidades?estado=abierta&${pag}`, tv));
  const embudo = await get('/crm/embudo', tv);
  const segmentos = datosDe(await get(`/crm/segmentos?${pag}`));
  const etapas = datosDe(await get(`/crm/etapas?${pag}`));
  const equipo = datosDe(await get(`/crm/tareas?alcance=equipo&estado=abierta&${pag}`));
  const indicadores = await get(
    `/crm/indicadores?desde=${primeroDelMes(ids.hoy)}&hasta=${ids.hoy}&diasSinCompra=${T.diasSinCompra}&pagina=1&tamano=20`,
  );
  const nombres = (lista, campo = (x) => x.nombre) => new Set(lista.map(campo));
  const propias = (lista, esperados, campo) => {
    const hay = nombres(lista, campo);
    return esperados.filter((n) => hay.has(n)).length;
  };
  const filas = seguimiento?.datos ?? [];
  const totales = (embudo?.etapas ?? []).filter((e) => (e.totales ?? []).length > 0);
  return {
    clasificaciones: propias(
      clasificaciones,
      T.clasificaciones.map((x) => x.nombre),
    ),
    tiposDeUnidad: propias(
      tipos,
      T.tiposDeUnidad.map((x) => x.nombre),
    ),
    fichaClasificada: Boolean(ficha?.clasificacionId) && ficha.clasificacionId === ids.flotilla,
    unidades: unidades.map((u) => u.identificador),
    duplicado: duplicado.some((x) => x.tercero?.id === ids.ficha),
    consumos: Number(consumos?.totales?.documentos ?? 0),
    pendientes: {
      vencidas: pendientes?.vencidas,
      paraHoy: pendientes?.paraHoy,
      porVencer: pendientes?.porVencer,
    },
    porSeguir: {
      filas: filas.length,
      porVencer: filas.filter((f) => f.porVencer).length,
      conSeguimiento: filas.filter((f) => f.ultimaInteraccion).length,
      sinSeguimiento: filas.filter((f) => !f.ultimaInteraccion).length,
    },
    prospectos: propias(
      prospectos,
      T.prospectos.map((x) => x[0]),
      (x) => x.tercero?.nombre,
    ),
    oportunidades: {
      abiertas: propias(
        oportunidades,
        T.oportunidades.map((x) => x[0]),
        (x) => x.titulo,
      ),
      etapas: nombres(oportunidades, (x) => x.etapa?.nombre).size,
    },
    embudo: {
      etapas: totales.length,
      monedas: new Set(totales.flatMap((e) => e.totales.map((x) => x.moneda))).size,
    },
    segmentos: propias(
      segmentos,
      T.segmentos.map((x) => x.nombre),
    ),
    etapas: {
      total: propias(
        etapas,
        T.etapas.map((x) => x[0]),
      ),
      tipos: [...nombres(etapas, (x) => x.tipo)],
    },
    equipo: { responsables: nombres(equipo, (x) => x.responsable?.id).size },
    indicadores: {
      vencidas: indicadores?.tareas?.vencidas,
      sinCompra: indicadores?.clientesSinCompra?.total ?? 0,
    },
  };
}

// ——— Siembra del capítulo ———

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Una escritura que puede pedir autorización (428, una o dos veces): la aprueba el administrador y se repite. */
async function conAutorizaciones(c, admin, metodo, ruta, token, cuerpo, esperados) {
  const clave = randomUUID();
  let actual = cuerpo;
  for (let i = 0; i < 3; i++) {
    const r = await c.llamar(metodo, ruta, { token, cuerpo: actual, clave });
    if (r.estado !== 428) {
      if (!esperados.includes(r.estado))
        throw new Error(`${metodo} ${ruta} -> ${r.estado}: ${String(r.texto ?? '').slice(0, 400)}`);
      return r.cuerpo;
    }
    const solicitud = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud}/aprobar`, {
      token: admin,
      cuerpo: { motivo: TEXTOS.autorizacion },
    });
    actual = { ...cuerpo, autorizacionId: solicitud };
  }
  throw new Error(`${metodo} ${ruta}: siguió pidiendo autorización`);
}

export async function preparar(c, s, { estado, plan = planDeSiembra(), sql = sqlDelEntorno } = {}) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const T = TEXTOS;
  const cliente = (clave) => {
    const nombre = plan.clientes[CLIENTE[clave]].nombre;
    const x = s.clientes?.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Falta el cliente ${nombre} de la siembra común`);
    return { ...x, telefono: plan.clientes[CLIENTE[clave]].telefono };
  };
  const supervisor = s.usuarios?.supervisor1;
  if (!supervisor) throw new Error('Falta supervisor1 de la siembra común');

  // 1. Clasificaciones de clientes, puestas en cuatro clientes (un campo que no viaja no cambia).
  const clasificaciones = {};
  for (const x of T.clasificaciones)
    clasificaciones[x.clave] = (
      await c.exigir([201], 'POST', '/ter/clasificaciones', { token: t, cuerpo: { ...x } })
    ).id;
  for (const [i, clave] of Object.entries(T.enClasificacion)) {
    const nombre = plan.clientes[Number(i)].nombre;
    const x = s.clientes?.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Falta el cliente ${nombre} de la siembra común`);
    const actual = await c.exigir([200], 'GET', `/ter/terceros/${x.id}`, { token: t });
    await c.exigir([200], 'PUT', `/ter/terceros/${x.id}`, {
      token: t,
      cuerpo: { clasificacionId: clasificaciones[clave], version: actual.version },
    });
  }

  // 2. Tipos de unidad y unidades.
  const tipos = {};
  for (const x of T.tiposDeUnidad)
    tipos[x.clave] = (
      await c.exigir([201], 'POST', '/ter/tipos-unidad', { token: t, cuerpo: { ...x } })
    ).id;
  const unidades = {};
  for (const [tipo, identificador, descripcion, lectura, dueno] of T.unidades) {
    const medida = T.tiposDeUnidad.find((x) => x.clave === tipo).medidaUso;
    unidades[identificador] = (
      await c.exigir([201], 'POST', '/ter/unidades', {
        token: t,
        cuerpo: {
          tipoUnidadId: tipos[tipo],
          identificador,
          descripcion,
          medidaUso: medida,
          lecturaUso: lectura,
          propietarioId: cliente(dueno).id,
        },
      })
    ).id;
  }

  // 3. La persona de Seguimiento: `vendedor2`, con la copia del rol Vendedor que dejó la siembra común.
  const nombreDelRol = plan.roles.find((r) => r.origen === 'Vendedor')?.nombre;
  const roles = await c.exigir([200], 'GET', '/core/roles', { token: t });
  const rol = (roles.datos ?? roles).find((r) => r.nombre === nombreDelRol);
  if (!rol) throw new Error(`Falta el rol ${nombreDelRol} de la siembra común`);
  const vendedor = await usuarioConClave(
    c,
    t,
    s.empresaId,
    T.vendedor.acceso,
    T.vendedor.nombre,
    rol.id,
  );
  const tv = (await c.iniciarSesion(vendedor.acceso, vendedor.contrasena)).token;
  const hoy = (await c.exigir([200], 'GET', '/crm/pendientes', { token: tv })).fecha;

  // 4. Documentos a crédito con unidad (del vendedor; el crédito lo autoriza el administrador).
  const folios = [];
  for (const [unidad, lineas] of T.consumos) {
    const d = lineasDe(plan, s, lineas);
    const doc = await conAutorizaciones(
      c,
      t,
      'POST',
      '/ven/documentos',
      tv,
      {
        documentoId: randomUUID(),
        clienteId: cliente('ficha').id,
        unidadId: unidades[unidad],
        lineas: d.lineas,
        totalEsperado: d.total,
        aCredito: true,
      },
      [201],
    );
    folios.push(doc?.folio ?? null);
  }

  // 5. Etapas del embudo (las crea el administrador: son de la empresa).
  const etapas = {};
  for (const [nombre, orden, probabilidadBase, tipo] of T.etapas)
    etapas[nombre] = (
      await c.exigir([200, 201], 'POST', '/crm/etapas', {
        token: t,
        cuerpo: { nombre, orden, probabilidadBase, tipo },
      })
    ).id;

  // 6. Prospectos, oportunidades (nacen en la primera etapa abierta y se avanzan), cotizaciones y tareas de `vendedor2`.
  const prospectos = [];
  for (const [i, [nombre, origen, calificacion, interes]] of T.prospectos.entries())
    prospectos.push(
      await c.exigir([200, 201], 'POST', '/crm/prospectos', {
        token: tv,
        cuerpo: { nombre, telefono: telefonoInventado(60 + i * 2), origen, calificacion, interes },
      }),
    );
  for (const [titulo, quien, monto, moneda, dias, etapa] of T.oportunidades) {
    const terceroId = quien === 'prospecto' ? prospectos[0].tercero.id : cliente(quien).id;
    const o = await c.exigir([200, 201], 'POST', '/crm/oportunidades', {
      token: tv,
      cuerpo: {
        terceroId,
        titulo,
        montoEstimado: monto,
        moneda,
        fechaEsperada: masDias(hoy, dias),
      },
    });
    if (o.etapa?.nombre !== etapa)
      await c.exigir([200, 201], 'POST', `/crm/oportunidades/${o.id}/avanzar`, {
        token: tv,
        cuerpo: { etapaId: etapas[etapa], version: o.version },
      });
  }
  const cotizaciones = [];
  for (const [quien, lineas] of T.cotizaciones) {
    const d = lineasDe(plan, s, lineas);
    cotizaciones.push(
      await c.exigir([201], 'POST', '/ven/cotizaciones', {
        token: tv,
        cuerpo: {
          cotizacionId: randomUUID(),
          clienteId: cliente(quien).id,
          lineas: d.lineas,
          totalEsperado: d.total,
        },
      }),
    );
  }
  const porVencer = cotizaciones[COTIZACION.porVencer];
  if (!UUID.test(String(porVencer?.id)))
    throw new Error(`Identificador inesperado: ${porVencer?.id}`);
  sql(
    `UPDATE ven_cotizacion SET vigente_hasta = '${masDias(hoy, 1)}' WHERE id = UUID_TO_BIN('${porVencer.id}')`,
  );
  const conSeguimiento = cotizaciones[COTIZACION.conSeguimiento];
  const I = T.interaccion;
  await c.exigir([200, 201], 'POST', '/crm/interacciones', {
    token: tv,
    cuerpo: {
      terceroId: cliente(T.cotizaciones[COTIZACION.conSeguimiento][0]).id,
      tipo: I.tipo,
      resumen: I.resumen,
      relacionado: { tipo: 'ven.cotizacion', id: conSeguimiento.id },
      tarea: { asunto: I.tarea, fechaCompromiso: hoy },
    },
  });
  for (const [asunto, quien, dias] of T.tareas) {
    const tarea = await c.exigir([200, 201], 'POST', '/crm/tareas', {
      token: tv,
      cuerpo: {
        terceroId: cliente(quien).id,
        asunto,
        fechaCompromiso: masDias(hoy, Math.max(0, dias)),
      },
    });
    if (dias < 0) {
      if (!UUID.test(String(tarea.id))) throw new Error(`Identificador inesperado: ${tarea.id}`);
      sql(
        `UPDATE crm_tarea SET fecha_compromiso = '${masDias(hoy, dias)}' WHERE id = UUID_TO_BIN('${tarea.id}')`,
      );
    }
  }
  const [asuntoDelSupervisor, quienDelSupervisor, diasDelSupervisor] = T.tareaDelSupervisor;
  await c.exigir([200, 201], 'POST', '/crm/tareas', {
    token: t,
    cuerpo: {
      terceroId: cliente(quienDelSupervisor).id,
      asunto: asuntoDelSupervisor,
      responsableId: supervisor.id,
      fechaCompromiso: masDias(hoy, diasDelSupervisor),
    },
  });

  // 7. Segmentos (del administrador; criterios en la versión 1 del esquema).
  for (const x of T.segmentos)
    await c.exigir([200, 201], 'POST', '/crm/segmentos', {
      token: t,
      cuerpo: {
        nombre: x.nombre,
        criterios: {
          version: 1,
          ...(x.clasificaciones
            ? { clasificaciones: x.clasificaciones.map((k) => clasificaciones[k]) }
            : {}),
          ...(x.roles ? { roles: [...x.roles] } : {}),
          ...(x.conUnidades ? { conUnidades: true } : {}),
        },
      },
    });

  // AC-1311-3: cada estado, por la API, antes de fotografiar.
  const ficha = cliente('ficha');
  const ids = {
    ficha: ficha.id,
    telefonoDeLaFicha: ficha.telefono,
    flotilla: clasificaciones.FLOTILLA,
    hoy,
  };
  const estados = await leerEstados(c, t, tv, ids);
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual clientes: estados no alcanzados: ' + problemas.join(' | '));

  const tareaVencida = T.tareas.find((x) => x[2] < 0)[0];
  return {
    supervisor: {
      acceso: supervisor.acceso,
      contrasena: supervisor.contrasena,
      nombre: supervisor.nombre,
    },
    vendedor: {
      acceso: vendedor.acceso,
      contrasena: vendedor.contrasena,
      nombre: T.vendedor.nombre,
    },
    hoy,
    desde: primeroDelMes(hoy),
    ficha: {
      nombre: ficha.nombre,
      busqueda: 'Lomaverde',
      clasificacion: 'Transportista y flotilla',
    },
    terceroNuevo: { ...T.terceroNuevo },
    duplicado: { nombre: T.duplicado.nombre, telefono: ficha.telefono },
    unidades: T.unidades.map((u) => u[1]),
    cambioDePropietario: {
      ...T.cambioDePropietario,
      cliente: cliente('nuevoPropietario').nombre,
    },
    clasificacion: T.clasificaciones.find((x) => x.clave === 'FLOTILLA').nombre,
    importacion: { nombre: T.importacion.archivo, contenido: csvDeImportacion() },
    consumos: { unidad: T.unidades[0][1], folios },
    tareas: { vencida: tareaVencida, hoy: T.interaccion.tarea },
    cotizaciones: cotizaciones.map((x) => x.folio),
    prospectos: T.prospectos.map((x) => x[0]),
    oportunidades: T.oportunidades.map((x) => x[0]),
    etapas: T.etapas.map((x) => x[0]),
    segmentos: T.segmentos.map((x) => x.nombre),
    tareaDelSupervisor: asuntoDelSupervisor,
    diasSinCompra: T.diasSinCompra,
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const e = extra ?? {};
  const cp = e.cambioDePropietario ?? {};
  return {
    'clientes/01-terceros': ['Terceros', 'Nuevo tercero', 'Clientes activos', 'Solo incompletos'],
    'clientes/02-tercero-nuevo': ['Nuevo tercero', 'Alta rápida', 'Alta completa', 'Crear tercero'],
    'clientes/03-ficha-del-tercero': [
      e.ficha?.nombre,
      'Volver a terceros',
      'Editar datos',
      'Contactos',
      'Direcciones',
      e.ficha?.clasificacion,
    ],
    'clientes/04-posible-duplicado': [
      'Ya hay fichas parecidas',
      'Usar esta ficha',
      'Es otro: crear de todos modos',
      e.ficha?.nombre,
    ],
    'clientes/05-unidades': ['Unidades', 'Nueva unidad', 'Más acciones', ...(e.unidades ?? [])],
    'clientes/06-cambio-de-propietario': [
      `Cambiar propietario de ${cp.unidad}`,
      'Propietario actual',
      'Buscar al cliente nuevo',
      cp.cliente,
    ],
    'clientes/07-clasificaciones': [
      'Clasificaciones y tipos de unidad',
      'Clasificaciones de clientes',
      'Tipos de unidad',
      e.clasificacion,
    ],
    'clientes/08-importacion': [
      'Importar clientes y proveedores',
      'Descargar plantilla',
      'Simular',
      e.importacion?.nombre,
    ],
    'clientes/09-consumos-por-unidad': [
      'Consumos por unidad',
      'Documentos',
      'Importe',
      e.consumos?.unidad,
      ...(e.consumos?.folios ?? []),
    ],
    'seguimiento/01-mis-tareas': [
      'Mis tareas',
      'Nueva tarea',
      'Vencidas',
      'Por vencer',
      'Todas las abiertas',
      e.tareas?.vencida,
    ],
    'seguimiento/02-por-seguir': [
      'Abiertos',
      'Por vencer',
      'Vencidos',
      'Sin seguimiento',
      'Llamada',
      ...(e.cotizaciones ?? []),
    ],
    'seguimiento/03-prospectos': [
      'Prospectos',
      'Nuevo prospecto',
      'Calificación',
      ...(e.prospectos ?? []),
    ],
    'seguimiento/04-oportunidades': [
      'Oportunidades',
      'Nueva oportunidad',
      'Monto estimado',
      ...(e.oportunidades ?? []),
    ],
    'seguimiento/05-embudo': ['Embudo', ...(e.etapas ?? []).slice(0, 4)],
    'seguimiento/06-segmentos': ['Segmentos', 'Nuevo segmento', ...(e.segmentos ?? [])],
    'seguimiento/07-etapas': ['Etapas del embudo', 'Nueva etapa', ...(e.etapas ?? [])],
    'seguimiento/08-equipo': [
      'Equipo',
      'Sin responsable activo',
      e.vendedor?.nombre,
      e.supervisor?.nombre,
    ],
    'seguimiento/09-indicadores': [
      'Indicadores',
      'Tareas vencidas',
      'Conversión de cotizaciones',
      'Clientes sin compra',
    ],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1311-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta. Los nombres se repiten entre
  // carpetas (01-…): la clave lleva la carpeta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual clientes: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  comprueba(
    'Manual clientes: ninguna captura † sin visto bueno',
    capturas.every(
      (x) =>
        !CAPTURAS.find((y) => y.carpeta === x.carpeta && y.nombre === x.nombre)?.daga ||
        DAGA_CON_VISTO_BUENO.includes(`${x.carpeta}/${x.nombre}`),
    ),
    todo(capturas.map((x) => `${x.carpeta}/${x.nombre}`)),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[`${x.carpeta}/${x.nombre}`] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual clientes · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1311-3: los estados que se leyeron por la API antes de fotografiar.
  igual(
    'Manual clientes: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
}
