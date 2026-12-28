// RECORRIDO «DETALLES DEL REDISEÑO» (IT-1076): los paneles de detalle y las pantallas que el rediseño 2026-12 agregó o cambió
// y que `rediseno` solo revisa de forma genérica. Comprobaciones tras el guion `navegador/detalles-rediseno.mjs`:
//   - Inicio (tablero): cada indicador es lo que la API da en ese momento a la misma persona, y la siembra movió la venta neta,
//     la cartera y «Por agotarse» exactamente lo sembrado; «Por agotarse» usa el punto de reorden (decisión de Will, 2026-12-22);
//   - Ventas > Documentos, detalle de una venta: columnas Producto, Cantidad, Descuento, Importe y Costo; Subtotal, Impuestos y
//     Total al centavo contra la API y contra el cálculo propio; estado del documento y del comprobante;
//   - Ventas > Anticipos, detalle: «Reimprimir comprobante», «Aplicado», «Devuelto» e historial de movimientos contra la API;
//   - Administración > Exportaciones (IT-892): solo la lista, sin descarga; presente para el administrador y oculta para quien
//     no tiene `rep.exportaciones.administrar`. «PCs» no se exige: esta copia apaga `pcConParDeClaves` (queda en IT-1072).
// Todo inventado y con nombres propios («Detalles…»): comparte la siembra de `todos` sin tocar lo de los demás. El cálculo
// esperado es propio, en centavos enteros.
import { randomUUID } from 'node:crypto';
import { comprueba, cts, hay, igual, limpieza, todo } from './comun.mjs';
import { usuarioConOrigen, usuarioConRol } from './sembrar.mjs';

const PERMISO_EXPORTACIONES = 'rep.exportaciones.administrar';
const IVA = 16; // el impuesto de la siembra común (IVA16), incluido en el precio de la lista de mostrador
const CLIENTE = 'Detalles Refacciones Inventadas SA';
const ADMIN = 'Detalles administrador';

/** Productos propios (inventados). Precios con IVA incluido; los números dan centavos exactos. */
export const P = {
  balata: {
    codigo: 'DET-001',
    nombre: 'Detalles balata trasera inventada',
    precio: 116,
    costo: 40,
    existencia: 20,
  },
  filtro: {
    codigo: 'DET-002',
    nombre: 'Detalles filtro de aire inventado',
    precio: 58,
    costo: 20,
    existencia: 20,
  },
  // Entre el mínimo y el punto de reorden: con el punto de reorden está por agotarse; con el mínimo no lo estaría.
  agota: {
    codigo: 'DET-AG1',
    nombre: 'Detalles bujía por agotarse',
    precio: 58,
    costo: 20,
    existencia: 5,
    umbral: { minimo: 2, puntoReorden: 8, maximo: 20 },
  },
  // Arriba de su punto de reorden: no está por agotarse.
  sobra: {
    codigo: 'DET-AG2',
    nombre: 'Detalles bujía con existencia',
    precio: 58,
    costo: 20,
    existencia: 10,
    umbral: { minimo: 2, puntoReorden: 6, maximo: 20 },
  },
};

/** La venta a crédito: 3 balatas con 10 % de descuento a mano y 2 filtros sin descuento. */
const LINEAS = [
  { p: P.balata, cantidad: 3, descuento: 10 },
  { p: P.filtro, cantidad: 2, descuento: 0 },
];

/** Exacto o nada: el cálculo propio no redondea; si los números de la siembra dejaran fracción, el recorrido lo dice. */
const exacto = (num, den, que) => {
  if (num % den !== 0) throw new Error(`El cálculo propio de ${que} no da centavos exactos`);
  return num / den;
};

