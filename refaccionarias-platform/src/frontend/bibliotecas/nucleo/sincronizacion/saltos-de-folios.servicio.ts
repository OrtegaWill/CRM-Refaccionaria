import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { errorUi, type ErrorUi } from '../administracion/administracion.errores';
import type { Resultado } from '../administracion/administracion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import { CABECERA_IDEMPOTENCIA } from '../idempotencia/idempotencia';

/** Estado de una propuesta de salto de folios (SPEC-SYN-002 §8.9; IT-1324). */
export type EstadoDeSalto = 'pendiente' | 'firmado' | 'usado' | 'sustituido';

/** Los folios que se saltan en una serie, con los dos extremos incluidos. */
export interface SerieSaltada {
  readonly tipoDocumento: string;
  readonly desde: number;
  readonly hasta: number;
}

export interface SaltoDeFolios {
  readonly id: string;
  readonly estado: EstadoDeSalto;
  readonly creadoEn: string;
  readonly totalFolios: number;
  readonly series: readonly SerieSaltada[];
  readonly solicitadoPor: string | null;
  readonly firmadoPor: string | null;
  readonly firmadoEn: string | null;
  readonly usadoEn: string | null;
  readonly operador: string | null;
}

export interface SaltosDeFolios {
  readonly elementos: readonly SaltoDeFolios[];
}

/** Largo máximo del motivo (IT-1324, `SaltosDeFolios.TopeDelMotivo`). */
export const LARGO_MAXIMO_DEL_MOTIVO_DE_SALTO = 300;

export const CODIGO_SALTO_YA_NO_PENDIENTE = 'syn.salto_folios.transicion_invalida';
export const MENSAJE_SALTO_YA_NO_PENDIENTE =
  'El salto ya no está pendiente de firma: alguien lo firmó, ya se aplicó o lo reemplazó otro.';

/** `errorUi` de CORE con el texto propio de la firma del salto. */
export function errorDeSaltos(e: unknown): ErrorUi {
  const base = errorUi(e);
  return base.codigo === CODIGO_SALTO_YA_NO_PENDIENTE
    ? { ...base, mensaje: MENSAJE_SALTO_YA_NO_PENDIENTE }
    : base;
}

async function llamar<T>(peticion: Promise<T>): Promise<Resultado<T>> {
  try {
    return { ok: true, valor: await peticion };
  } catch (e) {
    return { ok: false, error: errorDeSaltos(e) };
  }
}

/**
 * Saltos de folios de una restauración en la sucursal (IT-1324; SPEC-SYN-002 §8.9, DEC-346 y DEC-348).
 * Una petición por método; empresa y sucursal salen de la sesión del servidor. La firma lleva
 * `Idempotency-Key`; el 428 lo atiende el interceptor de autorización, que reenvía con `autorizacionId`.
 */
@Injectable({ providedIn: 'root' })
export class SaltosDeFoliosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/syn/saltos-de-folios`;
  }

  /** `GET /syn/saltos-de-folios`. */
  consultar(): Promise<Resultado<SaltosDeFolios>> {
    return llamar(firstValueFrom(this.http.get<SaltosDeFolios>(this.base)));
  }

  /** `POST /syn/saltos-de-folios/{id}/firma` con cuerpo `{ motivo }`. */
  pedirFirma(id: string, motivo: string, clave: string): Promise<Resultado<SaltoDeFolios>> {
    return llamar(
      firstValueFrom(
        this.http.post<SaltoDeFolios>(
          `${this.base}/${encodeURIComponent(id)}/firma`,
          { motivo },
          { headers: { [CABECERA_IDEMPOTENCIA]: clave } },
        ),
      ),
    );
  }
}
