// IT-1311: el capítulo de Clientes del recorrido `manual` (capítulos `clientes/` y `seguimiento/` del manual). Corre en Node,
// sin navegador ni servidor: la API es de mentira, la página del guion también y `capturaManual` se reemplaza para anotar qué
// se capturó.
// AC-1311-1: la lista exacta de capturas (carpeta, nombre y cantidad: 9 + 9, ninguna †) y que ninguna siembra, nombre de archivo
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
  CLIENTE,
  COTIZACION,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  PRODUCTO,
  TEXTOS,
  comprobar,
  csvDeImportacion,
  entornoDesechable,
  exigirEntornoDesechable,
  lineasDe,
  masDias,
  preparar,
  primeroDelMes,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-clientes.mjs';
import { CLIENTE as CLIENTES_DE_VENTAS, TEXTOS as TEXTOS_DE_VENTAS } from './manual-ventas.mjs';
import {
  USO as USO_DE_INVENTARIOS,
  TEXTOS as TEXTOS_DE_INVENTARIOS,
} from './manual-inventarios.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  SEGUIMIENTO,
  capturasHabilitadas,
  capturasPendientes,
  recorrerClientes,
} from './navegador/manual-clientes.mjs';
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
const RUTAS_TER = fileURLToPath(
  new URL('../../aplicacion/src/app/ter-cat/rutas.ts', import.meta.url),
);
const RUTAS_CRM = fileURLToPath(new URL('../../aplicacion/src/app/crm/rutas.ts', import.meta.url));

/** La tabla de la ficha IT-1311, tal cual: carpeta, archivo (sin `.png`) y la ruta que el capítulo da a su pantalla. */
const FICHA = [
  ['clientes', '01-terceros', '/clientes/terceros'],
  ['clientes', '02-tercero-nuevo', '/clientes/terceros'],
  ['clientes', '03-ficha-del-tercero', '/clientes/terceros/:id'],
  ['clientes', '04-posible-duplicado', '/clientes/terceros'],
  ['clientes', '05-unidades', '/clientes/unidades'],
  ['clientes', '06-cambio-de-propietario', '/clientes/unidades'],
  ['clientes', '07-clasificaciones', '/clientes/clasificaciones'],
  ['clientes', '08-importacion', '/clientes/importacion'],
  ['clientes', '09-consumos-por-unidad', '/clientes/consumos'],
  ['seguimiento', '01-mis-tareas', '/seguimiento/tareas'],
  ['seguimiento', '02-por-seguir', '/seguimiento/cotizaciones'],
  ['seguimiento', '03-prospectos', '/seguimiento/prospectos'],
  ['seguimiento', '04-oportunidades', '/seguimiento/oportunidades'],
  ['seguimiento', '05-embudo', '/seguimiento/embudo'],
  ['seguimiento', '06-segmentos', '/seguimiento/segmentos'],
  ['seguimiento', '07-etapas', '/seguimiento/etapas'],
  ['seguimiento', '08-equipo', '/seguimiento/equipo'],
  ['seguimiento', '09-indicadores', '/seguimiento/indicadores'],
];
const CARPETAS = ['clientes', 'seguimiento'];
const conCarpeta = (lista) => lista.map((x) => `${x.carpeta}/${x.nombre}`);
const leerCapitulo = (carpeta) =>
  readdirSync(join(MANUAL, carpeta))
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(MANUAL, carpeta, n), 'utf8'))
    .join('\n');

