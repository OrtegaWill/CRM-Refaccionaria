// RECORRIDOS DE EJEMPLO §14.1, §14.2 Y §14.3 DE TALLER (IT-1203, IT-1205, IT-1231; SPEC-TAL-001 §H, OC-28; SPEC-TAL-004 §14): lo que se
// prepara y lo que se comprueba tras el guion del navegador (`navegador/taller-ejemplos.mjs`). §14.1: orden normal, con surtido parcial y una
// pieza que se repone. §14.2: orden con anticipo, una pieza sustituida por otra que cuesta más y una ampliación en el mismo complementario.
// §14.3: orden cancelada con piezas ya entregadas: una se devuelve, otra se clasifica como cargo interno y el anticipo se devuelve en caja.
// Las tres por las pantallas. TODO es inventado. Nada se siembra por SQL: personas (roles de origen), unidades, piezas, equivalencia, almacén
// no vendible, motivos y parámetros salen de la API. La lista de mostrador trae el IVA incluido (IT-1203), así que cada precio de lista es el
// de §14 × 1.16, exacto en centavos.
// §14.1: S 928.00 (800.00) y R 290.00 (250.00): 1 × 928.00 + 4 × 290.00 = 2,088.00.
// §14.2: S 696.00 (600.00), F 464.00 (400.00), H 522.00 (450.00), P 58.00 (50.00) y S2 290.00 (250.00):
//   presupuesto 1 = 696.00 + 2 × 464.00 = 1,624.00; complementario = 522.00 + 290.00 + 2 × 58.00 = 928.00;
//   cierre = 696.00 + 464.00 + 522.00 + 58.00 + 290.00 = 2,030.00 (1,750.00 × 1.16); por pagar tras el anticipo = 2,030.00 − 1,000.00 = 1,030.00.
// §14.3: S 580.00 (500.00), R 290.00 (250.00) y Q 104.40 (90.00): 580.00 + 3 × 290.00 + 4 × 104.40 = 1,867.60 (1,610.00 × 1.16).
// Todo el dinero se compara en centavos enteros.
import { usuarioConOrigen } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, pesos, sql, todo } from './comun.mjs';

const R = {
  codigo: 'REC1-R',
  nombre: 'Balata trasera de ejemplo',
  precio: 290,
  existencia: 3,
  costo: 100,
  pide: 4,
  compra: 5,
};
const S = {
  codigo: 'REC1-S',
  nombre: 'Mano de obra de ejemplo',
  precio: 928,
  descripcion: 'Cambio de balatas traseras',
};
const TOTAL = cts(S.precio) + R.pide * cts(R.precio); // 208800 = 2,088.00
const UNIDAD = 'TAL-141';

// §14.2 (IT-1205). Códigos que no son prefijo uno de otro: la búsqueda del catálogo no confunde S con S2.
const E2 = {
  unidad: 'TAL-142',
  S: {
    codigo: 'REC2-MO1',
    nombre: 'Mano de obra 14.2 de ejemplo',
    precio: 696,
    descripcion: 'Revisión de frenos delanteros',
  },
  S2: {
    codigo: 'REC2-MO2',
    nombre: 'Ampliación 14.2 de ejemplo',
    precio: 290,
    descripcion: 'Purga del líquido de frenos',
  },
  F: {
    codigo: 'REC2-F',
    nombre: 'Disco de freno F de ejemplo',
    precio: 464,
    existencia: 1,
    costo: 200,
    pide: 2,
  },
  H: {
    codigo: 'REC2-H',
    nombre: 'Disco de freno H de ejemplo',
    precio: 522,
    existencia: 5,
    costo: 220,
  },
  P: {
    codigo: 'REC2-P',
    nombre: 'Pastilla P de ejemplo',
    precio: 58,
    existencia: 10,
    costo: 20,
    pide: 2,
  },
  anticipo: 1000,
};
const P1 = cts(E2.S.precio) + E2.F.pide * cts(E2.F.precio); // 162400 = 1,624.00
const COMPLEMENTARIO = cts(E2.H.precio) + cts(E2.S2.precio) + E2.P.pide * cts(E2.P.precio); // 92800 = 928.00
const TOTAL2 = // 203000 = 2,030.00: lo autorizado (2,552.00) menos la F sustituida y la P que sobró
  P1 + COMPLEMENTARIO - cts(E2.F.precio) - cts(E2.P.precio);
const ANTICIPO = cts(E2.anticipo); // 100000
const RESTO = TOTAL2 - ANTICIPO; // 103000 = 1,030.00

// §14.3 (IT-1231). Códigos propios, que no son prefijo de los de §14.1 y §14.2 ni uno de otro.
const E3 = {
  unidad: 'TAL-143',
  S: {
    codigo: 'REC3-MO1',
    nombre: 'Mano de obra 14.3 de ejemplo',
    precio: 580,
    descripcion: 'Cambio de amortiguadores',
  },
  R: {
    codigo: 'REC3-R',
    nombre: 'Amortiguador R de ejemplo',
    precio: 290,
    existencia: 2,
    costo: 100,
    pide: 3,
    compra: 1,
  },
  Q: {
    codigo: 'REC3-Q',
    nombre: 'Tornillería Q de ejemplo',
    precio: 104.4,
    existencia: 10,
    costo: 40,
    pide: 4,
  },
  anticipo: 500,
  motivo: { clave: 'TDES3', descripcion: 'El cliente desiste de la orden' },
};
const TOTAL3 = cts(E3.S.precio) + E3.R.pide * cts(E3.R.precio) + E3.Q.pide * cts(E3.Q.precio); // 186760 = 1,867.60
const ANTICIPO3 = cts(E3.anticipo); // 50000
// La Q que no regresa, a precio de §14 (sin IVA) y a precio de lista (con IVA): la autorización pide uno de los dos (ver comprobarE143).
const Q_SIN_IVA = cts(90); // 9000
const Q_LISTA = cts(E3.Q.precio); // 10440

/**
 * La tabla de §14.3: estado; R y Q en el vendible (existencia / reservado); `C · NR · P · F` de R y de Q, o, en el paso 10, la línea
 * cancelada con su consumida y su cobrada; movimientos de la orden; documentos de venta nuevos y el anticipo en poder del taller (centavos).
 */
const R4 = [2, 0, 1, 0];
const Q3 = [1, 0, 3, 0];
const R6 = [0, 2, 1, 0];
const TABLA3 = [
  [1, 'enEsperaRefaccion', [2, 2], [10, 4], [0, 0, 3, 1], [0, 0, 4, 0], 0, 0, 0],
  [2, 'enEsperaRefaccion', [2, 2], [10, 4], [0, 0, 3, 1], [0, 0, 4, 0], 0, 0, ANTICIPO3],
  [3, 'enEsperaRefaccion', [0, 0], [9, 3], [2, 0, 1, 1], Q3, 2, 0, ANTICIPO3],
  [4, 'enProceso', [1, 1], [9, 3], R4, Q3, 2, 0, ANTICIPO3],
  [5, 'enProceso', [1, 1], [9, 3], R4, Q3, 2, 0, ANTICIPO3],
  [6, 'enProceso', [3, 1], [9, 3], R6, Q3, 3, 0, ANTICIPO3],
  [7, 'enProceso', [3, 1], [9, 3], R6, Q3, 3, 0, ANTICIPO3],
  [8, 'enProceso', [3, 1], [9, 3], R6, Q3, 3, 0, ANTICIPO3],
  [9, 'enProceso', [3, 1], [9, 3], R6, Q3, 3, 0, 0],
  [
    10,
    'cancelada',
    [3, 0],
    [9, 0],
    { estado: 'cancelada', consumida: 0 },
    { estado: 'cancelada', consumida: 1, cobrada: 0 },
    3,
    0,
    0,
  ],
];

/**
 * La tabla de §14.2: estado; F, H y P en el vendible (existencia / reservado); `C · NR · P · F` de F («igual» repite el renglón
 * anterior); movimientos de la orden; documentos de venta nuevos y el dinero recibido en centavos (el anticipo, menos lo devuelto,
 * más lo cobrado del documento que no vino del anticipo: el anticipo aplicado no se cuenta dos veces).
 */
