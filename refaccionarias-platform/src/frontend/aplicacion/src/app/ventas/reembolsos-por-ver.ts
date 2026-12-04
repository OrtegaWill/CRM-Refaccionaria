import { Injectable, effect, inject, signal, untracked } from '@angular/core';
import { SesionServicio } from '@nucleo';

/**
 * Reembolsos que el servidor confirmó, por consulta o por la respuesta del envío (IT-123 y IT-166, condición C7). Al
 * resolverse, la entrada sale del diario de dinero; sin esto, cerrar sin imprimir dejaba sin camino al comprobante. Vive
 * solo en memoria y solo durante la sesión (IT-012: nada nuevo en el almacenamiento del navegador): se pierde al cerrarla o
 * al recargar; bloquear o volver a autenticarse la conserva. Solo identificadores de documento y de pago, sin importes ni
 * datos del cliente. Desde aquí solo se consulta el comprobante: nunca se cobra ni se reembolsa.
 */
export interface ReembolsoPorVer {
  readonly documentoId: string;
  /** Los pagos de reembolso de la última operación confirmada del documento. */
  readonly pagoIds: readonly string[];
  /** Ya se abrió su comprobante: lo siguiente es copia. */
  readonly abierto: boolean;
}

/** Lo anotado por la sesión en curso: al cerrarla se vacía y cambia el número de sesión. */
@Injectable({ providedIn: 'root' })
class MemoriaDeReembolsos {
  readonly sesion = inject(SesionServicio);
  /** Señal: una respuesta que llega con el panel ya cerrado debe pintar el botón en el detalle. */
  readonly abiertos = signal<ReadonlyMap<string, ReembolsoPorVer>>(new Map());
  numeroDeSesion = 0;

  constructor() {
    effect(() => {
      if (this.sesion.conAcceso()) return;
      this.numeroDeSesion++;
      untracked(() => this.abiertos.set(new Map()));
    });
  }
}

/**
 * Una por componente (`providers`): queda atada a la sesión en la que nació, así que una respuesta que llega después de
 * cerrarla no se anota para la siguiente.
 */
@Injectable()
export class ReembolsosPorVer {
  private readonly memoria = inject(MemoriaDeReembolsos);
  private readonly sesionDeOrigen = this.memoria.numeroDeSesion;

  de(documentoId: string): ReembolsoPorVer | undefined {
    return this.memoria.abiertos().get(documentoId);
  }

  /** Un reembolso recién confirmado: su comprobante todavía no se ha abierto. */
  recordar(documentoId: string, pagoIds: readonly string[]): void {
    this.poner({ documentoId, pagoIds: [...pagoIds], abierto: false });
  }

  marcarAbierto(documentoId: string): void {
    const visto = untracked(this.memoria.abiertos).get(documentoId);
    if (visto) this.poner({ ...visto, abierto: true });
  }

  private poner(r: ReembolsoPorVer): void {
    const { memoria } = this;
    if (!untracked(memoria.sesion.conAcceso) || this.sesionDeOrigen !== memoria.numeroDeSesion)
      return;
    memoria.abiertos.update((m) => new Map(m).set(r.documentoId, r));
  }
}
