// IT-1328: el capítulo de Taller del recorrido `manual`. Corre en Node, sin navegador ni servidor: la API es de mentira, la
// página del guion también y `capturaManual` se reemplaza para anotar qué se capturó.
// AC-1328-1: la lista exacta de capturas (carpeta, nombre, ruta y texto alternativo del capítulo: 21) y que ningún dato
// sembrado, nombre de archivo ni texto alternativo lleva una palabra de la regla 1 (ni «de prueba»). Mutaciones que deben morir:
// quitar una captura de `CAPTURAS` (falla «es exactamente la lista de la ficha» y, en la corrida, «capturas tomadas») o dejar
// «de prueba» en un nombre sembrado (falla «ningún nombre… lleva palabras prohibidas»; la prueba lo demuestra con un texto
// mutado).
// AC-1328-3: cada estado se comprueba por la API antes de su captura (en `preparar` y en el guion); si no se alcanza, no se
// fotografía. AC-1328-4: ningún texto de captura trae la marca provisional del comprobante (lo revisa `comprobar`).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  PERMISOS,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  TEXTOS,
  comprobar,
  entornoDesechable,
  exigirEntornoDesechable,
  nombreDeRol,
  preparar,
  textosDelCapitulo,
  textosEsperados,
  totalDelPresupuesto,
  verificarEstados,
} from './manual-taller.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  ESPERAN_FICHA,
  ESTADOS_DEL_GUION,
  MARCA_PROVISIONAL,
  ORDEN_DEL_GUION,
  TRAZO,
  capturasHabilitadas,
  capturasPendientes,
  centavosDe,
  lectorDe,
  ordenDeLaDireccion,
  problemasDeLaAsignacion,
  problemasDeLaCalidad,
  problemasDeLaCancelacion,
  problemasDeLaEntrega,
  problemasDeLaLista,
  problemasDeLaRecepcion,
  problemasDeLaRefaccion,
  problemasDeLasOrdenes,
  problemasDeTecnicosYBahias,
  problemasDeUnidadLibre,
  problemasDelBorrador,
  problemasDelCierre,
  problemasDelDiagnostico,
  problemasDelExpediente,
  problemasDelPresentado,
  problemasDelReingreso,
  problemasDelTablero,
  problemasDelTrabajoEnCurso,
  problemasSinAceptar,
  recorrerTaller,
  renglones,
} from './navegador/manual-taller.mjs';

const tomadas = vi.hoisted(() => []);
vi.mock('./navegador/captura-manual.mjs', async (original) => ({
  ...(await original()),
  capturaManual: vi.fn(async (_p, o) => {
    tomadas.push(o);
    return o;
  }),
}));

const MANUAL = fileURLToPath(new URL('../../../../docs/manual-usuario/', import.meta.url));
const ORDEN = '/taller/ordenes/:id';

/** La lista de la ficha IT-1328, tal cual (en su orden): archivo (sin `.png`) y ruta. Todas en `taller/imagenes/`. */
const FICHA = [
  ['01-recibir-unidad-cliente', '/taller/recepcion'],
  ['02-recibir-unidad-lista', '/taller/recepcion'],
  ['03-recibir-unidad-firma', '/taller/recepcion'],
  ['04-orden-diagnostico', ORDEN],
  ['05-orden-presupuesto', ORDEN],
  ['06-autorizacion-del-cliente', ORDEN],
  ['07-asignacion', ORDEN],
  ['08-mis-trabajos', '/taller/mis-trabajos'],
  ['09-orden-trabajo-refacciones', ORDEN],
  ['10-surtido', '/taller/surtido'],
  ['11-control-de-calidad', ORDEN],
  ['12-cierre', ORDEN],
  ['13-entrega', ORDEN],
  ['14-cancelar-orden', ORDEN],
  ['15-reingreso', ORDEN],
  ['16-tablero', '/taller/tablero'],
  ['17-ordenes', '/taller/ordenes'],
  ['18-expediente', '/taller/unidades/:id'],
  ['19-tecnicos-bahias', '/taller/tecnicos-bahias'],
  ['20-configuracion', '/taller/configuracion'],
  ['21-orden-recepcion', ORDEN],
];
const nombres = (lista) => lista.map((x) => x.nombre);
const capitulos = () => {
  const dir = join(MANUAL, 'taller');
  return readdirSync(dir)
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(dir, n), 'utf8'));
};

