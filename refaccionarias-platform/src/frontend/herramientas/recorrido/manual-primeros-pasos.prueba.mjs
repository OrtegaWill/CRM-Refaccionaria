// IT-1312: el capítulo de Primeros pasos del recorrido `manual` (capítulos `primeros-pasos/` y `configuracion/` del manual). Corre
// en Node, sin navegador ni servidor: la API y la base son de mentira, la página del guion también y `capturaManual` se reemplaza
// para anotar qué se capturó.
// AC-1312-1: la lista exacta de capturas (carpeta, nombre y cantidad: 9 + 6, ninguna †; tres apagadas con su motivo) y que ninguna
// siembra, nombre de archivo ni texto alternativo lleva una palabra prohibida (ni «de prueba»). Mutaciones que deben morir: quitar
// una captura de la lista (falla «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o dejar «de prueba»
// en un nombre sembrado (falla «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra con un texto mutado).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  AVISOS_DE_TAREA,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  SQL_PARAMETROS_SIN_MARCA,
  TEXTOS,
  comprobar,
  entornoDesechable,
  exigirEntornoDesechable,
  masDias,
  preparar,
  rolDelEncargado,
  sqlAvisoDeTarea,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-primeros-pasos.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  CONSOLA_403,
  CON_DATOS_ILUSTRATIVOS,
  CON_PC,
  EJEMPLO_DE_LICENCIA,
  EJEMPLO_DE_VERSIONES,
  MARCADORES,
  PIE_DE_DATOS_ILUSTRATIVOS,
  RUTAS_DEL_EJEMPLO,
  rutaDelEjemplo,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  OTRA_PC,
  capturasDeLaCorrida,
  capturasHabilitadas,
  capturasPendientes,
  recorrerPrimerosPasos,
} from './navegador/manual-primeros-pasos.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';

const tomadas = vi.hoisted(() => []);
// La captura de mentira deja un `.txt` de verdad en una carpeta temporal: el guion le agrega el pie a 05 y 06 (IT-1450).
const hechas = vi.hoisted(() => []);
vi.mock('./navegador/captura-manual.mjs', async (original) => {
  const { mkdtempSync, writeFileSync } = await import('node:fs');
  const { tmpdir } = await import('node:os');
  const { join: unir } = await import('node:path');
  const dir = mkdtempSync(unir(tmpdir(), 'manual-pp-'));
  return {
    ...(await original()),
    capturaManual: vi.fn(async (_p, o) => {
      tomadas.push(o);
      const archivo = unir(dir, `${o.carpeta}-${o.nombre}.png`);
      writeFileSync(archivo.replace(/\.png$/, '.txt'), 'texto visible\n');
      const hecha = { ...o, archivo, texto: 'texto visible\n' };
      hechas.push(hecha);
      return hecha;
    }),
  };
});

const plan = planDeSiembra();
const MANUAL = fileURLToPath(new URL('../../../../docs/manual-usuario/', import.meta.url));
const APP = fileURLToPath(new URL('../../aplicacion/src/app/', import.meta.url));

/** La tabla de la ficha IT-1312, tal cual: carpeta, archivo (sin `.png`) y el texto alternativo que cita el capítulo. */
const FICHA = [
  [
    'primeros-pasos',
    '01-inicio-sesion',
    'Pantalla para iniciar sesión con los campos de usuario y contraseña',
  ],
  ['primeros-pasos', '02-cambio-de-contrasena', 'Cuadro para cambiar la contraseña'],
  ['primeros-pasos', '03-inicio-tablero', 'Pantalla Inicio con indicadores y accesos rápidos'],
  ['primeros-pasos', '04-riel-y-encabezado', 'Menú de la izquierda y barra superior'],
  ['primeros-pasos', '05-paleta-de-comandos', 'Ventana de comandos con la lista filtrada'],
  ['primeros-pasos', '06-avisos', 'Panel de avisos'],
  ['primeros-pasos', '07-pc-no-autorizada', 'Aviso de PC no autorizada'],
  ['primeros-pasos', '08-modulo-no-disponible', 'Aviso de que la PC no abre ese módulo'],
  ['primeros-pasos', '09-pantalla-bloqueada', 'Pantalla bloqueada'],
  ['configuracion', '01-parametros', 'Lista de parámetros con su valor efectivo y su nivel'],
  ['configuracion', '02-motivos', 'Catálogos generales con el catálogo de motivos'],
  ['configuracion', '03-series', 'Series de folios de la sucursal'],
  ['configuracion', '04-modulos', 'Lista de módulos con su estado y dependencias'],
  ['configuracion', '05-licencia', 'Licencia instalada con sus derechos'],
  ['configuracion', '06-versiones-en-espera', 'Versiones de precios en espera'],
];
const CARPETAS = ['primeros-pasos', 'configuracion'];
const APAGADAS = ['08-modulo-no-disponible'];
const nombres = (lista) => lista.map((x) => x.nombre);
const conCarpeta = (lista) => lista.map((x) => `${x.carpeta}/${x.nombre}`);
const leerCapitulo = (carpeta) =>
  readdirSync(join(MANUAL, carpeta))
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(MANUAL, carpeta, n), 'utf8'))
    .join('\n');