const F_ = [1, 1, 0, 0];
const TABLA2 = [
  [1, 'enEsperaRefaccion', [1, 1], [5, 0], [10, 0], [0, 0, 2, 1], 0, 0, 0],
  [2, 'enEsperaRefaccion', [1, 1], [5, 0], [10, 0], [0, 0, 2, 1], 0, 0, ANTICIPO],
  [3, 'enEsperaRefaccion', [0, 0], [5, 0], [10, 0], [1, 0, 1, 1], 1, 0, ANTICIPO],
  [4, 'enEsperaRefaccion', [0, 0], [5, 0], [10, 0], [1, 0, 1, 1], 1, 0, ANTICIPO],
  [5, 'enEsperaRefaccion', [0, 0], [5, 0], [10, 0], [1, 0, 1, 1], 1, 0, ANTICIPO],
  [6, 'enProceso', [0, 0], [5, 1], [10, 2], F_, 1, 0, ANTICIPO],
  [7, 'enProceso', [0, 0], [4, 0], [8, 0], F_, 3, 0, ANTICIPO],
  [8, 'enProceso', [0, 0], [4, 0], [9, 0], F_, 4, 0, ANTICIPO],
  [9, 'enControlCalidad', [0, 0], [4, 0], [9, 0], F_, 4, 0, ANTICIPO],
  [10, 'listaEntrega', [0, 0], [4, 0], [9, 0], F_, 4, 1, ANTICIPO],
  [11, 'listaEntrega', [0, 0], [4, 0], [9, 0], F_, 4, 1, TOTAL2],
  [12, 'entregada', [0, 0], [4, 0], [9, 0], F_, 4, 1, TOTAL2],
];

/**
 * La tabla de §14.1, renglón por renglón: estado, R en el vendible (existencia / reservado), R en el no vendible, `C · NR · P · F`
 * de la línea de R (null = «—»), movimientos de la orden, documentos con origen la orden y lo cobrado en centavos.
 */
const TABLA = [
  [1, 'recibida', 3, 0, 0, null, 0, 0, 0],
  [2, 'enDiagnostico', 3, 0, 0, null, 0, 0, 0],
  [3, 'presupuestada', 3, 0, 0, null, 0, 0, 0],
  [4, 'enEsperaRefaccion', 3, 3, 0, [0, 0, 4, 1], 0, 0, 0],
  [5, 'enEsperaRefaccion', 3, 3, 0, [0, 0, 4, 1], 0, 0, 0],
  [6, 'enEsperaRefaccion', 1, 1, 0, [2, 0, 2, 1], 1, 0, 0],
  [7, 'enEsperaRefaccion', 0, 0, 0, [3, 0, 1, 1], 2, 0, 0],
  [8, 'enEsperaRefaccion', 0, 0, 0, [3, 0, 1, 1], 2, 0, 0],
  [9, 'enEsperaRefaccion', 0, 0, 1, [2, 0, 2, 2], 3, 0, 0],
  [10, 'enEsperaRefaccion', 5, 0, 1, [2, 0, 2, 2], 3, 0, 0],
  [11, 'enProceso', 5, 2, 1, [2, 0, 2, 0], 3, 0, 0],
  [12, 'enProceso', 3, 0, 1, [4, 0, 0, 0], 4, 0, 0],
  [13, 'enControlCalidad', 3, 0, 1, [4, 0, 0, 0], 4, 0, 0],
  [14, 'enControlCalidad', 3, 0, 1, [4, 0, 0, 0], 4, 0, 0],
  [15, 'listaEntrega', 3, 0, 1, [4, 0, 0, 0], 4, 1, 0],
  [16, 'listaEntrega', 3, 0, 1, [4, 0, 0, 0], 4, 1, TOTAL],
  [17, 'entregada', 3, 0, 1, [4, 0, 0, 0], 4, 1, TOTAL],
];

export async function preparar(c, s, { estado }) {
  const admin = s.admin;
  const base = { admin, empresaId: s.empresaId };
  const asesor = await usuarioConOrigen(
    c,
    base,
    'Asesor de servicio',
    'asesor1',
    'Asesor de prueba',
  );
  const jefe = await usuarioConOrigen(
    c,
    base,
    'Jefe de taller',
    'jefe1',
    'Jefe de taller de prueba',
  );
  const mecanico = await usuarioConOrigen(c, base, 'Mecánico', 'mecanico1', 'Mecánico de prueba');
  const almacenista = await usuarioConOrigen(
    c,
    base,
    'Almacenista',
    'almacen1',
    'Almacenista de prueba',
  );
  const tecnico = await c.exigir([201], 'POST', '/tal/tecnicos', {
    token: admin,
    cuerpo: { usuarioId: mecanico.id, especialidades: 'Frenos' },
  });
  await c.exigir([201], 'POST', '/tal/bahias', {
    token: admin,
    cuerpo: { codigo: 'B1', nombre: 'Bahía B1' },
  });
  await c.exigir([200], 'PUT', '/core/parametros/tal.presupuesto_vigencia_dias', {
    token: admin,
    cuerpo: { nivel: 'empresa', valor: '15' },
  });
  // La misma lista de ingreso que `taller`: la recepción la pide en su paso «lista».
  await c.exigir([201], 'POST', '/tal/listas-verificacion', {
    token: admin,
    cuerpo: {
      nombre: 'Ingreso del ejemplo 14.1',
      momento: 'ingreso',
      tipoUnidadId: null,
      activa: true,
      puntos: [{ texto: 'Luces', tipoRespuesta: 'si_no', obligatorio: true }],
    },
  });
  // El almacén no vendible al que va la pieza defectuosa del paso 9.
  const noVendible = await c.exigir([201], 'POST', '/inv/almacenes', {
    token: admin,
    cuerpo: { clave: 'DANADOS', nombre: 'Piezas dañadas', tipo: 'noVendible' },
  });
  // Lo que pide la compra del paso 10 (por la API de COM, D2): proveedor y series de compra y de recepción, si la sucursal no las trae.
  const proveedor = await c.exigir([201], 'POST', '/ter/terceros', {
    token: admin,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: 'Proveedor Ficticio Taller SA',
      roles: ['proveedor'],
      confirmaDistinto: true,
    },
  });
  const series = await c.exigir([200], 'GET', '/core/series', { token: admin });
  const tipos = new Set(
    (series?.datos ?? series?.elementos ?? series ?? []).map((x) => x.tipoDocumento),
  );
  // §14.2: el anticipo de la caja lleva folio de `ven.anticipo` (IT-1205).
  for (const [tipoDocumento, prefijo] of [
    ['com.compra', 'CO-'],
    ['com.recepcion', 'RE-'],
    ['ven.anticipo', 'AN-'],
  ])
    if (!tipos.has(tipoDocumento))
      await c.exigir([201], 'POST', '/core/series', {
        token: admin,
        cuerpo: { tipoDocumento, prefijo, siguiente: 1, longitud: 5 },
      });
  // La unidad de la persona cliente sembrada.
  const tipo = await c.exigir([201], 'POST', '/ter/tipos-unidad', {
    token: admin,
    cuerpo: { clave: 'T-141', nombre: 'Tipo del ejemplo 14.1', medidaUso: 'kilometros' },
  });
  await c.exigir([201], 'POST', '/ter/unidades', {
    token: admin,
    cuerpo: {
      tipoUnidadId: tipo.id,
      identificador: UNIDAD,
      descripcion: 'Unidad ficticia del ejemplo 14.1',
      propietarioId: s.cliente.id,
    },
  });
  // R con 3 en existencia y S, mano de obra.
  const pieza = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: admin,
    cuerpo: {
      tipo: 'producto',
      codigo: R.codigo,
      nombre: R.nombre,
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: admin,
    cuerpo: { conceptoId: pieza.id, listaPrecioId: s.listaId, importe: R.precio },
  });
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: admin,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: pieza.id,
      almacenId: s.almacenId,
      cantidad: R.existencia,
      costoUnitario: R.costo,
      motivoId: s.motivoInvId,
      observaciones: 'Existencia inicial del ejemplo 14.1',
    },
  });
  const servicio = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: admin,
    cuerpo: {
      tipo: 'servicio',
      codigo: S.codigo,
      nombre: S.nombre,
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: admin,
    cuerpo: { conceptoId: servicio.id, listaPrecioId: s.listaId, importe: S.precio },
  });
  const e142 = await prepararE142(c, s, tipo.id);
  const e143 = await prepararE143(c, s, tipo.id);
  return {
    tokenTerminal: estado.tokenTerminal,
    acceso: {
      admin: { acceso: 'admin', contrasena: s.claveAdmin },
      asesor,
      jefe,
      mecanico,
      almacenista,
    },
    tecnicoId: tecnico.id,
    piezaId: pieza.id,
    almacenId: s.almacenId,
    noVendibleId: noVendible.id,
    noVendibleNombre: 'Piezas dañadas',
    proveedorId: proveedor.id,
    unidad: UNIDAD,
    pieza: { codigo: R.codigo, pide: R.pide, compra: R.compra, costo: R.costo },
    servicio: { codigo: S.codigo, descripcion: S.descripcion },
    total: pesos(TOTAL),
    e142,
    e143,
  };
}

