// RECORRIDO DE EJEMPLO §14.1 DE TALLER (IT-1203; SPEC-TAL-001 §H, OC-28; SPEC-TAL-004 §14.1): lo que se prepara y lo que se comprueba tras
// el guion del navegador (`navegador/taller-ejemplos.mjs`). Orden normal, con surtido parcial y una pieza que se repone, por las pantallas.
// TODO es inventado. Nada se siembra por SQL: personas (roles de origen), unidad, piezas, almacén no vendible y parámetros salen de la API.
// La lista de mostrador trae el IVA incluido: S 928.00 (800.00 + 16 %) y R 290.00 (250.00 + 16 %), así el total es el de §14.1:
// 1 × 928.00 + 4 × 290.00 = 1,800.00 + 288.00 = 2,088.00. Todo el dinero se compara en centavos enteros.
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
  for (const [tipoDocumento, prefijo] of [
    ['com.compra', 'CO-'],
    ['com.recepcion', 'RE-'],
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
      "SELECT COUNT(*) FROM tal_orden_evento WHERE estado_anterior = 'autorizada' AND estado_nuevo = 'en_espera_refaccion'",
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

  limpieza(v, 'Taller, ejemplo 14.1');
}
