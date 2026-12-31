// IT-1332: el capítulo de traspasos entre sucursales del recorrido `manual`. Corre en Node, sin navegador ni servidor: la API
// es de mentira, la página del guion también y `capturaManual` se reemplaza para anotar qué se capturó.
// Q-038: la segunda sucursal se da de alta por la API SOLO si `traspasos-red` es el único capítulo de la corrida. Mutación que
// debe morir: quitar esa guarda en `preparar` (fallan «con otros capítulos… no da de alta la segunda sucursal»).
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
  PERMISOS_DEL_SUPERVISOR,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  TEXTOS,
  comprobar,
  entornoDesechable,
  esElUnicoCapitulo,
  exigirEntornoDesechable,
  lineasDeLaRed,
  preparar,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-traspasos-red.mjs';
import { descubrirCapitulos, exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import { planDeSiembra } from './sembrar-manual.mjs';
import {
  CAPTURAS,
  ESPERAN_FICHA,
  ESTADOS_CON_SEGUNDA_SUCURSAL,
  ESTADOS_DEL_CENTRAL,
  ESTADOS_DEL_GUION,
  IDS_DEL_CENTRAL,
  LECTURAS_DEL_CENTRAL,
  SIMULAN_EL_CENTRAL,
  TEXTOS_DEL_CENTRAL,
  LISTAS,
  PIDEN_SEGUNDA_SUCURSAL,
  SIEMBRA_DE_TRASPASOS,
  capturasHabilitadas,
  capturasPendientes,
  estadosDelGuion,
  lectorDe,
  problemasDeListaVacia,
  problemasDeSucursalesRed,
  problemasDeTraspaso,
  problemasDeTraspasosFinales,
  recorrerTraspasosRed,
  respuestasDelCentral,
  rutaDelCentral,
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
/** Las que se alcanzan sin la segunda sucursal (corrida con otros capítulos): las cuatro listas, vacías. */
const ALCANZABLES = [
  '01-solicitudes-lista',
  '04-traspasos-lista',
  '08-por-recibir-lista',
  '10-seguimiento-lista',
];
/** Las que se toman con la segunda sucursal (solo este capítulo): las trece (las del central, con el ejemplo). */
const CON_SEGUNDA = FICHA.map((x) => x[0]);
/** Las del central: con la segunda sucursal, con el ejemplo que recibe solo el navegador; sin ella esperan. */
const DEL_CENTRAL = [
  '03-solicitud-recibida',
  '09-recibir-traspaso',
  '13-existencia-otras-sucursales',
];
/** En el orden en que el guion las toma con la segunda sucursal (cada panel tras su lista; lo sembrado al final). */
const ORDEN_CON_SEGUNDA = [
  '01-solicitudes-lista',
  '02-solicitud-nueva',
  '04-traspasos-lista',
  '05-traspaso-nuevo',
  '08-por-recibir-lista',
  '10-seguimiento-lista',
  '03-solicitud-recibida',
  '09-recibir-traspaso',
  '13-existencia-otras-sucursales',
  '06-traspaso-detalle',
  '07-hoja-de-envio',
  '11-seguimiento-enviar',
  '12-seguimiento-cerrar',
];
/** Los argumentos de una corrida que pide solo este capítulo, y de una con otros capítulos. */
const SOLO = ['manual', '--capitulo', 'traspasos-red', '--capturas', '/tmp/c'];
const CON_OTROS = ['manual', '--capitulo', 'traspasos-red,caja', '--capturas', '/tmp/c'];
const plan = planDeSiembra();
const SEGUNDA = { id: 'sucursal-2', nombre: TEXTOS.sucursal.nombre };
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
      ...Object.values(PIDEN_SEGUNDA_SUCURSAL),
      ...Object.values(textosEsperados()).flat(),
      ...Object.values(textosEsperados({ segundaSucursal: SEGUNDA, red: redDePlan() })).flat(),
      ...textosDelCapitulo(),
    ];
    expect(textos.length).toBeGreaterThan(100);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // Lo sembrado: la sucursal inventada y los motivos (ni teléfonos, ni RFC, ni correos).
    expect(textosDelCapitulo()).toEqual(
      expect.arrayContaining([
        TEXTOS.sucursal.nombre,
        TEXTOS.sucursal.codigo,
        TEXTOS.motivos.cierre,
      ]),
    );
    for (const t of textosDelCapitulo()) {
      expect(t, t).not.toMatch(/\d{7,}/);
      expect(t, t).not.toMatch(/^[A-ZÑ&]{3,4}\d{6}[A-Z\d]{3}$/);
    }
    // La revisión sí mira: con «de prueba» en el nombre de la sucursal sembrada (la mutación), la encuentra.
    const mutado = textosDelCapitulo({
      ...TEXTOS,
      sucursal: { codigo: 'NORTE', nombre: 'Sucursal de prueba' },
    });
    expect(mutado.filter(malo)).toEqual(['Sucursal de prueba']);
  });

  it('el capítulo se descubre con el nombre que pide la ficha (`--capitulo traspasos-red`)', () => {
    expect(descubrirCapitulos()).toContain('traspasos-red');
  });
});

