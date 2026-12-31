// Capítulo de VENTAS del recorrido «manual» (IT-1298; DEC-345): capturas de `docs/manual-usuario/mostrador/`,
// `cotizaciones/`, `anticipos/` y `devoluciones/`. Se pide con `recorrido.mjs manual --capitulo ventas`. El guion está en
// `navegador/manual-ventas.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: «Refaccionaria Sucursal Centro», `cajero1`, `cajero2`,
// `supervisor1`, `vendedor1`, 24 productos con marca inventada —el 4.º con solo 2 piezas—, 15 clientes, el historial del día
// con ventas cobradas, pendientes, a crédito y cotizaciones vigentes) y agrega por la API, con datos inventados, solo lo que
// piden los estados de la ficha: el turno abierto de `cajero2` en «Caja dos» (`cajero1` y «Caja uno» quedan libres para el
// capítulo de Caja); una venta en espera; tres ventas cobradas (una admite devolución parcial, otra cancelación y otra ya
// tiene una línea devuelta a saldo a favor); una cotización vigente y otra vencida (la API no admite fechas pasadas: su
// vigencia se fecha atrás en la base, como `cotizaciones.mjs`); un anticipo con saldo, aplicado en parte a un documento
// pendiente de su cliente; y tres reglas de descuento. Antes de entregar al guion comprueba cada estado por la API
// (AC-1298-3): si alguno no se alcanzó, falla.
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
import { CAPTURAS, DAGA_CON_VISTO_BUENO, capturasHabilitadas } from './navegador/manual-ventas.mjs';

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  busqueda: 'Filtro',
  altaUrgente: Object.freeze({
    codigo: 'HVZ-3307',
    nombre: 'Sensor de temperatura de refrigerante Halvex',
    nota: 'Llegó en la entrega de la tarde con la nota del repartidor',
  }),
  observacionesDelAnticipo: 'A cuenta del juego de frenos que pidió por encargo',
  observacionesDeLaDevolucion: 'El cliente regresó la pieza sin abrir',
  // IT-1448: el ajuste que deja en positivo el producto de la captura 05 si otro capítulo lo dejó fuera de rango.
  observacionesDelAjuste: 'Conteo de la semana en el almacén principal',
  autorizacion: 'Revisado por la gerencia',
  reglas: Object.freeze([
    { tipo: 'producto', nombre: 'Precio especial en birlos M22', porcentaje: 8, producto: 22 },
    { tipo: 'promocion', nombre: 'Promoción de tuercas de birlo', porcentaje: 12, producto: 23 },
    { tipo: 'volumen', nombre: 'Mayoreo desde 12 piezas', porcentaje: 5, cantidadMinima: 12 },
  ]),
});

/** Porcentaje que se escribe en el cuadro «Descuento o precio a mano» (no se guarda). */
export const PORCENTAJE_DE_DESCUENTO = 10;
/** Importe que se escribe en «Recibir anticipo» (no se cobra). */
export const IMPORTE_DEL_ANTICIPO_NUEVO = '800.00';
/** Días que se fecha atrás la vigencia de la cotización vencida. */
export const DIAS_VENCIDA = 10;

/**
 * Qué producto del plan (`planDeSiembra().productos`, por índice) sirve a cada estado, con su cantidad. El 3 tiene solo 2 piezas
 * en el almacén de venta (sin existencia suficiente); los demás tienen de sobra. Ninguno de los tickets que se capturan usa los
 * productos de las reglas (22 y 23), para que el descuento que se ve sea solo el que se da a mano.
 */
export const USO = Object.freeze({
  busqueda: [8, 9],
  ticket: [
    [8, 2],
    [6, 1],
    [12, 1],
  ],
  descuento: 6,
  sinExistencia: [3, 6],
  cotizacionNueva: [
    [21, 2],
    [15, 1],
  ],
  enEspera: [
    [10, 1],
    [11, 2],
  ],
  cotizacionVigente: [
    [8, 2],
    [10, 1],
  ],
  cotizacionVencida: [[17, 1]],
  ventaParcial: [
    [16, 2],
    [19, 1],
  ],
  ventaCancelable: [[13, 1]],
  ventaDevuelta: [[20, 2]],
  documentoDelAnticipo: [[14, 1]],
});

