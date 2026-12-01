import { AlmacenIndexedDb, IdentidadPc } from './almacen-identidad';
import { generarPar } from './claves';

/**
 * IndexedDB mínima en memoria: jsdom no la trae. Imita lo que usa el almacén (open con
 * onupgradeneeded, transaction, objectStore get/put/delete, oncomplete) y conserva el valor por
 * referencia, como el clon estructurado conserva un CryptoKey.
 */
class BaseFalsa {
  readonly tiendas = new Map<string, Map<string, unknown>>();
  versiones: number[] = [];
  abiertas = 0;
  cerradas = 0;

  open(nombre: string, version: number) {
    const peticion: Record<string, unknown> = { result: null, error: null };
    queueMicrotask(() => {
      const base = this.crearConexion();
      peticion['result'] = base;
      this.versiones.push(version);
      if (!this.tiendas.size) (peticion['onupgradeneeded'] as () => void)?.();
      this.abiertas++;
      (peticion['onsuccess'] as () => void)();
    });
    void nombre;
    return peticion;
  }

  private crearConexion() {
    return {
      createObjectStore: (nombre: string) => {
        this.tiendas.set(nombre, new Map());
      },
      close: () => this.cerradas++,
      transaction: (nombre: string) => {
        const datos = this.tiendas.get(nombre) as Map<string, unknown>;
        const transaccion: Record<string, unknown> = {};
        const pedir = <T>(f: () => T) => {
          const p: Record<string, unknown> = {};
          queueMicrotask(() => {
            p['result'] = f();
            (p['onsuccess'] as () => void)();
            queueMicrotask(() => (transaccion['oncomplete'] as () => void)());
          });
          return p;
        };
        transaccion['objectStore'] = () => ({
          get: (k: string) => pedir(() => datos.get(k)),
          put: (v: unknown, k: string) => pedir(() => (datos.set(k, v), k)),
          delete: (k: string) => pedir(() => void datos.delete(k)),
        });
        return transaccion;
      },
    };
  }
}

async function identidad(): Promise<IdentidadPc> {
  return {
    dispositivoId: 'pc-1',
    par: await generarPar(),
    sucursal: { id: 's1', codigo: 'MAT', nombre: 'Matriz' },
    tipo: 'caja',
  };
}

describe('AlmacenIndexedDb (IT-017, criterio 5)', () => {
  let base: BaseFalsa;
  beforeEach(() => {
    base = new BaseFalsa();
    vi.stubGlobal('indexedDB', base);
  });
  afterEach(() => vi.unstubAllGlobals());

  it('SPEC-SYN-001 §9: sin identidad guardada, leer devuelve null', async () => {
    expect(await new AlmacenIndexedDb().leer()).toBeNull();
  });

  it('guarda y lee la identidad: el id, la sucursal, el tipo y el par con la privada no extraíble', async () => {
    const almacen = new AlmacenIndexedDb();
    const original = await identidad();
    await almacen.guardar(original);
    const leida = await almacen.leer();
    expect(leida?.dispositivoId).toBe('pc-1');
    expect(leida?.sucursal).toEqual({ id: 's1', codigo: 'MAT', nombre: 'Matriz' });
    expect(leida?.tipo).toBe('caja');
    expect(leida?.par.privateKey.extractable).toBe(false);
  });

  it('borra la identidad', async () => {
    const almacen = new AlmacenIndexedDb();
    await almacen.guardar(await identidad());
    await almacen.borrar();
    expect(await almacen.leer()).toBeNull();
  });

  it('cierra la conexión después de cada operación', async () => {
    const almacen = new AlmacenIndexedDb();
    await almacen.leer();
    await almacen.guardar(await identidad());
    expect(base.cerradas).toBe(base.abiertas);
  });

  it('no abre la base hasta que se usa', () => {
    new AlmacenIndexedDb();
    expect(base.abiertas).toBe(0);
  });
});
