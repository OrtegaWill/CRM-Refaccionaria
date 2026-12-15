import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import type { NivelDelPortal } from './portal.tipos';

/** Ruta base del portal (SPEC-SYN-003 §6). Solo a ella se le manda la marca. */
export const URL_DEL_PORTAL = new InjectionToken<string>('URL_DEL_PORTAL', {
  providedIn: 'root',
  factory: () => '/api/v1/portal',
});

/** Reloj en milisegundos; las pruebas lo sustituyen para la espera de `Retry-After`. */
export const RELOJ_DEL_PORTAL = new InjectionToken<() => number>('RELOJ_DEL_PORTAL', {
  providedIn: 'root',
  factory: () => () => Date.now(),
});

/** Encabezado de la marca contra peticiones de otros sitios (`RutasDelPortal.EncabezadoMarca`). */
export const ENCABEZADO_MARCA = 'X-Marca-Portal';

export type MotivoDeSalida = 'requerida' | 'marca' | 'salio';

/** Lo que la pantalla marco debe hacer tras un cambio que no pidió el usuario (sesión perdida o sin segundo factor). */
export interface Redireccion {
  readonly destino: 'entrar' | 'segundo-factor';
  readonly vez: number;
}

/**
 * Estado de la sesión del portal en esta pestaña (SPEC-SYN-003 §8.2). No usa la sesión de la sucursal.
 * - La sesión va en la credencial `HttpOnly` que pone el servidor: ningún guion la lee.
 * - La marca llega al entrar, al pasar el segundo factor y al arrancar (`GET /sesiones/actual`, IT-645); vive **en
 *   memoria**: al recargar se pide otra vez al servidor. Nada de esto va al almacenamiento del navegador ni a la dirección.
 * - La espera de un 429 se cuenta con `Retry-After`; antes no se reenvía.
 * - `portal.sesion.confirmar` abre una sola confirmación del segundo factor; quien la pidió reintenta al confirmarse.
 */
@Injectable({ providedIn: 'root' })
export class SesionDelPortal {
  private readonly reloj = inject(RELOJ_DEL_PORTAL);
  private marcaActual: string | null = null;
  private vez = 0;
  private esperaHastaMs = 0;
  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private resolverConfirmacion: ((confirmada: boolean) => void) | null = null;
  private confirmacion: Promise<boolean> | null = null;

  readonly nivel = signal<NivelDelPortal>('fuera');
  readonly motivo = signal<MotivoDeSalida | null>(null);
  readonly redireccion = signal<Redireccion | null>(null);
  /** Hay una espera de `Retry-After` en curso (para deshabilitar el envío en pantalla). */
  readonly enEspera = signal(false);
  /** Hay una acción esperando a que se repita el segundo factor. */
  readonly confirmando = signal(false);

  marca(): string | null {
    return this.marcaActual;
  }

  /** Contraseña aceptada: falta el segundo factor. */
  entro(marca: string): void {
    this.marcaActual = marca;
    this.motivo.set(null);
    this.nivel.set('contrasena');
  }

  /** Segundo factor pasado o repetido: el servidor cambió el identificador y la marca. */
  completo(marca: string): void {
    this.marcaActual = marca;
    this.nivel.set('completa');
    this.terminarConfirmacion(true);
  }

  /**
   * Al arrancar (IT-645): la sesión de la cookie vuelve a esta pestaña sin aviso. Sin sesión se queda «fuera» y sin
   * motivo: la primera visita no es una sesión que terminó.
   */
  restaurar(
    actual: { readonly marca: string; readonly nivel: 'contrasena' | 'completa' } | null,
  ): void {
    if (this.nivel() !== 'fuera') return;
    this.motivo.set(null);
    if (!actual) return;
    this.marcaActual = actual.marca;
    this.nivel.set(actual.nivel);
  }

  /** La sesión terminó (salir, `portal.sesion.requerida` o marca rechazada). */
  perder(motivo: MotivoDeSalida): void {
    const estaba = this.nivel() !== 'fuera';
    this.marcaActual = null;
    this.nivel.set('fuera');
    this.motivo.set(motivo);
    this.terminarConfirmacion(false);
    if (estaba && motivo !== 'salio') this.redireccion.set({ destino: 'entrar', vez: ++this.vez });
  }

  /** El servidor dice que falta el segundo factor: la sesión baja a «solo contraseña». */
  faltaSegundoFactor(): void {
    if (this.nivel() !== 'completa') return;
    this.nivel.set('contrasena');
    this.terminarConfirmacion(false);
    this.redireccion.set({ destino: 'segundo-factor', vez: ++this.vez });
  }

  /** 429: no se reenvía antes de `segundos`. */
  esperar(segundos: number): void {
    this.esperaHastaMs = Math.max(this.esperaHastaMs, this.reloj() + segundos * 1000);
    this.enEspera.set(true);
    if (this.temporizador) clearTimeout(this.temporizador);
    this.temporizador = setTimeout(
      () => {
        this.temporizador = null;
        this.enEspera.set(this.segundosDeEspera() > 0);
      },
      Math.max(0, this.esperaHastaMs - this.reloj()),
    );
  }

  /** Segundos que faltan de la espera; 0 si ya se puede enviar. */
  segundosDeEspera(): number {
    const resta = this.esperaHastaMs - this.reloj();
    return resta > 0 ? Math.ceil(resta / 1000) : 0;
  }

  /** Pide repetir el segundo factor. Varias peticiones a la vez comparten la misma confirmación. */
  pedirConfirmacion(): Promise<boolean> {
    if (this.nivel() !== 'completa') return Promise.resolve(false);
    if (this.confirmacion) return this.confirmacion;
    this.confirmacion = new Promise<boolean>((resolver) => (this.resolverConfirmacion = resolver));
    this.confirmando.set(true);
    return this.confirmacion;
  }

  /** El usuario no quiso repetir el segundo factor: la acción no se reintenta. */
  cancelarConfirmacion(): void {
    this.terminarConfirmacion(false);
  }

  private terminarConfirmacion(confirmada: boolean): void {
    const resolver = this.resolverConfirmacion;
    this.resolverConfirmacion = null;
    this.confirmacion = null;
    this.confirmando.set(false);
    resolver?.(confirmada);
  }
}
