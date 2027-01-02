// Capítulo de COMPRAS del recorrido «manual» (IT-1405; DEC-345): las diez capturas de `docs/manual-usuario/compras/`. Se pide
// con `recorrido.mjs manual --capitulo compras`. El guion está en `navegador/manual-compras.mjs` (y ahí, la lista de capturas:
// `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: `supervisor1`, el almacén principal, los proveedores y los dos
// productos por debajo de su punto de reorden, que llenan la sugerencia de compra) y agrega por la API, con datos inventados,
// solo lo que piden los estados de la ficha:
//   - un proveedor nuevo y dos productos nuevos (sin existencia ni precio: solo se compran), con su código de proveedor;
//   - una requisición con los dos productos y dos cotizaciones que la responden, la del proveedor nuevo y la del primer
//     proveedor de la siembra común (costos y plazos distintos: la comparación marca un menor costo y un menor plazo);
//   - una orden de compra en blanco, confirmada y enviada (al enviarse nace su compra registrada; no mueve inventario);
//   - una compra recibida en parte (lo pendiente queda a la vista en su detalle) y otra recibida completa del mismo producto a
//     otro costo (el historial de costos del producto trae dos costos);
//   - la factura del proveedor que cubre la recepción de la segunda compra (documento del proveedor vigente).
// No usa ningún producto que otro capítulo elija o cuente. Antes de entregar al guion comprueba cada estado por la API
// (AC-1405-3): si alguno no se alcanzó, falla.
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual`; este capítulo la
// repite antes de tocar la API, por si se llama solo.
import { randomUUID } from 'node:crypto';
import { comprueba, igual, todo } from './comun.mjs';
import { masDias } from './manual-clientes.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { CAPTURAS, capturasHabilitadas } from './navegador/manual-compras.mjs';
import {
  planDeSiembra,
  rfcConDigitoIncorrecto,
  telefonoInventado,
  textosDelPlan,
} from './sembrar-manual.mjs';

/** El proveedor de la siembra común que da la segunda cotización (`plan.proveedores`, por índice). */
export const PROVEEDOR_COMUN = 0;

/** El producto de la siembra común por debajo de su punto de reorden que se espera ver en la sugerencia (`plan.umbrales`). */
export const UMBRAL_DE_LA_SUGERENCIA = 0;

/** Textos y cifras que siembra este capítulo (todos inventados; la prueba los revisa con la lista de palabras prohibidas). */
export const TEXTOS = Object.freeze({
  autorizacion: 'Revisado por la gerencia',
  proveedor: Object.freeze({
    nombre: 'Abastecedora de Autopartes del Bajío S.A. de C.V.',
    busqueda: 'Autopartes del Bajío',
    rfcSinDigito: 'AAB140820Q5',
    telefono: 90,
  }),
  // Los dos productos nuevos, con la unidad de la siembra común y el código con que los vende el proveedor nuevo.
  productos: Object.freeze({
    a: Object.freeze({
      codigo: 'GVR-1204',
      nombre: 'Bomba de agua con polea de 12 ranuras Galvero',
      unidad: 'PZA',
      codigoProveedor: 'ABQ-7720',
    }),
    b: Object.freeze({
      codigo: 'FNV-1211',
      nombre: 'Rótula de suspensión de cabina 22 mm Fenvik',
      unidad: 'PZA',
      codigoProveedor: 'ABQ-7731',
    }),
  }),
  requisicion: Object.freeze({
    area: 'Mostrador',
    observaciones: 'Surtir antes de la temporada de lluvias',
    lineas: Object.freeze({ a: 6, b: 10 }),
  }),
  // Dos cotizaciones de la requisición: el proveedor nuevo entrega antes; el común da menor costo en la bomba.
  cotizaciones: Object.freeze({
    nuevo: Object.freeze({ referencia: 'COT-3381', plazo: 3, costos: { a: 2110, b: 405 } }),
    comun: Object.freeze({ referencia: 'PRE-0917', plazo: 7, costos: { a: 2095, b: 420 } }),
    vigenciaDias: 20,
  }),
  orden: Object.freeze({
    observaciones: 'Entregar en el andén de recepción',
    entregaDias: 5,
    linea: Object.freeze({ producto: 'b', cantidad: 8, costo: 405 }),
  }),
  // La compra recibida en parte: de la bomba llegan 4 de 10; la rótula llega completa.
  compraParcial: Object.freeze({
    documento: 'REM-5507',
    lineas: Object.freeze([
      Object.freeze({ producto: 'a', cantidad: 10, costo: 2140, recibida: 4 }),
      Object.freeze({ producto: 'b', cantidad: 6, costo: 410, recibida: 6 }),
    ]),
  }),
  // La segunda compra de la bomba, a otro costo y recibida completa: su recepción la cubre la factura.
  compraCompleta: Object.freeze({
    documento: 'REM-5512',
    lineas: Object.freeze([
      Object.freeze({ producto: 'a', cantidad: 4, costo: 2085, recibida: 4 }),
    ]),
  }),
  factura: Object.freeze({ folio: 'FAC-5512', diasAtras: 2, venceEn: 30 }),
});

/** Los permisos que necesita el supervisor para recorrer las diez pantallas. */
export const PERMISOS_DEL_SUPERVISOR = Object.freeze([
  'com.compra.registrar',
  'cat.costo.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
  'inv.existencia.consultar',
]);

/** Documentos del proveedor: basta uno de los dos (la pantalla pide cualquiera). */
export const PERMISOS_DE_DOCUMENTOS = Object.freeze([
  'com.documento_proveedor.registrar',
  'fin.cxp.administrar',
]);

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual compras');

// ——— Lo que se calcula sin la API ———

/** Centavos enteros de un importe en pesos (sin errores de coma flotante). */
const cts = (x) => Math.round(Number(x) * 100);
/** Pesos con dos decimales a partir de centavos. */
const pesos = (c) => c / 100;

/** El impuesto (16 %) de un subtotal en pesos, al centavo. */
export const impuestoDe = (subtotal) => pesos(Math.round(cts(subtotal) * 0.16));

/** El subtotal de lo recibido de una compra (piezas recibidas por su costo), en pesos y al centavo. */
export const subtotalRecibido = (compra) =>
  pesos(compra.lineas.reduce((suma, l) => suma + cts(l.costo) * l.recibida, 0));

/** La etiqueta con que el selector de requisiciones ofrece la sembrada (`cotizacion-selector-requisicion.ts`). */
export const etiquetaDeRequisicion = (folio, area = TEXTOS.requisicion.area) =>
  area ? `${folio} · ${area}` : folio;

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1405-1). */
export function textosDelCapitulo() {
  return textosDelPlan({ TEXTOS });
}

// ——— Comprobación de estados por la API (AC-1405-3) ———

/** Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); lista de problemas. */
export function verificarEstados(l) {
  const p = [];
  const es = (que, real, esperado) => {
    if (real !== esperado) p.push(`${que}: ${real ?? 'sin leer'} (se esperaba ${esperado})`);
  };
  const permisos = new Set(l.permisosDelSupervisor ?? []);
  for (const x of PERMISOS_DEL_SUPERVISOR)
    if (!permisos.has(x)) p.push(`supervisor1: le falta ${x}`);
  if (!PERMISOS_DE_DOCUMENTOS.some((x) => permisos.has(x)))
    p.push(`supervisor1: le falta ${PERMISOS_DE_DOCUMENTOS.join(' o ')}`);
  if (!(l.sugerencia?.conCompra > 0))
    p.push('sugerencia: ningún producto con algo a comprar en el almacén principal');
  if (!l.sugerencia?.conElEsperado)
    p.push('sugerencia: no trae el producto por debajo de su punto de reorden');
  es('requisición', l.requisicion?.estado, 'registrada');
  es('orden de compra', l.orden?.estado, 'enviada');
  es('cotizaciones vigentes de la requisición', l.cotizacionesVigentes, 2);
  const renglones = l.comparacion?.renglones ?? [];
  if (new Set(renglones.map((x) => x.proveedor?.id)).size < 2)
    p.push('comparación: no trae dos proveedores');
  if (!renglones.some((x) => x.menorCosto)) p.push('comparación: ningún renglón con menor costo');
  if (!renglones.some((x) => x.menorPlazo)) p.push('comparación: ningún renglón con menor plazo');
  es('compra recibida en parte', l.compraParcial?.estado, 'parcial');
  const lineas = l.compraParcial?.lineas ?? [];
  if (!lineas.some((x) => Number(x.recibida) > 0 && Number(x.pendiente) > 0))
    p.push('compra recibida en parte: ninguna línea con recibido y pendiente');
  es('documento del proveedor', l.documento?.estado, 'vigente');
  if (!(l.productosProveedor >= 2))
    p.push(`productos por proveedor: ${l.productosProveedor ?? 0} del proveedor nuevo`);
  const costos = l.costos ?? [];
  if (new Set(costos.map((x) => cts(x.costoUnitario))).size < 2)
    p.push(`historial de costos: ${costos.length} renglones, sin dos costos distintos`);
  return p;
}

/** Lee por la API lo que `verificarEstados` revisa. `t` es el administrador y `ts` el supervisor. */
export async function leerEstados(c, { t, ts }, ids) {
  const get = (ruta, token = t) => c.exigir([200], 'GET', ruta, { token });
  const datos = (r) => r?.datos ?? [];
  const sugerencia = datos(
    await get(`/com/sugerencia-compra?almacenId=${ids.almacen}&pagina=1&tamano=100`),
  );
  const cotizaciones = datos(
    await get(`/com/cotizaciones-proveedor?requisicionId=${ids.requisicion}&pagina=1&tamano=50`),
  );
  const requisicion = await get(`/com/requisiciones/${ids.requisicion}`);
  const orden = await get(`/com/ordenes/${ids.orden}`);
  const compraParcial = await get(`/com/compras/${ids.compraParcial}`);
  const compraCompleta = await get(`/com/compras/${ids.compraCompleta}`);
  const documento = await get(`/com/documentos-proveedor/${ids.documento}`);
  return {
    permisosDelSupervisor: ((await get('/core/sesiones/permisos', ts)).permisos ?? []).map(
      (x) => x.permiso,
    ),
    sugerencia: {
      conCompra: sugerencia.filter((x) => Number(x.cantidadAComprar ?? 0) > 0).length,
      conElEsperado: sugerencia.some((x) => x.conceptoId === ids.productoDeLaSugerencia),
    },
    requisicion: { estado: requisicion.estado, folio: requisicion.folio, area: requisicion.area },
    orden: { estado: orden.estado, folio: orden.folio },
    cotizacionesVigentes: cotizaciones.filter((x) => !x.descartada && !x.vencida).length,
    comparacion: await get(
      `/com/cotizaciones-proveedor/comparacion?requisicionId=${ids.requisicion}`,
    ),
    compraParcial: {
      estado: compraParcial.estado,
      folio: compraParcial.folio,
      lineas: (compraParcial.lineas ?? []).map((x) => ({
        recibida: x.recibida,
        pendiente: x.pendiente,
      })),
    },
    compraCompleta: { estado: compraCompleta.estado, folio: compraCompleta.folio },
    documento: { estado: documento.estado, folio: documento.folioProveedor },
    productosProveedor: datos(
      await get(`/com/productos-proveedor?proveedorId=${ids.proveedor}&pagina=1&tamano=50`),
    ).length,
    costos: datos(
      await get(`/com/costos-historial?conceptoId=${ids.productoA}&pagina=1&tamano=50`),
    ).map((x) => ({ costoUnitario: x.costoUnitario })),
  };
}

// ——— Siembra del capítulo ———

const FECHA = /^\d{4}-\d{2}-\d{2}$/;

/** Una escritura que puede pedir autorización (428, una o dos veces): la aprueba el administrador y se repite. */
async function conAutorizaciones(c, admin, ruta, token, cuerpo, esperados) {
  const clave = randomUUID();
  let actual = cuerpo;
  for (let i = 0; i < 3; i++) {
    const r = await c.llamar('POST', ruta, { token, cuerpo: actual, clave });
    if (r.estado !== 428) {
      if (!esperados.includes(r.estado))
        throw new Error(`POST ${ruta} -> ${r.estado}: ${String(r.texto ?? '').slice(0, 400)}`);
      return r.cuerpo;
    }
    const solicitud = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud}/aprobar`, {
      token: admin,
      cuerpo: { motivo: TEXTOS.autorizacion },
    });
    actual = { ...cuerpo, autorizacionId: solicitud };
  }
  throw new Error(`POST ${ruta}: siguió pidiendo autorización`);
}

