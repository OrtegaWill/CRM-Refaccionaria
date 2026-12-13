import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, conClave, llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_CIERRE } from './cierre.mensajes';
import type {
  CerrarOrden,
  CobroComplementario,
  ComplementarioGenerado,
  CondicionesDeCierre,
  OrdenCerrada,
} from './cierre.tipos';

/** Cierre técnico y cobro complementario (SPEC-TAL-004 §6.1 puntos 5 y 6). Las escrituras llevan `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class CierreServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private url(ordenId: string): string {
    return `${this.entorno.urlApi}/tal/ordenes/${encodeURIComponent(ordenId)}`;
  }

  condiciones(ordenId: string): Promise<ResultadoApi<CondicionesDeCierre>> {
    return llamarApi(
      this.http.get<CondicionesDeCierre>(`${this.url(ordenId)}/condiciones-cierre`),
      MENSAJES_CIERRE,
    );
  }

  cerrar(ordenId: string, cuerpo: CerrarOrden, clave: string): Promise<ResultadoApi<OrdenCerrada>> {
    return llamarApi(
      this.http.post<OrdenCerrada>(`${this.url(ordenId)}/cerrar`, cuerpo, conClave(clave)),
      MENSAJES_CIERRE,
    );
  }

  complementario(
    ordenId: string,
    cuerpo: CobroComplementario,
    clave: string,
  ): Promise<ResultadoApi<ComplementarioGenerado>> {
    return llamarApi(
      this.http.post<ComplementarioGenerado>(
        `${this.url(ordenId)}/cobro-complementario`,
        cuerpo,
        conClave(clave),
      ),
      MENSAJES_CIERRE,
    );
  }
}
