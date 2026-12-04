// RECORRIDO DE ANTICIPOS (IT-104; SPEC-VEN-003 §5.1, SPEC-POS-001 §5.1): comprobaciones tras el guion `navegador/anticipos.mjs`.
// Todo inventado. El cálculo es propio, en centavos enteros.
import { DATOS } from './sembrar.mjs';
import { comprueba, cts, hay, igual, limpieza, pesos, sql, todo } from './comun.mjs';

const PRECIO = cts(DATOS.precioConIva);
const M = (() => {
  const anticipo = cts(400);
  const recibido = cts(500);
  const enPendientes = cts(200);
  const ventaPendiente = 2 * PRECIO; // 232.00
  const restoPendiente = ventaPendiente - enPendientes; // 32.00
  const enMostrador = cts(50);
  const ventaMostrador = PRECIO; // 116.00
  const restoMostrador = ventaMostrador - enMostrador; // 66.00
  const enDinero = cts(60);
  const aFavor = anticipo - enPendientes - enMostrador - enDinero; // 90.00
  return {
    anticipo,
    recibido,
    cambio: recibido - anticipo,
    enPendientes,
    ventaPendiente,
    restoPendiente,
    enMostrador,
    ventaMostrador,
    restoMostrador,
    enDinero,
    aFavor,
    esperado: cts(DATOS.fondo) + anticipo + restoPendiente + restoMostrador - enDinero, // 938.00
    existencia: DATOS.existencia - 3,
  };
})();

export async function preparar(c, s) {
  await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: s.admin,
    cuerpo: { clave: 'DANT', descripcion: 'El cliente desiste', tipo: 'devolucionAnticipo' },
  });
  return {
    cliente: s.cliente.nombre ?? 'Transportes Ficticios SA',
    importes: Object.fromEntries(Object.entries(M).map(([k, v]) => [k, pesos(v)])),
  };
}

/** «$1,234.50» -> centavos. */
const enCts = (t) => cts((t ?? '').replace(/[^\d.-]/g, '') || NaN);