describe('lo que se alcanza con y sin la segunda sucursal (AC-1332-3, paso 4; Q-038)', () => {
  it('sin la segunda sucursal se toman solo las cuatro listas; las otras nueve esperan, cada una con su motivo', () => {
    expect(nombres(capturasHabilitadas())).toEqual(ALCANZABLES);
    expect(nombres(capturasHabilitadas({ segundaSucursal: false }))).toEqual(ALCANZABLES);
    const pendientes = capturasPendientes();
    expect(pendientes.map((x) => x.nombre)).toEqual(
      FICHA.map((x) => x[0]).filter((n) => !ALCANZABLES.includes(n)),
    );
    for (const x of pendientes) {
      expect(x.carpeta).toBe(CARPETA);
      expect(x.motivo.length, x.nombre).toBeGreaterThan(80);
    }
    // Las seis que piden la segunda sucursal dicen por qué no está: hay otros capítulos en la corrida.
    for (const n of Object.keys(PIDEN_SEGUNDA_SUCURSAL)) {
      expect(PIDEN_SEGUNDA_SUCURSAL[n], n).toMatch(/único capítulo pedido/);
      expect(PIDEN_SEGUNDA_SUCURSAL[n], n).toMatch(/Q-038/);
    }
    for (const n of [
      '06-traspaso-detalle',
      '07-hoja-de-envio',
      '11-seguimiento-enviar',
      '12-seguimiento-cerrar',
    ])
      expect(PIDEN_SEGUNDA_SUCURSAL[n], n).toMatch(/inv\.traspaso\.sucursal_no_valida/);
    for (const n of ['02-solicitud-nueva', '05-traspaso-nuevo'])
      expect(PIDEN_SEGUNDA_SUCURSAL[n], n).toMatch(/No hay otras sucursales\./);
  });

  it('con la segunda sucursal se toman las trece: las tres del central con el ejemplo; ninguna espera', () => {
    expect(nombres(capturasHabilitadas({ segundaSucursal: true }))).toEqual(CON_SEGUNDA);
    expect(ESPERAN_FICHA).toEqual({});
    expect(capturasPendientes({ segundaSucursal: true })).toEqual([]);
    expect(Object.keys(SIMULAN_EL_CENTRAL)).toEqual(DEL_CENTRAL);
    for (const n of DEL_CENTRAL) {
      expect(SIMULAN_EL_CENTRAL[n], n).toMatch(/central/);
      expect(SIMULAN_EL_CENTRAL[n], n).toMatch(/único capítulo de la corrida/);
    }
    // Las que piden la segunda sucursal son exactamente las otras seis (ninguna del central, ninguna lista).
    expect(Object.keys(PIDEN_SEGUNDA_SUCURSAL).sort()).toEqual(
      CON_SEGUNDA.filter((n) => !ALCANZABLES.includes(n) && !DEL_CENTRAL.includes(n)).sort(),
    );
  });

  it('una que se apague (poniéndola en ESPERAN_FICHA) sale de la lista', () => {
    const esperan = { '13-existencia-otras-sucursales': 'espera otra ficha' };
    expect(nombres(capturasHabilitadas({ esperan, segundaSucursal: true }))).not.toContain(
      '13-existencia-otras-sucursales',
    );
    expect(capturasHabilitadas({ esperan, segundaSucursal: true })).toHaveLength(12);
    // Sin la segunda sucursal, ni las que la piden ni las del central.
    expect(capturasHabilitadas({ esperan: {} })).toHaveLength(4);
  });

  it('cada lista que se toma tiene su lectura de la API y su estado del guion', () => {
    expect(LISTAS.map((x) => x.captura)).toEqual(ALCANZABLES);
    expect(ESTADOS_DEL_GUION).toHaveLength(4);
    for (const x of LISTAS) {
      expect(x.api).toMatch(/^\/inv\/[a-z-]+\?.*pagina=1&tamano=1$/);
      expect(CAPTURAS.find((y) => y.nombre === x.captura).ruta).toBe(
        FICHA.find((y) => y[0] === x.captura)[1],
      );
      expect(x.deTraspasos).toBe(x.api.includes('destino=sucursal'));
    }
    expect(LISTAS.find((x) => x.captura === '04-traspasos-lista').api).toContain(
      'destino=sucursal',
    );
    expect(LISTAS.find((x) => x.captura === '01-solicitudes-lista').api).toContain(
      'direccion=enviadas',
    );
  });

  it('los estados del guion: los de las listas y, con la segunda sucursal, la siembra y uno por captura', () => {
    expect(estadosDelGuion()).toEqual([...ESTADOS_DEL_GUION]);
    const con = estadosDelGuion({ capturas: capturasHabilitadas({ segundaSucursal: true }) });
    expect(con).toEqual([
      ...ESTADOS_DEL_GUION,
      SIEMBRA_DE_TRASPASOS,
      ...Object.values(ESTADOS_DEL_CENTRAL),
      ...Object.values(ESTADOS_CON_SEGUNDA_SUCURSAL),
    ]);
    expect(Object.keys(ESTADOS_DEL_CENTRAL)).toEqual(DEL_CENTRAL);
    expect(Object.keys(ESTADOS_CON_SEGUNDA_SUCURSAL).sort()).toEqual(
      Object.keys(PIDEN_SEGUNDA_SUCURSAL).sort(),
    );
  });
});

