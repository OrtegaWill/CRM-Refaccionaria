// IT-1405: el capítulo de Compras del recorrido `manual` (capítulo `compras/` del manual).
// Corre en Node, sin navegador ni servidor: la API es de mentira, la página del guion también y `capturaManual` se reemplaza
// para anotar qué se capturó.
// AC-1405-1: la lista exacta de capturas (10 nombres, carpeta `compras`, ninguna †) y que ninguna siembra, nombre de archivo ni
// texto alternativo lleva una palabra de la regla 1 (ni «de prueba»). Mutaciones que deben morir: quitar una captura de la
// lista (falla «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o sembrar un nombre con «de prueba»
// (falla «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra con un texto mutado).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import { TEXTOS as TEXTOS_DE_CATALOGO } from './manual-catalogo.mjs';
import {
  PERMISOS_DEL_SUPERVISOR,
  PERMISOS_DE_DOCUMENTOS,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  PROVEEDOR_COMUN,
  TEXTOS,
  UMBRAL_DE_LA_SUGERENCIA,
  comprobar,
  entornoDesechable,
  etiquetaDeRequisicion,
  exigirEntornoDesechable,
  impuestoDe,
  preparar,
  subtotalRecibido,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-compras.mjs';
import { TEXTOS as TEXTOS_DE_CREDITO } from './manual-credito.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  SUBSECCIONES,
  capturasHabilitadas,
  capturasPendientes,
  recorrerCompras,
} from './navegador/manual-compras.mjs';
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
const CAPITULO = fileURLToPath(
  new URL('../../../../docs/manual-usuario/compras/', import.meta.url),
);
const RUTAS_COM = fileURLToPath(
  new URL('../../aplicacion/src/app/compras/rutas.ts', import.meta.url),
);

/** La tabla de la ficha IT-1405, tal cual: archivo (sin `.png`) y la ruta de su pantalla. */
const FICHA = [
  ['01-compras-directas', '/compras/directas'],
  ['02-sugerencia', '/compras/sugerencia'],
  ['03-requisiciones', '/compras/requisiciones'],
  ['04-ordenes', '/compras/ordenes'],
  ['05-cotizaciones', '/compras/cotizaciones'],
  ['06-comparacion', '/compras/comparacion'],
  ['07-recepcion-parcial', '/compras/directas'],
  ['08-documentos-proveedor', '/compras/documentos-proveedor'],
  ['09-productos-proveedor', '/compras/productos-proveedor'],
  ['10-historial-costos', '/compras/costos'],
];
/** Dónde se cita cada imagen, según la tabla de la ficha («ídem» repite los capítulos de la fila anterior). */
const SE_CITA_EN = {
  '01-compras-directas': ['README.md', 'referencia.md'],
  '02-sugerencia': ['01-sugerencia-requisiciones-y-ordenes.md', 'referencia.md'],
  '03-requisiciones': ['01-sugerencia-requisiciones-y-ordenes.md', 'referencia.md'],
  '04-ordenes': ['01-sugerencia-requisiciones-y-ordenes.md', 'referencia.md'],
  '05-cotizaciones': ['02-cotizaciones.md', 'referencia.md'],
  '06-comparacion': ['02-cotizaciones.md', 'referencia.md'],
  '07-recepcion-parcial': ['03-recepcion-correccion-y-devolucion.md'],
  '08-documentos-proveedor': ['04-documento-del-proveedor.md', 'referencia.md'],
  '09-productos-proveedor': ['05-productos-y-costos.md', 'referencia.md'],
  '10-historial-costos': ['05-productos-y-costos.md', 'referencia.md'],
};
const leer = (archivo) => readFileSync(join(CAPITULO, archivo), 'utf8');
const citasDe = (texto) =>
  [...texto.matchAll(/!\[([^\]]*)\]\(imagenes\/([^)\s"']+)\.png\)/g)].map((m) => ({
    alt: m[1],
    nombre: m[2],
  }));