/** Qué cliente del plan (`planDeSiembra().clientes`, por índice) sirve a cada estado. */
export const CLIENTE = Object.freeze({
  venta: 10,
  cotizacionNueva: 11,
  enEspera: 14,
  cotizacionVigente: 8,
  cotizacionVencida: 3,
  ventaParcial: 7,
  ventaCancelable: 13,
  ventaDevuelta: 6,
  anticipo: 12,
  anticipoNuevo: 5,
});

/** Importes del anticipo sembrado: lo recibido y lo que se aplica al documento pendiente de su cliente. */
export const ANTICIPO = Object.freeze({ importe: 1500, aplicado: 400 });
/** Piezas que se devuelven: la ya registrada (a saldo a favor) y la que el guion escribe sin registrar. */
export const DEVOLUCION = Object.freeze({ registrada: 1, enPantalla: 1 });

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual ventas');

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1298-1). */
export function textosDelCapitulo() {
  return textosDelPlan({
    TEXTOS,
    PORCENTAJE_DE_DESCUENTO,
    IMPORTE_DEL_ANTICIPO_NUEVO,
    USO,
    CLIENTE,
  });
}

/** Hoy en la sucursal (America/Mexico_City), como AAAA-MM-DD; con `dias` negativos, tantos días atrás. */
export function diaDeLaSucursal(dias = 0, ahora = new Date()) {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'America/Mexico_City' }).format(
    new Date(ahora.getTime() + dias * 86_400_000),
  );
}

// ——— Comprobación de estados por la API (AC-1298-3) ———

/** IT-1448: la existencia que muestra la captura 05 (positiva y menor que lo pedido). */
export const EXISTENCIA_DE_LA_CAPTURA_05 = 2;

/**
 * IT-1448: el movimiento manual que deja `existencia` en `objetivo` cuando está fuera de 1..pide−1 (otro capítulo de la misma
 * corrida vendió o ajustó ese producto antes). `null` si ya está en rango.
 */
export function ajusteDeLaCaptura05(existencia, pide, objetivo = EXISTENCIA_DE_LA_CAPTURA_05) {
  const e = Number(existencia);
  if (e > 0 && e < pide) return null;
  return e < objetivo
    ? { tipo: 'entrada_ajuste', cantidad: objetivo - e }
    : { tipo: 'salida_ajuste', cantidad: e - objetivo };
}

/**
 * Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); devuelve la lista de problemas
 * (vacía: todo alcanzado). `hoy` es AAAA-MM-DD de la sucursal.
 */