/** Un concepto con su precio de lista (IVA incluido) y, si es producto, su existencia inicial en el vendible. */
async function concepto(c, s, tipo, x, nota = 'Existencia inicial del ejemplo 14.2') {
  const admin = s.admin;
  const creado = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: admin,
    cuerpo: {
      tipo,
      codigo: x.codigo,
      nombre: x.nombre,
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: admin,
    cuerpo: { conceptoId: creado.id, listaPrecioId: s.listaId, importe: x.precio },
  });
  if (x.existencia)
    await c.exigir([201], 'POST', '/inv/movimientos', {
      token: admin,
      cuerpo: {
        tipo: 'entrada_ajuste',
        conceptoId: creado.id,
        almacenId: s.almacenId,
        cantidad: x.existencia,
        costoUnitario: x.costo,
        motivoId: s.motivoInvId,
        observaciones: nota,
      },
    });
  return creado.id;
}

/**
 * §14.2 (IT-1205): su unidad, S y S2 (mano de obra), F con 1, H con 5 y P con 10, y H registrada como equivalente de F: así la
 * sustitución del paso 4 prueba lo que dice CP-TAL-67 (equivalente que cuesta más: no hereda la autorización).
 */
async function prepararE142(c, s, tipoUnidadId) {
  const admin = s.admin;
  await c.exigir([201], 'POST', '/ter/unidades', {
    token: admin,
    cuerpo: {
      tipoUnidadId,
      identificador: E2.unidad,
      descripcion: 'Unidad ficticia del ejemplo 14.2',
      propietarioId: s.cliente.id,
    },
  });
  const ids = {};
  for (const k of ['S', 'S2']) ids[k] = await concepto(c, s, 'servicio', E2[k]);
  for (const k of ['F', 'H', 'P']) ids[k] = await concepto(c, s, 'producto', E2[k]);
  await c.exigir([201], 'POST', `/cat/conceptos/${ids.F}/equivalencias`, {
    token: admin,
    cuerpo: { equivalenteId: ids.H, direccion: 'bidireccional' },
  });
  return {
    unidad: E2.unidad,
    ids,
    codigos: Object.fromEntries(['S', 'S2', 'F', 'H', 'P'].map((k) => [k, E2[k].codigo])),
    descripciones: { S: E2.S.descripcion, S2: E2.S2.descripcion },
    pide: { F: E2.F.pide, P: E2.P.pide },
    anticipo: pesos(ANTICIPO),
    presupuesto1: pesos(P1),
    complementario: pesos(COMPLEMENTARIO),
    total: pesos(TOTAL2),
    resto: pesos(RESTO),
  };
}

/**
 * §14.3 (IT-1231): su unidad, S (mano de obra), R con 2 y Q con 10, y el motivo con que la caja devuelve el anticipo del paso 9
 * (tipo `devolucionAnticipo`, por la API de catálogos de CORE).
 */
async function prepararE143(c, s, tipoUnidadId) {
  const admin = s.admin;
  await c.exigir([201], 'POST', '/ter/unidades', {
    token: admin,
    cuerpo: {
      tipoUnidadId,
      identificador: E3.unidad,
      descripcion: 'Unidad ficticia del ejemplo 14.3',
      propietarioId: s.cliente.id,
    },
  });
  const nota = 'Existencia inicial del ejemplo 14.3';
  const ids = { S: await concepto(c, s, 'servicio', E3.S, nota) };
  for (const k of ['R', 'Q']) ids[k] = await concepto(c, s, 'producto', E3[k], nota);
  await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: admin,
    cuerpo: { ...E3.motivo, tipo: 'devolucionAnticipo' },
  });
  return {
    unidad: E3.unidad,
    ids,
    codigos: Object.fromEntries(['S', 'R', 'Q'].map((k) => [k, E3[k].codigo])),
    descripcionS: E3.S.descripcion,
    pide: { R: E3.R.pide, Q: E3.Q.pide },
    compra: { cantidad: E3.R.compra, costo: E3.R.costo },
    anticipo: pesos(ANTICIPO3),
    motivoAnticipo: E3.motivo.descripcion,
    total: pesos(TOTAL3),
  };
}

