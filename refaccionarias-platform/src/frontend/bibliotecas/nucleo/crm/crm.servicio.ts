import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { CODIGO_CRM_DESHABILITADO, MENSAJES_CRM, MENSAJE_CRM_DESHABILITADO } from './crm.mensajes';
import type {
  CambioDeTarea,
  Cierre,
  ConsultaDeInteracciones,
  ConsultaDeResponsables,
  ConsultaDeSeguimiento,
  ConsultaDeTareas,
  DatosDeInteraccion,
  DatosDeTarea,
  Indicadores,
  Interaccion,
  Pendientes,
  Persona,
  Reasignacion,
  RespuestaDeInteraccion,
  Seguimiento,
  Tarea,
} from './crm.tipos';

const seg = encodeURIComponent;

/**
 * Cliente de la API de CRM (SPEC-CRM-001 §6.1, punto 5). Una petición por método. Empresa y sucursal salen de la
 * sesión. Toda escritura lleva `Idempotency-Key`. Sin `DELETE`: nada se borra. Lo que el servidor deriva
 * (`vencimiento`, `porVencer`, los contadores) se muestra tal cual, no se recalcula.
 */
@Injectable({ providedIn: 'root' })
export class CrmServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/crm`;
  }

  private async llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    const r = await llamarApi(p, MENSAJES_CRM);
    if (!r.ok && r.error.codigo === CODIGO_CRM_DESHABILITADO)
      return { ok: false, error: { ...r.error, mensaje: MENSAJE_CRM_DESHABILITADO } };
    return r;
  }

  // ---- interacciones ----

  registrarInteraccion(
    d: DatosDeInteraccion,
    clave: string,
  ): Promise<ResultadoApi<RespuestaDeInteraccion>> {
    return this.llamar(
      this.http.post<RespuestaDeInteraccion>(`${this.base}/interacciones`, d, conClave(clave)),
    );
  }

  listarInteracciones(c: ConsultaDeInteracciones): Promise<ResultadoApi<Pagina<Interaccion>>> {
    const params = parametros(c, {
      terceroId: c.terceroId,
      tipo: c.tipo,
      relacionadoId: c.relacionadoId,
      desde: c.desde,
      hasta: c.hasta,
    });
    return this.llamar(
      this.http.get<Pagina<Interaccion>>(`${this.base}/interacciones`, { params }),
    );
  }

  // ---- tareas ----

  crearTarea(d: DatosDeTarea, clave: string): Promise<ResultadoApi<Tarea>> {
    return this.llamar(this.http.post<Tarea>(`${this.base}/tareas`, d, conClave(clave)));
  }

  listarTareas(c: ConsultaDeTareas): Promise<ResultadoApi<Pagina<Tarea>>> {
    const params = parametros(c, {
      alcance: c.alcance,
      responsableId: c.responsableId,
      sinResponsable: c.sinResponsable,
      estado: c.estado,
      vencimiento: c.vencimiento,
      terceroId: c.terceroId,
    });
    return this.llamar(this.http.get<Pagina<Tarea>>(`${this.base}/tareas`, { params }));
  }

  obtenerTarea(id: string): Promise<ResultadoApi<Tarea>> {
    return this.llamar(this.http.get<Tarea>(`${this.base}/tareas/${seg(id)}`));
  }

  corregirTarea(id: string, d: CambioDeTarea, clave: string): Promise<ResultadoApi<Tarea>> {
    return this.llamar(this.http.put<Tarea>(`${this.base}/tareas/${seg(id)}`, d, conClave(clave)));
  }

  reasignarTarea(id: string, d: Reasignacion, clave: string): Promise<ResultadoApi<Tarea>> {
    return this.llamar(
      this.http.post<Tarea>(`${this.base}/tareas/${seg(id)}/reasignar`, d, conClave(clave)),
    );
  }

  cerrarTarea(id: string, d: Cierre, clave: string): Promise<ResultadoApi<Tarea>> {
    return this.llamar(
      this.http.post<Tarea>(`${this.base}/tareas/${seg(id)}/cerrar`, d, conClave(clave)),
    );
  }

  // ---- lecturas de apoyo ----

  listarResponsables(c: ConsultaDeResponsables): Promise<ResultadoApi<Pagina<Persona>>> {
    const params = parametros(c, { q: c.q });
    return this.llamar(this.http.get<Pagina<Persona>>(`${this.base}/responsables`, { params }));
  }

  obtenerPendientes(): Promise<ResultadoApi<Pendientes>> {
    return this.llamar(this.http.get<Pendientes>(`${this.base}/pendientes`));
  }

  obtenerSeguimiento(c: ConsultaDeSeguimiento): Promise<ResultadoApi<Seguimiento>> {
    const params = parametros(c, {
      tipo: c.tipo,
      vista: c.vista,
      responsableId: c.responsableId,
      terceroId: c.terceroId,
    });
    return this.llamar(this.http.get<Seguimiento>(`${this.base}/seguimiento`, { params }));
  }

  obtenerIndicadores(desde: string, hasta: string): Promise<ResultadoApi<Indicadores>> {
    const params = new HttpParams().set('desde', desde).set('hasta', hasta);
    return this.llamar(this.http.get<Indicadores>(`${this.base}/indicadores`, { params }));
  }
}
