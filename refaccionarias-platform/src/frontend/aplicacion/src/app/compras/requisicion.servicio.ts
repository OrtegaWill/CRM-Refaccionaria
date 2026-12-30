import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { MENSAJES_COM } from '@nucleo/compras';
import { ENTORNO } from '@nucleo/configuracion/entorno';

/** Estado derivado de una requisición (SPEC-COM-002 §5.1). No hay costos en ninguna respuesta. */
export type EstadoDeRequisicion =
  'registrada' | 'enAtencion' | 'atendida' | 'cancelada' | 'rechazada';

export interface LineaDeRequisicion {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidad: number;
  readonly atendida: number;
  readonly pendiente: number;
  readonly fechaRequerida: string | null;
  readonly nota: string | null;
}

export interface Requisicion {
  readonly id: string;
  readonly folio: string;
  readonly area: string | null;
  readonly estado: EstadoDeRequisicion;
  readonly lineas: readonly LineaDeRequisicion[];
  readonly solicitante: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  readonly version: number;
  readonly observaciones?: string;
  readonly motivo?: string;
}

export interface LineaDeRequisicionNueva {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly fechaRequerida?: string;
  readonly nota?: string;
}

export interface DatosDeRequisicionNueva {
  readonly requisicionId: string;
  readonly area?: string;
  readonly observaciones?: string;
  readonly lineas: readonly LineaDeRequisicionNueva[];
}

export interface AccionDeRequisicion {
  readonly motivoId: string;
  readonly version: number;
}

export interface ConsultaDeRequisiciones {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: string | null;
  readonly pendientes?: boolean;
}

/** Textos de los errores de requisiciones (SPEC-COM-002 §5.1; `ErroresDeCompras`). */
export const MENSAJES_REQUISICION: Readonly<Record<string, string>> = {
  'com.requisicion.sin_lineas': 'Agregue al menos un producto a la requisición.',
  'com.requisicion.ya_registrada':
    'Ya existe una requisición con ese identificador y otro contenido.',
  'com.requisicion.estado_no_valido':
    'La requisición ya está en atención, atendida, cancelada o rechazada: no admite esa operación.',
  'core.version_obsoleta':
    'Otra persona cambió esta requisición mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.',
};

const seg = encodeURIComponent;

/** Cliente de las requisiciones de COM (IT-402; SPEC-COM-002 §5.1). Toda escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class RequisicionesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/com/requisiciones`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, { ...MENSAJES_COM, ...MENSAJES_REQUISICION });
  }

  listar(c: ConsultaDeRequisiciones): Promise<ResultadoApi<Pagina<Requisicion>>> {
    return this.llamar(
      this.http.get<Pagina<Requisicion>>(this.base, {
        params: parametros(c, { estado: c.estado, pendientes: c.pendientes ? true : undefined }),
      }),
    );
  }

  obtener(id: string): Promise<ResultadoApi<Requisicion>> {
    return this.llamar(this.http.get<Requisicion>(`${this.base}/${seg(id)}`));
  }

  registrar(d: DatosDeRequisicionNueva, clave: string): Promise<ResultadoApi<Requisicion>> {
    return this.llamar(this.http.post<Requisicion>(this.base, d, conClave(clave)));
  }

  cancelar(id: string, d: AccionDeRequisicion, clave: string): Promise<ResultadoApi<Requisicion>> {
    return this.llamar(
      this.http.post<Requisicion>(`${this.base}/${seg(id)}/cancelar`, d, conClave(clave)),
    );
  }

  rechazar(id: string, d: AccionDeRequisicion, clave: string): Promise<ResultadoApi<Requisicion>> {
    return this.llamar(
      this.http.post<Requisicion>(`${this.base}/${seg(id)}/rechazar`, d, conClave(clave)),
    );
  }
}
