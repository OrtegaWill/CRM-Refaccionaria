// IT-1332: el capítulo de traspasos entre sucursales del recorrido `manual`. Corre en Node, sin navegador ni servidor: la API
// es de mentira, la página del guion también y `capturaManual` se reemplaza para anotar qué se capturó.
// AC-1332-1: la lista exacta de capturas (carpeta, nombre, ruta y texto alternativo del capítulo: 13) y que ningún dato
// sembrado, nombre de archivo ni texto alternativo lleva una palabra de la regla 1 (ni «de prueba»). Mutaciones que deben morir:
// quitar una captura de `CAPTURAS` (falla «es exactamente la lista de la ficha» y, en la corrida, «capturas tomadas») o dejar
// «de prueba» en un nombre sembrado (falla «ningún nombre… lleva palabras prohibidas»; la prueba lo demuestra con un texto
// mutado).
// AC-1332-3: cada estado se comprueba por la API antes de su captura (en `preparar` y en el guion); si no se alcanza, no se
// fotografía; lo que no se alcanza con una sola sucursal y sin central queda en `ESPERAN_FICHA` con su motivo.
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
  preparar,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-traspasos-red.mjs';
import { descubrirCapitulos, exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  ESPERAN_FICHA,
  ESTADOS_DEL_GUION,
  LISTAS,
  capturasHabilitadas,
  capturasPendientes,
  lectorDe,
  problemasDeListaVacia,
  problemasDeSucursalesRed,
  recorrerTraspasosRed,
  totalDe,
} from './navegador/manual-traspasos-red.mjs';

const tomadas = vi.hoisted(() => []);
vi.mock('./navegador/captura-manual.mjs', async (original) => ({
  ...(await original()),
  capturaManual: vi.fn(async (_p, o) => {
    tomadas.push(o);
    return o;
  }),
}));

const CARPETA = 'traspasos-entre-sucursales';
const MANUAL = fileURLToPath(new URL('../../../../docs/manual-usuario/', import.meta.url));

/** La lista de la ficha (la fija IT-1331 en su capítulo), tal cual y en su orden: archivo (sin `.png`) y ruta. */
const FICHA = [
  ['01-solicitudes-lista', '/existencias/solicitudes-red'],
  ['02-solicitud-nueva', '/existencias/solicitudes-red'],
  ['03-solicitud-recibida', '/existencias/solicitudes-red'],
  ['04-traspasos-lista', '/existencias/traspasos-red'],
  ['05-traspaso-nuevo', '/existencias/traspasos-red'],
  ['06-traspaso-detalle', '/existencias/traspasos-red'],
  ['07-hoja-de-envio', '/existencias/traspasos-red'],
  ['08-por-recibir-lista', '/existencias/recepcion-red'],
  ['09-recibir-traspaso', '/existencias/recepcion-red'],
  ['10-seguimiento-lista', '/existencias/cierre-red'],
  ['11-seguimiento-enviar', '/existencias/cierre-red'],
  ['12-seguimiento-cerrar', '/existencias/cierre-red'],
  ['13-existencia-otras-sucursales', '/existencias/existencia-red'],
];
/** Las que se alcanzan con una sola sucursal y sin central: las cuatro listas, vacías. */
const ALCANZABLES = [
  '01-solicitudes-lista',
  '04-traspasos-lista',
  '08-por-recibir-lista',
  '10-seguimiento-lista',
];
const nombres = (lista) => lista.map((x) => x.nombre);
const capitulo = () => {
  const dir = join(MANUAL, CARPETA);
  return readdirSync(dir)
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(dir, n), 'utf8'));
};