describe('la lista de capturas (AC-1312-1)', () => {
  it('es exactamente la tabla de la ficha: carpeta, nombre y texto alternativo, en orden, sin †', () => {
    expect(CAPTURAS.map((x) => [x.carpeta, x.nombre, x.alt])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(15);
    expect(new Set(conCarpeta(CAPTURAS)).size).toBe(15);
    // Los nombres no se repiten ni entre carpetas: `textosEsperados` los usa como clave.
    expect(new Set(nombres(CAPTURAS)).size).toBe(15);
    expect(CAPTURAS.some((x) => x.daga)).toBe(false);
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman 14: ninguna †; 08 queda pendiente con su motivo (IT-1450: 05 y 06 ya se toman)', () => {
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    expect(Object.keys(ESPERAN_FICHA).sort()).toEqual([...APAGADAS].sort());
    for (const motivo of Object.values(ESPERAN_FICHA)) expect(motivo.length).toBeGreaterThan(20);
    expect(conCarpeta(capturasHabilitadas())).toEqual(
      FICHA.filter((x) => !APAGADAS.includes(x[1])).map((x) => `${x[0]}/${x[1]}`),
    );
    expect(capturasPendientes().map((x) => `${x.carpeta}/${x.nombre}`)).toEqual([
      'primeros-pasos/08-modulo-no-disponible',
    ]);
    const porCarpeta = (c) => capturasHabilitadas().filter((x) => x.carpeta === c).length;
    expect(CARPETAS.map(porCarpeta)).toEqual([8, 6]);
  });

  it('IT-1407 (AC-1407-2): con la bandera de PCs solo 08; sin ella 08 sigue pendiente con su motivo', () => {
    expect(CON_PC).toEqual(['08-modulo-no-disponible']);
    expect(nombres(capturasDeLaCorrida({ pcConParDeClaves: true }))).toEqual([
      '08-modulo-no-disponible',
    ]);
    expect(capturasDeLaCorrida({ pcConParDeClaves: false })).toEqual(capturasHabilitadas());
    expect(capturasDeLaCorrida()).toEqual(capturasHabilitadas());
    expect(ESPERAN_FICHA['08-modulo-no-disponible']).toMatch(/pcConParDeClaves/);
    // IT-1450: 05 y 06 se toman en la corrida sin la bandera, no en la de la PC.
    expect(nombres(capturasDeLaCorrida({ pcConParDeClaves: false }))).toEqual(
      expect.arrayContaining(CON_DATOS_ILUSTRATIVOS),
    );
    expect(nombres(capturasDeLaCorrida({ pcConParDeClaves: true }))).not.toContain('05-licencia');
  });

  it('la PC sembrada es de almacén (no admite Venta) y su nombre no lleva palabras prohibidas', () => {
    expect(TEXTOS.pc).toEqual({ nombre: 'Almacén de la sucursal', tipo: 'almacen' });
    expect(buscarPalabrasProhibidas(TEXTOS.pc.nombre)).toEqual([]);
  });

  it('con todas encendidas se tomarían las 15', () => {
    expect(capturasHabilitadas({ esperan: {} })).toHaveLength(15);
    expect(capturasPendientes({ esperan: {} })).toEqual([]);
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

  it('el texto alternativo es el que trae la ficha y con el que el capítulo cita la imagen', () => {
    for (const x of CAPTURAS)
      expect(leerCapitulo(x.carpeta), `${x.carpeta}/${x.nombre}`).toContain(
        `![${x.alt}](imagenes/${x.nombre}.png)`,
      );
  });

  it('cada ruta existe en las rutas de la aplicación', () => {
    const app = readFileSync(join(APP, 'app.routes.ts'), 'utf8');
    const inv = readFileSync(join(APP, 'inventarios/rutas.ts'), 'utf8');
    for (const x of CAPTURAS) {
      if (x.ruta === '/') continue; // la de inicio de sesión, Inicio y lo que se abre encima
      if (x.ruta.startsWith('/administracion/'))
        expect(app, x.ruta).toMatch(
          new RegExp(`path: '${x.ruta.replace('/administracion/', '')}'`),
        );
      else if (x.ruta.startsWith('/existencias/')) {
        expect(inv).toMatch(/path: 'existencias'/);
        expect(inv, x.ruta).toMatch(new RegExp(`ruta: '${x.ruta.replace('/existencias/', '')}'`));
      } else expect(app, x.ruta).toMatch(new RegExp(`path: '${x.ruta.slice(1)}'`));
    }
    expect(app).toMatch(/path: '',\s*pathMatch: 'full'/);
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(),
      ...Object.values(ESPERAN_FICHA),
      OTRA_PC,
      PIE_DE_DATOS_ILUSTRATIVOS,
      ...Object.values(MARCADORES),
    ];
    expect(textos.length).toBeGreaterThan(60);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: { ...TEXTOS, encargado: { ...TEXTOS.encargado, nombre: 'Encargada de prueba' } },
    });
    expect(mutado.filter(malo)).toEqual(['Encargada de prueba']);
  });
});

