import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '@nucleo/administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '@nucleo/comun/llamar-api';
import { MENSAJES_COM } from '@nucleo/compras';
import { ENTORNO } from '@nucleo/configuracion/entorno';

export interface LineaDeCotizacion {
  readonly id: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidad: number;
  readonly requisicionLineaId: string | null;
  /** Solo con `cat.costo.consultar`; sin él el servidor lo omite. */
  readonly costoUnitario?: number;
}

export interface Cotizacion {
  readonly id: string;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  readonly requisicionId: string | null;
  readonly referenciaProveedor: string | null;
  readonly fecha: string;
  readonly vigenteHasta: string | null;
  readonly plazoEntregaDias: number | null;
  readonly moneda: string;
  readonly descartada: boolean;
  readonly vencida: boolean;
  readonly lineas: readonly LineaDeCotizacion[];
  readonly registro: { readonly id: string; readonly nombre: string };
  readonly creadoEn: string;
  readonly version: number;
}

export interface LineaDeCotizacionNueva {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly costoUnitario: number;
  readonly requisicionLineaId?: string;
}

export interface DatosDeCotizacionNueva {
  readonly cotizacionId: string;
  readonly proveedorId: string;
  readonly requisicionId?: string;
  readonly referenciaProveedor?: string;
  readonly fecha: string;
  readonly vigenteHasta?: string;
  readonly plazoEntregaDias?: number;
  readonly lineas: readonly LineaDeCotizacionNueva[];
}

/** Un renglón de la comparación: solo marca el menor costo y el menor plazo; no elige (DN-05). */
export interface RenglonDeComparacion {
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly proveedor: { readonly id: string; readonly nombre: string };
  readonly cotizacionId: string;
  readonly costoUnitario: number;
  readonly plazoEntregaDias: number | null;
  readonly vigenteHasta: string | null;
  readonly menorCosto: boolean;
  readonly menorPlazo: boolean;
}

export interface Comparacion {
  readonly renglones: readonly RenglonDeComparacion[];
  readonly vencidas: readonly RenglonDeComparacion[];
}

export interface ConsultaDeCotizaciones {
  readonly pagina: number;
  readonly tamano: number;
  readonly proveedorId?: string | null;
  readonly requisicionId?: string | null;
  readonly conceptoId?: string | null;
  readonly vigentes?: boolean;
}

/** Textos de los errores de cotizaciones (SPEC-COM-002 §5.2). */
export const MENSAJES_COTIZACION: Readonly<Record<string, string>> = {
  'com.cotizacion_proveedor.ya_registrada':
    'Ya existe una cotización con ese identificador y otro contenido.',
  'com.cotizacion_proveedor.estado_no_valido': 'La cotización ya está descartada.',
  'core.version_obsoleta':
    'Otra persona cambió esta cotización mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.',
};

const seg = encodeURIComponent;

/** Cliente de las cotizaciones de proveedor (IT-402; SPEC-COM-002 §5.2). Todo pide `cat.costo.consultar` en el servidor. */
@Injectable({ providedIn: 'root' })
export class CotizacionesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/com/cotizaciones-proveedor`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, { ...MENSAJES_COM, ...MENSAJES_COTIZACION });
  }

  listar(c: ConsultaDeCotizaciones): Promise<ResultadoApi<Pagina<Cotizacion>>> {
    return this.llamar(
      this.http.get<Pagina<Cotizacion>>(this.base, {
        params: parametros(c, {
          proveedorId: c.proveedorId,
          requisicionId: c.requisicionId,
          conceptoId: c.conceptoId,
          vigentes: c.vigentes ? true : undefined,
        }),
      }),
    );
  }

  obtener(id: string): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(this.http.get<Cotizacion>(`${this.base}/${seg(id)}`));
  }

  registrar(d: DatosDeCotizacionNueva, clave: string): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(this.http.post<Cotizacion>(this.base, d, conClave(clave)));
  }

  descartar(id: string, version: number, clave: string): Promise<ResultadoApi<Cotizacion>> {
    return this.llamar(
      this.http.post<Cotizacion>(`${this.base}/${seg(id)}/descartar`, { version }, conClave(clave)),
    );
  }

  comparar(c: {
    requisicionId?: string | null;
    conceptoId?: string | null;
  }): Promise<ResultadoApi<Comparacion>> {
    return this.llamar(
      this.http.get<Comparacion>(`${this.base}/comparacion`, {
        params: new HttpParams({
          fromObject: {
            ...(c.requisicionId ? { requisicionId: c.requisicionId } : {}),
            ...(c.conceptoId ? { conceptoId: c.conceptoId } : {}),
          },
        }),
      }),
    );
  }
}
