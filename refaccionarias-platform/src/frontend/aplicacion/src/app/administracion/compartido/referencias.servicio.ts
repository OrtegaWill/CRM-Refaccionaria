import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ENTORNO } from '@nucleo';
import type { Parametro } from '@nucleo/control';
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

/** Textos de los dos rechazos nuevos de IT-062 (el catálogo central de mensajes no está en la reserva de esta iteración). */
export const MENSAJES_DE_REFERENCIA: Readonly<Record<string, string>> = {
  'core.parametro.referencia_invalida':
    'Eso ya no está disponible: no existe, está inactivo o es de otra empresa o sucursal. Elige otro de la lista.',
  'core.catalogo.tipo_no_declarado': 'Elige un tipo de la lista: ningún módulo usa ese.',
};

/**
 * Lo que las pantallas de administración piden a CORE para elegir por nombre (IT-062; SPEC-CORE-002 §5.1): las opciones de un parámetro
 * que apunta a un registro, y los tipos de motivo que declaran los módulos. Solo lectura.
 */
@Injectable({ providedIn: 'root' })
export class ReferenciasServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  opcionesDeParametro(codigo: string, nivel?: string): Promise<ResultadoApi<{ datos: readonly OpcionDeReferencia[] }>> {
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
      this.http.get<{ datos: readonly TipoDeMotivo[] }>(`${this.entorno.urlApi}/core/tipos-de-motivo`),
    );
  }
}

/** A qué se refieren las claves que hoy conoce la pantalla, para decir qué falta y dónde se crea. Una clave que no está aquí se trata con el texto genérico. */
export const REFERENCIAS_CONOCIDAS: Readonly<Record<string, { objeto: string; donde: string }>> = {
  'inv.almacen': { objeto: 'almacén', donde: 'Existencias → Almacenes' },
  'cat.lista_precio': { objeto: 'lista de precios', donde: 'Catálogo → Listas de precios' },
};

/** Cambia el texto de un error por el propio de IT-062 cuando su código es uno de los dos nuevos. */
export function conMensajePropio<E extends { codigo?: string; mensaje: string }>(error: E): E {
  const propio = error.codigo ? MENSAJES_DE_REFERENCIA[error.codigo] : undefined;
  return propio ? { ...error, mensaje: propio } : error;
}

/** Un parámetro tal como lo manda el servidor desde IT-062: `referencia` es la clave opaca de lo que elige (nula si es un valor común). */
export type ParametroConReferencia = Parametro & { readonly referencia?: string | null };
