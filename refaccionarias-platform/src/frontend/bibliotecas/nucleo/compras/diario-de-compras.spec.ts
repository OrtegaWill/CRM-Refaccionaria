import {
  ANTIGUEDAD_MAXIMA_MS,
  VIGENCIA_DEL_LATIDO_MS,
  duenoDeEstaPestana,
  usarPestana,
} from '../comun/diario-de-envios';
import { crearPestana } from '../comun/pestana';
import {
  anotarOperacion,
  diarioDeComprasDisponible,
  operacionesDeOtraPestana,
  operacionesSinResolver,
  resolverOperacion,
  tomarOperacion,
} from './diario-de-compras';

const CLAVE = 'com.diario-de-operaciones';
const base = {
  usuarioId: 'ana',
  tipo: 'recepcion' as const,
  clave: 'k-1',
  operacionId: 'op-1',
  compraId: 'cp-1',
};

describe('Diario de operaciones de COM (IT-038; SPEC-COM-001, «Si se pierde la respuesta»)', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('guarda solo identificadores: ni cantidades, ni costos, ni nombres', () => {
    expect(anotarOperacion(base)).toBe(true);
    const e = JSON.parse(localStorage.getItem(CLAVE) ?? '[]')[0] as Record<string, unknown>;
    expect(Object.keys(e).sort()).toEqual(
      ['clave', 'compraId', 'dueno', 'latido', 'operacionId', 'tipo', 'usuarioId'].sort(),
    );
  });

  it('lo de una persona no lo ve otra', () => {
    anotarOperacion(base);
    expect(operacionesSinResolver('beto', 'cp-1')).toHaveLength(0);
    expect(operacionesSinResolver('ana', 'cp-1')).toHaveLength(1);
    expect(operacionesSinResolver('ana', 'cp-2')).toHaveLength(0);
  });

  it('una entrada de otra pestaña viva no se toma, no se pisa y no se borra; una muerta sí', () => {
    const ahora = Date.now();
    const ajena = { ...base, dueno: 'otra', latido: ahora };
    localStorage.setItem(CLAVE, JSON.stringify([ajena]));
    expect(operacionesSinResolver('ana', 'cp-1', ahora)).toHaveLength(0);
    expect(operacionesDeOtraPestana('ana', 'cp-1', ahora)).toHaveLength(1);
    expect(tomarOperacion('op-1', ahora)).toBe(false);
    expect(anotarOperacion(base, ahora)).toBe(false);
    resolverOperacion('op-1', ahora);
    expect(localStorage.getItem(CLAVE)).toContain('op-1');
    const despues = ahora + VIGENCIA_DEL_LATIDO_MS + 1;
    expect(operacionesSinResolver('ana', 'cp-1', despues)).toHaveLength(1);
    expect(tomarOperacion('op-1', despues)).toBe(true);
    expect(JSON.parse(localStorage.getItem(CLAVE) ?? '[]')[0].dueno).toBe(duenoDeEstaPestana());
    resolverOperacion('op-1', despues);
    expect(localStorage.getItem(CLAVE)).toBeNull();
  });

  it('lo más viejo que la caducidad de la clave se descarta, sea de quien sea', () => {
    const ahora = Date.now();
    localStorage.setItem(
      CLAVE,
      JSON.stringify([{ ...base, dueno: 'x', latido: ahora - ANTIGUEDAD_MAXIMA_MS - 1 }]),
    );
    expect(operacionesSinResolver('ana', 'cp-1', ahora)).toHaveLength(0);
  });

  it('un diario dañado o manipulado no se interpreta', () => {
    localStorage.setItem(CLAVE, '{no es json');
    expect(operacionesSinResolver('ana', 'cp-1')).toEqual([]);
    for (const mala of [
      { ...base, dueno: 'd', latido: 1, tipo: 'otra-cosa' },
      { ...base, dueno: 'd', latido: 1, clave: 'x'.repeat(65) },
      { ...base, dueno: 'd', latido: Number.NaN },
    ]) {
      localStorage.setItem(CLAVE, JSON.stringify([mala]));
      expect(operacionesSinResolver('ana', 'cp-1', 1)).toEqual([]);
    }
  });

  it('sin almacenamiento disponible lo dice antes de enviar', () => {
    const original = Storage.prototype.setItem;
    Storage.prototype.setItem = () => {
      throw new Error('lleno');
    };
    try {
      expect(diarioDeComprasDisponible()).toBe(false);
      expect(anotarOperacion(base)).toBe(false);
    } finally {
      Storage.prototype.setItem = original;
    }
    expect(diarioDeComprasDisponible()).toBe(true);
  });

  it('RECARGA: la pestaña recargada conserva su dueño y recupera su recepción sin decir «otra pestaña»', () => {
    const sesion = new Map<string, string>();
    const almacenSesion = {
      getItem: (k: string) => sesion.get(k) ?? null,
      setItem: (k: string, v: string) => void sesion.set(k, v),
      removeItem: (k: string) => void sesion.delete(k),
    };
    const nueva = (id: string) =>
      crearPestana({
        sesion: almacenSesion,
        compartido: null,
        candados: null,
        ahora: () => Date.now(),
        nuevoId: () => id,
        alDescargar: () => undefined,
      });
    const anterior = usarPestana(nueva('pestana-uno'));
    try {
      expect(anotarOperacion(base)).toBe(true);
      // Recarga: otra instancia de la pestaña, con la misma memoria de sesión y un id aleatorio distinto.
      usarPestana(nueva('id-que-no-debe-usarse'));
      expect(duenoDeEstaPestana()).toBe('pestana-uno');
      expect(operacionesDeOtraPestana('ana', 'cp-1')).toHaveLength(0);
      expect(operacionesSinResolver('ana', 'cp-1')).toHaveLength(1);
      expect(anotarOperacion(base)).toBe(true);
    } finally {
      usarPestana(anterior);
    }
  });
});
