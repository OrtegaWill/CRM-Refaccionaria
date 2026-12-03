// RECORRIDO DE COMPRAS (IT-052): lo que se comprueba del lado del servidor tras el guion del navegador (`navegador/compras.mjs`).
// El producto es el de la siembra (BAL-001); el cálculo del promedio se hace aquí, en diezmilésimas enteras, partiendo de lo que
// el servidor tiene al empezar (así vale con o sin el recorrido de venta antes).
import { randomBytes } from 'node:crypto';
import { DATOS, usuarioConRol } from './sembrar.mjs';
import { comprueba, cts, dmil, igual, limpieza, sql, todo } from './comun.mjs';

export const COSTO = 47.31; // costo de la compra, sin IVA (el valor 47.31 no se confunde con un UUID)
const COMPRA = { cantidad: 10, costo: dmil(COSTO), documento: 'F-2001' };
const R1 = { recibida: 6, danada: 1 }; // recepción parcial, con una pieza dañada
const R2 = { recibida: 6 }; // 4 pendientes + 2 de excedente (autoriza otra persona)
const CORREGIDA2 = 4; // la corrección baja la segunda recepción de 6 a 4
const DEVUELTA = 2; // devolución al proveedor de la primera recepción

export const PERMISOS_COMPRADOR = [
  'com.compra.registrar',
  'com.recepcion.registrar',
  'com.devolucion.registrar',
  'cat.costo.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
  'inv.existencia.consultar',
];
// El almacenista recibe sin ver costos: ni `cat.costo.consultar` ni el historial.
export const PERMISOS_ALMACENISTA = [
  'com.recepcion.registrar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
  'inv.existencia.consultar',
];
export const PERMISOS_AUTORIZADOR = ['com.recepcion.autorizar'];

/** Promedio ponderado tras una entrada, en diezmilésimas, redondeo de mitad hacia arriba. */
export const promedioTras = (existencia, promedio, cantidad, costo) => {
  const valor = existencia * promedio + cantidad * costo;
  const piezas = existencia + cantidad;
  return Math.floor((2 * valor + piezas) / (2 * piezas));
};

async function saldo(c, token, s) {
  const r = await c.exigir(
    [200],
    'GET',
    `/inv/saldos?conceptoId=${s.producto.id}&almacenId=${s.almacenId}`,
    { token },
  );
  const f = r.datos?.[0];
  if (f?.existencia === undefined || f?.costoPromedio === undefined)
    throw new Error('El saldo no trae existencia y costoPromedio: ' + JSON.stringify(f));
  return { existencia: Number(f.existencia), promedio: dmil(f.costoPromedio) };
}