/** Cálculo propio en centavos enteros (precio con impuesto incluido, SPEC-VEN-001 §5: subtotal = total − impuestos). */
export const M = (() => {
  const lineas = LINEAS.map((l) => {
    const importe = exacto(l.cantidad * cts(l.p.precio) * (100 - l.descuento), 100, l.p.codigo);
    const impuesto = exacto(importe * IVA, 100 + IVA, `el IVA de ${l.p.codigo}`);
    return { codigo: l.p.codigo, cantidad: l.cantidad, descuento: l.descuento, importe, impuesto };
  });
  const total = lineas.reduce((s, l) => s + l.importe, 0); // 313.20 + 116.00 = 429.20
  const impuestos = lineas.reduce((s, l) => s + l.impuesto, 0); // 43.20 + 16.00 = 59.20
  const anticipo = cts(300);
  const pendiente = 2 * cts(P.filtro.precio); // la venta pendiente de cobro que paga el anticipo: 116.00
  const devuelto = cts(50);
  return {
    lineas,
    total,
    impuestos,
    subtotal: total - impuestos, // 370.00
    anticipo,
    aplicado: pendiente,
    devuelto,
    saldoAnticipo: anticipo - pendiente - devuelto, // 134.00
  };
})();

const pesosDe = (c) => (c / 100).toFixed(2);
const plural = (n, uno, varios) => `${n} ${n === 1 ? uno : varios}`;
/** «$1,234.50» -> centavos. */
const enCts = (t) => cts((t ?? '').replace(/[^\d.-]/g, '') || NaN);
const sumaDias = (iso, n) => {
  const d = new Date(`${iso}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
};
const esperar = (ms) => new Promise((r) => setTimeout(r, ms));
const consulta = (filtros) =>
  new URLSearchParams({ ...filtros, pagina: '1', tamano: '200' }).toString();

/** Las mismas consultas que hace el tablero de Inicio (reportes de REP), con el token de quien lo mira. */
async function tablero(c, token, hoy) {
  const rep = (reporte, filtros = {}) =>
    c.exigir([200], 'GET', `/rep/${reporte}?${consulta(filtros)}`, { token });
  const [ventas, cartera, vencidos, agotarse] = await Promise.all([
    rep('ventas', { desde: hoy, hasta: hoy }),
    rep('cartera'),
    rep('cartera', { soloVencidos: 'true' }),
    rep('por-agotarse'),
  ]);
  return {
    ventaNeta: cts(ventas.totales?.ventaNeta ?? 0),
    documentos: Number(ventas.totales?.documentos ?? 0),
    saldo: cts(cartera.totales?.saldo ?? 0),
    clientesVencidos: Number(vencidos.totales?.clientes ?? 0),
    productos: Number(agotarse.totales?.productos ?? agotarse.total),
    filasAgotarse: agotarse.datos ?? [],
  };
}

/**
 * Una operación que puede pedir la autorización de otra persona (428): el administrador de la siembra la aprueba y se repite
 * con la misma clave y `autorizacionId` en la raíz, como lo hace el interceptor de la pantalla.
 */
async function conAutorizacion(c, s, ruta, token, cuerpo, esperados) {
  const clave = randomUUID();
  let r = await c.llamar('POST', ruta, { token, cuerpo, clave });
  if (r.estado === 428) {
    const id = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${id}/aprobar`, {
      token: s.admin,
      cuerpo: { motivo: 'Autorizado en el recorrido de detalles' },
    });
    r = await c.llamar('POST', ruta, { token, cuerpo: { ...cuerpo, autorizacionId: id }, clave });
  }
  if (!esperados.includes(r.estado))
    throw new Error(`POST ${ruta} -> ${r.estado}: ${r.texto.slice(0, 400)}`);
  return r.cuerpo;
}

