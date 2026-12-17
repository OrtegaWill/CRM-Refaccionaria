/**
 * Contrato de la administración de PCs desde el portal, fase F1 (IT-691, IT-692 e IT-694; SPEC-SYN-003 §6). Los nombres
 * se copian del contrato de la ficha IT-696, no se suponen (L4).
 */

/** Un elemento de `GET /sucursales/{id}/cajas`. */
export interface CajaDelPortal {
  readonly id: string;
  readonly clave: string;
  readonly nombre: string;
  readonly dispositivoId: string | null;
  readonly activa: boolean;
  readonly turnoAbierto: boolean;
}

/** `cajaId: null` quita la caja; omitirlo no es lo mismo (mutación 5). */
export interface CuerpoDeReasignar {
  readonly cajaId: string | null;
}

export interface CuerpoDeRenombrar {
  readonly nombre: string;
}

/** Largo del nombre de una PC: 1 a 100 caracteres (decide también el servidor). */
export const LARGO_MAXIMO_DE_NOMBRE_DE_PC = 100;
