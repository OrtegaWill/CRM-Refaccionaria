// IT-1313: el capítulo de Administración del recorrido `manual` (capítulos `administracion/` y `reportes/` del manual). Corre en
// Node, sin navegador ni servidor: la API es de mentira, la página del guion también y `capturaManual` se reemplaza para anotar
// qué se capturó.
// AC-1313-1: la lista exacta de capturas (carpeta, nombre y cantidad: 9 + 5, ninguna †; dos apagadas con su motivo) y que
// ninguna siembra, nombre de archivo ni texto alternativo lleva una palabra prohibida (ni «de prueba»). Mutaciones que deben
// morir: quitar una captura de la lista (falla «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o
// dejar «de prueba» en un nombre sembrado (falla «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra
// con un texto mutado).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  DIAS_DE_BITACORA,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  PRODUCTO_DE_LA_SOLICITUD,
  TEXTOS,
  comprobar,
  conBanderaDePcs,
  copiaDeLaSiembra,
  entornoDesechable,
  exigirEntornoDesechable,
  masDias,
  permisosConLimite,
  preparar,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-administracion.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  DE_PCS,
  ESPERAN_FICHA,
  activarComoPc,
  capturasHabilitadas,
  capturasPendientes,
  esperanCon,
  pedirDescuento,
  recorrerAdministracion,
  solicitudPendiente,
} from './navegador/manual-administracion.mjs';
import { planDeSiembra, textosDelPlan } from './sembrar-manual.mjs';

const tomadas = vi.hoisted(() => []);
const consola = vi.hoisted(() => ({ observado: null }));
vi.mock('./navegador/captura-manual.mjs', async (original) => ({
  ...(await original()),
  capturaManual: vi.fn(async (_p, o) => {
    tomadas.push({
      ...o,
      ...(consola.observado ? { esperado: consola.observado.esperadoConsola } : {}),
    });
    return o;
  }),
}));

const plan = planDeSiembra();
const MANUAL = fileURLToPath(new URL('../../../../docs/manual-usuario/', import.meta.url));
const RUTAS = fileURLToPath(new URL('../../aplicacion/src/app/app.routes.ts', import.meta.url));
const RUTAS_REP = fileURLToPath(
  new URL('../../aplicacion/src/app/reportes/rutas.ts', import.meta.url),
);

/** La tabla de la ficha IT-1313, tal cual: carpeta, archivo (sin `.png`) y la ruta que el capítulo da a su pantalla. */
const FICHA = [
  ['administracion', '01-usuarios', '/administracion/usuarios'],
  ['administracion', '02-usuario-nuevo', '/administracion/usuarios'],
  ['administracion', '03-roles', '/administracion/roles'],
  ['administracion', '04-rol-permisos', '/administracion/roles'],
  ['administracion', '05-sucursal', '/administracion/sucursales'],
  ['administracion', '06-pcs', '/administracion/pcs'],
  ['administracion', '07-pc-codigo-de-alta', '/administracion/pcs'],
  ['administracion', '08-autorizaciones', '/administracion/autorizaciones'],
  ['administracion', '09-bitacora', '/administracion/bitacora'],
  ['reportes', '01-lista-de-reportes', '/reportes'],
  ['reportes', '02-reporte-con-filtros', '/reportes/ventas'],
  ['reportes', '03-reporte-sin-datos', '/reportes/ventas'],
  ['reportes', '04-exportar', '/reportes/ventas'],
  ['reportes', '05-mis-exportaciones', '/reportes/ventas'],
];
const CARPETAS = ['administracion', 'reportes'];
const APAGADAS = ['06-pcs', '07-pc-codigo-de-alta'];
const nombres = (lista) => lista.map((x) => x.nombre);
const conCarpeta = (lista) => lista.map((x) => `${x.carpeta}/${x.nombre}`);
const leerCapitulo = (carpeta) =>
  readdirSync(join(MANUAL, carpeta))
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(MANUAL, carpeta, n), 'utf8'))
    .join('\n');

