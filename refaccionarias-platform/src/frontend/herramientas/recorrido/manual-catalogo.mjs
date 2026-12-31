// Capítulo de CATÁLOGO del recorrido «manual» (IT-1310; DEC-345): capturas de `docs/manual-usuario/catalogo/` y
// `docs/manual-usuario/busqueda-por-vehiculo/`. Se pide con `recorrido.mjs manual --capitulo catalogo`. El guion está en
// `navegador/manual-catalogo.mjs` (y ahí, la lista de capturas: `CAPTURAS`).
//
// `preparar` parte de la siembra común (`sembrar-manual.mjs`: 24 productos de marca inventada con precio en «Precio de
// mostrador» y en la lista de mayoreo, la unidad, el IVA, `supervisor1` con el rol de Administrador de empresa) y agrega por la
// API, con datos inventados, solo lo que piden los estados de los dos capítulos:
//   - catálogo: las categorías (una por familia de la siembra, más dos hijas de «Frenos») y las marcas, puestas en los
//     productos; un margen mínimo de una categoría y otro de un producto; la política de precio de sucursal de las dos listas
//     y un precio de sucursal en la lista de mayoreo;
//   - búsqueda por vehículo: un producto más (otra balata, con precio y existencia), y la versión 1 del catálogo de
//     compatibilidad (vehículos, tipos de parte, partes, aplicaciones, referencias cruzadas, vínculos y números alternos),
//     cargada y activada, con una aplicación revisada; además arma el paquete de la versión 2, que el guion carga en
//     pantalla y deja sin activar.
// Ningún valor sembrado cambia lo que ven los demás capítulos al vender: los márgenes quedan por debajo del margen real de los
// productos (20 %), el precio de sucursal es de la lista de mayoreo (la venta usa la de mostrador) y la versión 2 no se activa.
// Antes de entregar al guion comprueba cada estado por la API (AC-1310-3): si alguno no se alcanzó, falla.
//
// Guarda: `manual.mjs` exige el entorno desechable que levanta `recorrido.mjs` antes de `sembrarManual` (`entornoDesechable`);
// este capítulo la repite antes de tocar la API, por si se llama solo.
import { randomUUID } from 'node:crypto';
import { zip } from './datos-aut.mjs';
import { comprueba, igual, todo } from './comun.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  entornoDesechable,
  exigirEntornoDesechable as exigirEnManual,
} from './manual.mjs';
import { leerDatosDelGenerador, planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  capturasHabilitadas,
} from './navegador/manual-catalogo.mjs';

/** Qué producto del plan (`planDeSiembra().productos`, por índice) sirve a cada estado. */
export const USO = Object.freeze({
  balata: 0, // la que se ve en listas, búsqueda, resultados, ficha, vínculos y precio de sucursal
  tambor: 1,
  filtroAceite: 8,
  filtroCombustible: 9,
  terminal: 16,
  margen: 12, // el producto con margen mínimo propio
});

/** Textos del catálogo que siembra o escribe este capítulo (todos inventados; la prueba los revisa con la regla 1). */
export const TEXTOS = Object.freeze({
  subcategorias: Object.freeze([
    { clave: 'FRE-BAL', nombre: 'Balatas', padre: 'Frenos' },
    { clave: 'FRE-TAM', nombre: 'Tambores', padre: 'Frenos' },
  ]),
  // Qué subcategoría lleva cada producto (por índice del plan); los demás, la categoría de su familia.
  enSubcategoria: Object.freeze({ 0: 'Balatas', 1: 'Tambores' }),
  // El producto que se agrega: otra balata, de otra marca, para las alternativas de la ficha.
  productoNuevo: Object.freeze({
    codigo: 'TVN-1171',
    nombre: 'Balata para freno de tambor 16.5 x 7 in eje delantero Torvanta',
    marca: 'TVN',
    categoria: 'Balatas',
    precio: 1240,
    costo: 855,
    existencia: 4,
  }),
  // Lo que el guion escribe en «Nuevo concepto» (no se guarda).
  conceptoNuevo: Object.freeze({
    codigo: 'RDX-1178',
    nombre: 'Balata para freno de tambor 16.5 x 7 in eje trasero Ruedax',
    categoria: 'Balatas',
    marca: 'Ruedax',
  }),
  margenes: Object.freeze({ categoria: 'Frenos', porcentajeCategoria: 15, porcentajeProducto: 12 }),
  politicas: Object.freeze([
    { lista: 'MOSTRADOR', categoria: 'Frenos', minimo: -5, maximo: 5 },
    { lista: 'MAYOREO', categoria: null, minimo: -10, maximo: 8 },
  ]),
  precioDeSucursal: Object.freeze({
    lista: 'MAYOREO',
    factor: 0.97,
    motivo: 'Precio para flotillas de la zona',
  }),
  autorizacion: 'Revisado por la gerencia',
  revision: 'Revisada contra el catálogo del proveedor',
  busqueda: 'Balata',
});

