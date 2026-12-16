import { HttpClient, HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import {
  MENSAJES_ALTA_DE_PC,
  TIPO_ORDEN_ALTA_PC,
  type CodigoDePcEmitido,
  type CuerpoDeAltaDePc,
} from './alta-de-pc.tipos';
import type { EstadoInformado } from './organizacion.tipos';
import type { OrdenDelPortal } from './pcs-y-ordenes.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_ORDENES,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/** Un error del alta; el 409 `syn.pc.alta_repetida` trae el `dispositivoId` (nunca el código). */
export interface ErrorDeAltaDePc extends ErrorDelPortal {
  readonly dispositivoId?: string;
}

export type ResultadoDeAltaDePc<T> =
  | { readonly ok: true; readonly valor: T }
  | { readonly ok: false; readonly error: ErrorDeAltaDePc };

/**
 * Alta de PC y «Generar otro código» desde el portal (IT-697; SPEC-SYN-003 §6). Una petición por método, nunca lanza y
 * nada se guarda aquí: el código del 202 se entrega a quien llamó y no se registra. Las dos escrituras piden repetir el
 * segundo factor: lo resuelve el interceptor, que reenvía la **misma** petición (con la misma `Idempotency-Key`); si se
 * cancela llega el 403 `portal.sesion.confirmar`.
 */
@Injectable({ providedIn: 'root' })
export class AltaDePcServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  /** `clave`: una por apertura del diálogo; la misma en cada reintento de esa captura. */
  alta(
    sucursalId: string,
    cuerpo: CuerpoDeAltaDePc,
    clave: string,
  ): Promise<ResultadoDeAltaDePc<CodigoDePcEmitido>> {
    return this.llamar(
      this.http.post<CodigoDePcEmitido>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/pcs`,
        { nombre: cuerpo.nombre, tipo: cuerpo.tipo },
        { headers: new HttpHeaders({ 'Idempotency-Key': clave }) },
      ),
    );
  }

  otroCodigo(dispositivoId: string): Promise<ResultadoDeAltaDePc<CodigoDePcEmitido>> {
    return this.llamar(
      this.http.post<CodigoDePcEmitido>(
        `${this.base}/pcs/${encodeURIComponent(dispositivoId)}/codigo`,
        {},
      ),
    );
  }

  /** Estado de conexión de la sucursal (`GET /sucursales/estado`); `null` si no viene en la lista. */
  async estadoDeSucursal(sucursalId: string): Promise<ResultadoDeAltaDePc<string | null>> {
    const r = await this.llamar(
      this.http.get<{ elementos: EstadoInformado[] }>(`${this.base}/sucursales/estado`),
    );
    if (!r.ok) return r;
    return {
      ok: true,
      valor: r.valor.elementos.find((e) => e.sucursalId === sucursalId)?.estado ?? null,
    };
  }

  /** Las `altaPc` pendientes de la sucursal: la fila «por crear». */
  async altasPendientes(
    sucursalId: string,
  ): Promise<ResultadoDeAltaDePc<readonly OrdenDelPortal[]>> {
    const params = new HttpParams().set('sucursalId', sucursalId).set('estado', 'pendiente');
    const r = await this.llamar(
      this.http.get<{ elementos: OrdenDelPortal[] }>(`${this.base}/ordenes`, { params }),
    );
    if (!r.ok) return r;
    return { ok: true, valor: r.valor.elementos.filter((o) => o.tipo === TIPO_ORDEN_ALTA_PC) };
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDeAltaDePc<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

/** Decide por el `codigo` del cuerpo. Del 409 solo se toma `dispositivoId`: cualquier otro campo se ignora. */
function traducir(e: unknown): ErrorDeAltaDePc {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as {
    mensaje?: unknown;
    detalle?: unknown;
    dispositivoId?: unknown;
  } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const conocido = codigo
    ? (MENSAJES_ALTA_DE_PC[codigo] ??
      MENSAJES_ORDENES[codigo] ??
      MENSAJES_ORGANIZACION[codigo] ??
      MENSAJES_PORTAL[codigo])
    : undefined;
  const campos: Record<string, string> = {};
  if (Array.isArray(cuerpo?.detalle))
    for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
      if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
        campos[d.campo] = d.mensaje;
  const dispositivoId =
    typeof cuerpo?.dispositivoId === 'string' && cuerpo.dispositivoId ? cuerpo.dispositivoId : null;
  return {
    estado: e.status,
    codigo,
    mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
    ...(Object.keys(campos).length ? { campos } : {}),
    ...(dispositivoId ? { dispositivoId } : {}),
  };
}
