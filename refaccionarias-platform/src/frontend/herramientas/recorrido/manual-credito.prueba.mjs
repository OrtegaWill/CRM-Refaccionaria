// IT-1314: el capítulo de Crédito del recorrido `manual` (capítulos `credito-y-cobranza/` y `cuentas-por-pagar/` del manual).
// Corre en Node, sin navegador ni servidor: la API es de mentira, la página del guion también y `capturaManual` se reemplaza
// para anotar qué se capturó.
// AC-1314-1: la lista exacta de capturas (carpeta, nombre y cantidad: 6 + 4, ninguna †) y que ninguna siembra, nombre de
// archivo ni texto alternativo lleva una palabra prohibida (ni «de prueba»). Mutaciones que deben morir: quitar una captura de
// la lista (falla «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o dejar «de prueba» en un
// nombre sembrado (falla «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra con un texto mutado).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import { CLIENTE as CLIENTES_DE_CLIENTES } from './manual-clientes.mjs';
import {
  CLIENTE_CON_SALDO_A_FAVOR,
  PERMISOS_DEL_SUPERVISOR,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  PRODUCTO,
  TEXTOS,
  comprobar,
  csvDeSaldosIniciales,
  entornoDesechable,
  exigirEntornoDesechable,
  impuestoDe,
  preparar,
  problemasDeLaSimulacion,
  simulacionEsperada,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-credito.mjs';
import { CLIENTE as CLIENTES_DE_VENTAS, TEXTOS as TEXTOS_DE_VENTAS } from './manual-ventas.mjs';
import { USO as USO_DE_CATALOGO } from './manual-catalogo.mjs';
import { USO as USO_DE_INVENTARIOS } from './manual-inventarios.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  capturasHabilitadas,
  capturasPendientes,
  recorrerCredito,
} from './navegador/manual-credito.mjs';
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
const RUTAS_FIN = fileURLToPath(
  new URL('../../aplicacion/src/app/credito/rutas.ts', import.meta.url),
);
const SALDOS_INICIALES_CS = fileURLToPath(
  new URL(
    '../../../backend/Modulos/Finanzas/Finanzas.Aplicacion/SaldosIniciales.cs',
    import.meta.url,
  ),
);

/** La tabla de la ficha IT-1314, tal cual: carpeta, archivo (sin `.png`) y la ruta que el capítulo da a su pantalla. */
const FICHA = [
  ['credito-y-cobranza', '01-por-cobrar', '/credito/por-cobrar'],
  ['credito-y-cobranza', '02-credito-del-cliente', '/credito/clientes'],
  ['credito-y-cobranza', '03-abono', '/credito/abonos'],
  ['credito-y-cobranza', '04-estado-de-cuenta', '/credito/estado-cuenta'],
  ['credito-y-cobranza', '05-saldos-a-favor', '/credito/saldos-favor'],
  ['credito-y-cobranza', '06-saldos-iniciales', '/credito/saldos-iniciales'],
  ['cuentas-por-pagar', '01-por-pagar', '/credito/por-pagar'],
  ['cuentas-por-pagar', '02-pago-a-proveedor', '/credito/pagos-proveedor'],
  ['cuentas-por-pagar', '03-saldos-a-favor-proveedor', '/credito/saldos-favor-proveedor'],
  ['cuentas-por-pagar', '04-estado-de-cuenta-proveedor', '/credito/estado-cuenta-proveedor'],
];
/** El texto alternativo de cada imagen, como lo dan las tablas de la ficha. */
const ALT = [
  'Documentos por cobrar con su vencimiento',
  'Crédito de un cliente con límite, plazo, saldo y disponible',
  'Formulario de abono con los documentos del cliente',
  'Estado de cuenta de un cliente',
  'Saldos a favor de un cliente',
  'Carga de saldos iniciales con su simulación',
  'Lista de documentos por pagar con sus filtros',
  'Formulario para registrar un pago a proveedor',
  'Lista de saldos a favor de proveedores',
  'Estado de cuenta de un proveedor',
];
const CARPETAS = ['credito-y-cobranza', 'cuentas-por-pagar'];
const conCarpeta = (lista) => lista.map((x) => `${x.carpeta}/${x.nombre}`);
const leerCapitulo = (carpeta) =>
  readdirSync(join(MANUAL, carpeta))
    .filter((n) => n.endsWith('.md'))
    .map((n) => readFileSync(join(MANUAL, carpeta, n), 'utf8'))
    .join('\n');