describe('la lista de capturas (AC-1405-1)', () => {
  it('es exactamente la tabla de la ficha: 10 nombres en la carpeta compras, con su ruta y en orden, sin †', () => {
    expect(CAPTURAS.map((x) => [x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS).toHaveLength(10);
    expect(new Set(CAPTURAS.map((x) => x.nombre)).size).toBe(10);
    expect(new Set(CAPTURAS.map((x) => x.carpeta))).toEqual(new Set(['compras']));
    expect(CAPTURAS.some((x) => x.daga)).toBe(false);
    for (const x of CAPTURAS) {
      expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
      expect(x.alt.trim().length, x.nombre).toBeGreaterThan(10);
    }
  });

  it('se toman las 10: ninguna † ni ninguna que espere ficha', () => {
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    expect(ESPERAN_FICHA).toEqual({});
    expect(capturasHabilitadas().map((x) => x.nombre)).toEqual(FICHA.map((x) => x[0]));
    expect(capturasPendientes()).toEqual([]);
  });

  it('una captura que espera ficha sale y queda pendiente con su motivo (la clave lleva la carpeta)', () => {
    const esperan = { 'compras/06-comparacion': 'espera otra ficha' };
    const nombres = capturasHabilitadas({ esperan }).map((x) => x.nombre);
    expect(nombres).not.toContain('06-comparacion');
    expect(nombres).toHaveLength(9);
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'compras', nombre: '06-comparacion', motivo: 'espera otra ficha' },
    ]);
  });

  it('las citas del capítulo, cuando están, son exactamente las de la ficha y con su texto alternativo', () => {
    // Las imágenes llegan con la corrida de GitHub; hasta entonces el capítulo no cita ninguna (regla 2 de
    // comprobar-manual.mjs). En cuanto cita alguna, deben estar todas, en los capítulos de la ficha y con el texto de CAPTURAS.
    const archivos = readdirSync(CAPITULO).filter((n) => n.endsWith('.md'));
    const citas = archivos.flatMap((a) => citasDe(leer(a)).map((c) => ({ ...c, archivo: a })));
    if (citas.length === 0) return;
    for (const x of CAPTURAS)
      for (const archivo of SE_CITA_EN[x.nombre])
        expect(leer(archivo), `${archivo}: ${x.nombre}`).toContain(
          `![${x.alt}](imagenes/${x.nombre}.png)`,
        );
    const conocidas = new Set(CAPTURAS.map((x) => x.nombre));
    expect(citas.filter((c) => !conocidas.has(c.nombre))).toEqual([]);
    for (const c of citas)
      expect(SE_CITA_EN[c.nombre], `${c.archivo}: ${c.nombre}`).toContain(c.archivo);
  });

  it('cada ruta existe en las rutas de Compras de la aplicación, y cada pestaña con su título', () => {
    const rutas = readFileSync(RUTAS_COM, 'utf8');
    for (const x of CAPTURAS) {
      const hija = x.ruta.replace(/^\/compras\//, '');
      expect(rutas, x.ruta).toMatch(new RegExp(`ruta: '${hija}'`));
    }
    for (const [titulo, ruta] of Object.values(SUBSECCIONES)) {
      const hija = ruta.replace(/^\/compras\//, '');
      expect(rutas, titulo).toMatch(new RegExp(`ruta: '${hija}',\\s+titulo: '${titulo}'`));
    }
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const usados = [
      plan.proveedores[PROVEEDOR_COMUN].nombre,
      plan.productos.find((p) => p.codigo === plan.umbrales[UMBRAL_DE_LA_SUGERENCIA].codigo).nombre,
    ];
    const textos = [
      ...CAPTURAS.flatMap((x) => [
        x.nombre,
        `${x.nombre}.png`,
        `${x.nombre}.txt`,
        x.alt,
        x.carpeta,
      ]),
      ...textosDelCapitulo(),
      ...usados,
    ];
    expect(textos.length).toBeGreaterThan(80);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: { ...TEXTOS, proveedor: { ...TEXTOS.proveedor, nombre: 'Proveedor de prueba' } },
    });
    expect(mutado.filter(malo)).toEqual(['Proveedor de prueba']);
  });
});

