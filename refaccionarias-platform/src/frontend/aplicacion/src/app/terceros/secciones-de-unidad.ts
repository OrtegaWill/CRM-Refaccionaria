import { InjectionToken } from '@angular/core';
import type { PermisoConcedido } from '@nucleo/sesion/sesion.tipos';
import type { SuperposicionServicio } from '@ui/superposicion/superposicion.servicio';

/** Lo mínimo de una unidad que necesita una sección agregada desde fuera. */
export interface UnidadResumen {
  readonly id: string;
  readonly identificador: string;
}

/**
 * Punto de extensión de la unidad del cliente (SPEC-AUT-001 §5.1, «Contratos en proceso»; duda 5). TER no conoce a quién
 * lo extiende: un módulo opcional agrega una sección (un botón en la fila) que solo aparece si ese módulo está habilitado
 * y la sesión tiene su permiso. TER no sabe qué hay detrás.
 */
export interface SeccionDeUnidad {
  readonly id: string;
  readonly etiqueta: string;
  /** ¿Se ofrece a esta sesión? Cubre la bandera del módulo y el permiso. */
  visible(permisos: readonly PermisoConcedido[]): boolean;
  abrir(unidad: UnidadResumen, superposicion: SuperposicionServicio): Promise<void>;
}

export const SECCIONES_DE_UNIDAD = new InjectionToken<readonly SeccionDeUnidad[]>(
  'SECCIONES_DE_UNIDAD',
);
