import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Resultado } from '../administracion/administracion.servicio';
import type { Pagina } from '../administracion/administracion.tipos';
import { ENTORNO } from '../configuracion/entorno';
import { llamar } from '../control/llamar';
import { CABECERA_IDEMPOTENCIA } from '../idempotencia/idempotencia';
import { CREDENCIALES_DE_TERCERO } from '../sesion/credenciales-de-tercero';
import type { Autorizacion, CuerpoDeResolucion, EstadoAutorizacion } from './autorizacion.tipos';

export interface ConsultaDeAutorizaciones {
  /** Sin estado (`null`), todas las que la persona puede ver (diseño 2026-12: «Todos»). */
  readonly estado: EstadoAutorizacion | null;
  readonly pagina: number;
  readonly tamano: number;
}

/**
 * Cliente de `/core/autorizaciones` (SPEC-CORE-002 §5.1, IT-020). La lista trae solo lo que la
 * persona puede resolver. Aprobar y rechazar aceptan `credenciales` de otra persona: se verifican en
 * el servidor sin abrir sesión y no se guardan aquí ni en ningún otro lugar. Cada escritura lleva su
 * `Idempotency-Key`.
 */
@Injectable({ providedIn: 'root' })
export class AutorizacionesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/core/autorizaciones`;
  }

  listar(consulta: ConsultaDeAutorizaciones): Promise<Resultado<Pagina<Autorizacion>>> {
    const params = (
      consulta.estado ? new HttpParams().set('estado', consulta.estado) : new HttpParams()
    )
      .set('pagina', consulta.pagina)
      .set('tamano', consulta.tamano);
    return llamar(this.http.get<Pagina<Autorizacion>>(this.base, { params }));
  }

  obtener(id: string): Promise<Resultado<Autorizacion>> {
    return llamar(this.http.get<Autorizacion>(`${this.base}/${id}`));
  }

  aprobar(
    id: string,
    cuerpo: CuerpoDeResolucion,
    claveIdempotencia: string,
  ): Promise<Resultado<Autorizacion>> {
    return this.resolver(id, 'aprobar', cuerpo, claveIdempotencia);
  }

  rechazar(
    id: string,
    cuerpo: CuerpoDeResolucion,
    claveIdempotencia: string,
  ): Promise<Resultado<Autorizacion>> {
    return this.resolver(id, 'rechazar', cuerpo, claveIdempotencia);
  }

  private resolver(
    id: string,
    accion: 'aprobar' | 'rechazar',
    cuerpo: CuerpoDeResolucion,
    claveIdempotencia: string,
  ): Promise<Resultado<Autorizacion>> {
    // Con credenciales de otra persona, un 401 es contraseña mala, no sesión vencida: la sesión del
    // solicitante no se toca (DEC-085: el fallo cuenta para el bloqueo de la cuenta del autorizador).
    const contexto = cuerpo.credenciales
      ? new HttpContext().set(CREDENCIALES_DE_TERCERO, true)
      : undefined;
    return llamar(
      this.http.post<Autorizacion>(`${this.base}/${id}/${accion}`, cuerpo, {
        headers: { [CABECERA_IDEMPOTENCIA]: claveIdempotencia },
        context: contexto,
      }),
    );
  }
}