describe('la guarda de «solo este capítulo» (Q-038)', () => {
  const todos = descubrirCapitulos();
  it('solo con `--capitulo traspasos-red` (sin otros)', () => {
    expect(esElUnicoCapitulo(SOLO, todos)).toBe(true);
    expect(esElUnicoCapitulo(['--capitulo', 'traspasos-red,traspasos-red'], todos)).toBe(true);
    expect(esElUnicoCapitulo(CON_OTROS, todos)).toBe(false);
    expect(esElUnicoCapitulo(['--capitulo', 'caja'], todos)).toBe(false);
    // Sin `--capitulo` se piden todos.
    expect(esElUnicoCapitulo(['manual', '--capturas', '/tmp/c'], todos)).toBe(false);
    expect(todos.length).toBeGreaterThan(1);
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

/**
 * La API del servidor para `preparar`. `otraSucursal`: ya hay otra antes de empezar; `altaSinEfecto`: el alta responde 201 pero
 * la sucursal no aparece en la red; `sinPermisoSupervisor`: al supervisor le falta uno.
 */
function apiDeMentira({
  sinPermiso = null,
  sinPermisoSupervisor = null,
  otraSucursal = false,
  altaSinEfecto = false,
  filas = {},
} = {}) {
  const llamadas = [];
  let red = otraSucursal ? [{ id: 'sucursal-9', nombre: 'Otra' }] : [];
  const permisos = (lista, quitar) =>
    lista.filter((p) => p !== quitar).map((permiso) => ({ permiso, limite: null }));
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino, q = ''] = ruta.split('?');
    if (metodo === 'POST' && camino === '/core/sucursales') {
      const nueva = { id: 'sucursal-2', nombre: cuerpo.nombre, codigo: cuerpo.codigo };
      if (!altaSinEfecto) red = [...red, { id: nueva.id, nombre: nueva.nombre }];
      return [201, nueva];
    }
    if (metodo !== 'GET') return [500, { ruta }];
    if (camino === '/core/sesiones/permisos')
      return [
        200,
        {
          permisos:
            token === 'token-supervisor1'
              ? permisos(PERMISOS_DEL_SUPERVISOR, sinPermisoSupervisor)
              : permisos(PERMISOS, sinPermiso),
        },
      ];
    if (camino === '/inv/sucursales-red') return [200, red];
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
  return { c, llamadas };
}

const siembraComun = () => ({
  admin: 'token-admin',
  usuarios: {
    almacenista1: { acceso: 'almacenista1', contrasena: 'x5', nombre: 'Lucía Benítez Mora' },
    supervisor1: { acceso: 'supervisor1', contrasena: 'x7', nombre: 'Andrés Rivas Soto' },
  },
  sucursalId: 'sucursal-1',
  almacenes: { PRINCIPAL: 'almacen-1', BODEGA: 'almacen-2' },
  productos: Object.fromEntries(
    plan.productos.map((p, i) => [
      p.codigo,
      { id: `concepto-${i}`, codigo: p.codigo, nombre: p.nombre },
    ]),
  ),
});
function redDePlan() {
  return lineasDeLaRed(siembraComun(), plan);
}
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};
const prepararCon = (api, argv = CON_OTROS) =>
  preparar(api.c, siembraComun(), { estado: ENTORNO, argv, plan });
const escriturasDe = (api) =>
  api.llamadas.filter((l) => l.metodo !== 'GET' && l.ruta !== '/core/sesiones');

describe('preparar', () => {
  it('se niega fuera del entorno desechable sin llamar a la API (también pidiendo solo este capítulo)', async () => {
    for (const argv of [SOLO, CON_OTROS]) {
      const api = apiDeMentira();
      await expect(
        preparar(api.c, siembraComun(), {
          estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
          argv,
          plan,
        }),
      ).rejects.toThrow(/entorno desechable/);
      expect(api.llamadas).toEqual([]);
    }
  });

  it.each([
    ['con otros capítulos en la corrida', CON_OTROS],
    ['sin `--capitulo` (todos los capítulos)', ['manual', '--capturas', '/tmp/c']],
  ])('%s no da de alta la segunda sucursal: solo lee con el almacenista', async (_q, argv) => {
    const api = apiDeMentira();
    const x = await prepararCon(api, argv);
    expect(x.segundaSucursal).toBeNull();
    expect(x.red).toBeUndefined();
    expect(x.supervisor).toBeUndefined();
    expect(verificarEstados(x.estados)).toEqual([]);
    expect(x.almacenista).toEqual({ acceso: 'almacenista1', contrasena: 'x5' });
    expect(x.tokenTerminal).toBe(ENTORNO.tokenTerminal);
    // Una sola escritura: el inicio de sesión del almacenista. Nada de POST, PUT ni DELETE a la API.
    expect(api.llamadas.filter((l) => l.metodo !== 'GET')).toEqual([
      { metodo: 'POST', ruta: '/core/sesiones', cuerpo: { acceso: 'almacenista1' } },
    ]);
    expect(new Set(api.llamadas.filter((l) => l.metodo === 'GET').map((l) => l.token))).toEqual(
      new Set(['token-almacenista1']),
    );
    const leidas = api.llamadas.map((l) => l.ruta.split('?')[0]);
    expect(leidas).toContain('/inv/sucursales-red');
    expect(leidas).toContain('/inv/traspasos-entrantes');
    expect(leidas.filter((r) => r.startsWith('/core/'))).toEqual([
      '/core/sesiones',
      '/core/sesiones/permisos',
    ]);
    // Y con eso el guion no toma nada que pida la otra sucursal.
    expect(nombres(capturasHabilitadas({ segundaSucursal: Boolean(x.segundaSucursal) }))).toEqual(
      ALCANZABLES,
    );
  });

  it('solo este capítulo: da de alta UNA sucursal inventada por la API, con el administrador, y la comprueba', async () => {
    const api = apiDeMentira();
    const x = await prepararCon(api, SOLO);
    expect(escriturasDe(api)).toEqual([
      {
        metodo: 'POST',
        ruta: '/core/sucursales',
        cuerpo: { codigo: TEXTOS.sucursal.codigo, nombre: TEXTOS.sucursal.nombre },
        token: 'token-admin',
        clave: undefined,
      },
    ]);
    expect(x.segundaSucursal).toEqual(SEGUNDA);
    expect(verificarEstados(x.estados, { sucursales: [SEGUNDA] })).toEqual([]);
    expect(x.supervisor).toEqual({ acceso: 'supervisor1', contrasena: 'x7' });
    expect(x.red).toEqual(redDePlan());
    // Antes del alta se comprobó que no había ninguna otra sucursal; después, que está solo ella.
    const i = api.llamadas.findIndex((l) => l.ruta === '/core/sucursales');
    const red = api.llamadas
      .map((l, j) => [l.ruta, j])
      .filter(([r]) => r === '/inv/sucursales-red');
    expect(red.map(([, j]) => j < i)).toEqual([true, false]);
    // Ninguna otra escritura: ni solicitudes, ni traspasos (los siembra el guion), ni el central.
    expect(api.llamadas.some((l) => /\/sincronizacion|\/syn\//.test(l.ruta))).toBe(false);
  });

  it('las líneas: dos productos con existencia de sobra en el almacén principal, con los ids de la siembra común', () => {
    const r = redDePlan();
    expect(r.almacen).toEqual({ id: 'almacen-1', etiqueta: 'PRINCIPAL · Almacén principal' });
    expect(r.motivos).toEqual(TEXTOS.motivos);
    expect(Object.keys(r.lineas)).toEqual(['solicitud', 'nuevo', 'autorizado', 'enviado']);
    for (const [cual, lineas] of Object.entries(r.lineas)) {
      expect(lineas, cual).toHaveLength(2);
      for (const l of lineas) {
        const p = plan.productos.find((y) => y.codigo === l.codigo);
        expect(p.principal, l.codigo).toBeGreaterThanOrEqual(15);
        expect(l.cantidad).toBeLessThanOrEqual(5);
        expect(l.conceptoId).toBe(siembraComun().productos[l.codigo].id);
      }
    }
    expect(() => lineasDeLaRed({ ...siembraComun(), productos: {} }, plan)).toThrow(/no trae/);
  });

  it.each([
    [
      'al almacenista le falta un permiso',
      { sinPermiso: 'inv.traspaso.recibir' },
      /almacenista: le falta inv.traspaso.recibir/,
    ],
    [
      'ya hay otra sucursal (ESPERAN_FICHA se revisa)',
      { otraSucursal: true },
      /otras sucursales: 1/,
    ],
    [
      'la lista de traspasos a sucursal no está vacía',
      { filas: { traspasos: 2 } },
      /traspasos a sucursal: 2 fila/,
    ],
    ['hay un traspaso por recibir', { filas: { entrantes: 1 } }, /traspasos por recibir: 1 fila/],
    ['hay una solicitud recibida', { filas: { recibidas: 1 } }, /solicitudes recibidas: 1 fila/],
  ])('falla si %s (AC-1332-3), con y sin la segunda sucursal', async (_q, opciones, error) => {
    await expect(prepararCon(apiDeMentira(opciones))).rejects.toThrow(error);
    const api = apiDeMentira(opciones);
    await expect(prepararCon(api, SOLO)).rejects.toThrow(error);
    // Sin las condiciones de partida no da de alta nada.
    expect(escriturasDe(api)).toEqual([]);
  });

  it.each([
    [
      'el alta no deja la sucursal en la red',
      { altaSinEfecto: true },
      /se esperaba solo «Refaccionaria Sucursal Norte»/,
    ],
    [
      'al supervisor le falta autorizar',
      { sinPermisoSupervisor: 'inv.traspaso.autorizar' },
      /supervisor: le falta inv.traspaso.autorizar/,
    ],
  ])('solo este capítulo: falla si %s', async (_q, opciones, error) => {
    await expect(prepararCon(apiDeMentira(opciones), SOLO)).rejects.toThrow(error);
  });

  it('sin el almacenista (o, solo este capítulo, sin el supervisor) de la siembra común no llama a la API', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(
        api.c,
        { ...siembraComun(), usuarios: {} },
        { estado: ENTORNO, argv: CON_OTROS, plan },
      ),
    ).rejects.toThrow(/almacenista1/);
    const sinSupervisor = { ...siembraComun() };
    sinSupervisor.usuarios = { almacenista1: sinSupervisor.usuarios.almacenista1 };
    await expect(
      preparar(api.c, sinSupervisor, { estado: ENTORNO, argv: SOLO, plan }),
    ).rejects.toThrow(/supervisor1/);
    expect(api.llamadas).toEqual([]);
  });
});

describe('el ejemplo del central (31-dic, visto bueno del coordinador)', () => {
  const s = () => ({
    sucursalId: 'sucursal-1',
    segundaSucursal: SEGUNDA,
    red: redDePlan(),
  });
  const AHORA = Date.parse('2026-12-31T16:00:00Z');

  it('una solicitud recibida de la otra sucursal, sin almacén, con los productos de la siembra', () => {
    const { solicitud: x } = respuestasDelCentral(s(), AHORA);
    expect(x).toMatchObject({
      id: IDS_DEL_CENTRAL.solicitud,
      folio: TEXTOS_DEL_CENTRAL.folioSolicitud,
      direccion: 'recibidas',
      sucursalOrigenId: 'sucursal-1',
      sucursalDestinoId: SEGUNDA.id,
      almacenDestinoId: null,
      estado: 'solicitada',
    });
    expect(x.lineas.map((l) => [l.codigo, l.cantidad])).toEqual(
      redDePlan().lineas.solicitud.map((l) => [l.codigo, l.cantidad]),
    );
    for (const l of x.lineas) expect(l.nombre).toBe(redDePlan().nombres[l.codigo]);
    expect(x.solicitadaEn).toBe('2026-12-31T14:30:00.000Z');
  });

  it('un traspaso por recibir de la otra sucursal, al almacén principal, con todo en tránsito', () => {
    const { entrante: x } = respuestasDelCentral(s(), AHORA);
    expect(x).toMatchObject({
      id: IDS_DEL_CENTRAL.entrante,
      folio: TEXTOS_DEL_CENTRAL.folioTraspaso,
      sucursalOrigenId: SEGUNDA.id,
      almacenDestinoId: 'almacen-1',
      estado: 'enviado',
    });
    for (const l of x.lineas) {
      expect(l.cantidadRecibida + l.cantidadDanada).toBe(0);
      expect(l.enTransito).toBe(l.cantidadEnviada);
    }
    expect(x.lineas.map((l) => l.id)).toEqual(IDS_DEL_CENTRAL.lineas);
  });

  it('la existencia que publicó la otra sucursal: vigente, con su fecha y su antigüedad', () => {
    const { existencia: x } = respuestasDelCentral(s(), AHORA);
    expect(x.codigo).toBe(redDePlan().lineas.autorizado[0].codigo);
    expect(x.disponibleEnRed).toBe(true);
    expect(x.sucursales).toEqual([
      {
        sucursalId: SEGUNDA.id,
        nombre: SEGUNDA.nombre,
        hayExistencia: true,
        disponible: TEXTOS_DEL_CENTRAL.disponible,
        fechaCorte: '2026-12-31T15:35:00.000Z',
        antiguedadMin: TEXTOS_DEL_CENTRAL.antiguedadMin,
        estadoDato: 'vigente',
      },
    ]);
  });

  it('sin la otra sucursal o la red no arma ningún ejemplo', () => {
    expect(() => respuestasDelCentral({ ...s(), segundaSucursal: null })).toThrow(/otra sucursal/);
    expect(() => respuestasDelCentral({ ...s(), red: null })).toThrow(/otra sucursal/);
  });

  it('ningún texto del ejemplo lleva palabras prohibidas ni «de prueba»', () => {
    for (const t of Object.values(TEXTOS_DEL_CENTRAL).filter((x) => typeof x === 'string')) {
      expect(buscarPalabrasProhibidas(t), t).toEqual([]);
      expect(t.toLowerCase()).not.toContain('de prueba');
    }
  });

  const peticion = (metodo, ruta) => {
    const hecho = [];
    return {
      hecho,
      r: {
        request: () => ({ url: () => `${ENTORNO.api}${ruta}`, method: () => metodo }),
        fulfill: async (o) => hecho.push(['fulfill', JSON.parse(o.body)]),
        continue: async () => hecho.push(['continue']),
        abort: async () => hecho.push(['abort']),
      },
    };
  };

  it('la ruta responde solo las tres lecturas del central; lo demás va al servidor', async () => {
    const respuestas = respuestasDelCentral(s(), AHORA);
    const registro = {};
    const ruta = rutaDelCentral(respuestas, registro);
    const casos = [
      ['GET', '/inv/solicitudes-red?direccion=recibidas&pagina=1&tamano=50', 'fulfill'],
      ['GET', '/inv/solicitudes-red?direccion=enviadas&pagina=1&tamano=50', 'continue'],
      ['GET', '/inv/traspasos-entrantes?pagina=1&tamano=50', 'fulfill'],
      ['GET', `/inv/traspasos-entrantes/${IDS_DEL_CENTRAL.entrante}`, 'fulfill'],
      ['GET', '/inv/existencia-red?conceptoId=concepto-1', 'fulfill'],
      ['GET', '/inv/traspasos?destino=sucursal&pagina=1&tamano=50', 'continue'],
      ['POST', '/inv/traspasos', 'continue'],
      ['GET', '/inv/sucursales-red', 'continue'],
    ];
    for (const [m, r, esperado] of casos) {
      const p = peticion(m, r);
      await ruta(p.r);
      expect(p.hecho[0][0], `${m} ${r}`).toBe(esperado);
    }
    expect(registro.servidas).toEqual([
      'solicitudes recibidas',
      'traspasos por recibir',
      'traspaso por recibir',
      'existencia en red',
    ]);
    expect(registro.cortadas).toEqual([]);
    const p = peticion('GET', '/inv/traspasos-entrantes?pagina=1&tamano=50');
    await ruta(p.r);
    expect(p.hecho[0][1]).toEqual({
      datos: [respuestas.entrante],
      pagina: 1,
      tamano: 50,
      total: 1,
    });
  });

  it('corta toda escritura y toda otra lectura de esas tres rutas, y la anota', async () => {
    const registro = {};
    const ruta = rutaDelCentral(respuestasDelCentral(s(), AHORA), registro);
    for (const [m, r] of [
      ['POST', `/inv/traspasos-entrantes/${IDS_DEL_CENTRAL.entrante}/recibir`],
      ['POST', `/inv/solicitudes-red/${IDS_DEL_CENTRAL.solicitud}/rechazar`],
      ['POST', '/inv/solicitudes-red'],
      ['GET', '/inv/traspasos-entrantes/otro-id'],
    ]) {
      const p = peticion(m, r);
      await ruta(p.r);
      expect(p.hecho, `${m} ${r}`).toEqual([['abort']]);
    }
    expect(registro.cortadas).toHaveLength(4);
  });
});

describe('las comprobaciones por la API (funciones puras)', () => {
  it('el total de una página, una lista vacía y las otras sucursales', () => {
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
    expect(problemasDeSucursalesRed([SEGUNDA], [SEGUNDA])).toEqual([]);
    expect(problemasDeSucursalesRed([], [SEGUNDA])).toHaveLength(1);
    expect(problemasDeSucursalesRed([SEGUNDA, { id: 'y', nombre: 'Y' }], [SEGUNDA])).toHaveLength(
      1,
    );
    expect(problemasDeSucursalesRed([{ ...SEGUNDA, nombre: 'Otro' }], [SEGUNDA])).toHaveLength(1);
  });

  it('un traspaso sembrado: estado, destino y cantidades, sin nada recibido', () => {
    const lineas = redDePlan().lineas.enviado;
    const t = (estado, f = (l) => l) => ({
      estado,
      sucursalDestinoId: SEGUNDA.id,
      lineas: lineas.map((l) =>
        f({
          conceptoId: l.conceptoId,
          cantidadSolicitada: l.cantidad,
          cantidadEnviada: estado === 'enviado' ? l.cantidad : 0,
          cantidadRecibida: 0,
          cantidadDanada: 0,
        }),
      ),
    });
    const debe = { estado: 'enviado', sucursalDestinoId: SEGUNDA.id, lineas };
    expect(problemasDeTraspaso('t', t('enviado'), debe)).toEqual([]);
    expect(problemasDeTraspaso('t', t('autorizado'), { ...debe, estado: 'autorizado' })).toEqual(
      [],
    );
    expect(problemasDeTraspaso('t', t('cerrado'), debe)[0]).toMatch(/estado cerrado/);
    expect(
      problemasDeTraspaso('t', { ...t('enviado'), sucursalDestinoId: 'x' }, debe),
    ).toHaveLength(1);
    expect(
      problemasDeTraspaso(
        't',
        t('enviado', (l) => ({ ...l, cantidadRecibida: 1 })),
        debe,
      )[0],
    ).toMatch(/recibido/);
    expect(problemasDeTraspaso('t', null, debe)).toEqual(['t: no se leyó el traspaso']);
  });

  it('los traspasos finales son exactamente los sembrados', () => {
    const p = (filas) => ({ datos: filas, total: filas.length });
    expect(problemasDeTraspasosFinales(p([]))).toEqual([]);
    expect(
      problemasDeTraspasosFinales(p([{ id: 'a', estado: 'autorizado' }]), { a: 'autorizado' }),
    ).toEqual([]);
    expect(
      problemasDeTraspasosFinales(p([{ id: 'a', estado: 'cerrado' }]), { a: 'enviado' }),
    ).toHaveLength(1);
    expect(problemasDeTraspasosFinales(p([{ id: 'a', estado: 'enviado' }]))).toHaveLength(1);
    expect(problemasDeTraspasosFinales(null)).toEqual([
      'traspasos a sucursal: no se leyó la lista',
    ]);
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
  'getByPlaceholder',
  'filter',
  'first',
  'last',
  'nth',
]);
/** Una página (y sus localizadores) que acepta toda la cadena de Playwright que usa el guion y anota lo que se hace. */
function paginaDeMentira(nombre = 'almacenista') {
  const localizadores = [];
  const botones = [];
  const llenados = [];
  const propios = {
    waitForURL: async () => {},
    waitForTimeout: async () => {},
    localizadores,
    botones,
    llenados,
  };
  const hacer = (ruta) =>
    new Proxy(
      {},
      {
        get(_o, k) {
          if (k === 'then') return undefined;
          if (k in propios) return propios[k];
          if (CADENA.has(k))
            return (...a) => {
              if (k === 'locator') localizadores.push(a[0]);
              return hacer([...ruta, [k, a[0]]]);
            };
          if (k === 'count') return async () => 0;
          if (k === 'fill')
            return async (valor) => {
              llenados.push([nombre, ruta.at(-1)?.[1], valor]);
            };
          if (k === 'click')
            return async () => {
              const ultimo = ruta.at(-1);
              if (ultimo?.[0] === 'getByRole' && ultimo?.[1] === 'button')
                botones.push(ruta.at(-1));
              const r = ruta.find(([q, a]) => q === 'getByRole' && a === 'button');
              if (r) botones.push(r);
            };
          return async () => {};
        },
      },
    );
  return hacer([]);
}

/**
 * La API del guion (almacenista y supervisor). `filas`: cuántas devuelve cada lista (por su ruta); `otraSucursal`: lo que
 * responde la red; `estadoLeido`: el estado que devuelve la lectura de un traspaso (para simular que otro lo cambió).
 */
function apiDelGuion({ filas = {}, otraSucursal = false, red = null, estadoLeido = null } = {}) {
  const llamadas = [];
  const traspasos = {};
  let n = 0;
  return {
    llamadas,
    traspasos,
    sesion: vi.fn(async (u) => `token-api-${u.acceso}`),
    exigir: vi.fn(async (esperados, metodo, ruta, o) => {
      llamadas.push({ metodo, ruta, token: o?.token, cuerpo: o?.cuerpo, tomadas: tomadas.length });
      if (ruta === '/inv/sucursales-red')
        return red ?? (otraSucursal ? [{ id: 'sucursal-2' }] : []);
      if (metodo === 'POST' && ruta === '/inv/traspasos') {
        n += 1;
        const t = {
          id: `traspaso-${n}`,
          folio: `TR-${n}`,
          estado: 'solicitado',
          version: 1,
          sucursalDestinoId: o.cuerpo.sucursalDestinoId,
          lineas: o.cuerpo.lineas.map((l) => ({
            conceptoId: l.conceptoId,
            cantidadSolicitada: l.cantidad,
            cantidadEnviada: 0,
            cantidadRecibida: 0,
            cantidadDanada: 0,
          })),
        };
        traspasos[t.id] = t;
        expect(esperados).toEqual([201]);
        return structuredClone(t);
      }
      const accion = /^\/inv\/traspasos\/([^/]+)\/(autorizar|enviar)$/.exec(ruta);
      if (metodo === 'POST' && accion) {
        const t = traspasos[accion[1]];
        expect(o.cuerpo.version).toBe(t.version);
        t.version += 1;
        if (accion[2] === 'autorizar') t.estado = 'autorizado';
        else {
          t.estado = 'enviado';
          for (const l of t.lineas) l.cantidadEnviada = l.cantidadSolicitada;
        }
        return structuredClone(t);
      }
      const leido = /^\/inv\/traspasos\/([^/?]+)$/.exec(ruta);
      if (metodo === 'GET' && leido) {
        const t = structuredClone(traspasos[leido[1]]);
        return estadoLeido ? { ...t, estado: estadoLeido } : t;
      }
      if (metodo !== 'GET') throw new Error(`escritura inesperada: ${metodo} ${ruta}`);
      return pagina(filas[ruta] ?? 0);
    }),
  };
}
const libDeMentira = () => {
  const paginas = {};
  return {
    paginas,
    get p() {
      return paginas.almacenista;
    },
    entrar: vi.fn(async (_n, nombre) => {
      paginas[nombre] = paginaDeMentira(nombre);
      return { p: paginas[nombre] };
    }),
    irA: vi.fn(async () => {}),
    paso: async (_n, f) => f(),
  };
};
const siembraDelGuion = async (argv = CON_OTROS) => ({
  ...(await prepararCon(apiDeMentira(), argv)),
  api: ENTORNO.api,
});
const correrGuion = async ({
  argv = CON_OTROS,
  api,
  lib = libDeMentira(),
  datos = {},
  ...resto
} = {}) => {
  const s = await siembraDelGuion(argv);
  const a = api ?? apiDelGuion(s.segundaSucursal ? { red: [s.segundaSucursal] } : {});
  await recorrerTraspasosRed({ navegador: {}, siembra: s, datos, lib, api: a, ...resto });
  return { s, api: a, lib, datos };
};

describe('el guion sin la segunda sucursal (corrida con otros capítulos)', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma las cuatro listas, con su carpeta, ruta y el perfil de escritorio, y anota cada estado', async () => {
    const { datos } = await correrGuion();
    expect(datos.capturadas).toEqual(ALCANZABLES);
    expect(tomadas).toHaveLength(4);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.nombre === o.nombre);
      expect(o).toEqual({ perfil: 'escritorio', ruta: x.ruta, nombre: x.nombre, carpeta: CARPETA });
    }
    expect(Object.keys(datos.estados)).toEqual([...ESTADOS_DEL_GUION]);
    expect(Object.values(datos.estados).flat()).toEqual([]);
    expect(datos.sembrados).toBeUndefined();
  });

  it('comprueba por la API justo antes de cada captura, solo leyendo y con la sesión del almacenista', async () => {
    const { api } = await correrGuion();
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
    const { lib } = await correrGuion();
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
    expect(lib.p.localizadores).not.toContain('[data-nuevo]');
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
    await expect(correrGuion({ api: apiDelGuion(opciones) })).rejects.toThrow(error);
    expect(tomadas).toHaveLength(antes);
  });

  it('una captura que espera otra ficha no se toma, pero su lista sí se comprueba', async () => {
    const { datos } = await correrGuion({
      capturas: capturasHabilitadas({
        esperan: { ...ESPERAN_FICHA, '08-por-recibir-lista': 'espera otra ficha' },
      }),
    });
    expect(datos.capturadas).not.toContain('08-por-recibir-lista');
    expect(datos.capturadas).toHaveLength(3);
    expect(datos.estados['traspasos por recibir sin filas']).toEqual([]);
  });

  it('se niega a tomar las que piden la segunda sucursal si la corrida no la tiene', async () => {
    await expect(
      correrGuion({ capturas: capturasHabilitadas({ segundaSucursal: true }) }),
    ).rejects.toThrow(/piden la segunda sucursal/);
    expect(tomadas).toEqual([]);
  });
});