describe('lo que se siembra', () => {
  it('el encargado es una persona nueva, con la copia del rol Administrador de empresa de la siembra común', () => {
    expect(plan.usuarios.map((u) => u.acceso)).not.toContain(TEXTOS.encargado.acceso);
    expect(plan.usuarios.map((u) => u.nombre)).not.toContain(TEXTOS.encargado.nombre);
    expect(rolDelEncargado(plan)).toBe(
      plan.roles.find((r) => r.origen === 'Administrador de empresa').nombre,
    );
    for (const [, i] of TEXTOS.tareas) expect(plan.clientes[i], `cliente ${i}`).toBeDefined();
    expect(TEXTOS.tareas.filter(([, , d]) => d < 0)).toHaveLength(1);
    expect(TEXTOS.tareas.filter(([, , d]) => d === 0)).toHaveLength(1);
  });

  it('masDias suma y resta en el calendario, y rechaza lo que no es fecha', () => {
    expect(masDias('2026-12-30', 2)).toBe('2027-01-01');
    expect(masDias('2026-03-01', -2)).toBe('2026-02-27');
    expect(() => masDias("2026-12-30'; DROP", 1)).toThrow(/Fecha inesperada/);
  });

  it('el aviso de una tarea se escribe como la tarea programada de CRM y sin repetirse', () => {
    const tarea = '0194a3b2-0000-7000-8000-000000000001';
    const aviso = '0194a3b2-0000-7000-8000-0000000000aa';
    for (const [clase, a] of Object.entries(AVISOS_DE_TAREA)) {
      const q = sqlAvisoDeTarea(tarea, clase, aviso);
      expect(q).toContain('START TRANSACTION');
      expect(q).toMatch(
        /FOR UPDATE[\s\S]*INSERT INTO core_aviso[\s\S]*UPDATE crm_tarea[\s\S]*COMMIT/,
      );
      expect(q).toContain(`'${a.tipo}', '${a.titulo}'`);
      expect(q).toContain(`'${a.severidad}'`);
      expect(q).toContain(`'${a.tipo}:', BIN_TO_UUID(t.id)`);
      // No repite: ni con la marca de esa fecha ni con el aviso ya escrito.
      expect(q).toContain(`(t.${a.marca} IS NULL OR t.${a.marca} <> t.fecha_compromiso)`);
      expect(q).toContain('NOT EXISTS (SELECT 1 FROM core_aviso x');
      expect(q).toContain(`SET ${a.marca} = fecha_compromiso`);
      expect(q).toContain(`UUID_TO_BIN('${tarea}')`);
    }
    expect(AVISOS_DE_TAREA.vencida.severidad).toBe('atencion');
    expect(AVISOS_DE_TAREA.porVencer.severidad).toBe('info');
    expect(() => sqlAvisoDeTarea("x'); DROP TABLE core_aviso; --", 'vencida')).toThrow(
      /Identificador inesperado/,
    );
    expect(() => sqlAvisoDeTarea(tarea, 'otra')).toThrow(/desconocido/);
  });

  it('los textos del aviso son los de la tarea programada de CRM (Recordatorios.cs y DeclaracionCrm.cs)', () => {
    const crm = fileURLToPath(new URL('../../../backend/Modulos/Crm/', import.meta.url));
    const recordatorios = readFileSync(join(crm, 'Crm.Aplicacion/Recordatorios.cs'), 'utf8');
    const declaracion = readFileSync(join(crm, 'Crm.Contratos/DeclaracionCrm.cs'), 'utf8');
    for (const a of Object.values(AVISOS_DE_TAREA)) {
      expect(declaracion).toContain(`"${a.tipo}"`);
      expect(recordatorios).toContain(`"${a.titulo}", "${a.mensaje}{0}."`);
      expect(recordatorios).toContain(`"${a.marca}"`);
    }
    expect(declaracion).toContain('EnlaceTarea = "crm.tarea"');
  });

  it('la marca que se quita es la que trae la migración de los parámetros de CORE', () => {
    const migracion = readFileSync(
      fileURLToPath(
        new URL(
          '../../../../database/migrations/core/0005_autorizaciones_bitacora_configuracion.sql',
          import.meta.url,
        ),
      ),
      'utf8',
    );
    expect(migracion).toMatch(/core_parametro_definicion[\s\S]*\(valor de prueba\)\./);
    expect(SQL_PARAMETROS_SIN_MARCA.join(' ')).toContain("' (valor de prueba)'");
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
      /^Manual primeros pasos: .*entorno desechable/,
    );
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API y base de mentira para `preparar` ———

const HOY = '2026-12-30';
const hex = (id) => id.toLowerCase();

function apiDeMentira({
  yaAvisado = false,
  sinRol = false,
  adminSinCrm = false,
  licencia = 'sin_licencia',
  versiones = 0,
  adminSinLicencia = false,
} = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const consultas = [];
  const usuarios = new Map();
  const tareas = [];
  const avisos = [];
  const rol = { id: id(), nombre: rolDelEncargado(plan) };
  let descripcion = 'Minutos que vive una solicitud (valor de prueba).';
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino] = ruta.split('?');
    let x;
    if (metodo === 'GET' && camino === '/core/roles')
      return [200, { datos: sinRol ? [] : [{ id: id(), nombre: 'Otro' }, rol] }];
    if (metodo === 'POST' && camino === '/core/usuarios') {
      const u = { id: id(), ...cuerpo, debeCambiarContrasena: true, contrasenaTemporal: 'Tm9x' };
      usuarios.set(u.id, u);
      return [201, u];
    }
    if ((x = /^\/core\/usuarios\/([^/]+)\/asignaciones$/.exec(camino))) {
      usuarios.get(x[1]).asignacion = cuerpo;
      return [201, { id: id() }];
    }
    if ((x = /^\/core\/usuarios\/([^/]+)$/.exec(camino))) {
      const u = usuarios.get(x[1]);
      return [200, { id: u.id, debeCambiarContrasena: u.debeCambiarContrasena }];
    }
    if (camino === '/crm/pendientes')
      return adminSinCrm && token === 'token-admin'
        ? [403, { codigo: 'core.permiso.denegado' }]
        : [200, { fecha: HOY }];
    if (metodo === 'POST' && camino === '/crm/tareas') {
      const t = { id: id(), ...cuerpo, estado: 'abierta' };
      tareas.push(t);
      return [201, t];
    }
    if (camino === '/core/parametros')
      return [200, { datos: [{ codigo: 'core.autorizacion.vigencia_minutos', descripcion }] }];
    if (camino === '/core/catalogos/motivos')
      return [200, { datos: [{ clave: 'ENT', descripcion: 'Existencia inicial' }] }];
    if (camino === '/core/series') return [200, { datos: [{ prefijo: 'V' }] }];
    if (camino === '/core/modulos') return [200, [{ codigo: 'core', nombre: 'Núcleo' }]];
    if (metodo === 'GET' && camino === '/core/licencia')
      return adminSinLicencia && token === 'token-admin'
        ? [403, { codigo: 'core.permiso.denegado' }]
        : [200, { estado: licencia, numero: null, derechos: [] }];
    if (metodo === 'GET' && camino === '/syn/versiones/en-espera')
      return [
        200,
        {
          umbralPct: null,
          elementos: Array.from({ length: versiones }, (_, i) => ({ numero: i + 1 })),
        },
      ];
    if (metodo === 'POST' && camino === '/syn/dispositivos') return [201, { id: id(), ...cuerpo }];
    if (metodo === 'POST' && /^\/syn\/dispositivos\/[^/]+\/codigo$/.test(camino))
      return [201, { codigo: '12345678' }];
    return [500, { ruta }];
  };
  /** La base: solo lo que este capítulo pide (cambiar la fecha, escribir el aviso, quitar la marca, contar). */
  const sql = (q) => {
    consultas.push(q);
    let x;
    if (
      (x =
        /^UPDATE crm_tarea SET fecha_compromiso = '([^']+)' WHERE id = UUID_TO_BIN\('([^']+)'\)$/.exec(
          q,
        ))
    ) {
      tareas.find((t) => hex(t.id) === x[2]).fechaCompromiso = x[1];
      return [];
    }
    if (q.includes('INSERT INTO core_aviso')) {
      const tarea = tareas.find((t) => q.includes(`UUID_TO_BIN('${hex(t.id)}')`));
      const tipo = /'(crm\.tarea\.[a-z_]+)', '/.exec(q)[1];
      if (!yaAvisado) avisos.push({ tipo, destino: tarea.responsableId });
      return [];
    }
    if (q.startsWith('UPDATE core_parametro_definicion')) {
      descripcion = descripcion.replace(' (valor de prueba)', '');
      return [];
    }
    if (q.startsWith('SELECT COUNT(*)') && q.includes('FROM crm_tarea')) {
      const u = /UUID_TO_BIN\('([^']+)'\)/.exec(q)[1];
      const mias = tareas.filter((t) => hex(t.responsableId) === u && t.estado === 'abierta');
      return [[String(mias.length), String(mias.filter((t) => t.fechaCompromiso < HOY).length)]];
    }
    if (q.startsWith('SELECT tipo FROM core_aviso')) {
      const u = /UUID_TO_BIN\('([^']+)'\)/.exec(q)[1];
      return avisos.filter((a) => hex(a.destino) === u).map((a) => [a.tipo]);
    }
    throw new Error('Consulta inesperada: ' + q.slice(0, 120));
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
  return { c, sql, llamadas, consultas, usuarios, tareas, avisos, rol };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  return {
    admin: 'token-admin',
    empresaId: id(),
    negocio: plan.negocio,
    clientes: plan.clientes.map((x) => ({ id: id(), nombre: x.nombre })),
    usuarios: { supervisor1: { acceso: 'supervisor1', contrasena: 'x4' } },
  };
}
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};

