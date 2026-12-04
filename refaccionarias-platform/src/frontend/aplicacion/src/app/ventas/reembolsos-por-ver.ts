import { Injectable, signal, untracked } from '@angular/core';

/**
 * Reembolsos que el servidor confirmó, por consulta o por la respuesta del envío (IT-123 y IT-166, condición C7). Al
 * resolverse, la entrada sale del diario de dinero; sin esto, cerrar sin imprimir dejaba sin camino al comprobante. Vive
 * solo en la memoria de la sesión (IT-012: nada nuevo en el almacenamiento del navegador): se pierde al recargar. Solo
 * identificadores de documento, sin importes ni datos del cliente. Desde aquí solo se consulta el comprobante: nunca se
 * cobra ni se reembolsa.
 */
export interface ReembolsoPorVer {
  readonly documentoId: string;
  /** Ya se abrió su comprobante: lo siguiente es copia. */
  readonly abierto: boolean;
}

@Injectable({ providedIn: 'root' })
export class ReembolsosPorVer {
  /** Señal: una respuesta que llega con el panel ya cerrado debe pintar el botón en el detalle. */
  private readonly abiertos = signal<ReadonlyMap<string, boolean>>(new Map());

  de(documentoId: string): ReembolsoPorVer | undefined {
    const abierto = this.abiertos().get(documentoId);
    return abierto === undefined ? undefined : { documentoId, abierto };
  }

  /** Un reembolso recién confirmado: su comprobante todavía no se ha abierto. */
  recordar(documentoId: string): void {
    this.poner(documentoId, false);
  }

  marcarAbierto(documentoId: string): void {
    if (untracked(this.abiertos).has(documentoId)) this.poner(documentoId, true);
  }

  private poner(documentoId: string, abierto: boolean): void {
    this.abiertos.update((m) => new Map(m).set(documentoId, abierto));
  }
}
