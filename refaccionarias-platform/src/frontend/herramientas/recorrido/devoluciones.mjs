// RECORRIDO DE DEVOLUCIONES (IT-054, parte 2): lo que se comprueba del lado del servidor tras el guion del navegador
// (`navegador/devoluciones.mjs`). Producto propio DEV-001 (116.00 con IVA, 40 piezas), caja propia C5 (y C6 para el segundo cajero)
// y almacén no vendible propio. El importe por devolver siempre lo da el servidor; aquí se calcula aparte, en centavos enteros.
import { randomUUID } from 'node:crypto';
import { DATOS, usuarioConOrigen } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, pesos, sql } from './comun.mjs';

const P = cts(DATOS.precioConIva); // 116.00
const FONDO = cts(500);
// Cada venta del guion, con lo que entra y sale del efectivo del turno del cajero 1 (cambio ya descontado).
const M = {
  v1: { piezas: 1, cobro: cts(200), cambio: cts(200) - P }, // cancelada: reembolso de 116.00 en efectivo
  v2: { piezas: 3, tarjeta: cts(100), efectivo: cts(300), cambio: cts(300) - (3 * P - cts(100)) }, // 348.00 = 100.00 + 248.00 netos
  v3: { piezas: 2, cobro: 2 * P }, // 1 pieza a saldo a favor
  v4: { piezas: 1 }, // pendiente: se paga con el saldo a favor
  v5: { piezas: 3, abono: cts(100) }, // crédito abonado
  v6: { piezas: 1, cobro: P }, // dañada: reembolso en efectivo
  v7: { piezas: 1, cobro: P }, // con el corte de red
  v8: { piezas: 3, cobro: cts(400) }, // la devuelve uno de los dos cajeros
};
M.v2.netoEfectivo = M.v2.efectivo - M.v2.cambio; // 248.00
const efectivo = {
  v1: M.v1.cobro - M.v1.cambio - P, // cobró 116.00 netos y reembolsó 116.00
  v2: 0, // el efectivo neto (248.00) regresa completo: 116.00 y luego 132.00
  v3: M.v3.cobro,
  v5: M.v5.abono,
  v6: M.v6.cobro - P,
  v7: M.v7.cobro - P,
  v8: 3 * P - 2 * P, // cobró 348.00 netos; devolvieron 2 piezas (232.00)
};
M.esperadoEfectivo = FONDO + Object.values(efectivo).reduce((a, b) => a + b, 0); // 500 + 0 + 0 + 232 + 100 + 0 + 0 + 116 = 948.00
export const MODELO = M;
/** El primer importe con dos decimales de un texto de pantalla, en centavos. */
const num = (x) => cts((String(x ?? '').match(/\d[\d,]*\.\d\d/) ?? [''])[0].replace(/,/g, ''));

