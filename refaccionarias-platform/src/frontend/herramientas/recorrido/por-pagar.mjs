// RECORRIDO DE POR PAGAR (IT-1230; SPEC-FIN-002 §5.1, §5.2, §6 flujos 1 a 5, §7 RP-FIN-01 a 05): la preparación por la API y lo
// que se comprueba tras el guion `navegador/por-pagar.mjs`. Proveedor, documentos e importes inventados. El dinero se compara en
// centavos enteros y sin tolerancia: la pantalla, la API (leída por el guion tras cada paso y aquí al final) y el cálculo propio.
// Los documentos por pagar nacen como en el producto: dos facturas del proveedor registradas en COM (`RegistrarDocumentoAsync`, §5.1).
import { randomUUID } from 'node:crypto';
import { copiaDeRol, usuarioConClave, usuarioConOrigen } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, pesos, todo } from './comun.mjs';

export const PROVEEDOR = 'Proveedora de Cuentas Inventada SA';
const ZONA = 'America/Mexico_City'; // la del navegador del recorrido (recorrido.mjs)

/** Dos facturas: cantidad × costo (centavos) es el subtotal exacto de lo recibido; más impuestos. Vencen a 20 y 35 días. */
export const DOCUMENTOS = [
  {
    folio: 'FPP-1230-A',
    remision: 'REM-1230-A',
    cantidad: 4,
    costo: 25037,
    impuestos: 16024,
    vence: 20,
  },
  {
    folio: 'FPP-1230-B',
    remision: 'REM-1230-B',
    cantidad: 3,
    costo: 41219,
    impuestos: 19785,
    vence: 35,
  },
];
const totalDe = (d) => d.cantidad * d.costo + d.impuestos;

/** El cálculo propio, en centavos. */
export const M = (() => {
  const i1 = totalDe(DOCUMENTOS[0]); // 1,161.72
  const i2 = totalDe(DOCUMENTOS[1]); // 1,434.42
  const parcial = 51739; // 517.39 al documento 2
  const resto = i2 - parcial; // 917.03: lo que se debe tras el pago
  return { i1, i2, parcial, pago: i1 + parcial, resto, excedido: resto + 1 };
})();

/** «Hoy» en la zona del recorrido, más `dias`, como AAAA-MM-DD. */
export function diaEn(dias = 0, ahora = new Date()) {
  const [a, m, d] = new Intl.DateTimeFormat('en-CA', { timeZone: ZONA })
    .format(ahora)
    .split('-')
    .map(Number);
  return new Date(Date.UTC(a, m - 1, d + dias)).toISOString().slice(0, 10);
}

/** El día del equipo (zona del recorrido) de un instante de la API, como lo pinta el estado de cuenta. */
const diaDe = (instante) => diaEn(0, new Date(instante));

