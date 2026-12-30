// IT-1297: el capítulo de Inventarios del recorrido `manual`. Corre en Node, sin navegador ni servidor: la API es de mentira,
// la página del guion también y `capturaManual` se reemplaza para anotar qué se capturó.
// AC-1297-1: la lista exacta de capturas (nombres, cantidad y carpeta; las † solo si están habilitadas) y que ninguna siembra,
// nombre de archivo ni texto alternativo lleva una palabra prohibida (ni «de prueba»).
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import { resultados } from './comun.mjs';
import { nuevoTokenDeTerminal } from './entorno-real.mjs';
import {
  CANTIDADES,
  DIAS_ATRAS,
  ORIGEN_DE_RESERVA,
  PREFIJO_TERMINAL_DEL_RECORRIDO,
  TEXTOS,
  USO,
  archivosDeApertura,
  comprobar,
  conConteoCerrado,
  conReserva,
  entornoDesechable,
  exigirEntornoDesechable,
  preparar,
  textosDelCapitulo,
  textosEsperados,
  verificarEstados,
} from './manual-inventarios.mjs';
import {
  CAPTURAS,
  DAGA_CON_VISTO_BUENO,
  ESPERAN_FICHA,
  PENDIENTES_DE_SIEMBRA,
  capturasHabilitadas,
  hoy,
  recorrerInventarios,
} from './navegador/manual-inventarios.mjs';
import { exigirEntornoDesechable as exigirEnManual } from './manual.mjs';
import { planDeSiembra } from './sembrar-manual.mjs';

const tomadas = vi.hoisted(() => []);
vi.mock('./navegador/captura-manual.mjs', async (original) => ({
  ...(await original()),
  capturaManual: vi.fn(async (_p, o) => {
    tomadas.push(o);
    return o;
  }),
}));

const plan = planDeSiembra();

/** La tabla de la ficha IT-1297, tal cual: carpeta, archivo (sin `.png`), ruta y si es †. */
const FICHA = [
  ['existencias', '01-existencias-lista', '/existencias/saldos'],
  ['existencias', '02-existencias-kardex', '/existencias/saldos'],
  ['existencias', '03-reservas-lista', '/existencias/reservas'],
  ['existencias', '04-negativos-lista', '/existencias/negativos'],
  ['existencias', '05-existencia-inicial-simulada', '/existencias/apertura'],
  ['existencias', '06-existencia-inicial-errores', '/existencias/apertura'],
  ['existencias', '07-minimos-lista', '/existencias/minimos'],
  ['existencias', '08-minimos-definir', '/existencias/minimos'],
  ['existencias', '09-resurtido-lista', '/existencias/resurtido'],
  ['existencias', '10-sin-movimiento-lista', '/existencias/sin-movimiento'],
  ['existencias', '11-valuacion', '/existencias/valuacion'],
  ['existencias', '12-almacenes-lista', '/existencias/almacenes'],
  ['existencias', '13-almacen-ubicaciones', '/existencias/almacenes'],
  ['existencias', '14-verificacion-saldos', '/existencias/verificacion'],
  ['conteos-y-ajustes', '01-conteos-lista', '/existencias/conteos'],
  ['conteos-y-ajustes', '02-conteo-abrir', '/existencias/conteos'],
  ['conteos-y-ajustes', '03-conteo-captura-ciega', '/existencias/conteos/:id', '†'],
  ['conteos-y-ajustes', '04-conteo-diferencias', '/existencias/conteos/:id', '†'],
  ['conteos-y-ajustes', '05-ajustes-lista', '/existencias/ajustes'],
  ['conteos-y-ajustes', '06-ajuste-solicitar', '/existencias/ajustes'],
  ['conteos-y-ajustes', '07-ajuste-autorizar', '/existencias/ajustes'],
  ['conteos-y-ajustes', '08-traspasos-lista', '/existencias/traspasos'],
  ['conteos-y-ajustes', '09-traspaso-solicitar', '/existencias/traspasos'],
  ['conteos-y-ajustes', '10-traspaso-enviar', '/existencias/traspasos'],
  ['conteos-y-ajustes', '11-traspaso-recibir', '/existencias/traspasos'],
  ['conteos-y-ajustes', '12-traspaso-diferencia', '/existencias/traspasos'],
];
const DAGAS = FICHA.filter((x) => x[3]).map((x) => x[1]);
const nombres = (lista) => lista.map((x) => x.nombre);