describe('preparar', () => {
  it('se niega fuera del entorno desechable sin llamar a la API ni a la base', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(api.c, siembraComun(), {
        estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
        sql: api.sql,
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
    expect(api.consultas).toEqual([]);
  });

  it('deja cada estado de los dos capítulos, lo comprueba y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const s = siembraComun();
    const x = await preparar(api.c, s, { estado: ENTORNO, sql: api.sql, contrasenaNueva: 'Nv7k' });
    expect(verificarEstados(x.estados)).toEqual([]);
    // La persona nueva, con la copia del rol y alcance de empresa; su contraseña temporal no se cambió.
    const [u] = [...api.usuarios.values()];
    expect(u).toMatchObject({
      nombreAcceso: TEXTOS.encargado.acceso,
      nombre: TEXTOS.encargado.nombre,
      debeCambiarContrasena: true,
      asignacion: { rolId: api.rol.id, tipoAlcance: 'empresa', alcanceId: s.empresaId },
    });
    expect(api.llamadas.some((l) => l.ruta === '/core/sesiones/contrasena')).toBe(false);
    expect(x.encargado).toEqual({ acceso: 'encargado1', temporal: 'Tm9x', nueva: 'Nv7k' });
    // Las tareas, a su cargo y para clientes de la siembra; la vencida, dos días atrás en la base.
    expect(api.tareas.map((t) => [t.responsableId, t.fechaCompromiso])).toEqual([
      [u.id, HOY],
      [u.id, masDias(HOY, -2)],
    ]);
    expect(api.tareas.map((t) => t.terceroId)).toEqual(
      TEXTOS.tareas.map(([, i]) => s.clientes[i].id),
    );
    // Un aviso por tarea, de su clase, y la descripción de los parámetros sin la marca.
    expect([...x.estados.avisos].sort()).toEqual(['crm.tarea.por_vencer', 'crm.tarea.vencida']);
    expect(x.estados.parametros.prohibidas).toEqual([]);
    // Lo que recibe el guion.
    expect(x.supervisor).toEqual({ acceso: 'supervisor1', contrasena: 'x4' });
    expect(x.motivo).toBe('Existencia inicial');
    expect(x.avisos).toEqual(['Tarea por vencer', 'Tarea vencida']);
    expect(x.filtroDeComandos).toBe(TEXTOS.filtroDeComandos);
    expect(x.negocio.empresa).toBe(plan.negocio.empresa);
    // Nada de lo que leen los demás capítulos cambia: ningún parámetro, rol, módulo ni serie por la API.
    const escrituras = api.llamadas.filter((l) => l.metodo !== 'GET').map((l) => l.ruta);
    expect(escrituras.filter((r) => /parametros|roles|modulos|series/.test(r))).toEqual([]);
  });

  it('IT-1407: sin la bandera no registra ninguna PC; con ella, la de almacén con su código', async () => {
    const sin = apiDeMentira();
    const x = await preparar(sin.c, siembraComun(), {
      estado: ENTORNO,
      sql: sin.sql,
      pcConParDeClaves: false,
    });
    // Solo la lectura de versiones en espera (IT-1450); ninguna PC.
    expect(sin.llamadas.filter((l) => l.ruta.startsWith('/syn/')).map((l) => l.ruta)).toEqual([
      '/syn/versiones/en-espera',
    ]);
    expect(x).not.toHaveProperty('pc');
    expect(x).not.toHaveProperty('pcConParDeClaves');
    const con = apiDeMentira();
    const y = await preparar(con.c, siembraComun(), {
      estado: ENTORNO,
      sql: con.sql,
      pcConParDeClaves: true,
    });
    const alta = con.llamadas.find((l) => l.ruta === '/syn/dispositivos');
    expect(alta.cuerpo).toEqual({ nombre: 'Almacén de la sucursal', tipo: 'almacen' });
    expect(y.pc).toEqual({ nombre: 'Almacén de la sucursal', codigo: '12345678' });
    expect(y.pcConParDeClaves).toBe(true);
  });

  it('falla si un estado no se alcanza (AC-1312-3): sin avisos en la bandeja', async () => {
    const api = apiDeMentira({ yaAvisado: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql }),
    ).rejects.toThrow(/estados no alcanzados: .*falta «Tarea por vencer»/);
  });

  it('si el administrador no tiene permiso de seguimiento, la fecha la pide el supervisor', async () => {
    const api = apiDeMentira({ adminSinCrm: true });
    const x = await preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql });
    expect(verificarEstados(x.estados)).toEqual([]);
    const pendientes = api.llamadas.filter((l) => l.ruta === '/crm/pendientes');
    expect(pendientes.map((l) => l.token)).toEqual(['token-admin', 'token-supervisor1']);
  });

  it('IT-1450: lee por la API que el servidor real sigue sin licencia y sin versiones en espera', async () => {
    const api = apiDeMentira();
    const x = await preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql });
    expect(x.estados.servidorReal).toEqual({ licencia: 'sin_licencia', versionesEnEspera: 0 });
    // Solo lecturas en esas rutas.
    expect(
      api.llamadas.filter((l) => /licencia|versiones/.test(l.ruta)).map((l) => l.metodo),
    ).toEqual(['GET', 'GET']);
  });

  it.each([
    ['con licencia', { licencia: 'activa' }, /no está sin licencia/],
    ['con una versión en espera', { versiones: 1 }, /tiene versiones en espera/],
  ])('IT-1450: falla si el servidor real está %s', async (_n, o, error) => {
    const api = apiDeMentira(o);
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql }),
    ).rejects.toThrow(error);
  });

  it('IT-1450: si el administrador no puede leer la licencia, la lee el supervisor', async () => {
    const api = apiDeMentira({ adminSinLicencia: true });
    const x = await preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql });
    expect(x.estados.servidorReal.licencia).toBe('sin_licencia');
    const lecturas = api.llamadas.filter((l) => l.ruta === '/core/licencia');
    expect(lecturas.map((l) => l.token)).toEqual(['token-admin', 'token-supervisor1']);
  });

  it('falla si la siembra común no dejó la copia del rol', async () => {
    const api = apiDeMentira({ sinRol: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql }),
    ).rejects.toThrow(/Falta el rol/);
  });
});