describe('la lista de capturas (AC-1311-1)', () => {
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
    expect(CARPETAS.map(porCarpeta)).toEqual([9, 9]);
  });

  it('una captura que espera ficha sale y queda pendiente con su motivo (la clave lleva la carpeta)', () => {
    const esperan = { 'seguimiento/01-mis-tareas': 'espera otra ficha' };
    expect(conCarpeta(capturasHabilitadas({ esperan }))).not.toContain('seguimiento/01-mis-tareas');
    expect(conCarpeta(capturasHabilitadas({ esperan }))).toContain('clientes/01-terceros');
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'seguimiento', nombre: '01-mis-tareas', motivo: 'espera otra ficha' },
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

  it('el texto alternativo es el que trae la ficha y con el que el capítulo cita la imagen', () => {
    for (const x of CAPTURAS)
      expect(leerCapitulo(x.carpeta), `${x.carpeta}/${x.nombre}`).toContain(
        `![${x.alt}](imagenes/${x.nombre}.png)`,
      );
    // En Clientes, el de la referencia por pantalla (el capítulo usa uno más largo).
    const ref = readFileSync(join(MANUAL, 'clientes', 'referencia.md'), 'utf8');
    for (const x of CAPTURAS.filter((y) => y.carpeta === 'clientes'))
      expect(ref, x.nombre).toContain(`![${x.alt}](imagenes/${x.nombre}.png)`);
  });

  it('cada ruta existe en las rutas de la aplicación (Clientes y Seguimiento)', () => {
    const rutas = readFileSync(RUTAS_TER, 'utf8') + readFileSync(RUTAS_CRM, 'utf8');
    for (const x of CAPTURAS) {
      const hija = x.ruta.replace(/^\/(clientes|seguimiento)\//, '');
      expect(rutas, x.ruta).toMatch(new RegExp(`(path|ruta): '${hija}'`));
    }
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const usados = [
      ...Object.values(CLIENTE).map((i) => plan.clientes[i].nombre),
      ...Object.values(PRODUCTO).map((i) => plan.productos[i].nombre),
    ];
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(),
      ...usados,
    ];
    expect(textos.length).toBeGreaterThan(150);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: {
        ...TEXTOS,
        prospectos: [['Prospecto de prueba', 'Llamada', 'Alta', 'Filtros']],
      },
    });
    expect(mutado.filter(malo)).toEqual(['Prospecto de prueba']);
  });
});

