// IT-1310: el capítulo de Catálogo del recorrido `manual` (capítulos `catalogo/` y `busqueda-por-vehiculo/` del manual). Corre en
// Node, sin navegador ni servidor: la API es de mentira, la página del guion también y `capturaManual` se reemplaza para anotar
// qué se capturó.
// AC-1310-1: la lista exacta de capturas (carpeta, nombre y cantidad: 10 + 8, ninguna †) y que ninguna siembra, nombre de archivo
// ni texto alternativo lleva una palabra prohibida (ni «de prueba»). Mutaciones que deben morir: quitar una captura de la lista
// (falla «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o dejar «de prueba» en un nombre sembrado
// (falla «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra con un texto mutado).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  TEXTOS,
  USO,
  VEHICULOS,
  claveDeFamilia,
  clasificacionesDelPlan,
  comprobar,
  entornoDesechable,
  exigirEntornoDesechable,
  preparar,
  seccionesDelCatalogo,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-catalogo.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  capturasHabilitadas,
  capturasPendientes,
  recorrerCatalogo,
} from './navegador/manual-catalogo.mjs';
import { leerDatosDelGenerador, planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';

const tomadas = vi.hoisted(() => []);
vi.mock('./navegador/captura-manual.mjs', async (original) => ({
  ...(await original()),
  capturaManual: vi.fn(async (_p, o) => {
    tomadas.push(o);
    return o;
  }),
}));

const plan = planDeSiembra();
const datosGenerador = leerDatosDelGenerador();
const MANUAL = fileURLToPath(new URL('../../../../docs/manual-usuario/', import.meta.url));
const RUTAS = fileURLToPath(new URL('../../aplicacion/src/app/ter-cat/rutas.ts', import.meta.url));
const RUTAS_AUT = fileURLToPath(
  new URL('../../aplicacion/src/app/automotriz/rutas.ts', import.meta.url),
);

/** La tabla de la ficha IT-1310, tal cual: carpeta, archivo (sin `.png`) y la ruta que el capítulo da a su pantalla. */
const FICHA = [
  ['catalogo', '01-conceptos', '/catalogo/conceptos'],
  ['catalogo', '02-concepto-nuevo', '/catalogo/conceptos'],
  ['catalogo', '03-clasificaciones', '/catalogo/clasificaciones'],
  ['catalogo', '04-impuestos', '/catalogo/impuestos'],
  ['catalogo', '05-margen-minimo', '/catalogo/margenes'],
  ['catalogo', '06-listas', '/catalogo/listas'],
  ['catalogo', '07-precios', '/catalogo/precios'],
  ['catalogo', '08-politica-sucursal', '/catalogo/politicas-sucursal'],
  ['catalogo', '09-precios-sucursal', '/catalogo/precios-sucursal'],
  ['catalogo', '10-importacion', '/catalogo/importacion'],
  ['busqueda-por-vehiculo', '01-buscar-partes', '/catalogo/buscar'],
  ['busqueda-por-vehiculo', '02-partes-por-vehiculo', '/catalogo/vehiculos'],
  ['busqueda-por-vehiculo', '03-resultados', '/catalogo/vehiculos'],
  ['busqueda-por-vehiculo', '04-ficha-de-la-parte', '/catalogo/vehiculos'],
  ['busqueda-por-vehiculo', '05-aplicaciones', '/catalogo/aplicaciones'],
  ['busqueda-por-vehiculo', '06-referencias-cruzadas', '/catalogo/referencias-cruzadas'],
  ['busqueda-por-vehiculo', '07-vinculos', '/catalogo/vinculos'],
  ['busqueda-por-vehiculo', '08-versiones', '/catalogo/versiones'],
];
const CARPETAS = ['catalogo', 'busqueda-por-vehiculo'];
const nombres = (lista) => lista.map((x) => x.nombre);
const conCarpeta = (lista) => lista.map((x) => `${x.carpeta}/${x.nombre}`);
const leerCapitulo = (carpeta) =>
  readdirSync(join(MANUAL, carpeta))
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(MANUAL, carpeta, n), 'utf8'))
    .join('\n');