export async function preparar(c, s) {
  const t = s.admin;
  const motivoC = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: { clave: 'CAND', descripcion: 'Cancelación de prueba', tipo: 'cancelacionVenta' },
  });
  const motivoD = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: { clave: 'DEVD', descripcion: 'Devolución de prueba', tipo: 'devolucionVenta' },
  });
  await c.exigir([200], 'PUT', '/core/parametros/ven.devolucion_dias', {
    token: t,
    cuerpo: { nivel: 'sucursal', valor: '30' },
  });
  const noVendible = await c.exigir([201], 'POST', '/inv/almacenes', {
    token: t,
    cuerpo: { clave: 'DANADOS', nombre: 'Almacén de dañados', tipo: 'noVendible' },
  });
  const producto = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: t,
    cuerpo: {
      tipo: 'producto',
      codigo: 'DEV-001',
      nombre: 'Disco de prueba para devoluciones',
      unidadMedidaId: s.unidadId,
      impuestoIds: [s.ivaId],
    },
  });
  await c.exigir([201], 'POST', '/cat/precios', {
    token: t,
    cuerpo: { conceptoId: producto.id, listaPrecioId: s.listaId, importe: DATOS.precioConIva },
  });
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: t,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: producto.id,
      almacenId: s.almacenId,
      cantidad: 40,
      costoUnitario: DATOS.costo,
      motivoId: s.motivoInvId,
      observaciones: 'Existencia inicial de devoluciones',
    },
  });
  const clienteB = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: 'Fletes Ficticios del Norte SA',
      roles: ['cliente'],
      confirmaDistinto: true,
    },
  });
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${clienteB.id}`, {
    token: t,
    cuerpo: { limite: DATOS.limiteCredito, diasPlazo: DATOS.diasPlazo },
  });
  const cajero1 = await usuarioConOrigen(c, s, 'Cajero', 'cajdev1', 'Cajero uno de devoluciones');
  const cajero2 = await usuarioConOrigen(c, s, 'Cajero', 'cajdev2', 'Cajero dos de devoluciones');
  const caja5 = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'C5', nombre: 'Caja cinco' },
  });
  const caja6 = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'C6', nombre: 'Caja seis' },
  });
  const t1 = (await c.iniciarSesion(cajero1.acceso, cajero1.contrasena)).token;
  const t2 = (await c.iniciarSesion(cajero2.acceso, cajero2.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: t1,
    cuerpo: { cajaId: caja5.id, fondoInicial: 500 },
  });
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: t2,
    cuerpo: { cajaId: caja6.id, fondoInicial: 300 },
  });
  const formas = (
    await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t })
  ).datos;
  const ef = formas.find((f) => f.tipo === 'efectivo').clave;
  const tj = formas.find((f) => f.tipo === 'electronico' && f.requiereReferencia).clave;
  const vender = async (piezas, pagos, cliente) => {
    const documentoId = randomUUID();
    await c.exigir([201], 'POST', '/pos/ventas', {
      token: t1,
      cuerpo: {
        documentoId,
        ...(cliente ? { clienteId: cliente.id } : {}),
        lineas: [{ lineaId: randomUUID(), conceptoId: producto.id, cantidad: piezas }],
        totalEsperado: piezas * DATOS.precioConIva,
        aCredito: false,
        pagos: pagos.map((p) => ({ pagoId: randomUUID(), ...p })),
      },
    });
    return documentoId;
  };
  const folioDe = async (id) =>
    (await c.exigir([200], 'GET', `/ven/documentos/${id}`, { token: t1 })).folio;
  const docs = {};
  docs.v1 = await vender(1, [{ formaPagoId: ef, importe: 200 }]);
  docs.v2 = await vender(3, [
    { formaPagoId: tj, importe: 100, referencia: 'REF-DEV-2' },
    { formaPagoId: ef, importe: 300 },
  ]);
  docs.v3 = await vender(2, [{ formaPagoId: ef, importe: 232 }], s.cliente);
  docs.v4 = randomUUID(); // pendiente de cobro, del mismo cliente
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: t1,
    cuerpo: {
      documentoId: docs.v4,
      clienteId: s.cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: producto.id, cantidad: 1 }],
      totalEsperado: DATOS.precioConIva,
      aCredito: false,
    },
  });
  docs.v5 = randomUUID(); // a crédito, ya abonada
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: t1,
    cuerpo: {
      documentoId: docs.v5,
      clienteId: clienteB.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: producto.id, cantidad: 3 }],
      totalEsperado: 3 * DATOS.precioConIva,
      aCredito: true,
    },
  });
  await c.exigir([201], 'POST', '/pos/cobros', {
    token: t1,
    cuerpo: {
      documentoTipo: 'fin.abono',
      documentoId: randomUUID(),
      pagos: [{ pagoId: randomUUID(), formaPagoId: ef, importe: 100 }],
      abono: { terceroId: clienteB.id, excedente: 'saldoFavor' },
    },
  });
  docs.v6 = await vender(1, [{ formaPagoId: ef, importe: 116 }]);
  docs.v7 = await vender(1, [{ formaPagoId: ef, importe: 116 }]);
  docs.v8 = await vender(3, [{ formaPagoId: ef, importe: 400 }]);
  const folios = {};
  for (const [k, id] of Object.entries(docs)) folios[k] = await folioDe(id);
  return {
    cajero1,
    cajero2,
    docs,
    folios,
    productoId: producto.id,
    noVendibleId: noVendible.id,
    clienteBId: clienteB.id,
    motivoCId: motivoC.id,
    motivoDId: motivoD.id,
    declarado: pesos(M.esperadoEfectivo),
  };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  const t = s.admin;
  const n = (q) => Number(sql(q)[0]?.[0]);
  const saldo = async (almacenId) =>
    Number(
      (
        await c.exigir(
          [200],
          'GET',
          `/inv/saldos?conceptoId=${extra.productoId}&almacenId=${almacenId}`,
          { token: t },
        )
      ).datos?.[0]?.existencia ?? 0,
    );
  const doc = (k) => c.exigir([200], 'GET', `/ven/documentos/${extra.docs[k]}`, { token: t });

  // 1. Cancelar el mismo día, con reembolso.
  const d1 = await doc('v1');
  igual('V1 cancelada (API)', d1.estado, 'cancelado');
  igual('V1: lo reembolsado en la cancelación, al centavo', num(D.v1?.reembolsadoPantalla), P);
  igual(
    'V1: pagos negativos en la base',
    n(
      `SELECT COUNT(*) FROM pos_pago WHERE importe < 0 AND compensa_a_id IN (SELECT id FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${extra.docs.v1}'))`,
    ),
    1,
  );

  const suma = (rs) => (rs ?? []).reduce((a, r) => a + cts(r.importe), 0);
  // El servidor no ordena los pagos de un mismo cobro: la pantalla sigue su orden; se comprueba el total y el tope por pago.
  igual(
    'V2: primera devolución, la pantalla repartió 116.00 entre los pagos',
    suma(D.v2?.primera?.renglones),
    P,
  );
  igual(
    'V2: segunda devolución, la pantalla repartió 232.00',
    suma(D.v2?.segunda?.renglones),
    2 * P,
  );
  const d2 = await doc('v2');
  igual('V2: devuelto en total, 3 piezas', d2.lineas[0].cantidadDevuelta, 3);
  const pr2 = await c.exigir(
    [200],
    'GET',
    `/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId=${extra.docs.v2}`,
    { token: t },
  );
  igual(
    'V2: lo devuelto en efectivo es el neto (300.00 menos el cambio), nunca más',
    cts(pr2.pagos.find((p) => p.formaPagoId === 'efectivo').reembolsado),
    M.v2.netoEfectivo,
  );
  igual(
    'V2: lo devuelto con tarjeta es lo cobrado con tarjeta',
    cts(pr2.pagos.find((p) => p.formaPagoId !== 'efectivo').reembolsado),
    M.v2.tarjeta,
  );
  igual(
    'V2: nada más reembolsable (suma de lo que queda)',
    pr2.pagos.reduce((a, p) => a + cts(p.reembolsable), 0),
    0,
  );
  igual(
    'V2: el cierre de las dos devoluciones fue 348.00',
    n(
      `SELECT ROUND(SUM(importe)*100) FROM ven_devolucion WHERE documento_id = UUID_TO_BIN('${extra.docs.v2}')`,
    ),
    3 * P,
  );

  // 3. Saldo a favor y su uso en otra venta.
  igual('V3: saldo a favor generado en pantalla', num(D.v3?.saldoFavorPantalla), P);
  const d4 = await doc('v4');
  igual(
    'V4 (pendiente) quedó pagada con el saldo a favor: nada por pagar',
    cts(d4.saldoPorPagar),
    0,
  );
  igual('V4: el diálogo aplicó 116.00', cts(D.v4?.aplicado), P);
  igual(
    'Pagos de caja de V4: ninguno (el saldo a favor no pasa por caja)',
    n(`SELECT COUNT(*) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${extra.docs.v4}')`),
    0,
  );

  // 4. Venta a crédito ya abonada: solo saldo a favor.
  comprueba(
    'V5: pedir reembolso en dinero lo explica y no registra nada',
    /saldo a favor/i.test(D.v5?.errorReembolso ?? ''),
    D.v5?.errorReembolso,
  );
  igual(
    'V5: con lo que no alcanza, «Registrar» queda deshabilitado',
    D.v5?.registrarDeshabilitado,
    true,
  );
  const lin = await c.exigir([200], 'GET', `/fin/creditos/${extra.clienteBId}`, { token: t });
  igual('V5: el adeudo del cliente quedó en cero', cts(lin.saldo), 0);
  igual(
    'V5: lo pagado con abonos fue a saldo a favor, 100.00',
    num(D.v5?.saldoFavorPantalla),
    M.v5.abono,
  );

  // 5. Pieza dañada al almacén no vendible.
  igual('V6: existencia en el almacén no vendible', await saldo(extra.noVendibleId), 1);

  // 6. Autorización de otra persona.
  comprueba(
    'Cada operación pidió la autorización de otra persona (el supervisor, desde la terminal del cajero)',
    (D.autorizaciones ?? 0) >= 8,
    `autorizaciones=${D.autorizaciones}`,
  );

  // 7. Corte de red al reembolsar: una sola devolución, un solo reembolso.
  comprueba(
    'V7: el corte de red se provocó y la pantalla dijo que no sabía si quedó',
    D.v7?.cortado === true && D.v7?.sinRespuesta === true,
    JSON.stringify(D.v7),
  );
  igual(
    'V7: devoluciones registradas (una sola)',
    n(`SELECT COUNT(*) FROM ven_devolucion WHERE documento_id = UUID_TO_BIN('${extra.docs.v7}')`),
    1,
  );
  igual(
    'V7: pagos negativos (uno solo)',
    n(
      `SELECT COUNT(*) FROM pos_pago WHERE importe < 0 AND compensa_a_id IN (SELECT id FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${extra.docs.v7}'))`,
    ),
    1,
  );

  // 8. Devolución repetida por dos cajeros a la vez.
  igual(
    'V8: devoluciones registradas (solo una de las dos entró)',
    n(`SELECT COUNT(*) FROM ven_devolucion WHERE documento_id = UUID_TO_BIN('${extra.docs.v8}')`),
    1,
  );
  const d8 = await doc('v8');
  igual('V8: devuelto, 2 piezas (nunca 4 de 3)', d8.lineas[0].cantidadDevuelta, 2);
  comprueba(
    'V8: el segundo cajero vio el aviso y no se devolvió dos veces',
    D.v8?.segundoVioAviso === true,
    D.v8?.segundoTexto,
  );

  // 9. Existencias por almacén.
  // Vendidas 15 (1+3+2+1+3+1+1+3); regresaron 11 al vendible (1+3+1+3+1+2) y 1 al no vendible.
  igual('Existencia vendible (40 − 15 + 11)', await saldo(s.almacenId), 36);
  igual('Existencia no vendible', await saldo(extra.noVendibleId), 1);

  // 10. Corte de caja al centavo.
  const turnos = (
    await c.exigir([200], 'GET', '/pos/turnos?pagina=1&tamano=50&estado=cerrado', { token: t })
  ).datos;
  const t1 = turnos.find((x) => x.cajero.nombre.startsWith('Cajero uno de devoluciones'));
  igual('Turno del cajero 1 cerrado', Boolean(t1), true);
  const esp = (t1?.resumen?.esperado ?? []).find(
    (x) =>
      /efectivo/i.test(x.formaPagoId ?? x.forma ?? '') || x === (t1?.resumen?.esperado ?? [])[0],
  );
  igual(
    'Esperado en efectivo del turno (500 + 232 + 100 + 116), contra mi cálculo',
    cts(esp?.importe),
    M.esperadoEfectivo,
  );
  igual(
    'Diferencia del corte: ninguna, al centavo',
    D.corte?.diferencias?.map((x) => cts(x.replace(/[^\d.-]/g, ''))).join(',') || '0',
    (D.corte?.diferencias ?? []).map(() => 0).join(',') || '0',
  );

  limpieza(v, 'Devoluciones');
}