describe('el guion con la segunda sucursal (solo este capítulo)', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma las trece, en orden, y anota cada estado sin problemas', async () => {
    const { datos } = await correrGuion({ argv: SOLO });
    expect(datos.capturadas).toEqual(ORDEN_CON_SEGUNDA);
    expect([...datos.capturadas].sort()).toEqual([...CON_SEGUNDA].sort());
    for (const o of tomadas) expect(o.perfil).toBe('escritorio');
    expect(Object.keys(datos.estados).sort()).toEqual(
      estadosDelGuion({ capturas: capturasHabilitadas({ segundaSucursal: true }) }).sort(),
    );
    expect(Object.values(datos.estados).flat()).toEqual([]);
    expect(datos.sembrados).toEqual({
      autorizado: { id: 'traspaso-1', folio: 'TR-1' },
      enviado: { id: 'traspaso-2', folio: 'TR-2' },
    });
  });

  it('siembra por la API solo dos traspasos a la otra sucursal, después de las cuatro listas vacías', async () => {
    const { api, s } = await correrGuion({ argv: SOLO });
    const escrituras = api.llamadas.filter((l) => l.metodo !== 'GET');
    expect(escrituras.map((l) => `${l.ruta} ${l.token}`)).toEqual([
      '/inv/traspasos token-api-almacenista1',
      '/inv/traspasos/traspaso-1/autorizar token-api-supervisor1',
      '/inv/traspasos token-api-almacenista1',
      '/inv/traspasos/traspaso-2/autorizar token-api-supervisor1',
      '/inv/traspasos/traspaso-2/enviar token-api-almacenista1',
    ]);
    // Ninguna solicitud ni recepción ni cierre: los paneles se cierran sin guardar.
    expect(escrituras.some((l) => /solicitudes-red|recibir|cerrar|core\//.test(l.ruta))).toBe(
      false,
    );
    const altas = escrituras.filter((l) => l.ruta === '/inv/traspasos');
    for (const l of altas) {
      expect(l.cuerpo.sucursalDestinoId).toBe(s.segundaSucursal.id);
      expect(l.cuerpo.almacenOrigenId).toBe('almacen-1');
      expect(l.cuerpo.almacenDestinoId).toBeUndefined();
      expect(l.cuerpo.motivo).toBe(TEXTOS.motivos.traspaso);
    }
    // Las cuatro listas (01, 02, 04, 05, 08 y 10) y las tres del central se fotografiaron antes de la primera escritura.
    expect(escrituras[0].tomadas).toBe(9);
  });

  it('llena los paneles con la otra sucursal y los productos, sin guardar; el 12 lo abre el supervisor', async () => {
    const { lib, s } = await correrGuion({ argv: SOLO });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['almacenista', 'almacenista1'],
      ['supervisor', 'supervisor1'],
    ]);
    const a = lib.paginas.almacenista;
    expect(a.localizadores).toEqual(
      expect.arrayContaining(['app-solicitud-red-formulario', 'app-traspaso-red-formulario']),
    );
    const escritos = a.llenados.map(([, , v]) => v);
    for (const l of [...s.red.lineas.solicitud, ...s.red.lineas.nuevo])
      expect(escritos).toContain(l.codigo);
    expect(escritos).toContain(TEXTOS.motivos.solicitud);
    // Ningún botón de guardar: ni «Enviar solicitud» ni «Solicitar traspaso» (se cierra con «Cancelar»).
    expect(a.localizadores).not.toContain('[data-solicitar]');
    expect(a.localizadores).not.toContain('[data-cerrar-traspaso]');
    expect(a.localizadores.filter((x) => x === '[data-enviar]')).toHaveLength(1);
    const sup = lib.paginas.supervisor;
    expect(sup.llenados).toEqual([['supervisor', 'Motivo del cierre', TEXTOS.motivos.cierre]]);
    expect(sup.localizadores).toContain('[data-con-diferencia]');
    expect(sup.localizadores).not.toContain('[data-cerrar-traspaso]');
  });

  it('cada traspaso se lee por la API justo antes de su captura', async () => {
    const { api } = await correrGuion({ argv: SOLO });
    const lecturas = (id) =>
      api.llamadas
        .filter((l) => l.metodo === 'GET' && l.ruta === `/inv/traspasos/${id}`)
        .map((l) => l.tomadas);
    // 06 y 11 (el autorizado: la 10.ª y la 12.ª captura); 07 y 12 (el enviado: la 11.ª y la 13.ª).
    expect(lecturas('traspaso-1')).toEqual([9, 11]);
    expect(lecturas('traspaso-2')).toEqual([10, 12]);
  });

  it('si el traspaso ya no está en su estado (otro lo cambió), no lo fotografía', async () => {
    const api = apiDelGuion({ red: [SEGUNDA], estadoLeido: 'cerrado' });
    await expect(correrGuion({ argv: SOLO, api })).rejects.toThrow(
      /traspaso a la otra sucursal autorizado: .*estado cerrado/,
    );
    expect(tomadas.map((x) => x.nombre)).not.toContain('06-traspaso-detalle');
    expect(tomadas).toHaveLength(9);
  });

  it('el ejemplo del central: solo lo recibe el navegador, tras las listas, y antes se comprueba que el servidor no tiene ninguna', async () => {
    const { api, lib, datos, s } = await correrGuion({ argv: SOLO });
    const a = lib.paginas.almacenista;
    expect(a.localizadores).toEqual(
      expect.arrayContaining([
        'app-solicitud-red-detalle',
        'app-recepcion-red-detalle',
        'app-existencia-red',
        '[data-crear-traspaso]',
        '[data-consultar]',
      ]),
    );
    // Nada del central se registra: ni recibir, ni crear el traspaso desde la solicitud.
    expect(a.localizadores).not.toContain('[data-recibir]');
    expect(a.botones.map((b) => b[1])).not.toContain('Registrar recepción');
    // Las cantidades de la recepción: todo menos una dañada del primero.
    const [l1, l2] = s.red.lineas.autorizado;
    expect(a.llenados).toEqual(
      expect.arrayContaining([
        ['almacenista', `En buen estado de ${l1.codigo}`, String(l1.cantidad - 1)],
        ['almacenista', `Dañado de ${l1.codigo}`, '1'],
        ['almacenista', `En buen estado de ${l2.codigo}`, String(l2.cantidad)],
      ]),
    );
    // Por la API, justo antes de 03 y 09: el servidor sigue sin solicitudes recibidas ni traspasos por recibir.
    for (const [captura, ruta] of Object.entries(LECTURAS_DEL_CENTRAL)) {
      const antes = CON_SEGUNDA.indexOf(captura);
      expect(
        api.llamadas.filter((l) => l.ruta === ruta).map((l) => l.tomadas),
        captura,
      ).toContain(ORDEN_CON_SEGUNDA.indexOf(captura));
      expect(antes).toBeGreaterThan(-1);
    }
    expect(datos.delCentral.cortadas).toEqual([]);
  });

  it('si el navegador intenta escribir en el ejemplo del central, no fotografía', async () => {
    const lib = libDeMentira();
    const original = lib.entrar;
    lib.entrar = vi.fn(async (...x) => {
      const r = await original(...x);
      // La página «intenta» recibir en cuanto se instala la ruta.
      const route = async (_patron, manejador) => {
        await manejador({
          request: () => ({
            url: () => `${ENTORNO.api}/inv/traspasos-entrantes/x/recibir`,
            method: () => 'POST',
          }),
          abort: async () => {},
          continue: async () => {},
          fulfill: async () => {},
        });
      };
      const p = new Proxy(r.p, { get: (t, k) => (k === 'route' ? route : t[k]) });
      return { ...r, p };
    });
    await expect(correrGuion({ argv: SOLO, lib })).rejects.toThrow(/intentó escribir/);
    expect(tomadas.map((x) => x.nombre)).not.toContain('03-solicitud-recibida');
  });

  it('si la otra sucursal no está en la red, no fotografía ni la primera lista', async () => {
    await expect(correrGuion({ argv: SOLO, api: apiDelGuion({ red: [] }) })).rejects.toThrow(
      /se esperaba solo «Refaccionaria Sucursal Norte»/,
    );
    expect(tomadas).toEqual([]);
  });
});

