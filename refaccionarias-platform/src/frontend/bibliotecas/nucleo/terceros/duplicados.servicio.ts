import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ENTORNO } from '../configuracion/entorno';
import { ResultadoApi, llamarApi } from '../comun/llamar-api';
import { MENSAJES_TER } from './terceros.mensajes';
import type { Coincidencia } from './terceros.tipos';

/** Un segmento de la ruta: se codifica para que un id raro no cambie la ruta. */
const seg = encodeURIComponent;

/**
 * Posibles duplicados de una ficha ya creada (IT-637; SPEC-TER-001 §5, DEC-115 punto 2). Una sola
 * consulta `GET /ter/terceros/{id}/duplicados`: no escribe, no lleva `Idempotency-Key` y nunca manda
 * empresa ni sucursal (salen de la sesión). Vive aparte de `TercerosServicio` a propósito.
 */
@Injectable({ providedIn: 'root' })
export class DuplicadosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  listar(terceroId: string): Promise<ResultadoApi<{ coincidencias: Coincidencia[] }>> {
    return llamarApi(
      this.http.get<{ coincidencias: Coincidencia[] }>(
        `${this.entorno.urlApi}/ter/terceros/${seg(terceroId)}/duplicados`,
      ),
      MENSAJES_TER,
    );
  }
}