/** El vehículo y el catálogo de compatibilidad (versión 1), todo inventado. La primera configuración es la que se elige. */
export const VEHICULOS = Object.freeze({
  marcas: Object.freeze([
    { clave: 'TRV', nombre: 'Travesa' },
    { clave: 'HLC', nombre: 'Halcora' },
  ]),
  modelos: Object.freeze([
    { marca: 'TRV', clave: 'COR5', nombre: 'Cordillera 5' },
    { marca: 'TRV', clave: 'LLA3', nombre: 'Llanura 3' },
    { marca: 'HLC', clave: 'ALT12', nombre: 'Altamar 12' },
  ]),
  configuraciones: Object.freeze([
    { marca: 'TRV', modelo: 'COR5', anio: 2021, motor: 'Diésel 13 L 450 hp' },
    { marca: 'TRV', modelo: 'COR5', anio: 2021, motor: 'Diésel 15 L 500 hp' },
    { marca: 'TRV', modelo: 'COR5', anio: 2019, motor: 'Diésel 13 L 410 hp' },
    { marca: 'TRV', modelo: 'LLA3', anio: 2022, motor: 'Diésel 9 L 330 hp' },
    { marca: 'HLC', modelo: 'ALT12', anio: 2020, motor: 'Diésel 11 L 380 hp' },
  ]),
  tipos: Object.freeze([
    { clave: 'FRENOS', nombre: 'Frenos', nivel: 'categoria', padre: '', motor: false },
    { clave: 'BALATA', nombre: 'Balatas', nivel: 'tipo', padre: 'FRENOS', motor: false },
    { clave: 'TAMBOR', nombre: 'Tambores', nivel: 'tipo', padre: 'FRENOS', motor: false },
    { clave: 'FILTROS', nombre: 'Filtros', nivel: 'categoria', padre: '', motor: false },
    {
      clave: 'FILTROACEITE',
      nombre: 'Filtros de aceite',
      nivel: 'tipo',
      padre: 'FILTROS',
      motor: true,
    },
    {
      clave: 'FILTROCOMB',
      nombre: 'Filtros de combustible',
      nivel: 'tipo',
      padre: 'FILTROS',
      motor: true,
    },
    { clave: 'DIRECCION', nombre: 'Dirección', nivel: 'categoria', padre: '', motor: false },
    {
      clave: 'TERMINAL',
      nombre: 'Terminales de dirección',
      nivel: 'tipo',
      padre: 'DIRECCION',
      motor: false,
    },
  ]),
  partes: Object.freeze([
    {
      numero: 'RX-4707-D',
      tipo: 'BALATA',
      marca: 'Ruedax',
      desc: 'Balata de tambor 16.5 x 7 eje delantero',
    },
    {
      numero: 'TB-2210',
      tipo: 'BALATA',
      marca: 'Torvanta',
      desc: 'Balata de tambor 16.5 x 7 eje delantero',
    },
    {
      numero: 'RX-4700',
      tipo: 'BALATA',
      marca: 'Ruedax',
      desc: 'Balata de tambor 16.5 x 7 sin remache',
    },
    {
      numero: 'TB-1008',
      tipo: 'TAMBOR',
      marca: 'Torvanta',
      desc: 'Tambor de freno 16.5 x 8 5/8 de 10 birlos',
    },
    {
      numero: 'FA-1157-P',
      tipo: 'FILTROACEITE',
      marca: 'Pesacor',
      desc: 'Filtro de aceite roscable 1 1/8-16',
    },
    {
      numero: 'FC-1364-I',
      tipo: 'FILTROCOMB',
      marca: 'Ilvanto',
      desc: 'Filtro de combustible de cartucho',
    },
    {
      numero: 'TD-1113-R',
      tipo: 'TERMINAL',
      marca: 'Torvanta',
      desc: 'Terminal de dirección rosca derecha 1 1/4',
    },
  ]),
  fuente: 'Catálogo de aplicaciones del proveedor',
  // [número de parte, índice de la configuración, posición, lado, nota]
  aplicaciones: Object.freeze([
    ['RX-4707-D', 0, 'delantera', 'ambos', ''],
    ['TB-2210', 0, 'delantera', 'ambos', ''],
    ['TB-1008', 0, 'delantera', 'ambos', ''],
    ['FA-1157-P', 0, 'noAplica', 'noAplica', ''],
    ['FC-1364-I', 0, 'noAplica', 'noAplica', ''],
    ['TD-1113-R', 0, 'delantera', 'derecho', ''],
    ['RX-4707-D', 2, 'delantera', 'ambos', ''],
    ['RX-4707-D', 4, 'delantera', 'ambos', 'Con eje delantero de 12 000 lb'],
  ]),
  // La que el guion carga como versión 2 trae, además, esta aplicación.
  aplicacionDeLaVersion2: Object.freeze(['TD-1113-R', 4, 'delantera', 'derecho', '']),
  // [origen, destino, tipo, fuente, nota]
  referencias: Object.freeze([
    ['RX-4707-D', 'TB-2210', 'equivalente', 'Tabla de equivalencias del proveedor', ''],
    [
      'RX-4700',
      'RX-4707-D',
      'sustitucion',
      'Boletín del fabricante de la balata',
      'Se reemplazó por la versión con remache',
    ],
  ]),
  // [producto (índice del plan, o «nuevo»), número de parte, opción]
  vinculos: Object.freeze([
    [USO.balata, 'RX-4707-D', 'original'],
    [USO.balata, 'TB-2210', 'equivalente'],
    ['nuevo', 'TB-2210', 'original'],
    [USO.tambor, 'TB-1008', 'original'],
    [USO.filtroAceite, 'FA-1157-P', 'original'],
    [USO.filtroCombustible, 'FC-1364-I', 'original'],
    [USO.terminal, 'TD-1113-R', 'original'],
  ]),
  alternos: Object.freeze(['RX4707D-HD', 'BT-16570-D']),
  revisada: Object.freeze(['RX-4707-D', 0]),
  archivos: Object.freeze({
    version1: 'catalogo-camiones-version-1.zip',
    version2: 'catalogo-camiones-version-2.zip',
  }),
});