export async function preparar(c, s) {
  const t = s.admin;
  const formas = (
    await c.exigir([200], 'GET', '/core/catalogos/formas-pago?pagina=1&tamano=50', { token: t })
  ).datos;
  const ef = formas.find((f) => f.tipo === 'efectivo');

  // Personas: el administrador (copia del rol de origen, que trae `rep.exportaciones.administrar`) y una con todo CORE y REP
  // menos ese permiso, para ver que Administración no ofrece «Exportaciones».
  const admin = await usuarioConOrigen(c, s, 'Administrador de empresa', 'detadmin', ADMIN);
  const catalogo = await c.exigir([200], 'GET', '/core/permisos', { token: t });
  const sinExportaciones = (catalogo.datos ?? catalogo)
    .map((x) => x.codigo)
    .filter((k) => (k.startsWith('core.') || k.startsWith('rep.')) && k !== PERMISO_EXPORTACIONES);
  const sinExp = await usuarioConRol(
    c,
    t,
    s.empresaId,
    'detsinexp',
    'Detalles sin exportaciones',
    sinExportaciones,
  );
  const ta = (await c.iniciarSesion(admin.acceso, admin.contrasena)).token;
  const hoy = (await c.exigir([200], 'GET', '/rep', { token: ta })).hoy;

  // Productos propios con precio y existencia en el almacén de venta.
  const ids = {};
  for (const x of Object.values(P)) {
    const cp = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo: 'producto',
        codigo: x.codigo,
        nombre: x.nombre,
        unidadMedidaId: s.unidadId,
        impuestoIds: [s.ivaId],
      },
    });
    ids[x.codigo] = cp.id;
    await c.exigir([201], 'POST', '/cat/precios', {
      token: t,
      cuerpo: { conceptoId: cp.id, listaPrecioId: s.listaId, importe: x.precio },
    });
    await c.exigir([201], 'POST', '/inv/movimientos', {
      token: t,
      cuerpo: {
        tipo: 'entrada_ajuste',
        conceptoId: cp.id,
        almacenId: s.almacenId,
        cantidad: x.existencia,
        costoUnitario: x.costo,
        motivoId: s.motivoInvId,
        observaciones: 'Existencia inicial del recorrido de detalles',
      },
    });
  }

  // «Por agotarse»: la API antes y después de fijar los umbrales de los dos productos propios.
  const agotarseAntes = await tablero(c, ta, hoy);
  for (const x of [P.agota, P.sobra])
    await c.exigir([200, 201], 'PUT', '/inv/productos-almacen', {
      token: t,
      cuerpo: { conceptoId: ids[x.codigo], almacenId: s.almacenId, ...x.umbral },
    });
  const agotarseDespues = await tablero(c, ta, hoy);

  // Cliente con crédito y la venta a crédito: la API justo antes y justo después, para saber cuánto movió.
  const cliente = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: { tipoPersona: 'moral', nombre: CLIENTE, roles: ['cliente'], confirmaDistinto: true },
  });
  await c.exigir([200, 201], 'PUT', `/fin/creditos/${cliente.id}`, {
    token: t,
    cuerpo: { limite: 5000, diasPlazo: 30 },
  });
  const antes = await tablero(c, ta, hoy);
  const venta = await conAutorizacion(
    c,
    s,
    '/ven/documentos',
    ta,
    {
      documentoId: randomUUID(),
      clienteId: cliente.id,
      lineas: LINEAS.map((l) => ({
        lineaId: randomUUID(),
        conceptoId: ids[l.p.codigo],
        cantidad: l.cantidad,
        ...(l.descuento ? { descuentoManual: l.descuento } : {}),
      })),
      totalEsperado: Number(pesosDe(M.total)),
      aCredito: true,
    },
    [201],
  );
  const despues = await tablero(c, ta, hoy);

  // Anticipo de 300.00 en una caja propia: paga una venta pendiente de 116.00 y se devuelven 50.00 a saldo a favor.
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'CDT', nombre: 'Caja de detalles' },
  });
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: ta,
    cuerpo: { cajaId: caja.id, fondoInicial: 100 },
  });
  const motivo = await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: {
      clave: 'DDET',
      descripcion: 'Detalles: el cliente cambia de idea',
      tipo: 'devolucionAnticipo',
    },
  });
  const recibido = await c.exigir([200, 201], 'POST', '/pos/cobros', {
    token: ta,
    cuerpo: {
      documentoTipo: 'ven.anticipo',
      documentoId: randomUUID(),
      pagos: [{ pagoId: randomUUID(), formaPagoId: ef.clave, importe: M.anticipo / 100 }],
      anticipo: { importe: M.anticipo / 100, clienteId: cliente.id },
    },
  });
  const anticipoId = recibido.anticipo.id;
  const pendiente = await c.exigir([201], 'POST', '/ven/documentos', {
    token: ta,
    cuerpo: {
      documentoId: randomUUID(),
      clienteId: cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: ids[P.filtro.codigo], cantidad: 2 }],
      totalEsperado: M.aplicado / 100,
      aCredito: false,
    },
  });
  const leido = () => c.exigir([200], 'GET', `/ven/anticipos/${anticipoId}`, { token: ta });
  await c.exigir([200], 'POST', `/ven/anticipos/${anticipoId}/aplicar`, {
    token: ta,
    cuerpo: {
      aplicacionId: randomUUID(),
      documentoId: pendiente.id,
      importe: M.aplicado / 100,
      version: (await leido()).version,
    },
  });
  await conAutorizacion(
    c,
    s,
    `/ven/anticipos/${anticipoId}/devolver`,
    ta,
    {
      devolucionId: randomUUID(),
      importe: M.devuelto / 100,
      motivoId: motivo.id,
      observaciones: 'Devolución del recorrido de detalles',
      version: (await leido()).version,
    },
    [200],
  );

  // Una exportación en segundo plano (120 días pasan del máximo en línea, 93 por omisión), y se espera a que termine.
  const pedida = await c.llamar(
    'GET',
    `/rep/ventas?desde=${sumaDias(hoy, -120)}&hasta=${hoy}&formato=xlsx`,
    { token: ta },
  );
  if (pedida.estado !== 202)
    throw new Error(`La exportación no se encoló: ${pedida.estado} ${pedida.texto.slice(0, 300)}`);
  const exportacionId = pedida.cuerpo.exportacionId;
  for (let i = 0; i < 90; i++) {
    const e = await c.exigir([200], 'GET', `/rep/exportaciones/${exportacionId}`, { token: ta });
    if (['lista', 'fallida'].includes(e.estado)) break;
    await esperar(1000);
  }

  return {
    personas: {
      admin: { acceso: admin.acceso, contrasena: admin.contrasena },
      sinExp: { acceso: sinExp.acceso, contrasena: sinExp.contrasena },
    },
    hoy,
    cliente: CLIENTE,
    ventaId: venta.id,
    folioVenta: venta.folio,
    anticipoId,
    folioAnticipo: recibido.anticipo.folio,
    exportacionId,
    deltas: {
      ventaNeta: despues.ventaNeta - antes.ventaNeta,
      documentos: despues.documentos - antes.documentos,
      saldo: despues.saldo - antes.saldo,
      agotarse: agotarseDespues.productos - agotarseAntes.productos,
    },
  };
}

