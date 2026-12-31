import { InjectionToken } from '@angular/core';

/** Tipos de terminal (SPEC-SYN-001 §7, DEC-095). */
export type TipoDispositivo =
  'caja' | 'mostrador' | 'almacen' | 'administracion' | 'taller' | 'movil' | 'tableta';

export interface SucursalDeLaPc {
  readonly id: string;
  readonly codigo: string;
  readonly nombre: string;
}

/**
 * Identidad de esta PC. `par` guarda el `CryptoKeyPair`: IndexedDB conserva el objeto `CryptoKey`
 * sin exponer su material, y la privada es no extraíble. No hay aquí nada de la sesión
 * (IT-017, criterio 5).
 */
export interface IdentidadPc {
  readonly dispositivoId: string;
  readonly par: CryptoKeyPair;
  readonly sucursal: SucursalDeLaPc;
  readonly tipo: TipoDispositivo;
}

/** Dónde vive la identidad de la PC. La implementación real es IndexedDB (ADR-016). */
export interface AlmacenIdentidad {
  leer(): Promise<IdentidadPc | null>;
  guardar(identidad: IdentidadPc): Promise<void>;
  borrar(): Promise<void>;
}

export const ALMACEN_IDENTIDAD = new InjectionToken<AlmacenIdentidad>('ALMACEN_IDENTIDAD', {
  providedIn: 'root',
  factory: () => new AlmacenIndexedDb(),
});

/** El navegador ofrece IndexedDB (algunos la apagan en ventanas privadas). */
export function indexedDbDisponible(): boolean {
  return typeof globalThis.indexedDB === 'object' && globalThis.indexedDB !== null;
}

const BASE = 'plataforma-pc';
const TIENDA = 'identidad';
const CLAVE = 'pc';

function pedir<T>(peticion: IDBRequest<T>): Promise<T> {
  return new Promise((resolver, rechazar) => {
    peticion.onsuccess = () => resolver(peticion.result);
    peticion.onerror = () => rechazar(peticion.error ?? new Error('indexeddb'));
  });
}

/**
 * IndexedDB: la ÚNICA excepción de almacenamiento del navegador (SPEC-SYN-001 §9; la herramienta
 * `herramientas/almacenamiento.mjs` la permite solo en este archivo). Guarda un único registro con
 * la identidad de la PC; la base se abre al usarla, nunca al arrancar.
 */
export class AlmacenIndexedDb implements AlmacenIdentidad {
  private abrir(): Promise<IDBDatabase> {
    return new Promise((resolver, rechazar) => {
      const peticion = indexedDB.open(BASE, 1);
      peticion.onupgradeneeded = () => peticion.result.createObjectStore(TIENDA);
      peticion.onsuccess = () => resolver(peticion.result);
      peticion.onerror = () => rechazar(peticion.error ?? new Error('indexeddb'));
      peticion.onblocked = () => rechazar(new Error('indexeddb-bloqueada'));
    });
  }

  private async operar<T>(
    modo: IDBTransactionMode,
    accion: (tienda: IDBObjectStore) => IDBRequest<T>,
  ): Promise<T> {
    const base = await this.abrir();
    try {
      const transaccion = base.transaction(TIENDA, modo);
      const terminada = new Promise<void>((resolver, rechazar) => {
        transaccion.oncomplete = () => resolver();
        transaccion.onerror = () => rechazar(transaccion.error ?? new Error('indexeddb'));
        transaccion.onabort = () => rechazar(transaccion.error ?? new Error('indexeddb'));
      });
      const resultado = await pedir(accion(transaccion.objectStore(TIENDA)));
      await terminada;
      return resultado;
    } finally {
      base.close();
    }
  }

  async leer(): Promise<IdentidadPc | null> {
    const valor = await this.operar('readonly', (t) => t.get(CLAVE));
    return (valor as IdentidadPc | undefined) ?? null;
  }

  async guardar(identidad: IdentidadPc): Promise<void> {
    await this.operar('readwrite', (t) => t.put(identidad, CLAVE));
  }

  async borrar(): Promise<void> {
    await this.operar('readwrite', (t) => t.delete(CLAVE));
  }
}
