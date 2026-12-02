import { Injectable } from '@angular/core';

/**
 * Idempotencia en el cliente (IT-020, alcance 3; SPEC-CORE-002 §5.1 y §6.3; regla dura 11).
 *
 * Toda escritura que crea o cambia un documento lleva el encabezado `Idempotency-Key`, un texto de 1
 * a 64 caracteres. La clave es estable por **intento lógico**: el mismo intento reutiliza la clave
 * en los reintentos (corte de red, 5xx) y en el reenvío después de autorizar; una operación nueva, o
 * el mismo intento con otro cuerpo, usa una clave nueva. El servidor devuelve la respuesta guardada
 * para la misma clave con el mismo cuerpo y responde 422 `core.idempotencia.cuerpo_distinto` si la
 * clave se reutilizó con otro cuerpo.
 *
 * Pensado para que lo usen también las pantallas de venta y caja: no depende de CORE ni de la API.
 */
export const CABECERA_IDEMPOTENCIA = 'Idempotency-Key';
export const CODIGO_CUERPO_DISTINTO = 'core.idempotencia.cuerpo_distinto';
/** Largo máximo de la clave que acepta el servidor. */
export const LARGO_MAXIMO_DE_CLAVE = 64;

/** Una clave nueva: un identificador aleatorio (de 36 caracteres, dentro del límite de 64). */
export function claveNueva(): string {
  const uuid = globalThis.crypto?.randomUUID?.();
  if (uuid) return uuid;
  const azar = Array.from({ length: 4 }, () => Math.random().toString(36).slice(2, 10)).join('');
  return `k-${Date.now().toString(36)}-${azar}`.slice(0, LARGO_MAXIMO_DE_CLAVE);
}

/**
 * Huella corta (cyrb53) del cuerpo: el intento solo necesita saber si el cuerpo cambió, y no debe
 * conservar su contenido (puede llevar la contraseña de un autorizador, IT-020 criterio 3).
 */
function huellaDe(valor: unknown): string {
  const texto = JSON.stringify(valor ?? null) ?? 'null';
  let h1 = 0xdeadbeef;
  let h2 = 0x41c6ce57;
  for (let i = 0; i < texto.length; i++) {
    const c = texto.charCodeAt(i);
    h1 = Math.imul(h1 ^ c, 2654435761);
    h2 = Math.imul(h2 ^ c, 1597334677);
  }
  h1 = Math.imul(h1 ^ (h1 >>> 16), 2246822507) ^ Math.imul(h2 ^ (h2 >>> 13), 3266489909);
  h2 = Math.imul(h2 ^ (h2 >>> 16), 2246822507) ^ Math.imul(h1 ^ (h1 >>> 13), 3266489909);
  return `${texto.length}:${(h2 >>> 0).toString(36)}${(h1 >>> 0).toString(36)}`;
}

/** Lo mínimo que se necesita saber del resultado de una llamada para decidir qué pasa con la clave. */
export interface ResultadoConClase {
  readonly ok: boolean;
  readonly error?: { readonly clase: string; readonly codigo?: string };
}

/**
 * Clases de error tras las cuales conviene reintentar con la MISMA clave: no hubo respuesta
 * definitiva del servidor (red, falla) o la sesión se estaba renovando. Cualquier otra respuesta es
 * definitiva y el servidor la guarda con su clave: repetir el cuerpo con la misma clave devolvería la
 * misma respuesta, así que la siguiente operación usa una clave nueva.
 */
const CLASES_PARA_REINTENTAR = new Set(['sin-red', 'servidor', 'sesion']);

/** 409: el envío original sigue corriendo con esa clave; la clave se conserva (no es una respuesta definitiva). */
export const CODIGO_EN_PROCESO = 'core.idempotencia.en_proceso';

/** Un intento lógico: guarda la clave y el cuerpo con el que se usó. */
export class IntentoLogico {
  private clave: string | null = null;
  private huella: string | null = null;

  /**
   * La clave para enviar este cuerpo: la misma del intento si el cuerpo no cambió (reintento) y una
   * nueva si cambió (otra operación; reutilizarla daría `cuerpo_distinto`).
   */
  clavePara(cuerpo: unknown): string {
    const huella = huellaDe(cuerpo);
    if (this.clave === null || this.huella !== huella) {
      this.clave = claveNueva();
      this.huella = huella;
    }
    return this.clave;
  }

  /** La clave vigente, si ya se usó; `null` si el intento no ha enviado nada. */
  get vigente(): string | null {
    return this.clave;
  }

  /** La operación terminó (bien o con una respuesta definitiva): la siguiente es otra y usa clave nueva. */
  terminar(): void {
    this.clave = null;
    this.huella = null;
  }

  /**
   * Envía `cuerpo` con la clave del intento y ajusta la clave según el resultado:
   * - correcto o rechazo definitivo: el intento termina (la siguiente operación, clave nueva);
   * - red, falla del servidor o sesión: la clave se conserva para el reintento;
   * - 422 `cuerpo_distinto`: la clave se reutilizó con otro cuerpo (por ejemplo, otra pestaña); se
   *   descarta y se reenvía **una vez** con una clave nueva.
   */
  async ejecutar<R extends ResultadoConClase>(
    cuerpo: unknown,
    llamada: (clave: string) => Promise<R>,
  ): Promise<R> {
    let r = await llamada(this.clavePara(cuerpo));
    if (!r.ok && r.error?.codigo === CODIGO_CUERPO_DISTINTO) {
      this.terminar();
      r = await llamada(this.clavePara(cuerpo));
    }
    if (
      r.ok ||
      !(CLASES_PARA_REINTENTAR.has(r.error?.clase ?? '') || r.error?.codigo === CODIGO_EN_PROCESO)
    )
      this.terminar();
    return r;
  }
}

/** Fábrica de intentos, para inyectarla donde se necesite. */
@Injectable({ providedIn: 'root' })
export class IdempotenciaServicio {
  nuevoIntento(): IntentoLogico {
    return new IntentoLogico();
  }
}

/** ¿El error de la API es el 422 `cuerpo_distinto`? */
export function esCuerpoDistinto(codigo: string | undefined): boolean {
  return codigo === CODIGO_CUERPO_DISTINTO;
}