export function verificarEstados(l, { hoy = diaDeLaSucursal() } = {}) {
  const p = [];
  const es = (que, real, esperado) => {
    if (real !== esperado) p.push(`${que}: ${real ?? 'sin leer'} (se esperaba ${esperado})`);
  };
  es('turno del cajero', l.turno?.estado, 'abierto');
  if (!(l.conExistencia?.length > 0) || l.conExistencia.some((x) => !(x.existencia >= x.pide)))
    p.push(`productos con existencia suficiente: ${todo(l.conExistencia)}`);
  // IT-1448: positiva y menor que lo pedido (BR-INV-006: el manual no muestra una existencia negativa ni en cero).
  if (!(l.sinExistencia?.existencia > 0 && l.sinExistencia?.existencia < l.sinExistencia?.pide))
    p.push(`producto sin existencia suficiente: ${todo(l.sinExistencia)}`);
  if (!l.enEspera) p.push('venta en espera: no está en la lista');
  const cobrada = (que, d) => {
    es(`${que}: estado`, d?.estado, 'confirmado');
    if (!(Number(d?.saldoPorPagar) === 0)) p.push(`${que}: no está cobrada (${d?.saldoPorPagar})`);
  };
  cobrada('venta con devolución parcial', l.ventaParcial);
  if (l.ventaParcial?.devueltas !== 0)
    p.push(`venta con devolución parcial: ya tiene ${l.ventaParcial?.devueltas} devueltas`);
  cobrada('venta por cancelar', l.ventaCancelable);
  if (l.ventaCancelable?.devueltas !== 0) p.push('venta por cancelar: tiene devoluciones');
  cobrada('venta con una línea devuelta', l.ventaDevuelta);
  if (!(l.ventaDevuelta?.devueltas > 0)) p.push('línea devuelta: ninguna');
  if (!(l.devoluciones > 0)) p.push('devoluciones: ninguna en la lista');
  if (!(Number(l.documentoDelAnticipo?.saldoPorPagar) > 0))
    p.push('documento pendiente del cliente con anticipo: sin saldo por cobrar');
  es('cotización vigente', l.cotizacionVigente?.estado, 'abierta');
  if (!(String(l.cotizacionVigente?.vigenteHasta ?? '') >= hoy))
    p.push(`cotización vigente: vence ${l.cotizacionVigente?.vigenteHasta} (hoy ${hoy})`);
  if (!['abierta', 'vencida'].includes(l.cotizacionVencida?.estado))
    p.push(`cotización vencida: estado ${l.cotizacionVencida?.estado}`);
  if (!(String(l.cotizacionVencida?.vigenteHasta ?? '9999') < hoy))
    p.push(`cotización vencida: vence ${l.cotizacionVencida?.vigenteHasta} (hoy ${hoy})`);
  es('anticipo', l.anticipo?.estado, 'vigente');
  if (!(Number(l.anticipo?.saldo) > 0)) p.push('anticipo: sin saldo');
  if (!(Number(l.anticipo?.aplicado) > 0)) p.push('anticipo: sin aplicación');
  if (!(l.reglas >= TEXTOS.reglas.length)) p.push(`reglas de descuento: ${l.reglas ?? 0}`);
  return p;
}

/** Las piezas ya devueltas de un documento (suma de `cantidadDevuelta` de sus líneas). */
const devueltasDe = (d) =>
  (d?.lineas ?? []).reduce((n, x) => n + Number(x.cantidadDevuelta ?? 0), 0);

/** Lee por la API lo que `verificarEstados` revisa. `t` es el administrador y `tc` el cajero (su turno). */
export async function leerEstados(c, t, tc, ids) {
  const get = (ruta, token = t) => c.exigir([200], 'GET', ruta, { token });
  const documento = async (id) => {
    const d = await get(`/ven/documentos/${id}`);
    return { estado: d.estado, saldoPorPagar: d.saldoPorPagar, devueltas: devueltasDe(d) };
  };
  const cotizacion = async (id) => {
    const x = await get(`/ven/cotizaciones/${id}`);
    return { estado: x.estado, vigenteHasta: String(x.vigenteHasta ?? '').slice(0, 10) };
  };
  const turno = await get('/pos/turnos/actual', tc);
  const saldos = new Map(
    ((await get(`/inv/saldos?almacenId=${ids.almacen}&pagina=1&tamano=100`)).datos ?? []).map(
      (x) => [x.conceptoId, Number(x.existencia)],
    ),
  );
  const existencia = ({ id, pide }) => ({ pide, existencia: saldos.get(id) ?? 0 });
  const anticipo = await get(`/ven/anticipos/${ids.anticipo}`);
  return {
    turno: { estado: turno?.estado },
    conExistencia: ids.conExistencia.map(existencia),
    sinExistencia: existencia(ids.sinExistencia),
    enEspera: ((await get('/pos/ventas-espera?pagina=1&tamano=50', tc)).datos ?? []).some(
      (x) => x.id === ids.enEspera,
    ),
    ventaParcial: await documento(ids.ventaParcial),
    ventaCancelable: await documento(ids.ventaCancelable),
    ventaDevuelta: await documento(ids.ventaDevuelta),
    documentoDelAnticipo: await documento(ids.documentoDelAnticipo),
    devoluciones: ((await get('/ven/devoluciones?pagina=1&tamano=20')).datos ?? []).length,
    cotizacionVigente: await cotizacion(ids.cotizacionVigente),
    cotizacionVencida: await cotizacion(ids.cotizacionVencida),
    anticipo: { estado: anticipo.estado, saldo: anticipo.saldo, aplicado: anticipo.aplicado },
    reglas: ((await get('/ven/reglas-descuento?pagina=1&tamano=50')).datos ?? []).length,
  };
}

