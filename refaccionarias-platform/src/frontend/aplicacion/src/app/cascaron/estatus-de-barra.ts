import type { TonoInsignia } from '@ui';

/**
 * Un estatus de la barra superior (DEC-320 g): los componentes que pintan estatus dicen cuáles tienen, en su orden, para
 * que el cascarón muestre a lo más cinco en la barra y el resto en «Más». `detalle` es lo que se lee en «Más».
 */
export interface EstatusDeBarra {
  readonly clave: string;
  readonly texto: string;
  readonly tono: TonoInsignia;
  readonly detalle?: string;
}

/** Cuántos estatus caben en la barra; del sexto en adelante van en «Más» (DEC-320 g, Ortega 2026-12-24). */
export const ESTATUS_EN_BARRA = 5;
