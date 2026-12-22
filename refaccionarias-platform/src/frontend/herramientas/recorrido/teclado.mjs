// RECORRIDO «SOLO CON TECLADO» (IT-305; CP-POS-55, FR-POS-009, NFR-USA-01): preparación y comprobaciones del lado del servidor.
// El guion está en `navegador/teclado.mjs`. Cajero, caja T1 y tres productos propios; datos inventados.
import { DATOS, usuarioConOrigen } from './sembrar.mjs';
import { randomUUID } from 'node:crypto';
import { comprueba, cts, igual, limpieza, pesos, sql } from './comun.mjs';

const PRODUCTOS = [
  { codigo: 'TEC-001', nombre: 'Filtro de prueba uno', precio: 116.0 },
  { codigo: 'TEC-002', nombre: 'Banda de prueba dos', precio: 87.0 },
  { codigo: 'TEC-003', nombre: 'Bujía de prueba tres', precio: 29.58 },
];
const TOTAL = PRODUCTOS.reduce((a, p) => a + cts(p.precio), 0); // 232.58
const RECIBIDO = cts(250);
// Fase F (IT-772): documento de dos líneas que deja otra persona, sin pago; centavos distintivos (L42).
const PENDIENTE = [
  { codigo: 'TEC-004', nombre: 'Empaque de prueba cuatro', precio: 41.37 },
  { codigo: 'TEC-005', nombre: 'Sello de prueba cinco', precio: 73.21 },
];
const TOTAL_PENDIENTE = PENDIENTE.reduce((a, p) => a + cts(p.precio), 0); // 114.58
const RECIBIDO_PENDIENTE = cts(150);

