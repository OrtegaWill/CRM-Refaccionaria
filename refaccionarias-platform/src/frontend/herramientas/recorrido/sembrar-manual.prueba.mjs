// IT-1150 (parte B): la siembra del manual (`sembrar-manual.mjs`) no trae palabras prohibidas ni correos (regla 1 de la guía
// de estilo; decisiones 1 a 3 de la cola), es determinista y siembra por la API lo que prometen las fichas de capturas.
// Corre en Node: el plan es puro y la API es de mentira.
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { buscarPalabrasProhibidas } from '../manual/comprobar-manual.mjs';
import {
  NEGOCIO,
  PARECE_CORREO,
  digitoVerificadorRfc,
  leerDatosDelGenerador,
  planDeSiembra,
  rfcConDigitoIncorrecto,
  sembrarManual,
  telefonoInventado,
  textosDelPlan,
  SQL_CATALOGOS_SIN_MARCA,
} from './sembrar-manual.mjs';

const datos = () => structuredClone(leerDatosDelGenerador());

describe('plan de la siembra del manual', () => {
  let plan;
  let textos;
  beforeAll(() => {
    plan = planDeSiembra();
    textos = textosDelPlan(plan);
  });

  it('ningún texto sembrado trae palabras prohibidas ni correos', () => {
    expect(textos.length).toBeGreaterThan(200);
    expect(textos.filter((t) => buscarPalabrasProhibidas(t).length)).toEqual([]);
    expect(textos.filter((t) => PARECE_CORREO.test(t) || /example/i.test(t))).toEqual([]);
  });

  it('negocio neutro, claves sin prefijo y las personas y lugares que piden las fichas de capturas', () => {
    expect(plan.negocio).toEqual(NEGOCIO);
    expect(plan.negocio.sucursal).toBe('Refaccionaria Sucursal Centro');
    const accesos = plan.usuarios.map((u) => u.acceso);
    for (const a of ['cajero1', 'cajero2', 'supervisor1', 'almacenista1'])
      expect(accesos).toContain(a);
    for (const u of plan.usuarios) {
      expect(u.acceso).toMatch(/^[a-z]+\d$/);
      expect(u.nombre).toMatch(/^\p{Lu}\p{L}+( \p{Lu}\p{L}+){2,3}$/u);
    }
    expect(plan.almacenes.map((a) => a.nombre)).toEqual(['Almacén principal', 'Bodega trasera']);
    expect(plan.cajas.map((c) => c.nombre)).toEqual(['Caja uno', 'Caja dos']);
  });

  it('productos con marca inventada y código ordinario, sin repetir; precio arriba del costo', () => {
    expect(plan.productos.length).toBeGreaterThanOrEqual(20);
    const codigos = plan.productos.map((p) => p.codigo);
    expect(new Set(codigos).size).toBe(codigos.length);
    for (const p of plan.productos) {
      expect(p.codigo).toMatch(/^[A-Z]{3}-\d{4}$/);
      expect(Number.isInteger(p.precio) && p.precio > p.costo).toBe(true);
    }
    expect(plan.productos.some((p) => p.principal < 5)).toBe(true); // para «sin existencia suficiente»
    expect(plan.productos.some((p) => p.bodega > 0)).toBe(true);
    const porDebajo = plan.umbrales.filter(
      (u) => plan.productos.find((p) => p.codigo === u.codigo).principal < u.puntoReorden,
    );
    expect(porDebajo.length).toBeGreaterThanOrEqual(1); // resurtido y «Por agotarse»
  });

  it('clientes y proveedores: RFC con dígito verificador incorrecto, únicos; teléfono con local que empieza en 0', () => {
    const terceros = [...plan.clientes, ...plan.proveedores];
    const rfcs = terceros.map((t) => t.rfc);
    expect(new Set(rfcs).size).toBe(rfcs.length);
    for (const t of terceros) {
      expect(t.rfc).toHaveLength(t.tipoPersona === 'moral' ? 12 : 13);
      expect(digitoVerificadorRfc(t.rfc.slice(0, -1))).not.toBe(t.rfc.at(-1));
      const cifras = t.telefono.replace(/ /g, '');
      expect(cifras).toMatch(/^\d{10}$/);
      const [lada] = t.telefono.split(' ');
      expect(cifras[lada.length]).toBe('0');
    }
    expect(plan.clientes.some((c) => c.credito)).toBe(true);
    expect(plan.clientes.some((c) => c.tipoPersona === 'fisica')).toBe(true);
  });

  it('el dígito verificador es el del SAT (RFC de pruebas publicado) y el incorrecto nunca coincide', () => {
    expect(digitoVerificadorRfc('EKU9003173C')).toBe('9');
    for (let i = 0; i < 40; i++) {
      const base = `ABC${String(900101 + i)}X${i % 10}`;
      const malo = rfcConDigitoIncorrecto(base);
      expect(malo.slice(0, -1)).toBe(base);
      expect(malo.at(-1)).not.toBe(digitoVerificadorRfc(base));
    }
    expect(telefonoInventado(0)).toMatch(/^\d{2,3} 0\d{2,3} \d{4}$/);
  });

  it('es determinista: dos corridas siembran los mismos textos', () => {
    expect(planDeSiembra()).toEqual(plan);
  });

  it('se niega a sembrar si una lista del generador trae una palabra prohibida (con o sin acento) o un correo', () => {
    const conPalabra = datos();
    conPalabra.terceros.clientesMorales[0] = 'Taller de prueba';
    expect(() => planDeSiembra(conPalabra)).toThrow(/Taller de prueba/);
    const conAcento = datos();
    conAcento.catalogo.marcas[0].nombre = 'DEMOSTRACION';
    expect(() => planDeSiembra(conAcento)).toThrow(/DEMOSTRACION/);
    const conCorreo = datos();
    conCorreo.terceros.proveedores[0].nombre = 'ventas@proveedor.mx';
    expect(() => planDeSiembra(conCorreo)).toThrow(/ventas@proveedor\.mx/);
    const conClave = datos();
    conClave.textos.personal['demo.cajero1'].nombre = 'Cajera demo';
    expect(() => planDeSiembra(conClave)).toThrow(/Cajera demo/);
  });
});