// ——— Guarda del entorno desechable (vive en `manual.mjs`; aquí se repite con el nombre del capítulo) ———

export { PREFIJO_TERMINAL_DEL_RECORRIDO, entornoDesechable };

/** Lanza si `estado` no es el entorno desechable (antes de cualquier llamada a la API). */
export const exigirEntornoDesechable = (estado) => exigirEnManual(estado, 'Manual catálogo');

// ——— Lo que se siembra, sin llamar a la API (puro: lo prueba `manual-catalogo.prueba.mjs`) ———

/** Clave de la categoría de una familia: sus tres primeras letras, sin acentos y en mayúsculas («Suspensión» → «SUS»). */
export const claveDeFamilia = (familia) =>
  familia
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toUpperCase()
    .replace(/[^A-Z]/g, '')
    .slice(0, 3);

/**
 * Las categorías (una por familia de la siembra, en su orden, más las hijas de «Frenos»), las marcas (las del generador, por
 * su prefijo) y qué categoría y marca lleva cada producto. Determinista (AC-1310-4).
 */
export function clasificacionesDelPlan(plan = planDeSiembra(), datos = leerDatosDelGenerador()) {
  const familias = [...new Set(plan.productos.map((p) => p.familia))];
  const categorias = [
    ...familias.map((nombre) => ({ clave: claveDeFamilia(nombre), nombre, padre: null })),
    ...TEXTOS.subcategorias.map((x) => ({ ...x })),
  ];
  const marcas = datos.catalogo.marcas.map((m) => ({ clave: m.prefijo, nombre: m.nombre }));
  const productos = plan.productos.map((p, i) => ({
    codigo: p.codigo,
    categoria: TEXTOS.enSubcategoria[i] ?? p.familia,
    marca: p.codigo.split('-')[0],
  }));
  return { categorias, marcas, productos };
}

const CSV = (filas) => filas.map((f) => f.join(',')).join('\n') + '\n';

/** El código del producto de cada vínculo (`nuevo` es el que agrega el capítulo). */
const codigoDe = (plan, i) =>
  i === 'nuevo' ? TEXTOS.productoNuevo.codigo : plan.productos[i].codigo;

