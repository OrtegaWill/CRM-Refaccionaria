import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ENTORNO } from '@nucleo';
import { llamarApi, type ResultadoApi } from '@nucleo/comun/llamar-api';

/** Una opción que ofrece el módulo dueño del registro al que apunta un parámetro: el identificador va escondido, la persona ve el nombre. */
export interface OpcionDeReferencia {
  readonly id: string;
  readonly nombre: string;
}

/** Un tipo de motivo que declara un módulo (IT-062). */
export interface TipoDeMotivo {
  readonly clave: string;
  readonly nombre: string;
}

/**
 * Lo que las pantallas de administración piden a CORE para elegir por nombre (IT-062; SPEC-CORE-002 §5.1): las opciones de un parámetro
 * que apunta a un registro, y los tipos de motivo que declaran los módulos. Solo lectura.
 */
@Injectable({ providedIn: 'root' })
export class ReferenciasServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  opcionesDeParametro(
    codigo: string,
    nivel?: string,
  ): Promise<ResultadoApi<{ datos: readonly OpcionDeReferencia[] }>> {
    const params = nivel ? new HttpParams().set('nivel', nivel) : undefined;
    return llamarApi(
      this.http.get<{ datos: readonly OpcionDeReferencia[] }>(
        `${this.entorno.urlApi}/core/parametros/${encodeURIComponent(codigo)}/opciones`,
        { params },
      ),
    );
  }

  tiposDeMotivo(): Promise<ResultadoApi<{ datos: readonly TipoDeMotivo[] }>> {
    return llamarApi(
      this.http.get<{ datos: readonly TipoDeMotivo[] }>(
        `${this.entorno.urlApi}/core/tipos-de-motivo`,
      ),
    );
  }
}

/** Lo que se dice de un valor guardado cuyo nombre no se tiene: nunca se muestra el identificador (IT-062, criterio 2). */
export const TEXTO_DE_REFERENCIA = {
  noDisponible: 'Ya no está disponible',
  consultando: 'Consultando el nombre…',
  sinLeer: 'No se pudo leer el nombre',
} as const;

/** A qué se refieren las claves que hoy conoce la pantalla, para decir qué falta y dónde se crea. Una clave que no está aquí se trata con el texto genérico. */
export const REFERENCIAS_CONOCIDAS: Readonly<Record<string, { objeto: string; donde: string }>> = {
  'inv.almacen': { objeto: 'almacén', donde: 'Existencias → Almacenes' },
  'inv.almacen_no_vendible': { objeto: 'almacén no vendible', donde: 'Existencias → Almacenes' },
  'cat.lista_precio': { objeto: 'lista de precios', donde: 'Catálogo → Listas de precios' },
};