/** Etiquetas de estado de la pantalla de exportaciones (IT-892). */
const ESTADO_DE_EXPORTACION = {
  pendiente: 'En espera',
  procesando: 'Preparándose',
  lista: 'Lista',
  fallida: 'Falló',
  caducada: 'Caducó',
};
const firma = (pagina) =>
  `${pagina?.total}:` + (pagina?.datos ?? []).map((x) => `${x.id}|${x.estado}`).join(',');

export async function comprobar({ c, v, extra }) {
  const D = v.datos.detalles ?? {};
  const ta = (await c.iniciarSesion(extra.personas.admin.acceso, extra.personas.admin.contrasena))
    .token;
  const tsin = (
    await c.iniciarSesion(extra.personas.sinExp.acceso, extra.personas.sinExp.contrasena)
  ).token;
  comprueba('Detalles: el guion llegó al final', D.terminado === true, todo(D.pendiente));

  // 1. Inicio: lo que la pantalla mostró es lo que la API da ahora a la misma persona (nada cambió desde el guion).
  const ahora = await tablero(c, ta, extra.hoy);
  const ind = Object.fromEntries((D.indicadores ?? []).map((i) => [i.id, i]));
  const tarjetas = Object.fromEntries((D.atencion ?? []).map((a) => [a.id, a]));
  comprueba(
    'Inicio: muestra «Vendido hoy», «Por cobrar» y «Productos por agotarse»',
    ind.vendido && ind.cobrar && ind.agotarse,
    todo(D.indicadores),
  );
  igual('Inicio, vendido: título', ind.vendido?.titulo, 'Vendido hoy');
  igual(
    'Inicio, vendido: la cifra es la venta neta de hoy de la API (centavos)',
    enCts(ind.vendido?.cifra),
    ahora.ventaNeta,
  );
  igual(
    'Inicio, vendido: el número de ventas es el de la API',
    ind.vendido?.nota,
    plural(ahora.documentos, 'venta', 'ventas'),
  );
  igual(
    'API: la venta a crédito sumó su total a la venta neta de hoy (cálculo propio)',
    extra.deltas.ventaNeta,
    M.total,
  );
  igual('API: la venta a crédito sumó una venta a las de hoy', extra.deltas.documentos, 1);
  igual('Inicio, por cobrar: título', ind.cobrar?.titulo, 'Por cobrar');
  igual(
    'Inicio, por cobrar: la cifra es el saldo de la cartera de la API (centavos)',
    enCts(ind.cobrar?.cifra),
    ahora.saldo,
  );
  igual(
    'Inicio, por cobrar: los clientes con saldo vencido son los de la API',
    ind.cobrar?.nota,
    plural(ahora.clientesVencidos, 'cliente con saldo vencido', 'clientes con saldo vencido'),
  );
  igual(
    'API: la venta a crédito sumó su total a la cartera (cálculo propio)',
    extra.deltas.saldo,
    M.total,
  );
  comprueba(
    'Inicio: la tarjeta de saldo vencido sale solo si la API cuenta clientes vencidos',
    Boolean(tarjetas.vencidos) === ahora.clientesVencidos > 0,
    todo(tarjetas.vencidos ?? null),
  );
  igual(
    'Inicio, por agotarse: la cifra es la de la API',
    Number(ind.agotarse?.cifra),
    ahora.productos,
  );
  igual('Inicio, por agotarse: nota', ind.agotarse?.nota, 'en su punto de reorden');
  igual(
    'Inicio, por agotarse: «Lo que pide atención» cuenta lo mismo',
    tarjetas.agotarse?.titulo,
    plural(ahora.productos, 'producto por agotarse', 'productos por agotarse'),
  );
  igual('API: los umbrales sembrados sumaron uno solo a «Por agotarse»', extra.deltas.agotarse, 1);
  const filaDe = (codigo) =>
    ahora.filasAgotarse.find((f) => JSON.stringify(f).includes(`"${codigo}"`));
  const agota = filaDe(P.agota.codigo);
  comprueba(
    `Por agotarse usa el punto de reorden: ${P.agota.codigo} (existencia ${P.agota.existencia}, mínimo ${P.agota.umbral.minimo}, reorden ${P.agota.umbral.puntoReorden}) está`,
    Boolean(agota) &&
      Number(agota.existencia) === P.agota.existencia &&
      Number(agota.puntoReorden) === P.agota.umbral.puntoReorden &&
      Number(agota.existencia) > Number(agota.minimo),
    todo(agota ?? null),
  );
  comprueba(
    `Por agotarse: ${P.sobra.codigo} (existencia ${P.sobra.existencia} sobre su reorden ${P.sobra.umbral.puntoReorden}) no está`,
    !filaDe(P.sobra.codigo),
    todo(filaDe(P.sobra.codigo) ?? null),
  );
  // Con la bandera del taller encendida en la copia (por `rediseno`), su indicador también es el de la API.
  if (ind.taller) {
    const tl = await c.exigir([200], 'GET', '/rep/taller', { token: ta });
    igual(
      'Inicio, taller: las órdenes abiertas son las de la API',
      Number(ind.taller.cifra),
      (tl.abiertas ?? []).reduce((n, a) => n + Number(a.total ?? 0), 0),
    );
  }

  // 2. Ventas > Documentos, detalle de la venta a crédito: contra la API y contra el cálculo propio.
  const V = D.venta ?? {};
  const doc = await c.exigir([200], 'GET', `/ven/documentos/${extra.ventaId}`, { token: ta });
  igual(
    'Detalle de venta: columnas',
    (V.columnas ?? []).join(' | '),
    'Producto | Cantidad | Descuento | Importe | Costo',
  );
  igual(
    'Detalle de venta: un renglón por línea de la API',
    (V.filas ?? []).length,
    doc.lineas.length,
  );
  for (const e of M.lineas) {
    const l = LINEAS.find((x) => x.p.codigo === e.codigo);
    const a = doc.lineas.find((x) => x.codigo === e.codigo);
    const f = (V.filas ?? []).find((x) => (x[0] ?? '').startsWith(e.codigo)) ?? [];
    const d = `Detalle de venta, ${e.codigo}`;
    comprueba(`${d}: está en la API`, Boolean(a), todo(doc.lineas.map((x) => x.codigo)));
    comprueba(
      `${d}: Producto con código y descripción de la API`,
      Boolean(a) && hay(f[0] ?? '', a.descripcion),
      todo(f[0]),
    );
    igual(`${d}: Cantidad`, parseFloat(f[1]), e.cantidad);
    igual(`${d}: Cantidad de la API`, Number(a?.cantidad), e.cantidad);
    igual(`${d}: Descuento (%)`, Number((f[2] ?? '').replace(/[^\d.]/g, '') || 0), e.descuento);
    igual(
      `${d}: Descuento de la API (%)`,
      a?.descuento?.tipo === 'ninguno' ? 0 : Number(a?.descuento?.porcentaje ?? 0),
      e.descuento,
    );
    igual(`${d}: Importe en pantalla (centavos)`, enCts(f[3]), e.importe);
    igual(`${d}: Importe de la API (centavos)`, cts(a?.importe), e.importe);
    igual(`${d}: Costo en pantalla es el de la API`, enCts(f[4]), cts(a?.costoUnitario));
    igual(`${d}: Costo de la API es el sembrado`, cts(a?.costoUnitario), cts(l.p.costo));
  }
  const R = V.resumen ?? {};
  for (const [campo, clave, esperado] of [
    ['Subtotal', 'subtotal', M.subtotal],
    ['Impuestos', 'impuestos', M.impuestos],
    ['Total', 'total', M.total],
  ]) {
    igual(`Detalle de venta: ${campo} en pantalla (centavos)`, enCts(R[campo]), cts(doc[clave]));
    igual(
      `Detalle de venta: ${campo} de la API contra el cálculo propio`,
      cts(doc[clave]),
      esperado,
    );
  }
  igual('Detalle de venta: folio', R.Folio, doc.folio);
  igual('Detalle de venta: cliente', R.Cliente, CLIENTE);
  const insignias = V.insignias ?? [];
  comprueba(
    'Detalle de venta: el estado es el de la API',
    insignias.includes(doc.estado === 'confirmado' ? 'Confirmado' : 'Cancelado'),
    `${todo(insignias)} estado=${doc.estado}`,
  );
  const falta = insignias.find((x) => x.startsWith('Falta cobrar'));
  if (doc.saldoPorPagar > 0)
    igual(
      'Detalle de venta: «Falta cobrar» es el saldo de la API',
      enCts(falta),
      cts(doc.saldoPorPagar),
    );
  else
    comprueba(
      'Detalle de venta: sin saldo por pagar no dice «Falta cobrar»',
      !falta,
      todo(insignias),
    );
  // Facturación (`fis`) está apagada en esta copia: el estado del comprobante no se pinta ni se pide (lo recorre `facturacion`).
  igual(
    'Detalle de venta: con `fis` apagada no pinta el estado del comprobante',
    V.estadoFiscal,
    0,
  );
  igual(
    'Detalle de venta: con `fis` apagada no pide el estado del comprobante',
    (V.consultasFiscales ?? []).length,
    0,
  );

  // 3. Ventas > Anticipos, detalle: contra la API y contra el cálculo propio.
  const A = D.anticipo ?? {};
  const ant = await c.exigir([200], 'GET', `/ven/anticipos/${extra.anticipoId}`, { token: ta });
  for (const [campo, clave, esperado] of [
    ['Importe', 'importe', M.anticipo],
    ['Aplicado', 'aplicado', M.aplicado],
    ['Devuelto', 'devuelto', M.devuelto],
    ['Saldo', 'saldo', M.saldoAnticipo],
  ]) {
    igual(`Detalle de anticipo: ${campo} en pantalla (centavos)`, enCts(A[clave]), cts(ant[clave]));
    igual(
      `Detalle de anticipo: ${campo} de la API contra el cálculo propio`,
      cts(ant[clave]),
      esperado,
    );
  }
  const movs = A.movimientos ?? [];
  igual(
    'Detalle de anticipo: un renglón por movimiento de la API',
    movs.length,
    ant.aplicaciones.length,
  );
  igual(
    'API: movimientos del anticipo (una aplicación y una devolución)',
    ant.aplicaciones.length,
    2,
  );
  ant.aplicaciones.forEach((m, i) => {
    const [, tipo, importe] = (movs[i] ?? '').split(' · ');
    const etiqueta =
      m.tipo === 'devolucion'
        ? 'Devolución'
        : m.compensaAId
          ? 'Aplicación revertida'
          : 'Aplicación';
    igual(`Detalle de anticipo, movimiento ${i + 1}: tipo`, tipo, etiqueta);
    igual(
      `Detalle de anticipo, movimiento ${i + 1}: importe (centavos)`,
      enCts(importe),
      cts(m.importe),
    );
  });
  igual(
    'Detalle de anticipo: botón «Reimprimir comprobante»',
    A.reimprimir,
    'Reimprimir comprobante',
  );
  const papel = A.comprobante ?? '';
  comprueba(
    'Detalle de anticipo: la reimpresión es el comprobante del anticipo, como copia y con su importe',
    ['COMPROBANTE DE ANTICIPO', 'COPIA', pesosDe(M.anticipo)].every((x) => hay(papel, x)),
    todo(papel),
  );

  // 4. Administración > Exportaciones: solo la lista; presente para el administrador, oculta sin el permiso.
  const E = D.exportaciones ?? {};
  const deLaEmpresa = await c.exigir(
    [200],
    'GET',
    '/rep/administracion/exportaciones?pagina=1&tamano=50',
    { token: ta },
  );
  const mia = (deLaEmpresa.datos ?? []).find((x) => x.id === extra.exportacionId);
  comprueba(
    'API: la exportación sembrada está en la lista de la empresa',
    Boolean(mia),
    todo(deLaEmpresa.total),
  );
  igual('API: la exportación sembrada terminó lista', mia?.estado, 'lista');
  const todasAdmin = [...(E.pestanas?.visibles ?? []), ...(E.pestanas?.mas ?? [])];
  comprueba(
    'Administración del administrador: «Exportaciones» como pestaña o en «Más opciones»',
    todasAdmin.includes('Exportaciones'),
    todo(todasAdmin),
  );
  comprueba(
    'Exportaciones: la pantalla recibió su lista',
    E.estado === 200 && E.url,
    `${E.estado} ${E.url}`,
  );
  if (E.url) {
    const otra = await c.llamar('GET', E.url, { token: ta });
    igual(
      'Exportaciones: la lista que recibió la pantalla es la de la API ahora',
      firma(otra.cuerpo),
      firma(E.cuerpo),
    );
  }
  igual(
    'Exportaciones: la más reciente de la lista es la sembrada',
    E.cuerpo?.datos?.[0]?.id,
    extra.exportacionId,
  );
  igual(
    'Exportaciones: columnas',
    (E.columnas ?? []).join(' | '),
    'Solicitada | Usuario | Sucursal | Reporte | Formato | Estado | Vence',
  );
  const fila = E.filas?.[0] ?? [];
  const sucursales = await c.llamar('GET', '/core/sucursales?pagina=1&tamano=200', { token: ta });
  const sucursal =
    (sucursales.cuerpo?.datos ?? []).find((x) => x.id === mia?.sucursalId)?.nombre ??
    'Sucursal no disponible';
  igual('Exportaciones, primera fila: Usuario', fila[1], ADMIN);
  igual('Exportaciones, primera fila: Sucursal', fila[2], sucursal);
  igual('Exportaciones, primera fila: Reporte (título de la API)', fila[3], mia?.titulo);
  igual('Exportaciones, primera fila: Formato', fila[4], 'Hoja de cálculo');
  igual(
    'Exportaciones, primera fila: Estado (el de la API)',
    fila[5],
    ESTADO_DE_EXPORTACION[mia?.estado],
  );
  igual('Exportaciones: ningún botón ni enlace de descarga', E.descargas, 0);
  igual('Exportaciones: la pantalla no pidió ningún archivo', (E.archivos ?? []).length, 0);
  // Sin el permiso: Administración sí se ve, «Exportaciones» no, y el servidor la niega.
  const S = D.sinExportaciones ?? {};
  const todasSin = [...(S.visibles ?? []), ...(S.mas ?? [])];
  comprueba('Sin el permiso: Administración abre con sus pestañas', todasSin.length > 0, todo(S));
  comprueba(
    'Sin el permiso: «Exportaciones» no está ni como pestaña ni en «Más opciones»',
    todasSin.length > 0 && !todasSin.includes('Exportaciones'),
    todo(todasSin),
  );
  const negada = await c.llamar('GET', '/rep/administracion/exportaciones?pagina=1&tamano=50', {
    token: tsin,
  });
  igual('Sin el permiso: la API niega la lista (403)', negada.estado, 403);

  limpieza(v, 'Detalles del rediseño');
}