describe('la lista de capturas (AC-1310-1)', () => {
  it('es exactamente la tabla de la ficha: carpeta, nombre y ruta, en orden, sin †', () => {
    expect(CAPTURAS.map((x) => [x.carpeta, x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(18);
    expect(new Set(conCarpeta(CAPTURAS)).size).toBe(18);
    expect(CAPTURAS.some((x) => x.daga)).toBe(false);
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman las 18: ninguna † ni ninguna que espere ficha', () => {
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    expect(ESPERAN_FICHA).toEqual({});
    expect(conCarpeta(capturasHabilitadas())).toEqual(FICHA.map((x) => `${x[0]}/${x[1]}`));
    expect(capturasPendientes()).toEqual([]);
    const porCarpeta = (c) => capturasHabilitadas().filter((x) => x.carpeta === c).length;
    expect(CARPETAS.map(porCarpeta)).toEqual([10, 8]);
  });

  it('una captura que espera ficha sale y queda pendiente con su motivo', () => {
    const esperan = { '08-versiones': 'espera otra ficha' };
    expect(nombres(capturasHabilitadas({ esperan }))).not.toContain('08-versiones');
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'busqueda-por-vehiculo', nombre: '08-versiones', motivo: 'espera otra ficha' },
    ]);
  });

  it('son exactamente las imágenes que ya citan los capítulos (ni falta ni sobra ninguna)', () => {
    for (const carpeta of CARPETAS) {
      const citadas = new Set();
      for (const m of leerCapitulo(carpeta).matchAll(/imagenes\/([^)\s"']+)\.png/g))
        citadas.add(m[1]);
      expect([...citadas].sort(), carpeta).toEqual(
        CAPTURAS.filter((x) => x.carpeta === carpeta)
          .map((x) => x.nombre)
          .sort(),
      );
    }
  });

  it('el texto alternativo es el que trae la ficha y con el que la referencia por pantalla cita la imagen', () => {
    for (const x of CAPTURAS) {
      const ref = readFileSync(join(MANUAL, x.carpeta, 'referencia.md'), 'utf8');
      expect(ref, `${x.carpeta}/${x.nombre}`).toContain(`![${x.alt}](imagenes/${x.nombre}.png)`);
    }
  });

  it('cada ruta existe en las rutas de la aplicación (Catálogo y sus pantallas de compatibilidad)', () => {
    const rutas = readFileSync(RUTAS, 'utf8') + readFileSync(RUTAS_AUT, 'utf8');
    for (const x of CAPTURAS) {
      const hija = x.ruta.replace('/catalogo/', '');
      expect(rutas, x.ruta).toMatch(new RegExp(`(path|ruta): '${hija}'`));
    }
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const usados = Object.values(USO).map((i) => plan.productos[i].nombre);
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(),
      ...usados,
    ];
    expect(textos.length).toBeGreaterThan(200);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: {
        ...TEXTOS,
        productoNuevo: { ...TEXTOS.productoNuevo, nombre: 'Balata de prueba' },
      },
    });
    expect(mutado.filter(malo)).toEqual(['Balata de prueba']);
    const vehiculoMutado = textosDelPlan({
      VEHICULOS: { ...VEHICULOS, marcas: [{ clave: 'X', nombre: 'Marca ficticia' }] },
    });
    expect(vehiculoMutado.filter(malo)).toEqual(['Marca ficticia']);
  });
});

