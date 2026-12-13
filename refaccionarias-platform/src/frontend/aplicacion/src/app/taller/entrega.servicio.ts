import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, conClave, llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_ENTREGA } from './entrega.mensajes';
import type {
  EntregaPrevia,
  Entregada,
  Entregar,
  PasadoACredito,
  PasarACredito,
} from './entrega.tipos';

export const ENTIDAD_FIRMA_ENTREGA = 'tal_orden_firma_entrega';
/** Fotografías de la entrega: opcionales, `POST …/entregar` no las pide (IT-573). */
export const ENTIDAD_FOTOS_ENTREGA = 'tal_orden_entrega';

/** Pasar a crédito y entregar (SPEC-TAL-004 §5.1 y §6.1 puntos 7 y 8). Las escrituras llevan `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class EntregaServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private url(ordenId: string): string {
    return `${this.entorno.urlApi}/tal/ordenes/${encodeURIComponent(ordenId)}`;
  }

  previa(ordenId: string): Promise<ResultadoApi<EntregaPrevia>> {
    return llamarApi(
      this.http.get<EntregaPrevia>(`${this.url(ordenId)}/entrega`),
      MENSAJES_ENTREGA,
    );
  }

  pasarACredito(
    ordenId: string,
    cuerpo: PasarACredito,
    clave: string,
  ): Promise<ResultadoApi<PasadoACredito>> {
    return llamarApi(
      this.http.post<PasadoACredito>(
        `${this.url(ordenId)}/pasar-a-credito`,
        cuerpo,
        conClave(clave),
      ),
      MENSAJES_ENTREGA,
    );
  }

  entregar(ordenId: string, cuerpo: Entregar, clave: string): Promise<ResultadoApi<Entregada>> {
    return llamarApi(
      this.http.post<Entregada>(`${this.url(ordenId)}/entregar`, cuerpo, conClave(clave)),
      MENSAJES_ENTREGA,
    );
  }
}
