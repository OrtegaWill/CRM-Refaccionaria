import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { errorUi, type ErrorUi } from '../administracion/administracion.errores';
import type { Resultado } from '../administracion/administracion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import { CABECERA_IDEMPOTENCIA } from '../idempotencia/idempotencia';

/** Ámbito de una versión de la política de precios (SPEC-SYN-002 §8.5). */
export type AmbitoDeVersion = 'empresa' | 'automotriz';

/**
 * Una versión recibida que espera confirmación en esta sucursal (IT-704, `GET /syn/versiones/en-espera`).
 * `proporcionPct` ya viene en porcentaje (12.5 = 12.5 %). El servidor puede mandar `null` en los datos de la
 * medición: la pantalla dice «Sin dato».
 */
export interface VersionEnEspera {
  readonly ambito: AmbitoDeVersion;
  readonly numero: number;
  readonly proporcionPct: number | null;
  readonly preciosQueCambian: number | null;
  readonly preciosComparados: number | null;
  readonly enEsperaDesde: string | null;
}

export interface VersionesEnEspera {
  /** El umbral capturado en Parámetros; `null` si no se capturó (las versiones se aplican sin confirmar). */
  readonly umbralPct: number | null;
  readonly elementos: readonly VersionEnEspera[];
}

export interface VersionConfirmada {
  readonly ambito: AmbitoDeVersion;
  readonly numero: number;
  readonly estado: 'activa';
}

export interface VersionRechazada {
  readonly ambito: AmbitoDeVersion;
  readonly numero: number;
  readonly estado: 'rechazada';
  readonly motivo: string;
}

/** Largo máximo del motivo de rechazo (IT-704, `LargoMaximoDelMotivo`). */
export const LARGO_MAXIMO_DEL_MOTIVO = 500;

export const CODIGO_YA_NO_EN_ESPERA = 'syn.version.transicion_invalida';
export const MENSAJE_YA_NO_EN_ESPERA =
  'Ya no está en espera: llegó una más nueva o alguien la resolvió.';

const MENSAJES_POR_CODIGO: Readonly<Record<string, string>> = {
  [CODIGO_YA_NO_EN_ESPERA]: MENSAJE_YA_NO_EN_ESPERA,
  'syn.datos_invalidos': `Revisa los datos: el motivo es obligatorio y de ${LARGO_MAXIMO_DEL_MOTIVO} caracteres como máximo.`,
};

/** `errorUi` de CORE con los textos propios de estas rutas de SYN. */
export function errorDeVersiones(e: unknown): ErrorUi {
  const base = errorUi(e);
  const propio = base.codigo ? MENSAJES_POR_CODIGO[base.codigo] : undefined;
  return propio ? { ...base, mensaje: propio } : base;
}

async function llamar<T>(peticion: Promise<T>): Promise<Resultado<T>> {
  try {
    return { ok: true, valor: await peticion };
  } catch (e) {
    return { ok: false, error: errorDeVersiones(e) };
  }
}

/**
 * Versiones de la política de precios en espera de confirmación en la sucursal (IT-709; SPEC-SYN-002 §8.5;
 * DEC-284 y DEC-286). Una petición por método; empresa y sucursal salen de la sesión del servidor. Cada
 * POST lleva `Idempotency-Key`; el servicio no reintenta nada por su cuenta.
 */
@Injectable({ providedIn: 'root' })
export class VersionesEnEsperaServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/syn/versiones`;
  }

  private ruta(ambito: AmbitoDeVersion, numero: number, accion: 'confirmar' | 'rechazar'): string {
    return `${this.base}/${encodeURIComponent(ambito)}/${encodeURIComponent(String(numero))}/${accion}`;
  }

  /** `GET /syn/versiones/en-espera`. */
  consultar(): Promise<Resultado<VersionesEnEspera>> {
    return llamar(firstValueFrom(this.http.get<VersionesEnEspera>(`${this.base}/en-espera`)));
  }

  /** `POST /syn/versiones/{ambito}/{numero}/confirmar` con cuerpo `{}`. */
  confirmar(
    ambito: AmbitoDeVersion,
    numero: number,
    clave: string,
  ): Promise<Resultado<VersionConfirmada>> {
    return llamar(
      firstValueFrom(
        this.http.post<VersionConfirmada>(
          this.ruta(ambito, numero, 'confirmar'),
          {},
          { headers: { [CABECERA_IDEMPOTENCIA]: clave } },
        ),
      ),
    );
  }

  /** `POST /syn/versiones/{ambito}/{numero}/rechazar` con cuerpo `{ motivo }`. */
  rechazar(
    ambito: AmbitoDeVersion,
    numero: number,
    motivo: string,
    clave: string,
  ): Promise<Resultado<VersionRechazada>> {
    return llamar(
      firstValueFrom(
        this.http.post<VersionRechazada>(
          this.ruta(ambito, numero, 'rechazar'),
          { motivo },
          { headers: { [CABECERA_IDEMPOTENCIA]: clave } },
        ),
      ),
    );
  }
}
