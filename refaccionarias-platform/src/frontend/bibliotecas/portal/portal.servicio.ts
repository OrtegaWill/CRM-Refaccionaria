import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { codigoDelError } from './portal.interceptor';
import {
  CODIGO_ACCESO_ESPERA,
  CODIGO_CONTRASENA_NO_CUMPLE,
  CODIGO_SESION_REQUERIDA,
  MENSAJES_PORTAL,
  MENSAJES_REGLA_CONTRASENA,
  MENSAJE_NOMBRE,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
  mensajeDeEspera,
} from './portal.mensajes';
import type {
  CodigoDeSegundoFactor,
  EntradaAlPortal,
  ErrorDelPortal,
  InvitacionAceptada,
  ResultadoDelPortal,
  SesionAbierta,
  SesionActualDelPortal,
} from './portal.tipos';
import { SesionDelPortal, URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Peticiones de acceso del portal (SPEC-SYN-003 §6): una por método, nunca lanza. Entrar, el segundo factor y aceptar
 * una invitación no se envían mientras dure la espera de un 429 (`Retry-After`).
 */
@Injectable({ providedIn: 'root' })
export class PortalServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);
  private readonly sesion = inject(SesionDelPortal);

  aceptarInvitacion(
    codigo: string,
    nombre: string,
    contrasena: string,
  ): Promise<ResultadoDelPortal<InvitacionAceptada>> {
    return this.conEspera(() =>
      this.http.post<InvitacionAceptada>(`${this.base}/invitaciones/aceptar`, {
        codigo,
        nombre,
        contrasena,
      }),
    );
  }

  async entrar(correo: string, contrasena: string): Promise<ResultadoDelPortal<EntradaAlPortal>> {
    const r = await this.conEspera(() =>
      this.http.post<EntradaAlPortal>(`${this.base}/sesiones`, { correo, contrasena }),
    );
    if (r.ok) this.sesion.entro(r.valor.marca);
    return r;
  }

  /** Pasa o repite el segundo factor. Si había una acción esperando la confirmación, se reintenta. */
  async segundoFactor(codigo: CodigoDeSegundoFactor): Promise<ResultadoDelPortal<EntradaAlPortal>> {
    const r = await this.conEspera(() =>
      this.http.post<EntradaAlPortal>(`${this.base}/sesiones/segundo-factor`, codigo),
    );
    if (r.ok) this.sesion.completo(r.valor.marca);
    return r;
  }

  /**
   * Al arrancar, antes de la primera navegación (IT-645): recupera de la cookie la marca y el nivel. No rota la
   * sesión, así que no invalida la marca de otras pestañas. Sin sesión (o sin red) la pestaña queda «fuera», sin aviso.
   */
  async restaurar(): Promise<void> {
    const r = await this.llamar(
      this.http.get<SesionActualDelPortal>(`${this.base}/sesiones/actual`),
    );
    const valido =
      r.ok &&
      typeof r.valor?.marca === 'string' &&
      (r.valor.nivel === 'contrasena' || r.valor.nivel === 'completa');
    this.sesion.restaurar(valido ? r.valor : null);
  }

  /** Cierra la sesión actual. En memoria se olvida todo aunque la sesión ya no existiera en el servidor. */
  async salir(): Promise<ResultadoDelPortal<null>> {
    const r = await this.llamar(this.http.delete<null>(`${this.base}/sesiones/actual`));
    if (r.ok || r.error.codigo === CODIGO_SESION_REQUERIDA) this.sesion.perder('salio');
    return r;
  }

  async misSesiones(): Promise<ResultadoDelPortal<readonly SesionAbierta[]>> {
    const r = await this.llamar(
      this.http.get<{ elementos: SesionAbierta[] }>(`${this.base}/yo/sesiones`),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  cerrarSesion(id: string): Promise<ResultadoDelPortal<null>> {
    return this.llamar(
      this.http.delete<null>(`${this.base}/yo/sesiones/${encodeURIComponent(id)}`),
    );
  }

  /** Genera códigos de recuperación nuevos (los anteriores dejan de servir). Se muestran una sola vez. */
  async codigosNuevos(): Promise<ResultadoDelPortal<readonly string[]>> {
    const r = await this.llamar(
      this.http.post<{ codigos: string[] }>(`${this.base}/yo/codigos-recuperacion`, {}),
    );
    return r.ok ? { ok: true, valor: r.valor.codigos } : r;
  }

  private conEspera<T>(peticion: () => Observable<T>): Promise<ResultadoDelPortal<T>> {
    const segundos = this.sesion.segundosDeEspera();
    if (segundos > 0)
      return Promise.resolve({
        ok: false,
        error: { estado: 429, codigo: CODIGO_ACCESO_ESPERA, mensaje: mensajeDeEspera(segundos) },
      });
    return this.llamar(peticion());
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: this.traducir(e) };
    }
  }

  private traducir(e: unknown): ErrorDelPortal {
    if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
    if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
    const codigo = codigoDelError(e);
    if (e.status === 429)
      return {
        estado: 429,
        codigo,
        mensaje: mensajeDeEspera(Math.max(1, this.sesion.segundosDeEspera())),
      };
    if (codigo === CODIGO_CONTRASENA_NO_CUMPLE) return camposDePolitica(e, codigo);
    return {
      estado: e.status,
      codigo,
      mensaje: (codigo && MENSAJES_PORTAL[codigo]) || MENSAJE_SERVIDOR,
    };
  }
}

/** D4: la política la valida el servidor; cada regla de su detalle va a su campo. */
function camposDePolitica(e: HttpErrorResponse, codigo: string): ErrorDelPortal {
  const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
  const campos: Record<string, string> = {};
  const servidor = typeof cuerpo?.mensaje === 'string' ? cuerpo.mensaje : '';
  if (Array.isArray(cuerpo?.detalle))
    for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[]) {
      if (typeof d.campo !== 'string' || campos[d.campo]) continue;
      const regla = typeof d.mensaje === 'string' ? d.mensaje : '';
      campos[d.campo] =
        d.campo === 'nombre' ? MENSAJE_NOMBRE : (MENSAJES_REGLA_CONTRASENA[regla] ?? servidor);
    }
  return {
    estado: e.status,
    codigo,
    mensaje: MENSAJES_PORTAL[codigo] ?? servidor,
    campos,
  };
}
