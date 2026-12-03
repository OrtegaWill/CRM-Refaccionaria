import { esMayor, esMenor, restar, sumar } from '@nucleo/comun/decimal';
import type { PagoReembolsable, ReembolsoPeticion } from '@nucleo/ventas';

/** Un renglón de reembolso tal como se le muestra a la persona, con lo que hace falta para armar el envío. */
export interface RenglonDeReembolso {
  /** Identificador del pago negativo, generado por la terminal. */
  readonly pagoId: string;
  readonly compensaAPagoId: string;
  readonly formaPagoId: string;
  readonly descripcion: string;
  readonly importe: number;
}

export interface PlanDeReembolso {
  readonly renglones: readonly RenglonDeReembolso[];
  /** Lo que no se pudo cubrir con lo reembolsable de los pagos: con algo aquí no se envía. */
  readonly faltante: number;
}

/**
 * Reparte lo que el servidor dijo que hay que devolver en caja (`desglose.aResolver`) entre los pagos del documento, **en el
 * orden en que se cobraron y cada uno hasta lo reembolsable** (SPEC-VEN-003 N6; misma forma de pago, nunca más de lo pagado).
 * El importe total no se calcula aquí: es el del servidor; esto solo lo asigna a pagos. Un pago sin nada reembolsable se salta.
 */
export function repartirReembolso(
  pagos: readonly PagoReembolsable[],
  aResolver: number,
  nuevoId: () => string,
): PlanDeReembolso {
  let falta = aResolver;
  const renglones: RenglonDeReembolso[] = [];
  for (const p of pagos) {
    if (!esMayor(falta, 0)) break;
    if (!esMayor(p.reembolsable, 0)) continue;
    const importe = esMenor(p.reembolsable, falta) ? p.reembolsable : falta;
    renglones.push(a(p, importe, nuevoId));
    falta = restar(falta, importe);
  }
  return { renglones, faltante: esMayor(falta, 0) ? falta : 0 };
}

/** Una cancelación reembolsa **todos** los pagos del documento, cada uno hasta su `reembolsable`. */
export function reembolsarTodo(
  pagos: readonly PagoReembolsable[],
  nuevoId: () => string,
): PlanDeReembolso {
  const renglones = pagos
    .filter((p) => esMayor(p.reembolsable, 0))
    .map((p) => a(p, p.reembolsable, nuevoId));
  return { renglones, faltante: 0 };
}

export const totalDeReembolso = (r: readonly RenglonDeReembolso[]): number =>
  r.reduce((s, x) => sumar(s, x.importe), 0);

function a(p: PagoReembolsable, importe: number, nuevoId: () => string): RenglonDeReembolso {
  return {
    pagoId: nuevoId(),
    compensaAPagoId: p.pagoId,
    formaPagoId: p.formaPagoId,
    descripcion: p.descripcion,
    importe,
  };
}

/** El cuerpo `reembolsos` del servidor: la referencia va solo en las formas que la piden y solo si se escribió. */
export function aPeticion(
  renglones: readonly RenglonDeReembolso[],
  referencias: Readonly<Record<string, string>>,
): readonly ReembolsoPeticion[] {
  return renglones.map((r) => {
    const ref = (referencias[r.pagoId] ?? '').trim();
    return {
      pagoId: r.pagoId,
      compensaAPagoId: r.compensaAPagoId,
      formaPagoId: r.formaPagoId,
      importe: r.importe,
      ...(ref ? { referencia: ref } : {}),
    };
  });
}