describe('lo que se siembra', () => {
  it('una categoría por familia, con clave de tres letras sin repetir, y las hijas de «Frenos»', () => {
    const { categorias, marcas, productos } = clasificacionesDelPlan(plan, datosGenerador);
    expect(claveDeFamilia('Suspensión')).toBe('SUS');
    expect(claveDeFamilia('Escape y emisiones')).toBe('ESC');
    expect(new Set(categorias.map((c) => c.clave)).size).toBe(categorias.length);
    expect(categorias.filter((c) => c.padre).map((c) => [c.nombre, c.padre])).toEqual([
      ['Balatas', 'Frenos'],
      ['Tambores', 'Frenos'],
    ]);
    const nombresDeCategoria = new Set(categorias.map((c) => c.nombre));
    const clavesDeMarca = new Set(marcas.map((m) => m.clave));
    for (const p of productos) {
      expect(nombresDeCategoria.has(p.categoria), p.codigo).toBe(true);
      expect(clavesDeMarca.has(p.marca), p.codigo).toBe(true);
    }
    expect(productos[USO.balata].categoria).toBe('Balatas');
    expect(nombresDeCategoria.has(TEXTOS.productoNuevo.categoria)).toBe(true);
    expect(clavesDeMarca.has(TEXTOS.productoNuevo.marca)).toBe(true);
    expect(clasificacionesDelPlan(plan, datosGenerador)).toEqual(
      clasificacionesDelPlan(plan, datosGenerador),
    );
  });

  it('los márgenes quedan por debajo del margen real de los productos (no piden autorización al vender)', () => {
    const margen = (p) => (p.precio / 1.16 - p.costo) / (p.precio / 1.16);
    const frenos = plan.productos.filter((p) => p.familia === 'Frenos');
    for (const p of frenos)
      expect(margen(p) * 100).toBeGreaterThan(TEXTOS.margenes.porcentajeCategoria);
    expect(margen(plan.productos[USO.margen]) * 100).toBeGreaterThan(
      TEXTOS.margenes.porcentajeProducto,
    );
  });

  it('el precio de sucursal es de la lista de mayoreo y queda dentro de su política', () => {
    const PS = TEXTOS.precioDeSucursal;
    expect(PS.lista).toBe('MAYOREO');
    const politica = TEXTOS.politicas.find((x) => x.lista === PS.lista && !x.categoria);
    const variacion = (PS.factor - 1) * 100;
    expect(variacion).toBeGreaterThanOrEqual(politica.minimo);
    expect(variacion).toBeLessThanOrEqual(politica.maximo);
  });

  it('el paquete es coherente: cada aplicación, referencia y vínculo apunta a partes y vehículos que trae', () => {
    const s = seccionesDelCatalogo(plan);
    const filas = (seccion) =>
      s[seccion]
        .trim()
        .split('\n')
        .slice(1)
        .map((f) => f.split(','));
    const partes = new Set(VEHICULOS.partes.map((p) => p.numero));
    const tipos = new Set(VEHICULOS.tipos.map((t) => t.clave));
    for (const t of VEHICULOS.tipos) if (t.padre) expect(tipos.has(t.padre), t.clave).toBe(true);
    for (const p of VEHICULOS.partes) expect(tipos.has(p.tipo), p.numero).toBe(true);
    for (const [numero, i] of VEHICULOS.aplicaciones) {
      expect(partes.has(numero), numero).toBe(true);
      expect(VEHICULOS.configuraciones[i], numero).toBeDefined();
    }
    for (const [o, d] of VEHICULOS.referencias)
      expect([o, d].every((n) => partes.has(n))).toBe(true);
    const codigos = new Set([...plan.productos.map((p) => p.codigo), TEXTOS.productoNuevo.codigo]);
    for (const [codigo, numero, opcion] of filas('vinculos')) {
      expect(codigos.has(codigo), codigo).toBe(true);
      expect(partes.has(numero), numero).toBe(true);
      expect(['original', 'equivalente', 'generica']).toContain(opcion);
    }
    // Ninguna celda con coma (el CSV no lleva comillas): cada fila tiene las columnas de su encabezado.
    for (const [seccion, texto] of Object.entries(s)) {
      const [encabezado, ...resto] = texto.trim().split('\n');
      for (const f of resto)
        expect(f.split(',').length, `${seccion}: ${f}`).toBe(encabezado.split(',').length);
    }
    // La versión 2 trae una aplicación más y lo demás igual.
    const s2 = seccionesDelCatalogo(plan, { version: 2 });
    expect(s2.aplicaciones.trim().split('\n')).toHaveLength(
      s.aplicaciones.trim().split('\n').length + 1,
    );
    expect({ ...s2, aplicaciones: '' }).toEqual({ ...s, aplicaciones: '' });
    expect(Object.keys(s)).toEqual([
      'marcas',
      'modelos',
      'configuraciones',
      'tiposParte',
      'partes',
      'aplicaciones',
      'referenciasCruzadas',
      'vinculos',
      'numerosAlternos',
    ]);
  });
});

