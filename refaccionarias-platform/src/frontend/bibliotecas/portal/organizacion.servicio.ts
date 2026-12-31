import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import type {
  AltaDeSucursal,
  CambioDeSucursal,
  CodigoDeEnlace,
  DatosDeEmpresa,
  Empresa,
  EstadoDeEnlace,
  EstadoInformado,
  FichaDeAdopcion,
  InvitacionEmitida,
  ModoDeEnlace,
  Sucursal,
  SucursalAdoptada,
} from './organizacion.tipos';
import { codigoDelError } from './portal.interceptor';
import {
  MENSAJES_ORGANIZACION,
  MENSAJES_PORTAL,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
  mensajeDeEspera,
} from './portal.mensajes';
import type { ErrorDelPortal, ResultadoDelPortal } from './portal.tipos';
import { SesionDelPortal, URL_DEL_PORTAL } from './sesion-del-portal';

/**
 * Empresas, sucursales, enlace e invitación del portal (SPEC-SYN-003 §6 y §7.1): una petición por método, nunca lanza.
 * La organización y el alcance salen de la sesión del servidor; `empresaId` solo filtra. La marca, el 401/403 de sesión y
 * la repetición del segundo factor (revocar, invitar) los resuelve el interceptor del portal.
 */
@Injectable({ providedIn: 'root' })
export class OrganizacionServicio {
  private readonly http = inject(HttpClient);
  private readonly base = inject(URL_DEL_PORTAL);
  private readonly sesion = inject(SesionDelPortal);

  async empresas(): Promise<ResultadoDelPortal<readonly Empresa[]>> {
    const r = await this.llamar(this.http.get<{ elementos: Empresa[] }>(`${this.base}/empresas`));
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  crearEmpresa(datos: DatosDeEmpresa): Promise<ResultadoDelPortal<Empresa>> {
    return this.llamar(this.http.post<Empresa>(`${this.base}/empresas`, { ...datos }));
  }

  /** El servidor valida la empresa completa: se mandan todos los datos y la versión leída. */
  editarEmpresa(
    id: string,
    version: number,
    datos: DatosDeEmpresa,
  ): Promise<ResultadoDelPortal<Empresa>> {
    return this.llamar(
      this.http.put<Empresa>(`${this.base}/empresas/${encodeURIComponent(id)}`, {
        ...datos,
        version,
      }),
    );
  }

  async sucursales(empresaId?: string | null): Promise<ResultadoDelPortal<readonly Sucursal[]>> {
    const params = empresaId ? new HttpParams().set('empresaId', empresaId) : undefined;
    const r = await this.llamar(
      this.http.get<{ elementos: Sucursal[] }>(`${this.base}/sucursales`, { params }),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  /** El estado de las sucursales del alcance con `syn.estado.consultar` (§7.5); las demás no vienen. */
  async estadosDeSucursales(): Promise<ResultadoDelPortal<readonly EstadoInformado[]>> {
    const r = await this.llamar(
      this.http.get<{ elementos: EstadoInformado[] }>(`${this.base}/sucursales/estado`),
    );
    return r.ok ? { ok: true, valor: r.valor.elementos } : r;
  }

  crearSucursal(alta: AltaDeSucursal): Promise<ResultadoDelPortal<Sucursal>> {
    return this.llamar(this.http.post<Sucursal>(`${this.base}/sucursales`, { ...alta }));
  }

  editarSucursal(
    id: string,
    version: number,
    cambio: CambioDeSucursal,
  ): Promise<ResultadoDelPortal<Sucursal>> {
    return this.llamar(
      this.http.put<Sucursal>(`${this.base}/sucursales/${encodeURIComponent(id)}`, {
        ...cambio,
        version,
      }),
    );
  }

  /**
   * Adopta la sucursal que ya opera (IT-727c): el cuerpo lleva la ficha como objeto, no como texto. Repetir la misma
   * ficha no duplica nada (200 en lugar de 201).
   */
  async adoptarSucursal(ficha: FichaDeAdopcion): Promise<ResultadoDelPortal<SucursalAdoptada>> {
    const r = await this.llamar(
      this.http.post<Omit<SucursalAdoptada, 'creada'>>(
        `${this.base}/sucursales/adoptar`,
        { ficha },
        { observe: 'response' },
      ),
    );
    return r.ok ? { ok: true, valor: { ...r.valor.body!, creada: r.valor.status === 201 } } : r;
  }

  codigoDeEnlace(
    sucursalId: string,
    modo: ModoDeEnlace,
  ): Promise<ResultadoDelPortal<CodigoDeEnlace>> {
    return this.llamar(
      this.http.post<CodigoDeEnlace>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/codigo-enlace`,
        { modo },
      ),
    );
  }

  suspenderEnlace(sucursalId: string): Promise<ResultadoDelPortal<EstadoDeEnlace>> {
    return this.llamar(
      this.http.post<EstadoDeEnlace>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/suspender-enlace`,
        {},
      ),
    );
  }

  /** Pide repetir el segundo factor (§8.3); si se cancela, llega el 403 `portal.sesion.confirmar` y no se reintenta. */
  revocarEnlace(sucursalId: string): Promise<ResultadoDelPortal<EstadoDeEnlace>> {
    return this.llamar(
      this.http.post<EstadoDeEnlace>(
        `${this.base}/sucursales/${encodeURIComponent(sucursalId)}/revocar-enlace`,
        {},
      ),
    );
  }

  /** Invita al administrador de la organización (`core.usuario.administrar`, sesión reciente). */
  invitar(correo: string): Promise<ResultadoDelPortal<InvitacionEmitida>> {
    return this.llamar(this.http.post<InvitacionEmitida>(`${this.base}/invitaciones`, { correo }));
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
    const cuerpo = e.error as { mensaje?: unknown; detalle?: unknown } | null;
    const servidor = typeof cuerpo?.mensaje === 'string' && cuerpo.mensaje ? cuerpo.mensaje : null;
    const campos: Record<string, string> = {};
    if (Array.isArray(cuerpo?.detalle))
      for (const d of cuerpo.detalle as { campo?: unknown; mensaje?: unknown }[])
        if (typeof d.campo === 'string' && typeof d.mensaje === 'string' && !campos[d.campo])
          campos[d.campo] = d.mensaje;
    const conocido = codigo
      ? (MENSAJES_ORGANIZACION[codigo] ?? MENSAJES_PORTAL[codigo])
      : undefined;
    return {
      estado: e.status,
      codigo,
      mensaje: conocido ?? servidor ?? MENSAJE_SERVIDOR,
      ...(Object.keys(campos).length ? { campos } : {}),
    };
  }
}