/** Las secciones del paquete del catálogo de compatibilidad (versión 1, o la 2 con una aplicación más). */
export function seccionesDelCatalogo(plan = planDeSiembra(), { version = 1 } = {}) {
  const V = VEHICULOS;
  const marcaDeParte = new Map(V.partes.map((p) => [p.numero, p.marca]));
  const cfg = (i) => V.configuraciones[i];
  const aplicaciones =
    version === 2 ? [...V.aplicaciones, V.aplicacionDeLaVersion2] : V.aplicaciones;
  return {
    marcas: CSV([['clave', 'nombre'], ...V.marcas.map((m) => [m.clave, m.nombre])]),
    modelos: CSV([
      ['marca', 'clave', 'nombre'],
      ...V.modelos.map((m) => [m.marca, m.clave, m.nombre]),
    ]),
    configuraciones: CSV([
      ['marca', 'modelo', 'anio', 'motor', 'region'],
      ...V.configuraciones.map((c) => [c.marca, c.modelo, String(c.anio), c.motor, 'MX']),
    ]),
    tiposParte: CSV([
      ['clave', 'nombre', 'nivel', 'padre', 'dependeDeMotor'],
      ...V.tipos.map((t) => [t.clave, t.nombre, t.nivel, t.padre, String(t.motor)]),
    ]),
    partes: CSV([
      ['numero', 'tipoParte', 'marcaParte', 'descripcion'],
      ...V.partes.map((p) => [p.numero, p.tipo, p.marca, p.desc]),
    ]),
    aplicaciones: CSV([
      [
        'numeroParte',
        'marcaParte',
        'marca',
        'modelo',
        'anio',
        'motor',
        'region',
        'posicion',
        'lado',
        'fuente',
        'nota',
      ],
      ...aplicaciones.map(([numero, i, posicion, lado, nota]) => [
        numero,
        marcaDeParte.get(numero),
        cfg(i).marca,
        cfg(i).modelo,
        String(cfg(i).anio),
        cfg(i).motor,
        'MX',
        posicion,
        lado,
        V.fuente,
        nota,
      ]),
    ]),
    referenciasCruzadas: CSV([
      ['numeroOrigen', 'numeroDestino', 'tipo', 'fuente', 'nota'],
      ...V.referencias.map((r) => [...r]),
    ]),
    vinculos: CSV([
      ['codigoConcepto', 'numeroParte', 'tipoOpcion', 'marcaParte'],
      ...V.vinculos.map(([i, numero, opcion]) => [
        codigoDe(plan, i),
        numero,
        opcion,
        marcaDeParte.get(numero),
      ]),
    ]),
    numerosAlternos: CSV([
      ['codigoConcepto', 'numero'],
      ...V.alternos.map((n) => [plan.productos[USO.balata].codigo, n]),
    ]),
  };
}

/** Todo texto que este capítulo siembra o escribe en pantalla (con sus claves), para la regla 1 (AC-1310-1). */
export function textosDelCapitulo(plan = planDeSiembra(), datos = leerDatosDelGenerador()) {
  return textosDelPlan({
    TEXTOS,
    VEHICULOS,
    clasificaciones: clasificacionesDelPlan(plan, datos),
    version1: seccionesDelCatalogo(plan),
    version2: seccionesDelCatalogo(plan, { version: 2 }),
  });
}

// ——— Comprobación de estados por la API (AC-1310-3) ———

/**
 * Lo que debe estar antes de fotografiar. `l` es lo leído por la API (ver `leerEstados`); devuelve la lista de problemas
 * (vacía: todo alcanzado).
 */
export function verificarEstados(l) {
  const p = [];
  const al = (que, n, minimo) => {
    if (!(Number(n) >= minimo)) p.push(`${que}: ${n ?? 'sin leer'} (se esperaban ${minimo} o más)`);
  };
  al('categorías', l.categorias, clasificacionesDelPlan().categorias.length);
  al('categorías con padre', l.categoriasConPadre, TEXTOS.subcategorias.length);
  al('marcas', l.marcas, 1);
  if (!l.balata?.categoriaId || !l.balata?.marcaId)
    p.push(`la balata no tiene categoría o marca: ${todo(l.balata)}`);
  al('márgenes mínimos', l.margenes, 2);
  al('políticas de precio de sucursal', l.politicas, TEXTOS.politicas.length);
  al('precios de sucursal sin cancelar en la lista de mayoreo', l.preciosDeSucursal, 1);
  al('existencia del producto nuevo', l.existenciaNueva, 1);
  if (l.version1 !== 'activa')
    p.push(`versión 1 del catálogo: ${l.version1 ?? 'sin leer'} (se esperaba activa)`);
  if (l.pendientes !== 0)
    p.push(`versiones pendientes: ${l.pendientes ?? 'sin leer'} (la carga del guion pide ninguna)`);
  if (!l.compatibilidad?.includes('aplica'))
    p.push(`balatas del vehículo: ninguna «aplica» (${todo(l.compatibilidad)})`);
  if (!l.compatibilidad?.includes('verificar'))
    p.push(`balatas del vehículo: ninguna «verificar» (${todo(l.compatibilidad)})`);
  al('aplicaciones sin revisar del vehículo', l.sinRevisar, 1);
  al('referencias cruzadas vigentes', l.referencias, VEHICULOS.referencias.length);
  al('vínculos de la balata', l.vinculos, 2);
  al('números alternos de la balata', l.alternos, VEHICULOS.alternos.length);
  if (l.ficha?.compatibilidad !== 'aplica')
    p.push(`ficha: compatibilidad ${l.ficha?.compatibilidad ?? 'sin leer'}`);
  al('ficha: alternativas', l.ficha?.alternativas, 1);
  al('ficha: aplicaciones', l.ficha?.aplicaciones, 1);
  al('ficha: partes de referencia', l.ficha?.partes, 2);
  return p;
}

const datosDe = (r) => r?.datos ?? [];