export async function preparar(c, s) {
  const t = s.admin;
  const proveedor = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: PROVEEDOR,
      roles: ['proveedor'],
      confirmaDistinto: true,
    },
  });
  await c.exigir([201], 'POST', '/com/productos-proveedor', {
    token: t,
    cuerpo: {
      proveedorId: proveedor.id,
      conceptoId: s.producto.id,
      codigoProveedor: 'PP-1230',
      esPrincipal: true,
    },
  });
  const motivo = (clave, descripcion, tipo) =>
    c.exigir([201], 'POST', '/core/catalogos/motivos', {
      token: t,
      cuerpo: { clave, descripcion, tipo },
    });
  // Catálogos sin semilla (las pantallas lo dicen si faltan): forma de pago, motivo de reversa y motivo de cancelación en COM.
  const forma = await motivo('TPP', 'Transferencia inventada', 'formaPagoProveedor');
  const reversa = await motivo('RPP', 'Pago capturado por error', 'reversaPagoProveedor');
  const cancelacion = await motivo(
    'CPP',
    'Documento capturado por error',
    'cancelacionDocumentoProveedor',
  );

  // Cada documento: una compra, su recepción completa y la factura del proveedor que la cita (FIN crea el documento por pagar).
  const documentos = [];
  for (const d of DOCUMENTOS) {
    const compraId = randomUUID();
    const lineaId = randomUUID();
    await c.exigir([201], 'POST', '/com/compras', {
      token: t,
      cuerpo: {
        compraId,
        proveedorId: proveedor.id,
        documentoProveedor: d.remision,
        almacenId: s.almacenId,
        lineas: [
          {
            lineaId,
            conceptoId: s.producto.id,
            cantidad: d.cantidad,
            costoUnitario: d.costo / 100,
          },
        ],
      },
    });
    const recepcionId = randomUUID();
    await c.exigir([201], 'POST', `/com/compras/${compraId}/recepciones`, {
      token: t,
      cuerpo: {
        recepcionId,
        almacenId: s.almacenId,
        lineas: [
          {
            recepcionLineaId: randomUUID(),
            compraLineaId: lineaId,
            cantidadRecibida: d.cantidad,
            cantidadDanada: 0,
          },
        ],
      },
    });
    const documentoId = randomUUID();
    const com = await c.exigir([201], 'POST', '/com/documentos-proveedor', {
      token: t,
      cuerpo: {
        documentoId,
        tipo: 'factura',
        proveedorId: proveedor.id,
        folioProveedor: d.folio,
        fechaDocumento: diaEn(-5),
        vence: diaEn(d.vence),
        subtotal: (d.cantidad * d.costo) / 100,
        impuestos: d.impuestos / 100,
        origenes: [{ tipo: 'com.recepcion', id: recepcionId }],
      },
    });
    if (!com.porPagarId)
      throw new Error(`La factura ${d.folio} no creó documento por pagar: ¿FIN deshabilitado?`);
    documentos.push({
      folio: d.folio,
      comId: documentoId,
      porPagarId: com.porPagarId,
      importe: pesos(totalDe(d)),
    });
  }

  // Quien paga: copia del rol de origen Administrativo (trae `fin.cxp.administrar`), más un rol con `fin.cxp.autorizar_reversa`
  // (para que el rechazo de su propia autorización sea BR-CORE-011 y no la falta de permiso) y `com.documento_proveedor.registrar`
  // (para intentar cancelar el documento en Compras). Quien autoriza: copia del Administrador de empresa.
  const pagador = await usuarioConOrigen(c, s, 'Administrativo', 'pagador1', 'Pagador de prueba');
  const extraPagador = await c.exigir([201], 'POST', '/core/roles', {
    token: t,
    cuerpo: {
      nombre: 'Reversa y documentos de prueba',
      permisos: [
        { permiso: 'fin.cxp.autorizar_reversa', limite: null },
        { permiso: 'com.documento_proveedor.registrar', limite: null },
      ],
    },
  });
  await c.exigir([201], 'POST', `/core/usuarios/${pagador.id}/asignaciones`, {
    token: t,
    cuerpo: { rolId: extraPagador.id, tipoAlcance: 'empresa', alcanceId: s.empresaId },
  });
  const copia = await copiaDeRol(c, s, 'Administrador de empresa', 'Copia autorizacxp1');
  const autorizador = await usuarioConClave(
    c,
    t,
    s.empresaId,
    'autorizacxp1',
    'Autorizador de por pagar',
    copia.id,
  );

  return {
    proveedor: { id: proveedor.id, nombre: PROVEEDOR },
    documentos,
    pagador,
    autorizador,
    formaPago: forma.descripcion ?? 'Transferencia inventada',
    motivoReversa: reversa.descripcion ?? 'Pago capturado por error',
    motivoCancelacion: cancelacion.descripcion ?? 'Documento capturado por error',
    montos: {
      parcial: pesos(M.parcial),
      pago: pesos(M.pago),
      excedido: pesos(M.excedido),
    },
    fechaProgramada: diaEn(10),
    hoy: diaEn(0),
  };
}

// ---- Comprobaciones ----

/** «$1,161.72» (o un número de la API) a centavos; lo que no es importe queda NaN y no iguala a nada. */
export const enCts = (x) =>
  typeof x === 'number' ? cts(x) : cts((x ?? '').replace(/[^\d.-]/g, '') || NaN);

/** Exacto al centavo: enteros y la misma cifra (AC-1230-1; M1 lo afloja). */
export const mismoCentavo = (nombre, real, esperado) =>
  comprueba(
    nombre,
    Number.isInteger(real) && Number.isInteger(esperado) && real === esperado,
    `real=${Number.isInteger(real) ? pesos(real) : real} esperado=${Number.isInteger(esperado) ? pesos(esperado) : esperado}`,
  );