describe('verificarEstados', () => {
  const bueno = () => ({
    encargado: { debeCambiar: true },
    tareas: { abiertas: 2, vencidas: 1 },
    avisos: ['crm.tarea.por_vencer', 'crm.tarea.vencida'],
    parametros: { total: 40, prohibidas: [] },
    motivos: { total: 9, prohibidas: [] },
    series: 8,
    modulos: { total: 14, prohibidas: [] },
    servidorReal: { licencia: 'sin_licencia', versionesEnEspera: 0 },
  });
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno())).toEqual([]);
  });
  it.each([
    ['no pide cambiar la contraseña', (l) => (l.encargado.debeCambiar = false)],
    ['tareas abiertas', (l) => (l.tareas.abiertas = 1)],
    ['tareas vencidas', (l) => (l.tareas.vencidas = 0)],
    ['falta «Tarea vencida»', (l) => (l.avisos = ['crm.tarea.por_vencer'])],
    ['parámetros:', (l) => (l.parametros.total = 0)],
    ['parámetros con palabras prohibidas', (l) => (l.parametros.prohibidas = ['x de prueba'])],
    ['motivos activos', (l) => (l.motivos.total = 0)],
    ['series de folios', (l) => (l.series = 0)],
    ['módulos con palabras prohibidas', (l) => (l.modulos.prohibidas = ['demo'])],
    ['no está sin licencia', (l) => (l.servidorReal.licencia = 'activa')],
    ['no está sin licencia', (l) => delete l.servidorReal],
    ['tiene versiones en espera', (l) => (l.servidorReal.versionesEnEspera = 2)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
});

describe('IT-1450: los datos ilustrativos de Licencia y Versiones en espera', () => {
  const AHORA = Date.parse('2026-12-31T12:00:00Z');
  const peticion = (metodo, url) => {
    const r = { hecho: null };
    r.request = () => ({ method: () => metodo, url: () => url });
    r.fulfill = async (o) => (r.hecho = ['fulfill', o]);
    r.abort = async () => (r.hecho = ['abort']);
    r.continue = async () => (r.hecho = ['continue']);
    return r;
  };
  const API = 'http://127.0.0.1:41234/api/v1';

  it('responde solo GET /core/licencia y GET /syn/versiones/en-espera; corta todo lo demás de esas rutas', async () => {
    const respuestas = {
      licencia: EJEMPLO_DE_LICENCIA(AHORA),
      versiones: EJEMPLO_DE_VERSIONES(AHORA),
    };
    const registro = {};
    const f = rutaDelEjemplo(respuestas, registro);
    const lic = peticion('GET', `${API}/core/licencia`);
    await f(lic);
    expect(lic.hecho[0]).toBe('fulfill');
    expect(JSON.parse(lic.hecho[1].body)).toEqual(respuestas.licencia);
    const ver = peticion('GET', `${API}/syn/versiones/en-espera?x=1`);
    await f(ver);
    expect(JSON.parse(ver.hecho[1].body)).toEqual(respuestas.versiones);
    for (const [m, ruta] of [
      ['POST', '/core/licencia'],
      ['POST', '/core/licencia/comprobar'],
      ['POST', '/syn/versiones/empresa/1/confirmar'],
      ['POST', '/syn/versiones/empresa/1/rechazar'],
      ['GET', '/syn/versiones/otra'],
    ]) {
      const r = peticion(m, `${API}${ruta}`);
      await f(r);
      expect(r.hecho, `${m} ${ruta}`).toEqual(['abort']);
    }
    expect(registro.servidas).toEqual(['licencia', 'versiones en espera']);
    expect(registro.cortadas).toEqual([
      'POST /core/licencia',
      'POST /core/licencia/comprobar',
      'POST /syn/versiones/empresa/1/confirmar',
      'POST /syn/versiones/empresa/1/rechazar',
      'GET /syn/versiones/otra',
    ]);
  });

  it('tienen la forma que lee la pantalla y nada parece real: marcadores obvios, sin correos ni palabras prohibidas', () => {
    const l = EJEMPLO_DE_LICENCIA(AHORA);
    expect(l.estado).toBe('activa');
    expect(l.organizacion).toBe(MARCADORES.organizacion);
    expect(l.derechos.every((d) => d.alcance.id === MARCADORES.alcance)).toBe(true);
    expect(l.derechos.every((d) => d.hasta > '2026-12-31' && d.estado === 'vigente')).toBe(true);
    expect(Object.keys(l).sort()).toEqual(
      ['avisos', 'contacto', 'derechos', 'estado', 'numero', 'organizacion', 'reloj'].sort(),
    );
    const v = EJEMPLO_DE_VERSIONES(AHORA);
    expect(v.elementos).toHaveLength(1);
    expect(v.elementos[0].proporcionPct).toBeGreaterThan(v.umbralPct);
    const textos = JSON.stringify([l, v, MARCADORES, PIE_DE_DATOS_ILUSTRATIVOS]);
    expect(buscarPalabrasProhibidas(textos)).toEqual([]);
    expect(textos).not.toMatch(/@/);
    // Ningún RFC (4 letras, 6 dígitos, 3 caracteres) ni UUID.
    expect(textos).not.toMatch(/[A-ZÑ&]{3,4}\d{6}[A-Z0-9]{3}/);
    expect(textos).not.toMatch(/[0-9a-f]{8}-[0-9a-f]{4}-/i);
    expect(MARCADORES.organizacion).toMatch(/XXXX/);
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
  for (const f of ['click', 'fill', 'press', 'check', 'waitFor']) l[f] = async () => {};
  l.count = async () => 0;
  return l;
}
function paginaDeMentira(registro) {
  const p = localizador();
  p.waitForURL = async () => {};
  p.waitForFunction = async () => {};
  p.waitForLoadState = async () => {};
  p.evaluate = async () => {};
  p.on = () => {};
  p.goto = async (u) => registro.push(['goto', u]);
  p.keyboard = { press: async (k) => registro.push(['tecla', k]) };
  p.route = async (patron, f) => registro.push(['route', patron, f]);
  p.unroute = async (patron, f) => registro.push(['unroute', patron, f]);
  p.close = async () => {};
  return p;
}
function navegadorDeMentira(registro) {
  return {
    newContext: async (o) => {
      registro.push(['contexto', o]);
      return {
        newPage: async () => paginaDeMentira(registro),
        close: async () => registro.push(['cerrar']),
      };
    },
  };
}
function siembraDelGuion() {
  return {
    encargado: { acceso: 'encargado1', temporal: 'Tm9x', nueva: 'Nv7k' },
    supervisor: { acceso: 'supervisor1', contrasena: 'x' },
    negocio: { empresa: 'Refaccionaria Centro' },
    filtroDeComandos: 'ca',
    motivo: 'Existencia inicial',
    avisos: ['Tarea por vencer', 'Tarea vencida'],
  };
}
const libDeMentira = (registro) => {
  const observado = {
    consola: [],
    http5xx: [],
    respuestas404: [],
    ultimas: [],
    esperadoConsola: null,
  };
  const lib = {
    base: 'http://127.0.0.1:4200',
    deDonde: () => '',
    observado,
    registrar: vi.fn(),
    entrar: vi.fn(async () => ({
      p: paginaDeMentira(registro),
      ctx: { close: async () => registro.push(['cerrar']) },
    })),
    irA: vi.fn(async () => {
      // Lo que esperaba la consola cuando se navegó (el 403 solo alrededor de la PC no autorizada).
      registro.push(['irA', observado.esperadoConsola]);
    }),
    paso: async (_n, f) => f(),
  };
  return lib;
};

describe('el guion', () => {
  beforeEach(() => {
    tomadas.splice(0);
    hechas.splice(0);
  });

  it('toma exactamente las 14 habilitadas, con su carpeta, ruta y el perfil de escritorio', async () => {
    const datos = {};
    const registro = [];
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(registro),
    });
    expect([...datos.capturadas].sort()).toEqual(nombres(capturasHabilitadas()).sort());
    expect(tomadas).toHaveLength(14);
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

  it('IT-1450: 05 y 06 con los datos ilustrativos solo en sus dos lecturas, con el pie en su .txt, y se quita la ruta', async () => {
    const datos = {};
    const registro = [];
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(registro),
    });
    const puestas = registro.filter((x) => x[0] === 'route' && RUTAS_DEL_EJEMPLO.includes(x[1]));
    const quitadas = registro.filter((x) => x[0] === 'unroute');
    expect(puestas.map((x) => x[1])).toEqual([...RUTAS_DEL_EJEMPLO]);
    expect(quitadas.map((x) => [x[1], x[2]])).toEqual(puestas.map((x) => [x[1], x[2]]));
    expect(datos.delEjemplo).toEqual({ servidas: [], cortadas: [] });
    for (const n of CON_DATOS_ILUSTRATIVOS) {
      const h = hechas.find((x) => x.nombre === n);
      expect(readFileSync(h.archivo.replace(/\.png$/, '.txt'), 'utf8')).toBe(
        `texto visible\n${PIE_DE_DATOS_ILUSTRATIVOS}\n`,
      );
      expect(h.texto.endsWith(`${PIE_DE_DATOS_ILUSTRATIVOS}\n`)).toBe(true);
    }
    // Las demás capturas no llevan pie.
    for (const h of hechas.filter((x) => !CON_DATOS_ILUSTRATIVOS.includes(x.nombre)))
      expect(readFileSync(h.archivo.replace(/\.png$/, '.txt'), 'utf8')).toBe('texto visible\n');
  });

  it('IT-1450: sin 05 ni 06 no se pone la ruta de los datos ilustrativos', async () => {
    const registro = [];
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: siembraDelGuion(),
      datos: {},
      lib: libDeMentira(registro),
      capturas: capturasHabilitadas({
        esperan: { ...ESPERAN_FICHA, '05-licencia': 'x', '06-versiones-en-espera': 'x' },
      }),
    });
    expect(registro.some((x) => x[0] === 'route' && RUTAS_DEL_EJEMPLO.includes(x[1]))).toBe(false);
  });

  it('08 sin la PC de almacén falla (la terminal de desarrollo abre todo)', async () => {
    await expect(
      recorrerPrimerosPasos({
        navegador: navegadorDeMentira([]),
        siembra: siembraDelGuion(),
        datos: {},
        lib: libDeMentira([]),
        capturas: capturasHabilitadas({ esperan: {} }),
      }),
    ).rejects.toThrow(/PC de almacén/);
  });

  it('IT-1407: con la PC de almacén activa el navegador, entra el supervisor y toma solo 08', async () => {
    const datos = {};
    const registro = [];
    const lib = libDeMentira(registro);
    const pc = { nombre: 'Almacén de la sucursal', codigo: '12345678' };
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: { ...siembraDelGuion(), pc },
      datos,
      lib,
    });
    expect(datos.pcActivada).toBe(pc.nombre);
    expect(datos.capturadas).toEqual(['08-modulo-no-disponible']);
    expect(tomadas.map((o) => o.nombre)).toEqual(['08-modulo-no-disponible']);
    expect(tomadas[0].ruta).toBe('/modulo-no-admitido');
    // Una sola computadora (la que se activa), una sola dirección abierta, y entra el supervisor (no el encargado).
    expect(registro.filter((x) => x[0] === 'goto')).toEqual([['goto', `${lib.base}/`]]);
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2]])).toEqual([
      ['supervisor-almacen', { acceso: 'supervisor1', contrasena: 'x' }],
    ]);
    expect(lib.irA).not.toHaveBeenCalled();
  });

  it('con una apagada, salta su paso y toma las demás', async () => {
    const datos = {};
    const registro = [];
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(registro),
      capturas: capturasHabilitadas({ esperan: { ...ESPERAN_FICHA, '07-pc-no-autorizada': 'x' } }),
    });
    expect(datos.capturadas).toHaveLength(13);
    expect(datos.capturadas).not.toContain('07-pc-no-autorizada');
  });

  it('se llega con clics: una sola dirección abierta y lo demás por el menú', async () => {
    const registro = [];
    const lib = libDeMentira(registro);
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: siembraDelGuion(),
      datos: {},
      lib,
    });
    expect(registro.filter((x) => x[0] === 'goto')).toEqual([['goto', `${lib.base}/`]]);
    // La primera entrada es de una computadora sin sesión, a 1366×768.
    expect(registro.find((x) => x[0] === 'contexto')[1].viewport).toEqual({
      width: 1366,
      height: 768,
    });
    expect(lib.entrar.mock.calls.map((x) => x[1])).toEqual(['supervisor', 'encargado-otra-pc']);
    // La sesión aparte entra con la contraseña nueva, no con la temporal.
    expect(lib.entrar.mock.calls[1][2]).toEqual({ acceso: 'encargado1', contrasena: 'Nv7k' });
    expect(
      lib.irA.mock.calls.map(([, seccion, sub]) => (sub ? `${seccion} > ${sub}` : seccion)),
    ).toEqual([
      'Existencias',
      'Inicio',
      'Administración > Parámetros',
      'Administración > Catálogos',
      'Administración > Series de folios',
      'Administración > Módulos',
      'Administración > Licencia',
      'Administración > Versiones en espera',
      'Existencias',
    ]);
  });

  it('el 403 se espera solo en el cambio de contraseña y en la PC no autorizada, y se deja como estaba', async () => {
    const registro = [];
    const lib = libDeMentira(registro);
    await recorrerPrimerosPasos({
      navegador: navegadorDeMentira(registro),
      siembra: siembraDelGuion(),
      datos: {},
      lib,
    });
    const navegaciones = registro.filter((x) => x[0] === 'irA').map((x) => x[1]);
    expect(navegaciones.slice(0, -1).every((x) => x === null)).toBe(true);
    expect(navegaciones.at(-1)).toBe(CONSOLA_403);
    expect(lib.observado.esperadoConsola).toBe(null);
    expect(CONSOLA_403.test('Failed to load resource: 403 (Forbidden)')).toBe(true);
    expect(CONSOLA_403.test('Failed to load resource: 401 (Unauthorized)')).toBe(false);
    // La sesión aparte presenta otra identidad de PC en cada petición a la API.
    const [, patron, f] = registro.find((x) => x[0] === 'route' && x[1] === '**/api/v1/**');
    expect(patron).toBe('**/api/v1/**');
    let enviado;
    await f({
      request: () => ({ headers: () => ({ 'x-dispositivo': 'la-del-recorrido', a: 'b' }) }),
      continue: async (o) => (enviado = o),
    });
    expect(enviado).toEqual({ headers: { 'x-dispositivo': OTRA_PC, a: 'b' } });
  });
});