/** «$1,234.50» -> centavos. */
const enCts = (t) => cts((t ?? '').replace(/[^\d.-]/g, '') || NaN);
const uno = (q) => Number(sql(q)[0]?.[0]);

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos ?? {};
  const pasos = D.pasos ?? [];
  const de = (n) => pasos.find((x) => x.paso === n);
  comprueba(
    'La orden se abrió por la pantalla y tiene folio',
    /\S/.test(D.folio ?? '') && Boolean(D.ordenId),
    todo(D.folio),
  );
  const orden = D.ordenId;
  const idSql = `UUID_TO_BIN('${orden}')`;

  // AC-1203-1: cada renglón de la tabla de §14.1 contra lo que la API dijo al terminar el paso.
  const comprobados = new Set();
  for (const [n, estado, ex, res, nv, linea, mov, docs, cobrado] of TABLA) {
    const x = de(n);
    comprueba(`Paso ${n}: lo anotó el guion`, Boolean(x), todo(pasos.map((p) => p.paso)));
    if (!x) continue;
    const e = `Paso ${n}: `;
    igual(e + 'estado de la orden', x.estado, estado);
    igual(e + 'R: existencia en el vendible', x.existencia, ex);
    igual(e + 'R: reservado en el vendible', x.reservado, res);
    igual(e + 'R: existencia en el no vendible', x.noVendible, nv);
    if (linea) {
      const l = x.lineaR ?? {};
      const p = l.autorizada - l.consumida - l.noRequerida;
      igual(
        e + 'R: C · NR · P · F',
        [l.consumida, l.noRequerida, p, l.porSurtir].join(' · '),
        linea.join(' · '),
      );
      igual(e + 'R: faltante = pendiente − reservada', l.porSurtir, p - l.reservada);
    }
    igual(e + 'movimientos de inventario de la orden', x.movimientos, mov);
    igual(e + 'documentos con origen la orden', x.documentos, docs);
    igual(e + 'cobrado (centavos)', x.cobrado, cobrado);
    comprobados.add(n);
  }
  // Ningún renglón se queda sin comprobar (si se quitara uno de TABLA, este falla).
  igual(
    'Tabla de §14.1: los 17 renglones comprobados',
    [...comprobados].join(','),
    Array.from({ length: 17 }, (_, i) => i + 1).join(','),
  );

  // Paso 3: el presupuesto es el de §14.1.
  igual('Paso 3: total del presupuesto en pantalla', enCts(D.presupuestoPantalla), TOTAL);
  const p1 = await c.exigir([200], 'GET', `/tal/ordenes/${orden}/presupuestos/1`, {
    token: s.admin,
  });
  igual('Paso 3: total del presupuesto en la API', cts(p1.total), TOTAL);

  // Paso 4: autorizada y, en la misma operación, en espera de refacción.
  igual(
    'Paso 4: un cambio autorizada → en_espera_refaccion en los eventos de la orden',
    uno(
      `SELECT COUNT(*) FROM tal_orden_evento WHERE orden_id = ${idSql} AND estado_anterior = 'autorizada' AND estado_nuevo = 'en_espera_refaccion'`,
    ),
    1,
  );

  // Paso 5: comenzar S no saca de la espera (avisa, no detiene).
  igual('Paso 5: la actividad de S quedó en curso', D.actividadEnCurso, true);

  // AC-1203-2: la cuarta entrega responde 422, la pantalla enseña el mensaje del servidor y todo sigue como en el paso 7.
  const c8 = D.cuarta ?? {};
  igual('Paso 8: la cuarta entrega responde 422', c8.estado, 422);
  comprueba('Paso 8: el servidor dio un mensaje', /\S/.test(c8.mensaje ?? ''), todo(c8));
  // La pantalla traduce por código (MENSAJES_SURTIDO): enseña el mensaje del servidor o el texto de su código, que lo cita.
  const pantalla = c8.pantalla ?? '';
  comprueba(
    'Paso 8: la pantalla enseña el rechazo del servidor (su mensaje o el texto de su código)',
    (/\S/.test(c8.mensaje ?? '') && pantalla.includes(c8.mensaje)) ||
      (/\S/.test(c8.codigo ?? '') && pantalla.includes(c8.codigo)),
    todo(c8),
  );
  const [p7, p8] = [de(7) ?? {}, de(8) ?? {}];
  comprueba(
    'Paso 8: se leyó la versión de la orden',
    Number.isInteger(p7.version),
    todo(p7.version),
  );
  igual('Paso 8: la versión de la orden no cambió', p8.version, p7.version);
  for (const k of [
    'estado',
    'existencia',
    'reservado',
    'noVendible',
    'movimientos',
    'movimientosTodos',
  ])
    igual(`Paso 8: «${k}» igual que en el paso 7`, p8[k], p7[k]);
  igual('Paso 8: la línea de R igual que en el paso 7', todo(p8.lineaR), todo(p7.lineaR));
  igual('Paso 8: «Mov.» sigue en 2', p8.movimientos, 2);

  // Paso 9: dañada, al no vendible, con reposición.
  igual('Paso 9: la devolución se hizo por la pantalla', D.devolucion?.hecha, true);

  // Paso 10: la compra de 5 R entró por la API de COM (no es pantalla de Taller; IT-582 D2).
  igual('Paso 10: compra registrada por la API de COM', D.compra?.compra, 201);
  igual('Paso 10: recepción completa por la API de COM', D.compra?.recepcion, 201);

  // Paso 11: quién completó la reserva.
  comprueba(
    'Paso 11: la reserva la completó la tarea o «Completar reservas»',
    ['tarea', 'botón'].includes(D.completadoPor),
    todo(D.completadoPor),
  );

  // Paso 15: un documento por 2,088.00, con 1 × S y 4 × R surtidas por la orden.
  const cierre = D.cierre ?? {};
  igual('Paso 15: total del cierre en pantalla', enCts(D.cierrePantalla), TOTAL);
  igual('Paso 15: total del documento en la respuesta del cierre', cts(cierre.total), TOTAL);
  igual('Paso 15: saldo por pagar al cerrar', cts(cierre.saldoPorPagar), TOTAL);
  igual('Paso 15: R cobrada 4', de(15)?.lineaR?.cobrada, R.pide);
  // AC-1203-4 y M4: un solo documento con origen la orden, por 2,088.00.
  const docs = sql(
    `SELECT BIN_TO_UUID(id), total, saldo_por_pagar FROM ven_documento WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
  );
  igual('Base: un solo documento con origen la orden', docs.length, 1);
  const doc = docs[0] ?? [];
  igual('Base: el documento es el del cierre', doc[0], cierre.id);
  igual('Base: total del documento 2,088.00', cts(doc[1]), TOTAL);
  igual('Base: el documento ya no tiene saldo', cts(doc[2]), 0);
  igual(
    'Base: el documento lleva 4 × R surtidas por la orden',
    uno(
      `SELECT COUNT(*) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('${doc[0]}') AND origen_linea_id = UUID_TO_BIN('${D.lineaR}') AND cantidad = 4 AND surtida_por_origen = 1`,
    ),
    1,
  );
  igual(
    'Base: el documento lleva 1 × S',
    uno(
      `SELECT COUNT(*) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('${doc[0]}') AND origen_linea_id = UUID_TO_BIN('${D.lineaS}') AND cantidad = 1 AND surtida_por_origen = 0`,
    ),
    1,
  );
  igual(
    'Base: R consumida 4 y cobrada 4',
    uno(
      `SELECT COUNT(*) FROM tal_orden_linea WHERE id = UUID_TO_BIN('${D.lineaR}') AND cantidad_cobrada = 4 AND cantidad_consumida = 4`,
    ),
    1,
  );

  // Paso 16 y AC-1203-4: el cobro no mueve inventario (antes = paso 15, después = paso 16).
  const [antes, despues] = [de(15) ?? {}, de(16) ?? {}];
  for (const k of ['existencia', 'reservado', 'noVendible', 'movimientos', 'movimientosTodos'])
    igual(`Cobro: «${k}» igual antes y después`, despues[k], antes[k]);
  comprueba(
    'Cobro: se leyeron los movimientos de R de todo origen',
    Number.isInteger(antes.movimientosTodos),
    todo(antes.movimientosTodos),
  );
  igual('Cobro: total del cobro en pantalla', enCts(D.cobroPantalla), TOTAL);
  const pagado = sql(
    `SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${doc[0]}') AND estado = 'confirmado'`,
  )[0]?.[0];
  igual('Base: lo cobrado es 2,088.00', cts(pagado), TOTAL);

  // AC-1203-3, «Cuadra»: 3 + 5 − 5 = 3 en el vendible y 1 en el no vendible; salieron 5, regresó 1, se consumieron y cobraron 4.
  const suma = (t) =>
    Number(
      sql(
        `SELECT COALESCE(SUM(cantidad), 0) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('${extra.piezaId}') AND origen_tipo LIKE 'tal%' AND tipo LIKE '${t}%'`,
      )[0]?.[0],
    );
  igual('Cuadra: salieron 5 por la orden', suma('salida'), 5);
  igual('Cuadra: regresó 1', suma('entrada'), 1);
  igual(
    'Cuadra: cuatro movimientos de la orden',
    uno(
      `SELECT COUNT(*) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('${extra.piezaId}') AND origen_tipo LIKE 'tal%'`,
    ),
    4,
  );
  const saldo = async (almacen) =>
    (
      await c.exigir([200], 'GET', `/inv/saldos?conceptoId=${extra.piezaId}&almacenId=${almacen}`, {
        token: s.admin,
      })
    ).datos?.[0] ?? {};
  const [vendible, danadas] = [await saldo(extra.almacenId), await saldo(extra.noVendibleId)];
  igual('Cuadra: 3 en el vendible', Number(vendible.existencia ?? 0), 3);
  igual('Cuadra: nada reservado', Number(vendible.reservado ?? 0), 0);
  igual('Cuadra: 1 en el no vendible', Number(danadas.existencia ?? 0), 1);
  comprueba(
    'Base: la reserva de R quedó consumida',
    uno(
      `SELECT COUNT(*) FROM inv_reserva WHERE origen_linea_id = UUID_TO_BIN('${D.lineaR}') AND estado = 'consumida'`,
    ) >= 1,
  );
  igual(
    'Base: una entrega de la unidad',
    uno(`SELECT COUNT(*) FROM tal_entrega WHERE orden_id = ${idSql}`),
    1,
  );

  // §14.2 (IT-1205), con la misma corrida: la orden de §14.1 ya se entregó.
  await comprobarE142({ c, s, D: D.e142 ?? {}, extra: extra.e142 ?? {} });

  // §14.3 (IT-1231): después de §14.2, en la misma corrida.
  await comprobarE143({
    c,
    s,
    D: D.e143 ?? {},
    extra: extra.e143 ?? {},
    jefeId: extra.acceso?.jefe?.id,
  });

  limpieza(v, 'Taller, ejemplos 14.1, 14.2 y 14.3');
}

const cnfp = (l) =>
  l ? [l.consumida, l.noRequerida, l.autorizada - l.consumida - l.noRequerida, l.porSurtir] : null;

