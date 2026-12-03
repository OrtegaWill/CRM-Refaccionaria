// RECORRIDO DE COTIZACIONES (IT-052): lo que se comprueba del lado del servidor tras el guion del navegador
// (`navegador/cotizaciones.mjs`). Producto BAL-001 (precio de lista 116.00 con IVA). Cálculo propio en centavos enteros.
import { randomUUID } from 'node:crypto';
import { DATOS, usuarioConOrigen, usuarioConRol } from './sembrar.mjs';
import { comprueba, cts, igual, limpieza, pesos, sql, todo } from './comun.mjs';

// El vendedor de origen NO abre turno ni cobra (`pos.turno.abrir` y `pos.cobro.registrar` son de cajero, supervisor y gerente): este guion
// lo hace todo con una sola persona, así que lleva el rol armado a mano. Se reportó al coordinador (IT-052).
const PERMISOS_VENDEDOR = [
  'ven.venta.crear',
  'ven.cotizacion.crear',
  'ven.descuento.manual',
  'pos.turno.abrir',
  'pos.cobro.registrar',
  'cat.producto.consultar',
  'cat.precio.consultar',
  'inv.existencia.consultar',
  'ter.tercero.consultar',
];

const LISTA = cts(DATOS.precioConIva); // 116.00
const DESCUENTO = 10; // % por línea
const PRECIO_FIRME = Math.round((LISTA * (100 - DESCUENTO)) / 100); // 104.40 (el precio de lista ya incluye el IVA)
const PRECIO_NUEVO = cts(130); // la lista sube después de cotizar
const M = {
  cotizadas: 4,
  total: 4 * PRECIO_FIRME, // 417.60
  base: Math.round((4 * PRECIO_FIRME) / 1.16), // 360.00
  primera: { piezas: 1, total: PRECIO_FIRME, recibido: cts(200) },
  segunda: { piezas: 3, total: 3 * PRECIO_FIRME, recibido: cts(320) },
};
M.primera.cambio = M.primera.recibido - M.primera.total; // 95.60
M.segunda.cambio = M.segunda.recibido - M.segunda.total; // 6.80
M.iva = M.total - M.base; // 57.60
export const MODELO = M;
export const PRECIO_DE_LISTA_NUEVO = PRECIO_NUEVO;

async function nueva(c, token, s, piezas, total) {
  return c.exigir([201], 'POST', '/ven/cotizaciones', {
    token,
    cuerpo: {
      cotizacionId: randomUUID(),
      clienteId: s.cliente.id,
      lineas: [{ lineaId: randomUUID(), conceptoId: s.producto.id, cantidad: piezas }],
      totalEsperado: total,
    },
  });
}

export async function preparar(c, s) {
  const t = s.admin;
  await c.exigir([200], 'PUT', '/core/parametros/ven.cotizacion_vigencia_dias', {
    token: t,
    cuerpo: { nivel: 'empresa', valor: '15' },
  });
  const caja = await c.exigir([201], 'POST', '/pos/cajas', {
    token: t,
    cuerpo: { clave: 'C3', nombre: 'Caja tres' },
  });
  await c.exigir([201], 'POST', '/core/catalogos/motivos', {
    token: t,
    cuerpo: { clave: 'PRE', descripcion: 'Precio alto', tipo: 'perdidaCotizacion' },
  });
  const vendedor = await usuarioConRol(c, t, s.empresaId, 'vendedor1', 'Vendedor de prueba', [
    ...PERMISOS_VENDEDOR,
  ]);
  // Quien autoriza el descuento: el gerente de sucursal (copia del rol de origen).
  const jefe = await usuarioConOrigen(
    c,
    s,
    'Gerente de sucursal',
    'jefe1',
    'Jefe de ventas de prueba',
  );
  const sesion = (await c.iniciarSesion(vendedor.acceso, vendedor.contrasena)).token;
  await c.exigir([201], 'POST', '/pos/turnos', {
    token: sesion,
    cuerpo: { cajaId: caja.id, fondoInicial: 300 },
  });
  // Dos cotizaciones ya hechas: una se pierde con motivo y otra se deja vencer (se le pone una fecha pasada en la base).
  const aPerder = await nueva(c, sesion, s, 2, 232);
  const vencida = await nueva(c, sesion, s, 2, 232);
  sql(
    `UPDATE ven_cotizacion SET vigente_hasta = '2020-01-01' WHERE id = UUID_TO_BIN('${vencida.id}')`,
  );
  const aEditar = await nueva(c, sesion, s, 2, 232);
  const admin = { token: t, terminal: c.tokenTerminal };
  return {
    vendedor,
    jefe,
    aPerder: aPerder.folio,
    aEditar: { id: aEditar.id, folio: aEditar.folio },
    vencida: vencida.folio,
    admin,
    listaId: s.listaId,
    productoId: s.producto.id,
    descuento: DESCUENTO,
    precioNuevo: pesos(PRECIO_NUEVO),
  };
}

const texto = (t) => (t ?? '').replace(/\s+/g, ' ');
const importeDe = (t) => cts((t ?? '').match(/\d[\d,]*\.\d{2}/)?.[0]?.replace(/,/g, ''));

