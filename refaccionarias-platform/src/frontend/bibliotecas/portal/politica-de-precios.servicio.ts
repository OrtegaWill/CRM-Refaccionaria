import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type {
  AltaDePolitica,
  CambioDePolitica,
  CategoriaDePrecio,
  FiltroDePoliticas,
  FiltroDePrecios,
  ListaDePrecio,
  Pagina,
  PoliticaDePrecioSucursal,
  PrecioDeSucursalConocido,
  PrecioFueraDePolitica,
} from './politica-de-precios.tipos';
import { MENSAJE_ELIGE_SUCURSAL } from './politica-de-precios.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  CODIGO_DATOS_INVALIDOS,
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Política de precios desde el portal (SPEC-CAT-002 §5 y §6; SPEC-SYN-003 §6; IT-708): una petición por método, nunca lanza.
 * Alcance y permiso los aplica el servidor; `empresaId` solo filtra y un filtro vacío no se envía. El `PUT` no lleva
 * `Idempotency-Key` ni segundo factor (contrato de IT-702): repetirlo con la misma `version` da 409, no un doble cambio.
 */
@Injectable({ providedIn: 'root' })
export class PoliticaDePreciosServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);

  politicas(
    filtro: FiltroDePoliticas,
  ): Promise<ResultadoDelPortal<Pagina<PoliticaDePrecioSucursal>>> {
    let params = conEmpresa(filtro.empresaId);
    if (filtro.listaPrecioId) params = params.set('listaPrecioId', filtro.listaPrecioId);
    params = params.set('pagina', filtro.pagina).set('tamano', filtro.tamano);
    return this.llamar(
      this.http.get<Pagina<PoliticaDePrecioSucursal>>(
        `${this.base}/cat/politicas-precio-sucursal`,
        {
          params,
        },
      ),
    );
  }

  /** Alta (sin `version`) o cambio (con `version`): el cuerpo lo arma quien llama y se manda tal cual. */
  fijar(
    empresaId: string | undefined,
    cuerpo: AltaDePolitica | CambioDePolitica,
  ): Promise<ResultadoDelPortal<PoliticaDePrecioSucursal>> {
    return this.llamar(
      this.http.put<PoliticaDePrecioSucursal>(
        `${this.base}/cat/politicas-precio-sucursal`,
        { ...cuerpo },
        { params: conEmpresa(empresaId) },
      ),
    );
  }

  preciosConocidos(
    filtro: FiltroDePrecios,
  ): Promise<ResultadoDelPortal<Pagina<PrecioDeSucursalConocido>>> {
    return this.precios<PrecioDeSucursalConocido>(filtro, false);
  }

  preciosFueraDePolitica(
    filtro: FiltroDePrecios,
  ): Promise<ResultadoDelPortal<Pagina<PrecioFueraDePolitica>>> {
    return this.precios<PrecioFueraDePolitica>(filtro, true);
  }

  async listas(empresaId?: string): Promise<ResultadoDelPortal<readonly ListaDePrecio[]>> {
    const r = await this.llamar(
      this.http.get<{ datos: ListaDePrecio[] }>(`${this.base}/cat/listas-precio`, {
        params: conEmpresa(empresaId),
      }),
    );
    return r.ok ? { ok: true, valor: r.valor.datos } : r;
  }

  async categorias(empresaId?: string): Promise<ResultadoDelPortal<readonly CategoriaDePrecio[]>> {
    const r = await this.llamar(
      this.http.get<{ datos: CategoriaDePrecio[] }>(`${this.base}/cat/categorias`, {
        params: conEmpresa(empresaId),
      }),
    );
    return r.ok ? { ok: true, valor: r.valor.datos } : r;
  }

  /** Sin sucursal no se pide nada: el servidor la exige y un `sucursalId=` vacío no es un filtro (mutación 6). */
  private async precios<T>(
    filtro: FiltroDePrecios,
    fuera: boolean,
  ): Promise<ResultadoDelPortal<Pagina<T>>> {
    if (!filtro.sucursalId.trim())
      return {
        ok: false,
        error: {
          estado: 422,
          codigo: CODIGO_DATOS_INVALIDOS,
          mensaje: MENSAJE_ELIGE_SUCURSAL,
          campos: { sucursalId: MENSAJE_ELIGE_SUCURSAL },
        },
      };
    let params = conEmpresa(filtro.empresaId).set('sucursalId', filtro.sucursalId);
    params = params.set('pagina', filtro.pagina).set('tamano', filtro.tamano);
    if (fuera) params = params.set('fueraDePolitica', 'true');
    return this.llamar(this.http.get<Pagina<T>>(`${this.base}/cat/precios-sucursal`, { params }));
  }

  private async llamar<T>(peticion: Observable<T>): Promise<ResultadoDelPortal<T>> {
    try {
      return { ok: true, valor: await firstValueFrom(peticion) };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }
}

function conEmpresa(empresaId: string | undefined): HttpParams {
  const params = new HttpParams();
  return empresaId ? params.set('empresaId', empresaId) : params;
}

function traducir(e: unknown): ErrorDelPortal {
  if (!(e instanceof HttpErrorResponse)) return { estado: -1, mensaje: MENSAJE_SERVIDOR };
  if (e.status === 0) return { estado: 0, mensaje: MENSAJE_SIN_RED };
  const codigo = codigoDelError(e);
  const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
  const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
  const campos: Record<string, string> = {};
  if (Array.isArray(cuerpo?.detalle))
    for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
      if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
        campos[d.campo] = d.mensaje;
  const conocido =
    codigo && codigo !== CODIGO_DATOS_INVALIDOS
      ? (MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
      : undefined;
  return {
    estado: e.status,
    codigo,
    mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
    ...(Object.keys(campos).length ? { campos } : {}),
  };
}