describe('la lista de capturas (AC-1313-1)', () => {
  it('es exactamente la tabla de la ficha: carpeta, nombre y ruta, en orden, sin †', () => {
    expect(CAPTURAS.map((x) => [x.carpeta, x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(14);
    expect(new Set(conCarpeta(CAPTURAS)).size).toBe(14);
    expect(CAPTURAS.some((x) => x.daga)).toBe(false);
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman 12: ninguna †, y las dos de PCs esperan ficha con su motivo', () => {
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    expect(Object.keys(ESPERAN_FICHA)).toEqual(APAGADAS);
    for (const n of APAGADAS) expect(ESPERAN_FICHA[n]).toMatch(/pcConParDeClaves/);
    expect(conCarpeta(capturasHabilitadas())).toEqual(
      FICHA.filter((x) => !APAGADAS.includes(x[1])).map((x) => `${x[0]}/${x[1]}`),
    );
    expect(capturasPendientes()).toEqual(
      APAGADAS.map((nombre) => ({
        carpeta: 'administracion',
        nombre,
        motivo: ESPERAN_FICHA[nombre],
      })),
    );
    const porCarpeta = (c) => capturasHabilitadas().filter((x) => x.carpeta === c).length;
    expect(CARPETAS.map(porCarpeta)).toEqual([7, 5]);
  });

  it('con la bandera de PCs, las 14 se toman', () => {
    expect(capturasHabilitadas({ esperan: {} })).toHaveLength(14);
    expect(capturasPendientes({ esperan: {} })).toEqual([]);
  });

  it('IT-1406 (AC-1406-2): con la bandera, 14; apagada, 12 y 06/07 esperan ficha con su motivo', () => {
    expect(DE_PCS).toEqual(APAGADAS);
    expect(esperanCon({ pcConParDeClaves: false })).toBe(ESPERAN_FICHA);
    expect(esperanCon()).toBe(ESPERAN_FICHA);
    expect(capturasHabilitadas({ esperan: esperanCon({ pcConParDeClaves: true }) })).toEqual(
      CAPTURAS,
    );
    expect(capturasPendientes({ esperan: esperanCon({ pcConParDeClaves: true }) })).toEqual([]);
    expect(capturasHabilitadas({ esperan: esperanCon({ pcConParDeClaves: false }) })).toHaveLength(
      12,
    );
    expect(
      capturasPendientes({ esperan: esperanCon({ pcConParDeClaves: false }) }).map((x) => x.nombre),
    ).toEqual(APAGADAS);
    // Con la bandera, solo se encienden las de PCs: otra que espere ficha sigue esperando.
    const esperan = { ...ESPERAN_FICHA, '09-bitacora': 'espera otra ficha' };
    expect(Object.keys(esperanCon({ pcConParDeClaves: true, esperan }))).toEqual(['09-bitacora']);
  });

  it('IT-1406: la bandera del capítulo es la de banderas-recorrido (solo con --capitulo administracion)', () => {
    expect(conBanderaDePcs(['manual', '--capitulo', 'administracion'])).toBe(true);
    expect(conBanderaDePcs(['manual'])).toBe(false);
    expect(conBanderaDePcs(['manual', '--capitulo', 'administracion,caja'])).toBe(false);
    expect(conBanderaDePcs(['manual', '--capitulo', 'caja'])).toBe(false);
  });

  it('una captura que espera ficha sale y queda pendiente con su motivo', () => {
    const esperan = { '09-bitacora': 'espera otra ficha' };
    expect(nombres(capturasHabilitadas({ esperan }))).not.toContain('09-bitacora');
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'administracion', nombre: '09-bitacora', motivo: 'espera otra ficha' },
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

  it('el texto alternativo es el de la ficha y con el que el capítulo cita la imagen', () => {
    for (const x of CAPTURAS)
      expect(leerCapitulo(x.carpeta), `${x.carpeta}/${x.nombre}`).toContain(
        `![${x.alt}](imagenes/${x.nombre}.png)`,
      );
  });

  it('cada ruta existe en las rutas de la aplicación (Administración y Reportes)', () => {
    const rutas = readFileSync(RUTAS, 'utf8');
    const rep = readFileSync(RUTAS_REP, 'utf8');
    for (const x of CAPTURAS.filter((y) => y.carpeta === 'administracion'))
      expect(rutas, x.ruta).toContain(`path: '${x.ruta.replace('/administracion/', '')}'`);
    expect(rutas).toContain("path: 'administracion'");
    expect(rep).toContain("path: 'reportes'");
    expect(rep).toContain("path: ':reporte'");
    expect(TEXTOS.reportes.ruta).toBe(`/reportes/${TEXTOS.reportes.reporte}`);
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...Object.values(ESPERAN_FICHA),
      ...textosDelCapitulo(),
    ];
    expect(textos.length).toBeGreaterThan(60);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: { ...TEXTOS, rol: { ...TEXTOS.rol, nombre: 'Rol de prueba' } },
    });
    expect(mutado.filter(malo)).toEqual(['Rol de prueba']);
    const desactivado = textosDelPlan({
      TEXTOS: { ...TEXTOS, desactivado: { acceso: 'x', nombre: 'Persona ficticia' } },
    });
    expect(desactivado.filter(malo)).toEqual(['Persona ficticia']);
  });
});

describe('lo que se siembra no choca con los demás capítulos', () => {
  it('las personas y el rol son nuevos: ni el acceso ni el nombre los usa la siembra común', () => {
    const accesos = new Set(['admin', ...plan.usuarios.map((u) => u.acceso)]);
    const nombresDePersona = new Set([plan.admin.nombre, ...plan.usuarios.map((u) => u.nombre)]);
    for (const u of [TEXTOS.desactivado, TEXTOS.usuarioNuevo]) {
      expect(accesos.has(u.acceso), u.acceso).toBe(false);
      expect(nombresDePersona.has(u.nombre), u.nombre).toBe(false);
    }
    expect(TEXTOS.desactivado.acceso).not.toBe(TEXTOS.usuarioNuevo.acceso);
    expect(plan.roles.map((r) => r.nombre)).not.toContain(TEXTOS.rol.nombre);
    expect(plan.roles.map((r) => r.origen)).toContain(TEXTOS.rol.origen);
  });

  it('lo que se espera en las listas queda entre las primeras filas (se ve sin pasar de página)', () => {
    const orden = (xs) => [...xs].sort((a, b) => a.localeCompare(b, 'es', { sensitivity: 'base' }));
    // Roles por nombre: los 12 de origen (los del capítulo), las copias de la siembra común y el nuevo.
    const deOrigen = [
      'Administrador de empresa',
      'Gerente de sucursal',
      'Supervisor',
      'Vendedor',
      'Cajero',
      'Almacenista',
      'Comprador',
      'Administrativo',
      'Asesor de servicio',
      'Jefe de taller',
      'Mecánico',
      'Dirección (consulta)',
    ];
    const roles = orden([...deOrigen, ...plan.roles.map((r) => r.nombre), TEXTOS.rol.nombre]);
    expect(roles.indexOf(TEXTOS.rol.nombre)).toBeLessThan(6);
    expect(roles.indexOf(copiaDeLaSiembra(TEXTOS.rol.otraCopiaDe, plan))).toBeLessThan(6);
    // Usuarios por acceso, también con las personas que agregan otros capítulos (`encargado1`, `vendedor2`).
    const accesos = orden([
      'admin',
      ...plan.usuarios.map((u) => u.acceso),
      'encargado1',
      'vendedor2',
      TEXTOS.desactivado.acceso,
    ]);
    expect(accesos.indexOf('admin')).toBe(0);
    expect(accesos.indexOf(TEXTOS.desactivado.acceso)).toBeLessThan(4);
  });

  it('quien pide la autorización existe en la siembra común y su rol es la copia de Vendedor', () => {
    const u = plan.usuarios.find((x) => x.acceso === TEXTOS.solicitud.persona);
    expect(u?.origen).toBe('Vendedor');
    expect(copiaDeLaSiembra(u.origen, plan)).toBe('Vendedor de Sucursal Centro');
    expect(() => copiaDeLaSiembra('Mecánico', plan)).toThrow(/no trae la copia/);
    // El producto no es de los que llevan margen mínimo en Catálogo (Frenos y el 12) y, con el descuento, su margen queda
    // arriba del mayor de esos mínimos (15 %): la venta solo pide la autorización del descuento.
    const p = plan.productos[PRODUCTO_DE_LA_SOLICITUD];
    expect(p.familia).not.toBe('Frenos');
    expect(PRODUCTO_DE_LA_SOLICITUD).not.toBe(12);
    expect(TEXTOS.solicitud.descuento).toBeGreaterThan(0);
    const neto = (p.precio * (1 - TEXTOS.solicitud.descuento / 100)) / 1.16;
    expect(((neto - p.costo) / neto) * 100).toBeGreaterThan(15);
    expect(p.principal).toBeGreaterThanOrEqual(TEXTOS.solicitud.cantidad);
  });

  it('el rol nuevo lleva los permisos de su origen con el límite propio en el permiso elegido', () => {
    const origen = [
      { permiso: 'ven.venta.crear', limite: null },
      { permiso: 'ven.descuento.manual', limite: 0 },
      { permiso: 'ven.cotizacion.crear' },
    ];
    expect(permisosConLimite(origen, TEXTOS.rol)).toEqual([
      { permiso: 'ven.venta.crear', limite: null },
      { permiso: 'ven.descuento.manual', limite: TEXTOS.rol.limite },
      { permiso: 'ven.cotizacion.crear', limite: null },
    ]);
    expect(() => permisosConLimite(origen.slice(0, 1), TEXTOS.rol)).toThrow(/no trae el permiso/);
  });

  it('la exportación pasa de los 93 días de pantalla y cabe en un archivo (1,100 días de fábrica)', () => {
    expect(TEXTOS.reportes.diasDeLaExportacion).toBeGreaterThan(93);
    expect(TEXTOS.reportes.diasDeLaExportacion).toBeLessThanOrEqual(1100);
    expect(masDias('2026-12-30', -120)).toBe('2026-09-01');
    expect(masDias('2026-03-01', -1)).toBe('2026-02-28');
    expect(() => masDias('30/12/2026', 1)).toThrow(/Fecha inesperada/);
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
      /^Manual administración: .*entorno desechable/,
    );
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const HOY = '2026-12-30';
const PERMISOS_VENDEDOR = [
  { permiso: 'ven.venta.crear', limite: null },
  { permiso: 'ven.descuento.manual', limite: 0 },
];

function apiDeMentira({
  ignoraElLimite = false,
  conVentasEnElDiaSinDatos = false,
  asignaElRol = false,
} = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const roles = [
    ...[...new Set(plan.roles.map((r) => r.origen))].map((origen) => ({
      id: id(),
      nombre: origen,
      esSemilla: true,
      version: 1,
      permisos: origen === 'Vendedor' ? PERMISOS_VENDEDOR : [],
    })),
    ...plan.roles.map((r) => ({
      id: id(),
      nombre: r.nombre,
      esSemilla: false,
      version: 1,
      permisos: r.origen === 'Vendedor' ? PERMISOS_VENDEDOR : [],
    })),
  ];
  const usuarios = plan.usuarios.map((u) => ({
    id: id(),
    nombreAcceso: u.acceso,
    nombre: u.nombre,
    estado: 'activo',
  }));
  const asignaciones = new Map();
  const responder = (metodo, ruta, cuerpo) => {
    const [camino, consulta = ''] = ruta.split('?');
    const q = new URLSearchParams(consulta);
    const m = (re) => re.exec(camino);
    let x;
    if (metodo === 'GET' && camino === '/core/roles')
      return [200, { datos: roles.map(({ permisos: _p, ...r }) => r) }];
    if (metodo === 'POST' && (x = m(/^\/core\/roles\/([^/]+)\/copiar$/))) {
      const o = roles.find((r) => r.id === x[1]);
      const r = {
        id: id(),
        nombre: cuerpo.nombre,
        esSemilla: false,
        version: 1,
        permisos: o.permisos,
      };
      roles.push(r);
      if (asignaElRol) asignaciones.set(usuarios[0].id, [{ rolId: r.id }]);
      return [201, r];
    }
    if ((x = m(/^\/core\/roles\/([^/]+)$/))) {
      const r = roles.find((y) => y.id === x[1]);
      if (!r) return [404, { codigo: 'core.no_existe' }];
      if (metodo === 'GET') return [200, r];
      if (r.esSemilla) return [409, { codigo: 'core.rol.semilla' }];
      if (cuerpo.version !== r.version) return [409, { codigo: 'core.version_obsoleta' }];
      for (const p of cuerpo.permisos)
        if (typeof p.limite !== 'number' && p.limite !== null) return [422, { codigo: 'x' }];
      if (!ignoraElLimite) r.permisos = cuerpo.permisos;
      r.nombre = cuerpo.nombre;
      r.version++;
      return [200, r];
    }
    if (metodo === 'POST' && camino === '/core/usuarios') {
      if (usuarios.some((u) => u.nombreAcceso === cuerpo.nombreAcceso))
        return [409, { codigo: 'core.usuario.duplicado' }];
      const u = {
        id: id(),
        nombreAcceso: cuerpo.nombreAcceso,
        nombre: cuerpo.nombre,
        estado: 'activo',
      };
      usuarios.push(u);
      return [201, { ...u, contrasenaTemporal: 'temporal' }];
    }
    if (metodo === 'POST' && (x = m(/^\/core\/usuarios\/([^/]+)\/desactivar$/))) {
      const u = usuarios.find((y) => y.id === x[1]);
      u.estado = 'desactivado';
      return [200, u];
    }
    if (metodo === 'GET' && camino === '/core/usuarios') return [200, { datos: usuarios }];
    if (metodo === 'POST' && camino === '/syn/dispositivos')
      return [201, { id: id(), nombre: cuerpo.nombre, tipo: cuerpo.tipo, estado: 'pendiente' }];
    if (metodo === 'POST' && m(/^\/syn\/dispositivos\/[^/]+\/codigo$/))
      return [201, { codigo: '48213907', venceEn: '2026-12-30T18:15:00Z' }];
    if (metodo === 'GET' && (x = m(/^\/core\/usuarios\/([^/]+)\/asignaciones$/)))
      return [200, asignaciones.get(x[1]) ?? []];
    if (metodo === 'GET' && camino === '/core/sucursales')
      return [200, { datos: [{ nombre: plan.negocio.sucursal }] }];
    if (metodo === 'GET' && camino === '/core/bitacora') {
      if (!q.get('desde') || !q.get('hasta')) return [400, { codigo: 'core.peticion_mal_formada' }];
      return [200, { datos: [{}], total: 40 }];
    }
    if (metodo === 'GET' && camino === '/rep')
      return [
        200,
        {
          hoy: HOY,
          datos: [
            { reporte: 'ventas', titulo: 'Ventas por periodo', grupo: 'Ventas' },
            { reporte: 'saldos', titulo: 'Existencias', grupo: 'Inventario' },
            { reporte: 'turnos', titulo: 'Turnos', grupo: 'Caja y cartera' },
            { reporte: 'excepciones', titulo: 'Excepciones y autorizaciones', grupo: 'Control' },
          ],
        },
      ];
    if (metodo === 'GET' && camino === '/rep/ventas') {
      const dia = q.get('desde');
      if (dia !== q.get('hasta')) return [422, { codigo: 'x' }];
      const conVentas = dia === HOY || conVentasEnElDiaSinDatos;
      // Como el servidor (IT-1338): en cualquier agrupación, el día sin ventas no trae filas.
      return [200, { datos: conVentas ? [{}, {}] : [] }];
    }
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
  };
  return { c, llamadas, roles, usuarios };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const productos = Object.fromEntries(
    plan.productos.map((p) => [p.codigo, { id: id(), codigo: p.codigo, nombre: p.nombre }]),
  );
  const usuarios = Object.fromEntries(
    plan.usuarios.map((u) => [
      u.acceso,
      { acceso: u.acceso, nombre: u.nombre, contrasena: `k-${u.acceso}`, id: id() },
    ]),
  );
  return { admin: 'token-admin', negocio: plan.negocio, productos, usuarios };
}
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};
const AHORA = new Date(`${HOY}T18:00:00Z`);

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

  it('deja cada estado, lo comprueba por la API y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const s = siembraComun();
    const x = await preparar(api.c, s, { estado: ENTORNO, ahora: AHORA });
    expect(verificarEstados(x.estados)).toEqual([]);
    // Solo dos escrituras de alta, ambas de registros nuevos: la copia del rol (y su límite) y la persona desactivada.
    const escrituras = api.llamadas
      .filter((l) => l.metodo !== 'GET')
      .map((l) => l.metodo + ' ' + l.ruta);
    expect(escrituras).toEqual([
      expect.stringMatching(/^POST \/core\/roles\/[^/]+\/copiar$/),
      expect.stringMatching(/^PUT \/core\/roles\/[^/]+$/),
      'POST /core/usuarios',
      expect.stringMatching(/^POST \/core\/usuarios\/[^/]+\/desactivar$/),
    ]);
    // La copia es del rol de origen (no de la copia de la siembra común), y ningún rol de la siembra cambió.
    const copiar = api.llamadas.find((l) => /copiar$/.test(l.ruta));
    const origen = api.roles.find((r) => r.nombre === TEXTOS.rol.origen);
    expect(copiar.ruta).toBe(`/core/roles/${origen.id}/copiar`);
    expect(copiar.cuerpo).toEqual({ nombre: TEXTOS.rol.nombre });
    const editado = api.llamadas.find((l) => l.metodo === 'PUT');
    const nuevo = api.roles.find((r) => r.nombre === TEXTOS.rol.nombre);
    expect(editado.ruta).toBe(`/core/roles/${nuevo.id}`);
    expect(editado.cuerpo.version).toBe(1);
    for (const r of api.roles.filter((y) => y !== nuevo)) expect(r.version, r.nombre).toBe(1);
    // La persona desactivada, sin asignación de rol.
    expect(api.llamadas.some((l) => /asignaciones$/.test(l.ruta) && l.metodo !== 'GET')).toBe(
      false,
    );
    expect(api.usuarios.find((u) => u.nombreAcceso === TEXTOS.desactivado.acceso).estado).toBe(
      'desactivado',
    );
    // La bitácora se consulta con el rango de la pantalla (los últimos 7 días).
    const bit = new URLSearchParams(
      api.llamadas.find((l) => l.ruta.startsWith('/core/bitacora')).ruta.split('?')[1],
    );
    expect(new Date(bit.get('hasta')).getTime() - new Date(bit.get('desde')).getTime()).toBe(
      DIAS_DE_BITACORA * 86_400_000,
    );
    // Lo que recibe el guion.
    expect(x.supervisor).toEqual({ acceso: 'supervisor1', contrasena: 'k-supervisor1' });
    expect(x.solicitud.persona).toEqual({
      acceso: 'vendedor1',
      contrasena: 'k-vendedor1',
      nombre: s.usuarios.vendedor1.nombre,
    });
    expect(x.solicitud.conceptoId).toBe(
      s.productos[plan.productos[PRODUCTO_DE_LA_SOLICITUD].codigo].id,
    );
    expect(x.rol).toEqual({
      nombre: TEXTOS.rol.nombre,
      otraCopia: 'Administrador de empresa de Sucursal Centro',
      permiso: 'ven.descuento.manual',
      limite: 5,
    });
    expect(x.usuariosALaVista).toEqual([plan.admin.nombre, TEXTOS.desactivado.nombre]);
    expect(x.sucursal).toBe(plan.negocio.sucursal);
    // El guion abre sesiones por la API con la identidad de la terminal (sin ella: 403).
    expect(x.tokenTerminal).toBe(ENTORNO.tokenTerminal);
    expect(x.reportes).toMatchObject({
      hoy: HOY,
      desdeExportacion: '2026-09-01',
      diaSinDatos: '2026-10-31',
      agruparSinDatos: 'Vendedor',
      agruparDeFabrica: 'Día',
    });
  });

  it('sin la bandera de PCs no registra ninguna PC ni entrega `pc`', async () => {
    const api = apiDeMentira();
    const x = await preparar(api.c, siembraComun(), {
      estado: ENTORNO,
      ahora: AHORA,
      pcConParDeClaves: false,
    });
    expect(api.llamadas.some((l) => l.ruta.startsWith('/syn/'))).toBe(false);
    expect(x).not.toHaveProperty('pc');
    expect(x).not.toHaveProperty('pcConParDeClaves');
  });

  it('IT-1406: con la bandera de PCs registra la del navegador y la pendiente, y entrega el código', async () => {
    const api = apiDeMentira();
    const x = await preparar(api.c, siembraComun(), {
      estado: ENTORNO,
      ahora: AHORA,
      pcConParDeClaves: true,
    });
    const syn = api.llamadas.filter((l) => l.ruta.startsWith('/syn/'));
    expect(syn.map((l) => `${l.metodo} ${l.ruta}`)).toEqual([
      'POST /syn/dispositivos',
      'POST /syn/dispositivos',
      expect.stringMatching(/^POST \/syn\/dispositivos\/[^/]+\/codigo$/),
    ]);
    expect(syn.slice(0, 2).map((l) => l.cuerpo)).toEqual([
      { nombre: TEXTOS.pcs.propia.nombre, tipo: 'administracion' },
      { nombre: TEXTOS.pcs.pendiente.nombre, tipo: 'mostrador' },
    ]);
    expect(syn.every((l) => l.token === 'token-admin')).toBe(true);
    // El código es de la PC del navegador (la primera registrada), no de la pendiente.
    expect(x.pc).toEqual({
      nombre: TEXTOS.pcs.propia.nombre,
      pendiente: TEXTOS.pcs.pendiente.nombre,
      codigo: '48213907',
    });
    expect(x.pcConParDeClaves).toBe(true);
    expect(verificarEstados(x.estados)).toEqual([]);
  });

  it('falla si un estado no se alcanza (AC-1313-3): el límite del rol no quedó', async () => {
    const api = apiDeMentira({ ignoraElLimite: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, ahora: AHORA }),
    ).rejects.toThrow(/estados no alcanzados: .*límite 0 \(se esperaba 5\)/);
  });

  it('falla si el día sin datos tiene ventas (la captura «sin datos» no se alcanzaría)', async () => {
    const api = apiDeMentira({ conVentasEnElDiaSinDatos: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, ahora: AHORA }),
    ).rejects.toThrow(/filas de ventas del día sin datos: 2/);
  });

  it('falla si el rol nuevo lo lleva alguien', async () => {
    const api = apiDeMentira({ asignaElRol: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, ahora: AHORA }),
    ).rejects.toThrow(/asignado a alguien/);
  });

  it('la comprobación del día sin ventas pide agrupar por vendedor', async () => {
    const api = apiDeMentira();
    await preparar(api.c, siembraComun(), { estado: ENTORNO, ahora: AHORA });
    const pedidas = api.llamadas
      .map(({ ruta }) => ruta)
      .filter((r) => r.startsWith('/rep/ventas') && r.includes('desde=2026-10-31'));
    expect(pedidas).toEqual([expect.stringContaining('&agrupar=vendedor&')]);
  });

  it('falla antes de escribir si falta quien pide la autorización', async () => {
    const api = apiDeMentira();
    const s = siembraComun();
    delete s.usuarios.vendedor1;
    await expect(preparar(api.c, s, { estado: ENTORNO, ahora: AHORA })).rejects.toThrow(
      /Falta vendedor1/,
    );
    expect(api.llamadas).toEqual([]);
  });
});