export async function comprobar({ c, s, v, extra }) {
  const D = v.datos;
  const t = s.admin;

  // 1. Lo que la pantalla mostró, contra el cálculo propio.
  igual(
    'Total de la cotización en el ticket (4 × 104.40, descuento del 10 %)',
    importeDe(D.totalDelTicket),
    M.total,
  );
  igual('Total de la cotización en el detalle', importeDe(D.totalEnDetalle), M.total);
  igual(
    'Total de la parte convertida (1 × 104.40)',
    importeDe(D.primeraVenta?.total),
    M.primera.total,
  );
  comprueba(
    'El corte de red al cobrar ocurrió y la pantalla dice que no hubo respuesta y que se repite con los mismos datos',
    D.primeraVenta?.corte?.cortado === true &&
      /No se recibió respuesta/.test(D.primeraVenta.corte.texto ?? ''),
    todo(D.primeraVenta?.corte),
  );
  comprueba(
    'Una cotización editada por otra sesión: la pantalla lo dice (BR de versión) y se vuelve a leer',
    D['ediciónAjena']?.estado === 200 && /Otra persona cambió/.test(D.versionVieja ?? ''),
    todo(D['ediciónAjena']) + ' ' + (D.versionVieja ?? ''),
  );
  igual('Cambio de la primera venta', importeDe(D.primeraVenta?.cambio), M.primera.cambio);
  comprueba(
    'Con la lista en 130.00 la pantalla avisa que cambiaron los precios y dice el firme (104.40) y el de hoy (130.00)',
    /Cambiaron los precios/.test(D.avisoDePrecios ?? '') &&
      /104\.40/.test(D.avisoDePrecios) &&
      /130\.00/.test(D.avisoDePrecios),
    D.avisoDePrecios,
  );
  igual(
    'El ticket convertido sigue en el precio firme (3 × 104.40)',
    importeDe(D.totalDeLaSegunda),
    M.segunda.total,
  );
  igual('Cambio de la segunda venta', importeDe(D.segundaVenta?.cambio), M.segunda.cambio);
  comprueba('La cotización perdida dice su motivo', /Precio alto/.test(D.perdida ?? ''), D.perdida);
  comprueba(
    'La vencida avisa, no ofrece «Convertir en venta» y sí traerla con precios de hoy',
    D.vencida?.avisa === true &&
      D.vencida?.ofreceConvertir === false &&
      D.vencida?.ofreceHoy === true,
    todo(D.vencida),
  );

  // 2. La API y la base, contra el cálculo propio.
  const lista = (await c.exigir([200], 'GET', '/ven/cotizaciones?pagina=1&tamano=20', { token: t }))
    .datos;
  igual('Cuatro cotizaciones (sin duplicados)', lista.length, 4);
  const q1 = lista.find((x) => x.folio === D.folio);
  const cot = await c.exigir([200], 'GET', `/ven/cotizaciones/${q1.id}`, { token: t });
  igual('Total cotizado, al centavo', cts(cot.total), M.total);
  igual('Base (sin IVA), al centavo', cts(cot.subtotal), M.base);
  igual('IVA, al centavo', cts(cot.impuestos), M.iva);
  igual('Precio aplicado de la línea (firme)', cts(cot.lineas[0].precioAplicado), PRECIO_FIRME);
  igual('Descuento de la línea (%)', cot.lineas[0].descuento.porcentaje, DESCUENTO);
  igual('Estado final de la cotización', cot.estado, 'convertida');
  igual('Piezas convertidas (1 + 3)', cot.lineas[0].cantidadConvertida, 4);
  igual('Conversiones registradas', cot.conversiones.length, 2);
  comprueba(
    'Ninguna respuesta de la cotización trae costo ni margen',
    !/costo|margen/i.test(JSON.stringify(cot)),
    '',
  );
  const docs = sql(
    "SELECT total, origen_tipo FROM ven_documento WHERE origen_tipo = 'ven.cotizacion' ORDER BY total",
  ).map((d) => [cts(d[0]), d[1]]);
  igual(
    'Ventas nacidas de la cotización (sin duplicar), a precio firme',
    docs.map((d) => d[0]).join(','),
    [M.primera.total, M.segunda.total].sort((a, b) => a - b).join(','),
  );
  const lineas = sql(
    "SELECT l.precio_aplicado FROM ven_documento_linea l JOIN ven_documento d ON d.id = l.documento_id WHERE d.origen_tipo = 'ven.cotizacion' ORDER BY 1",
  );
  igual(
    'La copia de lo vendido guarda el precio firme en las dos líneas',
    lineas.map((l) => cts(l[0])).join(','),
    `${PRECIO_FIRME},${PRECIO_FIRME}`,
  );
  const estados = Object.fromEntries(lista.map((x) => [x.folio, x.estado]));
  igual('La cotización perdida quedó perdida', estados[extra.aPerder], 'perdida');
  igual('La vencida sigue sin convertirse', estados[extra.vencida] === 'convertida', false);
  // El PDF que bajó la pantalla (texto extraído en el contenedor): lo cotizado y nada de costos.
  const pdf = texto(D.pdfTexto);
  comprueba(
    'El PDF dice el folio, el cliente y el total cotizado',
    pdf.includes(D.folio) && pdf.includes('Transportes Ficticios') && /417\.60/.test(pdf),
    pdf.slice(0, 300),
  );
  comprueba('El PDF no trae costo ni margen', !/costo|margen/i.test(pdf), '');
  comprueba('El PDF se convirtió a imagen y se miró', D.pdfImagen === true, String(D.pdfImagen));

  limpieza(v, 'Cotizaciones');
}
