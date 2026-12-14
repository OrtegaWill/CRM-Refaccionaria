import { HttpClient, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { map } from 'rxjs';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { MENSAJES_ACTIVIDADES } from './actividades.mensajes';
import type {
  Actividad,
  ActividadConTramos,
  ActividadRespuesta,
  Asignacion,
  Asignada,
  Asignar,
  Bahia,
  CrearActividad,
  LineaCancelada,
  MiActividad,
  Referencia,
  Tecnico,
  TrabajoTerminado,
} from './actividades.tipos';

const seg = encodeURIComponent;
/** Listas cortas de un taller: una sola página. */
const TODOS = { pagina: 1, tamano: 200 };

/** La página de «Mis trabajos» y la hora del servidor con la que llegó (cabecera `Date`; `null` si no vino). */
export interface MisTrabajosLeidos {
  readonly pagina: Pagina<MiActividad>;
  readonly horaDelServidor: number | null;
}

/** Técnicos, bahías, asignaciones y actividades. Una petición por método; toda escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class ActividadesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/tal`;
  }
  private orden(id: string): string {
    return `${this.base}/ordenes/${seg(id)}`;
  }
  private actividad(ordenId: string, id: string): string {
    return `${this.orden(ordenId)}/actividades/${seg(id)}`;
  }
  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_ACTIVIDADES);
  }
  private escribir<T>(url: string, cuerpo: unknown, clave: string): Promise<ResultadoApi<T>> {
    return this.llamar(this.http.post<T>(url, cuerpo, conClave(clave)));
  }
  private cambiar<T>(url: string, cuerpo: unknown, clave: string): Promise<ResultadoApi<T>> {
    return this.llamar(this.http.put<T>(url, cuerpo, conClave(clave)));
  }

  misTrabajos(): Promise<ResultadoApi<MisTrabajosLeidos>> {
    return this.llamar(
      this.http
        .get<Pagina<MiActividad>>(`${this.base}/mis-actividades`, {
          params: parametros(TODOS),
          observe: 'response',
        })
        .pipe(
          map((r: HttpResponse<Pagina<MiActividad>>) => {
            const hora = Date.parse(r.headers.get('Date') ?? '');
            return { pagina: r.body!, horaDelServidor: Number.isNaN(hora) ? null : hora };
          }),
        ),
    );
  }

  actividades(ordenId: string) {
    return this.llamar(
      this.http.get<{ elementos: Actividad[] }>(`${this.orden(ordenId)}/actividades`),
    );
  }
  /** La misma lectura, con tramos y versión (IT-602). */
  actividadesConTramos(ordenId: string) {
    return this.llamar(
      this.http.get<{ elementos: ActividadConTramos[] }>(`${this.orden(ordenId)}/actividades`),
    );
  }
  cancelarActividad(ordenId: string, id: string, motivo: string, clave: string) {
    return this.escribir<ActividadRespuesta>(
      `${this.actividad(ordenId, id)}/cancelar`,
      { motivo },
      clave,
    );
  }
  /** `version` es la del tramo, no la de la orden (SPEC-TAL-003 §6.1, «Versión»). */
  corregirTramo(
    ordenId: string,
    id: string,
    tramoId: string,
    d: { inicio: string; fin: string; motivo: string; version: number },
    clave: string,
  ) {
    return this.escribir<ActividadRespuesta>(
      `${this.actividad(ordenId, id)}/tramos/${seg(tramoId)}/corregir`,
      d,
      clave,
    );
  }
  cancelarLinea(
    ordenId: string,
    lineaId: string,
    d: { motivo: string; version: number },
    clave: string,
  ) {
    return this.escribir<LineaCancelada>(
      `${this.orden(ordenId)}/lineas/${seg(lineaId)}/cancelar`,
      d,
      clave,
    );
  }
  crearActividad(ordenId: string, d: CrearActividad, clave: string) {
    return this.escribir<ActividadRespuesta>(`${this.orden(ordenId)}/actividades`, d, clave);
  }
  iniciar(ordenId: string, id: string, clave: string) {
    return this.escribir<ActividadRespuesta>(`${this.actividad(ordenId, id)}/iniciar`, null, clave);
  }
  pausar(ordenId: string, id: string, motivo: string, clave: string) {
    return this.escribir<ActividadRespuesta>(
      `${this.actividad(ordenId, id)}/pausar`,
      { motivo },
      clave,
    );
  }
  terminar(
    ordenId: string,
    id: string,
    d: { observaciones?: string; lineaRealizada?: boolean },
    clave: string,
  ) {
    return this.escribir<ActividadRespuesta>(`${this.actividad(ordenId, id)}/terminar`, d, clave);
  }
  incidencia(
    ordenId: string,
    d: { actividadId: string; descripcion: string; archivoIds?: readonly string[] },
    clave: string,
  ) {
    return this.escribir<ActividadRespuesta>(`${this.orden(ordenId)}/incidencias`, d, clave);
  }

  /** Transición 12: `en_proceso` → `en_control_calidad` (IT-601). El cuerpo es solo la versión de la orden. */
  terminarTrabajo(ordenId: string, version: number, clave: string) {
    return this.escribir<TrabajoTerminado>(
      `${this.orden(ordenId)}/terminar-trabajo`,
      { version },
      clave,
    );
  }

  /** Usuarios que pueden darse de alta como técnicos (IT-567); no requiere permisos de CORE. */
  usuariosAsignables(pagina: number) {
    return this.llamar(
      this.http.get<Pagina<Referencia>>(`${this.base}/tecnicos/usuarios-asignables`, {
        params: parametros({ pagina, tamano: TODOS.tamano }),
      }),
    );
  }
  tecnicos(activo?: boolean) {
    return this.llamar(
      this.http.get<Pagina<Tecnico>>(`${this.base}/tecnicos`, {
        params: parametros(TODOS, { activo }),
      }),
    );
  }
  crearTecnico(d: { usuarioId: string; especialidades?: string }, clave: string) {
    return this.escribir<Tecnico>(`${this.base}/tecnicos`, d, clave);
  }
  editarTecnico(
    id: string,
    d: { especialidades?: string | null; activo?: boolean; version: number },
    clave: string,
  ) {
    return this.cambiar<Tecnico>(`${this.base}/tecnicos/${seg(id)}`, d, clave);
  }

  bahias(activa?: boolean) {
    return this.llamar(
      this.http.get<Pagina<Bahia>>(`${this.base}/bahias`, {
        params: parametros(TODOS, { activa }),
      }),
    );
  }
  crearBahia(
    d: { codigo: string; nombre: string; tiposUnidad?: readonly string[] | null },
    clave: string,
  ) {
    return this.escribir<Bahia>(`${this.base}/bahias`, d, clave);
  }
  editarBahia(
    id: string,
    d: {
      codigo?: string;
      nombre?: string;
      tiposUnidad?: readonly string[] | null;
      activa?: boolean;
      version: number;
    },
    clave: string,
  ) {
    return this.cambiar<Bahia>(`${this.base}/bahias/${seg(id)}`, d, clave);
  }

  asignaciones(ordenId: string) {
    return this.llamar(
      this.http.get<Pagina<Asignacion>>(`${this.orden(ordenId)}/asignaciones`, {
        params: parametros(TODOS),
      }),
    );
  }
  asignar(ordenId: string, d: Asignar, clave: string) {
    return this.escribir<Asignada>(`${this.orden(ordenId)}/asignaciones`, d, clave);
  }
  retirar(ordenId: string, asignacionId: string, motivo: string, clave: string) {
    return this.escribir<Asignacion>(
      `${this.orden(ordenId)}/asignaciones/${seg(asignacionId)}/retirar`,
      { motivo },
      clave,
    );
  }
}