/** Lee por la API (con el administrador) lo que `verificarEstados` revisa. */
export async function leerEstados(c, t, ids) {
  const get = (ruta) => c.exigir([200], 'GET', ruta, { token: t });
  const pag = 'pagina=1&tamano=100';
  const categorias = datosDe(await get(`/cat/categorias?${pag}`));
  const balata = await get(`/cat/conceptos/${ids.balata}`);
  const versiones = datosDe(await get('/aut/versiones?pagina=1&tamano=20'));
  const tipos = datosDe(await get(`/aut/tipos-parte?configuracionId=${ids.configuracion}&${pag}`));
  const tipoBalata = tipos.find((x) => x.clave === 'BALATA');
  const partes = tipoBalata
    ? datosDe(
        await get(
          `/aut/configuraciones/${ids.configuracion}/partes?tipoParteId=${tipoBalata.id}&pagina=1&tamano=50`,
        ),
      )
    : [];
  const aplicaciones = datosDe(
    await get(`/aut/aplicaciones?configuracionId=${ids.configuracion}&${pag}`),
  );
  const ficha = await get(`/aut/partes/${ids.balata}/ficha?configuracionId=${ids.configuracion}`);
  const saldos = datosDe(await get(`/inv/saldos?almacenId=${ids.almacen}&${pag}`));
  return {
    categorias: categorias.length,
    categoriasConPadre: categorias.filter((x) => x.padreId).length,
    marcas: datosDe(await get(`/cat/marcas?${pag}`)).length,
    balata: { categoriaId: balata.categoriaId ?? null, marcaId: balata.marcaId ?? null },
    margenes: datosDe(await get(`/cat/margenes-minimos?${pag}`)).length,
    politicas: datosDe(await get(`/cat/politicas-precio-sucursal?${pag}`)).length,
    preciosDeSucursal: datosDe(
      await get(`/cat/precios-sucursal?listaPrecioId=${ids.mayoreo}&${pag}`),
    ).filter((x) => x.estado !== 'cancelado' && !x.cancelado).length,
    existenciaNueva: Number(saldos.find((x) => x.conceptoId === ids.nuevo)?.existencia ?? 0),
    version1: versiones.find((x) => x.numero === 1)?.estado ?? null,
    pendientes: versiones.filter((x) => ['cargando', 'incompleta', 'validada'].includes(x.estado))
      .length,
    compatibilidad: partes.map((x) => x.compatibilidad),
    sinRevisar: aplicaciones.filter(
      (x) => x.estado === 'vigente' && !x.revisada && x.origen !== 'plataforma',
    ).length,
    referencias: datosDe(await get(`/aut/referencias-cruzadas?estado=vigente&${pag}`)).length,
    vinculos: datosDe(await get(`/aut/vinculos?conceptoId=${ids.balata}&${pag}`)).filter(
      (x) => x.activo,
    ).length,
    alternos: datosDe(await get(`/aut/numeros-alternos?conceptoId=${ids.balata}&${pag}`)).length,
    ficha: {
      compatibilidad: ficha?.compatibilidad?.estado ?? null,
      alternativas: (ficha?.alternativas ?? []).length,
      aplicaciones: ficha?.aplicaciones?.total ?? 0,
      partes: (ficha?.partes ?? []).length,
    },
  };
}

// ——— Siembra del capítulo ———

/** Una escritura que puede pedir autorización (428, una o dos veces): la aprueba el administrador y se repite. */
async function conAutorizaciones(c, admin, metodo, ruta, token, cuerpo, esperados) {
  const clave = randomUUID();
  let actual = cuerpo;
  for (let i = 0; i < 3; i++) {
    const r = await c.llamar(metodo, ruta, { token, cuerpo: actual, clave });
    if (r.estado !== 428) {
      if (!esperados.includes(r.estado))
        throw new Error(`${metodo} ${ruta} -> ${r.estado}: ${String(r.texto ?? '').slice(0, 400)}`);
      return r.cuerpo;
    }
    const solicitud = r.cuerpo?.solicitudId;
    await c.exigir([200, 201, 204], 'POST', `/core/autorizaciones/${solicitud}/aprobar`, {
      token: admin,
      cuerpo: { motivo: TEXTOS.autorizacion },
    });
    actual = { ...cuerpo, autorizacionId: solicitud };
  }
  throw new Error(`${metodo} ${ruta}: siguió pidiendo autorización`);
}

/** Busca por nombre en una lista de la API; falla si no está. */
async function porNombre(c, t, ruta, nombre, campo = 'nombre') {
  const x = datosDe(await c.exigir([200], 'GET', ruta, { token: t })).find(
    (y) => y[campo] === nombre,
  );
  if (!x) throw new Error(`GET ${ruta}: no está «${nombre}»`);
  return x;
}

