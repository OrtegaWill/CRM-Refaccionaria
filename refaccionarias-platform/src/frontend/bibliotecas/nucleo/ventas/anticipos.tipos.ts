import type { PagoPeticion, PagoRegistrado } from '../pos/pos.tipos';
import type { ReembolsoPeticion } from './devoluciones.tipos';

/** Contrato de anticipos (SPEC-VEN-003 §5.1, «Anticipos»; DEC-188). */
export type EstadoDeAnticipo = 'vigente' | 'aplicado' | 'devuelto';

export interface Anticipo {
  readonly id: string;
  readonly folio: string;
  readonly cliente: { readonly id: string; readonly nombre: string };
  readonly origen?: { readonly tipo: string; readonly id: string } | null;
  readonly importe: number;
  readonly aplicado: number;
  readonly devuelto: number;
  readonly saldo: number;
  readonly estado: EstadoDeAnticipo;
  readonly moneda: string;
  readonly version: number;
  readonly creadoEn: string;
}

export interface MovimientoDeAnticipo {
  readonly aplicacionId: string;
  readonly tipo: 'aplicacion' | 'devolucion';
  readonly documentoId?: string | null;
  readonly importe: number;
  readonly compensaAId?: string | null;
  readonly reembolsado: number;
  readonly creadoEn: string;
}

export interface AnticipoConMovimientos extends Anticipo {
  readonly aplicaciones: readonly MovimientoDeAnticipo[];
}

export interface ConsultaDeAnticipos {
  readonly pagina: number;
  readonly tamano: number;
  readonly clienteId?: string;
  readonly conSaldo?: boolean;
  readonly folio?: string;
}

/** `POST /pos/cobros` con `documentoTipo: "ven.anticipo"`. El cambio es la suma de los pagos menos `anticipo.importe`. */
export interface RecibirAnticipoPeticion {
  readonly documentoTipo: 'ven.anticipo';
  readonly documentoId: string;
  readonly pagos: readonly PagoPeticion[];
  readonly anticipo: {
    readonly importe: number;
    readonly clienteId: string;
    /** Opacos y juntos: hoy solo `tal.orden` (SPEC-TAL-004 §6.1, T6). */
    readonly origenTipo?: string;
    readonly origenId?: string;
    readonly observaciones?: string;
  };
}

export interface AnticipoRecibido {
  readonly documentoTipo: string;
  readonly documentoId: string;
  readonly folio: string;
  readonly aplicado: number;
  readonly cambio: number;
  readonly pagos: readonly PagoRegistrado[];
  readonly turnoId: string;
  readonly anticipo: {
    readonly id: string;
    readonly folio: string;
    readonly importe: number;
    readonly saldo: number;
  };
}

/** `POST /ven/anticipos/{id}/devolver`: sin dinero de caja, a saldo a favor. */
export interface DevolverAnticipoPeticion {
  readonly devolucionId: string;
  readonly importe: number;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly version: number;
}

export interface AnticipoDevuelto {
  readonly anticipoId: string;
  readonly devolucionId: string;
  readonly folio: string;
  readonly importe: number;
  readonly reembolsado: number;
  readonly saldoFavorGenerado: number;
  readonly saldo: number;
  readonly estado: EstadoDeAnticipo;
  readonly version: number;
}

/** `POST /pos/reembolsos` con `tipo: "anticipo"`: lo devuelto es la suma de los reembolsos. */
export interface ReembolsarAnticipoPeticion {
  readonly tipo: 'anticipo';
  readonly operacionId: string;
  readonly anticipoId: string;
  readonly motivoId: string;
  readonly observaciones?: string;
  readonly version: number;
  readonly reembolsos: readonly ReembolsoPeticion[];
}

export interface ReembolsoDeAnticipo {
  readonly tipo: 'anticipo';
  readonly operacionId: string;
  readonly folio: string;
  readonly importeAReembolsar: number;
  readonly resultado: AnticipoDevuelto;
}

/** `POST /ven/anticipos/{id}/aplicar`: no pasa por caja. `version` es la del anticipo. */
export interface AplicarAnticipoPeticion {
  readonly aplicacionId: string;
  readonly documentoId: string;
  readonly importe: number;
  readonly version: number;
}

export interface AnticipoAplicado {
  readonly anticipoId: string;
  readonly documentoId: string;
  readonly aplicado: number;
  readonly saldoAnticipo: number;
  readonly saldoPorPagar: number;
  readonly pagado: boolean;
  readonly version: number;
}