describe('la lista de capturas (AC-1332-1)', () => {
  it('es exactamente la lista de la ficha: carpeta, nombre y ruta, en orden', () => {
    expect(CAPTURAS.map((x) => [x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(13);
    expect(new Set(nombres(CAPTURAS)).size).toBe(13);
    expect(new Set(CAPTURAS.map((x) => x.carpeta))).toEqual(new Set([CARPETA]));
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('son exactamente las imágenes que cita el capítulo (ni falta ni sobra ninguna)', () => {
    const citadas = new Set();
    for (const md of capitulo())
      for (const m of md.matchAll(/imagenes\/([^)\s"']+)\.png/g)) citadas.add(m[1]);
    expect([...citadas].sort()).toEqual(nombres(CAPTURAS).sort());
  });

  it('el texto alternativo es el mismo con que el capítulo cita la imagen', () => {
    const todo = capitulo().join('\n');
    for (const x of CAPTURAS)
      expect(todo, x.nombre).toContain(`![${x.alt}](imagenes/${x.nombre}.png)`);
  });

  it('el capítulo está marcado «después» (sus rutas de varias sucursales son las de la regla 7)', () => {
    for (const md of capitulo()) expect(md.startsWith('<!-- capitulo: despues -->')).toBe(true);
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...Object.values(ESPERAN_FICHA),
      ...Object.values(textosEsperados()).flat(),
      ...textosDelCapitulo(),
    ];
    expect(textos.length).toBeGreaterThan(60);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // Este capítulo no siembra nada propio: no hay central ni otra sucursal que simular.
    expect(TEXTOS).toEqual({});
    expect(textosDelCapitulo()).toEqual(['TEXTOS']);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelCapitulo({ ...TEXTOS, sucursal: { nombre: 'Sucursal de prueba' } });
    expect(mutado.filter(malo)).toEqual(['Sucursal de prueba']);
  });

  it('el capítulo se descubre con el nombre que pide la ficha (`--capitulo traspasos-red`)', () => {
    expect(descubrirCapitulos()).toContain('traspasos-red');
  });
});

describe('lo que no se alcanza con una sola sucursal y sin central (AC-1332-3, paso 4)', () => {
  it('se toman solo las cuatro listas; las otras nueve esperan, cada una con su motivo', () => {
    expect(nombres(capturasHabilitadas())).toEqual(ALCANZABLES);
    const pendientes = capturasPendientes();
    expect(pendientes.map((x) => x.nombre)).toEqual(
      FICHA.map((x) => x[0]).filter((n) => !ALCANZABLES.includes(n)),
    );
    for (const x of pendientes) {
      expect(x.carpeta).toBe(CARPETA);
      expect(x.motivo.length, x.nombre).toBeGreaterThan(80);
    }
    // Cada motivo dice por qué: la otra sucursal que falta o el evento del central que la escribe.
    for (const n of [
      '03-solicitud-recibida',
      '09-recibir-traspaso',
      '13-existencia-otras-sucursales',
    ])
      expect(ESPERAN_FICHA[n], n).toMatch(/central/);
    for (const n of ['06-traspaso-detalle', '07-hoja-de-envio', '11-seguimiento-enviar'])
      expect(ESPERAN_FICHA[n], n).toMatch(/inv\.traspaso\.sucursal_no_valida/);
    for (const n of ['02-solicitud-nueva', '05-traspaso-nuevo'])
      expect(ESPERAN_FICHA[n], n).toMatch(/No hay otras sucursales\./);
  });

  it('una que se encienda (quitándola de ESPERAN_FICHA) entra a la lista', () => {
    const { '13-existencia-otras-sucursales': _quitada, ...resto } = ESPERAN_FICHA;
    expect(nombres(capturasHabilitadas({ esperan: resto }))).toContain(
      '13-existencia-otras-sucursales',
    );
    expect(capturasHabilitadas({ esperan: {} })).toHaveLength(13);
  });

  it('cada lista que se toma tiene su lectura de la API y su estado del guion', () => {
    expect(LISTAS.map((x) => x.captura)).toEqual(ALCANZABLES);
    expect(ESTADOS_DEL_GUION).toHaveLength(4);
    for (const x of LISTAS) {
      expect(x.api).toMatch(/^\/inv\/[a-z-]+\?.*pagina=1&tamano=1$/);
      expect(CAPTURAS.find((y) => y.nombre === x.captura).ruta).toBe(
        FICHA.find((y) => y[0] === x.captura)[1],
      );
    }
    expect(LISTAS.find((x) => x.captura === '04-traspasos-lista').api).toContain(
      'destino=sucursal',
    );
    expect(LISTAS.find((x) => x.captura === '01-solicitudes-lista').api).toContain(
      'direccion=enviadas',
    );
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(
      /^Manual traspasos-red: .*entorno desechable/,
    );
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const pagina = (n) => ({ datos: Array.from({ length: Math.min(n, 1) }, () => ({})), total: n });

function apiDeMentira({ sinPermiso = null, otraSucursal = false, filas = {} } = {}) {
  const llamadas = [];
  const responder = (metodo, ruta) => {
    const [camino, q = ''] = ruta.split('?');
    if (metodo !== 'GET') return [500, { ruta }];
    if (camino === '/core/sesiones/permisos')
      return [
        200,
        {
          permisos: PERMISOS.filter((p) => p !== sinPermiso).map((permiso) => ({
            permiso,
            limite: null,
          })),
        },
      ];
    if (camino === '/inv/sucursales-red')
      return [200, otraSucursal ? [{ id: 'sucursal-2', nombre: 'Sucursal Norte' }] : []];
    if (camino === '/inv/solicitudes-red')
      return [
        200,
        pagina(q.includes('recibidas') ? (filas.recibidas ?? 0) : (filas.enviadas ?? 0)),
      ];
    if (camino === '/inv/traspasos') return [200, pagina(filas.traspasos ?? 0)];
    if (camino === '/inv/traspasos-entrantes') return [200, pagina(filas.entrantes ?? 0)];
    return [500, { ruta }];
  };
  const c = {
    async llamar(metodo, ruta, { cuerpo, token, clave } = {}) {
      llamadas.push({ metodo, ruta, cuerpo, token, clave });
      const [e, b] = responder(metodo, ruta);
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
  return { c, llamadas };
}

const siembraComun = () => ({
  admin: 'token-admin',
  usuarios: {
    almacenista1: { acceso: 'almacenista1', contrasena: 'x5', nombre: 'Lucía Benítez Mora' },
  },
});
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};
const prepararCon = (api) => preparar(api.c, siembraComun(), { estado: ENTORNO });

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

  it('solo lee (con el almacenista), no siembra nada y lo comprueba por la API', async () => {
    const api = apiDeMentira();
    const x = await prepararCon(api);
    expect(verificarEstados(x.estados)).toEqual([]);
    expect(x.almacenista).toEqual({ acceso: 'almacenista1', contrasena: 'x5' });
    expect(x.tokenTerminal).toBe(ENTORNO.tokenTerminal);
    // Una sola escritura: el inicio de sesión del almacenista. Nada de POST, PUT ni DELETE a la API.
    const escrituras = api.llamadas.filter((l) => l.metodo !== 'GET');
    expect(escrituras).toEqual([
      { metodo: 'POST', ruta: '/core/sesiones', cuerpo: { acceso: 'almacenista1' } },
    ]);
    expect(new Set(api.llamadas.filter((l) => l.metodo === 'GET').map((l) => l.token))).toEqual(
      new Set(['token-almacenista1']),
    );
    const leidas = api.llamadas.map((l) => l.ruta.split('?')[0]);
    expect(leidas).toContain('/inv/sucursales-red');
    expect(leidas).toContain('/inv/traspasos-entrantes');
    // Ni sucursales nuevas ni el central: ninguna ruta de CORE fuera de la sesión y sus permisos.
    expect(leidas.filter((r) => r.startsWith('/core/'))).toEqual([
      '/core/sesiones',
      '/core/sesiones/permisos',
    ]);
  });

  it.each([
    [
      'al almacenista le falta un permiso',
      { sinPermiso: 'inv.traspaso.recibir' },
      /almacenista: le falta inv.traspaso.recibir/,
    ],
    ['hay otra sucursal (ESPERAN_FICHA se revisa)', { otraSucursal: true }, /otras sucursales: 1/],
    [
      'la lista de traspasos a sucursal no está vacía',
      { filas: { traspasos: 2 } },
      /traspasos a sucursal: 2 fila/,
    ],
    ['hay un traspaso por recibir', { filas: { entrantes: 1 } }, /traspasos por recibir: 1 fila/],
    ['hay una solicitud recibida', { filas: { recibidas: 1 } }, /solicitudes recibidas: 1 fila/],
  ])('falla si %s (AC-1332-3)', async (_q, opciones, error) => {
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

describe('las comprobaciones por la API (funciones puras)', () => {
  it('el total de una página, una lista vacía y ninguna otra sucursal', () => {
    expect(totalDe({ datos: [], total: 0 })).toBe(0);
    expect(totalDe({ datos: [{}, {}] })).toBe(2);
    expect(totalDe(null)).toBeNull();
    expect(problemasDeListaVacia('x', { datos: [], total: 0 })).toEqual([]);
    expect(problemasDeListaVacia('x', { datos: [{}], total: 3 })).toEqual([
      'x: 3 fila(s) (se esperaba la lista vacía)',
    ]);
    expect(problemasDeListaVacia('x', undefined)).toEqual(['x: no se leyó la lista']);
    expect(problemasDeSucursalesRed([])).toEqual([]);
    expect(problemasDeSucursalesRed(null)).toEqual(['otras sucursales: no se leyó la lista']);
    expect(problemasDeSucursalesRed([{ id: 'x' }])[0]).toMatch(/^otras sucursales: 1/);
  });

  it('el lector renueva la sesión a los 10 minutos', async () => {
    let t = 0;
    const api = {
      sesion: vi.fn(async () => `token-${t}`),
      exigir: vi.fn(async (_e, _m, ruta, o) => ({ ruta, token: o.token })),
    };
    const leer = lectorDe(api, { acceso: 'almacenista1' }, () => t);
    expect((await leer('/a')).token).toBe('token-0');
    t = 9 * 60_000;
    expect((await leer('/b')).token).toBe('token-0');
    t = 11 * 60_000;
    expect((await leer('/c')).token).toBe(`token-${11 * 60_000}`);
    expect(api.sesion).toHaveBeenCalledTimes(2);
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
/** Una página (y sus localizadores) que acepta toda la cadena de Playwright que usa el guion y anota los localizadores. */
function paginaDeMentira() {
  const localizadores = [];
  const propios = { waitForURL: async () => {}, waitForTimeout: async () => {}, localizadores };
  const l = new Proxy(
    {},
    {
      get(_o, k) {
        if (k === 'then') return undefined;
        if (k in propios) return propios[k];
        if (CADENA.has(k))
          return (...a) => {
            if (k === 'locator') localizadores.push(a[0]);
            return l;
          };
        if (k === 'count') return async () => 0;
        return async () => {};
      },
    },
  );
  return l;
}

/** La API del almacenista que lee el guion. `filas`: cuántas devuelve cada lista (por su ruta). */
function apiDelGuion({ filas = {}, otraSucursal = false } = {}) {
  const llamadas = [];
  return {
    llamadas,
    sesion: vi.fn(async (u) => `token-api-${u.acceso}`),
    exigir: vi.fn(async (_esperados, metodo, ruta, o) => {
      llamadas.push({ metodo, ruta, token: o?.token, tomadas: tomadas.length });
      if (ruta === '/inv/sucursales-red') return otraSucursal ? [{ id: 'sucursal-2' }] : [];
      return pagina(filas[ruta] ?? 0);
    }),
  };
}
const libDeMentira = () => {
  const p = paginaDeMentira();
  return {
    p,
    entrar: vi.fn(async () => ({ p })),
    irA: vi.fn(async () => {}),
    paso: async (_n, f) => f(),
  };
};
const siembraDelGuion = async () => ({ ...(await prepararCon(apiDeMentira())), api: ENTORNO.api });

describe('el guion', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma las cuatro listas, con su carpeta, ruta y el perfil de escritorio, y anota cada estado', async () => {
    const s = await siembraDelGuion();
    const datos = {};
    await recorrerTraspasosRed({
      navegador: {},
      siembra: s,
      datos,
      lib: libDeMentira(),
      api: apiDelGuion(),
    });
    expect(datos.capturadas).toEqual(ALCANZABLES);
    expect(tomadas).toHaveLength(4);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.nombre === o.nombre);
      expect(o).toEqual({ perfil: 'escritorio', ruta: x.ruta, nombre: x.nombre, carpeta: CARPETA });
    }
    expect(Object.keys(datos.estados)).toEqual([...ESTADOS_DEL_GUION]);
    expect(Object.values(datos.estados).flat()).toEqual([]);
  });

  it('comprueba por la API justo antes de cada captura, solo leyendo y con la sesión del almacenista', async () => {
    const s = await siembraDelGuion();
    const api = apiDelGuion();
    await recorrerTraspasosRed({ navegador: {}, siembra: s, datos: {}, lib: libDeMentira(), api });
    for (const [i, x] of LISTAS.entries())
      expect(api.llamadas.filter((l) => l.ruta === x.api).map((l) => l.tomadas)).toContain(i);
    expect(
      api.llamadas.filter((l) => l.ruta === '/inv/sucursales-red').map((l) => l.tomadas),
    ).toEqual([0, 1, 2, 3]);
    expect(api.llamadas.every((l) => l.metodo === 'GET')).toBe(true);
    expect(api.sesion.mock.calls.map(([u]) => u.acceso)).toEqual(['almacenista1']);
    expect(new Set(api.llamadas.map((l) => l.token))).toEqual(new Set(['token-api-almacenista1']));
  });

  it('se llega con clics: una entrada y las cuatro pestañas por el menú de Existencias; espera la tabla vacía', async () => {
    const s = await siembraDelGuion();
    const lib = libDeMentira();
    await recorrerTraspasosRed({ navegador: {}, siembra: s, datos: {}, lib, api: apiDelGuion() });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['almacenista', 'almacenista1'],
    ]);
    expect(lib.irA.mock.calls.map(([, a, b]) => `${a} > ${b}`)).toEqual([
      'Existencias > Solicitudes a sucursales',
      'Existencias > Traspasos a sucursal',
      'Existencias > Traspasos por recibir',
      'Existencias > Seguimiento de traspasos a sucursal',
    ]);
    expect(lib.p.localizadores.filter((x) => x === 'ui-tabla ui-estado-vacio')).toHaveLength(4);
  });

  it.each([
    [
      'con filas en la lista de traspasos a sucursal, no la fotografía',
      { filas: { [LISTAS[1].api]: 1 } },
      /traspasos a sucursal sin filas/,
      1,
    ],
    [
      'con otra sucursal, no fotografía ni la primera lista',
      { otraSucursal: true },
      /otras sucursales: 1/,
      0,
    ],
  ])('%s', async (_q, opciones, error, antes) => {
    const s = await siembraDelGuion();
    await expect(
      recorrerTraspasosRed({
        navegador: {},
        siembra: s,
        datos: {},
        lib: libDeMentira(),
        api: apiDelGuion(opciones),
      }),
    ).rejects.toThrow(error);
    expect(tomadas).toHaveLength(antes);
  });

  it('una captura que espera otra ficha no se toma, pero su lista sí se comprueba', async () => {
    const s = await siembraDelGuion();
    const datos = {};
    await recorrerTraspasosRed({
      navegador: {},
      siembra: s,
      datos,
      lib: libDeMentira(),
      api: apiDelGuion(),
      capturas: capturasHabilitadas({
        esperan: { ...ESPERAN_FICHA, '08-por-recibir-lista': 'espera otra ficha' },
      }),
    });
    expect(datos.capturadas).not.toContain('08-por-recibir-lista');
    expect(datos.capturadas).toHaveLength(3);
    expect(datos.estados['traspasos por recibir sin filas']).toEqual([]);
  });
});

describe('comprobar', () => {
  const capturasDe = (lista = capturasHabilitadas()) => {
    const debe = textosEsperados();
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  const datosDelGuion = () => ({
    estados: Object.fromEntries(ESTADOS_DEL_GUION.map((x) => [x, []])),
  });
  /** La API del administrador después del recorrido. */
  const apiFinal = ({ otraSucursal = false, filas = 0 } = {}) => ({
    exigir: vi.fn(async (_es, _m, ruta) =>
      ruta === '/inv/sucursales-red' ? (otraSucursal ? [{ id: 'x' }] : []) : pagina(filas),
    ),
  });
  const correr = async (capturas, e, { datos = datosDelGuion(), api = apiFinal() } = {}) => {
    const desde = resultados.length;
    await comprobar({
      c: api,
      s: { admin: 'token-admin' },
      v: { datos: { ...datos, capturas } },
      extra: e,
    });
    return resultados.slice(desde);
  };

  it('cada captura que se toma tiene lo que debe mostrar, sin huecos', () => {
    const debe = textosEsperados();
    expect(Object.keys(debe).sort()).toEqual([...ALCANZABLES].sort());
    for (const [n, textos] of Object.entries(debe)) {
      expect(textos.length, n).toBeGreaterThan(2);
      expect(textos.every(Boolean), n).toBe(true);
    }
  });

  it('todo en verde con las capturas, los estados y lo que queda por la API', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(), e);
    expect(r.filter((x) => !x.ok)).toEqual([]);
    expect(r.length).toBeGreaterThan(10);
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe().slice(1), e);
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si se toma una que espera otra ficha', async () => {
    const e = await siembraDelGuion();
    const otra = CAPTURAS.find((x) => x.nombre === '13-existencia-otras-sucursales');
    const r = await correr(
      [...capturasDe(), { ...otra, texto: 'Existencia en otras sucursales' }],
      e,
    );
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual traspasos-red: capturas tomadas (carpeta/nombre y ruta)',
      `Manual traspasos-red · ${CARPETA}/13-existencia-otras-sucursales: muestra lo que pide la ficha`,
    ]);
  });

  it('falla si una pantalla no muestra lo esperado, un estado no se comprobó o el recorrido dejó algo', async () => {
    const e = await siembraDelGuion();
    const capturas = capturasDe();
    capturas[0] = { ...capturas[0], texto: 'Solicitudes a otras sucursales' };
    const datos = datosDelGuion();
    delete datos.estados['traspasos por recibir sin filas'];
    const r = await correr(capturas, e, { datos, api: apiFinal({ otraSucursal: true, filas: 1 }) });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      `Manual traspasos-red · ${CARPETA}/01-solicitudes-lista: muestra lo que pide la ficha`,
      'Manual traspasos-red: estado «traspasos por recibir sin filas» comprobado por la API',
      'Manual traspasos-red: después del recorrido, sin otra sucursal',
      ...LISTAS.map((x) => `Manual traspasos-red: después del recorrido, ${x.que} sin filas`),
    ]);
  });
});