export async function preparar(c, s) {
  const t = s.admin;
  const proveedor = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: 'Refacciones Ficticias SA',
      roles: ['proveedor'],
      confirmaDistinto: true,
    },
  });
  await c.exigir([201], 'POST', '/com/productos-proveedor', {
    token: t,
    cuerpo: {
      proveedorId: proveedor.id,
      conceptoId: s.producto.id,
      codigoProveedor: 'PX-1',
      esPrincipal: true,
    },
  });
  for (const [clave, descripcion, tipo] of [
    ['COR', 'Error de captura', 'correccionRecepcion'],
    ['DEV', 'Defecto de fábrica', 'devolucionProveedor'],
  ])
    await c.exigir([201], 'POST', '/core/catalogos/motivos', {
      token: t,
      cuerpo: { clave, descripcion, tipo },
    });
  const comprador = await usuarioConRol(c, t, s.empresaId, 'comprador1', 'Comprador de prueba', [
    ...PERMISOS_COMPRADOR,
  ]);
  const almacenista = await usuarioConRol(c, t, s.empresaId, 'almacen1', 'Almacenista de prueba', [
    ...PERMISOS_ALMACENISTA,
  ]);
  const autorizador = await usuarioConRol(
    c,
    t,
    s.empresaId,
    'autorizador1',
    'Autorizador de prueba',
    [...PERMISOS_AUTORIZADOR],
  );
  const antes = await saldo(c, t, s);
  return {
    proveedor,
    comprador,
    almacenista,
    autorizador,
    antes,
    costo: COSTO,
    documento: COMPRA.documento,
  };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  const t = s.admin;
  const { antes } = extra;
  // El cálculo propio, en diezmilésimas: lo que debe haber en cada paso.
  const e1 = antes.existencia + R1.recibida;
  const p1 = promedioTras(antes.existencia, antes.promedio, R1.recibida, COMPRA.costo);
  const e2 = e1 + R2.recibida;
  const p2 = promedioTras(e1, p1, R2.recibida, COMPRA.costo);
  const e3 = e2 - (R2.recibida - CORREGIDA2); // la corrección sale al promedio vigente: no lo cambia
  const e4 = e3 - DEVUELTA;
  const total = Math.round((COMPRA.cantidad * COMPRA.costo) / 100); // centavos: 473.10
  const aFavor = DEVUELTA * Math.round(COMPRA.costo / 100); // lo devuelto al costo de la recepción: 94.62

  // 0. Lo que la pantalla dijo ante el corte de red y ante el excedente.
  const dicePendiente = (x) =>
    /No se recibió respuesta/.test(x ?? '') && /reintenta con los mismos datos/.test(x ?? '');
  comprueba(
    'El corte de red al recibir ocurrió de verdad',
    D.corteDeRed?.cortado === true,
    todo(D.corteDeRed),
  );
  comprueba(
    'Tras el corte al recibir la pantalla dice que no hubo respuesta y ofrece repetir sin recapturar',
    dicePendiente(D.cortePantalla),
    (D.cortePantalla ?? '').slice(0, 200),
  );
  comprueba(
    'El corte al corregir ocurrió y la pantalla lo explica',
    D.corteCorreccion?.cortado === true && dicePendiente(D.corteCorreccion?.texto),
    todo(D.corteCorreccion).slice(0, 200),
  );
  comprueba(
    'El corte al devolver ocurrió y la pantalla lo explica',
    D.corteDevolucion?.cortado === true && dicePendiente(D.corteDevolucion?.texto),
    todo(D.corteDevolucion).slice(0, 200),
  );
  comprueba(
    'El excedente dice cuántas piezas sobran (2)',
    /\b2\b/.test(D.excedenteTexto ?? '') && /(exced|más)/i.test(D.excedenteTexto ?? ''),
    D.excedenteTexto,
  );

  // 1. La pantalla del comprador, contra el cálculo propio.
  igual(
    'Total de la compra en la lista (10 × 47.31)',
    cts(D.totalEnLista?.replace(/[^\d.]/g, '')),
    total,
  );
  igual('Total de la compra en el detalle', cts(D.totalEnDetalle?.replace(/[^\d.]/g, '')), total);
  igual(
    'Saldo a favor de la devolución en pantalla (2 × 47.31)',
    cts(D.aFavorEnPantalla?.match(/\d[\d,]*\.\d{2}/)?.[0]?.replace(/,/g, '')),
    aFavor,
  );
  comprueba(
    'Historial de costos: dos recepciones al costo de 47.31',
    (D.historial?.match(/47\.31/g) ?? []).length >= 2,
    D.historial,
  );

  // 2. El almacenista no ve ningún costo, aviso ni subsección de costos (criterio 2).
  const sinCosto = D.pantallasDelAlmacenista ?? [];
  const costos = /47\.31|473\.10|94\.62|Total sin IVA|Costo unit|Historial de costos|\d+\.\d{4}\b/;
  comprueba(
    'El almacenista no ve costo en ninguna pantalla',
    sinCosto.length >= 4 && sinCosto.every((x) => !costos.test(x)),
    todo(sinCosto.filter((x) => costos.test(x)).map((x) => x.match(costos)?.[0])),
  );

  // 3. La API y la base, contra el cálculo propio.
  const compras = (await c.exigir([200], 'GET', '/com/compras?pagina=1&tamano=20', { token: t }))
    .datos;
  igual('Una sola compra (el corte de red no duplicó nada)', compras.length, 1);
  const compra = await c.exigir([200], 'GET', `/com/compras/${compras[0].id}`, { token: t });
  igual('Importe de la compra, al centavo', cts(compra.importeTotal), total);
  igual('Estado final de la compra', compra.estado, 'recibida');
  igual('Pendiente final', compra.lineas[0].pendiente, 0);
  igual('Dañado acumulado', compra.lineas[0].danada, R1.danada);
  const n = (q) => Number(sql(q)[0]?.[0]);
  igual(
    'Recepciones en la base (parcial, excedente y la corrección)',
    n('SELECT COUNT(*) FROM com_recepcion'),
    3,
  );
  igual('Devoluciones en la base', n('SELECT COUNT(*) FROM com_devolucion'), 1);
  const recs = (await c.exigir([200], 'GET', `/com/compras/${compra.id}/recepciones`, { token: t }))
    .datos;
  const r1 = recs.find((r) => r.folio.endsWith('000001'));
  const r2 = recs.find((r) => r.folio.endsWith('000002'));
  igual('Promedio tras la recepción parcial', dmil(r1.lineas[0].costoPromedioResultante), p1);
  igual('Promedio tras el excedente', dmil(r2.lineas[0].costoPromedioResultante), p2);
  igual('Exceso de la segunda recepción', r2.lineas[0].exceso, R2.recibida - 4);
  const dev = (await c.exigir([200], 'GET', '/com/devoluciones?pagina=1&tamano=20', { token: t }))
    .datos[0];
  igual('Importe a favor de la devolución, al centavo', cts(dev.importeAFavor), aFavor);
  igual(
    'Costo de la salida de la devolución (promedio vigente)',
    dmil(dev.lineas[0].costoUnitario),
    p2,
  );
  const fin = await saldo(c, t, s);
  igual('Existencia resultante (inicial + 6 + 6 − 2 − 2)', fin.existencia, e4);
  igual('Promedio final (corregir y devolver no lo cambian)', fin.promedio, p2);
  const costosApi = (
    await c.exigir([200], 'GET', '/com/costos-historial?pagina=1&tamano=20', { token: t })
  ).datos;
  igual('Entradas del historial de costo', costosApi.length, 2);
  igual('Costo del historial, al centavo', cts(costosApi[0].costoUnitario), cts(COSTO));
  comprueba(
    'La entrada corregida queda marcada',
    costosApi.some((x) => x.corregido),
    todo(costosApi.map((x) => x.corregido)),
  );

  // 4. Sin `cat.costo.consultar`: ni el servidor manda un costo (criterio 2).
  const tAlm = (await c.iniciarSesion(extra.almacenista.acceso, extra.almacenista.contrasena))
    .token;
  const vista = await c.exigir([200], 'GET', `/com/compras/${compra.id}`, { token: tAlm });
  const lin = vista.lineas[0];
  comprueba(
    'El servidor omite el costo, el importe y el total al almacenista',
    !('costoUnitario' in lin) && !('importe' in lin) && !('importeTotal' in vista),
    todo(Object.keys(lin)),
  );
  const prohibido = await c.llamar('GET', '/com/costos-historial?pagina=1&tamano=20', {
    token: tAlm,
  });
  igual('El historial de costos le responde 403', prohibido.estado, 403);

  limpieza(v, 'Compras');
}
