// IT-1298: el capítulo de Ventas del recorrido `manual`. Corre en Node, sin navegador ni servidor: la API es de mentira, la
// página del guion también y `capturaManual` se reemplaza para anotar qué se capturó.
// AC-1298-1: la lista exacta de capturas (carpeta, nombre y cantidad: 21 habilitadas y la † pendiente) y que ninguna siembra,
// nombre de archivo ni texto alternativo lleva una palabra prohibida (ni «de prueba»). Mutaciones que deben morir: quitar una
// captura de la lista (falla «es exactamente la tabla de la ficha» y, en la corrida, «capturas tomadas») o dejar «de prueba» en
// un nombre sembrado (falla «ningún nombre… lleva palabras prohibidas»; la prueba de abajo lo demuestra con un texto mutado).
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  ANTICIPO,
  CLIENTE,
  DEVOLUCION,
  DIAS_VENCIDA,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  EXISTENCIA_DE_LA_CAPTURA_05,
  TEXTOS,
  USO,
  ajusteDeLaCaptura05,
  comprobar,
  diaDeLaSucursal,
  entornoDesechable,
  exigirEntornoDesechable,
  preparar,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-ventas.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { FORMA_DE_NOMBRE } from './navegador/captura-manual.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  capturasHabilitadas,
  capturasPendientes,
  recorrerVentas,
} from './navegador/manual-ventas.mjs';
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

/** La tabla de la ficha IT-1298, tal cual: carpeta, archivo (sin `.png`), ruta y si es †. */
const FICHA = [
  ['mostrador', '01-venta-vacia', '/venta'],
  ['mostrador', '02-venta-busqueda', '/venta'],
  ['mostrador', '03-venta-con-lineas', '/venta'],
  ['mostrador', '04-venta-descuento', '/venta'],
  ['mostrador', '05-venta-sin-existencia', '/venta'],
  ['mostrador', '06-alta-urgente', '/venta'],
  ['mostrador', '07-ventas-en-espera', '/ventas/en-espera'],
  ['mostrador', '08-documentos-lista', '/ventas/documentos'],
  ['mostrador', '09-documento-detalle', '/ventas/documentos'],
  ['mostrador', '10-reglas-de-descuento', '/ventas/reglas'],
  ['cotizaciones', '01-cotizaciones-lista', '/ventas/cotizaciones'],
  ['cotizaciones', '02-cotizacion-nueva', '/venta'],
  ['cotizaciones', '03-cotizacion-convertir', '/venta'],
  ['cotizaciones', '04-cotizacion-vencida', '/venta'],
  ['anticipos', '01-anticipos-lista', '/ventas/anticipos'],
  ['anticipos', '02-anticipo-nuevo', '/ventas/anticipos'],
  ['anticipos', '03-anticipo-aplicar', '/caja/pendientes', '†'],
  ['anticipos', '04-anticipo-detalle', '/ventas/anticipos'],
  ['devoluciones', '01-devoluciones-lista', '/ventas/devoluciones'],
  ['devoluciones', '02-devolucion-parcial', '/ventas/documentos'],
  ['devoluciones', '03-devolucion-reembolso', '/ventas/documentos'],
  ['devoluciones', '04-cancelar-documento', '/ventas/documentos'],
];
const DAGAS = FICHA.filter((x) => x[3]).map((x) => x[1]);
const nombres = (lista) => lista.map((x) => x.nombre);
const conCarpeta = (lista) => lista.map((x) => `${x.carpeta}/${x.nombre}`);

