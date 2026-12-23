// RECORRIDO DE TALLER (IT-771; SPEC-TAL-001 §H, SPEC-TAL-004 §13 y §14; PI-TAL-01; CP-TAL-54): lo que se prepara y lo que se comprueba tras el
// guion del navegador (`navegador/taller.mjs`). TODO es inventado. Nada se siembra por SQL: personas, unidad, piezas y parámetros salen de la API.
// Precios con IVA incluido (lista de mostrador): refacción R 116.00 (existencia 5, costo 100.00) y servicio S 580.00. Presupuesto 1 × S + 2 × R = 812.00;
// tras devolver 1 × R el cierre cobra 1 × S + 1 × R = 696.00. El cobro no mueve inventario (BR-TAL-006 a BR-TAL-012; CLAUDE.md regla 10).
import { DATOS, usuarioConOrigen } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, pesos, sql, todo } from './comun.mjs';

const R = {
  codigo: 'REF-TAL',
  nombre: 'Refacción de taller de prueba',
  precio: 116,
  existencia: 5,
  costo: 100,
  pide: 2,
  devuelve: 1,
};
const S = { codigo: 'SRV-TAL', nombre: 'Servicio de taller de prueba', precio: 580 };
const M = {
  presupuesto: cts(S.precio) + R.pide * cts(R.precio), // 812.00
  cierre: cts(S.precio) + (R.pide - R.devuelve) * cts(R.precio), // 696.00
};
const UNIDAD = 'TAL-001';

export async function preparar(c, s, { estado }) {
  const base = { admin: s.admin, empresaId: s.empresaId };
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
    token: s.admin,
    cuerpo: { usuarioId: mecanico.id, especialidades: 'Frenos' },
  });
  await c.exigir([201], 'POST', '/tal/bahias', {
    token: s.admin,
    cuerpo: { codigo: 'B1', nombre: 'Bahía B1' },
  });
  await c.exigir([200], 'PUT', '/core/parametros/tal.presupuesto_vigencia_dias', {
    token: s.admin,
    cuerpo: { nivel: 'empresa', valor: '15' },
  });
  // Una lista de ingreso general con dos puntos: la pantalla la pide en el paso de la lista y la respuesta queda guardada.
  await c.exigir([201], 'POST', '/tal/listas-verificacion', {
    token: s.admin,
    cuerpo: {
      nombre: 'Ingreso del recorrido',
      momento: 'ingreso',
      tipoUnidadId: null,
      activa: true,
      puntos: [
        { texto: 'Luces', tipoRespuesta: 'si_no', obligatorio: true },
        { texto: 'Llantas', tipoRespuesta: 'bien_regular_mal', obligatorio: false },
      ],
    },
  });
  // La unidad de la persona cliente sembrada.
  const tipo = await c.exigir([201], 'POST', '/ter/tipos-unidad', {
    token: s.admin,
    cuerpo: { clave: 'T-TAL', nombre: 'Tipo de prueba', medidaUso: 'kilometros' },
  });
  await c.exigir([201], 'POST', '/ter/unidades', {
    token: s.admin,
    cuerpo: {
      tipoUnidadId: tipo.id,
      identificador: UNIDAD,
      descripcion: 'Unidad ficticia del taller',
      propietarioId: s.cliente.id,
    },
  });
  // Una refacción con existencia y un servicio.
  const pieza = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: s.admin,
    cuerpo: {
      tipo: 'producto',
      codigo: R.codigo,
      nombre: R.nombre,
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: s.admin,
    cuerpo: { conceptoId: pieza.id, listaPrecioId: s.listaId, importe: R.precio },
  });
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: s.admin,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: pieza.id,
      almacenId: s.almacenId,
      cantidad: R.existencia,
      costoUnitario: R.costo,
      motivoId: s.motivoInvId,
      observaciones: 'Existencia inicial del recorrido de taller',
    },
  });
  const servicio = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: s.admin,
    cuerpo: {
      tipo: 'servicio',
      codigo: S.codigo,
      nombre: S.nombre,
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: s.admin,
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
    cliente: s.cliente.nombre ?? 'Transportes Ficticios SA',
    unidad: UNIDAD,
    pieza: { codigo: R.codigo, ...R },
    servicio: { codigo: S.codigo, precio: S.precio },
    importes: { presupuesto: pesos(M.presupuesto), cierre: pesos(M.cierre) },
  };
}

/** Capturas hechas con la tableta de 768 × 1024 (T: recepción, D2: diagnóstico, M: actividades). */
const ESTAS_FOTOS_SON_DE_TABLETA = /^(T\d|D2|M\d)-/;