export async function preparar(c, s, { estado, plan = planDeSiembra() } = {}) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const T = TEXTOS;
  const supervisor = s.usuarios?.supervisor1;
  if (!supervisor) throw new Error('Falta supervisor1 de la siembra común');
  const comun = s.proveedores?.[PROVEEDOR_COMUN];
  if (!comun?.id) throw new Error('Falta el proveedor de la siembra común');
  const umbral = plan.umbrales[UMBRAL_DE_LA_SUGERENCIA];
  const conUmbral = s.productos?.[umbral.codigo];
  if (!conUmbral?.id) throw new Error(`Falta el producto ${umbral.codigo} de la siembra común`);
  const ts = (await c.iniciarSesion(supervisor.acceso, supervisor.contrasena)).token;
  const hoy = (await c.exigir([200], 'GET', '/rep', { token: t }))?.hoy;
  if (!FECHA.test(String(hoy))) throw new Error(`GET /rep no dio la fecha de hoy: ${hoy}`);

  // 1. El proveedor nuevo y los dos productos, con el código con que él los vende.
  const proveedor = await c.exigir([201], 'POST', '/ter/terceros', {
    token: t,
    cuerpo: {
      tipoPersona: 'moral',
      nombre: T.proveedor.nombre,
      identificadorFiscal: rfcConDigitoIncorrecto(T.proveedor.rfcSinDigito),
      telefono: telefonoInventado(T.proveedor.telefono),
      roles: ['proveedor'],
      confirmaDistinto: true,
    },
  });
  const productos = {};
  for (const [k, p] of Object.entries(T.productos)) {
    const unidad = s.unidades?.[p.unidad];
    if (!unidad || !s.ivaId) throw new Error('Faltan la unidad o el impuesto de la siembra común');
    const alta = await c.exigir([201], 'POST', '/cat/conceptos', {
      token: t,
      cuerpo: {
        tipo: 'producto',
        codigo: p.codigo,
        nombre: p.nombre,
        unidadMedidaId: unidad,
        impuestoIds: [s.ivaId],
      },
    });
    productos[k] = { id: alta.id, codigo: p.codigo, nombre: p.nombre };
    await c.exigir([201], 'POST', '/com/productos-proveedor', {
      token: t,
      cuerpo: {
        proveedorId: proveedor.id,
        conceptoId: alta.id,
        codigoProveedor: p.codigoProveedor,
        esPrincipal: true,
      },
    });
  }

  // 2. La requisición (los dos productos) y sus dos cotizaciones, cada una con las líneas de la requisición.
  const lineasDeRequisicion = Object.fromEntries(
    Object.keys(T.requisicion.lineas).map((k) => [k, randomUUID()]),
  );
  const requisicionId = randomUUID();
  await c.exigir([200, 201], 'POST', '/com/requisiciones', {
    token: t,
    cuerpo: {
      requisicionId,
      area: T.requisicion.area,
      observaciones: T.requisicion.observaciones,
      lineas: Object.entries(T.requisicion.lineas).map(([k, cantidad]) => ({
        lineaId: lineasDeRequisicion[k],
        conceptoId: productos[k].id,
        cantidad,
      })),
    },
  });
  const cotizar = (proveedorId, x) =>
    c.exigir([200, 201], 'POST', '/com/cotizaciones-proveedor', {
      token: t,
      cuerpo: {
        cotizacionId: randomUUID(),
        proveedorId,
        requisicionId,
        referenciaProveedor: x.referencia,
        fecha: hoy,
        vigenteHasta: masDias(hoy, T.cotizaciones.vigenciaDias),
        plazoEntregaDias: x.plazo,
        lineas: Object.entries(T.requisicion.lineas).map(([k, cantidad]) => ({
          lineaId: randomUUID(),
          conceptoId: productos[k].id,
          cantidad,
          costoUnitario: x.costos[k],
          requisicionLineaId: lineasDeRequisicion[k],
        })),
      },
    });
  await cotizar(proveedor.id, T.cotizaciones.nuevo);
  await cotizar(comun.id, T.cotizaciones.comun);

  // 3. La orden en blanco: la crea el administrador, la confirma el supervisor (si pasa de su límite, autoriza el
  // administrador) y se envía; al enviarse nace su compra registrada, sin mover inventario.
  const ordenId = randomUUID();
  const lo = T.orden.linea;
  const creada = await c.exigir([200, 201], 'POST', '/com/ordenes', {
    token: t,
    cuerpo: {
      ordenId,
      proveedorId: proveedor.id,
      almacenId: s.almacenId,
      fechaEntregaEsperada: masDias(hoy, T.orden.entregaDias),
      observaciones: T.orden.observaciones,
      lineas: [
        {
          lineaId: randomUUID(),
          conceptoId: productos[lo.producto].id,
          cantidad: lo.cantidad,
          costoUnitario: lo.costo,
        },
      ],
    },
  });
  const confirmada = await conAutorizaciones(
    c,
    t,
    `/com/ordenes/${ordenId}/confirmar`,
    ts,
    { version: creada.version },
    [200, 201],
  );
  await c.exigir([200, 201], 'POST', `/com/ordenes/${ordenId}/enviar`, {
    token: t,
    cuerpo: { version: confirmada.version },
  });

  // 4. Las dos compras directas y sus recepciones: la parcial deja pendiente; la completa da el segundo costo.
  const comprar = async (x) => {
    const compraId = randomUUID();
    const lineas = x.lineas.map((l) => ({ ...l, lineaId: randomUUID() }));
    await c.exigir([201], 'POST', '/com/compras', {
      token: t,
      cuerpo: {
        compraId,
        proveedorId: proveedor.id,
        documentoProveedor: x.documento,
        almacenId: s.almacenId,
        lineas: lineas.map((l) => ({
          lineaId: l.lineaId,
          conceptoId: productos[l.producto].id,
          cantidad: l.cantidad,
          costoUnitario: l.costo,
        })),
      },
    });
    const recepcionId = randomUUID();
    await c.exigir([201], 'POST', `/com/compras/${compraId}/recepciones`, {
      token: t,
      cuerpo: {
        recepcionId,
        almacenId: s.almacenId,
        lineas: lineas
          .filter((l) => l.recibida > 0)
          .map((l) => ({
            recepcionLineaId: randomUUID(),
            compraLineaId: l.lineaId,
            cantidadRecibida: l.recibida,
            cantidadDanada: 0,
          })),
      },
    });
    return { compraId, recepcionId };
  };
  const parcial = await comprar(T.compraParcial);
  const completa = await comprar(T.compraCompleta);

  // 5. La factura del proveedor que cubre la recepción de la compra completa (sin diferencia contra lo recibido).
  const subtotal = subtotalRecibido(T.compraCompleta);
  const documentoId = randomUUID();
  await c.exigir([201], 'POST', '/com/documentos-proveedor', {
    token: t,
    cuerpo: {
      documentoId,
      tipo: 'factura',
      proveedorId: proveedor.id,
      folioProveedor: T.factura.folio,
      fechaDocumento: masDias(hoy, -T.factura.diasAtras),
      vence: masDias(hoy, T.factura.venceEn),
      subtotal,
      impuestos: impuestoDe(subtotal),
      origenes: [{ tipo: 'com.recepcion', id: completa.recepcionId }],
    },
  });

  // 6. AC-1405-3: cada estado, por la API, antes de fotografiar.
  const estados = await leerEstados(
    c,
    { t, ts },
    {
      almacen: s.almacenId,
      proveedor: proveedor.id,
      productoA: productos.a.id,
      productoDeLaSugerencia: conUmbral.id,
      requisicion: requisicionId,
      orden: ordenId,
      compraParcial: parcial.compraId,
      compraCompleta: completa.compraId,
      documento: documentoId,
    },
  );
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual compras: estados no alcanzados: ' + problemas.join(' | '));

  const datosDe = (p) => ({ codigo: p.codigo, nombre: p.nombre });
  return {
    supervisor: {
      acceso: supervisor.acceso,
      contrasena: supervisor.contrasena,
      nombre: supervisor.nombre,
    },
    hoy,
    proveedor: { nombre: T.proveedor.nombre, busqueda: T.proveedor.busqueda },
    proveedorComun: { nombre: comun.nombre },
    productos: { a: datosDe(productos.a), b: datosDe(productos.b) },
    sugerencia: { producto: conUmbral.nombre ?? umbral.codigo },
    requisicion: {
      folio: estados.requisicion.folio,
      etiqueta: etiquetaDeRequisicion(estados.requisicion.folio, estados.requisicion.area),
    },
    folios: {
      orden: estados.orden.folio,
      compraParcial: estados.compraParcial.folio,
      compraCompleta: estados.compraCompleta.folio,
      factura: T.factura.folio,
    },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const f = extra.folios ?? {};
  const pv = extra.proveedor ?? {};
  const pc = extra.proveedorComun ?? {};
  const a = extra.productos?.a ?? {};
  const b = extra.productos?.b ?? {};
  return {
    'compras/01-compras-directas': ['Compras', f.compraParcial, 'Recibida en parte'],
    'compras/02-sugerencia': ['Sugerencia de compra', 'A comprar', extra.sugerencia?.producto],
    'compras/03-requisiciones': ['Requisiciones', extra.requisicion?.folio, 'Registrada'],
    'compras/04-ordenes': ['Órdenes de compra', f.orden, 'Enviada'],
    'compras/05-cotizaciones': ['Cotizaciones de proveedor', pv.nombre, pc.nombre, 'Vigente'],
    'compras/06-comparacion': [
      'Comparar cotizaciones',
      'Menor costo',
      'Menor plazo',
      pv.nombre,
      pc.nombre,
    ],
    'compras/07-recepcion-parcial': [f.compraParcial, a.nombre, 'Pendiente', 'Recepciones'],
    'compras/08-documentos-proveedor': ['Documentos del proveedor', f.factura, pv.nombre],
    'compras/09-productos-proveedor': ['Productos por proveedor', pv.nombre, a.nombre, b.nombre],
    'compras/10-historial-costos': ['Historial de costos', a.codigo, pv.nombre],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1405-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual compras: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[`${x.carpeta}/${x.nombre}`] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual compras · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1405-3: lo comprobado antes de fotografiar, en `preparar` (API).
  igual(
    'Manual compras: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
}

/** Para las pruebas: la lista de capturas del guion. */
export { CAPTURAS };
