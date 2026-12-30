// IT-1299: el capítulo de Caja del recorrido `manual`. Corre en Node, sin navegador ni servidor: la API es de mentira, la
// página del guion también y `capturaManual` se reemplaza para anotar qué se capturó.
// AC-1299-1: la lista exacta de capturas (carpeta, nombre y cantidad: 10) y que ninguna siembra, nombre de archivo ni texto
// alternativo lleva una palabra prohibida (ni «de prueba»). Mutaciones que deben morir: quitar una captura de la lista (falla
// «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o dejar «de prueba» en un nombre sembrado (falla
// «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra con un texto mutado).
// AC-1299-3: cada estado se comprueba por la API antes de su captura, y los importes del corte cuadran al centavo con lo
// cobrado (en `preparar`, en el guion y en `comprobar`).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  ESTADOS_DEL_GUION,
  FALTANTE,
  FONDO,
  PENDIENTES,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  TEXTOS,
  comprobar,
  entornoDesechable,
  exigirEntornoDesechable,
  parteElectronica,
  planDelCorte,
  preparar,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-caja.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  ESPERAN_FICHA,
  capturasHabilitadas,
  capturasPendientes,
  centavosDe,
  clienteApi,
  problemasDeLaTablaDelCorte,
  problemasDePendientes,
  problemasDelEsperado,
  problemasDelTurnoAbierto,
  recorrerCaja,
  solicitudDelCorte,
  textoDeCentavos,
} from './navegador/manual-caja.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';

const tomadas = vi.hoisted(() => []);
vi.mock('./navegador/captura-manual.mjs', async (original) => ({
  ...(await original()),
  capturaManual: vi.fn(async (_p, o) => {
    tomadas.push(o);
    return o;
  }),
}));

const plan = planDeSiembra();
const MANUAL = fileURLToPath(new URL('../../../../docs/manual-usuario/', import.meta.url));

/** La tabla de la ficha IT-1299, tal cual: archivo (sin `.png`) y ruta. Todas en `caja/imagenes/`. */
const FICHA = [
  ['01-abrir-turno', '/caja/turno'],
  ['02-mi-turno', '/caja/turno'],
  ['03-pendientes-de-cobro', '/caja/pendientes'],
  ['04-cobrar-formas-de-pago', '/caja/pendientes'],
  ['05-pago-mixto', '/caja/pendientes'],
  ['06-retiro-autorizacion', '/caja/turno'],
  ['07-corte', '/caja/turno'],
  ['08-corte-diferencia', '/caja/turno'],
  ['09-turnos', '/caja/turnos'],
  ['10-cajas', '/caja/cajas'],
];
const nombres = (lista) => lista.map((x) => x.nombre);