export async function preparar(
  c,
  s,
  { estado, plan = planDeSiembra(), datos = leerDatosDelGenerador() } = {},
) {
  exigirEntornoDesechable(estado);
  const t = s.admin;
  const producto = (i) => {
    const p = s.productos[plan.productos[i].codigo];
    if (!p) throw new Error(`Falta el producto ${plan.productos[i].codigo} de la siembra común`);
    return p;
  };
  const lista = (clave) => {
    const id = s.listas?.[clave];
    const l = plan.listas.find((x) => x.clave === clave);
    if (!id || !l) throw new Error(`Falta la lista ${clave} de la siembra común`);
    return { id, nombre: l.nombre, factor: l.factor };
  };
  const mostrador = lista('MOSTRADOR');
  const mayoreo = lista('MAYOREO');
  const supervisor = s.usuarios.supervisor1;
  const clasif = clasificacionesDelPlan(plan, datos);

  // 1. Categorías (padres primero) y marcas.
  const categorias = {};
  for (const x of clasif.categorias)
    categorias[x.nombre] = (
      await c.exigir([201], 'POST', '/cat/categorias', {
        token: t,
        cuerpo: {
          clave: x.clave,
          nombre: x.nombre,
          ...(x.padre ? { padreId: categorias[x.padre] } : {}),
        },
      })
    ).id;
  const marcas = {};
  for (const x of clasif.marcas)
    marcas[x.clave] = (
      await c.exigir([201], 'POST', '/cat/marcas', {
        token: t,
        cuerpo: { clave: x.clave, nombre: x.nombre },
      })
    ).id;

  // 2. Cada producto con su categoría y su marca (un campo que no viaja no cambia).
  for (const x of clasif.productos) {
    const id = s.productos[x.codigo].id;
    const actual = await c.exigir([200], 'GET', `/cat/conceptos/${id}`, { token: t });
    await c.exigir([200], 'PUT', `/cat/conceptos/${id}`, {
      token: t,
      cuerpo: {
        categoriaId: categorias[x.categoria],
        marcaId: marcas[x.marca],
        version: actual.version,
      },
    });
  }

  // 3. El producto nuevo: otra balata, con precio en las dos listas y existencia en el almacén principal.
  const N = TEXTOS.productoNuevo;
  const base = plan.productos[USO.balata];
  const nuevo = await c.exigir([201], 'POST', '/cat/conceptos', {
    token: t,
    cuerpo: {
      tipo: 'producto',
      codigo: N.codigo,
      nombre: N.nombre,
      unidadMedidaId: s.unidades[base.unidad],
      impuestoIds: [s.ivaId],
      categoriaId: categorias[N.categoria],
      marcaId: marcas[N.marca],
    },
  });
  for (const l of [mostrador, mayoreo])
    await c.exigir([201], 'POST', '/cat/precios', {
      token: t,
      cuerpo: {
        conceptoId: nuevo.id,
        listaPrecioId: l.id,
        importe: Math.round(N.precio * l.factor),
      },
    });
  await c.exigir([201], 'POST', '/inv/movimientos', {
    token: t,
    cuerpo: {
      tipo: 'entrada_ajuste',
      conceptoId: nuevo.id,
      almacenId: s.almacenes.PRINCIPAL,
      cantidad: N.existencia,
      costoUnitario: N.costo,
      motivoId: s.motivos.ENT,
      observaciones: plan.observaciones.existencia,
    },
  });

  // 4. Márgenes mínimos (por debajo del margen real de los productos: no piden autorización al vender).
  const M = TEXTOS.margenes;
  await c.exigir([200, 201], 'PUT', '/cat/margenes-minimos', {
    token: t,
    cuerpo: { categoriaId: categorias[M.categoria], porcentaje: M.porcentajeCategoria },
  });
  await c.exigir([200, 201], 'PUT', '/cat/margenes-minimos', {
    token: t,
    cuerpo: { conceptoId: producto(USO.margen).id, porcentaje: M.porcentajeProducto },
  });

  // 5. La política de precio de sucursal de cada lista y un precio de sucursal en la de mayoreo (la venta usa la de mostrador).
  for (const x of TEXTOS.politicas)
    await c.exigir([200, 201], 'PUT', '/cat/politicas-precio-sucursal', {
      token: t,
      cuerpo: {
        listaPrecioId: lista(x.lista).id,
        ...(x.categoria ? { categoriaId: categorias[x.categoria] } : {}),
        variacionMinPct: x.minimo,
        variacionMaxPct: x.maximo,
        activa: true,
      },
    });
  const PS = TEXTOS.precioDeSucursal;
  const listaDeSucursal = lista(PS.lista);
  const precioDeEmpresa = Math.round(base.precio * listaDeSucursal.factor);
  const importeDeSucursal = Math.round(precioDeEmpresa * PS.factor);
  await conAutorizaciones(
    c,
    t,
    'POST',
    '/cat/precios-sucursal',
    t,
    {
      conceptoId: producto(USO.balata).id,
      listaPrecioId: listaDeSucursal.id,
      importe: importeDeSucursal,
      motivo: PS.motivo,
    },
    [200, 201],
  );

  // 6. La versión 1 del catálogo de compatibilidad: se carga, se activa y se revisa una aplicación.
  const V = VEHICULOS;
  const cargada = await c.subir('/aut/versiones', {
    token: t,
    archivo: zip(seccionesDelCatalogo(plan)),
    nombre: V.archivos.version1,
    campos: { numero: 1 },
  });
  if (![200, 201].includes(cargada.estado) || cargada.cuerpo?.estado !== 'validada')
    throw new Error(
      `POST /aut/versiones -> ${cargada.estado} ${cargada.cuerpo?.estado ?? ''}: ${String(cargada.texto ?? '').slice(0, 400)}`,
    );
  await c.exigir([200, 201], 'POST', `/aut/versiones/${cargada.cuerpo.id}/activar`, {
    token: t,
    cuerpo: { version: cargada.cuerpo.version },
  });
  const elegida = V.configuraciones[0];
  const marcaV = await porNombre(
    c,
    t,
    '/aut/vehiculos/marcas?pagina=1&tamano=100',
    V.marcas[0].nombre,
  );
  const modelo = await porNombre(
    c,
    t,
    `/aut/vehiculos/modelos?marcaId=${marcaV.id}&pagina=1&tamano=100`,
    V.modelos[0].nombre,
  );
  const configuracion = await porNombre(
    c,
    t,
    `/aut/vehiculos/configuraciones?modeloId=${modelo.id}&anio=${elegida.anio}&pagina=1&tamano=100`,
    elegida.motor,
    'motor',
  );
  const [numeroRevisada] = V.revisada;
  const aRevisar = datosDe(
    await c.exigir(
      [200],
      'GET',
      `/aut/aplicaciones?configuracionId=${configuracion.id}&pagina=1&tamano=100`,
      { token: t },
    ),
  ).find((x) => x.parte?.numero === numeroRevisada);
  if (!aRevisar) throw new Error(`No está la aplicación de ${numeroRevisada} al vehículo elegido`);
  await c.exigir([200, 201], 'POST', `/aut/aplicaciones/${aRevisar.id}/revisar`, {
    token: t,
    cuerpo: { nota: TEXTOS.revision, version: aRevisar.version },
  });

  // AC-1310-3: cada estado, por la API, antes de fotografiar.
  const ids = {
    balata: producto(USO.balata).id,
    nuevo: nuevo.id,
    mayoreo: mayoreo.id,
    almacen: s.almacenes.PRINCIPAL,
    configuracion: configuracion.id,
  };
  const estados = await leerEstados(c, t, ids);
  const problemas = verificarEstados(estados);
  if (problemas.length)
    throw new Error('Manual catálogo: estados no alcanzados: ' + problemas.join(' | '));

  const prod = (p) => ({ codigo: p.codigo, nombre: p.nombre });
  const unidad = plan.unidades.find((u) => u.clave === base.unidad);
  const [original, equivalente] = [V.partes[0].numero, V.partes[1].numero];
  return {
    supervisor: { acceso: supervisor.acceso, contrasena: supervisor.contrasena },
    productos: {
      balata: prod(plan.productos[USO.balata]),
      nuevo: prod(N),
      margen: prod(plan.productos[USO.margen]),
    },
    listas: { mostrador: mostrador.nombre, mayoreo: mayoreo.nombre },
    conceptoNuevo: {
      ...TEXTOS.conceptoNuevo,
      unidad: unidad?.nombre ?? base.unidad,
      impuesto: plan.impuesto.clave,
    },
    clasificaciones: { padre: TEXTOS.subcategorias[0].padre, hija: TEXTOS.subcategorias[0].nombre },
    impuesto: plan.impuesto.nombre,
    margenes: { categoria: M.categoria, producto: plan.productos[USO.margen].nombre },
    precioDeSucursal: { importe: importeDeSucursal, empresa: precioDeEmpresa },
    busqueda: {
      texto: TEXTOS.busqueda,
      codigos: [plan.productos[USO.balata].codigo, N.codigo],
    },
    vehiculo: {
      marca: V.marcas[0].nombre,
      modelo: V.modelos[0].nombre,
      anio: String(elegida.anio),
      motor: elegida.motor,
    },
    tipos: { grupo: V.tipos[0].nombre, tipo: V.tipos[1].nombre },
    resultados: { codigos: [plan.productos[USO.balata].codigo, N.codigo] },
    partes: {
      original,
      equivalente,
      anterior: V.referencias[1][0],
      sinRevisar: equivalente,
    },
    alternos: [...V.alternos],
    paquete: {
      nombre: V.archivos.version2,
      numero: 2,
      base64: zip(seccionesDelCatalogo(plan, { version: 2 })).toString('base64'),
    },
    estados,
  };
}

