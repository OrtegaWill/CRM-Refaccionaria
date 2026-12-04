import { Injectable } from '@angular/core';

/**
 * Reembolsos que una consulta confirmó (IT-123, condición C7). Al resolverse, la entrada sale del diario de dinero; sin
 * esto, cerrar sin imprimir dejaba sin camino al comprobante. Vive solo en la memoria de la sesión (IT-012: nada nuevo en
 * el almacenamiento del navegador): se pierde al recargar. Solo identificadores de documento, sin importes ni datos del
 * cliente. Desde aquí solo se consulta el comprobante: nunca se cobra ni se reembolsa.
 */
export interface ReembolsoPorVer {
  readonly documentoId: string;
  /** Ya se abrió su comprobante: lo siguiente es copia. */
  readonly abierto: boolean;
}

@Injectable({ providedIn: 'root' })
export class ReembolsosPorVer {
  private readonly abiertos = new Map<string, boolean>();

  de(documentoId: string): ReembolsoPorVer | undefined {
    const abierto = this.abiertos.get(documentoId);
    return abierto === undefined ? undefined : { documentoId, abierto };
  }

  /** Un reembolso recién confirmado: su comprobante todavía no se ha abierto. */
  recordar(documentoId: string): void {
    this.abiertos.set(documentoId, false);
  }

  marcarAbierto(documentoId: string): void {
    if (this.abiertos.has(documentoId)) this.abiertos.set(documentoId, true);
  }
}