// ——— Siembra del capítulo ———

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

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export async function preparar(c, s, { estado, plan = planDeSiembra(), sql = sqlDelEntorno } = {}) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const producto = (i) => {
    const p = s.productos[plan.productos[i].codigo];
    if (!p) throw new Error(`Falta el producto ${plan.productos[i].codigo} de la siembra común`);
    return { ...p, precio: plan.productos[i].precio };
  };
  const cliente = (clave) => {
    const nombre = plan.clientes[CLIENTE[clave]].nombre;
    const x = s.clientes?.find((y) => y.nombre === nombre);
    if (!x) throw new Error(`Falta el cliente ${nombre} de la siembra común`);
    return x;
  };
  const motivo = (clave) => {
    const m = plan.motivos.find((x) => x.clave === clave);
    if (!m || !s.motivos?.[clave]) throw new Error(`Falta el motivo ${clave} de la siembra común`);
    return { id: s.motivos[clave], descripcion: m.descripcion };
  };
  const lineas = (uso) =>
    uso.map(([i, cantidad]) => ({ lineaId: randomUUID(), conceptoId: producto(i).id, cantidad }));
  const total = (uso) => uso.reduce((n, [i, cantidad]) => n + cantidad * producto(i).precio, 0);
  const { cajero2: cajero, vendedor1: vendedor, supervisor1: supervisor } = s.usuarios;
  const sesion = async (u) => (await c.iniciarSesion(u.acceso, u.contrasena)).token;
  const tc = await sesion(cajero);
  const tv = await sesion(vendedor);

  // 1. El turno abierto del cajero en «Caja dos» (sus turnos del historial ya se cortaron).
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: tc,
    cuerpo: { cajaId: s.cajas.C2, fondoInicial: plan.fondo },
  });
  const formas =
    (await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t }))
      .datos ?? [];
  const efectivo = formas.find((f) => f.tipo === 'efectivo')?.clave;
  if (!efectivo) throw new Error('No hay forma de pago en efectivo');

  // 2. Tres ventas cobradas en efectivo, en ese turno: una para devolver en parte, otra para cancelar y otra que ya tiene una
  // pieza devuelta a saldo a favor (la lista de devoluciones no queda vacía).
  const vender = async (uso, clave) => {
    const documentoId = randomUUID();
    const importe = total(uso);
    const r = await conAutorizaciones(
      c,
      t,
      '/pos/ventas',
      tc,
      {
        documentoId,
        clienteId: cliente(clave).id,
        lineas: lineas(uso),
        totalEsperado: importe,
        aCredito: false,
        pagos: [{ pagoId: randomUUID(), formaPagoId: efectivo, importe }],
      },
      [201],
    );
    if (r?.documentoId && r.documentoId !== documentoId)
      throw new Error(`POST /pos/ventas: documento ${r.documentoId} y no ${documentoId}`);
    return documentoId;
  };
  const ventaParcial = await vender(USO.ventaParcial, 'ventaParcial');
  const ventaCancelable = await vender(USO.ventaCancelable, 'ventaCancelable');
  const ventaDevuelta = await vender(USO.ventaDevuelta, 'ventaDevuelta');
  const leida = await c.exigir([200], 'GET', `/ven/documentos/${ventaDevuelta}`, { token: tc });
  await conAutorizaciones(
    c,
    t,
    '/ven/devoluciones',
    tc,
    {
      devolucionId: randomUUID(),
      documentoId: ventaDevuelta,
      lineas: [
        { lineaId: leida.lineas[0].id, cantidad: DEVOLUCION.registrada, destino: 'vendible' },
      ],
      resolucion: 'saldoFavor',
      motivoId: motivo('DEV').id,
      observaciones: TEXTOS.observacionesDeLaDevolucion,
      version: leida.version,
    },
    [200, 201],
  );

  // 3. Una venta en espera del vendedor, con su cliente como etiqueta (como la deja la pantalla).
  const enEspera = randomUUID();
  const clienteEnEspera = cliente('enEspera');
  await c.exigir([201], 'POST', '/pos/ventas-espera', {
    token: tv,
    cuerpo: {
      id: enEspera,
      etiqueta: clienteEnEspera.nombre,
      clienteId: clienteEnEspera.id,
      lineas: lineas(USO.enEspera),
    },
  });

  // 4. Cotizaciones del vendedor: una vigente y otra cuya vigencia se fecha atrás en la base (la API no admite fechas pasadas).
  const cotizar = async (uso, clave) =>
    c.exigir([201], 'POST', '/ven/cotizaciones', {
      token: tv,
      cuerpo: {
        cotizacionId: randomUUID(),
        clienteId: cliente(clave).id,
        lineas: lineas(uso),
        totalEsperado: total(uso),
      },
    });
  const cotizacionVigente = await cotizar(USO.cotizacionVigente, 'cotizacionVigente');
  const cotizacionVencida = await cotizar(USO.cotizacionVencida, 'cotizacionVencida');
  if (!UUID.test(String(cotizacionVencida.id)))
    throw new Error(`Identificador inesperado: ${cotizacionVencida.id}`);
  sql(
    `UPDATE ven_cotizacion SET vigente_hasta = '${diaDeLaSucursal(-DIAS_VENCIDA)}' ` +
      `WHERE id = UUID_TO_BIN('${cotizacionVencida.id}')`,
  );

  // 5. Un anticipo con saldo: el cajero lo recibe en efectivo y aplica una parte a un documento pendiente del mismo cliente
  // (que queda pendiente por el resto: es el que usa la captura † al cobrarlo en Pendientes de cobro).
  const clienteDelAnticipo = cliente('anticipo');
  const recibido = await c.exigir([201], 'POST', '/pos/cobros', {
    token: tc,
    cuerpo: {
      documentoTipo: 'ven.anticipo',
      documentoId: randomUUID(),
      pagos: [{ pagoId: randomUUID(), formaPagoId: efectivo, importe: ANTICIPO.importe }],
      anticipo: {
        importe: ANTICIPO.importe,
        clienteId: clienteDelAnticipo.id,
        observaciones: TEXTOS.observacionesDelAnticipo,
      },
    },
  });
  const anticipo = recibido.anticipo;
  const documentoDelAnticipo = randomUUID();
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: tv,
    cuerpo: {
      documentoId: documentoDelAnticipo,
      clienteId: clienteDelAnticipo.id,
      lineas: lineas(USO.documentoDelAnticipo),
      totalEsperado: total(USO.documentoDelAnticipo),
      aCredito: false,
    },
  });
  const vigente = await c.exigir([200], 'GET', `/ven/anticipos/${anticipo.id}`, { token: tc });
  await c.exigir([200, 201], 'POST', `/ven/anticipos/${anticipo.id}/aplicar`, {
    token: tc,
    cuerpo: {
      aplicacionId: randomUUID(),
      documentoId: documentoDelAnticipo,
      importe: ANTICIPO.aplicado,
      version: vigente.version,
    },
  });

  // 6. Reglas de descuento vigentes desde el primer día del mes (por producto, promoción y volumen).
  const desde = `${diaDeLaSucursal().slice(0, 8)}01T06:00:00Z`;
  for (const r of TEXTOS.reglas)
    await c.exigir([201], 'POST', '/ven/reglas-descuento', {
      token: t,
      cuerpo: {
        tipo: r.tipo,
        nombre: r.nombre,
        porcentaje: r.porcentaje,
        vigenteDesde: desde,
        ...(r.producto !== undefined ? { conceptoId: producto(r.producto).id } : {}),
        ...(r.cantidadMinima !== undefined ? { cantidadMinima: r.cantidadMinima } : {}),
      },
    });

  // AC-1298-3: cada estado, por la API, antes de fotografiar.
  // El folio del documento se lee del documento (la respuesta del cobro puede traer el del cobro).
  const folioDe = async (id) =>
    (await c.exigir([200], 'GET', `/ven/documentos/${id}`, { token: t })).folio;
  const [ip, ie] = USO.sinExistencia;
  const ids = {
    almacen: s.almacenes.PRINCIPAL,
    conExistencia: [...USO.ticket, ...USO.cotizacionNueva].map(([i, pide]) => ({
      id: producto(i).id,
      pide,
    })),
    sinExistencia: { id: producto(ip).id, pide: ie },
    enEspera,
    ventaParcial,
    ventaCancelable,
    ventaDevuelta,
    documentoDelAnticipo,
    cotizacionVigente: cotizacionVigente.id,
    cotizacionVencida: cotizacionVencida.id,
    anticipo: anticipo.id,
  };
  // IT-1448: el producto de la captura 05, en positivo y menor que lo pedido (los capítulos que corren antes lo cambian).
  const saldo = async () =>
    Number(
      (
        (
          await c.exigir([200], 'GET', `/inv/saldos?almacenId=${ids.almacen}&pagina=1&tamano=100`, {
            token: t,
          })
        ).datos ?? []
      ).find((x) => x.conceptoId === ids.sinExistencia.id)?.existencia ?? 0,
    );
  const ajuste = ajusteDeLaCaptura05(await saldo(), ie);
  if (ajuste)
    await c.exigir([201], 'POST', '/inv/movimientos', {
      token: t,
      cuerpo: {
        tipo: ajuste.tipo,
        conceptoId: ids.sinExistencia.id,
        almacenId: ids.almacen,
        cantidad: ajuste.cantidad,
        ...(ajuste.tipo === 'entrada_ajuste' ? { costoUnitario: plan.productos[ip].costo } : {}),
        motivoId: motivo('AJU').id,
        observaciones: TEXTOS.observacionesDelAjuste,
      },
    });
  const estados = await leerEstados(c, t, tc, ids);
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual ventas: estados no alcanzados: ' + problemas.join(' | '));

  const datosDe = (i, cantidad = 1) => ({
    codigo: producto(i).codigo,
    nombre: producto(i).nombre,
    cantidad,
  });
  const [id, cd] = USO.ventaParcial[0];
  return {
    personas: {
      vendedor: { acceso: vendedor.acceso, contrasena: vendedor.contrasena },
      cajero: { acceso: cajero.acceso, contrasena: cajero.contrasena },
      supervisor: { acceso: supervisor.acceso, contrasena: supervisor.contrasena },
    },
    productos: {
      busqueda: { texto: TEXTOS.busqueda, resultados: USO.busqueda.map((i) => datosDe(i)) },
      ticket: USO.ticket.map(([i, n]) => datosDe(i, n)),
      descuento: datosDe(USO.descuento),
      sinExistencia: datosDe(ip, ie),
      cotizacionNueva: USO.cotizacionNueva.map(([i, n]) => datosDe(i, n)),
      devolucion: { ...datosDe(id, DEVOLUCION.enPantalla), vendida: cd },
    },
    clientes: Object.fromEntries(
      Object.keys(CLIENTE).map((k) => [k, plan.clientes[CLIENTE[k]].nombre]),
    ),
    altaUrgente: { ...TEXTOS.altaUrgente },
    porcentajeDeDescuento: PORCENTAJE_DE_DESCUENTO,
    importeDelAnticipoNuevo: IMPORTE_DEL_ANTICIPO_NUEVO,
    motivoDeCancelacion: motivo('CAN').descripcion,
    reglas: TEXTOS.reglas.map((r) => r.nombre),
    folios: {
      ventaParcial: await folioDe(ventaParcial),
      ventaCancelable: await folioDe(ventaCancelable),
      ventaDevuelta: await folioDe(ventaDevuelta),
      documentoDelAnticipo: await folioDe(documentoDelAnticipo),
      cotizacionVigente: cotizacionVigente.folio,
      cotizacionVencida: cotizacionVencida.folio,
      anticipo: anticipo.folio,
    },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const f = extra.folios ?? {};
  const p = extra.productos ?? {};
  const cl = extra.clientes ?? {};
  return {
    '01-venta-vacia': ['Ticket', 'Escanee o escriba un código'],
    '02-venta-busqueda': (p.busqueda?.resultados ?? [undefined]).map((x) => x?.nombre),
    '03-venta-con-lineas': [...(p.ticket ?? [undefined]).map((x) => x?.nombre), cl.venta, 'Total'],
    '04-venta-descuento': [p.descuento?.nombre, 'Pide autorización'],
    '05-venta-sin-existencia': [
      'Productos sin existencia suficiente',
      'Vender solo lo disponible',
      p.sinExistencia?.nombre,
    ],
    '06-alta-urgente': ['Dar de alta la pieza', 'Nota: qué llegó y de quién'],
    '07-ventas-en-espera': ['Ventas en espera', cl.enEspera],
    '08-documentos-lista': ['Documentos de venta', f.ventaParcial],
    '09-documento-detalle': [f.ventaParcial, cl.ventaParcial, 'Devolver', 'Cancelar la venta'],
    '10-reglas-de-descuento': ['Reglas de descuento', ...(extra.reglas ?? [undefined])],
    '01-cotizaciones-lista': ['Cotizaciones', f.cotizacionVigente, f.cotizacionVencida],
    '02-cotizacion-nueva': [
      ...(p.cotizacionNueva ?? [undefined]).map((x) => x?.nombre),
      cl.cotizacionNueva,
      'cotización',
    ],
    '03-cotizacion-convertir': [f.cotizacionVigente, 'Convertir en venta'],
    '04-cotizacion-vencida': ['La cotización venció', 'Traer con precios de hoy'],
    '01-anticipos-lista': ['Anticipos', f.anticipo, cl.anticipo],
    '02-anticipo-nuevo': ['Recibir anticipo', 'Importe del anticipo', cl.anticipoNuevo],
    '03-anticipo-aplicar': ['Anticipos para', f.documentoDelAnticipo],
    '04-anticipo-detalle': [f.anticipo, cl.anticipo, 'Aplicado', 'Saldo'],
    '01-devoluciones-lista': ['Devoluciones', f.ventaDevuelta],
    '02-devolucion-parcial': [p.devolucion?.nombre, 'Queda', 'Se devuelve'],
    '03-devolucion-reembolso': ['Reembolso en caja', 'Se devuelve'],
    '04-cancelar-documento': [f.ventaCancelable, 'Motivo de la cancelación', 'Cancelar la venta'],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1298-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta (el guion las toma por persona,
  // no en el orden de la ficha: se comparan ordenadas). Los nombres se repiten entre carpetas: la clave lleva la carpeta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual ventas: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  comprueba(
    'Manual ventas: ninguna captura † sin visto bueno',
    capturas.every(
      (x) =>
        !CAPTURAS.find((y) => y.carpeta === x.carpeta && y.nombre === x.nombre)?.daga ||
        DAGA_CON_VISTO_BUENO.includes(x.nombre),
    ),
    todo(capturas.map((x) => `${x.carpeta}/${x.nombre}`)),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual ventas · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1298-3: los estados que se leyeron por la API antes de fotografiar.
  igual(
    'Manual ventas: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
}
