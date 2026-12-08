import { InjectionToken } from '@angular/core';
import type { EnlaceDeAviso } from '@nucleo/avisos';

/** Tipo de enlace (opaco para CORE) → ruta de la pantalla de origen. Lo agrega cada módulo emisor al publicar. */
export type MapaDeEnlaces = Readonly<Record<string, (id: string) => string>>;

/**
 * Hoy vacío: ningún módulo publica avisos todavía y el tipo de enlace lo fija su especificación (SPEC-CRM-002 §6.7).
 * Un tipo que no está aquí se muestra como aviso sin enlace (SPEC-CORE-003 §6.3); nunca se inventa una ruta.
 */
export const RUTAS_DE_ENLACE = new InjectionToken<MapaDeEnlaces>('RUTAS_DE_ENLACE_DE_AVISOS', {
  providedIn: 'root',
  factory: () => ({}),
});

export function rutaDeEnlace(enlace: EnlaceDeAviso | null, mapa: MapaDeEnlaces): string | null {
  if (!enlace || !Object.hasOwn(mapa, enlace.tipo)) return null;
  return mapa[enlace.tipo](enlace.id);
}
