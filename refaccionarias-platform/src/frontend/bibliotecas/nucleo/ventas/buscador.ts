import { InjectionToken } from '@angular/core';
import type { ResultadoApi } from '../comun/llamar-api';

/**
 * Punto de extensión de la búsqueda de mostrador (IT-033; DEC-125). La venta no depende de la extensión de otros giros:
 * por omisión busca en el catálogo comercial. Si otro módulo está habilitado, la aplicación registra aquí su propio
 * buscador y la pantalla de venta no cambia. Esta biblioteca no nombra nada de ningún giro.
 */
export interface ResultadoDeMostrador {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  /** Solo informativos: el precio y la existencia que manda el servidor de la búsqueda; el cálculo es de `calcular`. */
  readonly existencia?: number;
  readonly precio?: number;
  /** Una nota corta del buscador (por ejemplo, una compatibilidad), ya redactada por quien lo registró. */
  readonly nota?: string;
}

export interface RespuestaDeMostrador {
  readonly datos: readonly ResultadoDeMostrador[];
  readonly total: number;
}

export interface BuscadorDeMostrador {
  buscar(q: string): Promise<ResultadoApi<RespuestaDeMostrador>>;
}

export const BUSCADOR_DE_MOSTRADOR = new InjectionToken<BuscadorDeMostrador>(
  'BUSCADOR_DE_MOSTRADOR',
);