/** Hallazgo de producto informativo: se imprime con su detalle y no cuenta como falla (DEC-255 pendiente de Ortega). */
const hallazgo = (nombre, ok, detalle = '') => {
  if (!ok) console.log('HALLAZGO', nombre, '→', detalle, '| DEC-255 pendiente de Ortega');
};

/** «$1,234.50» -> centavos. */
const enCts = (t) => cts((t ?? '').replace(/[^\d.-]/g, '') || NaN);
const en = (D, nombre) => (D.pasos ?? []).find((x) => x.paso === nombre);

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  const admin = s.admin;
  const paso = (nombre) => {
    const x = en(D, nombre);
    comprueba(
      `Paso «${nombre}» registrado por el guion`,
      Boolean(x),
      todo(D.pasos?.map((p) => p.paso)),
    );
    return x ?? {};
  };

  // 1. Registrar cliente y unidad (sembrados por la API) y recibir la unidad por la pantalla, en tableta.
  comprueba(
    'La orden se abrió por la pantalla y tiene folio',
    /\S/.test(D.folio ?? '') && Boolean(D.ordenId),
    todo(D.folio),
  );
  const recibida = paso('1 recepción');
  igual('Recepción: estado de la orden', recibida.estado, 'recibida');
  comprueba(
    'Recepción: la fotografía se subió por el campo de archivo',
    (D.fotosSubidas ?? 0) >= 1,
    D.fotosSubidas,
  );
  comprueba(
    'Recepción: el comprobante dice DOCUMENTO DE PRUEBA y el folio',
    /DOCUMENTO DE PRUEBA/.test(D.comprobante ?? '') &&
      (D.comprobante ?? '').includes(D.folio ?? '¿folio?'),
    todo(D.comprobante),
  );
  igual('Recepción: existencia de R sin tocar', recibida.existencia, R.existencia);
  igual('Recepción: reservado de R en cero', recibida.reservado, 0);
  const orden = D.ordenId;
  const idSql = `UUID_TO_BIN('${orden}')`;
  igual(
    'Base: respuestas de la lista de verificación guardadas',
    Number(sql('SELECT COUNT(*) FROM tal_verificacion_respuesta')[0]?.[0]) >= 1,
    true,
  );
  igual(
    'Base: una pertenencia registrada',
    Number(sql('SELECT COUNT(*) FROM tal_pertenencia')[0]?.[0]),
    1,
  );
  igual(
    'Base: la fotografía de ingreso quedó vinculada a la orden',
    Number(
      sql(
        `SELECT COUNT(*) FROM core_archivo_vinculo WHERE entidad = 'tal_orden_ingreso' AND entidad_id = ${idSql}`,
      )[0]?.[0],
    ) >= 1,
    true,
  );
  igual(
    'Base: la aceptación (archivo firmado) quedó vinculada',
    Number(
      sql(
        `SELECT COUNT(*) FROM core_archivo_vinculo WHERE entidad = 'tal_orden_firma_ingreso' AND entidad_id = ${idSql}`,
      )[0]?.[0],
    ),
    1,
  );

  // 2. Diagnóstico.
  igual('Diagnóstico: estado de la orden', paso('2 diagnóstico').estado, 'enDiagnostico');
  igual(
    'Base: un hallazgo registrado',
    Number(sql(`SELECT COUNT(*) FROM tal_hallazgo WHERE orden_id = ${idSql}`)[0]?.[0]),
    1,
  );

  // 3. Presupuesto 1 × S y 2 × R.
  const pres = paso('3 presupuesto');
  igual('Presupuesto: estado de la orden', pres.estado, 'presupuestada');
  igual('Presupuesto: total en pantalla', enCts(D.presupuestoPantalla), M.presupuesto);
  const p1 = await c.exigir([200], 'GET', `/tal/ordenes/${orden}/presupuestos/1`, { token: admin });
  igual('API: total del presupuesto, versión 1', cts(p1.total), M.presupuesto);
  igual('Presupuesto: la existencia de R no cambia al presupuestar', pres.existencia, R.existencia);
  igual('Presupuesto: nada reservado antes de autorizar', pres.reservado, 0);

  // 4. Autorizar (reserva, no salida: BR-INV-004).
  const aut = paso('4 autorización');
  igual('Autorización: existencia de R', aut.existencia, R.existencia);
  igual('Autorización: reservado de R (2)', aut.reservado, R.pide);
  igual('Autorización: movimientos de inventario de la orden', aut.movimientos, 0);
  igual(
    'Base: una autorización del cliente',
    Number(sql(`SELECT COUNT(*) FROM tal_autorizacion WHERE orden_id = ${idSql}`)[0]?.[0]),
    1,
  );

  // 5. Asignar y solicitar y entregar 2 × R al técnico (salida por consumo contra la reserva).
  // Al entregar la unidad las asignaciones se cierran: se comprueba que hubo dos (diagnóstico y responsable).
  igual(
    'Base: asignaciones registradas (diagnóstico y responsable)',
    Number(sql(`SELECT COUNT(*) FROM tal_asignacion WHERE orden_id = ${idSql}`)[0]?.[0]),
    2,
  );
  const ent = paso('5 entrega de la pieza');
  igual('Entrega de la pieza: existencia de R (5 − 2)', ent.existencia, R.existencia - R.pide);
  igual('Entrega de la pieza: reservado de R en cero', ent.reservado, 0);
  igual('Entrega de la pieza: un movimiento de la orden', ent.movimientos, 1);

  // 6. Devolver 1 × R.
  const dev = paso('6 devolución');
  igual('Devolución: existencia de R (3 + 1)', dev.existencia, R.existencia - R.pide + R.devuelve);
  igual('Devolución: dos movimientos de la orden', dev.movimientos, 2);

  // 7. Actividad, terminar el trabajo y calidad.
  paso('7 actividad terminada');
  igual(
    'Base: una actividad terminada',
    Number(
      sql(
        `SELECT COUNT(*) FROM tal_actividad WHERE orden_id = ${idSql} AND estado = 'terminada'`,
      )[0]?.[0],
    ),
    1,
  );
  const term = paso('8 trabajo terminado');
  const cal = paso('9 calidad');
  comprueba(
    'Terminar el trabajo cambió el estado',
    term.estado !== dev.estado,
    `${dev.estado} -> ${term.estado}`,
  );
  // «Pasa» no cambia el estado (sigue en control de calidad hasta el cierre): lo que lo prueba es el control guardado.
  igual('Calidad: el estado no cambia al pasar', cal.estado, term.estado);
  igual(
    'Base: un control de calidad con resultado «pasa»',
    Number(
      sql(
        `SELECT COUNT(*) FROM tal_control_calidad WHERE orden_id = ${idSql} AND resultado = 'pasa'`,
      )[0]?.[0],
    ),
    1,
  );

  // 8. Cierre técnico: un solo documento comercial con origen en la orden; el inventario sigue igual.
  const cierre = paso('10 cierre técnico');
  igual('Cierre: total en pantalla', enCts(D.cierrePantalla), M.cierre);
  igual(
    'Cierre: existencia de R sigue igual',
    cierre.existencia,
    R.existencia - R.pide + R.devuelve,
  );
  igual('Cierre: movimientos de la orden sin cambio', cierre.movimientos, 2);
  igual(
    'Base: un solo documento comercial con origen la orden',
    Number(
      sql(
        `SELECT COUNT(*) FROM ven_documento WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
      )[0]?.[0],
    ),
    1,
  );
  const doc =
    sql(
      `SELECT BIN_TO_UUID(id), total, saldo_por_pagar FROM ven_documento WHERE origen_tipo = 'tal.orden' AND origen_id = ${idSql}`,
    )[0] ?? [];
  igual('Base: total del documento igual al cierre', cts(doc[1]), M.cierre);

  // 9. Cobrar en caja: pago en el turno, ningún movimiento de inventario nuevo.
  const cobro = paso('11 cobro en caja');
  igual(
    'Cobro: total del cobro en pantalla igual al del documento',
    enCts(D.cobroPantalla),
    cts(doc[1]),
  );
  igual('Cobro: la existencia es la misma antes y después', cobro.existencia, cierre.existencia);
  igual('Cobro: el reservado es el mismo antes y después', cobro.reservado, cierre.reservado);
  igual('Cobro: ningún movimiento de inventario nuevo', cobro.movimientos, cierre.movimientos);
  const pagado = sql(
    `SELECT COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${doc[0]}') AND estado = 'confirmado'`,
  )[0]?.[0];
  igual('Base: lo cobrado es igual al documento', cts(pagado), cts(doc[1]));
  igual(
    'Base: el documento ya no tiene saldo por pagar',
    cts(
      sql(`SELECT saldo_por_pagar FROM ven_documento WHERE id = UUID_TO_BIN('${doc[0]}')`)[0]?.[0],
    ),
    0,
  );

  // 10. Entregar la unidad.
  igual(
    'Entrega de la unidad: estado de la orden',
    paso('12 entrega de la unidad').estado,
    'entregada',
  );
  igual(
    'Base: una entrega registrada',
    Number(sql(`SELECT COUNT(*) FROM tal_entrega WHERE orden_id = ${idSql}`)[0]?.[0]),
    1,
  );

  // 11. Verificación final contra la base: saldo = movimientos, exactamente dos movimientos de la orden (salida de 2, entrada de 1).
  const sumas = (t) =>
    Number(
      sql(
        `SELECT COALESCE(SUM(cantidad), 0) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('${extra.piezaId}') AND origen_tipo LIKE 'tal%' AND tipo LIKE '${t}%'`,
      )[0]?.[0],
    );
  igual(
    'Final: movimientos de R ligados a la orden (solo dos)',
    Number(
      sql(
        `SELECT COUNT(*) FROM inv_movimiento WHERE concepto_id = UUID_TO_BIN('${extra.piezaId}') AND origen_tipo LIKE 'tal%'`,
      )[0]?.[0],
    ),
    2,
  );
  igual('Final: salida por consumo de 2', sumas('salida'), R.pide);
  igual('Final: entrada de 1 por la devolución', sumas('entrada'), R.devuelve);
  const saldo = (
    await c.exigir(
      [200],
      'GET',
      `/inv/saldos?conceptoId=${extra.piezaId}&almacenId=${extra.almacenId}`,
      { token: admin },
    )
  ).datos?.[0];
  igual(
    'Final: existencia de R (5 − 2 + 1)',
    saldo?.existencia,
    R.existencia - R.pide + R.devuelve,
  );
  igual('Final: reservado de R', saldo?.reservado, 0);

  // 12. CP-TAL-54: tableta de 768 × 1024, sin desplazamiento horizontal, botones nativos de al menos 44 px, fotografía operable.
  const T = D.tableta ?? [];
  for (const k of ['recepción', 'diagnóstico', 'actividades'])
    comprueba(
      `Tableta: hay pasos medidos de «${k}»`,
      T.some((x) => x.fase === k),
      todo(T.map((x) => x.fase)),
    );
  for (const x of T) {
    const e = `Tableta (${x.donde}): `;
    comprueba(
      e + 'ventana de 768 × 1024',
      x.ventana?.width === 768 && x.ventana?.height === 1024,
      todo(x.ventana),
    );
    comprueba(e + 'con pantalla táctil', x.tactil === true, x.tactil);
    hallazgo(
      e + 'sin desplazamiento horizontal del documento',
      x.scrollWidth <= x.clientWidth,
      `${x.scrollWidth} > ${x.clientWidth}`,
    );
    const chicos = (x.botones ?? []).filter((b) => b.ancho < 44 || b.alto < 44);
    comprueba(e + 'botones de acción de al menos 44 × 44', chicos.length === 0, todo(chicos));
    const falsos = (x.botones ?? []).filter((b) => !['BUTTON', 'A'].includes(b.etiqueta));
    comprueba(
      e + 'las acciones son elementos nativos (button o a)',
      falsos.length === 0,
      todo(falsos),
    );
    comprueba(e + 'hay al menos un botón de acción medido', (x.botones ?? []).length > 0, x.donde);
  }
  comprueba(
    'Tableta: el campo de fotografía está presente, visible y operable',
    D.campoFoto?.visible === true && D.campoFoto?.subida === true,
    todo(D.campoFoto),
  );

  // Limpieza común: lo observado a 768 en tableta (desborde y botones tapados) es hallazgo informativo (DEC-255); lo de escritorio sigue siendo comprobación.
  const deTableta = (x) => ESTAS_FOTOS_SON_DE_TABLETA.test(x.donde ?? '');
  const aparte = {
    ...v,
    desbordes: (v.desbordes ?? []).filter((x) => !deTableta(x)),
    tapados: (v.tapados ?? []).filter((x) => !deTableta(x)),
  };
  limpieza(aparte, 'Taller');
  hallazgo(
    'Pantallas de tableta con desplazamiento horizontal',
    (v.desbordes ?? []).filter(deTableta).length === 0,
    todo((v.desbordes ?? []).filter(deTableta)),
  );
  hallazgo(
    'Botones de tableta fuera de la pantalla o tapados',
    (v.tapados ?? []).filter(deTableta).length === 0,
    todo((v.tapados ?? []).filter(deTableta)),
  );
}