/** RP-FIN-01: importe − Σ aplicaciones vigentes (las de pago o saldo a favor que ninguna reversa compensa). */
export function saldoPorLibro(doc) {
  const apps = doc?.aplicaciones ?? [];
  const compensadas = new Set(apps.filter((a) => a.tipo === 'reversa').map((a) => a.compensaAId));
  const vigentes = apps.filter(
    (a) => !['reversa', 'cancelacion'].includes(a.tipo) && !compensadas.has(a.id),
  );
  return enCts(doc?.importe) - vigentes.reduce((s, a) => s + enCts(a.importe), 0);
}

/** Lo que no debe cambiar ante un rechazo: saldos, estados, versiones y aplicaciones de cada documento; pagos; el documento de COM. */
const huella = (f) =>
  JSON.stringify({
    docs: (f?.docs ?? []).map((d) => ({
      id: d.id,
      saldo: enCts(d.saldo),
      estado: d.estado,
      version: d.version,
      aplicaciones: (d.aplicaciones ?? []).map((a) => a.id),
    })),
    pagos: (f?.pagos ?? []).map((p) => ({ id: p.id, estado: p.estado, version: p.version })),
    com1: f?.com1 ? { estado: f.com1.estado, version: f.com1.version } : null,
  });

function sinCambio(nombre, antes, despues) {
  comprueba(
    `${nombre}: las lecturas de la API existen`,
    !!antes?.docs?.length && !!despues?.docs?.length && !antes.error && !despues.error,
    todo({ antes: antes?.error, despues: despues?.error }),
  );
  const a = huella(antes);
  const d = huella(despues);
  comprueba(
    `${nombre}: la API no cambió (saldos, estados, versiones, aplicaciones, pagos y documento de COM)`,
    a === d,
    `antes=${a.slice(0, 600)} despues=${d.slice(0, 600)}`,
  );
}

const ETIQUETA_MOVIMIENTO = {
  cargo: 'Documento por pagar',
  pago: 'Pago',
  saldoFavor: 'Saldo a favor aplicado',
  cancelacion: 'Cancelación',
  reversa: 'Reversa',
};
const REFERENCIA = { 'com.documento_proveedor': 'Documento del proveedor' };

