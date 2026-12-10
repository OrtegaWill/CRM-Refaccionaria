import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { CODIGO_CRM_DESHABILITADO, MENSAJES_CRM, MENSAJE_CRM_DESHABILITADO } from './crm.mensajes';
import type {
  AvanceDeOportunidad,
  CambioDeOportunidad,
  CambioDeProspecto,
  CambioDeTarea,
  Cierre,
  ConsultaDeInteracciones,
  ConsultaDeOportunidades,
  DatosDeOportunidad,
  ConsultaDeProspectos,
  ConsultaDeResponsables,
  ConsultaDeSeguimiento,
  ConsultaDeTareas,
  DatosDeInteraccion,
  DatosDeProspecto,
  CambioDeEtapa,
  ConsultaSinCompra,
  DatosDeEtapa,
  Embudo,
  Etapa,
  GanarOportunidad,
  DatosDeTarea,
  Indicadores,
  Interaccion,
  MotivoDeCrm,
  Oportunidad,
  Pendientes,
  PerderOportunidad,
  Persona,
  Prospecto,
  Reasignacion,
  RespuestaDeInteraccion,
  Seguimiento,
  Tarea,
  CambioDeSegmento,
  ConsultaDeTercerosDeSegmento,
  DatosDeSegmento,
  Paginacion,
  Segmento,
  TerceroDeSegmento,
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

  /** Sin `sinCompra` no se manda `diasSinCompra`: N no tiene valor por omisión. */
  obtenerIndicadores(
    desde: string,
    hasta: string,
    sinCompra?: ConsultaSinCompra,
  ): Promise<ResultadoApi<Indicadores>> {
    let params = new HttpParams().set('desde', desde).set('hasta', hasta);
    if (sinCompra)
      params = params
        .set('diasSinCompra', sinCompra.dias)
        .set('pagina', sinCompra.pagina)
        .set('tamano', sinCompra.tamano);
    return this.llamar(this.http.get<Indicadores>(`${this.base}/indicadores`, { params }));
  }

  // ---- segmentos (SPEC-CRM-002 §6 punto 6; US-CRM-012) ----

  listarSegmentos(c: Paginacion): Promise<ResultadoApi<Pagina<Segmento>>> {
    return this.llamar(
      this.http.get<Pagina<Segmento>>(`${this.base}/segmentos`, { params: parametros(c) }),
    );
  }

  obtenerSegmento(id: string): Promise<ResultadoApi<Segmento>> {
    return this.llamar(this.http.get<Segmento>(`${this.base}/segmentos/${seg(id)}`));
  }

  crearSegmento(d: DatosDeSegmento, clave: string): Promise<ResultadoApi<Segmento>> {
    return this.llamar(this.http.post<Segmento>(`${this.base}/segmentos`, d, conClave(clave)));
  }

  /** Manda solo lo que cambió y `version`; el servidor no vacía lo que no va. */
  cambiarSegmento(id: string, d: CambioDeSegmento, clave: string): Promise<ResultadoApi<Segmento>> {
    return this.llamar(
      this.http.put<Segmento>(`${this.base}/segmentos/${seg(id)}`, d, conClave(clave)),
    );
  }

  /** Terceros del segmento, con su última compra. `diasSinCompra` es un entero, sin coma. */
  listarTercerosDeSegmento(
    id: string,
    c: ConsultaDeTercerosDeSegmento,
  ): Promise<ResultadoApi<Pagina<TerceroDeSegmento>>> {
    const params = parametros(c, { diasSinCompra: c.diasSinCompra });
    return this.llamar(
      this.http.get<Pagina<TerceroDeSegmento>>(`${this.base}/segmentos/${seg(id)}/terceros`, {
        params,
      }),
    );
  }

  // ---- prospectos (SPEC-CRM-002 §5) ----

  crearProspecto(d: DatosDeProspecto, clave: string): Promise<ResultadoApi<Prospecto>> {
    return this.llamar(this.http.post<Prospecto>(`${this.base}/prospectos`, d, conClave(clave)));
  }

  listarProspectos(c: ConsultaDeProspectos): Promise<ResultadoApi<Pagina<Prospecto>>> {
    const params = parametros(c, { convertido: c.convertido });
    return this.llamar(this.http.get<Pagina<Prospecto>>(`${this.base}/prospectos`, { params }));
  }

  obtenerProspecto(id: string): Promise<ResultadoApi<Prospecto>> {
    return this.llamar(this.http.get<Prospecto>(`${this.base}/prospectos/${seg(id)}`));
  }

  corregirProspecto(
    id: string,
    d: CambioDeProspecto,
    clave: string,
  ): Promise<ResultadoApi<Prospecto>> {
    return this.llamar(
      this.http.put<Prospecto>(`${this.base}/prospectos/${seg(id)}`, d, conClave(clave)),
    );
  }

  /** Sin cuerpo útil: el servidor toma el prospecto de la ruta. */
  convertirProspecto(id: string, clave: string): Promise<ResultadoApi<Prospecto>> {
    return this.llamar(
      this.http.post<Prospecto>(
        `${this.base}/prospectos/${seg(id)}/convertir`,
        {},
        conClave(clave),
      ),
    );
  }

  // ---- oportunidades y etapas (SPEC-CRM-002 §5) ----

  listarOportunidades(c: ConsultaDeOportunidades): Promise<ResultadoApi<Pagina<Oportunidad>>> {
    const params = parametros(c, { estado: c.estado, etapaId: c.etapaId, terceroId: c.terceroId });
    return this.llamar(
      this.http.get<Pagina<Oportunidad>>(`${this.base}/oportunidades`, { params }),
    );
  }

  crearOportunidad(d: DatosDeOportunidad, clave: string): Promise<ResultadoApi<Oportunidad>> {
    return this.llamar(
      this.http.post<Oportunidad>(`${this.base}/oportunidades`, d, conClave(clave)),
    );
  }

  corregirOportunidad(
    id: string,
    d: CambioDeOportunidad,
    clave: string,
  ): Promise<ResultadoApi<Oportunidad>> {
    return this.llamar(
      this.http.put<Oportunidad>(`${this.base}/oportunidades/${seg(id)}`, d, conClave(clave)),
    );
  }

  obtenerOportunidad(id: string): Promise<ResultadoApi<Oportunidad>> {
    return this.llamar(this.http.get<Oportunidad>(`${this.base}/oportunidades/${seg(id)}`));
  }

  avanzarOportunidad(
    id: string,
    d: AvanceDeOportunidad,
    clave: string,
  ): Promise<ResultadoApi<Oportunidad>> {
    return this.llamar(
      this.http.post<Oportunidad>(
        `${this.base}/oportunidades/${seg(id)}/avanzar`,
        d,
        conClave(clave),
      ),
    );
  }

  ganarOportunidad(
    id: string,
    d: GanarOportunidad,
    clave: string,
  ): Promise<ResultadoApi<Oportunidad>> {
    return this.llamar(
      this.http.post<Oportunidad>(
        `${this.base}/oportunidades/${seg(id)}/ganar`,
        d,
        conClave(clave),
      ),
    );
  }

  perderOportunidad(
    id: string,
    d: PerderOportunidad,
    clave: string,
  ): Promise<ResultadoApi<Oportunidad>> {
    return this.llamar(
      this.http.post<Oportunidad>(
        `${this.base}/oportunidades/${seg(id)}/perder`,
        d,
        conClave(clave),
      ),
    );
  }

  /** Las etapas activas de la empresa, para elegir adónde avanzar. */
  listarEtapas(): Promise<ResultadoApi<Pagina<Etapa>>> {
    const params = parametros({ pagina: 1, tamano: 100 }, { activa: true });
    return this.llamar(this.http.get<Pagina<Etapa>>(`${this.base}/etapas`, { params }));
  }

  /** Todas las etapas de la empresa (activas y no), para administrarlas. Sin `c`, las primeras 100. */
  listarTodasLasEtapas(
    c: Paginacion = { pagina: 1, tamano: 100 },
  ): Promise<ResultadoApi<Pagina<Etapa>>> {
    const params = parametros(c, {});
    return this.llamar(this.http.get<Pagina<Etapa>>(`${this.base}/etapas`, { params }));
  }

  crearEtapa(d: DatosDeEtapa, clave: string): Promise<ResultadoApi<Etapa>> {
    return this.llamar(this.http.post<Etapa>(`${this.base}/etapas`, d, conClave(clave)));
  }

  cambiarEtapa(id: string, d: CambioDeEtapa, clave: string): Promise<ResultadoApi<Etapa>> {
    return this.llamar(this.http.put<Etapa>(`${this.base}/etapas/${seg(id)}`, d, conClave(clave)));
  }

  /** El embudo: oportunidades abiertas por etapa y moneda; el servidor decide lo que se ve. */
  obtenerEmbudo(): Promise<ResultadoApi<Embudo>> {
    return this.llamar(this.http.get<Embudo>(`${this.base}/embudo`));
  }

  /** Los motivos activos de pérdida: son del negocio y no se siembran ni se proponen. */
  async listarMotivosDePerdida(): Promise<ResultadoApi<readonly MotivoDeCrm[]>> {
    const r = await this.llamar(
      this.http.get<Pagina<MotivoDeCrm>>(`${this.entorno.urlApi}/core/catalogos/motivos`, {
        params: parametros(
          { pagina: 1, tamano: 200 },
          { activo: true, tipo: 'crm.oportunidad.perdida' },
        ),
      }),
    );
    return r.ok
      ? {
          ok: true,
          valor: r.valor.datos.filter(
            (m) => m.activo !== false && m.tipo === 'crm.oportunidad.perdida',
          ),
        }
      : r;
  }
}