describe('la guarda del entorno desechable', () => {
  const bueno = {
    api: 'http://127.0.0.1:41234/api/v1',
    tokenTerminal: nuevoTokenDeTerminal(),
    carpeta: '/tmp/recorrido-x',
  };
  it('acepta el de recorrido.mjs y su prefijo es el de entorno-real.mjs', () => {
    expect(nuevoTokenDeTerminal().startsWith(PREFIJO_TERMINAL_DEL_RECORRIDO)).toBe(true);
    expect(entornoDesechable(bueno)).toEqual([]);
    expect(() => exigirEntornoDesechable(bueno)).not.toThrow();
  });
  it('rechaza un central y lo dice con el nombre del capítulo (la misma guarda de manual.mjs)', () => {
    const malo = { ...bueno, api: 'https://central.refaccionaria.mx/api/v1' };
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual catálogo: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

function apiDeMentira({ noRevisa = false } = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const subidas = [];
  const categorias = [];
  const marcas = [];
  const conceptos = new Map();
  const margenes = [];
  const politicas = [];
  const preciosDeSucursal = [];
  const saldos = new Map();
  const versiones = [];
  let pidio = 0;
  const aut = { activa: false, aplicaciones: [], revisadas: new Set() };
  const vehiculo = {
    marcas: VEHICULOS.marcas.map((m) => ({ id: id(), ...m })),
    modelos: VEHICULOS.modelos.map((m) => ({ id: id(), ...m })),
  };
  vehiculo.configuraciones = VEHICULOS.configuraciones.map((c) => ({
    id: id(),
    modeloId: vehiculo.modelos.find((m) => m.clave === c.modelo && m.marca === c.marca).id,
    anio: c.anio,
    motor: c.motor,
  }));
  const tipos = VEHICULOS.tipos.map((t) => ({ id: id(), clave: t.clave, nombre: t.nombre }));
  const responder = (metodo, ruta, cuerpo) => {
    const [camino, consulta = ''] = ruta.split('?');
    const q = new URLSearchParams(consulta);
    const m = (re) => re.exec(camino);
    let x;
    if (metodo === 'POST' && camino === '/cat/categorias') {
      const c = { id: id(), ...cuerpo };
      categorias.push(c);
      return [201, c];
    }
    if (metodo === 'GET' && camino === '/cat/categorias') return [200, { datos: categorias }];
    if (metodo === 'POST' && camino === '/cat/marcas') {
      const c = { id: id(), ...cuerpo };
      marcas.push(c);
      return [201, c];
    }
    if (metodo === 'GET' && camino === '/cat/marcas') return [200, { datos: marcas }];
    if (metodo === 'POST' && camino === '/cat/conceptos') {
      const c = { id: id(), version: 1, ...cuerpo };
      conceptos.set(c.id, c);
      return [201, c];
    }
    if ((x = m(/^\/cat\/conceptos\/([^/]+)$/))) {
      const c = conceptos.get(x[1]) ?? { id: x[1], version: 1 };
      conceptos.set(x[1], c);
      if (metodo === 'GET') return [200, c];
      if (cuerpo.version !== c.version) return [409, { codigo: 'core.version_obsoleta' }];
      Object.assign(c, cuerpo, { version: c.version + 1 });
      return [200, c];
    }
    if (metodo === 'POST' && camino === '/cat/precios') return [201, { id: id(), ...cuerpo }];
    if (metodo === 'POST' && camino === '/inv/movimientos') {
      saldos.set(cuerpo.conceptoId, (saldos.get(cuerpo.conceptoId) ?? 0) + cuerpo.cantidad);
      return [201, { id: id() }];
    }
    if (metodo === 'GET' && camino === '/inv/saldos')
      return [
        200,
        { datos: [...saldos].map(([conceptoId, existencia]) => ({ conceptoId, existencia })) },
      ];
    if (camino === '/cat/margenes-minimos') {
      if (metodo === 'GET') return [200, { datos: margenes }];
      if (typeof cuerpo.porcentaje !== 'number') return [422, { codigo: 'core.datos_invalidos' }];
      margenes.push(cuerpo);
      return [201, cuerpo];
    }
    if (camino === '/cat/politicas-precio-sucursal') {
      if (metodo === 'GET') return [200, { datos: politicas }];
      if (typeof cuerpo.variacionMinPct !== 'number') return [422, { codigo: 'x' }];
      politicas.push(cuerpo);
      return [201, cuerpo];
    }
    if (camino === '/cat/precios-sucursal') {
      if (metodo === 'GET')
        return [
          200,
          { datos: preciosDeSucursal.filter((p) => p.listaPrecioId === q.get('listaPrecioId')) },
        ];
      // Bajo el costo, pide autorización: el primer intento responde 428.
      if (!cuerpo.autorizacionId) {
        pidio++;
        return [428, { solicitudId: 'sol-precio' }];
      }
      if (!politicas.some((p) => p.listaPrecioId === cuerpo.listaPrecioId))
        return [422, { codigo: 'cat.precio_sucursal.sin_politica' }];
      preciosDeSucursal.push({ id: id(), estado: 'activo', cancelado: false, ...cuerpo });
      return [201, { precio: preciosDeSucursal.at(-1) }];
    }
    if (metodo === 'POST' && /^\/core\/autorizaciones\/[^/]+\/aprobar$/.test(camino))
      return [204, null];
    if (camino === '/aut/versiones' && metodo === 'GET') return [200, { datos: versiones }];
    if ((x = m(/^\/aut\/versiones\/([^/]+)\/activar$/))) {
      const v = versiones.find((y) => y.id === x[1]);
      if (cuerpo.version !== v.version) return [409, { codigo: 'core.version_obsoleta' }];
      v.estado = 'activa';
      aut.activa = true;
      aut.aplicaciones = VEHICULOS.aplicaciones.map(([numero, i]) => ({
        id: id(),
        parte: { numero },
        configuracionId: vehiculo.configuraciones[i].id,
        estado: 'vigente',
        revisada: false,
        origen: 'empresa',
        version: 1,
      }));
      return [200, v];
    }
    if (camino === '/aut/vehiculos/marcas') return [200, { datos: vehiculo.marcas }];
    if (camino === '/aut/vehiculos/modelos')
      return [
        200,
        {
          datos: vehiculo.modelos.filter(
            (y) => vehiculo.marcas.find((z) => z.clave === y.marca).id === q.get('marcaId'),
          ),
        },
      ];
    if (camino === '/aut/vehiculos/configuraciones')
      return [
        200,
        {
          datos: vehiculo.configuraciones.filter(
            (c) => c.modeloId === q.get('modeloId') && String(c.anio) === q.get('anio'),
          ),
        },
      ];
    const deCfg = (cfg) => aut.aplicaciones.filter((a) => a.configuracionId === cfg);
    if (camino === '/aut/aplicaciones') return [200, { datos: deCfg(q.get('configuracionId')) }];
    if ((x = m(/^\/aut\/aplicaciones\/([^/]+)\/revisar$/))) {
      const a = aut.aplicaciones.find((y) => y.id === x[1]);
      if (cuerpo.version !== a.version) return [409, { codigo: 'core.version_obsoleta' }];
      if (!noRevisa) a.revisada = true;
      return [200, a];
    }
    if (camino === '/aut/tipos-parte') return [200, { datos: aut.activa ? tipos : [] }];
    if ((x = m(/^\/aut\/configuraciones\/([^/]+)\/partes$/))) {
      const balatas = deCfg(x[1]).filter((a) => ['RX-4707-D', 'TB-2210'].includes(a.parte.numero));
      return [
        200,
        { datos: balatas.map((a) => ({ compatibilidad: a.revisada ? 'aplica' : 'verificar' })) },
      ];
    }
    if ((x = m(/^\/aut\/partes\/([^/]+)\/ficha$/))) {
      const a = aut.aplicaciones.find(
        (y) => y.parte.numero === VEHICULOS.revisada[0] && y.revisada,
      );
      return [
        200,
        {
          compatibilidad: { estado: a ? 'aplica' : 'verificar' },
          alternativas: aut.activa ? [{}] : [],
          aplicaciones: { total: aut.activa ? 3 : 0 },
          partes: aut.activa ? [{}, {}] : [],
        },
      ];
    }
    if (camino === '/aut/referencias-cruzadas')
      return [200, { datos: aut.activa ? VEHICULOS.referencias.map(() => ({})) : [] }];
    if (camino === '/aut/vinculos')
      return [200, { datos: aut.activa ? [{ activo: true }, { activo: true }] : [] }];
    if (camino === '/aut/numeros-alternos')
      return [200, { datos: aut.activa ? VEHICULOS.alternos.map(() => ({})) : [] }];
    return [500, { ruta }];
  };
  const c = {
    async llamar(metodo, ruta, { cuerpo, token } = {}) {
      llamadas.push({ metodo, ruta, cuerpo, token });
      const [e, b] = responder(metodo, ruta, cuerpo, token);
      return { estado: e, cuerpo: b, texto: JSON.stringify(b) };
    },
    async exigir(esperados, metodo, ruta, opciones) {
      const r = await this.llamar(metodo, ruta, opciones);
      if (!esperados.includes(r.estado)) throw new Error(`${metodo} ${ruta} -> ${r.estado}`);
      return r.cuerpo;
    },
    async subir(ruta, { archivo, nombre, campos }) {
      subidas.push({ ruta, archivo, nombre, campos });
      const v = { id: id(), numero: campos.numero, estado: 'validada', version: 3 };
      versiones.push(v);
      return { estado: 201, cuerpo: v, texto: JSON.stringify(v) };
    },
  };
  return {
    c,
    llamadas,
    subidas,
    categorias,
    marcas,
    conceptos,
    margenes,
    politicas,
    preciosDeSucursal,
    versiones,
    aut,
    pidio: () => pidio,
  };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun(api) {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const productos = Object.fromEntries(
    plan.productos.map((p) => [p.codigo, { id: id(), codigo: p.codigo, nombre: p.nombre }]),
  );
  for (const p of Object.values(productos)) api?.conceptos.set(p.id, { id: p.id, version: 1 });
  return {
    admin: 'token-admin',
    almacenes: { PRINCIPAL: id(), BODEGA: id() },
    motivos: Object.fromEntries(plan.motivos.map((m) => [m.clave, id()])),
    unidades: Object.fromEntries(plan.unidades.map((u) => [u.clave, id()])),
    ivaId: id(),
    listas: { MOSTRADOR: id(), MAYOREO: id() },
    productos,
    usuarios: { supervisor1: { acceso: 'supervisor1', contrasena: 'x4' } },
  };
}
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};

describe('preparar', () => {
  it('se niega fuera del entorno desechable sin llamar a la API', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(api.c, siembraComun(api), {
        estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
    expect(api.subidas).toEqual([]);
  });

  it('deja cada estado de los dos capítulos, lo comprueba por la API y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const s = siembraComun(api);
    const x = await preparar(api.c, s, { estado: ENTORNO });
    expect(verificarEstados(x.estados)).toEqual([]);
    // Las categorías: los padres antes que sus hijas, que llevan su id.
    const frenos = api.categorias.find((c) => c.nombre === 'Frenos');
    expect(api.categorias.filter((c) => c.padreId).map((c) => c.padreId)).toEqual([
      frenos.id,
      frenos.id,
    ]);
    // Cada producto de la siembra con su categoría y su marca, con la versión vigente.
    const balata = api.conceptos.get(s.productos[plan.productos[USO.balata].codigo].id);
    const balatas = api.categorias.find((c) => c.nombre === 'Balatas');
    expect(balata).toMatchObject({ categoriaId: balatas.id, version: 2 });
    expect(api.marcas.find((m) => m.id === balata.marcaId)?.clave).toBe('RDX');
    // Los números viajan como números (un decimal en texto da 422).
    for (const l of api.llamadas.filter((y) => /margenes|politicas|precios-sucursal$/.test(y.ruta)))
      if (l.metodo !== 'GET')
        for (const k of ['porcentaje', 'variacionMinPct', 'variacionMaxPct', 'importe'])
          if (k in l.cuerpo) expect(typeof l.cuerpo[k], `${l.ruta} ${k}`).toBe('number');
    // El precio de sucursal pidió autorización, la aprobó el administrador y es de la lista de mayoreo.
    expect(api.pidio()).toBe(1);
    expect(api.preciosDeSucursal).toEqual([
      expect.objectContaining({ listaPrecioId: s.listas.MAYOREO, autorizacionId: 'sol-precio' }),
    ]);
    // La versión 1, subida como multiparte con su número, activada con su versión; una aplicación revisada.
    expect(api.subidas).toEqual([
      expect.objectContaining({
        ruta: '/aut/versiones',
        nombre: VEHICULOS.archivos.version1,
        campos: { numero: 1 },
      }),
    ]);
    expect(api.subidas[0].archivo.subarray(0, 4).toString('hex')).toBe('504b0304');
    expect(api.versiones.map((v) => v.estado)).toEqual(['activa']);
    expect(api.aut.aplicaciones.filter((a) => a.revisada).map((a) => a.parte.numero)).toEqual([
      VEHICULOS.revisada[0],
    ]);
    // Lo que recibe el guion: el paquete de la versión 2 (sin subir), el vehículo y la persona.
    expect(Buffer.from(x.paquete.base64, 'base64').subarray(0, 4).toString('hex')).toBe('504b0304');
    expect(x.paquete).toMatchObject({ numero: 2, nombre: VEHICULOS.archivos.version2 });
    expect(x.vehiculo).toEqual({
      marca: 'Travesa',
      modelo: 'Cordillera 5',
      anio: '2021',
      motor: 'Diésel 13 L 450 hp',
    });
    expect(x.supervisor).toEqual({ acceso: 'supervisor1', contrasena: 'x4' });
    expect(x.listas).toEqual({ mostrador: plan.listas[0].nombre, mayoreo: plan.listas[1].nombre });
    // El concepto nuevo lleva la unidad de la balata de la siembra (por su nombre, el que ofrece el selector).
    const unidad = plan.unidades.find((u) => u.clave === plan.productos[USO.balata].unidad).nombre;
    expect(x.conceptoNuevo).toMatchObject({ unidad, impuesto: plan.impuesto.clave });
    expect(x.busqueda.codigos).toEqual([plan.productos[USO.balata].codigo, 'TVN-1171']);
  });

  it('falla si un estado no se alcanza (AC-1310-3): sin la revisión, nada «aplica»', async () => {
    const api = apiDeMentira({ noRevisa: true });
    await expect(preparar(api.c, siembraComun(api), { estado: ENTORNO })).rejects.toThrow(
      /estados no alcanzados: .*ninguna «aplica»/,
    );
  });

  it('falla si la carga de la versión 1 no queda validada', async () => {
    const api = apiDeMentira();
    api.c.subir = async () => ({ estado: 201, cuerpo: { estado: 'conErrores' }, texto: '{}' });
    await expect(preparar(api.c, siembraComun(api), { estado: ENTORNO })).rejects.toThrow(
      /POST \/aut\/versiones -> 201 conErrores/,
    );
  });
});

describe('verificarEstados', () => {
  const bueno = () => ({
    categorias: 14,
    categoriasConPadre: 2,
    marcas: 15,
    balata: { categoriaId: 'c', marcaId: 'm' },
    margenes: 2,
    politicas: 2,
    preciosDeSucursal: 1,
    existenciaNueva: 4,
    version1: 'activa',
    pendientes: 0,
    compatibilidad: ['aplica', 'verificar'],
    sinRevisar: 7,
    referencias: 2,
    vinculos: 2,
    alternos: 2,
    ficha: { compatibilidad: 'aplica', alternativas: 1, aplicaciones: 3, partes: 2 },
  });
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno())).toEqual([]);
  });
  it.each([
    ['categorías', (l) => (l.categorias = 3)],
    ['categorías con padre', (l) => (l.categoriasConPadre = 0)],
    ['la balata no tiene categoría', (l) => (l.balata.categoriaId = null)],
    ['márgenes mínimos', (l) => (l.margenes = 1)],
    ['políticas de precio de sucursal', (l) => (l.politicas = 0)],
    ['precios de sucursal', (l) => (l.preciosDeSucursal = 0)],
    ['existencia del producto nuevo', (l) => (l.existenciaNueva = 0)],
    ['versión 1 del catálogo', (l) => (l.version1 = 'validada')],
    ['versiones pendientes', (l) => (l.pendientes = 1)],
    ['ninguna «aplica»', (l) => (l.compatibilidad = ['verificar'])],
    ['ninguna «verificar»', (l) => (l.compatibilidad = ['aplica'])],
    ['aplicaciones sin revisar', (l) => (l.sinRevisar = 0)],
    ['referencias cruzadas', (l) => (l.referencias = 1)],
    ['vínculos de la balata', (l) => (l.vinculos = 1)],
    ['números alternos', (l) => (l.alternos = 0)],
    ['ficha: compatibilidad', (l) => (l.ficha.compatibilidad = 'verificar')],
    ['ficha: alternativas', (l) => (l.ficha.alternativas = 0)],
    ['ficha: aplicaciones', (l) => (l.ficha.aplicaciones = 0)],
    ['ficha: partes de referencia', (l) => (l.ficha.partes = 1)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
});

// ——— El guion, con una página de mentira ———

/** Un localizador que acepta toda la cadena de Playwright que usa el guion y no hace nada (`count` da 0). */
function localizador() {
  const l = {};
  for (const f of [
    'locator',
    'getByRole',
    'getByLabel',
    'getByText',
    'getByPlaceholder',
    'filter',
    'first',
    'last',
    'nth',
  ])
    l[f] = () => l;
  for (const f of ['click', 'fill', 'press', 'check', 'waitFor', 'setInputFiles'])
    l[f] = async () => {};
  l.count = async () => 0;
  return l;
}
function paginaDeMentira() {
  const p = localizador();
  p.waitForURL = async () => {};
  p.waitForFunction = async () => {};
  p.waitForResponse = async () => ({});
  return p;
}
function siembraDelGuion() {
  return {
    supervisor: { acceso: 'supervisor1', contrasena: 'x' },
    productos: {
      balata: { codigo: 'RDX-1001', nombre: 'Balata Ruedax' },
      nuevo: { codigo: 'TVN-1171', nombre: 'Balata Torvanta' },
      margen: { codigo: 'FNV-1085', nombre: 'Cruceta Fenvik' },
    },
    listas: { mostrador: 'Precio de mostrador', mayoreo: 'Precio de mayoreo' },
    conceptoNuevo: {
      ...TEXTOS.conceptoNuevo,
      unidad: 'Pieza',
      impuesto: 'IVA16',
    },
    clasificaciones: { padre: 'Frenos', hija: 'Balatas' },
    impuesto: 'IVA 16 %',
    margenes: { categoria: 'Frenos', producto: 'Cruceta Fenvik' },
    busqueda: { texto: 'Balata', codigos: ['RDX-1001', 'TVN-1171'] },
    vehiculo: { marca: 'Travesa', modelo: 'Cordillera 5', anio: '2021', motor: 'Diésel 13 L' },
    tipos: { grupo: 'Frenos', tipo: 'Balatas' },
    resultados: { codigos: ['RDX-1001', 'TVN-1171'] },
    partes: {
      original: 'RX-4707-D',
      equivalente: 'TB-2210',
      anterior: 'RX-4700',
      sinRevisar: 'TB-2210',
    },
    alternos: ['RX4707D-HD', 'BT-16570-D'],
    paquete: { nombre: 'v2.zip', numero: 2, base64: Buffer.from('PK').toString('base64') },
  };
}
const libDeMentira = () => ({
  entrar: vi.fn(async () => ({ p: paginaDeMentira() })),
  irA: vi.fn(async () => {}),
  paso: async (_n, f) => f(),
});

describe('el guion', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma exactamente las 18, con su carpeta, ruta y el perfil de escritorio', async () => {
    const datos = {};
    await recorrerCatalogo({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
    });
    expect([...datos.capturadas].sort()).toEqual(nombres(capturasHabilitadas()).sort());
    expect(tomadas).toHaveLength(18);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.carpeta === o.carpeta && y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: x.carpeta,
      });
    }
  });

  it('con una apagada, salta su paso y toma las demás', async () => {
    const datos = {};
    await recorrerCatalogo({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      capturas: capturasHabilitadas({ esperan: { '08-versiones': 'x' } }),
    });
    expect(datos.capturadas).toHaveLength(17);
    expect(datos.capturadas).not.toContain('08-versiones');
  });

  it('se llega con clics: una sola entrada (supervisor) y lo demás por el menú de Catálogo', async () => {
    const lib = libDeMentira();
    await recorrerCatalogo({ navegador: {}, siembra: siembraDelGuion(), datos: {}, lib });
    expect(lib.entrar.mock.calls.map((x) => x[1])).toEqual(['supervisor']);
    expect(new Set(lib.irA.mock.calls.map(([, seccion]) => seccion))).toEqual(
      new Set(['Catálogo']),
    );
    const subsecciones = lib.irA.mock.calls.map(([, , sub]) => sub).filter(Boolean);
    expect(subsecciones).toEqual([
      'Clasificaciones',
      'Impuestos',
      'Margen mínimo',
      'Listas de precios',
      'Precios',
      'Política por sucursal',
      'Precios de sucursal',
      'Importación',
      'Buscar partes',
      'Partes por vehículo',
      'Aplicaciones',
      'Referencias cruzadas',
      'Vínculos y números alternos',
      'Versiones del catálogo',
    ]);
  });
});