describe('lo que se siembra', () => {
  it('no choca con los demás capítulos: clientes, productos, tipos de unidad y la persona', () => {
    // Ningún cliente que otro capítulo elige en pantalla o cobra recibe unidades, documentos ni oportunidades de aquí.
    const deVentas = new Set(Object.values(CLIENTES_DE_VENTAS));
    for (const quien of ['ficha', 'nuevoPropietario'])
      expect(deVentas.has(CLIENTE[quien]), quien).toBe(false);
    expect(CLIENTE.ficha).not.toBe(USO_DE_INVENTARIOS.clienteDeTaller);
    // Ningún producto de las reglas de descuento de Ventas, y ninguna línea de 12 piezas o más (la regla por volumen).
    const deReglas = TEXTOS_DE_VENTAS.reglas.map((r) => r.producto).filter((x) => x !== undefined);
    expect(deReglas).toEqual([22, 23]);
    for (const i of Object.values(PRODUCTO)) expect(deReglas).not.toContain(i);
    for (const [, lineas] of [...TEXTOS.consumos, ...TEXTOS.cotizaciones])
      for (const [, cantidad] of lineas) expect(cantidad).toBeLessThan(12);
    // Los tipos de unidad no repiten la clave ni el nombre del de Inventarios.
    const deInventarios = TEXTOS_DE_INVENTARIOS.taller.tipoUnidad;
    for (const x of TEXTOS.tiposDeUnidad) {
      expect(x.clave).not.toBe(deInventarios.clave);
      expect(x.nombre).not.toBe(deInventarios.nombre);
    }
    expect(TEXTOS.unidades.map((u) => u[1])).not.toContain(
      TEXTOS_DE_INVENTARIOS.taller.unidad.identificador,
    );
    // La persona nueva no es ninguna de la siembra común.
    expect(plan.usuarios.map((u) => u.acceso)).not.toContain(TEXTOS.vendedor.acceso);
    expect(plan.usuarios.map((u) => u.nombre)).not.toContain(TEXTOS.vendedor.nombre);
  });

  it('el alta del aviso de duplicado es del cliente de la ficha y el alta nueva no se parece a nadie', () => {
    expect(plan.clientes[CLIENTE.ficha].nombre.startsWith(TEXTOS.duplicado.nombre)).toBe(true);
    const telefonos = [
      ...plan.clientes.map((x) => x.telefono),
      ...plan.proveedores.map((x) => x.telefono),
    ];
    expect(telefonos).not.toContain(TEXTOS.terceroNuevo.telefono);
    expect(plan.clientes.map((x) => x.nombre)).not.toContain(TEXTOS.terceroNuevo.nombre);
  });

  it('las etapas, oportunidades y segmentos son coherentes', () => {
    const nombres = new Set(TEXTOS.etapas.map((e) => e[0]));
    expect(TEXTOS.etapas.map((e) => e[3]).sort()).toEqual([
      'abierta',
      'abierta',
      'abierta',
      'abierta',
      'ganada',
      'perdida',
    ]);
    for (const o of TEXTOS.oportunidades) {
      expect(nombres.has(o[5]), o[0]).toBe(true);
      expect(o[3]).toMatch(/^[A-Z]{3}$/);
      expect(o[4]).toBeGreaterThan(0);
    }
    expect(new Set(TEXTOS.oportunidades.map((o) => o[3])).size).toBe(2);
    const claves = new Set(TEXTOS.clasificaciones.map((x) => x.clave));
    for (const x of TEXTOS.segmentos)
      for (const k of x.clasificaciones ?? []) expect(claves.has(k)).toBe(true);
    for (const k of Object.values(TEXTOS.enClasificacion)) expect(claves.has(k)).toBe(true);
    expect(TEXTOS.tareas.filter((x) => x[2] < 0)).toHaveLength(1);
    expect(TEXTOS.tareas.filter((x) => x[2] === 0)).toHaveLength(1);
    expect(TEXTOS.tareas.filter((x) => x[2] === 1)).toHaveLength(1);
  });

  it('el CSV de la importación trae columnas de la plantilla y ninguna fila sin nombre ni rol', () => {
    const [encabezado, ...filas] = csvDeImportacion().trim().split('\r\n');
    expect(encabezado.split(',')).toEqual([
      'clave_externa',
      'nombre',
      'tipo_persona',
      'roles',
      'telefono',
    ]);
    for (const f of filas) expect(f.split(',')).toHaveLength(5);
  });

  it('fechas y totales', () => {
    expect(masDias('2026-12-30', 2)).toBe('2027-01-01');
    expect(masDias('2026-03-01', -1)).toBe('2026-02-28');
    expect(primeroDelMes('2026-12-30')).toBe('2026-12-01');
    const d = lineasDe(plan, null, [
      ['aceite', 3],
      ['plafon', 2],
    ]);
    expect(d.total).toBe(
      plan.productos[PRODUCTO.aceite].precio * 3 + plan.productos[PRODUCTO.plafon].precio * 2,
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual clientes: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const HOY = '2026-12-30';

function apiDeMentira({ sinParecidas = false, sinUnidad = false } = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const terceros = new Map();
  const clasificaciones = [];
  const tipos = [];
  const unidades = [];
  const documentos = [];
  const etapas = [];
  const prospectos = [];
  const oportunidades = [];
  const cotizaciones = [];
  const interacciones = [];
  const tareas = [];
  const segmentos = [];
  let pidio = 0;
  const rolVendedor = { id: id(), nombre: plan.roles.find((r) => r.origen === 'Vendedor').nombre };
  const usuarios = [];
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino, consulta = ''] = ruta.split('?');
    const q = new URLSearchParams(consulta);
    const m = (re) => re.exec(camino);
    let x;
    if (metodo === 'POST' && camino === '/ter/clasificaciones') {
      const c = { id: id(), ...cuerpo };
      clasificaciones.push(c);
      return [201, c];
    }
    if (metodo === 'GET' && camino === '/ter/clasificaciones')
      return [200, { datos: clasificaciones }];
    if ((x = m(/^\/ter\/terceros\/(?!buscar-duplicados$)([^/]+)$/))) {
      const t = terceros.get(x[1]) ?? { id: x[1], version: 1, clasificacionId: null };
      terceros.set(x[1], t);
      if (metodo === 'GET') return [200, t];
      if (cuerpo.version !== t.version) return [409, { codigo: 'core.version_obsoleta' }];
      Object.assign(t, cuerpo, { version: t.version + 1 });
      return [200, t];
    }
    if (camino === '/ter/terceros/buscar-duplicados') {
      const ficha = plan.clientes[CLIENTE.ficha];
      const parecida =
        !sinParecidas &&
        cuerpo.telefono === ficha.telefono &&
        ficha.nombre.startsWith(cuerpo.nombre);
      return [
        200,
        { coincidencias: parecida ? [{ tercero: { id: 'ficha' }, criterios: ['telefono'] }] : [] },
      ];
    }
    if (camino === '/ter/tipos-unidad') {
      if (metodo === 'GET') return [200, { datos: tipos }];
      const t = { id: id(), ...cuerpo };
      tipos.push(t);
      return [201, t];
    }
    if (camino === '/ter/unidades') {
      if (metodo === 'GET')
        return [200, { datos: unidades.filter((u) => u.estado === q.get('estado')) }];
      if (typeof cuerpo.lecturaUso !== 'number') return [422, { codigo: 'core.datos_invalidos' }];
      const u = { id: id(), estado: 'activa', ...cuerpo };
      if (!(sinUnidad && cuerpo.identificador === 'ECO-302')) unidades.push(u);
      return [201, u];
    }
    if (camino === '/core/roles') return [200, { datos: [rolVendedor] }];
    if (metodo === 'POST' && camino === '/core/usuarios') {
      const u = { id: id(), ...cuerpo, contrasenaTemporal: 'temporal' };
      usuarios.push(u);
      return [201, u];
    }
    if (m(/^\/core\/usuarios\/[^/]+\/asignaciones$/)) return [201, { id: id() }];
    if (camino === '/core/sesiones/contrasena') return [204, null];
    if (camino === '/crm/pendientes') {
      const mias = tareas.filter((t) => t.token === token);
      const cuenta = (f) => mias.filter((t) => f(t.fechaCompromiso)).length;
      return [
        200,
        {
          fecha: HOY,
          vencidas: cuenta((f) => f < HOY),
          paraHoy: cuenta((f) => f === HOY),
          porVencer: cuenta((f) => f === masDias(HOY, 1)),
        },
      ];
    }
    if (camino === '/ven/documentos') {
      if (!cuerpo.autorizacionId) {
        pidio++;
        return [428, { solicitudId: 'sol-credito' }];
      }
      const d = { id: id(), folio: `V-${documentos.length + 1}`, ...cuerpo };
      documentos.push(d);
      return [201, d];
    }
    if (m(/^\/core\/autorizaciones\/[^/]+\/aprobar$/)) return [204, null];
    if (camino === '/ven/consumos-por-unidad')
      return [
        200,
        {
          datos: [],
          totales: {
            documentos: documentos.filter((d) => d.clienteId === q.get('clienteId') && d.unidadId)
              .length,
          },
        },
      ];
    if (camino === '/crm/etapas') {
      if (metodo === 'GET') return [200, { datos: etapas }];
      const e = { id: id(), ...cuerpo };
      etapas.push(e);
      return [201, e];
    }
    if (camino === '/crm/prospectos') {
      if (metodo === 'GET') return [200, { datos: prospectos }];
      const p = { tercero: { id: id(), nombre: cuerpo.nombre }, ...cuerpo };
      prospectos.push(p);
      return [201, p];
    }
    if (camino === '/crm/oportunidades') {
      if (metodo === 'GET') return [200, { datos: oportunidades }];
      const primera = etapas.find((e) => e.tipo === 'abierta');
      const o = {
        id: id(),
        version: 1,
        estado: 'abierta',
        etapa: { nombre: primera.nombre },
        ...cuerpo,
      };
      oportunidades.push(o);
      return [201, o];
    }
    if ((x = m(/^\/crm\/oportunidades\/([^/]+)\/avanzar$/))) {
      const o = oportunidades.find((y) => y.id === x[1]);
      if (cuerpo.version !== o.version) return [409, { codigo: 'core.version_obsoleta' }];
      o.etapa = { nombre: etapas.find((e) => e.id === cuerpo.etapaId).nombre };
      o.version++;
      return [200, o];
    }
    if (camino === '/crm/embudo') {
      const por = new Map();
      for (const o of oportunidades) {
        const lista = por.get(o.etapa.nombre) ?? new Set();
        lista.add(o.moneda);
        por.set(o.etapa.nombre, lista);
      }
      return [
        200,
        {
          etapas: [...por].map(([nombre, monedas]) => ({
            etapa: { nombre },
            totales: [...monedas].map((moneda) => ({ moneda })),
          })),
        },
      ];
    }
    if (metodo === 'POST' && camino === '/ven/cotizaciones') {
      const c = { id: id(), folio: `C-${cotizaciones.length + 1}`, ...cuerpo, token };
      cotizaciones.push(c);
      return [201, c];
    }
    if (camino === '/crm/interacciones') {
      interacciones.push(cuerpo);
      tareas.push({ ...cuerpo.tarea, token, responsable: { id: 'vendedor2' } });
      return [201, { interaccion: { id: id() } }];
    }
    if (camino === '/crm/seguimiento') {
      const mias = cotizaciones.filter((c) => c.token === token);
      return [
        200,
        {
          datos: mias.map((c) => ({
            folio: c.folio,
            porVencer: c.vigenteHasta === masDias(HOY, 1),
            ultimaInteraccion: interacciones.some((i) => i.relacionado?.id === c.id) ? {} : null,
          })),
        },
      ];
    }
    if (camino === '/crm/tareas') {
      if (metodo === 'GET') return [200, { datos: tareas }];
      const t = {
        id: id(),
        ...cuerpo,
        token,
        responsable: { id: cuerpo.responsableId ?? 'vendedor2' },
      };
      tareas.push(t);
      return [201, t];
    }
    if (camino === '/crm/segmentos') {
      if (metodo === 'GET') return [200, { datos: segmentos }];
      segmentos.push(cuerpo);
      return [201, cuerpo];
    }
    if (camino === '/crm/indicadores')
      return [
        200,
        {
          tareas: { vencidas: tareas.filter((t) => t.fechaCompromiso < HOY).length },
          clientesSinCompra: { total: q.get('diasSinCompra') ? 3 : 0 },
        },
      ];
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
      return { token: `token-${acceso}` };
    },
  };
  /** Las sentencias que se mandan a la base: la vencida y la por vencer se fechan aquí, como lo haría MySQL. */
  const sql = (consulta) => {
    llamadas.push({ metodo: 'SQL', ruta: consulta });
    const [, fecha, cual] = /= '([\d-]+)' WHERE id = UUID_TO_BIN\('([^']+)'\)/.exec(consulta) ?? [];
    if (consulta.startsWith('UPDATE crm_tarea'))
      tareas.find((t) => t.id === cual).fechaCompromiso = fecha;
    if (consulta.startsWith('UPDATE ven_cotizacion'))
      cotizaciones.find((t) => t.id === cual).vigenteHasta = fecha;
    return [];
  };
  return {
    c,
    sql,
    llamadas,
    terceros,
    unidades,
    documentos,
    oportunidades,
    cotizaciones,
    tareas,
    segmentos,
    usuarios,
    clasificaciones,
    pidio: () => pidio,
  };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const productos = Object.fromEntries(
    plan.productos.map((p) => [p.codigo, { id: id(), codigo: p.codigo, nombre: p.nombre }]),
  );
  const clientes = plan.clientes.map((x, i) => ({
    id: i === CLIENTE.ficha ? 'ficha' : id(),
    nombre: x.nombre,
    credito: Boolean(x.credito),
  }));
  return {
    admin: 'token-admin',
    empresaId: id(),
    productos,
    clientes,
    usuarios: {
      supervisor1: {
        acceso: 'supervisor1',
        contrasena: 'x4',
        nombre: 'Laura Méndez Ortiz',
        id: id(),
      },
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
        sql: api.sql,
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
  });

  it('deja cada estado de los dos capítulos, lo comprueba por la API y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const x = await preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql });
    expect(verificarEstados(x.estados)).toEqual([]);
    // Cada cliente clasificado con la versión vigente; el de la ficha, en «Transportista y flotilla».
    const flotilla = api.clasificaciones.find((c) => c.clave === 'FLOTILLA');
    expect(api.terceros.get('ficha')).toMatchObject({ clasificacionId: flotilla.id, version: 2 });
    // Los documentos: a crédito, con unidad, autorizados por el administrador y del vendedor nuevo.
    expect(api.pidio()).toBe(TEXTOS.consumos.length);
    expect(api.documentos).toHaveLength(TEXTOS.consumos.length);
    for (const d of api.documentos) {
      expect(d).toMatchObject({
        aCredito: true,
        clienteId: 'ficha',
        autorizacionId: 'sol-credito',
      });
      expect(d.unidadId).toBeTruthy();
    }
    expect(
      api.llamadas
        .filter((l) => l.ruta === '/ven/documentos')
        .every((l) => l.token === 'token-vendedor2'),
    ).toBe(true);
    // La persona nueva, con la copia del rol Vendedor.
    expect(api.usuarios.map((u) => u.nombreAcceso)).toEqual(['vendedor2']);
    expect(x.vendedor).toMatchObject({ acceso: 'vendedor2', nombre: TEXTOS.vendedor.nombre });
    // Las oportunidades quedaron cada una en su etapa (nacen en la primera abierta).
    expect(api.oportunidades.map((o) => o.etapa.nombre)).toEqual(
      TEXTOS.oportunidades.map((o) => o[5]),
    );
    // La vencida y la por vencer se fecharon en la base, con identificadores verificados.
    const sentencias = api.llamadas.filter((l) => l.metodo === 'SQL').map((l) => l.ruta);
    expect(sentencias).toHaveLength(2);
    expect(sentencias.some((s) => s.includes(`'${masDias(HOY, -2)}'`))).toBe(true);
    expect(sentencias.some((s) => s.includes(`'${masDias(HOY, 1)}'`))).toBe(true);
    expect(api.cotizaciones[COTIZACION.porVencer].vigenteHasta).toBe(masDias(HOY, 1));
    // Los números viajan como números.
    for (const l of api.llamadas.filter(
      (y) => y.metodo === 'POST' && y.ruta === '/crm/oportunidades',
    ))
      expect(typeof l.cuerpo.montoEstimado).toBe('number');
    // Los segmentos llevan la versión del esquema y los identificadores de las clasificaciones.
    expect(api.segmentos[0].criterios).toEqual({
      version: 1,
      clasificaciones: [flotilla.id],
      roles: ['cliente'],
      conUnidades: true,
    });
    // Lo que recibe el guion.
    expect(x.hoy).toBe(HOY);
    expect(x.desde).toBe('2026-12-01');
    expect(x.consumos.folios).toEqual(['V-1', 'V-2', 'V-3']);
    expect(x.cotizaciones).toEqual(['C-1', 'C-2', 'C-3']);
    expect(x.duplicado.telefono).toBe(plan.clientes[CLIENTE.ficha].telefono);
    expect(x.cambioDePropietario.cliente).toBe(plan.clientes[CLIENTE.nuevoPropietario].nombre);
    expect(x.supervisor).toEqual({
      acceso: 'supervisor1',
      contrasena: 'x4',
      nombre: 'Laura Méndez Ortiz',
    });
  });

  it('falla si un estado no se alcanza (AC-1311-3): sin fichas parecidas, el guion crearía el tercero', async () => {
    const api = apiDeMentira({ sinParecidas: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql }),
    ).rejects.toThrow(/estados no alcanzados: .*ficha parecida/);
  });

  it('falla si falta una unidad', async () => {
    const api = apiDeMentira({ sinUnidad: true });
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql }),
    ).rejects.toThrow(/unidades activas que faltan: ECO-302/);
  });
});

