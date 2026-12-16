import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type {
  CierrePedido,
  CredencialCambiada,
  CredencialDeEmergencia,
  DetalleDeEmergencia,
  EmergenciaAbierta,
  EstadoDeEmergencia,
} from './emergencia.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_EMERGENCIA,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJES_REGLA_CONTRASENA,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Emergencias del portal (propuesta de enmienda a SPEC-SYN-005 §5 bis; IT-679c): una petición por método, nunca lanza.
 * La sucursal y la emergencia van solo en la ruta; la empresa y el alcance salen de la sesión del servidor. Abrir, pedir
 * cierre y dar de alta una credencial piden repetir el segundo factor: lo resuelve el interceptor (si se cancela llega el
 * 403 `portal.sesion.confirmar`). La baja no lo pide. Estas rutas no leen `Idempotency-Key`: no se manda.
 */
@Injectable({ providedIn: 'root' })
export class EmergenciaServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  async lista(): Promise<ResultadoDelPortal<readonly EstadoDeEmergencia[]>> {
    const r = await this.llamar(
      this.http.get<{ elementos: EstadoDeEmergencia[] }>(`${this.base}/emergencias`),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  detalle(emergenciaId: string): Promise<ResultadoDelPortal<DetalleDeEmergencia>> {
    return this.llamar(
      this.http.get<DetalleDeEmergencia>(
        `${this.base}/emergencias/${encodeURIComponent(emergenciaId)}`,
      ),
    );
  }

  /** 201: la emergencia quedó abierta y la orden de suspender la venta, pendiente. */
  abrir(sucursalId: string, motivo: string): Promise<ResultadoDelPortal<EmergenciaAbierta>> {
    return this.llamar(
      this.http.post<EmergenciaAbierta>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/emergencia`,
        { motivo },
      ),
    );
  }

  /** 202: la emergencia pasa a conciliación. Sin motivo, el cuerpo va vacío. */
  pedirCierre(emergenciaId: string, motivo: string): Promise<ResultadoDelPortal<CierrePedido>> {
    return this.llamar(
      this.http.post<CierrePedido>(
        `${this.base}/emergencias/${encodeURIComponent(emergenciaId)}/cerrar`,
        motivo ? { motivo } : {},
      ),
    );
  }

  async credenciales(
    sucursalId: string,
  ): Promise<ResultadoDelPortal<readonly CredencialDeEmergencia[]>> {
    const r = await this.llamar(
      this.http.get<{ elementos: CredencialDeEmergencia[] }>(this.rutaDeCredenciales(sucursalId)),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  /** La contraseña solo viaja en esta petición: no se guarda ni se devuelve. */
  darDeAlta(
    sucursalId: string,
    usuarioId: string,
    contrasena: string,
  ): Promise<ResultadoDelPortal<CredencialCambiada>> {
    return this.llamar(
      this.http.put<CredencialCambiada>(
        `${this.rutaDeCredenciales(sucursalId)}/${encodeURIComponent(usuarioId)}`,
        { contrasena },
      ),
    );
  }

  darDeBaja(
    sucursalId: string,
    usuarioId: string,
  ): Promise<ResultadoDelPortal<CredencialCambiada>> {
    return this.llamar(
      this.http.delete<CredencialCambiada>(
        `${this.rutaDeCredenciales(sucursalId)}/${encodeURIComponent(usuarioId)}`,
      ),
    );
  }

  private rutaDeCredenciales(sucursalId: string): string {
    return `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/credenciales-emergencia`;
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

/** La regla `contiene-correo` se aplica aquí al nombre de acceso del usuario de la credencial, no al tuyo. */
function reglaDeContrasena(regla: string): string {
  if (regla === 'contiene-correo')
    return 'La contraseña no puede contener el nombre de acceso del usuario.';
  return MENSAJES_REGLA_CONTRASENA[regla] ?? regla;
}

/** Texto del código conocido o del servidor; los campos del 422 van a su campo (la regla de contraseña, traducida). */
function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const conocido = codigo
    ? (MENSAJES_EMERGENCIA[codigo] ?? MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
    : undefined;
  const campos: Record<string, string> = {};
  if (Array.isArray(cuerpo?.detalle))
    for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
      if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
        campos[d.campo] = d.campo === 'contrasena' ? reglaDeContrasena(d.mensaje) : d.mensaje;
  return {
    estado: e.status,
    codigo,
    mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
    ...(Object.keys(campos).length ? { campos } : {}),
  };
}
