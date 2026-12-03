// CONTRASTE DE TIPOS DE CANCELACIONES, DEVOLUCIONES Y REEMBOLSOS (IT-054, parte 2): levanta el entorno real, siembra, vende,
// cancela, devuelve y reembolsa por la API, y vuelca las respuestas reales para compararlas con `bibliotecas/nucleo/ventas`.
//   node herramientas/recorrido/contraste-dev.mjs <carpeta-de-salida>
import { randomUUID } from 'node:crypto';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { ClienteApi } from './cliente-api.mjs';
import { apagar, estadoNuevo, levantar } from './entorno-real.mjs';
import { sembrar, usuarioConOrigen } from './sembrar.mjs';

const salida = process.argv[2];
mkdirSync(salida, { recursive: true });
const estado = estadoNuevo();
try {
  await levantar({ estado });
  const c = new ClienteApi(estado.api, estado.tokenTerminal);
  const s = await sembrar(c, { contrasenaTemporal: estado.contrasenaTemporal });
  const t = s.admin;
  const cajero = await usuarioConOrigen(c, s, 'Cajero', 'cajdev', 'Cajero de devoluciones');
  const tk = (await c.iniciarSesion(cajero.acceso, cajero.contrasena)).token;
  const vuelca = async (nombre, metodo, ruta, token, cuerpo, clave) => {
    const r = await c.llamar(metodo, ruta, { token, cuerpo, clave });
    writeFileSync(
      join(salida, nombre + '.json'),
      JSON.stringify(
        { metodo, ruta, cuerpo, estado: r.estado, respuesta: r.cuerpo ?? r.texto },
        null,
        1,
      ),
    );
    return r;
  };
  await vuelca('formas', 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', t);
  const formas = (
    await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t })
  ).datos;
  const ef = formas.find((f) => f.tipo === 'efectivo');
  const el = formas.find((f) => f.tipo === 'electronico');
  const motivoC = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: { clave: 'CAN', descripcion: 'Cancelación de prueba', tipo: 'cancelacionVenta' },
  });
  const motivoD = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: { clave: 'DEV', descripcion: 'Devolución de prueba', tipo: 'devolucionVenta' },
  });
  await c.exigir([200], 'PUT', '/core/parametros/ven.devolucion_dias', {
    token: t,
    cuerpo: { nivel: 'sucursal', valor: '30' },
  });
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'CD', nombre: 'Caja devoluciones' },
  });
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: tk,
    cuerpo: { cajaId: caja.id, fondoInicial: 500 },
  });
  const vender = async (nombre, piezas, pagos, extra = {}) => {
    const documentoId = randomUUID();
    const r = await vuelca(nombre, 'POST', '/pos/ventas', tk, {
      documentoId,
      lineas: [{ lineaId: randomUUID(), conceptoId: s.producto.id, cantidad: piezas }],
      totalEsperado: 116 * piezas,
      aCredito: false,
      pagos: pagos.map((p) => ({ pagoId: randomUUID(), ...p })),
      ...extra,
    });
    return { documentoId, r };
  };
  const mixta = await vender('venta-mixta', 3, [
    { formaPagoId: el.clave, importe: 100, referencia: 'REF-0001' },
    { formaPagoId: ef.clave, importe: 300 },
  ]);
  const doc = await vuelca('documento', 'GET', `/ven/documentos/${mixta.documentoId}`, tk);
  const pr = await vuelca(
    'pagos-reembolsables',
    'GET',
    `/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId=${mixta.documentoId}`,
    tk,
  );
  const lin = doc.cuerpo.lineas[0];
  const v1 = doc.cuerpo.version;
  await vuelca('calcular-reembolso', 'POST', '/ven/devoluciones/calcular', tk, {
    documentoId: mixta.documentoId,
    lineas: [{ lineaId: lin.id, cantidad: 1, destino: 'vendible' }],
    resolucion: 'reembolso',
  });
  await vuelca('calcular-saldo-favor-sin-cliente', 'POST', '/ven/devoluciones/calcular', tk, {
    documentoId: mixta.documentoId,
    lineas: [{ lineaId: lin.id, cantidad: 1, destino: 'vendible' }],
    resolucion: 'saldoFavor',
  });
  const [pEl, pEf] = [
    pr.cuerpo.pagos.find((p) => p.formaPagoId === el.clave),
    pr.cuerpo.pagos.find((p) => p.formaPagoId === ef.clave),
  ];
  const base = {
    tipo: 'devolucion',
    documentoId: mixta.documentoId,
    motivoId: motivoD.id,
    version: v1,
    lineas: [{ lineaId: lin.id, cantidad: 1, destino: 'vendible' }],
  };
  const reemb = (p, importe, extra = {}) => ({
    pagoId: randomUUID(),
    compensaAPagoId: p.pagoId,
    formaPagoId: p.formaPagoId,
    importe,
    ...extra,
  });
  await vuelca('err-excede-pagado', 'POST', '/pos/reembolsos', tk, {
    ...base,
    operacionId: randomUUID(),
    reembolsos: [reemb(pEl, 200, { referencia: 'R' })],
  });
  await vuelca('err-forma-no-permitida', 'POST', '/pos/reembolsos', tk, {
    ...base,
    operacionId: randomUUID(),
    reembolsos: [reemb({ ...pEf, formaPagoId: el.clave }, 116, { referencia: 'R' })],
  });
  await vuelca('err-sin-referencia', 'POST', '/pos/reembolsos', tk, {
    ...base,
    operacionId: randomUUID(),
    reembolsos: [reemb(pEl, 100)],
  });
  const ok1 = await vuelca('reembolso-devolucion', 'POST', '/pos/reembolsos', tk, {
    ...base,
    operacionId: randomUUID(),
    reembolsos: [reemb(pEl, 100, { referencia: 'REF-D1' }), reemb(pEf, 16)],
  });
  await vuelca(
    'pagos-reembolsables-despues',
    'GET',
    `/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId=${mixta.documentoId}`,
    tk,
  );
  await vuelca('documento-despues', 'GET', `/ven/documentos/${mixta.documentoId}`, tk);
  if (ok1.estado === 201)
    await vuelca('pago-consultado', 'GET', `/pos/pagos/${ok1.cuerpo.reembolsos[0].pagoId}`, tk);
  // Cancelación: pide autorización (428) y, con ella, reembolsa todo.
  const ven2 = await vender('venta-cancelar', 1, [{ formaPagoId: ef.clave, importe: 200 }]);
  const d2 = await c.exigir([200], 'GET', `/ven/documentos/${ven2.documentoId}`, { token: tk });
  const pr2 = await c.exigir(
    [200],
    'GET',
    `/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId=${ven2.documentoId}`,
    { token: tk },
  );
  const cuerpoC = {
    tipo: 'cancelacion',
    operacionId: randomUUID(),
    documentoId: ven2.documentoId,
    motivoId: motivoC.id,
    version: d2.version,
    reembolsos: [reemb(pr2.pagos[0], pr2.pagos[0].reembolsable)],
  };
  await vuelca('cancelar-sin-autorizacion', 'POST', '/pos/reembolsos', tk, cuerpoC);
  // Cancelar sin pagos (a crédito).
  const cred = randomUUID();
  await vuelca('venta-credito', 'POST', '/ven/documentos', tk, {
    documentoId: cred,
    clienteId: s.cliente.id,
    lineas: [{ lineaId: randomUUID(), conceptoId: s.producto.id, cantidad: 2 }],
    totalEsperado: 232,
    aCredito: true,
  });
  const dc = await c.exigir([200], 'GET', `/ven/documentos/${cred}`, { token: tk });
  await vuelca(
    'cancelar-credito-sin-autorizacion',
    'POST',
    `/ven/documentos/${cred}/cancelar`,
    tk,
    { cancelacionId: randomUUID(), motivoId: motivoC.id, version: dc.version },
  );
  // La autorización de otra persona, como la manda el interceptor de la pantalla: `autorizacionId` en la raíz y la misma clave.
  const autorizar = async (nombre, ruta, cuerpo) => {
    const clave = randomUUID();
    const pedida = await vuelca(nombre + '-1-pide', 'POST', ruta, tk, cuerpo, clave);
    if (pedida.estado !== 428) return pedida;
    const ap = await vuelca(
      nombre + '-2-aprueba',
      'POST',
      `/core/autorizaciones/${pedida.cuerpo.solicitudId}/aprobar`,
      t,
      { motivo: 'Autorizado en el contraste' },
    );
    const una = await vuelca(
      nombre + '-3-con-autorizacionId',
      'POST',
      ruta,
      tk,
      { ...cuerpo, autorizacionId: pedida.cuerpo.solicitudId },
      clave,
    );
    if (una.estado === 428) {
      const otra = await vuelca(
        nombre + '-4-con-autorizacionIds',
        'POST',
        ruta,
        tk,
        { ...cuerpo, autorizacionIds: [pedida.cuerpo.solicitudId] },
        clave,
      );
      return otra;
    }
    return una;
  };
  const devo = {
    ...base,
    operacionId: randomUUID(),
    reembolsos: [reemb(pEl, 100, { referencia: 'REF-D1' }), reemb(pEf, 16)],
  };
  await autorizar('aut-reembolso-devolucion', '/pos/reembolsos', devo);
  await vuelca(
    'pagos-reembolsables-despues',
    'GET',
    `/pos/reembolsos/pagos-reembolsables?documentoTipo=ven.documento&documentoId=${mixta.documentoId}`,
    tk,
  );
  await autorizar('aut-reembolso-cancelacion', '/pos/reembolsos', cuerpoC);
  await autorizar('aut-cancelar-credito', `/ven/documentos/${cred}/cancelar`, {
    cancelacionId: randomUUID(),
    motivoId: motivoC.id,
    version: dc.version,
  });
  console.log('Volcado en', salida);
} finally {
  apagar(estado);
}