describe('la lista de capturas (AC-1299-1)', () => {
  it('es exactamente la tabla de la ficha: carpeta, nombre y ruta, en orden', () => {
    expect(CAPTURAS.map((x) => [x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(10);
    expect(new Set(nombres(CAPTURAS)).size).toBe(10);
    expect(new Set(CAPTURAS.map((x) => x.carpeta))).toEqual(new Set(['caja']));
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman las 10 y ninguna espera otra ficha; una que la espere sale con su motivo', () => {
    expect(ESPERAN_FICHA).toEqual({});
    expect(nombres(capturasHabilitadas())).toEqual(FICHA.map((x) => x[0]));
    expect(capturasPendientes()).toEqual([]);
    const esperan = { '08-corte-diferencia': 'espera otra ficha' };
    expect(nombres(capturasHabilitadas({ esperan }))).not.toContain('08-corte-diferencia');
    expect(capturasHabilitadas({ esperan })).toHaveLength(9);
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'caja', nombre: '08-corte-diferencia', motivo: 'espera otra ficha' },
    ]);
  });

  it('son exactamente las imágenes que ya citan los capítulos de caja/ (ni falta ni sobra ninguna)', () => {
    const dir = join(MANUAL, 'caja');
    const citadas = new Set();
    for (const md of readdirSync(dir).filter((n) => n.endsWith('.md')))
      for (const m of readFileSync(join(dir, md), 'utf8').matchAll(/imagenes\/([^)\s"']+)\.png/g))
        citadas.add(m[1]);
    expect([...citadas].sort()).toEqual(nombres(CAPTURAS).sort());
  });

  it('el texto alternativo es el mismo con que el capítulo cita la imagen', () => {
    const dir = join(MANUAL, 'caja');
    const todo = readdirSync(dir)
      .filter((n) => n.endsWith('.md'))
      .map((n) => readFileSync(join(dir, n), 'utf8'))
      .join('\n');
    for (const x of CAPTURAS)
      expect(todo, x.nombre).toContain(`![${x.alt}](imagenes/${x.nombre}.png)`);
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const usados = [
      ...Object.values(PENDIENTES).map((i) => plan.clientes[i].nombre),
      ...plan.usuarios
        .filter((u) => ['cajero1', 'supervisor1'].includes(u.acceso))
        .flatMap((u) => [u.acceso, u.nombre]),
      ...plan.cajas.map((x) => x.nombre),
      plan.motivos.find((m) => m.clave === 'RET').descripcion,
    ];
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(),
      ...usados,
    ];
    expect(textos.length).toBeGreaterThan(40);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: { ...TEXTOS, cajaInactiva: { ...TEXTOS.cajaInactiva, nombre: 'Caja de prueba' } },
    });
    expect(mutado.filter(malo)).toEqual(['Caja de prueba']);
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual caja: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— Importes al centavo ———

describe('los importes del cobro y del corte', () => {
  it('centavosDe lee números y los textos de la pantalla; textoDeCentavos escribe como pide la captura', () => {
    expect(centavosDe(1234.5)).toBe(123450);
    expect(centavosDe('$1,234.50')).toBe(123450);
    expect(centavosDe('-$30.00')).toBe(-3000);
    expect(centavosDe('\u2212$30.00')).toBe(-3000);
    expect(centavosDe('treinta')).toBeNull();
    expect(textoDeCentavos(123450)).toBe('1234.50');
    expect(textoDeCentavos(-3005)).toBe('-30.05');
    expect(textoDeCentavos(7)).toBe('0.07');
  });

  it('el pago mixto: 60 % a la forma electrónica, en decenas, y el resto en efectivo, sin perder un centavo', () => {
    expect(parteElectronica(917.5)).toEqual({ electronica: 550, efectivo: 367.5 });
    expect(parteElectronica(0.1 + 0.2 + 99.7)).toEqual({ electronica: 60, efectivo: 40 });
    expect(() => parteElectronica(12)).toThrow(/no admite pago mixto/);
  });

  it('el corte espera el fondo más lo cobrado por forma y se declara el faltante en efectivo', () => {
    const formas = [
      { clave: 'efectivo', descripcion: 'Efectivo' },
      { clave: 'tarjeta', descripcion: 'Tarjeta' },
      { clave: 'transferencia', descripcion: 'Transferencia' },
    ];
    const corte = planDelCorte({
      formas,
      efectivo: formas[0],
      electronica: formas[1],
      fondo: 500,
      cobroEnEfectivo: 1385.1,
      mixto: { electronica: 550, efectivo: 367.2 },
      faltante: 30,
    });
    expect(corte).toEqual({
      faltante: 30,
      formas: [
        {
          clave: 'efectivo',
          descripcion: 'Efectivo',
          esperado: 2252.3,
          declarado: 2222.3,
          declaradoTexto: '2222.30',
        },
        {
          clave: 'tarjeta',
          descripcion: 'Tarjeta',
          esperado: 550,
          declarado: 550,
          declaradoTexto: '550.00',
        },
        {
          clave: 'transferencia',
          descripcion: 'Transferencia',
          esperado: 0,
          declarado: 0,
          declaradoTexto: '0.00',
        },
      ],
    });
  });
});

// ——— API de mentira para `preparar` ———

const FORMAS = [
  {
    clave: 'efectivo',
    descripcion: 'Efectivo',
    tipo: 'efectivo',
    requiereReferencia: false,
    activo: true,
  },
  {
    clave: 'tarjeta',
    descripcion: 'Tarjeta',
    tipo: 'electronico',
    requiereReferencia: true,
    activo: true,
  },
  {
    clave: 'transferencia',
    descripcion: 'Transferencia',
    tipo: 'electronico',
    requiereReferencia: true,
    activo: true,
  },
];
const permiso = (permiso, limite = null) => ({ permiso, limite });
const PERMISOS_CAJERO = [
  'pos.turno.abrir',
  'pos.cobro.registrar',
  'pos.movimiento.registrar',
  'pos.corte.realizar',
];
const PERMISOS_SUPERVISOR = [
  ...PERMISOS_CAJERO,
  'pos.movimiento.autorizar_retiro',
  'pos.corte.autorizar_diferencia',
  'core.sucursal.administrar',
];
/** Totales de los tres documentos pendientes (uno con centavos, para cuadrar al centavo). */
const TOTALES = [1385, 917.5, 640];

function apiDeMentira({
  turnoDelCajero = null,
  permisosDelCajero = PERMISOS_CAJERO,
  sinPendiente = null,
} = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const cajas = [
    { id: id(), clave: 'C1', nombre: 'Caja uno', activa: true, turnoAbierto: false, version: 1 },
    { id: id(), clave: 'C2', nombre: 'Caja dos', activa: true, turnoAbierto: true, version: 1 },
  ];
  const pendientes = Object.entries(PENDIENTES)
    .filter(([uso]) => uso !== sinPendiente)
    .map(([, i], k) => ({
      documentoId: id(),
      folio: `SUCS-${String(k + 1).padStart(5, '0')}`,
      cliente: { id: id(), nombre: plan.clientes[i].nombre },
      total: TOTALES[k],
      saldoPorPagar: TOTALES[k],
    }));
  // Otro pendiente (el de Ventas, si corrió): no lo toma.
  pendientes.push({
    documentoId: id(),
    folio: 'SUCS-00099',
    cliente: { id: id(), nombre: plan.clientes[12].nombre },
    total: 300,
    saldoPorPagar: 300,
  });
  let tolerancia = null;
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino] = ruta.split('?');
    if (metodo === 'POST' && camino === '/pos/cajas') {
      const x = { id: id(), activa: true, turnoAbierto: false, version: 1, ...cuerpo };
      cajas.push(x);
      return [201, x];
    }
    const m = /^\/pos\/cajas\/([^/]+)$/.exec(camino);
    if (metodo === 'PUT' && m) {
      const x = cajas.find((y) => y.id === m[1]);
      if (cuerpo.version !== x.version) return [409, null];
      Object.assign(x, { activa: cuerpo.activa, version: x.version + 1 });
      return [200, x];
    }
    if (metodo === 'PUT' && camino === '/core/parametros/pos.tolerancia_diferencia') {
      // Como el servidor: el parámetro es decimal; un texto da 422 (corrida 52706871421).
      if (typeof cuerpo.valor !== 'number')
        return [422, { codigo: 'core.parametro.tipo_invalido' }];
      tolerancia = cuerpo;
      return [200, { codigo: 'pos.tolerancia_diferencia', ...cuerpo }];
    }
    if (metodo === 'GET' && camino === '/pos/cajas') return [200, { datos: cajas }];
    if (metodo === 'GET' && camino === '/pos/turnos/actual')
      return token === 'token-cajero1' && turnoDelCajero ? [200, turnoDelCajero] : [404, null];
    if (metodo === 'GET' && camino === '/pos/pendientes-cobro') return [200, { datos: pendientes }];
    if (metodo === 'GET' && camino === '/core/catalogos/formas-pago')
      return [200, { datos: FORMAS }];
    if (metodo === 'GET' && camino === '/core/sesiones/permisos')
      return [
        200,
        {
          permisos: (token === 'token-cajero1' ? permisosDelCajero : PERMISOS_SUPERVISOR).map((p) =>
            permiso(p),
          ),
        },
      ];
    if (metodo === 'GET' && camino === '/pos/turnos' && ruta.includes('estado=cerrado'))
      return [200, { datos: [{ id: id() }, { id: id() }] }];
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
    async iniciarSesion(acceso) {
      llamadas.push({ metodo: 'POST', ruta: '/core/sesiones', cuerpo: { acceso } });
      return { token: `token-${acceso}` };
    },
  };
  return { c, llamadas, cajas, pendientes, tolerancia: () => tolerancia };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  const nombre = (acceso) => plan.usuarios.find((u) => u.acceso === acceso).nombre;
  return {
    admin: 'token-admin',
    motivos: { RET: 'motivo-ret' },
    usuarios: {
      cajero1: { acceso: 'cajero1', contrasena: 'x1', nombre: nombre('cajero1') },
      cajero2: { acceso: 'cajero2', contrasena: 'x2', nombre: nombre('cajero2') },
      supervisor1: { acceso: 'supervisor1', contrasena: 'x4', nombre: nombre('supervisor1') },
    },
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
      preparar(api.c, siembraComun(), {
        estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
  });

  it('deja la caja inactiva, comprueba cada estado por la API y entrega al guion los importes al centavo', async () => {
    const api = apiDeMentira();
    const x = await preparar(api.c, siembraComun(), { estado: ENTORNO });
    expect(verificarEstados(x.estados)).toEqual([]);
    // La caja inactiva: alta y desactivación por el administrador; ningún turno abierto por la API (lo abre la pantalla).
    expect(api.cajas.find((c) => c.clave === 'C3')).toMatchObject({
      nombre: 'Caja tres',
      activa: false,
    });
    expect(
      api.llamadas
        .filter((l) => l.metodo !== 'GET' && l.ruta !== '/core/sesiones')
        .map((l) => [l.metodo, l.ruta.replace(/[0-9a-f-]{36}/, ':id'), l.token]),
    ).toEqual([
      ['PUT', '/core/parametros/pos.tolerancia_diferencia', 'token-admin'],
      ['POST', '/pos/cajas', 'token-admin'],
      ['PUT', '/pos/cajas/:id', 'token-admin'],
    ]);
    // La tolerancia del corte queda en 0 en la sucursal: la diferencia de la captura 08 pide autorización.
    expect(api.tolerancia()).toEqual({ nivel: 'sucursal', valor: 0 });
    expect(api.llamadas.some((l) => l.ruta === '/pos/turnos' && l.metodo === 'POST')).toBe(false);
    // Los tres documentos de la siembra común, por cliente y en su uso; el de otro cliente no se toma.
    expect(x.pendientes.map((d) => [d.folio, d.cliente, d.total])).toEqual([
      ['SUCS-00001', plan.clientes[PENDIENTES.efectivo].nombre, 1385],
      ['SUCS-00002', plan.clientes[PENDIENTES.mixto].nombre, 917.5],
      ['SUCS-00003', plan.clientes[PENDIENTES.sinCobrar].nombre, 640],
    ]);
    // Lo que el guion escribe en la pantalla.
    expect(x.caja).toEqual({ clave: 'C1', nombre: 'Caja uno', etiqueta: 'C1 · Caja uno' });
    expect(x.fondo).toBe('500.00');
    expect(x.formas).toEqual({
      efectivo: { clave: 'efectivo', descripcion: 'Efectivo' },
      electronica: { clave: 'tarjeta', descripcion: 'Tarjeta' },
    });
    expect(x.cobros.mixto).toEqual({ electronica: '550.00', efectivo: '367.50' });
    expect(x.retiro).toEqual({
      importe: '700.00',
      motivo: plan.motivos.find((m) => m.clave === 'RET').descripcion,
      observaciones: TEXTOS.observacionesDelRetiro,
    });
    // El corte, al centavo: fondo + efectivo + la parte en efectivo del mixto; la tarjeta, su parte; el faltante en efectivo.
    const efectivo = centavosDe(FONDO) + centavosDe(1385) + centavosDe(367.5);
    expect(
      x.corte.formas.map((f) => [
        f.clave,
        centavosDe(f.esperado),
        centavosDe(f.declarado),
        f.declaradoTexto,
      ]),
    ).toEqual([
      [
        'efectivo',
        efectivo,
        efectivo - centavosDe(FALTANTE),
        textoDeCentavos(efectivo - centavosDe(FALTANTE)),
      ],
      ['tarjeta', 55000, 55000, '550.00'],
      ['transferencia', 0, 0, '0.00'],
    ]);
    expect(x.corte.faltante).toBe(FALTANTE);
    expect(x.personas.cajero).toEqual({
      acceso: 'cajero1',
      contrasena: 'x1',
      nombre: siembraComun().usuarios.cajero1.nombre,
    });
    expect(x.personas.supervisor.acceso).toBe('supervisor1');
    expect(x.tokenTerminal).toBe(ENTORNO.tokenTerminal);
  });

  it.each([
    [
      'el cajero ya tiene un turno abierto',
      { turnoDelCajero: { id: 't-1' } },
      /cajero1: ya tiene un turno abierto/,
    ],
    [
      'el cajero puede autorizar retiros (el retiro no pediría a otra persona)',
      { permisosDelCajero: [...PERMISOS_CAJERO, 'pos.movimiento.autorizar_retiro'] },
      /cajero1: tiene pos.movimiento.autorizar_retiro/,
    ],
    ['falta un documento pendiente', { sinPendiente: 'mixto' }, /documento pendiente \(mixto\)/],
  ])('falla si %s (AC-1299-3)', async (_q, opciones, error) => {
    const api = apiDeMentira(opciones);
    await expect(preparar(api.c, siembraComun(), { estado: ENTORNO })).rejects.toThrow(error);
  });
});

describe('verificarEstados', () => {
  const bueno = () => ({
    turnoDelCajero: null,
    permisosDelCajero: PERMISOS_CAJERO.map((p) => permiso(p)),
    permisosDelSupervisor: PERMISOS_SUPERVISOR.map((p) => permiso(p)),
    cajas: [
      { clave: 'C1', activa: true, turnoAbierto: false },
      { clave: 'C3', activa: false, turnoAbierto: false },
    ],
    pendientes: {
      efectivo: { total: 10, saldoPorPagar: 10 },
      mixto: { total: 20, saldoPorPagar: 20 },
      sinCobrar: { total: 30, saldoPorPagar: 30 },
    },
    turnosCerrados: 2,
    formas: { efectivo: FORMAS[0], electronica: FORMAS[1] },
    motivoDeRetiro: true,
  });
  it('sin problemas cuando todo está', () => expect(verificarEstados(bueno())).toEqual([]));
  it.each([
    ['ya tiene un turno abierto', (l) => (l.turnoDelCajero = 't-1')],
    ['le falta pos.corte.realizar', (l) => l.permisosDelCajero.pop()],
    [
      'tiene pos.corte.autorizar_diferencia',
      (l) => l.permisosDelCajero.push(permiso('pos.corte.autorizar_diferencia')),
    ],
    ['supervisor1: le falta core.sucursal.administrar', (l) => l.permisosDelSupervisor.pop()],
    [
      'su límite (10) no alcanza',
      (l) => (l.permisosDelSupervisor[5] = permiso('pos.corte.autorizar_diferencia', 10)),
    ],
    ['Caja uno: tiene un turno abierto', (l) => (l.cajas[0].turnoAbierto = true)],
    ['Caja tres: sigue activa', (l) => (l.cajas[1].activa = true)],
    ['Caja tres: no existe', (l) => l.cajas.pop()],
    ['documento pendiente (mixto): por cobrar', (l) => (l.pendientes.mixto.saldoPorPagar = 5)],
    ['turnos cerrados: 1', (l) => (l.turnosCerrados = 1)],
    ['ninguna electrónica', (l) => (l.formas.electronica = null)],
    ['motivo de retiro', (l) => (l.motivoDeRetiro = false)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
});

describe('las comprobaciones por la API del guion', () => {
  const cajero = 'Laura Méndez Ruiz';
  it('turno abierto: uno solo del cajero, en su caja y con su fondo', () => {
    const t = {
      cajero: { nombre: cajero },
      estado: 'abierto',
      caja: { clave: 'C1' },
      fondoInicial: 500,
    };
    const q = { cajero, caja: 'C1', fondo: '500.00' };
    expect(problemasDelTurnoAbierto([t], q)).toEqual([]);
    expect(problemasDelTurnoAbierto([], q)).toEqual([
      `turno abierto de ${cajero}: 0 (se esperaba 1)`,
    ]);
    expect(problemasDelTurnoAbierto([{ ...t, caja: { clave: 'C2' } }], q)[0]).toMatch(/caja C2/);
    expect(problemasDelTurnoAbierto([{ ...t, fondoInicial: 499.99 }], q)[0]).toMatch(
      /fondo 499.99/,
    );
  });
  it('documentos sin cobrar: cada uno con todo su total por cobrar', () => {
    const d = { documentoId: 'd1', folio: 'F1', total: 917.5 };
    expect(problemasDePendientes([{ documentoId: 'd1', saldoPorPagar: 917.5 }], [d])).toEqual([]);
    expect(problemasDePendientes([], [d])).toEqual([
      'documento sin cobrar F1: no está en Pendientes de cobro',
    ]);
    expect(problemasDePendientes([{ documentoId: 'd1', saldoPorPagar: 917.49 }], [d])).toHaveLength(
      1,
    );
  });
  it('esperado del turno: al centavo por forma, y ninguna forma de más', () => {
    const t = (esperado) => ({ resumen: { esperado } });
    const debe = [
      { clave: 'efectivo', importe: 2252.5 },
      { clave: 'tarjeta', importe: 550 },
      { clave: 'transferencia', importe: 0 },
    ];
    const bien = [
      { formaPagoId: 'efectivo', importe: 2252.5 },
      { formaPagoId: 'tarjeta', importe: 550 },
    ];
    expect(problemasDelEsperado(t(bien), debe)).toEqual([]);
    expect(problemasDelEsperado(t([{ ...bien[0], importe: 2252.49 }, bien[1]]), debe)).toEqual([
      'esperado en efectivo: 2252.49 (lo cobrado da 2252.5)',
    ]);
    expect(
      problemasDelEsperado(t([...bien, { formaPagoId: 'vales', importe: 1 }]), debe),
    ).toHaveLength(1);
    expect(problemasDelEsperado(null, debe)).toEqual(['turno: no se leyó']);
  });
  it('solicitud del corte: una sola pendiente, reservada, del cajero y por el faltante', () => {
    const a = {
      id: 's1',
      accion: 'pos.corte.autorizar_diferencia',
      documentoTipo: 'pos.turno',
      estado: 'pendiente',
      solicitante: { nombre: cajero },
      reservada: true,
      valorSolicitado: 30,
    };
    expect(
      solicitudDelCorte([a, { ...a, id: 'otra', accion: 'ven.descuento' }], {
        cajero,
        faltante: 30,
      }),
    ).toEqual({ problemas: [], id: 's1' });
    expect(solicitudDelCorte([], { cajero, faltante: 30 }).problemas[0]).toMatch(/0 pendientes/);
    expect(
      solicitudDelCorte([{ ...a, valorSolicitado: 20 }], { cajero, faltante: 30 }).problemas,
    ).toHaveLength(1);
    expect(
      solicitudDelCorte([{ ...a, reservada: false }], { cajero, faltante: 30 }).problemas,
    ).toHaveLength(1);
  });
  it('tabla «Turno cerrado»: esperado, contado y diferencia de cada forma, al centavo', () => {
    const corte = {
      formas: [
        { clave: 'efectivo', descripcion: 'Efectivo', esperado: 2252.5, declarado: 2222.5 },
        { clave: 'tarjeta', descripcion: 'Tarjeta', esperado: 550, declarado: 550 },
      ],
    };
    const filas = ['Efectivo\t$2,252.50\t$2,222.50\t-$30.00', 'Tarjeta\t$550.00\t$550.00\t$0.00'];
    expect(problemasDeLaTablaDelCorte(filas, corte)).toEqual([]);
    expect(problemasDeLaTablaDelCorte([filas[0]], corte)).toEqual([
      'tabla del corte: falta Tarjeta',
    ]);
    expect(
      problemasDeLaTablaDelCorte(['Efectivo\t$2,252.50\t$2,222.50\t-$29.99', filas[1]], corte),
    ).toHaveLength(1);
  });
  it('clienteApi: lleva la terminal, el token y la clave de idempotencia; la sesión da el token', async () => {
    const vistas = [];
    const f = vi.fn(async (url, o) => {
      vistas.push({ url, ...o });
      return { status: 200, text: async () => JSON.stringify({ tokens: { tokenAcceso: 'tk' } }) };
    });
    const a = clienteApi({ api: 'http://127.0.0.1:1/api/v1', tokenTerminal: 'term', fetch: f });
    expect(await a.sesion({ acceso: 'supervisor1', contrasena: 'secreta' })).toBe('tk');
    await a.exigir([200], 'GET', '/pos/turnos', { token: 'tk' });
    expect(vistas[0].headers['X-Dispositivo']).toBe('term');
    expect(vistas[0].headers['Idempotency-Key']).toBeTruthy();
    expect(vistas[1].headers).toMatchObject({ Authorization: 'Bearer tk' });
    expect(vistas[1].headers['Idempotency-Key']).toBeUndefined();
    f.mockResolvedValueOnce({ status: 401, text: async () => '' });
    await expect(a.sesion({ acceso: 'supervisor1', contrasena: 'secreta' })).rejects.toThrow(
      /^(?!.*secreta).*401/,
    );
  });
});

// ——— El guion, con una página y una API de mentira ———

/** Un localizador que acepta toda la cadena de Playwright que usa el guion y no hace nada. */
function localizador(filasDelCorte) {
  const l = {};
  for (const f of [
    'locator',
    'getByRole',
    'getByLabel',
    'getByText',
    'filter',
    'first',
    'last',
    'nth',
  ])
    l[f] = () => l;
  for (const f of ['click', 'fill', 'press', 'waitFor', 'scrollIntoViewIfNeeded'])
    l[f] = async () => {};
  l.count = async () => 0;
  l.allInnerTexts = async () => filasDelCorte;
  return l;
}
function paginaDeMentira(filasDelCorte) {
  const p = localizador(filasDelCorte);
  p.waitForURL = async () => {};
  p.waitForFunction = async () => {};
  return p;
}

async function siembraDelGuion() {
  const api = apiDeMentira();
  const extra = await preparar(api.c, siembraComun(), { estado: ENTORNO });
  return { ...extra, api: ENTORNO.api };
}

/** La tabla «Turno cerrado» que mostraría la pantalla para ese corte. */
const tablaDe = (corte) =>
  corte.formas.map((f) => {
    const $ = (c) =>
      `${c < 0 ? '-' : ''}$${textoDeCentavos(Math.abs(c)).replace(/\B(?=(\d{3})+\.)/g, ',')}`;
    const e = centavosDe(f.esperado);
    const d = centavosDe(f.declarado);
    return `${f.descripcion}\t${$(e)}\t${$(d)}\t${$(d - e)}`;
  });

/** La API del supervisor que ve el guion: el turno abierto, los pendientes, lo esperado y la solicitud de la diferencia. */
function apiDelGuion(s, { sinSolicitud = false, esperadoMal = false } = {}) {
  const llamadas = [];
  const turno = {
    id: 'turno-1',
    estado: 'abierto',
    cajero: { nombre: s.personas.cajero.nombre },
    caja: { clave: s.caja.clave },
    fondoInicial: Number(s.fondo),
    resumen: {
      esperado: s.corte.formas
        .filter((f) => f.esperado)
        .map((f) => ({ formaPagoId: f.clave, importe: f.esperado + (esperadoMal ? 0.01 : 0) })),
    },
  };
  const responder = (metodo, ruta) => {
    if (ruta.startsWith('/pos/turnos?estado=abierto')) return { datos: [turno] };
    if (ruta.startsWith('/pos/pendientes-cobro'))
      return { datos: s.pendientes.map((d) => ({ ...d, saldoPorPagar: d.total })) };
    if (ruta === '/pos/turnos/turno-1') return turno;
    if (ruta.startsWith('/core/autorizaciones?'))
      return {
        datos: sinSolicitud
          ? []
          : [
              {
                id: 'sol-1',
                accion: 'pos.corte.autorizar_diferencia',
                documentoTipo: 'pos.turno',
                estado: 'pendiente',
                reservada: true,
                solicitante: { nombre: s.personas.cajero.nombre },
                valorSolicitado: s.corte.faltante,
              },
            ],
      };
    if (metodo === 'POST' && ruta === '/core/autorizaciones/sol-1/aprobar') return null;
    throw new Error(`ruta inesperada ${metodo} ${ruta}`);
  };
  return {
    llamadas,
    sesion: vi.fn(async (u) => `token-api-${u.acceso}`),
    exigir: vi.fn(async (_esperados, metodo, ruta, o) => {
      llamadas.push({ metodo, ruta, token: o?.token, cuerpo: o?.cuerpo, tomadas: tomadas.length });
      return responder(metodo, ruta);
    }),
  };
}
const libDeMentira = (filas) => ({
  entrar: vi.fn(async () => ({ p: paginaDeMentira(filas) })),
  irA: vi.fn(async () => {}),
  paso: async (_n, f) => f(),
});

describe('el guion', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma exactamente las 10, con su carpeta, ruta y el perfil de escritorio, y anota cada estado comprobado', async () => {
    const s = await siembraDelGuion();
    const datos = {};
    const api = apiDelGuion(s);
    await recorrerCaja({
      navegador: {},
      siembra: s,
      datos,
      lib: libDeMentira(tablaDe(s.corte)),
      api,
    });
    expect(datos.capturadas).toEqual(nombres(CAPTURAS));
    expect(tomadas).toHaveLength(10);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.nombre === o.nombre);
      expect(o).toEqual({ perfil: 'escritorio', ruta: x.ruta, nombre: x.nombre, carpeta: 'caja' });
    }
    expect(Object.keys(datos.estados).sort()).toEqual([...ESTADOS_DEL_GUION].sort());
    expect(Object.values(datos.estados).flat()).toEqual([]);
    expect(datos.turnoId).toBe('turno-1');
  });

  it('comprueba por la API antes de cada captura de estado y autoriza la diferencia solo después de fotografiarla', async () => {
    const s = await siembraDelGuion();
    const api = apiDelGuion(s);
    await recorrerCaja({
      navegador: {},
      siembra: s,
      datos: {},
      lib: libDeMentira(tablaDe(s.corte)),
      api,
    });
    const antesDe = (ruta) => api.llamadas.find((l) => l.ruta.startsWith(ruta)).tomadas;
    // Capturas ya tomadas cuando se lee cada estado: el turno tras la 01, los pendientes tras la 02, lo esperado tras la 06
    // y la solicitud tras la 07 (es decir, justo antes de la 02, la 03, la 07 y la 08).
    expect(antesDe('/pos/turnos?estado=abierto')).toBe(1);
    expect(antesDe('/pos/pendientes-cobro')).toBe(2);
    expect(antesDe('/pos/turnos/turno-1')).toBe(6);
    expect(antesDe('/core/autorizaciones?')).toBe(7);
    const aprobar = api.llamadas.find((l) => l.metodo === 'POST');
    expect(aprobar).toMatchObject({
      ruta: '/core/autorizaciones/sol-1/aprobar',
      token: 'token-api-supervisor1',
      cuerpo: { motivo: TEXTOS.motivoDeLaAutorizacion },
      tomadas: 8,
    });
    // La API solo la usa el supervisor; nada se cobra ni se corta por la API.
    expect(api.sesion.mock.calls.map(([u]) => u.acceso)).toEqual(['supervisor1']);
    expect(api.llamadas.filter((l) => l.metodo !== 'GET')).toHaveLength(1);
  });

  it('se llega con clics: dos entradas (cajero y supervisor) y lo demás por el menú de Caja', async () => {
    const s = await siembraDelGuion();
    const lib = libDeMentira(tablaDe(s.corte));
    await recorrerCaja({ navegador: {}, siembra: s, datos: {}, lib, api: apiDelGuion(s) });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['cajero', 'cajero1'],
      ['supervisor', 'supervisor1'],
    ]);
    expect(lib.irA.mock.calls.map(([, a, b]) => `${a} > ${b}`)).toEqual([
      'Caja > Mi turno',
      'Caja > Pendientes de cobro',
      'Caja > Mi turno',
      'Caja > Turnos',
      'Caja > Cajas',
    ]);
  });

  it.each([
    [
      'sin la solicitud de la diferencia, no fotografía el corte con diferencia',
      { sinSolicitud: true },
      /corte con diferencia/,
      7,
    ],
    [
      'con lo esperado un centavo distinto, no fotografía el corte',
      { esperadoMal: true },
      /esperado del turno: esperado en efectivo/,
      6,
    ],
  ])('%s', async (_q, opciones, error, cuantas) => {
    const s = await siembraDelGuion();
    await expect(
      recorrerCaja({
        navegador: {},
        siembra: s,
        datos: {},
        lib: libDeMentira(tablaDe(s.corte)),
        api: apiDelGuion(s, opciones),
      }),
    ).rejects.toThrow(error);
    expect(tomadas).toHaveLength(cuantas);
  });

  it('si la tabla del turno cerrado no cuadra al centavo, el paso falla', async () => {
    const s = await siembraDelGuion();
    const tabla = tablaDe(s.corte);
    tabla[0] = tabla[0].replace(/-\$30\.00$/, '-$29.99');
    await expect(
      recorrerCaja({
        navegador: {},
        siembra: s,
        datos: {},
        lib: libDeMentira(tabla),
        api: apiDelGuion(s),
      }),
    ).rejects.toThrow(/tabla del corte/);
  });
});

