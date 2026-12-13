import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, conClave, llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_CALIDAD } from './calidad.mensajes';
import type { ControlDeCalidad, ControlRegistrado, RondaDeCalidad } from './calidad.tipos';

/** Control de calidad de la orden (SPEC-TAL-004 §6.1 punto 4). La escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class CalidadServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private url(ordenId: string): string {
    return `${this.entorno.urlApi}/tal/ordenes/${encodeURIComponent(ordenId)}/calidad`;
  }

  rondas(
    ordenId: string,
  ): Promise<ResultadoApi<{ readonly elementos: readonly RondaDeCalidad[] }>> {
    return llamarApi(
      this.http.get<{ elementos: RondaDeCalidad[] }>(this.url(ordenId)),
      MENSAJES_CALIDAD,
    );
  }

  registrar(
    ordenId: string,
    cuerpo: ControlDeCalidad,
    clave: string,
  ): Promise<ResultadoApi<ControlRegistrado>> {
    return llamarApi(
      this.http.post<ControlRegistrado>(this.url(ordenId), cuerpo, conClave(clave)),
      MENSAJES_CALIDAD,
    );
  }
}