describe('verificarEstados', () => {
  const bueno = () => ({
    usuarios: { activos: 7, desactivado: 'desactivado', nuevo: null },
    roles: {
      semilla: 12,
      nuevo: { esSemilla: false, limite: 5, asignado: false },
      limiteDeQuienPide: 0,
    },
    sucursales: 1,
    bitacora: 40,
    reportes: {
      grupos: ['Ventas', 'Inventario', 'Compras', 'Caja y cartera', 'Control'],
      conVentas: true,
      hoy: 3,
      sinDatos: 0,
    },
  });
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno())).toEqual([]);
  });
  it.each([
    ['usuarios activos', (l) => (l.usuarios.activos = 1)],
    ['auxiliar1: activo', (l) => (l.usuarios.desactivado = 'activo')],
    ['ya existe un usuario cajero3', (l) => (l.usuarios.nuevo = 'activo')],
    ['roles de origen', (l) => (l.roles.semilla = 0)],
    ['se esperaba de la empresa', (l) => (l.roles.nuevo.esSemilla = true)],
    ['límite 0 (se esperaba 5)', (l) => (l.roles.nuevo.limite = 0)],
    ['asignado a alguien', (l) => (l.roles.nuevo.asignado = true)],
    ['con 0 pide autorización', (l) => (l.roles.limiteDeQuienPide = null)],
    ['sucursales con el nombre del negocio', (l) => (l.sucursales = 0)],
    ['registros de la bitácora', (l) => (l.bitacora = 0)],
    ['no trae el grupo Control', (l) => (l.reportes.grupos = ['Ventas'])],
    ['no trae «Ventas por periodo»', (l) => (l.reportes.conVentas = false)],
    ['filas de ventas de hoy', (l) => (l.reportes.hoy = 0)],
    ['filas de ventas del día sin datos', (l) => (l.reportes.sinDatos = 1)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
});

// ——— La solicitud de la bandeja ———

describe('la solicitud pendiente', () => {
  const una = (cambios = {}) => ({
    id: 'sol-1',
    estado: 'pendiente',
    accion: 'ven.descuento.autorizar',
    solicitante: { nombre: 'Lucía' },
    ...cambios,
  });
  it('acepta exactamente la suya, pendiente, de descuento y de quien la pidió', () => {
    expect(
      solicitudPendiente([una(), una({ id: 'otra' })], { id: 'sol-1', solicitante: 'Lucía' }),
    ).toEqual({
      problemas: [],
      id: 'sol-1',
    });
  });
  it.each([
    ['no está entre las pendientes', []],
    ['no pendiente', [una({ estado: 'aprobada' })]],
    ['no de un descuento', [una({ accion: 'ven.precio.autorizar' })]],
    ['no Lucía', [una({ solicitante: { nombre: 'Otra' } })]],
  ])('señala «%s»', (texto, lista) => {
    expect(
      solicitudPendiente(lista, { id: 'sol-1', solicitante: 'Lucía' }).problemas.join(),
    ).toContain(texto);
  });

  it('se pide con el total que da el cálculo y exige el 428 (si se guardara, lo dice)', async () => {
    const llamadas = [];
    const api = (venta) => ({
      llamar: async (metodo, ruta, o) => {
        llamadas.push({ metodo, ruta, cuerpo: o.cuerpo });
        return venta;
      },
      exigir: async (_e, metodo, ruta, o) => {
        llamadas.push({ metodo, ruta, cuerpo: o.cuerpo });
        return { totales: { total: 657 } };
      },
    });
    const pedido = { conceptoId: 'c-1', cantidad: 2, descuento: 10 };
    const id = await pedirDescuento(
      api({ estado: 428, cuerpo: { solicitudId: 'sol-9' }, texto: '' }),
      'tk',
      pedido,
    );
    expect(id).toBe('sol-9');
    const [calculo, venta] = llamadas;
    expect(calculo.ruta).toBe('/ven/precios/calcular');
    expect(venta.ruta).toBe('/ven/documentos');
    expect(venta.cuerpo).toMatchObject({ totalEsperado: 657, aCredito: false });
    expect(venta.cuerpo.lineas).toEqual([
      expect.objectContaining({ conceptoId: 'c-1', cantidad: 2, descuentoManual: 10 }),
    ]);
    expect(venta.cuerpo).not.toHaveProperty('clienteId');
    await expect(
      pedirDescuento(api({ estado: 201, cuerpo: { folio: 'V-1' }, texto: '{}' }), 'tk', pedido),
    ).rejects.toThrow(/respondió 201 y no 428/);
  });
});

// ——— El guion, con una página de mentira ———

/** Un localizador que acepta toda la cadena de Playwright que usa el guion y no hace nada (`count` da 0). */
function localizador(valor = '5') {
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
  for (const f of ['click', 'fill', 'press', 'waitFor', 'scrollIntoViewIfNeeded', 'goto', 'close'])
    l[f] = async () => {};
  l.count = async () => 0;
  l.inputValue = async () => valor;
  return l;
}
function paginaDeMentira(valor) {
  const p = localizador(valor);
  p.waitForURL = async () => {};
  p.waitForFunction = async () => {};
  p.waitForResponse = async () => ({});
  p.keyboard = { press: async () => {} };
  return p;
}
function siembraDelGuion() {
  return {
    supervisor: { acceso: 'supervisor1', contrasena: 'Zq81kWp' },
    usuariosALaVista: ['Ana', 'Ernesto Ibarra Solís'],
    usuarioNuevo: { ...TEXTOS.usuarioNuevo },
    rol: {
      nombre: TEXTOS.rol.nombre,
      otraCopia: 'Administrador de empresa de Sucursal Centro',
      permiso: 'ven.descuento.manual',
      limite: 5,
    },
    sucursal: 'Refaccionaria Sucursal Centro',
    solicitud: {
      persona: { acceso: 'vendedor1', contrasena: 'Hm42vRt', nombre: 'Lucía' },
      conceptoId: 'c-1',
      cantidad: 2,
      descuento: 10,
      motivoDelRechazo: TEXTOS.solicitud.motivoDelRechazo,
    },
    reportes: {
      ruta: '/reportes/ventas',
      titulo: 'Ventas por periodo',
      grupos: [...TEXTOS.reportes.grupos],
      hoy: HOY,
      desdeExportacion: '2026-09-01',
      diaSinDatos: '2026-10-31',
      agruparSinDatos: 'Vendedor',
      agruparDeFabrica: 'Día',
    },
  };
}
/** Un navegador de mentira: anota cada contexto y página que se abre (la activación de la PC abre uno). */
function navegadorDeMentira() {
  const abiertos = [];
  return {
    abiertos,
    async newContext(opciones) {
      const ctx = {
        opciones,
        paginas: [],
        async newPage() {
          const p = paginaDeMentira();
          const hechas = [];
          for (const f of ['goto', 'fill', 'click', 'close'])
            p[f] = async (...a) => {
              hechas.push([f, ...a]);
            };
          p.getByLabel = (etiqueta) => ({
            ...localizador(),
            fill: async (v) => hechas.push(['fill', etiqueta, v]),
            waitFor: async () => hechas.push(['espera', etiqueta]),
          });
          p.hechas = hechas;
          ctx.paginas.push(p);
          return p;
        },
      };
      abiertos.push(ctx);
      return ctx;
    },
  };
}
const PC = Object.freeze({
  nombre: 'Oficina de administración',
  pendiente: 'Mostrador 2',
  codigo: '48213907',
});
const libDeMentira = (valor) => ({
  entrar: vi.fn(async () => ({ p: paginaDeMentira(valor) })),
  irA: vi.fn(async () => {}),
  paso: async (_n, f) => f(),
});
function apiDelGuion({ otraSolicitud = false } = {}) {
  const llamadas = [];
  const responder = (metodo, ruta) => {
    if (ruta === '/ven/precios/calcular') return [200, { totales: { total: 657 } }];
    if (ruta === '/ven/documentos') return [428, { solicitudId: 'sol-1' }];
    if (ruta.startsWith('/core/autorizaciones?'))
      return [
        200,
        {
          datos: [
            {
              id: otraSolicitud ? 'sol-2' : 'sol-1',
              estado: 'pendiente',
              accion: 'ven.descuento.autorizar',
              solicitante: { nombre: 'Lucía' },
            },
          ],
        },
      ];
    if (metodo === 'POST' && /^\/core\/autorizaciones\/sol-1\/rechazar$/.test(ruta))
      return [204, null];
    return [500, null];
  };
  const llamar = async (metodo, ruta, o = {}) => {
    llamadas.push({ metodo, ruta, token: o.token, cuerpo: o.cuerpo });
    const [estado, cuerpo] = responder(metodo, ruta);
    return { estado, cuerpo, texto: JSON.stringify(cuerpo) };
  };
  return {
    llamadas,
    llamar,
    async exigir(esperados, metodo, ruta, o) {
      const r = await llamar(metodo, ruta, o);
      if (!esperados.includes(r.estado)) throw new Error(`${metodo} ${ruta} -> ${r.estado}`);
      return r.cuerpo;
    },
    sesion: vi.fn(async ({ acceso }) => `tk-${acceso}`),
  };
}

describe('el guion', () => {
  beforeEach(() => {
    tomadas.splice(0);
    consola.observado = null;
  });

  it('los 422 de las opciones con el periodo de la exportación se esperan solo en 04 y 05 (corrida 52742708336)', async () => {
    const observado = { esperadoConsola: null };
    consola.observado = observado;
    await recorrerAdministracion({
      navegador: {},
      siembra: siembraDelGuion(),
      datos: {},
      lib: { ...libDeMentira(), observado },
      api: apiDelGuion(),
    });
    const conEspera = tomadas.filter((o) => o.esperado).map((o) => o.nombre);
    expect(conEspera).toEqual(['04-exportar', '05-mis-exportaciones']);
    expect(
      tomadas
        .find((o) => o.nombre === '04-exportar')
        .esperado.test('status of 422 (Unprocessable Entity)'),
    ).toBe(true);
    expect(observado.esperadoConsola).toBe(null);
  });

  it('toma exactamente las 12 habilitadas, con su carpeta, ruta y el perfil de escritorio', async () => {
    const datos = {};
    await recorrerAdministracion({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      api: apiDelGuion(),
    });
    expect(datos.capturadas).toEqual(nombres(capturasHabilitadas()));
    expect(tomadas).toHaveLength(12);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.carpeta === o.carpeta && y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: x.carpeta,
      });
    }
    expect(datos.estados).toEqual({ 'límite del rol en pantalla': [], 'solicitud pendiente': [] });
  });

  it('IT-1406 (AC-1406-2): con la PC sembrada activa el navegador primero y toma las 14', async () => {
    const datos = {};
    const navegador = navegadorDeMentira();
    const lib = { ...libDeMentira(), base: 'http://x', registrar: vi.fn() };
    await recorrerAdministracion({
      navegador,
      siembra: { ...siembraDelGuion(), pc: { ...PC } },
      datos,
      lib,
      api: apiDelGuion(),
    });
    expect(datos.capturadas).toEqual(nombres(CAPTURAS));
    expect(tomadas).toHaveLength(14);
    expect(datos.pcActivada).toBe(PC.nombre);
    // Un solo contexto: el de la activación, y en él entra el supervisor (`entrar` recibe ese contexto).
    expect(navegador.abiertos).toHaveLength(1);
    const [ctx] = navegador.abiertos;
    expect(ctx.opciones).toEqual({ viewport: { width: 1280, height: 720 }, locale: 'es-MX' });
    const [llamada] = lib.entrar.mock.calls;
    expect(llamada[1]).toBe('supervisor');
    expect(await llamada[0].newContext()).toBe(ctx);
    const hechas = ctx.paginas[0].hechas;
    expect(hechas[0]).toEqual(['goto', 'http://x/']);
    expect(hechas).toContainEqual(['fill', 'Código de activación', PC.codigo]);
    expect(hechas).toContainEqual(['fill', 'Nombre de esta computadora (opcional)', PC.nombre]);
    expect(hechas.slice(-2)).toEqual([['espera', 'Usuario'], ['close']]);
    expect(lib.registrar).toHaveBeenCalledWith('activar-pc', ctx.paginas[0]);
    expect(lib.irA.mock.calls.map(([, , sub]) => sub)).toContain('PCs');
  });

  it('IT-1406: sin la PC sembrada no activa nada y 06/07 no se toman', async () => {
    const datos = {};
    const navegador = navegadorDeMentira();
    const lib = libDeMentira();
    await recorrerAdministracion({
      navegador,
      siembra: siembraDelGuion(),
      datos,
      lib,
      api: apiDelGuion(),
    });
    expect(navegador.abiertos).toEqual([]);
    expect(lib.entrar.mock.calls[0][0]).toBe(navegador);
    expect(datos).not.toHaveProperty('pcActivada');
    for (const n of APAGADAS) expect(datos.capturadas).not.toContain(n);
    expect(lib.irA.mock.calls.map(([, , sub]) => sub)).not.toContain('PCs');
  });

  it('IT-1406: pedir las de PCs sin la PC sembrada se detiene antes de fotografiarlas', async () => {
    const datos = {};
    await expect(
      recorrerAdministracion({
        navegador: navegadorDeMentira(),
        siembra: siembraDelGuion(),
        datos,
        lib: libDeMentira(),
        api: apiDelGuion(),
        capturas: capturasHabilitadas({ esperan: {} }),
      }),
    ).rejects.toThrow(/piden la PC sembrada/);
    for (const n of APAGADAS) expect(datos.capturadas).not.toContain(n);
  });

  it('IT-1406: activarComoPc exige el código y el nombre', async () => {
    await expect(activarComoPc(navegadorDeMentira(), { nombre: 'x' })).rejects.toThrow(
      /falta la PC sembrada/,
    );
  });

  it('la solicitud la pide vendedor1 por la API y el supervisor la rechaza después, con motivo', async () => {
    const api = apiDelGuion();
    await recorrerAdministracion({
      navegador: {},
      siembra: siembraDelGuion(),
      datos: {},
      lib: libDeMentira(),
      api,
    });
    const escrituras = api.llamadas.filter((l) => l.metodo !== 'GET');
    expect(escrituras.map((l) => `${l.token} ${l.ruta}`)).toEqual([
      'tk-vendedor1 /ven/precios/calcular',
      'tk-vendedor1 /ven/documentos',
      'tk-supervisor1 /core/autorizaciones/sol-1/rechazar',
    ]);
    expect(escrituras.at(-1).cuerpo).toEqual({ motivo: TEXTOS.solicitud.motivoDelRechazo });
  });

  it('si la solicitud no está pendiente, no fotografía la bandeja, pero igual la rechaza', async () => {
    const api = apiDelGuion({ otraSolicitud: true });
    const datos = {};
    await expect(
      recorrerAdministracion({
        navegador: {},
        siembra: siembraDelGuion(),
        datos,
        lib: libDeMentira(),
        api,
      }),
    ).rejects.toThrow(/solicitud pendiente: la solicitud sol-1 no está/);
    expect(datos.capturadas).not.toContain('08-autorizaciones');
    expect(api.llamadas.at(-1).ruta).toBe('/core/autorizaciones/sol-1/rechazar');
  });

  it('si el límite en pantalla no es el sembrado, se detiene antes de fotografiar los permisos', async () => {
    const datos = {};
    await expect(
      recorrerAdministracion({
        navegador: {},
        siembra: siembraDelGuion(),
        datos,
        lib: libDeMentira('0'),
        api: apiDelGuion(),
      }),
    ).rejects.toThrow(/límite del rol en pantalla: el límite dice «0» y no 5/);
    expect(datos.capturadas).toEqual(['01-usuarios', '02-usuario-nuevo', '03-roles']);
  });

  it('con una apagada, salta su paso y toma las demás (sin la bandeja, no pide ninguna solicitud)', async () => {
    const datos = {};
    const api = apiDelGuion();
    await recorrerAdministracion({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      api,
      capturas: capturasHabilitadas({ esperan: { ...ESPERAN_FICHA, '08-autorizaciones': 'x' } }),
    });
    expect(datos.capturadas).toHaveLength(11);
    expect(datos.capturadas).not.toContain('08-autorizaciones');
    expect(api.llamadas).toEqual([]);
  });

  it('se llega con clics: una sola entrada (supervisor) y lo demás por el menú', async () => {
    const lib = libDeMentira();
    await recorrerAdministracion({
      navegador: {},
      siembra: siembraDelGuion(),
      datos: {},
      lib,
      api: apiDelGuion(),
    });
    expect(lib.entrar.mock.calls.map((x) => x[1])).toEqual(['supervisor']);
    expect(lib.irA.mock.calls.map(([, seccion, sub]) => [seccion, sub])).toEqual([
      ['Administración', 'Usuarios'],
      ['Administración', 'Roles'],
      ['Administración', 'Sucursales y empresa'],
      ['Administración', 'Autorizaciones'],
      ['Administración', 'Bitácora'],
      ['Reportes', undefined],
    ]);
  });
});