/** §14.2: cada renglón de la tabla contra lo que la API dijo al terminar el paso, y los criterios AC-1205-2 a 4. */
async function comprobarE142({ c, s, D, extra }) {
  const pasos = D.pasos ?? [];
  const de = (n) => pasos.find((x) => x.paso === n);
  comprueba(
    '14.2: la orden se abrió por la pantalla y tiene folio',
    /\S/.test(D.folio ?? '') && Boolean(D.ordenId),
    todo(D.folio),
  );
  const idSql = `UUID_TO_BIN('${D.ordenId}')`;
  const eventos = (anterior, nuevo) =>
    uno(
      `SELECT COUNT(*) FROM tal_orden_evento WHERE orden_id = ${idSql}` +
        (anterior ? ` AND estado_anterior = '${anterior}'` : '') +
        ` AND estado_nuevo = '${nuevo}'`,
    );
  comprueba(
    '14.2: se contaron los documentos de venta antes de empezar',
    Number.isInteger(D.documentosAntes),
    todo(D.documentosAntes),
  );

  // AC-1205-1: los 12 renglones.
  const comprobados = new Set();
  for (const [n, estado, f, h, pz, lineaF, mov, docs, dinero] of TABLA2) {
    const x = de(n);
    comprueba(`14.2 paso ${n}: lo anotó el guion`, Boolean(x), todo(pasos.map((p) => p.paso)));
    if (!x) continue;
    const e = `14.2 paso ${n}: `;
    igual(e + 'estado de la orden', x.estado, estado);
    for (const [k, [ex, res]] of [
      ['F', f],
      ['H', h],
      ['P', pz],
    ]) {
      igual(
        e + `${k}: existencia / reservado en el vendible`,
        todo(x.piezas?.[k]),
        todo([ex, res]),
      );
    }
    const l = x.lineas?.F;
    igual(e + 'F: C · NR · P · F', (cnfp(l) ?? []).join(' · '), lineaF.join(' · '));
    if (l) igual(e + 'F: faltante = pendiente − reservada', l.porSurtir, cnfp(l)[2] - l.reservada);
    igual(e + 'movimientos de inventario de la orden', x.movimientos, mov);
    igual(e + 'documentos de venta nuevos', x.documentos - D.documentosAntes, docs);
    igual(e + 'dinero recibido (centavos)', x.dinero, dinero);
    comprobados.add(n);
  }
  igual(
    'Tabla de §14.2: los 12 renglones comprobados',
    [...comprobados].join(','),
    Array.from({ length: 12 }, (_, i) => i + 1).join(','),
  );

  // Paso 1: presupuesto 1 por 1,624.00, autorizado; F reserva la que hay y la orden espera la otra.
  igual('14.2 paso 1: total del presupuesto 1 en pantalla', enCts(D.presupuestoPantalla), P1);
  const p1 = await c.exigir([200], 'GET', `/tal/ordenes/${D.ordenId}/presupuestos/1`, {
    token: s.admin,
  });
  igual('14.2 paso 1: total del presupuesto 1 en la API', cts(p1.total), P1);
  igual(
    '14.2 paso 1: un cambio autorizada → en_espera_refaccion',
    eventos('autorizada', 'en_espera_refaccion'),
    1,
  );

  // Paso 2: el anticipo se recibió en caja a nombre de la orden, buscada por su folio.
  const a = D.anticipo ?? {};
  comprueba(
    '14.2 paso 2: la caja eligió la orden por su folio, con la insignia «Taller»',
    /Taller/.test(a.ordenElegida ?? '') && (a.ordenElegida ?? '').includes(D.folio ?? '\u0000'),
    todo(a),
  );
  igual(
    '14.2 paso 2: importe del cobro del anticipo en pantalla',
    enCts(a.cobroPantalla),
    ANTICIPO,
  );
  const anticipos = sql(
    `SELECT BIN_TO_UUID(id), importe FROM ven_anticipo WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
  );
  igual('14.2 base: un anticipo con origen la orden', anticipos.length, 1);
  const anticipoId = anticipos[0]?.[0];
  igual('14.2 base: anticipo de 1,000.00', cts(anticipos[0]?.[1]), ANTICIPO);
  igual(
    '14.2 base: la caja recibió 1,000.00 del anticipo',
    cts(
      sql(
        `SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${anticipoId}') AND estado = 'confirmado'`,
      )[0]?.[0],
    ),
    ANTICIPO,
  );

  // Paso 3: S comenzada.
  igual('14.2 paso 3: la actividad de S quedó en curso', D.actividadEnCurso, true);

  // Paso 4 y CP-TAL-67: H es equivalente registrada pero cuesta más: no hereda, queda propuesta en un complementario.
  const sus = D.sustitucion ?? {};
  igual('14.2 paso 4: respuesta de la sustitución', sus.estado, 201);
  igual('14.2 paso 4: la sustitución no hereda la autorización', sus.hereda, false);
  igual('14.2 paso 4: la línea nueva nace «propuesta»', sus.estadoLinea, 'propuesta');
  const h4 = de(4)?.lineas?.H ?? {};
  igual('14.2 paso 4: H propuesta en la orden', h4.estado, 'propuesta');
  igual('14.2 paso 4: H sustituye a F', h4.sustituyeAId, de(4)?.lineas?.F?.lineaId);
  igual('14.2 paso 4: H es la línea de la sustitución', h4.lineaId, sus.lineaNueva);
  igual(
    '14.2 paso 4: la orden marca el complementario pendiente',
    de(4)?.complementarioPendiente,
    true,
  );
  comprueba(
    '14.2 paso 4: la ficha avisa «Trabajo adicional por autorizar»',
    /Trabajo adicional por autorizar/.test(D.avisoFicha ?? ''),
    todo(D.avisoFicha),
  );
  comprueba(
    '14.2 paso 4: la tarjeta del tablero avisa «Trabajo adicional por autorizar»',
    /Trabajo adicional por autorizar/.test(D.avisoTablero ?? ''),
    todo(D.avisoTablero),
  );

  // Paso 5 y AC-1205-2: la ampliación entra en el MISMO complementario (928.00) y la orden no regresa a presupuestada.
  igual(
    '14.2 paso 5: total del complementario en pantalla',
    enCts(D.complementarioPantalla),
    COMPLEMENTARIO,
  );
  const p2 = await c.exigir([200], 'GET', `/tal/ordenes/${D.ordenId}/presupuestos/2`, {
    token: s.admin,
  });
  igual('14.2 paso 5: el presupuesto 2 es el complementario', p2.esComplementario, true);
  igual('14.2 paso 5: total del complementario en la API', cts(p2.total), COMPLEMENTARIO);
  igual(
    '14.2 paso 5: un solo complementario (la ampliación entró en el de la sustitución)',
    uno(`SELECT COUNT(*) FROM tal_presupuesto WHERE orden_id = ${idSql} AND es_complementario = 1`),
    1,
  );
  igual(
    'AC-1205-2: la orden sigue en espera al enviar el complementario',
    de(5)?.estado,
    'enEsperaRefaccion',
  );
  igual(
    'AC-1205-2: la orden entró una sola vez a presupuestada (el presupuesto 1)',
    eventos(null, 'presupuestada'),
    1,
  );

  // Paso 6 y AC-1205-2 (M1): al autorizar, F suma 1 no requerida y la orden pasa a en_proceso.
  igual('AC-1205-2: paso 6, F suma 1 no requerida', de(6)?.lineas?.F?.noRequerida, 1);
  igual('AC-1205-2: paso 6, F ya no tiene faltante', de(6)?.lineas?.F?.porSurtir, 0);
  igual('AC-1205-2: paso 6, la orden pasa a en_proceso', de(6)?.estado, 'enProceso');
  igual(
    'AC-1205-2: un cambio en_espera_refaccion → en_proceso al autorizar',
    eventos('en_espera_refaccion', 'en_proceso'),
    1,
  );
  igual(
    '14.2 paso 6: H autorizada 1 y reservada 1',
    todo([de(6)?.lineas?.H?.autorizada, de(6)?.lineas?.H?.reservada]),
    todo([1, 1]),
  );
  igual(
    '14.2 paso 6: P autorizada 2 y reservada 2',
    todo([de(6)?.lineas?.P?.autorizada, de(6)?.lineas?.P?.reservada]),
    todo([2, 2]),
  );

  // Paso 7.
  igual('14.2 paso 7: H consumida 1', de(7)?.lineas?.H?.consumida, 1);
  igual('14.2 paso 7: P consumida 2', de(7)?.lineas?.P?.consumida, 2);

  // Paso 8 y AC-1205-3 (M3): la P que sobró vuelve SIN reposición: P 1 · 1 · 0 · 0 y la orden no cae en espera.
  igual('AC-1205-3: la devolución se hizo sin reposición', D.devolucion?.reponer, 'no');
  igual(
    'AC-1205-3: paso 8, P: C · NR · P · F',
    (cnfp(de(8)?.lineas?.P) ?? []).join(' · '),
    '1 · 1 · 0 · 0',
  );
  igual('AC-1205-3: paso 8, nada de P reservado', de(8)?.piezas?.P?.[1], 0);
  igual('AC-1205-3: paso 8, la orden sigue en en_proceso', de(8)?.estado, 'enProceso');
  igual(
    'AC-1205-3: la orden no volvió a caer en espera',
    eventos('en_proceso', 'en_espera_refaccion'),
    0,
  );

  // Paso 9.
  igual('14.2 paso 9: S y S2 terminadas', D.actividadesTerminadas, 2);

  // Paso 10 y AC-1205-4 (M2): un documento por 2,030.00 con el anticipo aplicado: por pagar 1,030.00.
  const cierre = D.cierre ?? {};
  igual('14.2 paso 10: total del cierre en pantalla', enCts(D.cierrePantalla), TOTAL2);
  igual('14.2 paso 10: por pagar en pantalla antes de cerrar', enCts(D.porPagarPantalla), RESTO);
  igual('14.2 paso 10: total del documento en la respuesta del cierre', cts(cierre.total), TOTAL2);
  igual(
    'AC-1205-4: por pagar al cerrar, con el anticipo aplicado',
    cts(cierre.saldoPorPagar),
    RESTO,
  );
  igual('AC-1205-4: anticipo aplicado en el cierre', cts(cierre.anticipoAplicado), ANTICIPO);
  igual('14.2 paso 10: F cobrada 1', de(10)?.lineas?.F?.cobrada, 1);
  igual('14.2 paso 10: P cobrada 1', de(10)?.lineas?.P?.cobrada, 1);
  igual('14.2 paso 10: H cobrada 1', de(10)?.lineas?.H?.cobrada, 1);
  igual('14.2 paso 10: al anticipo no le queda saldo', de(10)?.anticipo?.saldo, 0);
  const docs = sql(
    `SELECT BIN_TO_UUID(id), total, saldo_por_pagar FROM ven_documento WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
  );
  igual('AC-1205-4: un solo documento con origen la orden', docs.length, 1);
  const doc = docs[0] ?? [];
  igual('AC-1205-4: el documento es el del cierre', doc[0], cierre.id);
  igual('AC-1205-4: total del documento 2,030.00', cts(doc[1]), TOTAL2);
  igual(
    'AC-1205-4: el anticipo se aplicó al documento por 1,000.00',
    cts(
      sql(
        `SELECT COALESCE(SUM(importe), 0) FROM ven_anticipo_aplicacion WHERE anticipo_id = UUID_TO_BIN('${anticipoId}') AND documento_id = UUID_TO_BIN('${doc[0]}') AND tipo = 'aplicacion' AND compensa_a_id IS NULL`,
      )[0]?.[0],
    ),
    ANTICIPO,
  );
  igual(
    '14.2 base: el documento lleva 5 líneas (S, F, H, P y S2)',
    uno(`SELECT COUNT(*) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('${doc[0]}')`),
    5,
  );

  // Paso 11 y AC-1205-4 (M4): se cobra el resto, saldo 0, y el cobro no mueve inventario.
  igual('14.2 paso 11: importe del cobro en pantalla', enCts(D.cobroPantalla), RESTO);
  igual('14.2 paso 11: la caja no ofreció anticipos (ya se aplicó)', D.ofrecioAnticipos, false);
  igual('AC-1205-4: el documento ya no tiene saldo', cts(doc[2]), 0);
  igual(
    'AC-1205-4: lo cobrado del documento en caja es 1,030.00',
    cts(
      sql(
        `SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${doc[0]}') AND estado = 'confirmado'`,
      )[0]?.[0],
    ),
    RESTO,
  );
  const [antes, despues] = [de(10) ?? {}, de(11) ?? {}];
  for (const k of ['F', 'H', 'P'])
    igual(
      `AC-1205-4: cobro, ${k} igual antes y después`,
      todo(despues.piezas?.[k]),
      todo(antes.piezas?.[k]),
    );
  for (const k of ['movimientos', 'movimientosTodos'])
    igual(`AC-1205-4: cobro, «${k}» igual antes y después`, despues[k], antes[k]);
  comprueba(
    'AC-1205-4: se leyeron los movimientos de F, H y P de todo origen',
    Number.isInteger(antes.movimientosTodos),
    todo(antes.movimientosTodos),
  );

  // «Cuadra» de §14.2: salieron 1 F, 1 H y 2 P; regresó 1 P; quedan 0, 4 y 9, nada reservado.
  const ids = extra.ids ?? {};
  const suma = (id, t) =>
    Number(
      sql(
        `SELECT COALESCE(SUM(cantidad), 0) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('${id}') AND origen_tipo LIKE 'tal%' AND tipo LIKE '${t}%'`,
      )[0]?.[0],
    );
  for (const [k, sale, entra, queda] of [
    ['F', 1, 0, 0],
    ['H', 1, 0, 4],
    ['P', 2, 1, 9],
  ]) {
    igual(`14.2 cuadra: salieron ${sale} ${k}`, suma(ids[k], 'salida'), sale);
    igual(`14.2 cuadra: regresaron ${entra} ${k}`, suma(ids[k], 'entrada'), entra);
    const sal =
      (
        await c.exigir([200], 'GET', `/inv/saldos?conceptoId=${ids[k]}&almacenId=${s.almacenId}`, {
          token: s.admin,
        })
      ).datos?.[0] ?? {};
    igual(`14.2 cuadra: ${queda} ${k} en el vendible`, Number(sal.existencia ?? 0), queda);
    igual(`14.2 cuadra: nada de ${k} reservado`, Number(sal.reservado ?? 0), 0);
  }
  igual(
    '14.2 base: una entrega de la unidad',
    uno(`SELECT COUNT(*) FROM tal_entrega WHERE orden_id = ${idSql}`),
    1,
  );
}