/** API de mentira: anota cada llamada y responde lo mínimo que la siembra lee. */
function apiFalsa() {
  const llamadas = [];
  let n = 0;
  const id = () => `id-${++n}`;
  const responder = (metodo, ruta) => {
    if (metodo === 'GET' && ruta === '/core/empresas')
      return {
        datos: [
          {
            id: 'empresa',
            identificadorFiscal: 'XAXX010101000',
            moneda: 'MXN',
            zonaHoraria: 'America/Mexico_City',
            preciosConImpuesto: true,
            version: 3,
          },
        ],
      };
    if (metodo === 'GET' && ruta.startsWith('/core/sucursales'))
      return { datos: [{ id: 'sucursal', zonaHoraria: null, version: 2 }] };
    if (metodo === 'GET' && ruta.startsWith('/core/usuarios/')) return { id: 'yo', version: 1 };
    if (metodo === 'GET' && ruta === '/core/roles')
      return {
        datos: ['Cajero', 'Administrador de empresa', 'Vendedor', 'Almacenista', 'Comprador'].map(
          (nombre) => ({ id: `rol-${nombre}`, nombre }),
        ),
      };
    if (metodo === 'GET' && ruta.startsWith('/core/catalogos/formas-pago'))
      return { datos: [{ tipo: 'efectivo', clave: '01' }] };
    if (metodo === 'GET' && ruta.startsWith('/pos/turnos/')) return { version: 4 };
    if (metodo === 'POST' && ruta === '/core/usuarios')
      return { id: id(), contrasenaTemporal: 'temporal' };
    return { id: id() };
  };
  return {
    llamadas,
    async exigir(_esperados, metodo, ruta, { cuerpo } = {}) {
      llamadas.push({ metodo, ruta, cuerpo });
      return responder(metodo, ruta);
    },
    async llamar(metodo, ruta, { cuerpo } = {}) {
      llamadas.push({ metodo, ruta, cuerpo });
      return {
        estado: metodo === 'POST' && ruta.endsWith('/corte') ? 200 : 201,
        cuerpo: { id: id() },
      };
    },
    async iniciarSesion(acceso) {
      llamadas.push({ metodo: 'SESION', ruta: acceso });
      return { token: `token-${acceso}`, usuarioId: 'yo' };
    },
  };
}