describe('la lista de capturas (AC-1328-1)', () => {
  it('es exactamente la lista de la ficha: carpeta, nombre y ruta, en orden', () => {
    expect(CAPTURAS.map((x) => [x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(21);
    expect(new Set(nombres(CAPTURAS)).size).toBe(21);
    expect(new Set(CAPTURAS.map((x) => x.carpeta))).toEqual(new Set(['taller']));
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman las 21 y ninguna espera otra ficha; una que la espere sale con su motivo', () => {
    expect(ESPERAN_FICHA).toEqual({});
    expect(nombres(capturasHabilitadas())).toEqual(FICHA.map((x) => x[0]));
    expect(capturasPendientes()).toEqual([]);
    const esperan = { '13-entrega': 'necesitaría el comprobante de entrega' };
    expect(nombres(capturasHabilitadas({ esperan }))).not.toContain('13-entrega');
    expect(capturasHabilitadas({ esperan })).toHaveLength(20);
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'taller', nombre: '13-entrega', motivo: 'necesitaría el comprobante de entrega' },
    ]);
  });

  it('el guion las toma todas, cada una una vez (en el orden en que la orden avanza)', () => {
    expect([...ORDEN_DEL_GUION].sort()).toEqual(nombres(CAPTURAS).sort());
    expect(new Set(ORDEN_DEL_GUION).size).toBe(21);
  });

  it('son exactamente las imágenes que citan los capítulos de taller/ (ni falta ni sobra ninguna)', () => {
    const citadas = new Set();
    for (const md of capitulos())
      for (const m of md.matchAll(/imagenes\/([^)\s"']+)\.png/g)) citadas.add(m[1]);
    expect([...citadas].sort()).toEqual(nombres(CAPTURAS).sort());
  });

  it('el texto alternativo es el mismo con que el capítulo cita la imagen', () => {
    const todo = capitulos().join('\n');
    for (const x of CAPTURAS)
      expect(todo, x.nombre).toContain(`![${x.alt}](imagenes/${x.nombre}.png)`);
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(),
    ];
    expect(textos.length).toBeGreaterThan(150);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    expect(textos.some((t) => t.includes(MARCA_PROVISIONAL))).toBe(false);
    // Los nombres de las personas, sus claves, los roles y el cliente sí se revisan.
    for (const t of [
      TEXTOS.personas.asesor.nombre,
      TEXTOS.personas.jefe.acceso,
      nombreDeRol('Jefe de taller'),
      TEXTOS.cliente.nombre,
      TEXTOS.unidades.A.identificador,
      TEXTOS.pantalla.firmante,
    ])
      expect(textos).toContain(t);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelCapitulo({
      ...TEXTOS,
      cliente: { ...TEXTOS.cliente, nombre: 'Cliente de prueba' },
    });
    expect(mutado.filter(malo)).toEqual(['Cliente de prueba']);
  });

  it('el total del presupuesto: la mano de obra y dos refacciones a precio de lista, al centavo', () => {
    expect(totalDelPresupuesto()).toBe(850 + 2 * 1450);
    expect(
      totalDelPresupuesto({
        ...TEXTOS,
        servicio: { ...TEXTOS.servicio, precio: 0.1 },
        refaccion: { ...TEXTOS.refaccion, precio: 0.2, cantidad: 2 },
      }),
    ).toBe(0.5);
    expect(centavosDe('$3,750.00')).toBe(375000);
    expect(centavosDe('tres')).toBeNull();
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual taller: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const ROLES_DE_ORIGEN = ['Asesor de servicio', 'Jefe de taller', 'Mecánico', 'Almacenista'];
const PERMISOS_POR_TOKEN = {
  'token-asesor1': PERMISOS.asesor,
  'token-jefetaller1': PERMISOS.jefe,
  'token-mecanico1': PERMISOS.mecanico,
  'token-almacenista1': PERMISOS.almacenista,
};

function apiDeMentira({
  sinPermiso = null,
  bahiaSigueActiva = false,
  sinPresentar = false,
  pideAutorizacion = true,
} = {}) {
  let n = 0;
  const id = (p = 'id') => `${p}-${++n}`;
  const llamadas = [];
  const usuarios = new Map();
  const tecnicos = [];
  const bahias = [];
  const listas = [];
  const ordenes = new Map();
  const creditos = new Map();
  let existencia = 0;
  let pidio = false;
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino] = ruta.split('?');
    let m;
    if (metodo === 'GET' && camino === '/core/roles')
      return [
        200,
        {
          datos: ROLES_DE_ORIGEN.map((nombre) => ({
            id: `rol-${nombre}`,
            nombre,
            esSemilla: true,
          })),
        },
      ];
    if (metodo === 'POST' && /^\/core\/roles\/[^/]+\/copiar$/.test(camino))
      return [201, { id: id('copia'), nombre: cuerpo.nombre }];
    if (metodo === 'POST' && camino === '/core/usuarios') {
      const u = { id: id('usuario'), nombre: cuerpo.nombre, contrasenaTemporal: 'temporal' };
      usuarios.set(u.id, u);
      return [201, u];
    }
    if (metodo === 'POST' && /^\/core\/usuarios\/[^/]+\/asignaciones$/.test(camino))
      return [201, {}];
    if (metodo === 'POST' && camino === '/core/sesiones/contrasena') return [204, null];
    if (metodo === 'GET' && camino === '/core/sesiones/permisos')
      return [
        200,
        {
          permisos: (PERMISOS_POR_TOKEN[token] ?? [])
            .filter((p) => p !== sinPermiso)
            .map((permiso) => ({ permiso, limite: null })),
        },
      ];
    if (metodo === 'PUT' && camino.startsWith('/core/parametros/')) return [200, cuerpo];
    if (metodo === 'POST' && camino === '/ter/terceros') return [201, { id: id('cliente') }];
    if ((m = /^\/fin\/creditos\/([^/]+)$/.exec(camino))) {
      if (metodo === 'PUT') creditos.set(m[1], cuerpo);
      return [200, creditos.get(m[1]) ?? null];
    }
    if (metodo === 'POST' && camino === '/ter/tipos-unidad') return [201, { id: id('tipo') }];
    if (metodo === 'POST' && camino === '/ter/unidades') return [201, { id: id('unidad') }];
    if (metodo === 'POST' && camino === '/cat/conceptos') return [201, { id: id('concepto') }];
    if (metodo === 'POST' && camino === '/cat/precios') return [201, {}];
    if (metodo === 'POST' && camino === '/inv/movimientos') {
      existencia += cuerpo.cantidad;
      return [201, {}];
    }
    if (metodo === 'GET' && camino === '/inv/saldos') return [200, { datos: [{ existencia }] }];
    if (camino === '/tal/tecnicos') {
      if (metodo === 'GET') return [200, { datos: tecnicos }];
      const x = {
        id: id('tecnico'),
        usuario: { id: cuerpo.usuarioId, nombre: usuarios.get(cuerpo.usuarioId).nombre },
        activo: true,
        version: 1,
      };
      tecnicos.push(x);
      return [201, x];
    }
    if ((m = /^\/tal\/tecnicos\/([^/]+)$/.exec(camino))) {
      const x = tecnicos.find((y) => y.id === m[1]);
      if (cuerpo.version !== x.version) return [409, null];
      Object.assign(x, { activo: cuerpo.activo, version: x.version + 1 });
      return [200, x];
    }
    if (camino === '/tal/bahias') {
      if (metodo === 'GET') return [200, { datos: bahias }];
      const x = { id: id('bahia'), ...cuerpo, activa: true, version: 1 };
      bahias.push(x);
      return [201, x];
    }
    if ((m = /^\/tal\/bahias\/([^/]+)$/.exec(camino))) {
      const x = bahias.find((y) => y.id === m[1]);
      if (cuerpo.version !== x.version) return [409, null];
      if (!bahiaSigueActiva) Object.assign(x, { activa: cuerpo.activa, version: x.version + 1 });
      return [200, x];
    }
    if (camino === '/tal/listas-verificacion') {
      if (metodo === 'GET') return [200, { datos: listas }];
      const x = { id: id('lista'), ...cuerpo, version: 1 };
      listas.push(x);
      return [201, x];
    }
    if (metodo === 'GET' && /^\/tal\/unidades\/[^/]+\/expediente$/.test(camino))
      return [200, { ordenes: { total: 0, datos: [] }, garantias: [], recomendaciones: [] }];
    if (metodo === 'POST' && camino === '/tal/ordenes') {
      const x = {
        id: cuerpo.ordenId,
        folio: `OS-${String(ordenes.size + 1).padStart(4, '0')}`,
        estado: 'recibida',
        acciones: ['cancelar', 'crearPresupuesto'],
        version: 1,
      };
      ordenes.set(x.id, x);
      return [201, x];
    }
    if ((m = /^\/tal\/ordenes\/([^/]+)(\/.*)?$/.exec(camino))) {
      const o = ordenes.get(m[1]);
      const resto = m[2] ?? '';
      if (metodo === 'GET' && !resto) return [200, o];
      if (resto === '/recepcion/aceptacion') {
        o.version++;
        return [200, o];
      }
      if (resto === '/presupuestos') return [201, { version: 1 }];
      if (resto === '/lineas') return [201, { total: TEXTOS.refaccion.precio }];
      if (resto === '/presupuestos/1/enviar') {
        if (pideAutorizacion && !pidio) {
          pidio = true;
          return [428, { solicitudId: 'sol-1' }];
        }
        if (!sinPresentar) o.estado = 'presupuestada';
        return [200, o];
      }
    }
    if (metodo === 'POST' && camino === '/core/autorizaciones/sol-1/aprobar') return [200, {}];
    return [500, { ruta }];
  };
  const c = {
    async llamar(metodo, ruta, { cuerpo, token, clave } = {}) {
      llamadas.push({ metodo, ruta, cuerpo, token, clave });
      const [e, b] = responder(metodo, ruta, cuerpo, token);
      return { estado: e, cuerpo: b, texto: JSON.stringify(b) };
    },
    async exigir(esperados, metodo, ruta, opciones) {
      const r = await this.llamar(metodo, ruta, opciones);
      if (!esperados.includes(r.estado)) throw new Error(`${metodo} ${ruta} -> ${r.estado}`);
      return r.cuerpo;
    },
    async iniciarSesion(acceso) {
      llamadas.push({ metodo: 'POST', ruta: '/core/sesiones', cuerpo: { acceso } });
      return { token: `token-${acceso}` };
    },
  };
  return { c, llamadas, tecnicos, bahias, listas, ordenes, creditos };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
const siembraComun = () => ({
  admin: 'token-admin',
  empresaId: 'empresa-1',
  almacenId: 'almacen-principal',
  listaId: 'lista-mostrador',
  ivaId: 'iva-16',
  unidades: { PZA: 'unidad-pza' },
  motivos: { ENT: 'motivo-ent' },
  usuarios: {
    almacenista1: { acceso: 'almacenista1', contrasena: 'x5', nombre: 'Lucía Benítez Mora' },
  },
});
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};
let ids = 0;
const idsDePrueba = () => `00000000-0000-7000-8000-${String(++ids).padStart(12, '0')}`;
const prepararCon = (api) => preparar(api.c, siembraComun(), { estado: ENTORNO, ids: idsDePrueba });

describe('preparar', () => {
  it('se niega fuera del entorno desechable sin llamar a la API', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(api.c, siembraComun(), {
        estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
  });

  it('siembra personas, cliente con crédito, unidades, piezas, técnicos, bahías, órdenes y listas, y lo comprueba por la API', async () => {
    const api = apiDeMentira();
    const x = await prepararCon(api);
    expect(verificarEstados(x.estados)).toEqual([]);
    // Las tres copias de rol con su nombre propio y las cuatro personas del taller.
    const copias = api.llamadas.filter((l) => /\/copiar$/.test(l.ruta)).map((l) => l.cuerpo.nombre);
    expect(copias).toEqual([
      'Asesor de servicio de Sucursal Centro',
      'Jefe de taller de Sucursal Centro',
      'Mecánico de Sucursal Centro',
    ]);
    expect(x.personas.asesor).toMatchObject({
      acceso: 'asesor1',
      nombre: TEXTOS.personas.asesor.nombre,
    });
    expect(x.personas.jefe.acceso).toBe('jefetaller1');
    expect(x.personas.mecanico.acceso).toBe('mecanico1');
    expect(x.personas.almacenista.acceso).toBe('almacenista1');
    // Técnicos y bahías: el segundo mecánico y la bahía de lavado, inactivos.
    expect(api.tecnicos.map((t) => [t.usuario.nombre, t.activo])).toEqual([
      [TEXTOS.personas.mecanico.nombre, true],
      [TEXTOS.personas.mecanicoInactivo.nombre, false],
    ]);
    expect(api.bahias.map((b) => [b.codigo, b.activa])).toEqual([
      ['B1', true],
      ['B2', true],
      ['B3', false],
    ]);
    // Las órdenes B y C se abren antes de las listas (no piden respuestas) y C queda presentada tras su autorización.
    const rutas = api.llamadas.map((l) => `${l.metodo} ${l.ruta}`);
    const ultimaOrden = rutas.findLastIndex((r) => r.startsWith('POST /tal/ordenes'));
    const primeraLista = rutas.indexOf('POST /tal/listas-verificacion');
    expect(ultimaOrden).toBeGreaterThan(0);
    expect(primeraLista).toBeGreaterThan(ultimaOrden);
    expect(rutas).toContain('POST /core/autorizaciones/sol-1/aprobar');
    expect(x.ordenes.B.folio).toBe('OS-0001');
    expect(x.ordenes.C.folio).toBe('OS-0002');
    expect(api.ordenes.get(x.ordenes.C.id).estado).toBe('presupuestada');
    // Las listas son del tipo de la unidad del capítulo, sin la respuesta que escribe el guion.
    expect(api.listas.map((l) => [l.nombre, l.momento, l.tipoUnidadId])).toEqual([
      [TEXTOS.listas.ingreso.nombre, 'ingreso', api.listas[0].tipoUnidadId],
      [TEXTOS.listas.calidad.nombre, 'calidad', api.listas[0].tipoUnidadId],
    ]);
    expect(api.listas[0].puntos.every((p) => !('respuesta' in p))).toBe(true);
    // El cliente con su crédito y la garantía propuesta.
    expect([...api.creditos.values()]).toEqual([TEXTOS.cliente.credito]);
    expect(
      api.llamadas
        .filter((l) => l.ruta.startsWith('/core/parametros/'))
        .map((l) => [l.ruta, l.cuerpo.valor]),
    ).toEqual([
      ['/core/parametros/tal.presupuesto_vigencia_dias', '15'],
      ['/core/parametros/tal.garantia_mano_obra_dias', '90'],
      ['/core/parametros/tal.garantia_refaccion_dias', '30'],
    ]);
    // Lo que el guion escribe y lee.
    expect(x.listas.ingreso.puntos[0].etiqueta).toBe('Luces delanteras y traseras (obligatorio)');
    expect(x.listas.ingreso.puntos[2].etiqueta).toBe('Nivel de aceite del motor');
    expect(x.bahia).toEqual({ codigo: 'B1', nombre: 'Bahía uno', etiqueta: 'B1 · Bahía uno' });
    expect(x.totales.presupuesto).toBe(3750);
    expect(x.unidades.A.identificador).toBe('ECO-501');
    expect(x.tokenTerminal).toBe(ENTORNO.tokenTerminal);
    // Nada se fotografía ni se cobra por la API: sin turnos, sin cobros, sin cierres.
    expect(rutas.some((r) => /\/pos\/|\/cerrar|\/entrega/.test(r))).toBe(false);
  });

  it.each([
    [
      'al mecánico le falta un permiso',
      { sinPermiso: 'tal.actividad.registrar' },
      /mecanico: le falta tal.actividad.registrar/,
    ],
    ['la bahía de lavado sigue activa', { bahiaSigueActiva: true }, /bahía B3: activa true/],
    ['la orden C no quedó presentada', { sinPresentar: true }, /orden C: estado recibida/],
  ])('falla si %s (AC-1328-3)', async (_q, opciones, error) => {
    await expect(prepararCon(apiDeMentira(opciones))).rejects.toThrow(error);
  });

  it('sin el almacenista de la siembra común no llama a la API', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(api.c, { ...siembraComun(), usuarios: {} }, { estado: ENTORNO }),
    ).rejects.toThrow(/almacenista1/);
    expect(api.llamadas).toEqual([]);
  });
});

describe('verificarEstados', () => {
  const lista = (l) => ({
    ...l,
    activa: true,
    puntos: l.puntos.map((p) => ({ ...p, activo: true })),
  });
  const bueno = () => ({
    permisos: Object.fromEntries(
      Object.entries(PERMISOS).map(([q, ps]) => [q, ps.map((permiso) => ({ permiso }))]),
    ),
    tecnicos: {
      datos: [
        { usuario: { nombre: TEXTOS.personas.mecanico.nombre }, activo: true },
        { usuario: { nombre: TEXTOS.personas.mecanicoInactivo.nombre }, activo: false },
      ],
    },
    bahias: { datos: TEXTOS.bahias.map((b) => ({ codigo: b.codigo, activa: b.activa })) },
    listas: { datos: [lista(TEXTOS.listas.ingreso), lista(TEXTOS.listas.calidad)] },
    expedienteA: { ordenes: { total: 0, datos: [] } },
    ordenB: { estado: 'recibida', acciones: ['cancelar'] },
    ordenC: { estado: 'presupuestada', acciones: [] },
    existencia: 6,
    credito: { limite: 60000 },
  });
  it('sin problemas cuando todo está', () => expect(verificarEstados(bueno())).toEqual([]));
  it.each([
    ['jefe: le falta tal.calidad.liberar', (l) => (l.permisos.jefe = l.permisos.jefe.slice(0, 1))],
    ['técnico Iván Cordero Benítez: activo true', (l) => (l.tecnicos.datos[1].activo = true)],
    ['bahía B1: activa undefined', (l) => l.bahias.datos.shift()],
    ['lista «Revisión de salida del taller»: 0', (l) => l.listas.datos.pop()],
    ['le faltan Golpes o raspones a la vista', (l) => (l.listas.datos[0].puntos[3].activo = false)],
    ['unidad ECO-501: ya tiene 1 orden', (l) => (l.expedienteA.ordenes.total = 1)],
    ['orden B: no admite cancelar', (l) => (l.ordenB.acciones = [])],
    ['orden C: estado recibida', (l) => (l.ordenC.estado = 'recibida')],
    ['existencia 1', (l) => (l.existencia = 1)],
    ['crédito del cliente: límite undefined', (l) => (l.credito = null)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
});

describe('las comprobaciones por la API del guion (funciones puras)', () => {
  it('renglones lee páginas, listas de la orden y arreglos', () => {
    expect(renglones({ datos: [1] })).toEqual([1]);
    expect(renglones({ elementos: [2] })).toEqual([2]);
    expect(renglones([3])).toEqual([3]);
    expect(renglones(null)).toEqual([]);
  });
  it('unidad libre y lista vigente', () => {
    expect(problemasDeUnidadLibre({ ordenes: { total: 0 } }, 'U')).toEqual([]);
    expect(problemasDeUnidadLibre({ ordenes: { total: 2 } }, 'U')).toEqual([
      'unidad U: ya tiene 2 orden(es)',
    ]);
    expect(problemasDeUnidadLibre(null, 'U')[0]).toMatch(/no se leyó/);
    const l = { nombre: 'L', momento: 'ingreso', puntos: [{ texto: 'a' }, { texto: 'b' }] };
    const leida = { ...l, activa: true, puntos: [{ texto: 'a' }, { texto: 'b' }] };
    expect(problemasDeLaLista({ datos: [leida] }, l)).toEqual([]);
    expect(problemasDeLaLista({ datos: [{ ...leida, activa: false }] }, l)).toEqual([
      'lista «L»: no está activa',
    ]);
    expect(problemasDeLaLista({ datos: [leida, leida] }, l)[0]).toMatch(/2 \(se esperaba 1\)/);
    expect(problemasDeLaLista({ datos: [{ ...leida, momento: 'calidad' }] }, l)[0]).toMatch(/: 0/);
  });
  it('la recepción: sin aceptar mientras se firma y aceptada después', () => {
    const o = {
      estado: 'recibida',
      sinAceptacion: true,
      unidad: { identificador: 'U' },
      motivoIngreso: 'M',
    };
    expect(problemasSinAceptar(o, { identificador: 'U' })).toEqual([]);
    expect(problemasSinAceptar({ ...o, sinAceptacion: false }, { identificador: 'U' })).toEqual([
      'orden recién abierta: ya tiene aceptación',
    ]);
    expect(problemasSinAceptar(null, { identificador: 'U' })).toEqual([
      'orden recién abierta: no está',
    ]);
    const a = { ...o, sinAceptacion: false };
    expect(
      problemasDeLaRecepcion(a, { aceptacionNombre: 'F' }, { firmante: 'F', motivo: 'M' }),
    ).toEqual([]);
    expect(problemasDeLaRecepcion(o, {}, { firmante: 'F', motivo: 'X' })).toHaveLength(3);
  });
  it('diagnóstico, borrador y presentado', () => {
    const h = [{ descripcion: 'R', clase: 'recomendacion', estado: 'abierto' }];
    expect(
      problemasDelDiagnostico(
        { estado: 'enDiagnostico' },
        { elementos: h },
        { recomendacion: 'R' },
      ),
    ).toEqual([]);
    expect(
      problemasDelDiagnostico(
        { estado: 'enDiagnostico' },
        { elementos: [{ ...h[0], clase: 'necesario' }] },
        { recomendacion: 'R' },
      ),
    ).toHaveLength(1);
    expect(
      problemasDelDiagnostico({ estado: 'recibida' }, { elementos: [] }, { recomendacion: 'R' }),
    ).toHaveLength(2);
    expect(
      problemasDelBorrador({ lineas: [1, 2], total: 3750 }, { lineas: 2, total: 3750 }),
    ).toEqual([]);
    expect(
      problemasDelBorrador({ lineas: [1, 2], total: 3749.99 }, { lineas: 2, total: 3750 }),
    ).toHaveLength(1);
    expect(problemasDelBorrador(null, { lineas: 2, total: 1 })).toEqual([
      'presupuesto: no se leyó',
    ]);
    expect(problemasDelPresentado({ estado: 'presupuestada' })).toEqual([]);
    expect(problemasDelPresentado({ estado: 'enDiagnostico' })).toHaveLength(1);
  });
  it('asignación, refacción y trabajo en curso', () => {
    const act = { elementos: [{ estado: 'pendiente', tecnico: { nombre: 'T' } }] };
    expect(problemasDeLaAsignacion({ estado: 'autorizada' }, act, { tecnico: 'T' })).toEqual([]);
    expect(
      problemasDeLaAsignacion({ estado: 'autorizada' }, act, { tecnico: 'Otro' }),
    ).toHaveLength(1);
    expect(
      problemasDeLaAsignacion({ estado: 'recibida' }, { elementos: [] }, { tecnico: 'T' }),
    ).toHaveLength(2);
    const lineas = { elementos: [{ codigo: 'R', autorizada: 2, consumida: 0 }] };
    expect(problemasDeLaRefaccion(lineas, { codigo: 'R', cantidad: 2, consumida: 0 })).toEqual([]);
    expect(problemasDeLaRefaccion(lineas, { codigo: 'R', cantidad: 2, consumida: 2 })).toHaveLength(
      1,
    );
    expect(problemasDeLaRefaccion(lineas, { codigo: 'X', cantidad: 2, consumida: 0 })).toEqual([
      'refacción X: no está en la orden',
    ]);
    expect(problemasDelTrabajoEnCurso({ elementos: [{ estado: 'enCurso' }] })).toEqual([]);
    expect(problemasDelTrabajoEnCurso({ elementos: [{ estado: 'pausada' }] })).toHaveLength(1);
  });
  it('calidad, cierre y reingreso', () => {
    expect(problemasDeLaCalidad({ estado: 'enControlCalidad' }, { elementos: [] })).toEqual([]);
    expect(
      problemasDeLaCalidad({ estado: 'enProceso' }, { elementos: [{ ronda: 1 }] }),
    ).toHaveLength(2);
    const o = { estado: 'enControlCalidad', acciones: ['cerrar'] };
    const rondas = {
      elementos: [
        { ronda: 2, resultado: 'pasa' },
        { ronda: 1, resultado: 'regresa' },
      ],
    };
    expect(problemasDelCierre(o, rondas)).toEqual([]);
    expect(
      problemasDelCierre(
        { ...o, acciones: [] },
        { elementos: [{ ronda: 1, resultado: 'regresa' }] },
      ),
    ).toHaveLength(2);
    const lineas = { elementos: [{ codigo: 'R', autorizada: 2, consumida: 2 }] };
    expect(
      problemasDelReingreso({ estado: 'listaEntrega' }, lineas, { codigo: 'R', cantidad: 2 }),
    ).toEqual([]);
    expect(
      problemasDelReingreso({ estado: 'entregada' }, lineas, { codigo: 'R', cantidad: 2 }),
    ).toEqual(['reingreso: estado entregada']);
  });
  it('tablero, órdenes, cancelación, técnicos y bahías', () => {
    const tablero = {
      columnas: [
        { estado: 'recibida', tarjetas: [{ folio: 'B' }] },
        { estado: 'listaEntrega', tarjetas: [{ folio: 'A' }] },
      ],
    };
    expect(problemasDelTablero(tablero, { A: 'listaEntrega', B: 'recibida' })).toEqual([]);
    expect(problemasDelTablero(tablero, { A: 'recibida', C: 'presupuestada' })).toEqual([
      'tablero: A en listaEntrega (no recibida)',
      'tablero: C en ninguna (no presupuestada)',
    ]);
    expect(problemasDeLasOrdenes({ datos: [{ folio: 'A' }] }, ['A', 'B'])).toEqual([
      'órdenes: falta B',
    ]);
    expect(problemasDeLaCancelacion({ estado: 'recibida', acciones: ['cancelar'] })).toEqual([]);
    expect(problemasDeLaCancelacion({ estado: 'enProceso', acciones: [] })).toHaveLength(2);
    const t = { datos: [{ usuario: { nombre: 'T' }, activo: true }] };
    const b = { datos: [{ codigo: 'B1', activa: false }] };
    expect(
      problemasDeTecnicosYBahias(t, b, { tecnicos: { T: true }, bahias: { B1: false } }),
    ).toEqual([]);
    expect(
      problemasDeTecnicosYBahias(t, b, { tecnicos: { T: false }, bahias: { B1: true } }),
    ).toHaveLength(2);
  });
  it('entrega y expediente', () => {
    const previa = { condicionPago: 'credito', lineasConGarantia: ['l1'] };
    expect(problemasDeLaEntrega({ estado: 'listaEntrega' }, previa)).toEqual([]);
    expect(
      problemasDeLaEntrega(
        { estado: 'listaEntrega' },
        { condicionPago: 'conSaldo', lineasConGarantia: [] },
      ),
    ).toHaveLength(2);
    const e = {
      garantias: [{ activa: true }],
      recomendaciones: [{ descripcion: 'R' }],
      ordenes: { datos: [{ folio: 'A', estado: 'entregada' }] },
    };
    expect(problemasDelExpediente(e, { folio: 'A', recomendacion: 'R' })).toEqual([]);
    expect(
      problemasDelExpediente(
        { ...e, garantias: [], recomendaciones: [] },
        { folio: 'X', recomendacion: 'R' },
      ),
    ).toHaveLength(3);
    expect(problemasDelExpediente(null, { folio: 'A', recomendacion: 'R' })).toEqual([
      'expediente: no se leyó',
    ]);
  });
  it('la dirección de la ficha da el id de la orden y el lector renueva la sesión a los 10 minutos', async () => {
    expect(ordenDeLaDireccion('http://127.0.0.1:4200/taller/ordenes/abc-123')).toBe('abc-123');
    let ahora = 0;
    const api = {
      sesion: vi.fn(async () => `tk-${ahora}`),
      exigir: vi.fn(async (_e, _m, ruta, o) => ({ ruta, token: o.token })),
    };
    const leer = lectorDe(api, { acceso: 'jefetaller1' }, () => ahora);
    expect(await leer('/a')).toEqual({ ruta: '/a', token: 'tk-0' });
    ahora = 9 * 60_000;
    expect((await leer('/b')).token).toBe('tk-0');
    ahora = 11 * 60_000;
    expect((await leer('/c')).token).toBe(`tk-${11 * 60_000}`);
    expect(api.sesion).toHaveBeenCalledTimes(2);
  });
  it('el trazo de la firma va de izquierda a derecha dentro del lienzo', () => {
    expect(TRAZO.length).toBeGreaterThan(4);
    for (const [x, y] of TRAZO) {
      expect(x > 0 && x < 1 && y > 0 && y < 1).toBe(true);
    }
    expect(TRAZO.map(([x]) => x)).toEqual([...TRAZO.map(([x]) => x)].sort((a, b) => a - b));
  });
});

// ——— El guion, con una página y una API de mentira ———

const CADENA = new Set([
  'locator',
  'getByRole',
  'getByLabel',
  'getByText',
  'filter',
  'first',
  'last',
  'nth',
]);
/** Una página (y sus localizadores) que acepta toda la cadena de Playwright que usa el guion y no hace nada. */
function paginaDeMentira(direccion) {
  const raton = { move: async () => {}, down: async () => {}, up: async () => {} };
  const propios = {
    url: () => direccion,
    mouse: raton,
    waitForURL: async () => {},
    waitForTimeout: async () => {},
  };
  const l = new Proxy(
    {},
    {
      get(_o, k) {
        if (k === 'then') return undefined;
        if (k in propios) return propios[k];
        if (CADENA.has(k)) return () => l;
        if (k === 'count') return async () => 0;
        if (k === 'boundingBox') return async () => ({ x: 10, y: 10, width: 400, height: 160 });
        if (k === 'evaluate') return async () => 1; // el lienzo tiene tinta
        return async () => {};
      },
    },
  );
  return l;
}

const FOLIO_A = 'OS-0003';
async function siembraDelGuion(opciones) {
  const extra = await prepararCon(apiDeMentira(opciones));
  return { ...extra, api: ENTORNO.api };
}

/**
 * La API del jefe que lee el guion. Lo que responde de la orden A depende de cuántas capturas van (`tomadas`): el guion las
 * toma en `ORDEN_DEL_GUION` y la orden avanza entre una y otra.
 */
function apiDelGuion(
  s,
  {
    recepcionSinAceptar = false,
    sinRecomendacion = false,
    nuncaEnCurso = false,
    sinGarantias = false,
  } = {},
) {
  const llamadas = [];
  const X = s.textos;
  const n = () => tomadas.length;
  const estadoDeA = (i) =>
    i <= 3
      ? 'recibida'
      : i <= 5
        ? 'enDiagnostico'
        : i === 6
          ? 'presupuestada'
          : i <= 9
            ? 'autorizada'
            : i === 10
              ? 'enProceso'
              : i <= 12
                ? 'enControlCalidad'
                : i <= 19
                  ? 'listaEntrega'
                  : 'entregada';
  const ordenA = () => ({
    id: 'orden-a',
    folio: FOLIO_A,
    estado: estadoDeA(n()),
    sinAceptacion: n() < 3 || recepcionSinAceptar,
    motivoIngreso: X.motivo,
    unidad: { identificador: s.unidades.A.identificador },
    acciones: n() === 12 ? ['cerrar'] : [],
  });
  const listas = {
    datos: [s.listas.ingreso, s.listas.calidad].map((l) => ({ ...l, activa: true })),
  };
  const responder = (ruta) => {
    const [camino] = ruta.split('?');
    if (camino === `/tal/unidades/${s.unidades.A.id}/expediente`)
      return n() === 0
        ? { ordenes: { total: 0, datos: [] } }
        : {
            garantias: sinGarantias ? [] : [{ activa: true }],
            recomendaciones: [{ descripcion: X.recomendacion.descripcion }],
            ordenes: {
              total: 1,
              datos: [{ id: 'orden-a', folio: FOLIO_A, estado: estadoDeA(n()) }],
            },
          };
    if (camino === '/tal/listas-verificacion') return listas;
    if (camino === '/tal/ordenes' && ruta.includes('abiertas=true'))
      return { datos: [FOLIO_A, s.ordenes.B.folio, s.ordenes.C.folio].map((folio) => ({ folio })) };
    if (camino === '/tal/ordenes/orden-a') return ordenA();
    if (camino === '/tal/ordenes/orden-a/recepcion') return { aceptacionNombre: X.firmante };
    if (camino === '/tal/ordenes/orden-a/hallazgos')
      return {
        elementos: sinRecomendacion
          ? []
          : [
              {
                descripcion: X.recomendacion.descripcion,
                clase: 'recomendacion',
                estado: 'abierto',
              },
            ],
      };
    if (camino === '/tal/ordenes/orden-a/presupuestos/1')
      return { lineas: [{}, {}], total: s.totales.presupuesto };
    if (camino === '/tal/ordenes/orden-a/actividades')
      return {
        elementos: [
          {
            estado: n() >= 10 && !nuncaEnCurso ? 'enCurso' : 'pendiente',
            tecnico: { nombre: s.tecnicos.activo },
          },
        ],
      };
    if (camino === '/tal/ordenes/orden-a/lineas')
      return {
        elementos: [
          {
            codigo: s.refaccion.codigo,
            autorizada: s.refaccion.cantidad,
            consumida: n() >= 10 ? s.refaccion.cantidad : 0,
          },
        ],
      };
    if (camino === '/tal/ordenes/orden-a/calidad')
      return { elementos: n() >= 12 ? [{ ronda: 1, resultado: 'pasa' }] : [] };
    if (camino === '/tal/ordenes/orden-a/entrega')
      return { condicionPago: 'credito', lineasConGarantia: ['linea-1'] };
    if (camino === '/tal/tablero')
      return {
        columnas: [
          { estado: 'recibida', tarjetas: [{ folio: s.ordenes.B.folio }] },
          { estado: 'presupuestada', tarjetas: [{ folio: s.ordenes.C.folio }] },
          { estado: 'listaEntrega', tarjetas: [{ folio: FOLIO_A }] },
        ],
      };
    if (camino === `/tal/ordenes/${s.ordenes.B.id}`)
      return { estado: 'recibida', acciones: ['cancelar'] };
    if (camino === '/tal/tecnicos')
      return {
        datos: Object.entries(s.esperado.tecnicos).map(([nombre, activo]) => ({
          usuario: { nombre },
          activo,
        })),
      };
    if (camino === '/tal/bahias')
      return {
        datos: Object.entries(s.esperado.bahias).map(([codigo, activa]) => ({ codigo, activa })),
      };
    throw new Error(`ruta inesperada ${ruta}`);
  };
  return {
    llamadas,
    sesion: vi.fn(async (u) => `token-api-${u.acceso}`),
    exigir: vi.fn(async (_esperados, metodo, ruta, o) => {
      llamadas.push({ metodo, ruta, token: o?.token, tomadas: tomadas.length });
      return responder(ruta);
    }),
  };
}
const libDeMentira = () => ({
  entrar: vi.fn(async () => ({
    p: paginaDeMentira('http://127.0.0.1:4200/taller/ordenes/orden-a'),
  })),
  irA: vi.fn(async () => {}),
  paso: async (_n, f) => f(),
});

describe('el guion', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma las 21, con su carpeta, ruta y el perfil de escritorio, y anota cada estado comprobado', async () => {
    const s = await siembraDelGuion();
    const datos = {};
    await recorrerTaller({
      navegador: {},
      siembra: s,
      datos,
      lib: libDeMentira(),
      api: apiDelGuion(s),
    });
    expect(datos.capturadas).toEqual([...ORDEN_DEL_GUION]);
    expect(tomadas).toHaveLength(21);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: 'taller',
      });
    }
    expect(Object.keys(datos.estados).sort()).toEqual([...ESTADOS_DEL_GUION].sort());
    expect(Object.values(datos.estados).flat()).toEqual([]);
    expect(datos.ordenes.A).toEqual({ id: 'orden-a', folio: FOLIO_A });
  });

  it('comprueba por la API justo antes de cada captura de estado, solo leyendo y con la sesión del jefe', async () => {
    const s = await siembraDelGuion();
    const api = apiDelGuion(s);
    await recorrerTaller({ navegador: {}, siembra: s, datos: {}, lib: libDeMentira(), api });
    const antesDe = (ruta) =>
      api.llamadas.filter((l) => l.ruta.startsWith(ruta)).map((l) => l.tomadas);
    // Capturas ya tomadas cuando se lee cada estado (el índice, en ORDEN_DEL_GUION, de la que sigue).
    const indice = (n) => ORDEN_DEL_GUION.indexOf(n);
    expect(antesDe(`/tal/unidades/${s.unidades.A.id}/expediente`)).toEqual([
      indice('01-recibir-unidad-cliente'),
      indice('03-recibir-unidad-firma'),
      indice('18-expediente'),
    ]);
    expect(antesDe('/tal/ordenes/orden-a/recepcion')).toEqual([indice('21-orden-recepcion')]);
    expect(antesDe('/tal/ordenes/orden-a/hallazgos')).toEqual([indice('04-orden-diagnostico')]);
    expect(antesDe('/tal/ordenes/orden-a/presupuestos/1')).toEqual([
      indice('05-orden-presupuesto'),
    ]);
    expect(antesDe('/tal/ordenes/orden-a/lineas')).toEqual([
      indice('09-orden-trabajo-refacciones'),
      indice('10-surtido'),
      indice('15-reingreso'),
    ]);
    expect(antesDe('/tal/ordenes/orden-a/calidad')).toEqual([
      indice('11-control-de-calidad'),
      indice('12-cierre'),
    ]);
    expect(antesDe('/tal/tablero')).toEqual([indice('16-tablero')]);
    expect(antesDe(`/tal/ordenes/${s.ordenes.B.id}`)).toEqual([indice('14-cancelar-orden')]);
    expect(antesDe('/tal/ordenes/orden-a/entrega')).toEqual([indice('13-entrega')]);
    expect(api.llamadas.every((l) => l.metodo === 'GET')).toBe(true);
    expect(api.sesion.mock.calls.map(([u]) => u.acceso)).toEqual(['jefetaller1']);
    expect(new Set(api.llamadas.map((l) => l.token))).toEqual(new Set(['token-api-jefetaller1']));
  });

  it('se llega con clics: cuatro entradas y lo demás por el menú de Taller', async () => {
    const s = await siembraDelGuion();
    const lib = libDeMentira();
    await recorrerTaller({ navegador: {}, siembra: s, datos: {}, lib, api: apiDelGuion(s) });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['asesor', 'asesor1'],
      ['jefe', 'jefetaller1'],
      ['mecanico', 'mecanico1'],
      ['almacenista', 'almacenista1'],
    ]);
    const menu = lib.irA.mock.calls.map(([, a, b]) => `${a} > ${b}`);
    expect(new Set(menu)).toEqual(
      new Set([
        'Taller > Recibir unidad',
        'Taller > Órdenes',
        'Taller > Surtido',
        'Taller > Mis trabajos',
        'Taller > Tablero',
        'Taller > Técnicos y bahías',
        'Taller > Configuración',
      ]),
    );
  });

  it.each([
    [
      'con la recepción sin aceptar, no fotografía la orden en Recepción',
      { recepcionSinAceptar: true },
      /recepción aceptada/,
      '21-orden-recepcion',
    ],
    [
      'sin la recomendación guardada, no fotografía el diagnóstico',
      { sinRecomendacion: true },
      /diagnóstico con la recomendación/,
      '04-orden-diagnostico',
    ],
    [
      'sin el trabajo en curso, no fotografía Mis trabajos',
      { nuncaEnCurso: true },
      /trabajo en curso/,
      '08-mis-trabajos',
    ],
    [
      'sin garantías, no fotografía el expediente',
      { sinGarantias: true },
      /expediente con garantías/,
      '18-expediente',
    ],
  ])('%s', async (_q, opciones, error, captura) => {
    const s = await siembraDelGuion();
    await expect(
      recorrerTaller({
        navegador: {},
        siembra: s,
        datos: {},
        lib: libDeMentira(),
        api: apiDelGuion(s, opciones),
      }),
    ).rejects.toThrow(error);
    expect(tomadas).toHaveLength(ORDEN_DEL_GUION.indexOf(captura));
  });

  it('una captura que espera otra ficha no se toma, pero su paso sí se recorre', async () => {
    const s = await siembraDelGuion();
    const datos = {};
    await recorrerTaller({
      navegador: {},
      siembra: s,
      datos,
      lib: libDeMentira(),
      api: apiDelGuion(s),
      capturas: capturasHabilitadas({ esperan: { '18-expediente': 'espera otra ficha' } }),
    });
    expect(datos.capturadas).not.toContain('18-expediente');
    expect(datos.capturadas).toHaveLength(20);
    expect(datos.estados['expediente con garantías y la recomendación']).toEqual([]);
  });
});

