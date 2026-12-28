// IT-1150: ningún texto de la siembra del manual lleva una palabra prohibida ni un correo, y los RFC no son de nadie.
// Se corre la siembra entera contra un cliente de mentira que anota todo lo que se enviaría.
import { describe, expect, it } from 'vitest';
import { palabraProhibida } from '../manual/comprobar-manual.mjs';
import {
  NEGOCIO,
  datosDelManual,
  digitoVerificador,
  rfcConDigitoEquivocado,
  sembrarManual,
  telefono,
} from './sembrar-manual.mjs';

function clienteQueAnota() {
  const enviado = [];
  let n = 0;
  const responder = (metodo, ruta) => {
    const uno = { id: `id-${++n}`, version: 1, contrasenaTemporal: 'temporal' };
    if (ruta.startsWith('/core/catalogos/formas-pago'))
      return { datos: [{ tipo: 'efectivo', clave: 'EFE' }] };
    if (metodo === 'GET' && ruta === '/core/roles')
      return ['Cajero', 'Administrador de empresa', 'Vendedor', 'Almacenista', 'Comprador'].map(
        (nombre) => ({ ...uno, id: nombre, nombre }),
      );
    if (metodo === 'GET' && (ruta === '/core/empresas' || ruta === '/core/sucursales'))
      return { datos: [uno] };
    return uno;
  };
  return {
    enviado,
    iniciarSesion: async () => ({ token: 't', usuarioId: 'u' }),
    exigir: async (_esperados, metodo, ruta, { cuerpo } = {}) => {
      if (cuerpo) enviado.push({ ruta, cuerpo });
      return responder(metodo, ruta);
    },
  };
}

/** Todos los textos visibles de un valor (sin las contraseñas, que son al azar y nunca se muestran). */
const textos = (v, clave = '') => {
  if (typeof v === 'string') return clave.startsWith('contrasena') ? [] : [v];
  if (v && typeof v === 'object') return Object.entries(v).flatMap(([k, x]) => textos(x, k));
  return [];
};

describe('siembra del manual', () => {
  it('ningún texto enviado lleva palabras prohibidas ni correos', async () => {
    const c = clienteQueAnota();
    await sembrarManual(c, { contrasenaTemporal: 'temporal' });
    const todos = [...textos(c.enviado.map((e) => e.cuerpo)), ...textos(NEGOCIO)];
    expect(todos.length).toBeGreaterThan(300);
    expect(todos.filter((t) => palabraProhibida(t))).toEqual([]);
    expect(todos.filter((t) => /@|example/i.test(t))).toEqual([]);
  });

  it('siembra bastante para que las listas no salgan vacías', async () => {
    const c = clienteQueAnota();
    await sembrarManual(c, { contrasenaTemporal: 'temporal' });
    const cuantos = (ruta) => c.enviado.filter((e) => e.ruta === ruta).length;
    expect(cuantos('/cat/conceptos')).toBeGreaterThanOrEqual(30);
    expect(cuantos('/ter/terceros')).toBeGreaterThanOrEqual(20);
    expect(cuantos('/pos/ventas')).toBe(16);
    expect(cuantos('/com/compras')).toBe(4);
    expect(cuantos('/pos/cobros')).toBe(2);
    expect(cuantos('/inv/conteos')).toBe(1);
    expect(c.enviado.filter((e) => e.ruta.endsWith('/corte'))).toHaveLength(1);
  });

  it('claves de acceso sin prefijo y distintas; productos con códigos distintos', () => {
    const d = datosDelManual();
    const accesos = Object.values(d.personal).map((p) => p.acceso);
    expect(new Set(accesos).size).toBe(6);
    for (const a of accesos) expect(a).toMatch(/^[a-z0-9]+$/);
    expect(new Set(d.productos.map((p) => p.codigo)).size).toBe(d.productos.length);
    for (const p of d.productos) expect(d.unidades.map((u) => u.clave)).toContain(p.unidad);
  });

  it('RFC con dígito equivocado y teléfonos con local en 0', () => {
    for (let i = 0; i < 50; i++) {
      const rfc = rfcConDigitoEquivocado(i);
      expect(rfc).toMatch(/^[A-Z]{3}\d{6}[A-Z0-9]{3}$/);
      expect(rfc.slice(-1)).not.toBe(digitoVerificador(rfc.slice(0, -1)));
      expect(telefono(i)).toMatch(/^771 0\d{2} \d{4}$/);
    }
  });
});