export async function preparar(c, s) {
  const t = s.admin;
  const cajero = await usuarioConOrigen(c, s, 'Cajero', 'cajtec1', 'Cajero de teclado');
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'T1', nombre: 'Caja de teclado' },
  });
  const ids = [];
  const idsPendiente = [];
  for (const p of [...PRODUCTOS, ...PENDIENTE]) {
    const alta = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo: 'producto',
        codigo: p.codigo,
        nombre: p.nombre,
        unidadMedidaId: s.unidadId,
        impuestoIds: [s.ivaId],
      },
    });
    await c.exigir([201], 'POST', '/cat/precios', {
      token: t,
      cuerpo: { conceptoId: alta.id, listaPrecioId: s.listaId, importe: p.precio },
    });
    await c.exigir([201], 'POST', '/inv/movimientos', {
      token: t,
      cuerpo: {
        tipo: 'entrada_ajuste',
        conceptoId: alta.id,
        almacenId: s.almacenId,
        cantidad: 10,
        costoUnitario: DATOS.costo,
        motivoId: s.motivoInvId,
        observaciones: 'Existencia inicial del recorrido de teclado',
      },
    });
    (PENDIENTE.includes(p) ? idsPendiente : ids).push(alta.id);
  }
  const tc = (await c.iniciarSesion(cajero.acceso, cajero.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: tc,
    cuerpo: { cajaId: caja.id, fondoInicial: DATOS.fondo },
  });
  // El vendedor es otra persona, con su propia caja y turno; deja el documento confirmado y sin cobrar (como `devoluciones.mjs`).
  const vendedor = await usuarioConOrigen(c, s, 'Cajero', 'vendtec1', 'Vendedor de teclado');
  const caja2 = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'T2', nombre: 'Caja del vendedor de teclado' },
  });
  const tv = (await c.iniciarSesion(vendedor.acceso, vendedor.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: tv,
    cuerpo: { cajaId: caja2.id, fondoInicial: DATOS.fondo },
  });
  const documentoPendienteId = randomUUID();
  await c.exigir([201], 'POST', '/ven/documentos', {
    token: tv,
    cuerpo: {
      documentoId: documentoPendienteId,
      lineas: PENDIENTE.map((p, i) => ({
        lineaId: randomUUID(),
        conceptoId: idsPendiente[i],
        cantidad: 1,
      })),
      totalEsperado: Number(pesos(TOTAL_PENDIENTE)),
      aCredito: false,
    },
  });
  const folioPendiente = (
    await c.exigir([200], 'GET', `/ven/documentos/${documentoPendienteId}`, { token: tv })
  ).folio;
  return {
    pendienteTeclado: {
      documentoId: documentoPendienteId,
      folio: folioPendiente,
      conceptoIds: idsPendiente,
      total: pesos(TOTAL_PENDIENTE),
      recibido: pesos(RECIBIDO_PENDIENTE),
    },
    cajeroTeclado: cajero,
    productosTeclado: PRODUCTOS.map((p, i) => ({ ...p, id: ids[i] })),
    totalTeclado: pesos(TOTAL),
    recibidoTeclado: pesos(RECIBIDO),
  };
}

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  comprueba('CP-POS-55: se llegó a «Venta» solo con el teclado', D.llegoAVenta === true);
  igual('CP-POS-55: ningún evento de ratón durante la venta', D.eventosDeRaton, 0);
  igual('CP-POS-55: líneas del ticket', D.lineas, 3);
  igual('CP-POS-55: total en pantalla', D.total?.replace(/[^\d.]/g, ''), extra.totalTeclado);
  igual(
    'CP-POS-55: cambio del comprobante',
    D.cambio?.replace(/[^\d.]/g, ''),
    pesos(RECIBIDO - TOTAL),
  );
  comprueba('CP-POS-55: tras «venta nueva» el ticket queda vacío', D.ticketVacio === true);
  comprueba('CP-POS-55: y el foco vuelve a la búsqueda', D.focoEnBusqueda === true, D.foco);
  for (const p of extra.productosTeclado) {
    const r = await c.llamar('GET', `/inv/saldos?conceptoId=${p.id}&almacenId=${s.almacenId}`, {
      token: s.admin,
    });
    igual(`CP-POS-55: existencia de ${p.codigo} (10 − 1)`, r.cuerpo?.datos?.[0]?.existencia, 9);
  }

  // Fase F (IT-772): cobro en caja del documento que dejó otra persona.
  const P = extra.pendienteTeclado;
  const F = D.pendiente ?? {};
  comprueba('CP-POS-55: se llegó a «Pendientes de cobro» solo con el teclado', F.llego === true);
  comprueba('CP-POS-55: se alcanzó «Cobrar» del documento con Tab', F.llegoACobrar === true);
  igual(
    'CP-POS-55: total del documento pendiente en el cobro',
    F.total?.replace(/[^\d.]/g, ''),
    P.total,
  );
  igual('CP-POS-55: ningún evento de ratón en toda la corrida', D.eventosDeRaton, 0);
  igual(
    'CP-POS-55: cambio del cobro pendiente (recibido − total)',
    F.cambio?.replace(/[^\d.]/g, ''),
    pesos(RECIBIDO_PENDIENTE - TOTAL_PENDIENTE),
  );
  comprueba(
    'CP-POS-55: al cerrar el cobro el foco queda en un control útil',
    F.focoUtil === true,
    F.foco,
  );
  const pagos = sql(
    `SELECT COUNT(*), COALESCE(SUM(importe - cambio), 0) FROM pos_pago WHERE pagado_id = UUID_TO_BIN('${P.documentoId}')`,
  )[0];
  igual('CP-POS-55: el documento pendiente quedó pagado una sola vez', Number(pagos?.[0]), 1);
  igual('CP-POS-55: y por el total exacto', cts(pagos?.[1]), TOTAL_PENDIENTE);
  for (const [i, id] of P.conceptoIds.entries()) {
    const r = await c.llamar('GET', `/inv/saldos?conceptoId=${id}&almacenId=${s.almacenId}`, {
      token: s.admin,
    });
    igual(
      `CP-POS-55 / regla dura 10: existencia de ${PENDIENTE[i].codigo} (10 − 1 del documento; el cobro no la mueve)`,
      r.cuerpo?.datos?.[0]?.existencia,
      9,
    );
  }
  limpieza(v, 'Teclado');
}