describe('la lista de capturas (AC-1298-1)', () => {
  it('es exactamente la tabla de la ficha: carpeta, nombre, ruta y †, en orden', () => {
    expect(CAPTURAS.map((x) => [x.carpeta, x.nombre, x.ruta, ...(x.daga ? ['†'] : [])])).toEqual(
      FICHA,
    );
    expect(CAPTURAS).toHaveLength(22);
    expect(new Set(nombres(CAPTURAS)).size).toBe(22);
    for (const x of CAPTURAS) expect(x.nombre).toMatch(FORMA_DE_NOMBRE);
  });

  it('se toman 21: todas menos la † (03-anticipo-aplicar), que queda pendiente con su motivo', () => {
    expect(DAGAS).toEqual(['03-anticipo-aplicar']);
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    expect(ESPERAN_FICHA).toEqual({});
    expect(capturasHabilitadas()).toHaveLength(21);
    expect(conCarpeta(capturasHabilitadas())).toEqual(
      FICHA.filter((x) => !x[3]).map((x) => `${x[0]}/${x[1]}`),
    );
    expect(capturasPendientes()).toEqual([
      {
        carpeta: 'anticipos',
        nombre: '03-anticipo-aplicar',
        motivo: '† espera el visto bueno del coordinador (DEC-330 punto 6)',
      },
    ]);
    // Por carpeta: 10 de mostrador, 4 de cotizaciones, 3 de anticipos (más la †) y 4 de devoluciones.
    const porCarpeta = (c) => capturasHabilitadas().filter((x) => x.carpeta === c).length;
    expect(['mostrador', 'cotizaciones', 'anticipos', 'devoluciones'].map(porCarpeta)).toEqual([
      10, 4, 3, 4,
    ]);
  });

  it('con el visto bueno, la † entra; y una captura que espera ficha sale', () => {
    expect(capturasHabilitadas({ daga: DAGAS })).toHaveLength(22);
    expect(capturasPendientes({ daga: DAGAS })).toEqual([]);
    expect(nombres(capturasHabilitadas({ daga: DAGAS }))).toEqual(FICHA.map((x) => x[1]));
    const esperan = { '05-venta-sin-existencia': 'espera otra ficha' };
    expect(nombres(capturasHabilitadas({ esperan }))).not.toContain('05-venta-sin-existencia');
    expect(capturasPendientes({ esperan }).map((x) => x.motivo)).toContain('espera otra ficha');
  });

  it('son exactamente las imágenes que ya citan los capítulos (ni falta ni sobra ninguna)', () => {
    for (const carpeta of ['mostrador', 'cotizaciones', 'anticipos', 'devoluciones']) {
      const dir = join(MANUAL, carpeta);
      const citadas = new Set();
      for (const md of readdirSync(dir).filter((n) => n.endsWith('.md')))
        for (const m of readFileSync(join(dir, md), 'utf8').matchAll(/imagenes\/([^)\s"']+)\.png/g))
          citadas.add(m[1]);
      expect([...citadas].sort(), carpeta).toEqual(
        CAPTURAS.filter((x) => x.carpeta === carpeta)
          .map((x) => x.nombre)
          .sort(),
      );
    }
  });

  it('el texto alternativo es el mismo con que el capítulo cita la imagen', () => {
    for (const x of CAPTURAS) {
      const dir = join(MANUAL, x.carpeta);
      const todo = readdirSync(dir)
        .filter((n) => n.endsWith('.md'))
        .map((n) => readFileSync(join(dir, n), 'utf8'))
        .join('\n');
      expect(todo, `${x.carpeta}/${x.nombre}`).toContain(`![${x.alt}](imagenes/${x.nombre}.png)`);
    }
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const usados = [
      ...Object.values(CLIENTE).map((i) => plan.clientes[i].nombre),
      ...Object.values(USO)
        .flat(2)
        .filter((i) => typeof i === 'number' && i < plan.productos.length)
        .map((i) => plan.productos[i].nombre),
    ];
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(),
      ...usados,
    ];
    expect(textos.length).toBeGreaterThan(100);
    const malo = (t) => buscarPalabrasProhibidas(t).length > 0 || /de prueba/i.test(t);
    expect(textos.filter(malo)).toEqual([]);
    expect(textos.some((t) => /@/.test(t))).toBe(false);
    // La revisión sí mira: con «de prueba» en un nombre sembrado (la mutación), la encuentra.
    const mutado = textosDelPlan({
      TEXTOS: { ...TEXTOS, altaUrgente: { ...TEXTOS.altaUrgente, nombre: 'Sensor de prueba' } },
    });
    expect(mutado.filter(malo)).toEqual(['Sensor de prueba']);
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
    expect(() => exigirEntornoDesechable(malo)).toThrow(/^Manual ventas: .*entorno desechable/);
    expect(() => exigirEnManual(malo)).toThrow(/^Manual: .*entorno desechable/);
  });
});

// ——— API de mentira para `preparar` ———

const HOY = diaDeLaSucursal();

function apiDeMentira() {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const llamadas = [];
  const documentos = new Map();
  const cotizaciones = new Map();
  const anticipos = new Map();
  const espera = [];
  const devoluciones = [];
  const reglas = [];
  const aprobadas = [];
  let turno = null;
  let pidio = 0;
  const precios = new Map();
  const saldos = new Map();
  const movimientos = [];
  const doc = (cuerpo, { cobrado }) => {
    const total = cuerpo.totalEsperado;
    const d = {
      id: cuerpo.documentoId,
      folio: `SUCS-${String(documentos.size + 1).padStart(5, '0')}`,
      estado: 'confirmado',
      total,
      saldoPorPagar: cobrado ? 0 : total,
      version: 1,
      lineas: cuerpo.lineas.map((l) => ({
        id: id(),
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
      })),
    };
    documentos.set(d.id, d);
    return d;
  };
  const responder = (metodo, ruta, cuerpo, token) => {
    const [camino] = ruta.split('?');
    const m = (re) => re.exec(camino);
    if (metodo === 'POST' && camino === '/pos/turnos') {
      turno = { id: id(), estado: 'abierto', cajero: token, ...cuerpo };
      return [201, turno];
    }
    if (metodo === 'GET' && camino === '/pos/turnos/actual')
      return turno && turno.cajero === token ? [200, turno] : [404, null];
    if (metodo === 'GET' && camino === '/core/catalogos/formas-pago')
      return [
        200,
        {
          datos: [
            { clave: 'TAR', tipo: 'electronico' },
            { clave: 'EFE', tipo: 'efectivo' },
          ],
        },
      ];
    if (metodo === 'POST' && camino === '/pos/ventas') {
      if (!turno) return [409, { codigo: 'pos.turno.no_abierto' }];
      const pagado = cuerpo.pagos.reduce((s, p) => s + p.importe, 0);
      if (pagado !== cuerpo.totalEsperado) return [409, { codigo: 'ven.calculo.desactualizado' }];
      return [
        201,
        { documentoId: cuerpo.documentoId, folio: 'COBRO-1', ...doc(cuerpo, { cobrado: true }) },
      ];
    }
    if (metodo === 'POST' && camino === '/ven/documentos')
      return [201, doc(cuerpo, { cobrado: false })];
    let x = m(/^\/ven\/documentos\/([^/]+)$/);
    if (metodo === 'GET' && x)
      return documentos.has(x[1]) ? [200, documentos.get(x[1])] : [404, null];
    if (metodo === 'POST' && camino === '/ven/devoluciones') {
      // Devolver pide la autorización de otra persona: el primer intento responde 428.
      if (!cuerpo.autorizacionId) {
        pidio++;
        return [428, { solicitudId: 'sol-dev' }];
      }
      const d = documentos.get(cuerpo.documentoId);
      if (cuerpo.version !== d.version) return [409, { codigo: 'core.version_obsoleta' }];
      for (const l of cuerpo.lineas) {
        const linea = d.lineas.find((y) => y.id === l.lineaId);
        linea.cantidadDevuelta = (linea.cantidadDevuelta ?? 0) + l.cantidad;
      }
      d.version++;
      devoluciones.push({ id: id(), documentoFolio: d.folio, ...cuerpo });
      return [201, devoluciones.at(-1)];
    }
    if (metodo === 'GET' && camino === '/ven/devoluciones') return [200, { datos: devoluciones }];
    if (metodo === 'POST' && /^\/core\/autorizaciones\/[^/]+\/aprobar$/.test(camino)) {
      aprobadas.push({ ruta: camino, token });
      return [204, null];
    }
    if (metodo === 'POST' && camino === '/pos/ventas-espera') {
      espera.push({ ...cuerpo, token });
      return [201, cuerpo];
    }
    if (metodo === 'GET' && camino === '/pos/ventas-espera') return [200, { datos: espera }];
    if (metodo === 'POST' && camino === '/ven/cotizaciones') {
      const q = {
        id: cuerpo.cotizacionId,
        folio: `COT-${cotizaciones.size + 1}`,
        estado: 'abierta',
        vigenteHasta: diaDeLaSucursal(15),
        ...cuerpo,
      };
      cotizaciones.set(q.id, q);
      return [201, q];
    }
    x = m(/^\/ven\/cotizaciones\/([^/]+)$/);
    if (metodo === 'GET' && x) return [200, cotizaciones.get(x[1])];
    if (metodo === 'POST' && camino === '/pos/cobros' && cuerpo.documentoTipo === 'ven.anticipo') {
      const a = {
        id: id(),
        folio: `ANT-${anticipos.size + 1}`,
        importe: cuerpo.anticipo.importe,
        aplicado: 0,
        saldo: cuerpo.anticipo.importe,
        estado: 'vigente',
        version: 1,
        clienteId: cuerpo.anticipo.clienteId,
      };
      anticipos.set(a.id, a);
      return [
        201,
        {
          folio: 'COBRO-2',
          anticipo: { id: a.id, folio: a.folio, importe: a.importe, saldo: a.saldo },
        },
      ];
    }
    x = m(/^\/ven\/anticipos\/([^/]+)\/aplicar$/);
    if (metodo === 'POST' && x) {
      const a = anticipos.get(x[1]);
      if (cuerpo.version !== a.version) return [409, { codigo: 'core.version_obsoleta' }];
      const d = documentos.get(cuerpo.documentoId);
      a.aplicado += cuerpo.importe;
      a.saldo -= cuerpo.importe;
      a.version++;
      d.saldoPorPagar -= cuerpo.importe;
      return [200, { anticipoId: a.id, saldoAnticipo: a.saldo, saldoPorPagar: d.saldoPorPagar }];
    }
    x = m(/^\/ven\/anticipos\/([^/]+)$/);
    if (metodo === 'GET' && x) return [200, anticipos.get(x[1])];
    if (metodo === 'POST' && camino === '/ven/reglas-descuento') {
      reglas.push(cuerpo);
      return [201, { id: id(), ...cuerpo }];
    }
    if (metodo === 'GET' && camino === '/ven/reglas-descuento') return [200, { datos: reglas }];
    if (metodo === 'POST' && camino === '/inv/movimientos') {
      const signo = cuerpo.tipo === 'entrada_ajuste' ? 1 : -1;
      saldos.set(cuerpo.conceptoId, (saldos.get(cuerpo.conceptoId) ?? 0) + signo * cuerpo.cantidad);
      movimientos.push(cuerpo);
      return [201, { id: id() }];
    }
    if (metodo === 'GET' && camino === '/inv/saldos')
      return [
        200,
        { datos: [...saldos].map(([conceptoId, existencia]) => ({ conceptoId, existencia })) },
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
      llamadas.push({ metodo: 'POST', ruta: '/core/sesiones', cuerpo: { acceso } });
      return { token: `token-${acceso}` };
    },
  };
  return {
    c,
    llamadas,
    documentos,
    cotizaciones,
    anticipos,
    espera,
    devoluciones,
    reglas,
    aprobadas,
    precios,
    saldos,
    movimientos,
    pidio: () => pidio,
  };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun(api) {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const productos = Object.fromEntries(
    plan.productos.map((p) => [
      p.codigo,
      { id: id(), codigo: p.codigo, nombre: p.nombre, precio: p.precio },
    ]),
  );
  for (const p of plan.productos) api?.saldos.set(productos[p.codigo].id, p.principal);
  return {
    admin: 'token-admin',
    almacenes: { PRINCIPAL: id(), BODEGA: id() },
    cajas: { C1: id(), C2: id() },
    motivos: Object.fromEntries(plan.motivos.map((m) => [m.clave, id()])),
    productos,
    clientes: plan.clientes.map((x) => ({
      id: id(),
      nombre: x.nombre,
      credito: Boolean(x.credito),
    })),
    usuarios: {
      cajero1: { acceso: 'cajero1', contrasena: 'x1' },
      cajero2: { acceso: 'cajero2', contrasena: 'x2' },
      vendedor1: { acceso: 'vendedor1', contrasena: 'x3' },
      supervisor1: { acceso: 'supervisor1', contrasena: 'x4' },
    },
  };
}
const ENTORNO = {
  api: 'http://127.0.0.1:41234/api/v1',
  tokenTerminal: nuevoTokenDeTerminal(),
  carpeta: '/tmp/recorrido-x',
};
/** El `sql` de mentira: fecha atrás la vigencia de la cotización que nombra la sentencia. */
const sqlQueFecha = (api) =>
  vi.fn((sentencia) => {
    const [, dia] = /vigente_hasta = '([0-9-]+)'/.exec(sentencia);
    const [, id] = /UUID_TO_BIN\('([^']+)'\)/.exec(sentencia);
    api.cotizaciones.get(id).vigenteHasta = dia;
    return [];
  });

describe('preparar', () => {
  it('se niega fuera del entorno desechable sin llamar a la API', async () => {
    const api = apiDeMentira();
    const sql = vi.fn();
    await expect(
      preparar(api.c, siembraComun(api), {
        estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
        sql,
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
    expect(sql).not.toHaveBeenCalled();
  });

  it('deja cada estado de la ficha, lo comprueba por la API y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const s = siembraComun(api);
    const sql = sqlQueFecha(api);
    const x = await preparar(api.c, s, { estado: ENTORNO, sql });
    expect(verificarEstados(x.estados)).toEqual([]);
    // El turno es de cajero2 en «Caja dos»: cajero1 y «Caja uno» quedan libres para el capítulo de Caja.
    const turno = api.llamadas.find((l) => l.ruta === '/pos/turnos');
    expect(turno).toMatchObject({ token: 'token-cajero2', cuerpo: { cajaId: s.cajas.C2 } });
    expect(api.llamadas.some((l) => l.token === 'token-cajero1')).toBe(false);
    // Tres ventas cobradas en efectivo exacto, cada una de su cliente.
    const ventas = api.llamadas.filter((l) => l.ruta === '/pos/ventas');
    expect(ventas).toHaveLength(3);
    for (const v of ventas) {
      expect(v.cuerpo.pagos).toEqual([
        expect.objectContaining({ formaPagoId: 'EFE', importe: v.cuerpo.totalEsperado }),
      ]);
      expect(v.cuerpo.aCredito).toBe(false);
    }
    expect(ventas.map((v) => v.cuerpo.clienteId)).toEqual(
      ['ventaParcial', 'ventaCancelable', 'ventaDevuelta'].map(
        (k) => s.clientes.find((y) => y.nombre === plan.clientes[CLIENTE[k]].nombre).id,
      ),
    );
    // La devolución registrada: pidió autorización, la aprobó el administrador y se repitió con ella, a saldo a favor.
    expect(api.pidio()).toBe(1);
    expect(api.aprobadas).toEqual([
      { ruta: '/core/autorizaciones/sol-dev/aprobar', token: 'token-admin' },
    ]);
    expect(api.devoluciones).toEqual([
      expect.objectContaining({
        resolucion: 'saldoFavor',
        motivoId: s.motivos.DEV,
        autorizacionId: 'sol-dev',
        lineas: [expect.objectContaining({ cantidad: DEVOLUCION.registrada, destino: 'vendible' })],
      }),
    ]);
    // La venta en espera, del vendedor, con su cliente como etiqueta.
    expect(api.espera).toEqual([
      expect.objectContaining({
        token: 'token-vendedor1',
        etiqueta: plan.clientes[CLIENTE.enEspera].nombre,
      }),
    ]);
    // La cotización vencida: una sola sentencia, solo para ella, con la fecha de hace unos días.
    expect(sql).toHaveBeenCalledTimes(1);
    expect(sql.mock.calls[0][0]).toContain(`'${diaDeLaSucursal(-DIAS_VENCIDA)}'`);
    expect(x.estados.cotizacionVencida.vigenteHasta < HOY).toBe(true);
    expect(x.estados.cotizacionVigente.vigenteHasta >= HOY).toBe(true);
    // El anticipo: recibido en el turno y aplicado en parte al documento pendiente de su cliente.
    expect(x.estados.anticipo).toEqual({
      estado: 'vigente',
      saldo: ANTICIPO.importe - ANTICIPO.aplicado,
      aplicado: ANTICIPO.aplicado,
    });
    expect(x.estados.documentoDelAnticipo.saldoPorPagar).toBeGreaterThan(0);
    // Las tres reglas, ninguna sobre un producto de los tickets que se capturan.
    expect(api.reglas.map((r) => r.nombre)).toEqual(TEXTOS.reglas.map((r) => r.nombre));
    const enTickets = [...USO.ticket, ...USO.cotizacionNueva, [USO.sinExistencia[0]]].map(
      ([i]) => s.productos[plan.productos[i].codigo].id,
    );
    for (const r of api.reglas) expect(enTickets).not.toContain(r.conceptoId);
    expect(api.reglas.every((r) => /^\d{4}-\d{2}-01T06:00:00Z$/.test(r.vigenteDesde))).toBe(true);
    // El producto sin existencia suficiente pide más de lo que hay; los demás tienen de sobra.
    expect(x.estados.sinExistencia.existencia).toBeLessThan(x.estados.sinExistencia.pide);
    expect(plan.productos[USO.sinExistencia[0]].principal).toBeLessThan(USO.sinExistencia[1]);
    // Lo que recibe el guion: los folios de los documentos (leídos del documento, no del cobro).
    expect(x.folios).toMatchObject({
      ventaParcial: expect.stringMatching(/^SUCS-/),
      ventaCancelable: expect.stringMatching(/^SUCS-/),
      ventaDevuelta: expect.stringMatching(/^SUCS-/),
      documentoDelAnticipo: expect.stringMatching(/^SUCS-/),
      cotizacionVigente: 'COT-1',
      cotizacionVencida: 'COT-2',
      anticipo: 'ANT-1',
    });
    expect(Object.values(x.folios)).not.toContain('COBRO-1');
    expect(x.personas).toEqual({
      vendedor: { acceso: 'vendedor1', contrasena: 'x3' },
      cajero: { acceso: 'cajero2', contrasena: 'x2' },
      supervisor: { acceso: 'supervisor1', contrasena: 'x4' },
    });
    expect(x.motivoDeCancelacion).toBe(plan.motivos.find((m) => m.clave === 'CAN').descripcion);
    expect(x.productos.devolucion.nombre).toBe(plan.productos[USO.ventaParcial[0][0]].nombre);
    expect(x.productos.sinExistencia.cantidad).toBe(USO.sinExistencia[1]);
  });

  it('IT-1448 (AC-1448-2): si otro capítulo dejó el producto de 05 en negativo, lo deja en 2 con un ajuste de entrada', async () => {
    const api = apiDeMentira();
    const s = siembraComun(api);
    const [ip, ie] = USO.sinExistencia;
    const id = s.productos[plan.productos[ip].codigo].id;
    api.saldos.set(id, -3);
    const x = await preparar(api.c, s, { estado: ENTORNO, sql: sqlQueFecha(api) });
    expect(x.estados.sinExistencia).toEqual({ pide: ie, existencia: 2 });
    expect(api.movimientos).toEqual([
      {
        tipo: 'entrada_ajuste',
        conceptoId: id,
        almacenId: s.almacenes.PRINCIPAL,
        cantidad: 5,
        costoUnitario: plan.productos[ip].costo,
        motivoId: s.motivos.AJU,
        observaciones: TEXTOS.observacionesDelAjuste,
      },
    ]);
  });

  it('IT-1448: en rango no mueve nada', async () => {
    const api = apiDeMentira();
    const s = siembraComun(api);
    const [ip] = USO.sinExistencia;
    api.saldos.set(s.productos[plan.productos[ip].codigo].id, 3);
    const x = await preparar(api.c, s, { estado: ENTORNO, sql: sqlQueFecha(api) });
    expect(x.estados.sinExistencia.existencia).toBe(3);
    expect(api.movimientos).toEqual([]);
  });

  it('falla si un estado no se alcanza (AC-1298-3): sin fechar la vigencia, no hay cotización vencida', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(api.c, siembraComun(api), { estado: ENTORNO, sql: vi.fn() }),
    ).rejects.toThrow(/estados no alcanzados: cotización vencida/);
  });

  it('falla si la devolución no deja la línea devuelta', async () => {
    const api = apiDeMentira();
    const llamar = api.c.llamar.bind(api.c);
    api.c.llamar = async (metodo, ruta, o) => {
      const r = await llamar(metodo, ruta, o);
      if (ruta === '/ven/devoluciones' && r.estado === 201)
        for (const d of api.documentos.values())
          for (const l of d.lineas) delete l.cantidadDevuelta;
      return r;
    };
    await expect(
      preparar(api.c, siembraComun(api), { estado: ENTORNO, sql: sqlQueFecha(api) }),
    ).rejects.toThrow(/línea devuelta: ninguna/);
  });
});

describe('IT-1448: la existencia de la captura 05', () => {
  it('en rango (1 a pide − 1) no hace falta ajuste', () => {
    for (const e of [1, 2, 5]) expect(ajusteDeLaCaptura05(e, 6), String(e)).toBe(null);
  });
  it('fuera de rango la deja en 2: entrada si es negativa o cero, salida si alcanza lo pedido', () => {
    expect(EXISTENCIA_DE_LA_CAPTURA_05).toBe(2);
    expect(ajusteDeLaCaptura05(-3, 6)).toEqual({ tipo: 'entrada_ajuste', cantidad: 5 });
    expect(ajusteDeLaCaptura05(0, 6)).toEqual({ tipo: 'entrada_ajuste', cantidad: 2 });
    expect(ajusteDeLaCaptura05(6, 6)).toEqual({ tipo: 'salida_ajuste', cantidad: 4 });
    expect(ajusteDeLaCaptura05(40, 6)).toEqual({ tipo: 'salida_ajuste', cantidad: 38 });
  });
  it('el texto del ajuste no lleva palabras prohibidas ni «de prueba»', () => {
    expect(buscarPalabrasProhibidas(TEXTOS.observacionesDelAjuste)).toEqual([]);
    expect(TEXTOS.observacionesDelAjuste.toLowerCase()).not.toContain('de prueba');
  });
});

describe('verificarEstados', () => {
  const bueno = () => ({
    turno: { estado: 'abierto' },
    conExistencia: [{ pide: 2, existencia: 22 }],
    sinExistencia: { pide: 6, existencia: 2 },
    enEspera: true,
    ventaParcial: { estado: 'confirmado', saldoPorPagar: 0, devueltas: 0 },
    ventaCancelable: { estado: 'confirmado', saldoPorPagar: 0, devueltas: 0 },
    ventaDevuelta: { estado: 'confirmado', saldoPorPagar: 0, devueltas: 1 },
    documentoDelAnticipo: { estado: 'confirmado', saldoPorPagar: 320, devueltas: 0 },
    devoluciones: 1,
    cotizacionVigente: { estado: 'abierta', vigenteHasta: '2027-01-14' },
    cotizacionVencida: { estado: 'abierta', vigenteHasta: '2026-12-20' },
    anticipo: { estado: 'vigente', saldo: 1100, aplicado: 400 },
    reglas: 3,
  });
  const hoy = '2026-12-30';
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno(), { hoy })).toEqual([]);
  });
  it.each([
    ['turno del cajero', (l) => (l.turno = {})],
    ['con existencia suficiente', (l) => (l.conExistencia[0].existencia = 1)],
    ['sin existencia suficiente', (l) => (l.sinExistencia.existencia = 6)],
    // IT-1448 (AC-1448-1): ni negativa ni en cero.
    ['sin existencia suficiente', (l) => (l.sinExistencia.existencia = -3)],
    ['sin existencia suficiente', (l) => (l.sinExistencia.existencia = 0)],
    ['venta en espera', (l) => (l.enEspera = false)],
    ['venta con devolución parcial: no está cobrada', (l) => (l.ventaParcial.saldoPorPagar = 10)],
    ['venta con devolución parcial: ya tiene', (l) => (l.ventaParcial.devueltas = 1)],
    ['venta por cancelar: estado', (l) => (l.ventaCancelable.estado = 'cancelado')],
    ['línea devuelta', (l) => (l.ventaDevuelta.devueltas = 0)],
    ['devoluciones', (l) => (l.devoluciones = 0)],
    ['documento pendiente', (l) => (l.documentoDelAnticipo.saldoPorPagar = 0)],
    ['cotización vigente: vence', (l) => (l.cotizacionVigente.vigenteHasta = '2026-12-29')],
    ['cotización vencida: vence', (l) => (l.cotizacionVencida.vigenteHasta = hoy)],
    ['cotización vencida: estado', (l) => (l.cotizacionVencida.estado = 'convertida')],
    ['anticipo: sin saldo', (l) => (l.anticipo.saldo = 0)],
    ['anticipo: sin aplicación', (l) => (l.anticipo.aplicado = 0)],
    ['reglas de descuento', (l) => (l.reglas = 2)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l, { hoy }).join(' | ')).toContain(texto);
  });
  it('diaDeLaSucursal da AAAA-MM-DD en la zona de la sucursal', () => {
    expect(diaDeLaSucursal(0, new Date('2026-12-30T05:00:00Z'))).toBe('2026-12-29');
    expect(diaDeLaSucursal(-10, new Date('2026-12-30T18:00:00Z'))).toBe('2026-12-20');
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
    'filter',
    'first',
    'last',
    'nth',
  ])
    l[f] = () => l;
  for (const f of ['click', 'fill', 'press', 'waitFor', 'scrollIntoViewIfNeeded'])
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
  const prod = (codigo, nombre, cantidad = 1) => ({ codigo, nombre, cantidad });
  return {
    personas: {
      vendedor: { acceso: 'vendedor1', contrasena: 'x' },
      cajero: { acceso: 'cajero2', contrasena: 'x' },
      supervisor: { acceso: 'supervisor1', contrasena: 'x' },
    },
    productos: {
      busqueda: { texto: 'Filtro', resultados: [prod('PSC-1057', 'Filtro de aceite')] },
      ticket: [prod('PSC-1057', 'Filtro de aceite', 2), prod('SLK-1043', 'Foco halógeno')],
      descuento: prod('SLK-1043', 'Foco halógeno'),
      sinExistencia: prod('BRN-1022', 'Amortiguador', 6),
      cotizacionNueva: [prod('SLK-1148', 'Loderas', 2)],
      devolucion: prod('TVN-1113', 'Terminal de dirección'),
    },
    clientes: Object.fromEntries(Object.keys(CLIENTE).map((k) => [k, `Cliente ${k}`])),
    altaUrgente: { ...TEXTOS.altaUrgente },
    porcentajeDeDescuento: 10,
    importeDelAnticipoNuevo: '800.00',
    motivoDeCancelacion: 'Error de captura en la venta',
    reglas: TEXTOS.reglas.map((r) => r.nombre),
    folios: {
      ventaParcial: 'SUCS-1',
      ventaCancelable: 'SUCS-2',
      ventaDevuelta: 'SUCS-3',
      documentoDelAnticipo: 'SUCS-4',
      cotizacionVigente: 'COT-1',
      cotizacionVencida: 'COT-2',
      anticipo: 'ANT-1',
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

  it('toma exactamente las 21 habilitadas, con su carpeta, ruta y el perfil de escritorio; la † no', async () => {
    const datos = {};
    await recorrerVentas({ navegador: {}, siembra: siembraDelGuion(), datos, lib: libDeMentira() });
    const esperadas = capturasHabilitadas();
    expect([...datos.capturadas].sort()).toEqual(nombres(esperadas).sort());
    expect(tomadas).toHaveLength(21);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: x.carpeta,
      });
    }
    expect(datos.capturadas).not.toContain('03-anticipo-aplicar');
  });

  it('con la † habilitada también llega a ella (el paso está preparado)', async () => {
    const datos = {};
    await recorrerVentas({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      capturas: CAPTURAS,
    });
    expect([...datos.capturadas].sort()).toEqual(nombres(CAPTURAS).sort());
  });

  it('se llega con clics: tres entradas (vendedor, cajero y supervisor) y lo demás por el menú', async () => {
    const lib = libDeMentira();
    await recorrerVentas({ navegador: {}, siembra: siembraDelGuion(), datos: {}, lib });
    expect(lib.entrar.mock.calls.map((x) => x[1])).toEqual(['vendedor', 'cajero', 'supervisor']);
    expect(new Set(lib.irA.mock.calls.map(([, seccion]) => seccion))).toEqual(
      new Set(['Venta', 'Ventas']),
    );
  });
});