/** §14.3 (IT-1231): cada renglón de la tabla contra lo que la API dijo al terminar el paso, y los criterios AC-1231-1 a 3. */
async function comprobarE143({ c, s, D, extra, jefeId }) {
  const pasos = D.pasos ?? [];
  const de = (n) => pasos.find((x) => x.paso === n);
  comprueba(
    '14.3: la orden se abrió por la pantalla y tiene folio',
    /\S/.test(D.folio ?? '') && Boolean(D.ordenId),
    todo(D.folio),
  );
  const idSql = `UUID_TO_BIN('${D.ordenId}')`;
  const eventos = (anterior, nuevo) =>
    uno(
      `SELECT COUNT(*) FROM tal_orden_evento WHERE orden_id = ${idSql} AND estado_anterior = '${anterior}' AND estado_nuevo = '${nuevo}'`,
    );
  comprueba(
    '14.3: se contaron los documentos de venta antes de empezar',
    Number.isInteger(D.documentosAntes),
    todo(D.documentosAntes),
  );

  // AC-1231-1: los 10 renglones, en todas sus columnas.
  const comprobados = new Set();
  for (const [n, estado, r, q, lineaR, lineaQ, mov, docs, anticipo] of TABLA3) {
    const x = de(n);
    comprueba(`14.3 paso ${n}: lo anotó el guion`, Boolean(x), todo(pasos.map((p) => p.paso)));
    if (!x) continue;
    const e = `14.3 paso ${n}: `;
    igual(e + 'estado de la orden', x.estado, estado);
    for (const [k, [ex, res]] of [
      ['R', r],
      ['Q', q],
    ])
      igual(
        e + `${k}: existencia / reservado en el vendible`,
        todo(x.piezas?.[k]),
        todo([ex, res]),
      );
    for (const [k, esperado] of [
      ['R', lineaR],
      ['Q', lineaQ],
    ]) {
      const l = x.lineas?.[k];
      if (Array.isArray(esperado)) {
        igual(e + `${k}: C · NR · P · F`, (cnfp(l) ?? []).join(' · '), esperado.join(' · '));
        if (l)
          igual(
            e + `${k}: faltante = pendiente − reservada`,
            l.porSurtir,
            cnfp(l)[2] - l.reservada,
          );
      } else
        for (const [campo, valor] of Object.entries(esperado))
          igual(e + `${k}: línea, «${campo}»`, l?.[campo], valor);
    }
    igual(e + 'movimientos de inventario de la orden', x.movimientos, mov);
    igual(e + 'documentos de venta nuevos', x.documentos - D.documentosAntes, docs);
    igual(e + 'anticipo en poder del taller (centavos)', x.anticipo?.enPoder, anticipo);
    comprobados.add(n);
  }
  igual(
    'Tabla de §14.3: los 10 renglones comprobados',
    [...comprobados].join(','),
    Array.from({ length: 10 }, (_, i) => i + 1).join(','),
  );

  // Paso 1: el presupuesto es el de §14.3 (1,867.60) y la autorización deja la orden en espera en la misma operación.
  igual('14.3 paso 1: total del presupuesto en pantalla', enCts(D.presupuestoPantalla), TOTAL3);
  const p1 = await c.exigir([200], 'GET', `/tal/ordenes/${D.ordenId}/presupuestos/1`, {
    token: s.admin,
  });
  igual('14.3 paso 1: total del presupuesto en la API', cts(p1.total), TOTAL3);
  igual(
    '14.3 paso 1: un cambio autorizada → en_espera_refaccion',
    eventos('autorizada', 'en_espera_refaccion'),
    1,
  );
  igual('14.3 paso 1: el responsable quedó asignado', D.responsable, true);

  // Paso 2: el anticipo se recibió en caja a nombre de la orden, buscada por su folio.
  const a = D.anticipo ?? {};
  comprueba(
    '14.3 paso 2: la caja eligió la orden por su folio, con la insignia «Taller»',
    /Taller/.test(a.ordenElegida ?? '') && (a.ordenElegida ?? '').includes(D.folio ?? '\u0000'),
    todo(a),
  );
  igual(
    '14.3 paso 2: importe del cobro del anticipo en pantalla',
    enCts(a.cobroPantalla),
    ANTICIPO3,
  );
  const anticipos = sql(
    `SELECT BIN_TO_UUID(id), importe, folio FROM ven_anticipo WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
  );
  igual('14.3 base: un anticipo con origen la orden', anticipos.length, 1);
  const anticipoId = anticipos[0]?.[0];
  igual('14.3 base: anticipo de 500.00', cts(anticipos[0]?.[1]), ANTICIPO3);
  igual(
    '14.3 base: la caja recibió 500.00 del anticipo',
    cts(
      sql(
        // Solo los cobros: la devolución del paso 9 es un pago negativo sobre el mismo anticipo.
        `SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${anticipoId}') AND estado = 'confirmado' AND importe > 0`,
      )[0]?.[0],
    ),
    ANTICIPO3,
  );

  // Pasos 3 a 10: nadie comienza el trabajo; la orden no tiene actividades.
  igual(
    '14.3: la orden no tiene actividades (nadie comenzó el trabajo)',
    uno(`SELECT COUNT(*) FROM tal_actividad WHERE orden_id = ${idSql}`),
    0,
  );

  // Paso 4: llega 1 × R por COM y se reserva; la orden sale de la espera.
  igual('14.3 paso 4: compra registrada por la API de COM', D.compra?.compra, 201);
  igual('14.3 paso 4: recepción completa por la API de COM', D.compra?.recepcion, 201);
  comprueba(
    '14.3 paso 4: la reserva la completó la tarea o «Completar reservas»',
    ['tarea', 'botón'].includes(D.completadoPor),
    todo(D.completadoPor),
  );
  igual(
    '14.3 paso 4: un cambio en_espera_refaccion → en_proceso',
    eventos('en_espera_refaccion', 'en_proceso'),
    1,
  );

  // AC-1231-2: los dos intentos de cancelar (pasos 5 y 8) responden 422 con su código, la pantalla lo dice y nada cambia.
  const igualQueAntes = (n) => {
    const [antes, ahora] = [de(n - 1) ?? {}, de(n) ?? {}];
    comprueba(
      `AC-1231-2: paso ${n}, se leyó la versión de la orden`,
      Number.isInteger(antes.version),
      todo(antes.version),
    );
    for (const k of [
      'estado',
      'version',
      'piezas',
      'lineas',
      'movimientos',
      'movimientosTodos',
      'documentos',
      'anticipo',
    ])
      igual(
        `AC-1231-2: paso ${n}, «${k}» igual que en el paso ${n - 1}`,
        todo(ahora[k]),
        todo(antes[k]),
      );
  };
  const intento = (n, x, codigo) => {
    x = x ?? {};
    igual(`AC-1231-2: paso ${n}, cancelar responde 422`, x.estado, 422);
    igual(`AC-1231-2: paso ${n}, código ${codigo}`, x.codigo, codigo);
    comprueba(
      `AC-1231-2: paso ${n}, la pantalla enseña el rechazo (mensaje del servidor o su código)`,
      (/\S/.test(x.mensaje ?? '') && (x.pantalla ?? '').includes(x.mensaje)) ||
        (/\S/.test(x.codigo ?? '') && (x.pantalla ?? '').includes(x.codigo)),
      todo(x),
    );
  };
  const c5 = D.cancelar5 ?? {};
  intento(5, c5, 'BR-TAL-017');
  const sin = Object.fromEntries((c5.lineas ?? []).map((l) => [l.codigo, Number(l.sinClasificar)]));
  igual(
    'AC-1231-2: paso 5, sin resolver 2 × R y 1 × Q',
    todo([sin[extra.codigos?.R], sin[extra.codigos?.Q], Object.keys(sin).length]),
    todo([2, 1, 2]),
  );
  comprueba(
    'AC-1231-2: paso 5, la pantalla enseña R y Q sin clasificar',
    [extra.codigos?.R, extra.codigos?.Q].every((k) => k && (c5.sinClasificar ?? '').includes(k)),
    todo(c5.sinClasificar),
  );
  igualQueAntes(5);
  const c8 = D.cancelar8 ?? {};
  intento(8, c8, 'tal.orden.anticipo_pendiente');
  const folioAnticipo = anticipos[0]?.[2];
  comprueba(
    'AC-1231-2: paso 8, el servidor da el folio del anticipo con saldo',
    Boolean(folioAnticipo) && (c8.folios ?? []).includes(folioAnticipo),
    todo([c8.folios, folioAnticipo]),
  );
  comprueba(
    'AC-1231-2: paso 8, la pantalla enseña el folio del anticipo',
    Boolean(folioAnticipo) && (c8.anticiposPantalla ?? '').includes(folioAnticipo),
    todo(c8.anticiposPantalla),
  );
  igualQueAntes(8);
  igual('AC-1231-2: paso 8, «Mov.» sigue en 3', de(8)?.movimientos, 3);

  // Paso 6: R vuelve SIN reposición al vendible.
  igual('14.3 paso 6: la devolución se hizo sin reposición', D.devolucion?.reponer, 'no');
  igual('14.3 paso 6: la devolución volvió al vendible', D.devolucion?.condicion, 'vendible');

  // Paso 7: Q, cargo interno con autorización de otra persona (428 y su reenvío).
  const k7 = D.clasificacion ?? {};
  igual('14.3 paso 7: la clasificación pidió autorización (428)', k7.pide?.estado, 428);
  comprueba(
    '14.3 paso 7: la autorización es por la Q que no regresa (90.00 de §14, o 104.40 de lista)',
    [Q_SIN_IVA, Q_LISTA].includes(cts(k7.pide?.valorSolicitado)),
    todo(k7.pide),
  );
  igual('14.3 paso 7: la clasificación quedó (200)', k7.hecha?.estado, 200);
  const consumos = k7.hecha?.consumos ?? [];
  igual('14.3 paso 7: un consumo clasificado', consumos.length, 1);
  const lq = de(7)?.lineas?.Q?.lineaId;
  igual(
    '14.3 paso 7: Q, 1, cargo interno',
    todo([consumos[0]?.lineaId, Number(consumos[0]?.cantidad), consumos[0]?.clasificacion]),
    todo([lq, 1, 'cargoInterno']),
  );
  igual(
    '14.3 paso 7: con la autorización que se pidió',
    consumos[0]?.autorizacionId,
    k7.pide?.solicitudId,
  );
  comprueba(
    '14.3 paso 7: la pantalla dice que se clasificó',
    /clasificado/i.test(k7.pantalla ?? ''),
    todo(k7.pantalla),
  );

  // Paso 9: la caja devuelve el anticipo en dinero; nunca se aplicó a un documento.
  comprueba(
    '14.3 paso 9: la caja avisó la devolución',
    /\S/.test(D.devolucionAnticipo?.aviso ?? ''),
    todo(D.devolucionAnticipo),
  );
  igual('14.3 paso 9: saldo del anticipo en pantalla', enCts(D.devolucionAnticipo?.saldo), 0);
  const movsAnticipo = sql(
    `SELECT tipo, COALESCE(SUM(importe), 0), COALESCE(SUM(importe_reembolsado), 0) FROM ven_anticipo_aplicacion WHERE anticipo_id = UUID_TO_BIN('${anticipoId}') AND compensa_a_id IS NULL GROUP BY tipo`,
  );
  const porTipo = Object.fromEntries(movsAnticipo.map(([t, i, r]) => [t, [cts(i), cts(r)]]));
  igual(
    '14.3 base: el anticipo se devolvió completo en dinero',
    todo(porTipo.devolucion),
    todo([ANTICIPO3, ANTICIPO3]),
  );
  igual('14.3 base: el anticipo nunca se aplicó a un documento', porTipo.aplicacion?.[0] ?? 0, 0);

  // Paso 10: cancelada; R sin consumo; Q con su consumo de 1, sin cobrar; se soltaron las reservas y el taller.
  igual('14.3 paso 10: cancelar responde 200', D.cancelar10?.estado, 200);
  comprueba(
    '14.3 paso 10: la ficha enseña la cancelación con su motivo',
    /Cancelada/.test(D.cancelar10?.pantalla ?? '') &&
      (D.cancelar10?.pantalla ?? '').includes(D.cancelar10?.motivo ?? '\u0000'),
    todo(D.cancelar10),
  );
  const [lr, lr10] = [de(1)?.lineas?.R?.lineaId, de(10)?.lineas?.R?.lineaId];
  igual('14.3 paso 10: la línea de R es la misma', lr10, lr);
  igual(
    'Base: R cancelada sin consumo',
    uno(
      `SELECT COUNT(*) FROM tal_orden_linea WHERE id = UUID_TO_BIN('${lr}') AND estado = 'cancelada' AND cantidad_consumida = 0`,
    ),
    1,
  );
  igual(
    'Base: Q cancelada, consumida 1, cobrada 0',
    uno(
      `SELECT COUNT(*) FROM tal_orden_linea WHERE id = UUID_TO_BIN('${lq}') AND estado = 'cancelada' AND cantidad_consumida = 1 AND cantidad_cobrada = 0`,
    ),
    1,
  );
  igual(
    'Base: ninguna línea de la orden quedó sin cancelar',
    uno(`SELECT COUNT(*) FROM tal_orden_linea WHERE orden_id = ${idSql} AND estado <> 'cancelada'`),
    0,
  );
  igual(
    'Base: un cambio en_proceso → cancelada',
    uno(
      `SELECT COUNT(*) FROM tal_orden_evento WHERE orden_id = ${idSql} AND accion = 'cancelar' AND estado_anterior = 'en_proceso' AND estado_nuevo = 'cancelada'`,
    ),
    1,
  );
  // M1: las reservas se soltaron (además de R y Q en 0 reservado en el renglón 10).
  igual(
    'Base: ninguna reserva activa con origen la orden',
    uno(`SELECT COUNT(*) FROM inv_reserva WHERE origen_id = ${idSql} AND estado = 'activa'`),
    0,
  );
  igual(
    'Base: la cancelación soltó al técnico y la bahía',
    uno(`SELECT COUNT(*) FROM tal_asignacion WHERE orden_id = ${idSql} AND hasta IS NULL`),
    0,
  );

  // AC-1231-3 (M3), «Cuadra»: ningún documento comercial ni cobro con origen la orden.
  igual(
    'AC-1231-3: ningún documento con origen la orden',
    uno(
      `SELECT COUNT(*) FROM ven_documento WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
    ),
    0,
  );
  igual(
    'AC-1231-3: ningún cobro de un documento de la orden',
    uno(
      `SELECT COUNT(*) FROM pos_pago WHERE pagado_id IN (SELECT id FROM ven_documento WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql})`,
    ),
    0,
  );
  igual(
    'AC-1231-3: nada cobrado en las líneas de la orden',
    uno(`SELECT COUNT(*) FROM tal_orden_linea WHERE orden_id = ${idSql} AND cantidad_cobrada <> 0`),
    0,
  );
  // R: 2 + 1 de compra, las 3 en el almacén; Q: 10 − 1 = 9.
  const ids = extra.ids ?? {};
  const suma = (id, t) =>
    Number(
      sql(
        `SELECT COALESCE(SUM(cantidad), 0) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('${id}') AND origen_tipo LIKE 'tal%' AND tipo LIKE '${t}%'`,
      )[0]?.[0],
    );
  for (const [k, sale, entra, queda] of [
    ['R', 2, 2, 3],
    ['Q', 1, 0, 9],
  ]) {
    igual(`AC-1231-3: salieron ${sale} ${k} por la orden`, suma(ids[k], 'salida'), sale);
    igual(`AC-1231-3: regresaron ${entra} ${k}`, suma(ids[k], 'entrada'), entra);
    const sal =
      (
        await c.exigir([200], 'GET', `/inv/saldos?conceptoId=${ids[k]}&almacenId=${s.almacenId}`, {
          token: s.admin,
        })
      ).datos?.[0] ?? {};
    igual(`AC-1231-3: ${queda} ${k} en el vendible`, Number(sal.existencia ?? 0), queda);
    igual(`AC-1231-3: nada de ${k} reservado`, Number(sal.reservado ?? 0), 0);
  }
  // La Q que falta: cargo interno de 1, con autorización (de otra persona), motivo y responsable.
  const nc = sql(
    `SELECT clasificacion, cantidad, BIN_TO_UUID(autorizacion_id), motivo, BIN_TO_UUID(creado_por) FROM tal_consumo_no_cobrado WHERE orden_id = ${idSql}`,
  );
  igual('AC-1231-3: un consumo no cobrado en la orden', nc.length, 1);
  const [clas, cant, autId, motivo, responsable] = nc[0] ?? [];
  igual(
    'AC-1231-3: la Q que falta es cargo interno de 1',
    todo([clas, Number(cant)]),
    todo(['cargo_interno', 1]),
  );
  igual('AC-1231-3: con la autorización del paso 7', autId, k7.pide?.solicitudId);
  comprueba('AC-1231-3: con su motivo', /\S/.test(motivo ?? ''), todo(motivo));
  igual('AC-1231-3: con su responsable (el jefe de taller)', responsable, jefeId);
  const aut = sql(
    `SELECT accion, estado, BIN_TO_UUID(autorizador_id), BIN_TO_UUID(solicitante_id) FROM core_autorizacion WHERE id = UUID_TO_BIN('${autId}')`,
  )[0];
  igual(
    'AC-1231-3: la autorización es la de consumo no cobrado',
    aut?.[0],
    'tal.consumo_no_cobrado.autorizar',
  );
  comprueba(
    'AC-1231-3: la autorización quedó aprobada y usada',
    ['aprobada', 'usada'].includes(aut?.[1]),
    todo(aut),
  );
  igual('AC-1231-3: la aprobó el supervisor', aut?.[2], s.supervisor?.id);
  comprueba(
    'AC-1231-3: quien autorizó no es quien pidió',
    Boolean(aut?.[2]) && aut?.[2] !== aut?.[3],
    todo(aut),
  );
}