describe('la lista de capturas (AC-1297-1)', () => {
  it('es exactamente la tabla de la ficha: nombre, carpeta, ruta y †, en orden', () => {
    expect(CAPTURAS.map((x) => [x.carpeta, x.nombre, x.ruta, ...(x.daga ? ['†'] : [])])).toEqual(
      FICHA,
    );
    expect(CAPTURAS).toHaveLength(26);
    expect(new Set(nombres(CAPTURAS)).size).toBe(26);
  });

  it('la 13 (Ubicaciones) queda apagada hasta IT-1315, con su motivo', () => {
    expect(ESPERAN_FICHA).toEqual({
      '13-almacen-ubicaciones': 'espera IT-1315, desborde del panel de Ubicaciones',
    });
    expect(nombres(capturasHabilitadas())).not.toContain('13-almacen-ubicaciones');
    expect(nombres(capturasHabilitadas({ esperan: {} }))).toContain('13-almacen-ubicaciones');
    // Las habilitadas hoy: las 26 de la ficha sin las dos † ni la 13.
    expect(nombres(capturasHabilitadas())).toEqual(
      FICHA.filter((x) => !x[3] && x[1] !== '13-almacen-ubicaciones').map((x) => x[1]),
    );
  });

  it('las † quedan apagadas mientras el coordinador no da su visto bueno', () => {
    expect(DAGA_CON_VISTO_BUENO).toEqual([]);
    const hoyEn = nombres(capturasHabilitadas());
    for (const d of DAGAS) expect(hoyEn).not.toContain(d);
    expect(conConteoCerrado()).toBe(false);
  });

  it('con visto bueno, la † entra; la reserva ya se siembra y entra; la 13 espera IT-1315', () => {
    expect(PENDIENTES_DE_SIEMBRA).toEqual([]);
    expect(nombres(capturasHabilitadas())).toContain('03-reservas-lista');
    expect(conReserva()).toBe(true);
    expect(conReserva(['reserva'])).toBe(false);
    expect(nombres(capturasHabilitadas({ pendientes: ['reserva'] }))).not.toContain(
      '03-reservas-lista',
    );
    expect(capturasHabilitadas()).toHaveLength(23);
    expect(capturasHabilitadas({ daga: DAGAS })).toHaveLength(25);
    expect(nombres(capturasHabilitadas({ daga: ['04-conteo-diferencias'] }))).toContain(
      '04-conteo-diferencias',
    );
    expect(nombres(capturasHabilitadas({ daga: DAGAS, esperan: {} }))).toEqual(
      FICHA.map((x) => x[1]),
    );
    expect(conConteoCerrado(['04-conteo-diferencias'])).toBe(true);
    expect(conConteoCerrado(['03-conteo-captura-ciega'])).toBe(false);
  });

  it('ningún nombre, texto alternativo ni texto sembrado lleva palabras prohibidas ni «de prueba»', () => {
    const textos = [
      ...CAPTURAS.flatMap((x) => [x.nombre, `${x.nombre}.png`, x.alt, x.carpeta]),
      ...textosDelCapitulo(plan),
    ];
    expect(textos.length).toBeGreaterThan(60);
    const malos = textos.filter((t) => buscarPalabrasProhibidas(t).length || /de prueba/i.test(t));
    expect(malos).toEqual([]);
    // La revisión sí mira: con «de prueba» en un nombre sembrado, la encuentra.
    expect(buscarPalabrasProhibidas('Pasillo de prueba').length).toBeGreaterThan(0);
  });
});

