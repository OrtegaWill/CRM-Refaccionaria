import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_ENTREGA } from './entrega.mensajes';
import type { PaginaDeGarantias } from './garantias.tipos';

export const TAMANO_DE_GARANTIAS = 100;

/** Garantías de una unidad y comprobante de entrega (SPEC-TAL-004 §6.1 puntos 8 y 10). Solo lectura. */
@Injectable({ providedIn: 'root' })
export class GarantiasServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  activas(unidadId: string): Promise<ResultadoApi<PaginaDeGarantias>> {
    return llamarApi(
      this.http.get<PaginaDeGarantias>(`${this.entorno.urlApi}/tal/garantias`, {
        params: { unidadId, activas: true, pagina: 1, tamano: TAMANO_DE_GARANTIAS },
      }),
      MENSAJES_ENTREGA,
    );
  }

  comprobante(ordenId: string): Promise<ResultadoApi<Blob>> {
    return llamarApi(
      this.http.get(
        `${this.entorno.urlApi}/tal/ordenes/${encodeURIComponent(ordenId)}/entrega/pdf`,
        { responseType: 'blob' },
      ),
      MENSAJES_ENTREGA,
    );
  }
}