describe('comprobar', () => {
  const extra = () => ({
    ...siembraDelGuion(),
    estados: {
      encargado: { debeCambiar: true },
      tareas: { abiertas: 2, vencidas: 1 },
      avisos: ['crm.tarea.por_vencer', 'crm.tarea.vencida'],
      parametros: { total: 40, prohibidas: [] },
      motivos: { total: 9, prohibidas: [] },
      series: 8,
      modulos: { total: 14, prohibidas: [] },
      servidorReal: { licencia: 'sin_licencia', versionesEnEspera: 0 },
    },
  });
  const capturasDe = (e, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e);
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  const DEL_EJEMPLO = { servidas: ['licencia', 'versiones en espera'], cortadas: [] };
  const correr = async (capturas, e = extra(), delEjemplo = DEL_EJEMPLO) => {
    const desde = resultados.length;
    await comprobar({ v: { datos: { capturas, delEjemplo } }, extra: e });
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

  it('los guiones suaves del menú («Existen\u00ADcias») no cuentan al comparar', async () => {
    const capturas = capturasDe(extra()).map((x) => ({
      ...x,
      texto: x.texto.replace('Existencias', 'Existen\u00ADcias'),
    }));
    expect(capturas.some((x) => x.texto.includes('\u00AD'))).toBe(true);
    const r = await correr(capturas);
    expect(r.filter((x) => !x.ok)).toEqual([]);
  });

  it('IT-1407: con la bandera, solo 08 y el navegador activado como la PC de almacén', async () => {
    const pc = { nombre: 'Almacén de la sucursal', codigo: '12345678' };
    const e = { ...extra(), pc, pcConParDeClaves: true };
    const capturas = capturasDe(e, capturasDeLaCorrida({ pcConParDeClaves: true }));
    const correrCon = async (datos) => {
      const desde = resultados.length;
      await comprobar({ v: { datos: { capturas, ...datos } }, extra: e });
      return resultados.slice(desde);
    };
    expect((await correrCon({ pcActivada: pc.nombre })).filter((x) => !x.ok)).toEqual([]);
    const sinActivar = await correrCon({});
    expect(sinActivar.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual primeros pasos: el navegador se activó como la PC de almacén',
    ]);
    // Las 12 de siempre no valen en esa corrida.
    const desde = resultados.length;
    await comprobar({
      v: { datos: { capturas: capturasDe(e), pcActivada: pc.nombre } },
      extra: e,
    });
    expect(resultados.slice(desde).find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it.each([
    [
      'algo intentó escribir',
      { servidas: DEL_EJEMPLO.servidas, cortadas: ['POST /core/licencia'] },
      'no escribieron nada',
    ],
    [
      'no se sirvió la licencia',
      { servidas: ['versiones en espera'], cortadas: [] },
      'se sirvieron',
    ],
    ['no hubo datos ilustrativos', null, 'no escribieron nada'],
  ])('IT-1450: falla si %s', async (_n, del, texto) => {
    const r = await correr(capturasDe(extra()), extra(), del);
    expect(
      r
        .filter((x) => !x.ok)
        .map((x) => x.nombre)
        .join(' | '),
    ).toContain(texto);
  });

  it('IT-1450: falla si a 05 le falta el pie o el marcador de la organización', async () => {
    for (const quitar of [PIE_DE_DATOS_ILUSTRATIVOS, MARCADORES.organizacion]) {
      const capturas = capturasDe(extra()).map((x) =>
        x.nombre === '05-licencia' ? { ...x, texto: x.texto.replace(quitar, '') } : x,
      );
      const r = await correr(capturas);
      expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
        'Manual primeros pasos · configuracion/05-licencia: muestra lo que pide la ficha',
      ]);
    }
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const r = await correr(capturasDe(extra()).slice(1));
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una contraseña quedó en el texto de una captura', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: capturas[0].texto + '\nTm9x' };
    const r = await correr(capturas);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual primeros pasos: ninguna contraseña en el texto de las capturas',
    ]);
  });

  it('falla si una pantalla no muestra lo esperado o un estado no se alcanzó', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: 'Iniciar sesión' };
    const e = extra();
    e.estados.series = 0;
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual primeros pasos · primeros-pasos/01-inicio-sesion: muestra lo que pide la ficha',
      'Manual primeros pasos: estados alcanzados antes de fotografiar',
    ]);
  });
});