// ——— Comprobaciones del capítulo (las comunes —medida, `.txt`, palabras, correos— las hace `manual.mjs`) ———

/** Lo que cada captura debe mostrar (sin distinguir mayúsculas: las tablas ponen los encabezados en mayúsculas con CSS). */
export function textosEsperados(extra) {
  const p = extra.productos ?? {};
  const l = extra.listas ?? {};
  const v = extra.vehiculo ?? {};
  const n = extra.partes ?? {};
  return {
    '01-conceptos': ['Conceptos', 'Nuevo concepto', 'Buscar concepto'],
    '02-concepto-nuevo': ['Crear concepto', 'Código interno', 'Unidad de medida', 'Impuestos'],
    '03-clasificaciones': ['Clasificaciones', 'Nueva categoría', extra.clasificaciones?.hija],
    '04-impuestos': ['Impuestos', 'Nuevo impuesto', extra.impuesto],
    '05-margen-minimo': [
      'Margen mínimo',
      'Fijar un margen',
      extra.margenes?.categoria,
      extra.margenes?.producto,
    ],
    '06-listas': ['Listas de precios', 'Nueva lista', l.mostrador, l.mayoreo],
    '07-precios': ['Precios', 'Nuevo precio', 'Cambio masivo', 'Vigente'],
    '08-politica-sucursal': ['Política por sucursal', 'Nueva política', l.mostrador, l.mayoreo],
    '09-precios-sucursal': ['Precios de sucursal', 'Nuevo precio de sucursal', p.balata?.nombre],
    '10-importacion': ['Importación', 'Descargar plantilla', 'Simular'],
    '01-buscar-partes': [
      'Buscar partes',
      'Elegir vehículo',
      l.mostrador,
      p.balata?.nombre,
      p.nuevo?.nombre,
    ],
    '02-partes-por-vehiculo': ['Partes por vehículo', 'Marca', 'Modelo', 'Año', 'Motor', v.motor],
    '03-resultados': [
      'Compatibilidad',
      'Disponible',
      'Aplica',
      'Verificar',
      p.balata?.nombre,
      p.nuevo?.nombre,
    ],
    '04-ficha-de-la-parte': [
      'Compatibilidad con el vehículo',
      'Disponible y precio',
      'Partes de referencia',
      'Alternativas y sustitutos',
      'Aplicaciones',
      n.original,
    ],
    '05-aplicaciones': ['Aplicaciones', 'Revisar', 'Editar', 'Retirar', n.sinRevisar, v.modelo],
    '06-referencias-cruzadas': ['Referencias cruzadas', n.anterior, n.equivalente, 'Sustitución'],
    '07-vinculos': [
      'Vínculos y números alternos',
      'Partes de referencia',
      'Números alternos',
      n.original,
      extra.alternos?.[0],
    ],
    '08-versiones': [
      'Versiones del catálogo',
      `Versión ${extra.paquete?.numero}`,
      'Activa',
      'Validada: lista para activar',
    ],
  };
}