export async function comprobar({ c, s, v }) {
  const D = v.datos;
  const admin = s.admin;
  const papel = (nombre, p, ...trozos) =>
    comprueba(
      nombre,
      trozos.every((t) => hay(p ?? '', t)),
      todo(p),
    );

  // 1. Recibir, con cambio.
  comprueba('Sin cliente ni importe no se puede continuar al cobro', D.continuarApagado === true);
  igual('Cambio visto antes de cobrar el anticipo', enCts(D.cambioPantalla), M.cambio);
  igual('Cambio registrado del anticipo', enCts(D.cambioRegistrado), M.cambio);
  papel(
    'Comprobante del anticipo: título, cliente e importe',
    D.comprobante,
    'COMPROBANTE DE ANTICIPO',
    'Transportes',
    '400.00',
  );
  comprueba(
    'La primera impresión no es copia',
    D.comprobante && !/COPIA/.test(D.comprobante),
    todo(D.comprobante),
  );
  papel('La reimpresión del anticipo dice COPIA', D.comprobanteCopia, 'COPIA', '400.00');

  // 2. Aplicar en pendientes y en mostrador: solo se cobra el resto.
  igual(
    'Pendientes: por cobrar tras aplicar 200.00',
    enCts(D.pendientes?.porCobrar),
    M.restoPendiente,
  );
  igual(
    'Pendientes: el cobro pide solo el resto',
    enCts(D.pendientes?.totalDelCobro),
    M.restoPendiente,
  );
  igual(
    'Mostrador: por cobrar tras aplicar 50.00',
    enCts(D.mostrador?.porCobrar),
    M.restoMostrador,
  );
  igual(
    'Mostrador: el cobro pide solo el resto',
    enCts(D.mostrador?.totalDelCobro),
    M.restoMostrador,
  );
  igual('Saldo del anticipo tras las dos aplicaciones', enCts(D.saldoTrasAplicar), cts(150));

  // 3. Devolver en dinero y a saldo a favor.
  comprueba('Devolver en dinero pidió autorización de otra persona', D.dinero?.pidio === true);
  papel('Devolución en dinero: aviso con el importe', D.dinero?.aviso, '60.00', 'en dinero');
  igual('Saldo tras devolver en dinero', enCts(D.dinero?.saldo), M.aFavor);
  papel(
    'Comprobante de reembolso con su importe',
    D.reembolso,
    'COMPROBANTE DE REEMBOLSO',
    '60.00',
  );
  comprueba(
    'La primera impresión del reembolso no es copia',
    D.reembolso && !/COPIA/.test(D.reembolso),
    todo(D.reembolso),
  );
  papel('La segunda impresión del reembolso dice COPIA', D.reembolsoCopia, 'COPIA', '60.00');
  comprueba('Devolver a saldo a favor pidió autorización de otra persona', D.favor?.pidio === true);
  papel('Saldo a favor: aviso con el importe', D.favor?.aviso, '90.00', 'saldo a favor');
  igual('Saldo del anticipo al final', enCts(D.favor?.saldo), 0);
  comprueba(
    'Sin saldo ya no se ofrece devolver',
    D.favor?.botonDevolver === 0,
    D.favor?.botonDevolver,
  );

  // 4. Historial y corte.
  papel(
    'Historial del tercero: sección de anticipos con folio e importe',
    D.historial,
    D.folio ?? '¿folio?',
    '400.00',
    'Saldo 0.00',
  );
  igual('El corte cierra sin diferencia que autorizar', D.corteCerrado === true, true);
  comprueba(
    'Corte cerrado: diferencia de efectivo en cero',
    (D.diferencias ?? []).length > 0 && enCts(D.diferencias[0]) === 0,
    todo(D.diferencias),
  );

  // 5. La API y la base, contra el cálculo propio.
  const lista = (
    await c.exigir([200], 'GET', '/ven/anticipos?pagina=1&tamano=20', { token: admin })
  ).datos;
  igual('Anticipos registrados (ni uno de más)', lista.length, 1);
  const a = await c.exigir([200], 'GET', `/ven/anticipos/${lista[0].id}`, { token: admin });
  igual('API: importe del anticipo', cts(a.importe), M.anticipo);
  igual('API: aplicado', cts(a.aplicado), M.enPendientes + M.enMostrador);
  igual('API: devuelto', cts(a.devuelto), M.enDinero + M.aFavor);
  igual('API: saldo', cts(a.saldo), 0);
  igual('API: movimientos (2 aplicaciones y 2 devoluciones)', a.aplicaciones.length, 4);
  comprueba(
    'Historial: el estado es el de la API',
    hay(D.historial ?? '', a.estado),
    `estado=${a.estado}`,
  );
  const sf = await c.exigir(
    [200],
    'GET',
    `/fin/saldos-favor?terceroId=${s.cliente.id}&pagina=1&tamano=20`,
    { token: admin },
  );
  igual('API: saldo a favor del cliente', cts(sf.saldoTotal), M.aFavor);
  const docs = sql('SELECT total, saldo_por_pagar FROM ven_documento ORDER BY total');
  igual(
    'Base: dos ventas, ambas sin saldo por pagar',
    docs.map((d) => `${cts(d[0])}/${cts(d[1])}`).join(),
    `${M.ventaMostrador}/0,${M.ventaPendiente}/0`,
  );
  igual(
    'Base: pagos (anticipo, dos restos y un reembolso)',
    Number(sql('SELECT COUNT(*) FROM pos_pago')[0]?.[0]),
    4,
  );
  const turnos = (
    await c.exigir([200], 'GET', '/pos/turnos?pagina=1&tamano=20&estado=cerrado', { token: admin })
  ).datos;
  igual('Un turno cerrado', turnos.length, 1);
  igual(
    'Esperado en efectivo (500 + 400 + 32 + 66 − 60)',
    cts(turnos[0]?.resumen?.esperado?.[0]?.importe),
    M.esperado,
  );
  const saldos = await c.llamar(
    'GET',
    `/inv/saldos?conceptoId=${s.producto.id}&almacenId=${s.almacenId}`,
    { token: admin },
  );
  igual('Existencia (50 − 2 − 1)', saldos.cuerpo?.datos?.[0]?.existencia, M.existencia);

  limpieza(v, 'Anticipos');
}