describe('siembra por la API', () => {
  const c = apiFalsa();
  const sentencias = [];
  const sql = vi.fn((q) => {
    sentencias.push(q);
    return [];
  });
  let s;
  beforeAll(async () => {
    s = await sembrarManual(c, { contrasenaTemporal: 'temporal', sql });
  });

  it('quita «(valor de prueba)» de las formas de pago y monedas de la migración, solo con esas dos sentencias', () => {
    expect(sentencias).toEqual([...SQL_CATALOGOS_SIN_MARCA]);
    expect(SQL_CATALOGOS_SIN_MARCA[0]).toMatch(/^UPDATE core_forma_pago SET descripcion = /);
    expect(SQL_CATALOGOS_SIN_MARCA[1]).toMatch(/^UPDATE core_moneda SET descripcion = /);
    for (const q of SQL_CATALOGOS_SIN_MARCA) {
      expect(q).toContain("REPLACE(descripcion, '(valor de prueba)', '')");
      expect(q).toMatch(/WHERE descripcion LIKE '%\(valor de prueba\)%'$/);
    }
  });
  const cuerpo = (metodo, ruta) =>
    c.llamadas.find((l) => l.metodo === metodo && l.ruta === ruta)?.cuerpo;

  it('renombra empresa, sucursal y administrador (la instalación nace «de prueba»), conservando lo demás', () => {
    expect(cuerpo('PUT', '/core/empresas/empresa')).toEqual({
      razonSocial: NEGOCIO.empresa,
      identificadorFiscal: 'XAXX010101000',
      moneda: 'MXN',
      zonaHoraria: 'America/Mexico_City',
      preciosConImpuesto: true,
      version: 3,
    });
    expect(cuerpo('PUT', '/core/sucursales/sucursal')).toEqual({
      nombre: 'Refaccionaria Sucursal Centro',
      zonaHoraria: null,
      version: 2,
    });
    expect(cuerpo('PUT', '/core/usuarios/yo')).toMatchObject({ version: 1 });
  });

  it('ningún cuerpo enviado lleva palabras prohibidas ni correos', () => {
    const enviados = c.llamadas.flatMap((l) => textosDelPlan(l.cuerpo ?? {}));
    expect(enviados.filter((t) => buscarPalabrasProhibidas(t).length)).toEqual([]);
    expect(enviados.filter((t) => PARECE_CORREO.test(t))).toEqual([]);
  });

  it('da lo que esperan el orquestador y los capítulos, sin avisos', () => {
    expect(s.avisos).toEqual([]);
    expect(s).toMatchObject({ admin: 'token-admin', cajero: { acceso: 'cajero1' } });
    expect(s.supervisor.acceso).toBe('supervisor1');
    expect(typeof s.claveAdmin).toBe('string');
    expect(Object.keys(s.productos)).toHaveLength(planDeSiembra().productos.length);
    expect(Object.keys(s.almacenes)).toEqual(['PRINCIPAL', 'BODEGA']);
    // cajero1 queda sin turno (IT-1299): los turnos del historial son de cajero2 en «Caja dos».
    const turnos = c.llamadas.filter((l) => l.metodo === 'POST' && l.ruta === '/pos/turnos');
    expect(turnos.length).toBe(2);
    expect(turnos.every((l) => l.cuerpo.cajaId === s.cajas.C2)).toBe(true);
    expect(c.llamadas.some((l) => l.metodo === 'POST' && l.ruta === '/ven/cotizaciones')).toBe(
      true,
    );
    expect(c.llamadas.some((l) => l.metodo === 'POST' && l.ruta.endsWith('/corte'))).toBe(true);
  });
});