describe('lo que se siembra', () => {
  it('no choca con la siembra común ni con los demás capítulos', () => {
    const codigos = plan.productos.map((p) => p.codigo);
    const nombres = plan.productos.map((p) => p.nombre);
    for (const p of Object.values(TEXTOS.productos)) {
      expect(codigos).not.toContain(p.codigo);
      expect(nombres).not.toContain(p.nombre);
      expect(plan.unidades.map((u) => u.clave)).toContain(p.unidad);
    }
    expect(TEXTOS_DE_CATALOGO.productoNuevo.codigo).not.toBe(TEXTOS.productos.a.codigo);
    expect(TEXTOS_DE_CATALOGO.productoNuevo.codigo).not.toBe(TEXTOS.productos.b.codigo);
    expect(plan.proveedores.map((x) => x.nombre)).not.toContain(TEXTOS.proveedor.nombre);
    expect(TEXTOS_DE_CREDITO.proveedor.nombre).not.toBe(TEXTOS.proveedor.nombre);
    expect(TEXTOS_DE_CREDITO.proveedor.telefono).not.toBe(TEXTOS.proveedor.telefono);
    const folios = TEXTOS_DE_CREDITO.facturas.flatMap(([f, r]) => [f, r]);
    for (const x of [TEXTOS.factura.folio, TEXTOS.compraParcial.documento])
      expect(folios).not.toContain(x);
    // La búsqueda del combo encuentra solo al proveedor nuevo.
    expect(TEXTOS.proveedor.nombre).toContain(TEXTOS.proveedor.busqueda);
    for (const x of plan.proveedores) expect(x.nombre).not.toContain(TEXTOS.proveedor.busqueda);
  });

  it('la compra parcial deja pendiente en la bomba; la completa la trae a otro costo', () => {
    const [a] = TEXTOS.compraParcial.lineas;
    expect(a.recibida).toBeGreaterThan(0);
    expect(a.recibida).toBeLessThan(a.cantidad);
    const [b] = TEXTOS.compraCompleta.lineas;
    expect(b.producto).toBe(a.producto);
    expect(b.recibida).toBe(b.cantidad);
    expect(b.costo).not.toBe(a.costo);
  });

  it('las dos cotizaciones se pueden comparar: cada una gana en algo', () => {
    const { nuevo, comun } = TEXTOS.cotizaciones;
    expect(nuevo.plazo).toBeLessThan(comun.plazo);
    expect(comun.costos.a).toBeLessThan(nuevo.costos.a);
    expect(nuevo.costos.b).toBeLessThan(comun.costos.b);
    expect(Object.keys(nuevo.costos)).toEqual(Object.keys(TEXTOS.requisicion.lineas));
  });

  it('el subtotal y el impuesto de la factura se calculan al centavo', () => {
    expect(subtotalRecibido(TEXTOS.compraCompleta)).toBe(8340);
    expect(impuestoDe(8340)).toBe(1334.4);
    expect(impuestoDe(0.05)).toBe(0.01);
    expect(etiquetaDeRequisicion('S1Q-000001')).toBe('S1Q-000001 · Mostrador');
    expect(etiquetaDeRequisicion('S1Q-000001', null)).toBe('S1Q-000001');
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual compras: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const HOY = '2026-12-30';

function apiDeMentira({
  sinPermiso = null,
  sinRecibir = false,
  ordenSinEnviar = false,
  conLimite = false,
  costoUnico = false,
} = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const conceptos = [];
  const productosProveedor = [];
  const requisiciones = new Map();
  const cotizaciones = [];
  const ordenes = new Map();
  const compras = new Map();
  const costos = [];
  const documentos = new Map();
  let aprobadas = 0;
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino] = ruta.split('?');
    const q = new URLSearchParams(ruta.split('?')[1] ?? '');
    let x;
    if (metodo === 'GET' && camino === '/rep') return [200, { hoy: HOY }];
    if (metodo === 'POST' && camino === '/ter/terceros') return [201, { id: id(), ...cuerpo }];
    if (metodo === 'POST' && camino === '/cat/conceptos') {
      const c = { id: id(), ...cuerpo };
      conceptos.push(c);
      return [201, c];
    }
    if (metodo === 'POST' && camino === '/com/productos-proveedor') {
      productosProveedor.push(cuerpo);
      return [201, { id: id() }];
    }
    if (metodo === 'GET' && camino === '/com/productos-proveedor')
      return [
        200,
        { datos: productosProveedor.filter((x) => x.proveedorId === q.get('proveedorId')) },
      ];
    if (metodo === 'POST' && camino === '/com/requisiciones') {
      const r = { id: cuerpo.requisicionId, folio: 'S1Q-000001', area: cuerpo.area };
      requisiciones.set(r.id, { ...r, estado: 'registrada', cuerpo });
      return [201, r];
    }
    if ((x = /^\/com\/requisiciones\/([^/]+)$/.exec(camino))) return [200, requisiciones.get(x[1])];
    if (metodo === 'POST' && camino === '/com/cotizaciones-proveedor') {
      cotizaciones.push({ ...cuerpo, descartada: false, vencida: false });
      return [201, { id: cuerpo.cotizacionId }];
    }
    if (metodo === 'GET' && camino === '/com/cotizaciones-proveedor/comparacion') {
      const renglones = cotizaciones
        .filter((c) => c.requisicionId === q.get('requisicionId'))
        .flatMap((c) =>
          c.lineas.map((l) => ({
            proveedor: { id: c.proveedorId },
            conceptoId: l.conceptoId,
            costoUnitario: l.costoUnitario,
            plazo: c.plazoEntregaDias,
          })),
        );
      const menor = (k, f) => Math.min(...renglones.filter((r) => r.conceptoId === k).map(f));
      return [
        200,
        {
          renglones: renglones.map((r) => ({
            ...r,
            menorCosto: r.costoUnitario === menor(r.conceptoId, (y) => y.costoUnitario),
            menorPlazo: r.plazo === menor(r.conceptoId, (y) => y.plazo),
          })),
          vencidas: [],
        },
      ];
    }
    if (metodo === 'GET' && camino === '/com/cotizaciones-proveedor')
      return [
        200,
        { datos: cotizaciones.filter((c) => c.requisicionId === q.get('requisicionId')) },
      ];
    if (metodo === 'POST' && camino === '/com/ordenes') {
      const o = { id: cuerpo.ordenId, folio: 'S1O-000001', estado: 'borrador', version: 1, cuerpo };
      ordenes.set(o.id, o);
      return [201, o];
    }
    if ((x = /^\/com\/ordenes\/([^/]+)\/confirmar$/.exec(camino))) {
      if (conLimite && !cuerpo.autorizacionId) return [428, { solicitudId: 'sol-orden' }];
      const o = ordenes.get(x[1]);
      if (cuerpo.version !== o.version) return [409, {}];
      Object.assign(o, { estado: 'autorizada', version: o.version + 1, confirmo: token });
      return [200, o];
    }
    if ((x = /^\/com\/ordenes\/([^/]+)\/enviar$/.exec(camino))) {
      const o = ordenes.get(x[1]);
      if (cuerpo.version !== o.version) return [409, {}];
      if (!ordenSinEnviar) Object.assign(o, { estado: 'enviada', version: o.version + 1 });
      return [200, o];
    }
    if ((x = /^\/com\/ordenes\/([^/]+)$/.exec(camino))) return [200, ordenes.get(x[1])];
    if (metodo === 'POST' && camino === '/core/autorizaciones/sol-orden/aprobar') {
      aprobadas++;
      return [200, {}];
    }
    if (metodo === 'POST' && camino === '/com/compras') {
      const c = {
        id: cuerpo.compraId,
        folio: `S1C-00000${compras.size + 1}`,
        cuerpo,
        lineas: cuerpo.lineas.map((l) => ({ ...l, recibida: 0, pendiente: l.cantidad })),
      };
      compras.set(c.id, c);
      return [201, c];
    }
    if (metodo === 'POST' && (x = /^\/com\/compras\/([^/]+)\/recepciones$/.exec(camino))) {
      const c = compras.get(x[1]);
      if (!sinRecibir)
        for (const r of cuerpo.lineas) {
          const l = c.lineas.find((y) => y.lineaId === r.compraLineaId);
          l.recibida += r.cantidadRecibida;
          l.pendiente -= r.cantidadRecibida;
          costos.push({
            conceptoId: l.conceptoId,
            costoUnitario: costoUnico ? 1 : l.costoUnitario,
          });
        }
      return [201, { id: cuerpo.recepcionId }];
    }
    if ((x = /^\/com\/compras\/([^/]+)$/.exec(camino))) {
      const c = compras.get(x[1]);
      const recibida = c.lineas.reduce((s, l) => s + l.recibida, 0);
      const pendiente = c.lineas.reduce((s, l) => s + l.pendiente, 0);
      const estado = recibida === 0 ? 'registrada' : pendiente > 0 ? 'parcial' : 'recibida';
      return [200, { ...c, estado }];
    }
    if (metodo === 'POST' && camino === '/com/documentos-proveedor') {
      documentos.set(cuerpo.documentoId, { ...cuerpo, estado: 'vigente' });
      return [201, { id: cuerpo.documentoId }];
    }
    if ((x = /^\/com\/documentos-proveedor\/([^/]+)$/.exec(camino)))
      return [200, documentos.get(x[1])];
    if (metodo === 'GET' && camino === '/com/costos-historial')
      return [200, { datos: costos.filter((c) => c.conceptoId === q.get('conceptoId')) }];
    if (metodo === 'GET' && camino === '/com/sugerencia-compra')
      return [200, { datos: [{ conceptoId: 'umbral', cantidadAComprar: 61 }] }];
    if (metodo === 'GET' && camino === '/core/sesiones/permisos')
      return [
        200,
        {
          permisos: [...PERMISOS_DEL_SUPERVISOR, ...PERMISOS_DE_DOCUMENTOS]
            .filter((p) => p !== sinPermiso)
            .map((permiso) => ({ permiso })),
        },
      ];
    return [500, { ruta }];
  };
  const c = {
    async llamar(metodo, ruta, { cuerpo, token } = {}) {
      llamadas.push({ metodo, ruta, cuerpo, token });
      const [estado, respuesta] = responder(metodo, ruta, cuerpo, token);
      return { estado, cuerpo: respuesta, texto: JSON.stringify(respuesta) };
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
  return {
    c,
    llamadas,
    conceptos,
    productosProveedor,
    cotizaciones,
    ordenes,
    compras,
    documentos,
    aprobadas: () => aprobadas,
  };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const productos = Object.fromEntries(
    plan.productos.map((p) => [p.codigo, { id: id(), codigo: p.codigo, nombre: p.nombre }]),
  );
  productos[plan.umbrales[UMBRAL_DE_LA_SUGERENCIA].codigo].id = 'umbral';
  return {
    admin: 'token-admin',
    empresaId: id(),
    almacenId: id(),
    ivaId: id(),
    unidades: Object.fromEntries(plan.unidades.map((u) => [u.clave, id()])),
    productos,
    proveedores: plan.proveedores.map((x) => ({ id: id(), nombre: x.nombre })),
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
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
  });

  it('deja cada estado de la ficha, lo comprueba por la API y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const s = siembraComun();
    const x = await preparar(api.c, s, { estado: ENTORNO });
    expect(verificarEstados(x.estados)).toEqual([]);
    // Dos productos nuevos, con la unidad y el impuesto de la siembra común, y su código de proveedor.
    expect(api.conceptos.map((c) => [c.codigo, c.unidadMedidaId, c.impuestoIds])).toEqual([
      [TEXTOS.productos.a.codigo, s.unidades.PZA, [s.ivaId]],
      [TEXTOS.productos.b.codigo, s.unidades.PZA, [s.ivaId]],
    ]);
    expect(api.productosProveedor.map((p) => p.codigoProveedor)).toEqual(['ABQ-7720', 'ABQ-7731']);
    // Las dos cotizaciones responden a la requisición, línea por línea; una es del proveedor común.
    const requisicion = [...api.llamadas].find((l) => l.ruta === '/com/requisiciones').cuerpo;
    expect(api.cotizaciones).toHaveLength(2);
    expect(api.cotizaciones[1].proveedorId).toBe(s.proveedores[PROVEEDOR_COMUN].id);
    for (const c of api.cotizaciones) {
      expect(c.requisicionId).toBe(requisicion.requisicionId);
      expect(c.lineas.map((l) => l.requisicionLineaId)).toEqual(
        requisicion.lineas.map((l) => l.lineaId),
      );
      expect(c.fecha).toBe(HOY);
      expect(c.vigenteHasta).toBe('2027-01-19');
      for (const l of c.lineas) expect(typeof l.costoUnitario).toBe('number');
    }
    // La orden: la confirma el supervisor y se envía con la versión que dejó la confirmación.
    const [orden] = api.ordenes.values();
    expect(orden).toMatchObject({ estado: 'enviada', confirmo: 'token-supervisor1' });
    // Las compras: la parcial con lo pendiente; la factura cubre la recepción de la completa, al centavo.
    const docs = api.llamadas.filter((l) => l.ruta === '/com/documentos-proveedor');
    expect(docs).toHaveLength(1);
    const factura = docs[0].cuerpo;
    expect(factura).toMatchObject({
      tipo: 'factura',
      folioProveedor: 'FAC-5512',
      fechaDocumento: '2026-12-28',
      vence: '2027-01-29',
      subtotal: 8340,
      impuestos: 1334.4,
    });
    const recepciones = api.llamadas.filter((l) => /\/recepciones$/.test(l.ruta));
    expect(factura.origenes).toEqual([
      { tipo: 'com.recepcion', id: recepciones[1].cuerpo.recepcionId },
    ]);
    // Lo que recibe el guion.
    expect(x.supervisor).toEqual({
      acceso: 'supervisor1',
      contrasena: 'x4',
      nombre: 'Laura Méndez Ortiz',
    });
    expect(x.proveedor).toEqual({
      nombre: TEXTOS.proveedor.nombre,
      busqueda: 'Autopartes del Bajío',
    });
    expect(x.proveedorComun.nombre).toBe(plan.proveedores[PROVEEDOR_COMUN].nombre);
    expect(x.requisicion).toEqual({ folio: 'S1Q-000001', etiqueta: 'S1Q-000001 · Mostrador' });
    expect(x.folios).toEqual({
      orden: 'S1O-000001',
      compraParcial: 'S1C-000001',
      compraCompleta: 'S1C-000002',
      factura: 'FAC-5512',
    });
    expect(x.sugerencia.producto).toBe(
      plan.productos.find((p) => p.codigo === plan.umbrales[UMBRAL_DE_LA_SUGERENCIA].codigo).nombre,
    );
    expect(api.aprobadas()).toBe(0);
  });

  it('si la orden pasa del límite del supervisor, la autoriza el administrador y se repite', async () => {
    const api = apiDeMentira({ conLimite: true });
    const x = await preparar(api.c, siembraComun(), { estado: ENTORNO });
    expect(api.aprobadas()).toBe(1);
    expect(x.estados.orden.estado).toBe('enviada');
  });

  it.each([
    ['sin recibir', { sinRecibir: true }, /compra recibida en parte/],
    ['con la orden sin enviar', { ordenSinEnviar: true }, /orden de compra/],
    ['con un solo costo', { costoUnico: true }, /dos costos distintos/],
    [
      'sin un permiso del supervisor',
      { sinPermiso: 'cat.costo.consultar' },
      /le falta cat\.costo\.consultar/,
    ],
  ])('falla si un estado no se alcanza (AC-1405-3): %s', async (_n, opciones, error) => {
    const api = apiDeMentira(opciones);
    await expect(preparar(api.c, siembraComun(), { estado: ENTORNO })).rejects.toThrow(error);
  });
});

const bueno = () => ({
  permisosDelSupervisor: [...PERMISOS_DEL_SUPERVISOR, 'fin.cxp.administrar'],
  sugerencia: { conCompra: 2, conElEsperado: true },
  requisicion: { estado: 'registrada', folio: 'S1Q-000001', area: 'Mostrador' },
  orden: { estado: 'enviada', folio: 'S1O-000001' },
  cotizacionesVigentes: 2,
  comparacion: {
    renglones: [
      { proveedor: { id: 'p1' }, menorCosto: true, menorPlazo: false },
      { proveedor: { id: 'p2' }, menorCosto: false, menorPlazo: true },
    ],
  },
  compraParcial: {
    estado: 'parcial',
    folio: 'S1C-000002',
    lineas: [
      { recibida: 4, pendiente: 6 },
      { recibida: 6, pendiente: 0 },
    ],
  },
  documento: { estado: 'vigente', folio: 'FAC-5512' },
  productosProveedor: 2,
  costos: [{ costoUnitario: 2140 }, { costoUnitario: 2085 }],
});

describe('verificarEstados', () => {
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno())).toEqual([]);
  });
  it.each([
    ['le falta ter.tercero.consultar', (l) => l.permisosDelSupervisor.splice(3, 1)],
    [
      'com.documento_proveedor.registrar o fin.cxp.administrar',
      (l) => l.permisosDelSupervisor.pop(),
    ],
    ['algo a comprar', (l) => (l.sugerencia.conCompra = 0)],
    ['punto de reorden', (l) => (l.sugerencia.conElEsperado = false)],
    ['requisición', (l) => (l.requisicion.estado = 'atendida')],
    ['orden de compra', (l) => (l.orden.estado = 'autorizada')],
    ['cotizaciones vigentes', (l) => (l.cotizacionesVigentes = 1)],
    ['dos proveedores', (l) => (l.comparacion.renglones[1].proveedor.id = 'p1')],
    ['menor costo', (l) => (l.comparacion.renglones[0].menorCosto = false)],
    ['menor plazo', (l) => (l.comparacion.renglones[1].menorPlazo = false)],
    ['compra recibida en parte: recibida', (l) => (l.compraParcial.estado = 'recibida')],
    ['recibido y pendiente', (l) => (l.compraParcial.lineas[0].pendiente = 0)],
    ['documento del proveedor', (l) => (l.documento.estado = 'cancelado')],
    ['productos por proveedor', (l) => (l.productosProveedor = 1)],
    ['dos costos distintos', (l) => (l.costos[1].costoUnitario = 2140)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
});

// ——— El guion, con una página de mentira ———

/** Un localizador que acepta toda la cadena de Playwright que usa el guion y no hace nada. */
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
  l.innerText = async () => '';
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
    hoy: HOY,
    proveedor: { nombre: TEXTOS.proveedor.nombre, busqueda: TEXTOS.proveedor.busqueda },
    proveedorComun: { nombre: plan.proveedores[PROVEEDOR_COMUN].nombre },
    productos: {
      a: { codigo: TEXTOS.productos.a.codigo, nombre: TEXTOS.productos.a.nombre },
      b: { codigo: TEXTOS.productos.b.codigo, nombre: TEXTOS.productos.b.nombre },
    },
    sugerencia: { producto: plan.productos[1].nombre },
    requisicion: { folio: 'S1Q-000001', etiqueta: 'S1Q-000001 · Mostrador' },
    folios: {
      orden: 'S1O-000001',
      compraParcial: 'S1C-000002',
      compraCompleta: 'S1C-000003',
      factura: 'FAC-5512',
    },
  };
}
const libDeMentira = () => ({
  entrar: vi.fn(async () => ({ p: paginaDeMentira() })),
  irA: vi.fn(async () => {}),
  paso: async (_n, f) => f(),
});