/** AC-1230-4: el estado de cuenta en pantalla contra la API, fila por fila (M4 lo reduce al saldo final). */
function estadoDeCuenta(nombre, pantalla, api) {
  if (!pantalla || !api) {
    comprueba(`${nombre}: hay pantalla y respuesta de la API`, false, todo({ pantalla, api }));
    return;
  }
  mismoCentavo(
    `${nombre}: saldo final en pantalla = API`,
    enCts(pantalla.saldoFinal),
    enCts(api.saldoFinal),
  );
  mismoCentavo(
    `${nombre}: saldo inicial en pantalla = API`,
    enCts(pantalla.saldoInicial),
    enCts(api.saldoInicial),
  );
  const filas = pantalla.filas ?? [];
  const movs = api.movimientos ?? [];
  igual(`${nombre}: filas en pantalla = movimientos de la API`, filas.length, movs.length);
  movs.forEach((m, i) => {
    const f = filas[i] ?? {};
    const esperado = {
      fecha: diaDe(m.fecha),
      tipo: ETIQUETA_MOVIMIENTO[m.tipo] ?? m.tipo,
      folio: m.documento?.folio ?? '',
      referencia: m.referencia ? (REFERENCIA[m.referencia] ?? m.referencia) : '',
    };
    const real = { fecha: f.fecha, tipo: f.tipo, folio: f.folio, referencia: f.referencia };
    comprueba(
      `${nombre}, fila ${i + 1}: fecha, movimiento, folio y referencia = API`,
      JSON.stringify(real) === JSON.stringify(esperado),
      `real=${todo(real)} esperado=${todo(esperado)}`,
    );
    const vacioEsCero = (t) => ((t ?? '').trim() === '' ? 0 : enCts(t));
    mismoCentavo(`${nombre}, fila ${i + 1}: cargo`, vacioEsCero(f.cargo), enCts(m.cargo));
    mismoCentavo(`${nombre}, fila ${i + 1}: abono`, vacioEsCero(f.abono), enCts(m.abono));
    mismoCentavo(`${nombre}, fila ${i + 1}: saldo corrido`, enCts(f.saldo), enCts(m.saldo));
  });
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos ?? {};
  const A = D.api ?? {};
  const P = D.pantalla ?? {};
  const [d1, d2] = extra.documentos;
  const doc = (foto, x) => (foto?.docs ?? []).find((d) => d.id === x.porPagarId);
  // La reversa es total (RP-FIN-04): devuelve los DOS documentos a su saldo anterior al pago. M3 lo deja en [d1].
  const revertidos = [d1, d2];
  const aplicado = { [d1.folio]: M.i1, [d2.folio]: M.parcial };
  const antesDelPago = { [d1.folio]: M.i1, [d2.folio]: M.i2 };
  const tras = (x) => (revertidos.includes(x) ? antesDelPago[x.folio] : null);

  // 1. AC-1230-1: tras cada paso, saldo en pantalla = API = importe − Σ aplicaciones vigentes = cálculo propio, al centavo.
  const esperados = {
    inicio: [M.i1, M.i2],
    programado: [M.i1, M.i2],
    pagado: [0, M.resto],
    excedido: [0, M.resto],
    cancelacion: [0, M.resto],
    revertido: [tras(d1), tras(d2)],
  };
  for (const [paso, [e1, e2]] of Object.entries(esperados)) {
    for (const [x, e] of [
      [d1, e1],
      [d2, e2],
    ]) {
      const api = doc(A[paso], x);
      const enPantalla = P[paso]?.[x.folio];
      comprueba(`${paso} ${x.folio}: la API se leyó`, !!api, todo(A[paso]?.error ?? A[paso]));
      mismoCentavo(
        `${paso} ${x.folio}: importe en pantalla = API`,
        enCts(enPantalla?.importe),
        enCts(api?.importe),
      );
      mismoCentavo(
        `${paso} ${x.folio}: saldo en pantalla = API`,
        enCts(enPantalla?.saldo),
        enCts(api?.saldo),
      );
      mismoCentavo(
        `${paso} ${x.folio}: saldo de la API = importe − Σ aplicaciones vigentes`,
        enCts(api?.saldo),
        saldoPorLibro(api),
      );
      if (e !== null)
        mismoCentavo(`${paso} ${x.folio}: saldo = cálculo propio`, enCts(api?.saldo), e);
    }
  }
  // Las lecturas intermedias (antes y después de cada rechazo) también cumplen RP-FIN-01.
  for (const paso of ['antesExcedido', 'antesCancelacion', 'antesReversa', 'reversaPropia'])
    for (const x of [d1, d2]) {
      const api = doc(A[paso], x);
      mismoCentavo(
        `${paso} ${x.folio}: saldo de la API = importe − Σ aplicaciones vigentes`,
        enCts(api?.saldo),
        saldoPorLibro(api),
      );
    }
  // Al final, la API leída aquí (no por el guion) dice lo mismo que la última lectura del guion.
  for (const x of [d1, d2]) {
    const r = await c.llamar('GET', `/fin/por-pagar/${x.porPagarId}`, { token: s.admin });
    igual(`Final ${x.folio}: GET del documento`, r.estado, 200);
    mismoCentavo(
      `Final ${x.folio}: saldo de la API = última lectura del guion`,
      enCts(r.cuerpo?.saldo),
      enCts(doc(A.revertido, x)?.saldo),
    );
    mismoCentavo(
      `Final ${x.folio}: saldo = importe − Σ aplicaciones vigentes`,
      enCts(r.cuerpo?.saldo),
      saldoPorLibro(r.cuerpo),
    );
    igual(`Final ${x.folio}: estado`, r.cuerpo?.estado, 'abierto');
  }
  const pagado1 = doc(A.pagado, d1);
  igual('Tras pagar, el documento 1 queda saldado', pagado1?.estado, 'saldado');

  // (a) Programación: la fecha escrita se guarda, una imposible no se manda y el filtro con calendario la encuentra.
  const prog = D.programacion ?? {};
  // Falla de producto pendiente, ya pasada al coordinador: «Fecha de pago programada» y «Fecha del pago» no tienen calendario
  // (la regla pide calendario + escritura). La ficha la anota y no arregla la pantalla: aquí se informa, no se cuenta como falla.
  if (!prog.calendarioEnDetalle || !D.calendarioEnPago)
    console.log(
      `PENDIENTE (falla de producto, no del recorrido): campos de fecha sin calendario en por pagar: detalle=${prog.calendarioEnDetalle ?? '?'} pago=${D.calendarioEnPago ?? '?'}`,
    );
  comprueba(
    'Programar: una fecha imposible se rechaza en pantalla sin enviar',
    /fecha real/i.test(prog.errorImposible ?? '') && prog.envioConImposible === 0,
    todo(prog),
  );
  igual(
    'Programar: la API guarda la fecha del documento 1',
    doc(A.programado, d1)?.fechaProgramada?.slice(0, 10),
    extra.fechaProgramada,
  );
  igual(
    'Programar: el documento 2 sigue sin programar',
    doc(A.programado, d2)?.fechaProgramada ?? null,
    null,
  );
  comprueba(
    'Programar: la versión del documento 1 sube y el saldo no cambia',
    doc(A.programado, d1)?.version > doc(A.inicio, d1)?.version &&
      enCts(doc(A.programado, d1)?.saldo) === enCts(doc(A.inicio, d1)?.saldo),
    todo({ antes: doc(A.inicio, d1)?.version, despues: doc(A.programado, d1)?.version }),
  );
  igual('Programar: la pantalla del detalle dice la fecha', prog.enDetalle, extra.fechaProgramada);
  igual(
    'Filtro «Programado hasta» con el calendario: el campo queda escrito',
    prog.calendarioEscribe,
    extra.fechaProgramada,
  );
  igual('Filtro «Programado hasta»: solo el documento 1', todo(prog.conFiltro), todo([d1.folio]));
  igual(
    'Filtro «Programado hasta» vacío: vuelven los dos',
    todo([...(prog.sinFiltro ?? [])].sort()),
    todo([d1.folio, d2.folio].sort()),
  );

  // (b) Un pago, dos aplicaciones.
  const pago = (A.pagado?.pagos ?? [])[0];
  igual('Un solo pago registrado', (A.pagado?.pagos ?? []).length, 1);
  mismoCentavo('Importe del pago (1,161.72 + 517.39)', enCts(pago?.importe), M.pago);
  const apps = pago?.aplicaciones ?? [];
  igual('El pago tiene dos aplicaciones', apps.length, 2);
  mismoCentavo(
    'Aplicación al documento 1 (completo)',
    enCts(apps.find((a) => a.documentoPorPagarId === d1.porPagarId)?.importe),
    M.i1,
  );
  mismoCentavo(
    'Aplicación al documento 2 (parcial)',
    enCts(apps.find((a) => a.documentoPorPagarId === d2.porPagarId)?.importe),
    M.parcial,
  );
  igual('Respuesta del registro del pago', D.registro?.estado, 201);

  // 2. AC-1230-2 (c): el pago que excede lo debido. M2 quita este bloque.
  const ex = D.excedido ?? {};
  comprueba(
    'Pago excedido: el reparto mayor que el saldo lo frena la pantalla sin enviar',
    ex.local?.envios === 0 && /mayor que su saldo/i.test(ex.local?.texto ?? ''),
    todo(ex.local),
  );
  igual('Pago excedido: el servidor responde 422', ex.estado, 422);
  igual('Pago excedido: código', ex.cuerpo?.codigo, 'fin.pago_proveedor.excede_adeudo');
  mismoCentavo('Pago excedido: el servidor dice lo que se debe', enCts(ex.cuerpo?.adeudo), M.resto);
  comprueba(
    'Pago excedido: la pantalla dice el mensaje del servidor y lo que se debe',
    /mayor que lo que se debe/i.test(ex.pantalla ?? '') &&
      (ex.pantalla ?? '').includes(`$${pesos(M.resto)}`),
    ex.pantalla,
  );
  sinCambio('Pago excedido', A.antesExcedido, A.excedido);

  // AC-1230-2 (d): cancelar en COM el documento 1, que tiene aplicaciones (RP-FIN-05).
  const ca = D.cancelacion ?? {};
  igual('Cancelar con aplicaciones: el servidor responde 422', ca.estado, 422);
  igual(
    'Cancelar con aplicaciones: código',
    ca.cuerpo?.codigo,
    'com.documento_proveedor.con_pagos',
  );
  comprueba(
    'Cancelar con aplicaciones: la pantalla lo dice',
    /pagos o aplicaciones/i.test(ca.pantalla ?? ''),
    ca.pantalla,
  );
  sinCambio('Cancelar con aplicaciones', A.antesCancelacion, A.cancelacion);
  igual(
    'Cancelar con aplicaciones: el documento de COM sigue vigente',
    A.cancelacion?.com1?.estado,
    'vigente',
  );

  // 3. AC-1230-3: sin otra persona no hay reversa; con ella, la reversa es total. M3 la acepta parcial.
  const rp = D.reversaPropia ?? {};
  igual('Reversa: pedirla responde 428', D.reversaPedida?.estado, 428);
  igual('Reversa autorizada por quien la pide: 422', rp.estado, 422);
  igual(
    'Reversa autorizada por quien la pide: código',
    rp.cuerpo?.codigo,
    'core.autorizacion.autoautorizacion_no_permitida',
  );
  comprueba(
    'Reversa autorizada por quien la pide: la pantalla lo dice',
    /propia solicitud|Nadie autoriza la excepción que solicitó/i.test(rp.pantalla ?? ''),
    rp.pantalla,
  );
  sinCambio('Reversa sin otra persona', A.antesReversa, A.reversaPropia);
  igual(
    'Reversa sin otra persona: el pago sigue vigente',
    (A.reversaPropia?.pagos ?? [])[0]?.estado,
    'vigente',
  );
  igual('Reversa: la aprobación de la otra persona responde 200', D.reversaAutorizada?.estado, 200);
  igual('Reversa: el reintento con la autorización responde 200', D.reversaHecha?.estado, 200);
  const revertido = (A.revertido?.pagos ?? [])[0];
  igual('Reversa: el pago queda revertido', revertido?.estado, 'revertido');
  for (const x of revertidos) {
    mismoCentavo(
      `Reversa total ${x.folio}: vuelve a su saldo antes del pago`,
      enCts(doc(A.revertido, x)?.saldo),
      enCts(doc(A.programado, x)?.saldo),
    );
    const lista = doc(A.revertido, x)?.aplicaciones ?? [];
    const pagos = lista.filter((a) => a.tipo === 'pago');
    const reversas = lista.filter((a) => a.tipo === 'reversa');
    comprueba(
      `Reversa total ${x.folio}: cada aplicación del pago tiene su reversa por el mismo importe`,
      pagos.length === 1 &&
        reversas.length === 1 &&
        reversas[0].compensaAId === pagos[0].id &&
        enCts(reversas[0].importe) === enCts(pagos[0].importe),
      todo(lista.map((a) => [a.tipo, a.importe, a.compensaAId ?? null])),
    );
  }
  comprueba(
    'Reversa total: ningún documento conserva aplicaciones vigentes',
    revertidos.every(
      (x) => saldoPorLibro(doc(A.revertido, x)) === enCts(doc(A.revertido, x)?.importe),
    ),
    '',
  );

  // 4. AC-1230-4: el estado de cuenta, fila por fila, contra la API con la misma consulta que hizo la pantalla.
  const tPagador = (await c.iniciarSesion(extra.pagador.acceso, extra.pagador.contrasena)).token;
  for (const [clave, nombre] of [
    ['sinPeriodo', 'Estado de cuenta sin periodo'],
    ['conPeriodo', 'Estado de cuenta con periodo (calendario y escritura)'],
  ]) {
    const e = D.estadoCuenta?.[clave];
    comprueba(
      `${nombre}: la pantalla consultó al proveedor`,
      !!e?.ruta && e.ruta.includes(extra.proveedor.id),
      todo(e?.ruta),
    );
    const r = e?.ruta ? await c.llamar('GET', e.ruta, { token: tPagador }) : { estado: 0 };
    igual(`${nombre}: GET del estado de cuenta`, r.estado, 200);
    estadoDeCuenta(nombre, e, r.cuerpo);
    if (clave === 'sinPeriodo') {
      const movs = r.cuerpo?.movimientos ?? [];
      igual(
        `${nombre}: tipos (dos cargos, dos pagos y dos reversas)`,
        todo(movs.map((m) => m.tipo).sort()),
        todo(['cargo', 'cargo', 'pago', 'pago', ...revertidos.map(() => 'reversa')].sort()),
      );
      mismoCentavo(`${nombre}: saldo inicial sin periodo`, enCts(r.cuerpo?.saldoInicial), 0);
      mismoCentavo(
        `${nombre}: saldo final = 1,161.72 + 1,434.42 menos lo que siga pagado (todo revertido: nada)`,
        enCts(r.cuerpo?.saldoFinal),
        [d1, d2].reduce(
          (t, x) => t + antesDelPago[x.folio] - (tras(x) === null ? aplicado[x.folio] : 0),
          0,
        ),
      );
      const suma = movs.reduce((t, m) => t + enCts(m.cargo) - enCts(m.abono), 0);
      mismoCentavo(
        `${nombre}: saldo final = inicial + Σ cargos − Σ abonos`,
        enCts(r.cuerpo?.saldoFinal),
        enCts(r.cuerpo?.saldoInicial) + suma,
      );
    }
  }

  limpieza(v, 'Por pagar');
}