describe('comprobar', () => {
  const extra = () => ({
    ...siembraDelGuion(),
    estados: {
      usuarios: { activos: 7, desactivado: 'desactivado', nuevo: null },
      roles: {
        semilla: 12,
        nuevo: { esSemilla: false, limite: 5, asignado: false },
        limiteDeQuienPide: 0,
      },
      sucursales: 1,
      bitacora: 40,
      reportes: { grupos: [...TEXTOS.reportes.grupos], conVentas: true, hoy: 3, sinDatos: 0 },
    },
  });
  const capturasDe = (e, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e);
    return lista.map((x) => ({ ...x, texto: (debe[x.nombre] ?? []).join('\n') }));
  };
  const correr = async (capturas, e = extra(), estados = {}, pcActivada) => {
    const desde = resultados.length;
    await comprobar({
      v: { datos: { capturas, estados, ...(pcActivada ? { pcActivada } : {}) } },
      extra: e,
    });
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

  it('IT-1406: con la bandera, en verde solo con las 14 y la PC activada', async () => {
    const e = { ...extra(), pc: { ...PC }, pcConParDeClaves: true };
    const todas = capturasDe(e, CAPTURAS);
    expect((await correr(todas, e, {}, PC.nombre)).filter((x) => !x.ok)).toEqual([]);
    const con12 = await correr(capturasDe(e), e, {}, PC.nombre);
    expect(con12.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
    const sinActivar = await correr(todas, e);
    expect(sinActivar.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual administración: el navegador se activó como la PC sembrada',
    ]);
  });

  it('IT-1406: sin la bandera, las 14 no cuentan como correctas (06/07 sobran)', async () => {
    const r = await correr(capturasDe(extra(), CAPTURAS));
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una contraseña sale en el texto de una captura', async () => {
    const capturas = capturasDe(extra());
    capturas[1] = { ...capturas[1], texto: capturas[1].texto + '\nHm42vRt' };
    const r = await correr(capturas);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual administración: ninguna contraseña en el texto de las capturas',
    ]);
  });

  it('falla si una pantalla no muestra lo esperado o un estado no se alcanzó', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: 'Usuarios' };
    const e = extra();
    e.estados.reportes.sinDatos = 2;
    const r = await correr(capturas, e, { 'solicitud pendiente': ['no está'] });
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual administración · administracion/01-usuarios: muestra lo que pide la ficha',
      'Manual administración: estados alcanzados antes de fotografiar',
      'Manual administración: estados del guion alcanzados',
    ]);
  });
});