describe('comprobar', () => {
  const capturasDe = (e, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e);
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  /** La API del administrador después del recorrido: el turno cerrado y los saldos de los tres documentos. */
  const apiFinal = (e, { abierto = false, sinCobrar = false } = {}) => ({
    exigir: vi.fn(async (_es, _m, ruta) => {
      if (ruta === '/pos/turnos/turno-1')
        return {
          estado: abierto ? 'abierto' : 'cerrado',
          resumen: {
            esperado: e.corte.formas.map((f) => ({ formaPagoId: f.clave, importe: f.esperado })),
          },
        };
      const d = e.pendientes.find((x) => ruta === `/ven/documentos/${x.documentoId}`);
      const cobrado = d && d !== e.pendientes[2] && !sinCobrar;
      return { saldoPorPagar: cobrado ? 0 : d.total };
    }),
  });
  const datosDelGuion = (e) => ({
    turnoId: 'turno-1',
    estados: Object.fromEntries(ESTADOS_DEL_GUION.map((x) => [x, []])),
    tablaDelCorte: tablaDe(e.corte),
  });
  const correr = async (capturas, e, { datos = datosDelGuion(e), api = apiFinal(e) } = {}) => {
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
    const debe = textosEsperados(await siembraDelGuion());
    expect(Object.keys(debe).sort()).toEqual(nombres(CAPTURAS).sort());
    for (const [n, textos] of Object.entries(debe)) {
      expect(textos.length, n).toBeGreaterThan(0);
      expect(textos.every(Boolean), n).toBe(true);
    }
  });

  it('todo en verde con las capturas, los estados y los importes del recorrido', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(e), e);
    expect(r.filter((x) => !x.ok)).toEqual([]);
    expect(r.length).toBeGreaterThan(15);
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const e = await siembraDelGuion();
    const r = await correr(capturasDe(e).slice(1), e);
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una pantalla no muestra lo esperado, un estado no se comprobó o el turno no quedó cerrado', async () => {
    const e = await siembraDelGuion();
    const capturas = capturasDe(e);
    capturas[0] = { ...capturas[0], texto: 'Mi turno' };
    const datos = datosDelGuion(e);
    delete datos.estados['corte con diferencia'];
    const r = await correr(capturas, e, {
      datos,
      api: apiFinal(e, { abierto: true, sinCobrar: true }),
    });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual caja · caja/01-abrir-turno: muestra lo que pide la ficha',
      'Manual caja: estado «corte con diferencia» comprobado por la API',
      'Manual caja: el turno del cajero quedó cerrado',
      'Manual caja: los dos documentos cobrados quedaron sin saldo y el tercero, sin cobrar',
    ]);
  });
});