const bueno = () => ({
  clasificaciones: 4,
  tiposDeUnidad: 3,
  fichaClasificada: true,
  unidades: ['ECO-301', 'ECO-302', 'CPA-12', 'ECO-214'],
  duplicado: true,
  consumos: 3,
  pendientes: { vencidas: 1, paraHoy: 2, porVencer: 1 },
  porSeguir: { filas: 3, porVencer: 1, conSeguimiento: 1, sinSeguimiento: 2 },
  prospectos: 4,
  oportunidades: { abiertas: 5, etapas: 4 },
  embudo: { etapas: 4, monedas: 2 },
  segmentos: 3,
  etapas: { total: 6, tipos: ['abierta', 'ganada', 'perdida'] },
  equipo: { responsables: 2 },
  indicadores: { vencidas: 1, sinCompra: 5 },
});

describe('verificarEstados', () => {
  it('sin problemas cuando todo está (aunque otro capítulo deje más unidades)', () => {
    expect(verificarEstados(bueno())).toEqual([]);
  });
  it.each([
    ['clasificaciones de clientes', (l) => (l.clasificaciones = 3)],
    ['tipos de unidad', (l) => (l.tiposDeUnidad = 0)],
    ['su clasificación', (l) => (l.fichaClasificada = false)],
    ['unidades activas que faltan: CPA-12', (l) => (l.unidades = ['ECO-301', 'ECO-302'])],
    ['ficha parecida', (l) => (l.duplicado = false)],
    ['consumos por unidad', (l) => (l.consumos = 2)],
    ['tareas vencidas', (l) => (l.pendientes.vencidas = 0)],
    ['tareas de hoy', (l) => (l.pendientes.paraHoy = 1)],
    ['tareas por vencer', (l) => (l.pendientes.porVencer = 0)],
    ['cotizaciones por seguir', (l) => (l.porSeguir.filas = 2)],
    ['cotizaciones por vencer', (l) => (l.porSeguir.porVencer = 0)],
    ['cotizaciones con seguimiento', (l) => (l.porSeguir.conSeguimiento = 0)],
    ['cotizaciones sin seguimiento', (l) => (l.porSeguir.sinSeguimiento = 0)],
    ['prospectos', (l) => (l.prospectos = 3)],
    ['oportunidades abiertas', (l) => (l.oportunidades.abiertas = 4)],
    ['etapas con oportunidades', (l) => (l.oportunidades.etapas = 1)],
    ['etapas del embudo', (l) => (l.embudo.etapas = 0)],
    ['monedas en el embudo', (l) => (l.embudo.monedas = 1)],
    ['segmentos', (l) => (l.segmentos = 2)],
    ['etapas: 5', (l) => (l.etapas.total = 5)],
    ['tipo ganada', (l) => (l.etapas.tipos = ['abierta', 'perdida'])],
    ['responsables', (l) => (l.equipo.responsables = 1)],
    ['indicadores: tareas vencidas', (l) => (l.indicadores.vencidas = 0)],
    ['clientes sin compra', (l) => (l.indicadores.sinCompra = 0)],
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
    supervisor: { acceso: 'supervisor1', contrasena: 'x', nombre: 'Laura Méndez Ortiz' },
    vendedor: { acceso: 'vendedor2', contrasena: 'y', nombre: 'Tomás Espinoza Lara' },
    hoy: HOY,
    desde: '2026-12-01',
    ficha: {
      nombre: 'Autotransportes Lomaverde S.A. de C.V.',
      busqueda: 'Lomaverde',
      clasificacion: 'Transportista y flotilla',
    },
    terceroNuevo: { ...TEXTOS.terceroNuevo },
    duplicado: { nombre: 'Autotransportes Lomaverde', telefono: '477 001 5838' },
    unidades: ['ECO-301', 'ECO-302', 'CPA-12'],
    cambioDePropietario: {
      ...TEXTOS.cambioDePropietario,
      cliente: 'Carga Pesada Los Altos de Jalpa S.A. de C.V.',
    },
    clasificacion: 'Transportista y flotilla',
    importacion: { nombre: TEXTOS.importacion.archivo, contenido: csvDeImportacion() },
    consumos: { unidad: 'ECO-301', folios: ['V-1', 'V-2', 'V-3'] },
    tareas: {
      vencida: 'Llamar para confirmar pedido',
      hoy: 'Confirmar si autorizan la cotización',
    },
    cotizaciones: ['C-1', 'C-2', 'C-3'],
    prospectos: TEXTOS.prospectos.map((x) => x[0]),
    oportunidades: TEXTOS.oportunidades.map((x) => x[0]),
    etapas: TEXTOS.etapas.map((x) => x[0]),
    segmentos: TEXTOS.segmentos.map((x) => x.nombre),
    tareaDelSupervisor: TEXTOS.tareaDelSupervisor[0],
    diasSinCompra: 30,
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
    await recorrerClientes({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
    });
    expect([...datos.capturadas].sort()).toEqual(conCarpeta(capturasHabilitadas()).sort());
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

  it('con una apagada, salta su paso y toma las demás; sin las del vendedor, no entra el vendedor', async () => {
    const datos = {};
    await recorrerClientes({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      capturas: capturasHabilitadas({ esperan: { 'clientes/09-consumos-por-unidad': 'x' } }),
    });
    expect(datos.capturadas).toHaveLength(17);
    expect(datos.capturadas).not.toContain('clientes/09-consumos-por-unidad');
    const lib = libDeMentira();
    await recorrerClientes({
      navegador: {},
      siembra: siembraDelGuion(),
      datos: {},
      lib,
      capturas: CAPTURAS.filter((x) => x.carpeta === 'clientes'),
    });
    expect(lib.entrar.mock.calls.map((x) => x[1])).toEqual(['supervisor']);
  });

  it('se llega con clics: dos entradas y lo demás por los menús de Clientes y Seguimiento', async () => {
    const lib = libDeMentira();
    await recorrerClientes({ navegador: {}, siembra: siembraDelGuion(), datos: {}, lib });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['supervisor', 'supervisor1'],
      ['vendedor', 'vendedor2'],
    ]);
    const llamadas = lib.irA.mock.calls.map(([, seccion, sub]) => [
      seccion instanceof RegExp ? 'Seguimiento' : seccion,
      sub ?? null,
    ]);
    expect(llamadas).toEqual([
      ['Clientes', null],
      ['Clientes', null],
      ['Clientes', 'Unidades'],
      ['Clientes', 'Clasificaciones'],
      ['Clientes', 'Importación'],
      ['Clientes', 'Consumos por unidad'],
      ['Seguimiento', 'Mis tareas'],
      ['Seguimiento', 'Por seguir'],
      ['Seguimiento', 'Prospectos'],
      ['Seguimiento', 'Oportunidades'],
      ['Seguimiento', 'Embudo'],
      ['Seguimiento', 'Segmentos'],
      ['Seguimiento', 'Etapas'],
      ['Seguimiento', 'Equipo'],
      ['Seguimiento', 'Indicadores'],
    ]);
  });

  it('el riel de Seguimiento se reconoce con y sin el número de pendientes', () => {
    expect(SEGUIMIENTO.test('Seguimiento')).toBe(true);
    expect(SEGUIMIENTO.test('Seguimiento, 1 pendiente')).toBe(true);
    expect(SEGUIMIENTO.test('Seguimiento, 3 pendientes')).toBe(true);
    expect(SEGUIMIENTO.test('Seguimiento comercial')).toBe(false);
  });
});

describe('comprobar', () => {
  const extra = () => ({ ...siembraDelGuion(), estados: bueno() });
  const capturasDe = (e, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e);
    return lista.map((x) => ({ ...x, texto: (debe[`${x.carpeta}/${x.nombre}`] ?? []).join('\n') }));
  };
  const correr = async (capturas, e = extra()) => {
    const desde = resultados.length;
    await comprobar({ v: { datos: { capturas } }, extra: e });
    return resultados.slice(desde);
  };

  it('cada captura tiene lo que debe mostrar, sin huecos', () => {
    const debe = textosEsperados(extra());
    expect(Object.keys(debe).sort()).toEqual(conCarpeta(CAPTURAS).sort());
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
    capturas[0] = { ...capturas[0], texto: 'Terceros' };
    const e = extra();
    e.estados.duplicado = false;
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual clientes · clientes/01-terceros: muestra lo que pide la ficha',
      'Manual clientes: estados alcanzados antes de fotografiar',
    ]);
  });
});
