// Capítulo de CRÉDITO del recorrido «manual» (IT-1314; DEC-345): las diez capturas de `docs/manual-usuario/credito-y-cobranza/`
// y `docs/manual-usuario/cuentas-por-pagar/`. Se pide con `recorrido.mjs manual --capitulo credito`. El guion está en
// `navegador/manual-credito.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: `supervisor1`, `vendedor1`, los productos con existencia y el
// cliente «Taller Diésel El Sabino», que queda con saldo a favor por el abono del historial del día) y agrega por la API, con
// datos inventados, solo lo que piden los estados de la ficha:
//   - un cliente nuevo con línea de crédito y dos ventas a crédito del vendedor (el crédito lo autoriza el administrador):
//     por cobrar, crédito del cliente, formulario de abono y estado de cuenta;
//   - la clave externa (la de la importación) de ese cliente y de otro nuevo sin crédito, para que el archivo de saldos
//     iniciales tenga renglones que encuentren cliente (la API no da clave externa fuera de la importación: se escribe en la
//     base del entorno desechable, como las fechas de otros capítulos);
//   - un proveedor nuevo con dos facturas (compra, recepción y factura en Compras: Finanzas crea lo por pagar), una
//     devolución de una pieza con su nota de crédito (el saldo a favor del proveedor) y un pago parcial a la primera factura.
// No usa ningún cliente ni producto que otro capítulo elija en pantalla o cuente. Antes de entregar al guion comprueba cada
// estado por la API (AC-1314-3); el de saldos iniciales lo comprueba el guion en la pantalla (la simulación es la captura).
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual`; este capítulo la
// repite antes de tocar la API, por si se llama solo.
import { randomUUID } from 'node:crypto';
import { comprueba, igual, sql as sqlDelEntorno, todo } from './comun.mjs';
import { PRODUCTO as PRODUCTO_DE_CLIENTES, lineasDe, masDias } from './manual-clientes.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { CAPTURAS, capturasHabilitadas } from './navegador/manual-credito.mjs';
import {
  planDeSiembra,
  rfcConDigitoIncorrecto,
  telefonoInventado,
  textosDelPlan,
} from './sembrar-manual.mjs';

/** El cliente de la siembra común que tiene saldo a favor (el abono del historial del día, `plan.clientes[0]`). */
export const CLIENTE_CON_SALDO_A_FAVOR = 0;

/** Productos de la siembra común: los de las ventas a crédito (los mismos de Clientes) y el que se compra al proveedor. */
export const PRODUCTO = Object.freeze({ ...PRODUCTO_DE_CLIENTES, espejo: 20 });

/** Textos que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  autorizacion: 'Revisado por la gerencia',
  clienteCredito: Object.freeze({
    nombre: 'Transportes Sierra Morena del Norte S.A. de C.V.',
    busqueda: 'Sierra Morena',
    rfcSinDigito: 'TSM150610K7',
    telefono: 82,
    claveExterna: 'CLI-2101',
    credito: Object.freeze({ limite: 45000, diasPlazo: 30 }),
    // Dos ventas a crédito: [uso del producto, piezas].
    ventas: Object.freeze([
      Object.freeze([
        ['aceite', 3],
        ['manguera', 1],
      ]),
      Object.freeze([['plafon', 4]]),
    ]),
  }),
  clienteSaldos: Object.freeze({
    nombre: 'Refaccionaria El Mirador de Tonalá',
    rfcSinDigito: 'RMT081120H3',
    telefono: 84,
    claveExterna: 'CLI-2102',
  }),
  abono: Object.freeze({ importe: '1000.00' }),
  saldosIniciales: Object.freeze({
    archivo: 'saldos-iniciales-sucursal-centro.csv',
    claveDesconocida: 'CLI-2199',
    // [clave, tipo, referencia, días de la fecha del documento, días del vencimiento, saldo, observaciones]; días desde el corte.
    filas: Object.freeze([
      ['CLI-2101', 'cargo', 'FA-3301', -45, -15, '1850.00', 'Factura del sistema anterior'],
      ['CLI-2102', 'cargo', 'FA-3302', -20, 10, '960.50', ''],
      ['CLI-2102', 'favor', 'NC-0410', null, null, '240.00', 'Nota de crédito pendiente'],
      ['CLI-2199', 'cargo', 'FA-3303', -10, 20, '500.00', ''],
    ]),
  }),
  proveedor: Object.freeze({
    nombre: 'Distribuidora de Ejes y Rodamientos del Pacífico S.A. de C.V.',
    busqueda: 'Ejes y Rodamientos',
    rfcSinDigito: 'DER120305P4',
    telefono: 86,
    codigoProveedor: 'DERP-2020',
  }),
  formaPago: Object.freeze({
    clave: 'TRB',
    descripcion: 'Transferencia bancaria',
    tipo: 'formaPagoProveedor',
  }),
  motivoDevolucion: Object.freeze({
    clave: 'DVP',
    descripcion: 'Pieza con defecto de fábrica',
    tipo: 'devolucionProveedor',
  }),
  // [folio de la factura, remisión, piezas, días al vencimiento].
  facturas: Object.freeze([
    ['FAC-7701', 'REM-7701', 3, 12],
    ['FAC-7702', 'REM-7702', 2, 40],
  ]),
  notaDeCredito: Object.freeze({ folio: 'NC-7701', piezas: 1 }),
  pago: Object.freeze({
    importe: 1500,
    referencia: 'SPEI-480215',
    observaciones: 'Pago a cuenta de la primera factura',
  }),
});

/** Los permisos que necesita el supervisor para recorrer las diez pantallas. */
export const PERMISOS_DEL_SUPERVISOR = Object.freeze([
  'fin.credito.administrar',
  'fin.abono.registrar',
  'pos.cobro.registrar',
  'fin.saldo_inicial.cargar',
  'fin.cxp.administrar',
]);

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual crédito');

// ——— Lo que se calcula sin la API ———

/** Centavos enteros de un importe en pesos (sin errores de coma flotante). */
const cts = (x) => Math.round(Number(x) * 100);
/** Pesos con dos decimales a partir de centavos. */
const pesos = (c) => c / 100;

/** El impuesto (16 %) de un subtotal en pesos, al centavo. */
export const impuestoDe = (subtotal) => pesos(Math.round(cts(subtotal) * 0.16));

/** El CSV de saldos iniciales con las fechas relativas al corte (columnas de la plantilla, en su orden). */
export function csvDeSaldosIniciales(corte) {
  const dia = (n) => (n === null ? '' : masDias(corte, n));
  const filas = TEXTOS.saldosIniciales.filas.map(([cliente, tipo, ref, fd, vence, saldo, obs]) =>
    [cliente, tipo, ref, dia(fd), dia(vence), saldo, obs].join(','),
  );
  return (
    ['cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones', ...filas].join('\r\n') +
    '\r\n'
  );
}

/** El resumen de la simulación que se espera ver: filas y las que van con error (la clave desconocida). */
export function simulacionEsperada() {
  const f = TEXTOS.saldosIniciales.filas;
  return {
    filas: f.length,
    conError: f.filter((x) => x[0] === TEXTOS.saldosIniciales.claveDesconocida).length,
  };
}

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1314-1). */
export function textosDelCapitulo() {
  return textosDelPlan({ TEXTOS, csv: csvDeSaldosIniciales('2026-12-30') });
}

// ——— Comprobación de estados por la API (AC-1314-3) ———

/** Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); lista de problemas. */
export function verificarEstados(l) {
  const p = [];
  const permisos = new Set(l.permisosDelSupervisor ?? []);
  for (const x of PERMISOS_DEL_SUPERVISOR)
    if (!permisos.has(x)) p.push(`supervisor1: le falta ${x}`);
  const c = TEXTOS.clienteCredito;
  const linea = l.linea ?? {};
  if (Number(linea.limite) !== c.credito.limite || linea.diasPlazo !== c.credito.diasPlazo)
    p.push(`crédito del cliente: límite ${linea.limite} y plazo ${linea.diasPlazo}`);
  if (!(Number(linea.saldo) > 0)) p.push(`crédito del cliente: saldo ${linea.saldo} (sin deuda)`);
  if ((l.porCobrar ?? []).length !== c.ventas.length)
    p.push(
      `documentos por cobrar abiertos del cliente: ${(l.porCobrar ?? []).length} (se esperaban ${c.ventas.length})`,
    );
  if (!(Number(l.saldoFavor) > 0))
    p.push(`saldo a favor del cliente de la siembra: ${l.saldoFavor ?? 'sin leer'}`);
  if (l.clavesExternas !== 2) p.push(`clientes con clave externa: ${l.clavesExternas ?? 0}`);
  const docs = l.porPagar ?? [];
  if (docs.length !== TEXTOS.facturas.length)
    p.push(`documentos por pagar del proveedor: ${docs.length}`);
  if (!docs.some((d) => cts(d.saldo) > 0 && cts(d.saldo) < cts(d.importe)))
    p.push('ningún documento por pagar quedó con pago parcial');
  if (!(Number(l.saldoFavorProveedor) > 0))
    p.push(`saldo a favor del proveedor: ${l.saldoFavorProveedor ?? 'sin leer'}`);
  if (l.pagos !== 1) p.push(`pagos vigentes del proveedor: ${l.pagos ?? 0}`);
  return p;
}

/** Lee por la API lo que `verificarEstados` revisa. `t` es el administrador y `ts` el supervisor. */
export async function leerEstados(c, { t, ts, sql }, { cliente, conSaldo, saldos, proveedor }) {
  const get = (ruta, token = t) => c.exigir([200], 'GET', ruta, { token });
  const datos = (r) => r?.datos ?? [];
  const favor = await get(`/fin/saldos-favor?terceroId=${conSaldo}&pagina=1&tamano=50`);
  const favorProveedor = datos(
    await get(`/fin/saldos-favor-proveedor?proveedorId=${proveedor}&pagina=1&tamano=50`),
  );
  const pagos = datos(
    await get(`/fin/pagos-proveedor?proveedorId=${proveedor}&pagina=1&tamano=50`),
  );
  const claves = sql(
    `SELECT COUNT(*) FROM ter_tercero WHERE clave_externa IN ('${TEXTOS.clienteCredito.claveExterna}', ` +
      `'${TEXTOS.clienteSaldos.claveExterna}') AND id IN (UUID_TO_BIN('${cliente}'), UUID_TO_BIN('${saldos}'))`,
  );
  return {
    permisosDelSupervisor: ((await get('/core/sesiones/permisos', ts)).permisos ?? []).map(
      (x) => x.permiso,
    ),
    linea: await get(`/fin/creditos/${cliente}`),
    porCobrar: datos(
      await get(`/fin/por-cobrar?terceroId=${cliente}&estado=abierto&pagina=1&tamano=50`),
    ),
    saldoFavor: favor?.saldoTotal ?? datos(favor).reduce((s, x) => s + Number(x.saldo), 0),
    clavesExternas: Number(String(claves ?? '').trim()),
    porPagar: datos(
      await get(`/fin/por-pagar?proveedorId=${proveedor}&estado=abierto&pagina=1&tamano=50`),
    ),
    saldoFavorProveedor: favorProveedor.reduce((s, x) => s + Number(x.saldo), 0),
    pagos: pagos.filter((x) => x.estado !== 'revertido').length,
  };
}

// ——— Siembra del capítulo ———

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const FECHA = /^\d{4}-\d{2}-\d{2}$/;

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
  const supervisor = s.usuarios?.supervisor1;
  const vendedor = s.usuarios?.vendedor1;
  if (!supervisor || !vendedor)
    throw new Error('Faltan supervisor1 o vendedor1 de la siembra común');
  const conSaldo = s.clientes?.[CLIENTE_CON_SALDO_A_FAVOR];
  if (!conSaldo) throw new Error('Falta el cliente con saldo a favor de la siembra común');
  const ts = (await c.iniciarSesion(supervisor.acceso, supervisor.contrasena)).token;
  const tv = (await c.iniciarSesion(vendedor.acceso, vendedor.contrasena)).token;
  const hoy = (await c.exigir([200], 'GET', '/rep', { token: t }))?.hoy;
  if (!FECHA.test(String(hoy))) throw new Error(`GET /rep no dio la fecha de hoy: ${hoy}`);

  const alta = (x, rol) =>
    c.exigir([201], 'POST', '/ter/terceros', {
      token: t,
      cuerpo: {
        tipoPersona: 'moral',
        nombre: x.nombre,
        identificadorFiscal: rfcConDigitoIncorrecto(x.rfcSinDigito),
        telefono: telefonoInventado(x.telefono),
        roles: [rol],
        confirmaDistinto: true,
      },
    });

  // 1. El cliente a crédito: su línea y dos ventas a crédito del vendedor.
  const cliente = await alta(T.clienteCredito, 'cliente');
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${cliente.id}`, {
    token: t,
    cuerpo: { ...T.clienteCredito.credito },
  });
  const folios = [];
  for (const lineas of T.clienteCredito.ventas) {
    const d = lineasDe(plan, s, lineas);
    const doc = await conAutorizaciones(
      c,
      t,
      'POST',
      '/ven/documentos',
      tv,
      {
        documentoId: randomUUID(),
        clienteId: cliente.id,
        lineas: d.lineas,
        totalEsperado: d.total,
        aCredito: true,
      },
      [201],
    );
    if (!doc?.folio) throw new Error('Una venta a crédito del cliente no dio folio');
    folios.push(doc.folio);
  }

  // 2. Las claves externas de los dos clientes del archivo de saldos iniciales (solo en la base del entorno desechable).
  const saldos = await alta(T.clienteSaldos, 'cliente');
  for (const id of [cliente.id, saldos.id])
    if (!UUID.test(String(id))) throw new Error(`Identificador inesperado: ${id}`);
  sql(
    `UPDATE ter_tercero SET clave_externa = '${T.clienteCredito.claveExterna}' WHERE id = UUID_TO_BIN('${cliente.id}')`,
  );
  sql(
    `UPDATE ter_tercero SET clave_externa = '${T.clienteSaldos.claveExterna}' WHERE id = UUID_TO_BIN('${saldos.id}')`,
  );

  // 3. El proveedor: catálogos que no trae la siembra (forma de pago y motivo de devolución) y su producto.
  const proveedor = await alta(T.proveedor, 'proveedor');
  const producto = s.productos?.[plan.productos[PRODUCTO.espejo].codigo];
  if (!producto?.id) throw new Error('Falta el producto que se compra al proveedor');
  const costo = plan.productos[PRODUCTO.espejo].costo;
  await c.exigir([201], 'POST', '/com/productos-proveedor', {
    token: t,
    cuerpo: {
      proveedorId: proveedor.id,
      conceptoId: producto.id,
      codigoProveedor: T.proveedor.codigoProveedor,
      esPrincipal: true,
    },
  });
  const motivo = (x) =>
    c.exigir([201], 'POST', '/core/catalogos/motivos', { token: t, cuerpo: { ...x } });
  const forma = await motivo(T.formaPago);
  const devolucion = await motivo(T.motivoDevolucion);

  // 4. Cada factura: una compra, su recepción completa y la factura que la cita (Finanzas crea el documento por pagar).
  const facturas = [];
  for (const [folio, remision, piezas, vence] of T.facturas) {
    const compraId = randomUUID();
    const lineaId = randomUUID();
    await c.exigir([201], 'POST', '/com/compras', {
      token: t,
      cuerpo: {
        compraId,
        proveedorId: proveedor.id,
        documentoProveedor: remision,
        almacenId: s.almacenId,
        lineas: [{ lineaId, conceptoId: producto.id, cantidad: piezas, costoUnitario: costo }],
      },
    });
    const recepcionId = randomUUID();
    const recepcionLineaId = randomUUID();
    await c.exigir([201], 'POST', `/com/compras/${compraId}/recepciones`, {
      token: t,
      cuerpo: {
        recepcionId,
        almacenId: s.almacenId,
        lineas: [
          { recepcionLineaId, compraLineaId: lineaId, cantidadRecibida: piezas, cantidadDanada: 0 },
        ],
      },
    });
    const subtotal = pesos(cts(costo) * piezas);
    const doc = await c.exigir([201], 'POST', '/com/documentos-proveedor', {
      token: t,
      cuerpo: {
        documentoId: randomUUID(),
        tipo: 'factura',
        proveedorId: proveedor.id,
        folioProveedor: folio,
        fechaDocumento: masDias(hoy, -3),
        vence: masDias(hoy, vence),
        subtotal,
        impuestos: impuestoDe(subtotal),
        origenes: [{ tipo: 'com.recepcion', id: recepcionId }],
      },
    });
    if (!doc.porPagarId)
      throw new Error(`La factura ${folio} no creó documento por pagar: ¿Finanzas apagado?`);
    facturas.push({ folio, recepcionId, recepcionLineaId, porPagarId: doc.porPagarId });
  }

  // 5. La nota de crédito: se devuelve una pieza de la primera recepción y la nota cita esa devolución (el saldo a favor).
  const nota = T.notaDeCredito;
  const devolucionId = randomUUID();
  await c.exigir([201], 'POST', '/com/devoluciones', {
    token: t,
    cuerpo: {
      devolucionId,
      recepcionId: facturas[0].recepcionId,
      motivoId: devolucion.id,
      lineas: [
        {
          devolucionLineaId: randomUUID(),
          recepcionLineaId: facturas[0].recepcionLineaId,
          cantidad: nota.piezas,
          almacenId: s.almacenId,
          origen: 'vendible',
        },
      ],
    },
  });
  const subtotalNota = pesos(cts(costo) * nota.piezas);
  await c.exigir([201], 'POST', '/com/documentos-proveedor', {
    token: t,
    cuerpo: {
      documentoId: randomUUID(),
      tipo: 'notaCredito',
      proveedorId: proveedor.id,
      folioProveedor: nota.folio,
      fechaDocumento: hoy,
      subtotal: subtotalNota,
      impuestos: impuestoDe(subtotalNota),
      origenes: [{ tipo: 'com.devolucion', id: devolucionId }],
    },
  });

  // 6. Un pago parcial a la primera factura (el estado de cuenta muestra el cargo, el pago y la nota).
  await c.exigir([201], 'POST', '/fin/pagos-proveedor', {
    token: t,
    cuerpo: {
      pagoId: randomUUID(),
      proveedorId: proveedor.id,
      formaPagoId: forma.id,
      referencia: T.pago.referencia,
      importe: T.pago.importe,
      aplicaciones: [{ documentoPorPagarId: facturas[0].porPagarId, importe: T.pago.importe }],
      observaciones: T.pago.observaciones,
    },
  });

  // 7. AC-1314-3: cada estado, por la API, antes de fotografiar.
  const estados = await leerEstados(
    c,
    { t, ts, sql },
    { cliente: cliente.id, conSaldo: conSaldo.id, saldos: saldos.id, proveedor: proveedor.id },
  );
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual crédito: estados no alcanzados: ' + problemas.join(' | '));

  const nombreDe = (x) => x.nombre;
  return {
    supervisor: {
      acceso: supervisor.acceso,
      contrasena: supervisor.contrasena,
      nombre: supervisor.nombre,
    },
    hoy,
    clienteCredito: {
      nombre: nombreDe(T.clienteCredito),
      busqueda: T.clienteCredito.busqueda,
      folios,
    },
    abono: { ...T.abono },
    saldoFavor: {
      cliente: conSaldo.nombre,
      busqueda: conSaldo.nombre.split(' ').slice(0, 2).join(' '),
    },
    saldosIniciales: {
      archivo: T.saldosIniciales.archivo,
      corte: hoy,
      contenido: csvDeSaldosIniciales(hoy),
      ...simulacionEsperada(),
    },
    proveedor: {
      nombre: nombreDe(T.proveedor),
      busqueda: T.proveedor.busqueda,
      facturas: T.facturas.map(([folio]) => folio),
      nota: nota.folio,
      formaPago: T.formaPago.descripcion,
    },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const cc = extra.clienteCredito ?? {};
  const pv = extra.proveedor ?? {};
  const folios = cc.folios?.length ? cc.folios : [undefined];
  const facturas = pv.facturas?.length ? pv.facturas : [undefined];
  return {
    'credito-y-cobranza/01-por-cobrar': ['Por cobrar', 'Vence', 'Saldo', ...folios],
    'credito-y-cobranza/02-credito-del-cliente': [
      cc.nombre,
      'Límite',
      'Plazo',
      'Disponible',
      'Crédito activo',
    ],
    'credito-y-cobranza/03-abono': [
      'Registrar abono',
      'Importe del abono (pesos, con punto decimal)',
      // «A qué documentos se aplica» es el nombre accesible del grupo (`aria-label`), no texto a la vista: se busca su opción.
      'Del más antiguo al más reciente',
      ...folios,
    ],
    'credito-y-cobranza/04-estado-de-cuenta': [
      'Estado de cuenta',
      cc.nombre,
      'Saldo final',
      ...folios,
    ],
    // El cliente elegido queda en el valor del combo, que no es texto a la vista (corrida 52740956892): se busca el total.
    'credito-y-cobranza/05-saldos-a-favor': ['Saldos a favor', 'Con saldo', 'Saldo a favor total'],
    'credito-y-cobranza/06-saldos-iniciales': [
      'Saldos iniciales',
      'Resultado de la simulación',
      extra.saldosIniciales?.filas && `${extra.saldosIniciales.filas} filas`,
    ],
    'cuentas-por-pagar/01-por-pagar': ['Por pagar', pv.nombre, 'Vence', ...facturas],
    'cuentas-por-pagar/02-pago-a-proveedor': [
      'Documentos abiertos',
      pv.formaPago,
      'Importe del pago (pesos, con punto decimal)',
      ...facturas,
    ],
    'cuentas-por-pagar/03-saldos-a-favor-proveedor': [
      'Saldos a favor de proveedores',
      pv.nombre,
      'Saldo',
    ],
    'cuentas-por-pagar/04-estado-de-cuenta-proveedor': [
      'Estado de cuenta de proveedores',
      pv.nombre,
      'Saldo final',
      ...facturas,
    ],
  };
}

/** El resumen de la simulación que muestra la pantalla («4 filas, 2 correctas, 1 con error…») contra lo esperado. */
export function problemasDeLaSimulacion(texto, esperada) {
  const t = String(texto ?? '');
  const p = [];
  const filas = /(\d+) filas/.exec(t)?.[1];
  const error = /(\d+) con\s+error/.exec(t)?.[1];
  if (Number(filas) !== esperada?.filas) p.push(`filas: ${filas ?? 'sin leer'}`);
  if (Number(error) !== esperada?.conError) p.push(`con error: ${error ?? 'sin leer'}`);
  return p;
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1314-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual crédito: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[`${x.carpeta}/${x.nombre}`] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual crédito · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1314-3: lo comprobado antes de fotografiar, en `preparar` (API) y en el guion (la simulación de saldos iniciales).
  igual(
    'Manual crédito: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
  if (esperadas.some((x) => x.nombre === '06-saldos-iniciales'))
    igual(
      'Manual crédito: la simulación de saldos iniciales da lo que trae el archivo',
      todo(problemasDeLaSimulacion(v.datos?.simulacion, extra.saldosIniciales)),
      todo([]),
    );
}

/** Para las pruebas: la lista de capturas del guion. */
export { CAPTURAS };