describe('comprobar', () => {
  const extra = () => ({
    ...siembraDelGuion(),
    estados: {
      categorias: 14,
      categoriasConPadre: 2,
      marcas: 15,
      balata: { categoriaId: 'c', marcaId: 'm' },
      margenes: 2,
      politicas: 2,
      preciosDeSucursal: 1,
      existenciaNueva: 4,
      version1: 'activa',
      pendientes: 0,
      compatibilidad: ['aplica', 'verificar'],
      sinRevisar: 7,
      referencias: 2,
      vinculos: 2,
      alternos: 2,
      ficha: { compatibilidad: 'aplica', alternativas: 1, aplicaciones: 3, partes: 2 },
    },
  });
  const capturasDe = (e, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e);
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  const correr = async (capturas, e = extra()) => {
    const desde = resultados.length;
    await comprobar({ v: { datos: { capturas } }, extra: e });
    return resultados.slice(desde);
  };

  it('cada captura tiene lo que debe mostrar, sin huecos', () => {
    const debe = textosEsperados(extra());
    expect(Object.keys(debe).sort()).toEqual(nombres(CAPTURAS).sort());
    for (const [n, textos] of Object.entries(debe)) {
      expect(textos.length, n).toBeGreaterThan(0);
      expect(textos.every(Boolean), n).toBe(true);
    }
  });

  it('todo en verde con las capturas habilitadas y sus textos', async () => {
    const r = await correr(capturasDe(extra()));
    expect(r.filter((x) => !x.ok)).toEqual([]);
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const r = await correr(capturasDe(extra()).slice(1));
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una pantalla no muestra lo esperado o un estado no se alcanzó', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: 'Conceptos' };
    const e = extra();
    e.estados.pendientes = 1;
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual catálogo · catalogo/01-conceptos: muestra lo que pide la ficha',
      'Manual catálogo: estados alcanzados antes de fotografiar',
    ]);
  });
});