export async function comprobar({ v, extra }) {
  const capturas = v.datos?.capturas ?? [];
  const esperadas = capturasHabilitadas();
  // AC-1310-1 en la corrida: exactamente las capturas habilitadas, con su carpeta y su ruta. Los nombres se repiten entre
  // carpetas (01-…): la clave lleva la carpeta.
  const clave = (x) => `${x.carpeta}/${x.nombre} ${x.ruta}`;
  igual(
    'Manual catálogo: capturas tomadas (carpeta/nombre y ruta)',
    todo(capturas.map(clave).sort()),
    todo(esperadas.map(clave).sort()),
  );
  comprueba(
    'Manual catálogo: ninguna captura † sin visto bueno',
    capturas.every(
      (x) =>
        !CAPTURAS.find((y) => y.carpeta === x.carpeta && y.nombre === x.nombre)?.daga ||
        DAGA_CON_VISTO_BUENO.includes(x.nombre),
    ),
    todo(capturas.map((x) => `${x.carpeta}/${x.nombre}`)),
  );
  const debe = textosEsperados(extra);
  for (const x of capturas) {
    const texto = String(x.texto ?? '').toLocaleLowerCase('es');
    const faltan = (debe[x.nombre] ?? []).filter(
      (t) => !t || !texto.includes(String(t).toLocaleLowerCase('es')),
    );
    comprueba(
      `Manual catálogo · ${x.carpeta}/${x.nombre}: muestra lo que pide la ficha`,
      faltan.length === 0,
      todo(faltan),
    );
  }
  // AC-1310-3: los estados que se leyeron por la API antes de fotografiar.
  igual(
    'Manual catálogo: estados alcanzados antes de fotografiar',
    todo(verificarEstados(extra.estados ?? {})),
    todo([]),
  );
}