describe('comprobar', () => {
  const extra = () => ({
    ...siembraDelGuion(),
    estados: {
      turno: { estado: 'abierto' },
      conExistencia: [{ pide: 1, existencia: 9 }],
      sinExistencia: { pide: 6, existencia: 2 },
      enEspera: true,
      ventaParcial: { estado: 'confirmado', saldoPorPagar: 0, devueltas: 0 },
      ventaCancelable: { estado: 'confirmado', saldoPorPagar: 0, devueltas: 0 },
      ventaDevuelta: { estado: 'confirmado', saldoPorPagar: 0, devueltas: 1 },
      documentoDelAnticipo: { estado: 'confirmado', saldoPorPagar: 320, devueltas: 0 },
      devoluciones: 1,
      cotizacionVigente: { estado: 'abierta', vigenteHasta: diaDeLaSucursal(15) },
      cotizacionVencida: { estado: 'abierta', vigenteHasta: diaDeLaSucursal(-10) },
      anticipo: { estado: 'vigente', saldo: 1100, aplicado: 400 },
      reglas: 3,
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

  it('falla si se tomó la † sin visto bueno', async () => {
    const daga = CAPTURAS.filter((x) => x.daga);
    const r = await correr(capturasDe(extra(), [...capturasHabilitadas(), ...daga]));
    expect(r.find((x) => /ninguna captura †/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una pantalla no muestra lo esperado o un estado no se alcanzó', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: 'Venta' };
    const e = extra();
    e.estados.devoluciones = 0;
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual ventas · mostrador/01-venta-vacia: muestra lo que pide la ficha',
      'Manual ventas: estados alcanzados antes de fotografiar',
    ]);
  });
});
