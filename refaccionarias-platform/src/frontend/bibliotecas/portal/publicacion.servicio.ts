import { HttpClient, HttpErrorResponse, HttpParams, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { codigoDelError } from './portal.interceptor';
import { MENSAJES_PORTAL, MENSAJE_SERVIDOR, MENSAJE_SIN_RED } from './portal.mensajes';
import {
  MENSAJES_PUBLICACION,
  type DetalleDePublicacion,
  type ErrorDePublicacion,
  type PeticionDePublicar,
  type PeticionDeRestaurar,
  type ResultadoDePublicacion,
  type ResultadoDePublicar,
} from './publicacion.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';
import type { VersionDelPortal } from './versiones.tipos';

/**
 * Publicar y restaurar versiones (IT-707; rutas de IT-701). Una petición por método, nunca lanza ni reintenta: el 403
 * `portal.sesion.confirmar` lo resuelve el interceptor y, si se cancela, llega aquí como error. Sin `Idempotency-Key`
 * (estas rutas no la leen); la repetición la detecta el servidor por la huella y responde 200.
 */
@Injectable({ providedIn: 'root' })
export class PublicacionServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  publicar(
    empresaId: string,
    peticion: PeticionDePublicar,
  ): Promise<ResultadoDePublicacion<ResultadoDePublicar>> {
    const cuerpo: PeticionDePublicar = {
      ambito: peticion.ambito,
      nota: peticion.nota,
      huellaDelBorrador: peticion.huellaDelBorrador,
    };
    return this.llamar(
      this.http.post<VersionDelPortal>(`${this.base}/versiones`, cuerpo, {
        params: new HttpParams().set('empresaId', empresaId),
        observe: 'response',
      }),
    );
  }

  restaurar(
    numero: number,
    empresaId: string,
    ambito: string,
    peticion: PeticionDeRestaurar,
  ): Promise<ResultadoDePublicacion<ResultadoDePublicar>> {
    const cuerpo: PeticionDeRestaurar = { nota: peticion.nota };
    return this.llamar(
      this.http.post<VersionDelPortal>(
        `${this.base}/versiones/${encodeURIComponent(String(numero))}/restaurar`,
        cuerpo,
        {
          params: new HttpParams().set('empresaId', empresaId).set('ambito', ambito),
          observe: 'response',
        },
      ),
    );
  }

  private async llamar(
    peticion: Observable<HttpResponse<VersionDelPortal>>,
  ): Promise<ResultadoDePublicacion<ResultadoDePublicar>> {
    try {
      const r = await firstValueFrom(peticion);
      if (r.body === null)
        return { ok: false, error: { estado: r.status, mensaje: MENSAJE_SERVIDOR } };
      return { ok: true, valor: { version: r.body, creada: r.status === 201 } };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

function detalleDe(cuerpo: unknown): readonly DetalleDePublicacion[] | undefined {
  const d = (cuerpo as { detalle?: unknown } | null)?.detalle;
  if (!Array.isArray(d)) return undefined;
  const lista = d.filter(
    (x): x is DetalleDePublicacion =>
      typeof (x as DetalleDePublicacion | null)?.campo === 'string' &&
      typeof (x as DetalleDePublicacion | null)?.mensaje === 'string',
  );
  return lista.length > 0 ? lista : undefined;
}

function traducir(e: unknown): ErrorDePublicacion {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as { mensaje?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const conocido = codigo ? (MENSAJES_PUBLICACION[codigo] ?? MENSAJES_PORTAL[codigo]) : undefined;
  const detalle = detalleDe(e.error);
  const campos = camposDe(e.error);
  return {
    estado: e.status,
    codigo,
    mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
    ...(detalle ? { detalle } : {}),
    ...(campos ? { campos } : {}),
  };
}

/** Mensajes por campo (`campos: { nota: '…' }`) del cuerpo del error; solo cadenas. */
function camposDe(cuerpo: unknown): Readonly<Record<string, string>> | undefined {
  const c = (cuerpo as { campos?: unknown } | null)?.campos;
  if (!c || typeof c !== 'object' || Array.isArray(c)) return undefined;
  const lista = Object.entries(c).filter(([, v]) => typeof v === 'string');
  return lista.length > 0 ? Object.fromEntries(lista) : undefined;
}
