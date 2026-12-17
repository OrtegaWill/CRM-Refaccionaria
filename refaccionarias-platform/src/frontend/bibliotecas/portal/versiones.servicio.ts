import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';
import type {
  DiferenciasDelBorrador,
  FiltroDeVersiones,
  PaginaDeVersiones,
  SucursalesDeVersion,
} from './versiones.tipos';

/**
 * Versiones del portal, solo lectura (enmienda de la política de precios E5 y F5a; IT-688): una petición por método, nunca
 * lanza. Alcance, permiso y costo los aplica el servidor; un filtro vacío no se envía. Estas rutas no leen `Idempotency-Key`.
 */
@Injectable({ providedIn: 'root' })
export class VersionesServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  listar(filtro: FiltroDeVersiones): Promise<ResultadoDelPortal<PaginaDeVersiones>> {
    return this.llamar(
      this.http.get<PaginaDeVersiones>(`${this.base}/versiones`, { params: parametros(filtro) }),
    );
  }

  diferencias(filtro: FiltroDeVersiones): Promise<ResultadoDelPortal<DiferenciasDelBorrador>> {
    return this.llamar(
      this.http.get<DiferenciasDelBorrador>(`${this.base}/versiones/borrador/diferencias`, {
        params: parametros(filtro),
      }),
    );
  }

  sucursales(
    numero: number,
    filtro: Pick<FiltroDeVersiones, 'empresaId' | 'ambito'>,
  ): Promise<ResultadoDelPortal<SucursalesDeVersion>> {
    let params = new HttpParams();
    if (filtro.empresaId) params = params.set('empresaId', filtro.empresaId);
    if (filtro.ambito) params = params.set('ambito', filtro.ambito);
    return this.llamar(
      this.http.get<SucursalesDeVersion>(
        `${this.base}/versiones/${encodeURIComponent(String(numero))}/sucursales`,
        { params },
      ),
    );
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

function parametros(filtro: FiltroDeVersiones): HttpParams {
  let params = new HttpParams();
  if (filtro.empresaId) params = params.set('empresaId', filtro.empresaId);
  if (filtro.ambito) params = params.set('ambito', filtro.ambito);
  return params.set('pagina', filtro.pagina).set('tamano', filtro.tamano);
}

function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as { mensaje?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const conocido = codigo ? (MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo]) : undefined;
  return { estado: e.status, codigo, mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR };
}