describe('la lista de capturas (AC-1314-1)', () => {
  it('es exactamente la tabla de la ficha: carpeta, nombre, ruta y texto alternativo, en orden, sin †', () => {
    expect(CAPTURAS.map((x) => [x.carpeta, x.nombre, x.ruta])).toEqual(FICHA);
    expect(CAPTURAS.map((x) => x.alt)).toEqual(ALT);
    expect(CAPTURAS).toHaveLength(10);
    expect(new Set(conCarpeta(CAPTURAS)).size).toBe(10);
    expect(CAPTURAS.some((x) => x.daga)).toBe(false);
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman las 10: ninguna † ni ninguna que espere ficha', () => {
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    expect(ESPERAN_FICHA).toEqual({});
    expect(conCarpeta(capturasHabilitadas())).toEqual(FICHA.map((x) => `${x[0]}/${x[1]}`));
    expect(capturasPendientes()).toEqual([]);
    const porCarpeta = (c) => capturasHabilitadas().filter((x) => x.carpeta === c).length;
    expect(CARPETAS.map(porCarpeta)).toEqual([6, 4]);
  });

  it('una captura que espera ficha sale y queda pendiente con su motivo (la clave lleva la carpeta)', () => {
    const esperan = { 'cuentas-por-pagar/01-por-pagar': 'espera otra ficha' };
    expect(conCarpeta(capturasHabilitadas({ esperan }))).not.toContain(
      'cuentas-por-pagar/01-por-pagar',
    );
    expect(conCarpeta(capturasHabilitadas({ esperan }))).toContain(
      'credito-y-cobranza/01-por-cobrar',
    );
    expect(capturasPendientes({ esperan })).toEqual([
      { carpeta: 'cuentas-por-pagar', nombre: '01-por-pagar', motivo: 'espera otra ficha' },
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
  });

  it('cada ruta existe en las rutas de Crédito de la aplicación', () => {
    const rutas = readFileSync(RUTAS_FIN, 'utf8');
    for (const x of CAPTURAS) {
      const hija = x.ruta.replace(/^\/credito\//, '');
      expect(rutas, x.ruta).toMatch(new RegExp(`ruta: '${hija}'`));
    }
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const usados = [
      plan.clientes[CLIENTE_CON_SALDO_A_FAVOR].nombre,
      ...Object.values(PRODUCTO).map((i) => plan.productos[i].nombre),
    ];
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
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
  it('no choca con los demás capítulos: clientes, productos y catálogos', () => {
    // Los clientes nuevos no son de la siembra común; el del saldo a favor no lo cobra ni lo elige Ventas.
    const nombres = plan.clientes.map((x) => x.nombre);
    expect(nombres).not.toContain(TEXTOS.clienteCredito.nombre);
    expect(nombres).not.toContain(TEXTOS.clienteSaldos.nombre);
    expect(plan.proveedores.map((x) => x.nombre)).not.toContain(TEXTOS.proveedor.nombre);
    expect(Object.values(CLIENTES_DE_VENTAS)).not.toContain(CLIENTE_CON_SALDO_A_FAVOR);
    expect(plan.clientes[CLIENTE_CON_SALDO_A_FAVOR].credito).toBeTruthy();
    expect(CLIENTES_DE_CLIENTES.taller).toBe(CLIENTE_CON_SALDO_A_FAVOR); // solo le da unidades
    // El producto que se compra no lo usa otro capítulo (Inventarios, Catálogo ni las reglas de Ventas).
    const otros = new Set([
      ...Object.values(USO_DE_INVENTARIOS).flat(),
      ...Object.values(USO_DE_CATALOGO),
      ...TEXTOS_DE_VENTAS.reglas.map((r) => r.producto).filter((x) => x !== undefined),
    ]);
    expect(otros.has(PRODUCTO.espejo)).toBe(false);
    // Ninguna línea de 12 piezas o más (la regla por volumen de Ventas).
    for (const lineas of TEXTOS.clienteCredito.ventas)
      for (const [, cantidad] of lineas) expect(cantidad).toBeLessThan(12);
    // Los motivos nuevos no repiten clave de la siembra común.
    const claves = plan.motivos.map((m) => m.clave);
    expect(claves).not.toContain(TEXTOS.formaPago.clave);
    expect(claves).not.toContain(TEXTOS.motivoDevolucion.clave);
  });

  it('el CSV de saldos iniciales trae las columnas de la plantilla del servidor y fechas relativas al corte', () => {
    const cs = readFileSync(SALDOS_INICIALES_CS, 'utf8');
    const columnas = /Columnas \{ get; \} = \[([^\]]+)\]/.exec(cs)[1].match(/"([^"]+)"/g);
    const csv = csvDeSaldosIniciales('2026-12-30');
    const [encabezado, ...filas] = csv.trim().split('\r\n');
    expect(encabezado.split(',')).toEqual(columnas.map((x) => x.replaceAll('"', '')));
    expect(filas).toHaveLength(4);
    expect(filas[0]).toBe(
      'CLI-2101,cargo,FA-3301,2026-11-15,2026-12-15,1850.00,Factura del sistema anterior',
    );
    // Un saldo a favor no lleva fechas; ninguna fecha pasa del corte.
    expect(filas[2]).toBe('CLI-2102,favor,NC-0410,,,240.00,Nota de crédito pendiente');
    for (const f of filas) {
      const fecha = f.split(',')[3];
      if (fecha) expect(fecha <= '2026-12-30').toBe(true);
    }
    // Dos claves son de los clientes sembrados y la otra no existe: la simulación da una fila con error.
    expect(simulacionEsperada()).toEqual({ filas: 4, conError: 1 });
    const claves = [TEXTOS.clienteCredito.claveExterna, TEXTOS.clienteSaldos.claveExterna];
    expect(claves).not.toContain(TEXTOS.saldosIniciales.claveDesconocida);
  });

  it('el impuesto se calcula al centavo', () => {
    expect(impuestoDe(3030)).toBe(484.8);
    expect(impuestoDe(1010)).toBe(161.6);
    expect(impuestoDe(0.05)).toBe(0.01);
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual crédito: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const HOY = '2026-12-30';

function apiDeMentira({ sinPago = false, sinPermiso = null, sinSaldoFavor = false } = {}) {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const terceros = [];
  const documentos = [];
  const porPagar = [];
  const lineas = new Map();
  const saldosProveedor = [];
  const pagos = [];
  const autorizadas = new Set();
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino] = ruta.split('?');
    let x;
    if (metodo === 'GET' && camino === '/rep') return [200, { hoy: HOY }];
    if (metodo === 'POST' && camino === '/ter/terceros') {
      const t = { id: id(), ...cuerpo };
      terceros.push(t);
      return [201, t];
    }
    if ((x = /^\/fin\/creditos\/(.+)$/.exec(camino))) {
      if (metodo === 'PUT') {
        lineas.set(x[1], { ...cuerpo, saldo: 0 });
        return [200, lineas.get(x[1])];
      }
      return [200, lineas.get(x[1]) ?? null];
    }
    if (metodo === 'POST' && camino === '/ven/documentos') {
      if (!cuerpo.autorizacionId) return [428, { solicitudId: 'sol-credito' }];
      const d = { ...cuerpo, folio: `V-${documentos.length + 1}`, token };
      documentos.push(d);
      const l = lineas.get(cuerpo.clienteId);
      if (l) l.saldo += cuerpo.totalEsperado;
      return [201, d];
    }
    if (metodo === 'POST' && camino === '/core/autorizaciones/sol-credito/aprobar') {
      autorizadas.add('sol-credito');
      return [200, {}];
    }
    if (metodo === 'POST' && camino === '/core/catalogos/motivos')
      return [201, { id: id(), ...cuerpo }];
    if (metodo === 'POST' && camino === '/com/productos-proveedor') return [201, { id: id() }];
    if (metodo === 'POST' && camino === '/com/compras') return [201, { id: cuerpo.compraId }];
    if (metodo === 'POST' && /^\/com\/compras\/[^/]+\/recepciones$/.test(camino))
      return [201, { id: cuerpo.recepcionId }];
    if (metodo === 'POST' && camino === '/com/devoluciones')
      return [201, { id: cuerpo.devolucionId }];
    if (metodo === 'POST' && camino === '/com/documentos-proveedor') {
      const total = cuerpo.subtotal + cuerpo.impuestos;
      if (cuerpo.tipo === 'factura') {
        const d = { id: id(), folio: cuerpo.folioProveedor, importe: total, saldo: total };
        porPagar.push(d);
        return [201, { id: cuerpo.documentoId, porPagarId: d.id }];
      }
      const sf = { id: id(), saldo: sinSaldoFavor ? 0 : total };
      saldosProveedor.push(sf);
      return [201, { id: cuerpo.documentoId, porPagarId: sf.id }];
    }
    if (metodo === 'POST' && camino === '/fin/pagos-proveedor') {
      if (!sinPago) {
        for (const a of cuerpo.aplicaciones)
          porPagar.find((d) => d.id === a.documentoPorPagarId).saldo -= a.importe;
        pagos.push({ id: cuerpo.pagoId, estado: 'vigente' });
      }
      return [201, { id: cuerpo.pagoId }];
    }
    if (metodo === 'GET' && camino === '/core/sesiones/permisos')
      return [
        200,
        {
          permisos: PERMISOS_DEL_SUPERVISOR.filter((p) => p !== sinPermiso).map((permiso) => ({
            permiso,
          })),
        },
      ];
    if (metodo === 'GET' && camino === '/fin/por-cobrar')
      return [200, { datos: documentos.map((d) => ({ folio: d.folio, estado: 'abierto' })) }];
    if (metodo === 'GET' && camino === '/fin/saldos-favor')
      return [200, { datos: [], saldoTotal: sinSaldoFavor ? 0 : 500 }];
    if (metodo === 'GET' && camino === '/fin/por-pagar') return [200, { datos: porPagar }];
    if (metodo === 'GET' && camino === '/fin/saldos-favor-proveedor')
      return [200, { datos: saldosProveedor }];
    if (metodo === 'GET' && camino === '/fin/pagos-proveedor') return [200, { datos: pagos }];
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
  const sql = (consulta) => {
    llamadas.push({ metodo: 'SQL', ruta: consulta });
    return consulta.startsWith('SELECT COUNT(*)') ? '2\n' : '';
  };
  return { c, sql, llamadas, terceros, documentos, porPagar, saldosProveedor, pagos, autorizadas };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const productos = Object.fromEntries(
    plan.productos.map((p) => [p.codigo, { id: id(), codigo: p.codigo, nombre: p.nombre }]),
  );
  return {
    admin: 'token-admin',
    empresaId: id(),
    almacenId: id(),
    productos,
    clientes: plan.clientes.map((x) => ({
      id: id(),
      nombre: x.nombre,
      credito: Boolean(x.credito),
    })),
    usuarios: {
      supervisor1: {
        acceso: 'supervisor1',
        contrasena: 'x4',
        nombre: 'Laura Méndez Ortiz',
        id: id(),
      },
      vendedor1: { acceso: 'vendedor1', contrasena: 'v1', nombre: 'Raúl Soto', id: id() },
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
    const s = siembraComun();
    const x = await preparar(api.c, s, { estado: ENTORNO, sql: api.sql });
    expect(verificarEstados(x.estados)).toEqual([]);
    // Las ventas a crédito: del vendedor, autorizadas por el administrador, para el cliente nuevo.
    const cliente = api.terceros.find((t) => t.nombre === TEXTOS.clienteCredito.nombre);
    expect(api.documentos).toHaveLength(2);
    for (const d of api.documentos)
      expect(d).toMatchObject({
        aCredito: true,
        clienteId: cliente.id,
        autorizacionId: 'sol-credito',
        token: 'token-vendedor1',
      });
    expect(x.clienteCredito.folios).toEqual(['V-1', 'V-2']);
    // Las claves externas, solo con identificadores verificados.
    const sentencias = api.llamadas.filter((l) => l.metodo === 'SQL').map((l) => l.ruta);
    expect(sentencias.filter((q) => q.startsWith('UPDATE ter_tercero'))).toHaveLength(2);
    expect(sentencias.some((q) => q.includes(`'${TEXTOS.clienteCredito.claveExterna}'`))).toBe(
      true,
    );
    // Los importes y cantidades viajan como números.
    const cuerpos = (ruta) =>
      api.llamadas.filter((l) => l.metodo === 'POST' && l.ruta === ruta).map((l) => l.cuerpo);
    for (const d of cuerpos('/com/documentos-proveedor')) {
      expect(typeof d.subtotal).toBe('number');
      expect(typeof d.impuestos).toBe('number');
    }
    for (const d of cuerpos('/com/compras'))
      expect(typeof d.lineas[0].costoUnitario).toBe('number');
    expect(typeof cuerpos('/fin/pagos-proveedor')[0].importe).toBe('number');
    // Dos facturas que citan su recepción, y una nota de crédito sin vencimiento que cita la devolución.
    const docs = cuerpos('/com/documentos-proveedor');
    expect(docs.map((d) => [d.tipo, d.folioProveedor, d.origenes[0].tipo])).toEqual([
      ['factura', 'FAC-7701', 'com.recepcion'],
      ['factura', 'FAC-7702', 'com.recepcion'],
      ['notaCredito', 'NC-7701', 'com.devolucion'],
    ]);
    expect(docs[2].vence).toBeUndefined();
    const costo = plan.productos[PRODUCTO.espejo].costo;
    expect(docs[0].subtotal).toBe(costo * 3);
    expect(docs[2].subtotal).toBe(costo);
    // El pago, parcial, a la primera factura.
    expect(api.porPagar[0].saldo).toBeGreaterThan(0);
    expect(api.porPagar[0].saldo).toBeLessThan(api.porPagar[0].importe);
    // Lo que recibe el guion.
    expect(x.hoy).toBe(HOY);
    expect(x.supervisor).toEqual({
      acceso: 'supervisor1',
      contrasena: 'x4',
      nombre: 'Laura Méndez Ortiz',
    });
    expect(x.saldoFavor.cliente).toBe(plan.clientes[CLIENTE_CON_SALDO_A_FAVOR].nombre);
    expect(x.saldosIniciales).toMatchObject({ corte: HOY, filas: 4, conError: 1 });
    expect(x.saldosIniciales.contenido).toBe(csvDeSaldosIniciales(HOY));
    expect(x.proveedor).toMatchObject({
      nombre: TEXTOS.proveedor.nombre,
      facturas: ['FAC-7701', 'FAC-7702'],
      formaPago: 'Transferencia bancaria',
    });
  });

  it.each([
    ['sin el pago parcial', { sinPago: true }, /pago parcial/],
    ['sin saldos a favor', { sinSaldoFavor: true }, /saldo a favor del cliente/],
    [
      'sin un permiso del supervisor',
      { sinPermiso: 'fin.cxp.administrar' },
      /le falta fin\.cxp\.administrar/,
    ],
  ])('falla si un estado no se alcanza (AC-1314-3): %s', async (_n, opciones, error) => {
    const api = apiDeMentira(opciones);
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: api.sql }),
    ).rejects.toThrow(error);
  });
});

const bueno = () => ({
  permisosDelSupervisor: [...PERMISOS_DEL_SUPERVISOR],
  linea: { limite: 45000, diasPlazo: 30, saldo: 2160 },
  porCobrar: [{}, {}],
  saldoFavor: 500,
  clavesExternas: 2,
  porPagar: [
    { importe: 3514.8, saldo: 2014.8 },
    { importe: 2343.2, saldo: 2343.2 },
  ],
  saldoFavorProveedor: 1171.6,
  pagos: 1,
});

describe('verificarEstados', () => {
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno())).toEqual([]);
  });
  it.each([
    ['le falta fin.saldo_inicial.cargar', (l) => l.permisosDelSupervisor.splice(3, 1)],
    ['límite', (l) => (l.linea.limite = 1000)],
    ['sin deuda', (l) => (l.linea.saldo = 0)],
    ['documentos por cobrar', (l) => (l.porCobrar = [{}])],
    ['saldo a favor del cliente', (l) => (l.saldoFavor = 0)],
    ['clave externa', (l) => (l.clavesExternas = 1)],
    ['documentos por pagar', (l) => (l.porPagar = l.porPagar.slice(1))],
    ['pago parcial', (l) => (l.porPagar[0].saldo = 3514.8)],
    ['saldo a favor del proveedor', (l) => (l.saldoFavorProveedor = 0)],
    ['pagos vigentes', (l) => (l.pagos = 0)],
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
  l.innerText = async () => '4 filas, 3 correctas, 1 con error, 1 con advertencia.';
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
    clienteCredito: {
      nombre: TEXTOS.clienteCredito.nombre,
      busqueda: TEXTOS.clienteCredito.busqueda,
      folios: ['V-1', 'V-2'],
    },
    abono: { ...TEXTOS.abono },
    saldoFavor: { cliente: 'Taller Diésel El Sabino', busqueda: 'Taller Diésel' },
    saldosIniciales: {
      archivo: TEXTOS.saldosIniciales.archivo,
      corte: HOY,
      contenido: csvDeSaldosIniciales(HOY),
      ...simulacionEsperada(),
    },
    proveedor: {
      nombre: TEXTOS.proveedor.nombre,
      busqueda: TEXTOS.proveedor.busqueda,
      facturas: ['FAC-7701', 'FAC-7702'],
      nota: 'NC-7701',
      formaPago: 'Transferencia bancaria',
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

  it('toma exactamente las 10, con su carpeta, ruta y el perfil de escritorio', async () => {
    const datos = {};
    await recorrerCredito({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
    });
    expect([...datos.capturadas].sort()).toEqual(conCarpeta(capturasHabilitadas()).sort());
    expect(tomadas).toHaveLength(10);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.carpeta === o.carpeta && y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: x.carpeta,
      });
    }
    expect(datos.simulacion).toMatch(/4 filas/);
  });

  it('con una apagada, salta su paso y toma las demás; sin ninguna, no entra nadie', async () => {
    const datos = {};
    await recorrerCredito({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      capturas: capturasHabilitadas({ esperan: { 'credito-y-cobranza/06-saldos-iniciales': 'x' } }),
    });
    expect(datos.capturadas).toHaveLength(9);
    expect(datos.capturadas).not.toContain('credito-y-cobranza/06-saldos-iniciales');
    expect(datos.simulacion).toBeUndefined();
    const lib = libDeMentira();
    await recorrerCredito({
      navegador: {},
      siembra: siembraDelGuion(),
      datos: {},
      lib,
      capturas: [],
    });
    expect(lib.entrar).not.toHaveBeenCalled();
  });

  it('se llega con clics: una entrada (el supervisor) y lo demás por las pestañas de Crédito', async () => {
    const lib = libDeMentira();
    await recorrerCredito({ navegador: {}, siembra: siembraDelGuion(), datos: {}, lib });
    expect(lib.entrar.mock.calls.map((x) => [x[1], x[2].acceso])).toEqual([
      ['supervisor', 'supervisor1'],
    ]);
    expect(lib.irA.mock.calls.map(([, seccion, sub]) => [seccion, sub])).toEqual([
      ['Crédito', 'Por cobrar'],
      ['Crédito', 'Crédito de clientes'],
      ['Crédito', 'Abonos'],
      ['Crédito', 'Estado de cuenta'],
      ['Crédito', 'Saldos a favor'],
      ['Crédito', 'Saldos iniciales'],
      ['Crédito', 'Por pagar'],
      ['Crédito', 'Pagos a proveedores'],
      ['Crédito', 'Saldos a favor de proveedores'],
      ['Crédito', 'Estado de cuenta de proveedores'],
    ]);
  });

  it('cada pestaña existe en las rutas de Crédito con ese título', () => {
    const rutas = readFileSync(RUTAS_FIN, 'utf8');
    for (const t of [
      'Por cobrar',
      'Crédito de clientes',
      'Abonos',
      'Estado de cuenta',
      'Saldos a favor',
      'Saldos iniciales',
      'Por pagar',
      'Pagos a proveedores',
      'Saldos a favor de proveedores',
      'Estado de cuenta de proveedores',
    ])
      expect(rutas, t).toContain(`titulo: '${t}'`);
  });
});