describe('comprobar', () => {
  const capturasDe = (
    extra = {},
    lista = capturasHabilitadas({ segundaSucursal: Boolean(extra.segundaSucursal) }),
  ) => {
    const debe = textosEsperados(extra);
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  const datosDelGuion = (extra = {}) => ({
    estados: Object.fromEntries(
      estadosDelGuion({
        capturas: capturasHabilitadas({ segundaSucursal: Boolean(extra.segundaSucursal) }),
      }).map((x) => [x, []]),
    ),
    ...(extra.segundaSucursal
      ? {
          delCentral: { servidas: [], cortadas: [] },
          sembrados: {
            autorizado: { id: 'traspaso-1', folio: 'TR-1' },
            enviado: { id: 'traspaso-2', folio: 'TR-2' },
          },
        }
      : {}),
  });
  /** La API del administrador después del recorrido. */
  const apiFinal = ({ red = [], filas = 0, traspasos = [] } = {}) => ({
    exigir: vi.fn(async (_es, _m, ruta) => {
      if (ruta === '/inv/sucursales-red') return red;
      if (ruta.startsWith('/inv/traspasos?')) return { datos: traspasos, total: traspasos.length };
      return pagina(filas);
    }),
  });
  const SEMBRADOS = [
    { id: 'traspaso-1', estado: 'autorizado' },
    { id: 'traspaso-2', estado: 'enviado' },
  ];
  const correr = async (capturas, e, { datos = datosDelGuion(e), api = apiFinal() } = {}) => {
    const desde = resultados.length;
    await comprobar({
      c: api,
      s: { admin: 'token-admin' },
      v: { datos: { ...datos, capturas } },
      extra: e,
    });
    return resultados.slice(desde);
  };

  it('cada captura que se toma tiene lo que debe mostrar, sin huecos', async () => {
    const sin = textosEsperados();
    expect(Object.keys(sin).sort()).toEqual([...ALCANZABLES].sort());
    const e = await siembraDelGuion(SOLO);
    const con = textosEsperados(e);
    expect(Object.keys(con).sort()).toEqual([...CON_SEGUNDA].sort());
    for (const [n, textos] of Object.entries(con)) {
      expect(textos.length, n).toBeGreaterThan(2);
      expect(textos.every(Boolean), n).toBe(true);
    }
    for (const n of Object.keys(PIDEN_SEGUNDA_SUCURSAL))
      expect(con[n], n).toContain(TEXTOS.sucursal.nombre);
  });

  it('sin la segunda sucursal: todo en verde con las capturas, los estados y lo que queda por la API', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(e), e);
    expect(r.filter((x) => !x.ok)).toEqual([]);
    expect(r.length).toBeGreaterThan(10);
  });

  it('con la segunda sucursal: todo en verde (la otra sucursal y sus dos traspasos, nada más)', async () => {
    const e = await siembraDelGuion(SOLO);
    const r = await correr(capturasDe(e), e, {
      api: apiFinal({ red: [e.segundaSucursal], traspasos: SEMBRADOS }),
    });
    expect(r.filter((x) => !x.ok)).toEqual([]);
    expect(r.length).toBeGreaterThan(25);
  });

  it('con la segunda sucursal: falla si un traspaso sembrado cambió, sobra otro o se guardó una solicitud', async () => {
    const e = await siembraDelGuion(SOLO);
    const r = await correr(capturasDe(e), e, {
      api: apiFinal({
        red: [e.segundaSucursal],
        filas: 1,
        traspasos: [
          { id: 'traspaso-1', estado: 'autorizado' },
          { id: 'traspaso-2', estado: 'cerrado' },
        ],
      }),
    });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      ...LISTAS.filter((x) => !x.deTraspasos).map(
        (x) => `Manual traspasos-red: después del recorrido, ${x.que} sin filas`,
      ),
      'Manual traspasos-red: después del recorrido, traspasos a sucursal: solo los sembrados',
    ]);
  });

  it('con la segunda sucursal: falla si no se tomó una, si una del central no muestra el ejemplo o si escribió', async () => {
    const e = await siembraDelGuion(SOLO);
    const sin12 = capturasDe(e).filter((x) => x.nombre !== '12-seguimiento-cerrar');
    const api = apiFinal({ red: [e.segundaSucursal], traspasos: SEMBRADOS });
    let r = await correr(sin12, e, { api });
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
    const capturas = capturasDe(e).map((x) =>
      x.nombre === '09-recibir-traspaso' ? { ...x, texto: 'Traspasos por recibir' } : x,
    );
    r = await correr(capturas, e, { api });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      `Manual traspasos-red · ${CARPETA}/09-recibir-traspaso: muestra lo que pide la ficha`,
    ]);
    const datos = datosDelGuion(e);
    datos.delCentral = { servidas: [], cortadas: ['POST /inv/traspasos-entrantes/x/recibir'] };
    r = await correr(capturasDe(e), e, { api, datos });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual traspasos-red: el ejemplo del central no escribió nada',
    ]);
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(e).slice(1), e);
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('sin la segunda sucursal: falla si se toma una que la pide o una del central', async () => {
    const e = await siembraDelGuion();
    for (const n of ['13-existencia-otras-sucursales', '02-solicitud-nueva']) {
      const otra = CAPTURAS.find((x) => x.nombre === n);
      const r = await correr([...capturasDe(e), { ...otra, texto: 'algo' }], e);
      expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
        'Manual traspasos-red: capturas tomadas (carpeta/nombre y ruta)',
        `Manual traspasos-red · ${CARPETA}/${n}: muestra lo que pide la ficha`,
      ]);
    }
  });

  it('falla si una pantalla no muestra lo esperado, un estado no se comprobó o el recorrido dejó algo', async () => {
    const e = await siembraDelGuion();
    const capturas = capturasDe(e);
    capturas[0] = { ...capturas[0], texto: 'Solicitudes a otras sucursales' };
    const datos = datosDelGuion();
    delete datos.estados['traspasos por recibir sin filas'];
    const r = await correr(capturas, e, {
      datos,
      api: apiFinal({
        red: [{ id: 'x' }],
        filas: 1,
        traspasos: [{ id: 'y', estado: 'solicitado' }],
      }),
    });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      `Manual traspasos-red · ${CARPETA}/01-solicitudes-lista: muestra lo que pide la ficha`,
      'Manual traspasos-red: estado «traspasos por recibir sin filas» comprobado por la API',
      'Manual traspasos-red: después del recorrido, sin otra sucursal',
      ...LISTAS.filter((x) => !x.deTraspasos).map(
        (x) => `Manual traspasos-red: después del recorrido, ${x.que} sin filas`,
      ),
      'Manual traspasos-red: después del recorrido, traspasos a sucursal: solo los sembrados',
    ]);
  });
});
