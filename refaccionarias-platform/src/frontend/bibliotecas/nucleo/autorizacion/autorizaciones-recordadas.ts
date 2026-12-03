import { Injectable, inject } from '@angular/core';
import { SesionServicio } from '../sesion/sesion.servicio';

/** Cuántas autorizaciones se recuerdan a la vez: la más vieja sale primero (memoria acotada). */
export const MAXIMO_DE_RECORDADAS = 20;

interface Recordada {
  readonly autorizacionId: string;
  readonly metodo: string;
  readonly url: string;
  readonly usuario: string | null;
}

/**
 * Autorizaciones ya concedidas, por `Idempotency-Key` (IT-052). Si la respuesta del reenvío autorizado se pierde, la pantalla repite
 * la operación con el cuerpo original y la misma clave: sin `autorizacionId` el servidor vería otros datos (409). Solo viven en memoria,
 * solo valen para la misma operación (método y ruta) y para la persona que la pidió: al cerrar sesión o entrar otra persona, se olvidan.
 */
@Injectable({ providedIn: 'root' })
export class AutorizacionesRecordadas {
  private readonly sesion = inject(SesionServicio);
  private readonly porClave = new Map<string, Recordada>();

  recordar(clave: string, metodo: string, url: string, autorizacionId: string): void {
    this.porClave.delete(clave);
    this.porClave.set(clave, { autorizacionId, metodo, url, usuario: this.sesion.usuario() });
    while (this.porClave.size > MAXIMO_DE_RECORDADAS) {
      const masVieja = this.porClave.keys().next().value;
      if (masVieja === undefined) break;
      this.porClave.delete(masVieja);
    }
  }

  /** La autorización de esa clave, si es de la misma operación y de la persona con sesión; si no, nada. */
  de(clave: string, metodo: string, url: string): string | undefined {
    const usuario = this.sesion.usuario();
    // Sin sesión o con otra persona: nada de lo recordado le sirve ni debe quedar guardado.
    for (const [k, r] of this.porClave)
      if (r.usuario !== usuario || usuario === null) this.porClave.delete(k);
    const r = this.porClave.get(clave);
    return r && r.metodo === metodo && r.url === url ? r.autorizacionId : undefined;
  }

  olvidar(clave: string): void {
    this.porClave.delete(clave);
  }

  get cantidad(): number {
    return this.porClave.size;
  }
}