describe('el archivo de existencia inicial', () => {
  it('trae las columnas de la plantilla, tres filas buenas y, en la versión con error, una cantidad negativa', () => {
    const a = archivosDeApertura(plan);
    expect(a.nombre).toBe('existencia-inicial-sucursal-centro.csv');
    const bueno = a.bueno.trim().split('\n');
    const conError = a.conError.trim().split('\n');
    expect(bueno[0]).toBe('codigo,cantidad,costo_unitario');
    expect(bueno).toHaveLength(1 + USO.apertura.length);
    expect(conError.slice(0, bueno.length)).toEqual(bueno);
    expect(conError).toHaveLength(bueno.length + 1);
    expect(conError.at(-1).split(',')[1]).toBe('-2');
    // Solo productos sin existencia en la bodega (la existencia inicial no entra a los que ya tienen movimientos).
    for (const i of [...USO.apertura, USO.conError]) expect(plan.productos[i].bodega).toBe(0);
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
  it('rechaza un central, otra terminal o un estado vacío', () => {
    expect(
      entornoDesechable({ ...bueno, api: 'https://central.refaccionaria.mx/api/v1' }),
    ).toHaveLength(1);
    expect(entornoDesechable({ ...bueno, tokenTerminal: 'terminal-sucursal-1' })).toHaveLength(1);
    expect(entornoDesechable({ ...bueno, carpeta: undefined })).toHaveLength(1);
    expect(entornoDesechable(undefined)).toHaveLength(3);
    expect(() => exigirEntornoDesechable({})).toThrow(/^Manual inventarios: .*entorno desechable/);
  });
  it('es la misma guarda de manual.mjs (sin copia): mismos motivos con otro nombre', () => {
    const malo = { api: 'https://central.refaccionaria.mx/api/v1' };
    const mensaje = (f) => {
      try {
        f();
      } catch (e) {
        return e.message;
      }
      return null;
    };
    expect(mensaje(() => exigirEntornoDesechable(malo)).replace(/^Manual inventarios/, '')).toBe(
      mensaje(() => exigirEnManual(malo)).replace(/^Manual/, ''),
    );
  });
});

// ——— API de mentira para `preparar` ———

function apiDeMentira() {
  let n = 0;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  const docs = new Map();
  const llamadas = [];
  const ubicaciones = [];
  const parametros = [];
  let verificada = false;
  let pidioAutorizacion = 0;
  const estado = { fechado: false };
  const taller = { orden: null, presupuesto: null, lineas: [], reservas: [], autorizacion: null };
  const responder = (metodo, ruta, cuerpo) => {
    const [camino] = ruta.split('?');
    const m = (re) => re.exec(camino);
    if (metodo === 'POST' && camino === '/core/sesiones')
      return [200, { tokens: { tokenAcceso: 't' } }];
    if (metodo === 'POST' && camino === '/inv/ubicaciones') {
      ubicaciones.push(cuerpo);
      return [201, { id: id() }];
    }
    if (metodo === 'GET' && camino === '/core/parametros')
      return [
        200,
        {
          datos: [
            {
              codigo: 'inv.negativo_permitido',
              valores: parametros.length ? [{ nivel: 'sucursal', version: parametros.length }] : [],
            },
          ],
        },
      ];
    if (metodo === 'PUT' && camino.startsWith('/core/parametros/')) {
      parametros.push(cuerpo);
      return [200, {}];
    }
    if (metodo === 'POST' && camino === '/inv/movimientos') {
      if (!cuerpo.autorizacionId) {
        pidioAutorizacion++;
        return [428, { solicitudId: 'sol-1' }];
      }
      return [201, { id: id() }];
    }
    if (metodo === 'POST' && /^\/core\/autorizaciones\/[^/]+\/aprobar$/.test(camino))
      return [204, null];
    if (metodo === 'POST' && camino === '/inv/ajustes') {
      const d = { id: id(), folio: `AJ-${n}`, version: 1, estado: 'solicitado', ...cuerpo };
      docs.set(d.id, d);
      return [201, d];
    }
    let x = m(/^\/inv\/ajustes\/([^/]+)\/autorizar$/);
    if (metodo === 'POST' && x) {
      const d = docs.get(x[1]);
      d.estado = 'autorizado';
      d.version++;
      return [200, d];
    }
    if (metodo === 'POST' && camino === '/inv/traspasos') {
      const d = {
        id: id(),
        folio: `TR-${n}`,
        version: 1,
        estado: 'solicitado',
        lineas: cuerpo.lineas.map((l) => ({
          id: id(),
          conceptoId: l.conceptoId,
          cantidadSolicitada: l.cantidad,
          cantidadEnviada: 0,
          cantidadRecibida: 0,
          cantidadDanada: 0,
        })),
      };
      docs.set(d.id, d);
      return [201, d];
    }
    x = m(/^\/inv\/traspasos\/([^/]+)\/(autorizar|enviar|recibir)$/);
    if (metodo === 'POST' && x) {
      const d = docs.get(x[1]);
      if (cuerpo.version !== d.version) return [409, { codigo: 'core.version_obsoleta' }];
      d.version++;
      if (x[2] === 'autorizar') d.estado = 'autorizado';
      if (x[2] === 'enviar') {
        d.estado = 'enviado';
        for (const l of d.lineas) l.cantidadEnviada = l.cantidadSolicitada;
      }
      if (x[2] === 'recibir') {
        for (const r of cuerpo.lineas)
          d.lineas.find((l) => l.id === r.lineaId).cantidadRecibida += r.cantidadRecibida;
        d.estado = d.lineas.every((l) => l.cantidadRecibida >= l.cantidadEnviada)
          ? 'recibido'
          : 'recibidoParcial';
      }
      return [200, d];
    }
    if (metodo === 'POST' && camino === '/inv/conteos') {
      const d = { id: id(), folio: `CO-${n}`, version: 1, estado: 'abierto', lineas: [] };
      docs.set(d.id, d);
      return [201, d];
    }
    if (metodo === 'POST' && camino === '/inv/verificaciones') {
      verificada = true;
      return [200, { id: id() }];
    }
    x = m(/^\/inv\/(ajustes|traspasos|conteos)\/([^/]+)$/);
    if (metodo === 'GET' && x) return docs.has(x[2]) ? [200, docs.get(x[2])] : [404, null];
    if (metodo === 'GET' && camino === '/inv/resurtido')
      return [200, { datos: [{ cantidadSugerida: 41 }] }];
    if (metodo === 'GET' && camino === '/inv/negativos') return [200, { datos: [{ cantidad: 3 }] }];
    if (metodo === 'GET' && camino === '/inv/sin-movimiento')
      return [200, { datos: estado.fechado ? [{}, {}] : [] }];
    if (metodo === 'GET' && camino === '/inv/ubicaciones') return [200, { datos: ubicaciones }];
    if (metodo === 'GET' && camino === '/inv/productos-almacen')
      return [200, { datos: [{}, {}, {}] }];
    if (metodo === 'GET' && camino === '/inv/verificaciones/ultima')
      return [200, verificada ? { id: 'v' } : null];
    // Taller: tipo de unidad, unidad, orden, aceptación, presupuesto, línea, envío y autorización (que reserva en INV).
    if (metodo === 'POST' && camino === '/ter/tipos-unidad') return [201, { id: id() }];
    if (metodo === 'POST' && camino === '/ter/unidades') return [201, { id: id() }];
    if (metodo === 'POST' && camino === '/tal/ordenes') {
      taller.orden = { id: cuerpo.ordenId, folio: 'SUCS-00001', version: 1, ...cuerpo };
      return [201, taller.orden];
    }
    const o = taller.orden;
    const deOrden = (r) => o && r.startsWith(`/tal/ordenes/${o.id}`);
    const conVersion = () => {
      if (cuerpo.version !== o.version) return false;
      o.version++;
      return true;
    };
    const vieja = [409, { codigo: 'tal.version_obsoleta' }];
    if (metodo === 'GET' && camino === `/tal/ordenes/${o?.id}`) return [200, o];
    if (metodo === 'POST' && deOrden(camino) && camino.endsWith('/recepcion/aceptacion'))
      return conVersion() ? [200, o] : vieja;
    if (metodo === 'POST' && deOrden(camino) && camino.endsWith('/presupuestos')) {
      if (!conVersion()) return vieja;
      taller.presupuesto = { id: cuerpo.presupuestoId, version: 1, estado: 'borrador' };
      return [201, { ...taller.presupuesto, lineas: [], ordenVersion: o.version }];
    }
    if (metodo === 'POST' && deOrden(camino) && camino.endsWith('/lineas')) {
      if (!conVersion()) return vieja;
      taller.lineas.push(cuerpo);
      return [201, { ...taller.presupuesto, total: 2552, ordenVersion: o.version }];
    }
    if (metodo === 'POST' && deOrden(camino) && camino.endsWith('/presupuestos/1/enviar')) {
      if (cuerpo.totalEsperado !== 2552) return [409, { codigo: 'tal.presupuesto.desactualizado' }];
      if (!conVersion()) return vieja;
      Object.assign(taller.presupuesto, { estado: 'enviado', huella: 'h-1' });
      return [200, taller.presupuesto];
    }
    if (metodo === 'GET' && deOrden(camino) && camino.endsWith('/presupuestos/1'))
      return [
        200,
        { ...taller.presupuesto, lineas: taller.lineas.map((l) => ({ id: l.lineaId })) },
      ];
    if (metodo === 'POST' && deOrden(camino) && camino.endsWith('/autorizaciones')) {
      if (cuerpo.presupuestoHuella !== taller.presupuesto.huella) return [409, {}];
      if (!conVersion()) return vieja;
      taller.autorizacion = cuerpo;
      taller.presupuesto.estado = 'autorizado';
      for (const l of taller.lineas)
        if (cuerpo.lineasAutorizadas.includes(l.lineaId))
          taller.reservas.push({ estado: 'activa', pendiente: l.cantidad, almacenId: l.almacenId });
      return [201, {}];
    }
    if (metodo === 'GET' && camino === '/inv/reservas') return [200, { datos: taller.reservas }];
    return [500, { ruta }];
  };
  const c = {
    async llamar(metodo, ruta, { cuerpo, token } = {}) {
      llamadas.push({ metodo, ruta, cuerpo, token });
      const [e, b] = responder(metodo, ruta, cuerpo);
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
    ubicaciones,
    parametros,
    estado,
    docs,
    taller,
    pidio: () => pidioAutorizacion,
  };
}

/** Lo que deja la siembra común (`sembrarManual`) y que este capítulo usa. */
function siembraComun() {
  let n = 900;
  const id = () => `00000000-0000-7000-8000-${String(++n).padStart(12, '0')}`;
  return {
    admin: 'token-admin',
    almacenes: { PRINCIPAL: id(), BODEGA: id() },
    motivos: Object.fromEntries(plan.motivos.map((m) => [m.clave, id()])),
    productos: Object.fromEntries(
      plan.productos.map((p) => [p.codigo, { id: id(), codigo: p.codigo, nombre: p.nombre }]),
    ),
    clientes: plan.clientes.map((x) => ({ id: id(), nombre: x.nombre })),
    usuarios: {
      almacenista1: { acceso: 'almacenista1', contrasena: 'x1' },
      supervisor1: { acceso: 'supervisor1', contrasena: 'x2' },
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
    const sql = vi.fn();
    await expect(
      preparar(api.c, siembraComun(), {
        estado: { ...ENTORNO, api: 'https://central.refaccionaria.mx/api/v1' },
        sql,
      }),
    ).rejects.toThrow(/entorno desechable/);
    expect(api.llamadas).toEqual([]);
    expect(sql).not.toHaveBeenCalled();
  });

  it('deja cada estado de la ficha, lo comprueba por la API y entrega lo que usa el guion', async () => {
    const api = apiDeMentira();
    const s = siembraComun();
    const sql = vi.fn(() => {
      api.estado.fechado = true;
      return [];
    });
    const x = await preparar(api.c, s, { estado: ENTORNO, sql });
    expect(verificarEstados(x.estados)).toEqual([]);
    // Las ubicaciones, con su jerarquía.
    expect(api.ubicaciones.map((u) => u.clave)).toEqual(TEXTOS.ubicaciones.map((u) => u.clave));
    expect(api.ubicaciones.every((u) => u.almacenId === s.almacenes.PRINCIPAL)).toBe(true);
    expect(api.ubicaciones.filter((u) => u.padreId)).toHaveLength(3);
    // El negativo: el parámetro se enciende y se vuelve a apagar; la merma pide autorización y se repite con ella. (Lo
    // último es la vigencia del presupuesto de Taller, a nivel empresa.)
    expect(api.parametros.map((p) => p.valor)).toEqual([true, false, '15']);
    expect(api.pidio()).toBe(1);
    const merma = api.llamadas.filter((l) => l.ruta === '/inv/movimientos');
    expect(merma.map((l) => l.cuerpo.autorizacionId ?? null)).toEqual([null, 'sol-1']);
    expect(merma[0].cuerpo.cantidad).toBe(
      plan.productos[USO.negativo].principal + CANTIDADES.negativo,
    );
    // Sin movimiento: una sola sentencia, en la bodega, para los dos productos.
    expect(sql).toHaveBeenCalledTimes(1);
    const sentencia = sql.mock.calls[0][0];
    expect(sentencia).toMatch(new RegExp(`INTERVAL ${DIAS_ATRAS} DAY`));
    expect(sentencia).toContain(s.almacenes.BODEGA);
    for (const i of USO.sinMovimiento)
      expect(sentencia).toContain(s.productos[plan.productos[i].codigo].id);
    // La reserva: una orden de Taller del cliente de la siembra común, con una refacción del almacén principal, presupuesto
    // enviado con el total que se vio y autorizado completo por teléfono (con la huella enviada y la versión vigente).
    const cliente = s.clientes.find((x) => x.nombre === plan.clientes[USO.clienteDeTaller].nombre);
    expect(api.taller.orden).toMatchObject({
      clienteId: cliente.id,
      motivoIngreso: TEXTOS.taller.motivoIngreso,
    });
    expect(api.taller.lineas).toEqual([
      expect.objectContaining({
        tipo: 'refaccion',
        conceptoId: s.productos[plan.productos[USO.reserva].codigo].id,
        almacenId: s.almacenes.PRINCIPAL,
        cantidad: CANTIDADES.reserva,
      }),
    ]);
    expect(CANTIDADES.reserva).toBeLessThanOrEqual(plan.productos[USO.reserva].principal);
    expect(api.taller.autorizacion).toMatchObject({
      resultado: 'total',
      medio: 'telefono',
      autorizo: TEXTOS.taller.autorizo,
      observaciones: TEXTOS.taller.observaciones,
      lineasRechazadas: [],
    });
    expect(x.estados.ordenDeTaller).toEqual({ presupuesto: 'autorizado' });
    expect(x.estados.reservasAbiertas).toBe(1);
    expect(x.folios.ordenDeTaller).toBe('SUCS-00001');
    expect(x.productos.reserva.codigo).toBe(plan.productos[USO.reserva].codigo);
    const reservas = api.llamadas.find((l) => l.ruta.startsWith('/inv/reservas'));
    expect(reservas.ruta).toContain(`origenTipo=${ORIGEN_DE_RESERVA}`);
    expect(reservas.ruta).toContain(`almacenId=${s.almacenes.PRINCIPAL}`);
    // El producto de la reserva no es de ningún otro estado (no mueve resurtido, negativos ni traspasos).
    const otros = Object.entries(USO)
      .filter(([k]) => !['reserva', 'clienteDeTaller'].includes(k))
      .flatMap(([, v]) => v);
    expect(otros).not.toContain(USO.reserva);
    // El conteo abierto es lo último que se siembra (después, nada mueve el almacén principal).
    const escrituras = api.llamadas.filter(
      (l) => l.metodo !== 'GET' && l.ruta !== '/core/sesiones',
    );
    expect(escrituras.at(-1).ruta).toBe('/inv/conteos');
    // Lo que recibe el guion.
    expect(x.folios).toMatchObject({
      conteoAbierto: expect.stringMatching(/^CO-/),
      conteoCerrado: null,
      ajusteSolicitado: expect.stringMatching(/^AJ-/),
      traspasoAutorizado: expect.stringMatching(/^TR-/),
      traspasoEnviado: expect.stringMatching(/^TR-/),
      traspasoConDiferencia: expect.stringMatching(/^TR-/),
    });
    expect(x.almacenes.principal).toEqual({
      id: s.almacenes.PRINCIPAL,
      nombre: 'Almacén principal',
      etiqueta: 'PRINCIPAL · Almacén principal',
    });
    expect(x.csv).toEqual(archivosDeApertura(plan));
    expect(x.estados.traspasos.conDiferencia).toEqual({
      estado: 'recibidoParcial',
      faltante: CANTIDADES.traspasoConDiferencia - CANTIDADES.recibidoConDiferencia,
    });
  });

  it('falla si la autorización de Taller no deja la reserva activa (AC-1297-3)', async () => {
    const api = apiDeMentira();
    const llamar = api.c.llamar.bind(api.c);
    api.c.llamar = async (metodo, ruta, o) => {
      const r = await llamar(metodo, ruta, o);
      if (ruta.endsWith('/autorizaciones')) api.taller.reservas.splice(0);
      return r;
    };
    await expect(
      preparar(api.c, siembraComun(), {
        estado: ENTORNO,
        sql: vi.fn(() => {
          api.estado.fechado = true;
          return [];
        }),
      }),
    ).rejects.toThrow(/estados no alcanzados: reservas: ninguna activa/);
  });

  it('falla si un estado no se alcanza (AC-1297-3): sin fechar, no hay productos sin movimiento', async () => {
    const api = apiDeMentira();
    await expect(
      preparar(api.c, siembraComun(), { estado: ENTORNO, sql: vi.fn() }),
    ).rejects.toThrow(/estados no alcanzados: sin movimiento/);
  });
});

describe('verificarEstados', () => {
  const bueno = () => ({
    conteoAbierto: { estado: 'abierto' },
    ajusteSolicitado: { estado: 'solicitado' },
    ajusteAutorizado: { estado: 'autorizado' },
    traspasos: {
      solicitado: { estado: 'solicitado' },
      autorizado: { estado: 'autorizado' },
      enviado: { estado: 'enviado' },
      conDiferencia: { estado: 'recibidoParcial', faltante: 2 },
    },
    resurtidoConSugerida: 2,
    negativosPendientes: 1,
    sinMovimiento: 2,
    ubicaciones: 4,
    umbrales: 3,
    verificacion: true,
    ordenDeTaller: { presupuesto: 'autorizado' },
    reservasAbiertas: 1,
  });
  it('sin problemas cuando todo está', () => {
    expect(verificarEstados(bueno())).toEqual([]);
    expect(verificarEstados(bueno(), { reserva: true })).toEqual([]);
  });
  it.each([
    ['orden de Taller', (l) => (l.ordenDeTaller.presupuesto = 'enviado')],
    ['reservas: ninguna activa', (l) => (l.reservasAbiertas = 0)],
  ])('con la reserva, señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l)).toEqual([]);
    expect(verificarEstados(l, { reserva: true }).join(' | ')).toContain(texto);
  });
  it.each([
    ['conteo del almacén principal', (l) => (l.conteoAbierto.estado = 'cerrado')],
    ['ajuste solicitado', (l) => (l.ajusteSolicitado.estado = 'autorizado')],
    ['traspaso enviado', (l) => (l.traspasos.enviado.estado = 'autorizado')],
    ['traspaso con diferencia no tiene faltante', (l) => (l.traspasos.conDiferencia.faltante = 0)],
    ['resurtido', (l) => (l.resurtidoConSugerida = 0)],
    ['negativos', (l) => (l.negativosPendientes = 0)],
    ['sin movimiento', (l) => (l.sinMovimiento = 1)],
    ['ubicaciones', (l) => (l.ubicaciones = 0)],
    ['verificación', (l) => (l.verificacion = false)],
  ])('señala «%s»', (texto, romper) => {
    const l = bueno();
    romper(l);
    expect(verificarEstados(l).join(' | ')).toContain(texto);
  });
  it('con la † de diferencias pide además el conteo cerrado con diferencia', () => {
    expect(verificarEstados(bueno(), { daga: true }).join(' | ')).toContain('conteo de la bodega');
    const l = { ...bueno(), conteoCerrado: { estado: 'cerrado', conDiferencia: 1 } };
    expect(verificarEstados(l, { daga: true })).toEqual([]);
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
    'getByPlaceholder',
    'getByText',
    'filter',
    'first',
    'last',
    'nth',
  ])
    l[f] = () => l;
  for (const f of ['click', 'fill', 'press', 'waitFor', 'setInputFiles']) l[f] = async () => {};
  return l;
}
function paginaDeMentira() {
  const p = localizador();
  p.waitForURL = async () => {};
  p.waitForResponse = async () => ({});
  return p;
}
function siembraDelGuion() {
  return {
    supervisor: { acceso: 'supervisor1', contrasena: 'x' },
    almacenista: { acceso: 'almacenista1', contrasena: 'x' },
    almacenes: {
      principal: {
        id: 'a',
        nombre: 'Almacén principal',
        etiqueta: 'PRINCIPAL · Almacén principal',
      },
      bodega: { id: 'b', nombre: 'Bodega trasera', etiqueta: 'BODEGA · Bodega trasera' },
    },
    productos: Object.fromEntries(
      ['kardex', 'negativo', 'umbral', 'ajuste', 'traspasoNuevo', 'reserva'].map((k) => [
        k,
        { codigo: 'FNV-1085', nombre: 'Cruceta' },
      ]),
    ),
    umbral: { minimo: 4, puntoReorden: 8, maximo: 20 },
    diasSinMovimiento: 90,
    motivoDelAjuste: 'Ajuste',
    motivoDelCierre: TEXTOS.motivoDelCierre,
    folios: {
      conteoAbierto: 'CO-1',
      conteoCerrado: 'CO-2',
      ajusteSolicitado: 'AJ-1',
      traspasoAutorizado: 'TR-2',
      traspasoEnviado: 'TR-3',
      traspasoConDiferencia: 'TR-4',
    },
    csv: archivosDeApertura(plan),
  };
}
const libDeMentira = () => ({
  entrar: vi.fn(async () => ({ p: paginaDeMentira() })),
  irA: vi.fn(async () => {}),
  paso: async (_n, f) => f(),
});

describe('el guion', () => {
  beforeEach(() => tomadas.splice(0));

  it('toma exactamente las capturas habilitadas, con su carpeta, ruta y el perfil de escritorio', async () => {
    const datos = {};
    await recorrerInventarios({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
    });
    const esperadas = capturasHabilitadas();
    expect([...datos.capturadas].sort()).toEqual(nombres(esperadas).sort());
    expect(tomadas).toHaveLength(esperadas.length);
    for (const o of tomadas) {
      const x = CAPTURAS.find((y) => y.nombre === o.nombre);
      expect(o).toEqual({
        perfil: 'escritorio',
        ruta: x.ruta,
        nombre: x.nombre,
        carpeta: x.carpeta,
      });
    }
    for (const d of [...DAGAS, '13-almacen-ubicaciones']) expect(datos.capturadas).not.toContain(d);
    expect(datos.capturadas).toContain('03-reservas-lista');
  });

  it('con todas habilitadas (las † y la 13) también llega a cada una', async () => {
    const datos = {};
    await recorrerInventarios({
      navegador: {},
      siembra: siembraDelGuion(),
      datos,
      lib: libDeMentira(),
      capturas: CAPTURAS,
    });
    expect([...datos.capturadas].sort()).toEqual(nombres(CAPTURAS).sort());
  });

  it('se llega con clics: solo dos entradas (supervisor y almacenista) y todo lo demás por el menú', async () => {
    const lib = libDeMentira();
    await recorrerInventarios({ navegador: {}, siembra: siembraDelGuion(), datos: {}, lib });
    expect(lib.entrar).toHaveBeenCalledTimes(2);
    expect(lib.irA.mock.calls.every(([, seccion]) => seccion === 'Existencias')).toBe(true);
  });

  it('hoy() da la fecha AAAA-MM-DD de la sucursal', () => {
    expect(hoy(new Date('2026-12-30T05:00:00Z'))).toBe('2026-12-29');
    expect(hoy(new Date('2026-12-30T18:00:00Z'))).toBe('2026-12-30');
  });
});

// ——— comprobar ———

describe('comprobar', () => {
  const extra = () => ({
    ...siembraDelGuion(),
    estados: {
      conteoAbierto: { estado: 'abierto' },
      ajusteSolicitado: { estado: 'solicitado' },
      ajusteAutorizado: { estado: 'autorizado' },
      traspasos: {
        solicitado: { estado: 'solicitado' },
        autorizado: { estado: 'autorizado' },
        enviado: { estado: 'enviado' },
        conDiferencia: { estado: 'recibidoParcial', faltante: 2 },
      },
      resurtidoConSugerida: 2,
      negativosPendientes: 1,
      sinMovimiento: 2,
      ubicaciones: 4,
      umbrales: 3,
      verificacion: true,
      ordenDeTaller: { presupuesto: 'autorizado' },
      reservasAbiertas: 1,
    },
    folios: { ...siembraDelGuion().folios, traspasoSolicitado: 'TR-1' },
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

  it('todo en verde con las capturas habilitadas y sus textos', async () => {
    const r = await correr(capturasDe(extra()));
    expect(r.filter((x) => !x.ok)).toEqual([]);
  });

  it('falla si falta una captura (mutación: quitarla del guion)', async () => {
    const r = await correr(capturasDe(extra()).slice(1));
    expect(r.find((x) => /capturas tomadas/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si se tomó una † sin visto bueno', async () => {
    const daga = CAPTURAS.filter((x) => x.daga);
    const r = await correr(capturasDe(extra(), [...capturasHabilitadas(), ...daga]));
    expect(r.find((x) => /ninguna captura †/.test(x.nombre)).ok).toBe(false);
  });

  it('falla si una pantalla no muestra lo esperado o un estado no se alcanzó', async () => {
    const capturas = capturasDe(extra());
    capturas[0] = { ...capturas[0], texto: 'Existencias' };
    const e = extra();
    e.estados.negativosPendientes = 0;
    const r = await correr(capturas, e);
    expect(r.filter((x) => !x.ok).map((x) => x.nombre)).toEqual([
      'Manual inventarios · existencias/01-existencias-lista: muestra lo que pide la ficha',
      'Manual inventarios: estados alcanzados antes de fotografiar',
    ]);
  });
});