describe('comprobar', () => {
  const capturasDe = (e, folio, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e, folio);
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  /** La API del administrador después del recorrido: la orden A entregada, su pieza consumida y la B recibida. */
  const apiFinal = (e, { sinEntregar = false, cancelada = false } = {}) => ({
    exigir: vi.fn(async (_es, _m, ruta) => {
      if (ruta === '/tal/ordenes/orden-a')
        return { estado: sinEntregar ? 'listaEntrega' : 'entregada' };
      if (ruta === '/tal/ordenes/orden-a/lineas')
        return { elementos: [{ codigo: e.refaccion.codigo, consumida: e.refaccion.cantidad }] };
      if (ruta === `/tal/ordenes/${e.ordenes.B.id}`)
        return { estado: cancelada ? 'cancelada' : 'recibida' };
      throw new Error(ruta);
    }),
  });
  const datosDelGuion = () => ({
    ordenes: { A: { id: 'orden-a', folio: FOLIO_A } },
    estados: Object.fromEntries(ESTADOS_DEL_GUION.map((x) => [x, []])),
  });
  const correr = async (capturas, e, { datos = datosDelGuion(), api = apiFinal(e) } = {}) => {
    const desde = resultados.length;
    await comprobar({
      c: api,
      s: { admin: 'token-admin' },
      v: { datos: { ...datos, capturas } },
      extra: e,
    });
    return resultados.slice(desde);
  };

  it('cada captura tiene lo que debe mostrar, sin huecos', async () => {
    const debe = textosEsperados(await siembraDelGuion(), FOLIO_A);
    expect(Object.keys(debe).sort()).toEqual(nombres(CAPTURAS).sort());
    for (const [n, textos] of Object.entries(debe)) {
      expect(textos.length, n).toBeGreaterThan(2);
      expect(textos.every(Boolean), n).toBe(true);
      expect(
        textos.some((t) => String(t).includes(MARCA_PROVISIONAL)),
        n,
      ).toBe(false);
    }
  });

  it('todo en verde con las capturas, los estados y lo que queda por la API', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(e, FOLIO_A), e);
    expect(r.filter((x) => !x.ok)).toEqual([]);
    expect(r.length).toBeGreaterThan(60);
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(e, FOLIO_A).slice(1), e);
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una captura trae la marca provisional del comprobante (AC-1328-4)', async () => {
    const e = await siembraDelGuion();
    const capturas = capturasDe(e, FOLIO_A);
    capturas[2] = {
      ...capturas[2],
      texto: `${capturas[2].texto}\n${MARCA_PROVISIONAL}\nComprobante de recepción`,
    };
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual taller · taller/03-recibir-unidad-firma: sin la marca provisional del comprobante',
    ]);
  });

  it('falla si una pantalla no muestra lo esperado, un estado no se comprobó, la A no se entregó o la B se canceló', async () => {
    const e = await siembraDelGuion();
    const capturas = capturasDe(e, FOLIO_A);
    capturas[0] = { ...capturas[0], texto: 'Recibir unidad' };
    const datos = datosDelGuion();
    delete datos.estados['trabajo en curso'];
    const r = await correr(capturas, e, {
      datos,
      api: apiFinal(e, { sinEntregar: true, cancelada: true }),
    });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual taller · taller/01-recibir-unidad-cliente: muestra lo que pide la ficha',
      'Manual taller: estado «trabajo en curso» comprobado por la API',
      'Manual taller: la orden A quedó entregada',
      'Manual taller: la orden B sigue recibida (la cancelación no se registró)',
    ]);
  });
});