describe('comprobar', () => {
  const extra = () => ({ ...siembraDelGuion(), estados: bueno() });
  const capturasDe = (e, lista = capturasHabilitadas()) => {
    const debe = textosEsperados(e);
    return lista.map((x) => ({ ...x, texto: (debe[`${x.carpeta}/${x.nombre}`] ?? []).join('\n') }));
  };
  const SIMULACION = '4 filas, 3 correctas, 1 con error, 0 con advertencia.';
  const correr = async (capturas, e = extra(), simulacion = SIMULACION) => {
    const desde = resultados.length;
    await comprobar({ v: { datos: { capturas, simulacion } }, extra: e });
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

  it('falla si una pantalla no muestra lo esperado, un estado no se alcanzó o la simulación no cuadra', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: 'Por cobrar' };
    const e = extra();
    e.estados.pagos = 0;
    const r = await correr(capturas, e, '4 filas, 4 correctas, 0 con error, 0 con advertencia.');
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual crédito · credito-y-cobranza/01-por-cobrar: muestra lo que pide la ficha',
      'Manual crédito: estados alcanzados antes de fotografiar',
      'Manual crédito: la simulación de saldos iniciales da lo que trae el archivo',
    ]);
  });

  it('lee el resumen de la simulación como lo escribe la pantalla', () => {
    expect(problemasDeLaSimulacion(SIMULACION, { filas: 4, conError: 1 })).toEqual([]);
    expect(problemasDeLaSimulacion('', { filas: 4, conError: 1 })).toEqual([
      'filas: sin leer',
      'con error: sin leer',
    ]);
  });
});