describe('el guion', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma exactamente las 10, con su carpeta, ruta y el perfil de escritorio (1366×768)', async () => {
    const datos = {};
    await recorrerCompras({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
    });
    expect([...datos.capturadas].sort()).toEqual(
      capturasHabilitadas()
        .map((x) => `${x.carpeta}/${x.nombre}`)
        .sort(),
    );
    expect(tomadas).toHaveLength(10);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.carpeta === o.carpeta && y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: 'compras',
      });
    }
  });

  it('con una apagada, salta su paso y toma las demás; sin ninguna, no entra nadie', async () => {
    const datos = {};
    await recorrerCompras({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      capturas: capturasHabilitadas({ esperan: { 'compras/07-recepcion-parcial': 'x' } }),
    });
    expect(datos.capturadas).toHaveLength(9);
    expect(datos.capturadas).not.toContain('compras/07-recepcion-parcial');
    expect(datos.capturadas).toContain('compras/01-compras-directas');
    const lib = libDeMentira();
    await recorrerCompras({
      navegador: {},
      siembra: siembraDelGuion(),
      datos: {},
      lib,
      capturas: [],
    });
    expect(lib.entrar).not.toHaveBeenCalled();
  });

  it('se llega con clics: una entrada (el supervisor) y lo demás por las pestañas de Compras', async () => {
    const lib = libDeMentira();
    await recorrerCompras({ navegador: {}, siembra: siembraDelGuion(), datos: {}, lib });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['supervisor', 'supervisor1'],
    ]);
    expect(lib.irA.mock.calls.map(([, seccion, sub]) => [seccion, sub])).toEqual([
      ['Compras', 'Compras'],
      ['Compras', 'Sugerencia de compra'],
      ['Compras', 'Requisiciones'],
      ['Compras', 'Órdenes de compra'],
      ['Compras', 'Cotizaciones de proveedor'],
      ['Compras', 'Comparar cotizaciones'],
      ['Compras', 'Documentos del proveedor'],
      ['Compras', 'Productos por proveedor'],
      ['Compras', 'Historial de costos'],
    ]);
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
    expect(Object.keys(debe).sort()).toEqual(
      CAPTURAS.map((x) => `${x.carpeta}/${x.nombre}`).sort(),
    );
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
    capturas[3] = { ...capturas[3], texto: 'Órdenes de compra' };
    const e = extra();
    e.estados.orden.estado = 'autorizada';
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual compras · compras/04-ordenes: muestra lo que pide la ficha',
      'Manual compras: estados alcanzados antes de fotografiar',
    ]);
  });
});
