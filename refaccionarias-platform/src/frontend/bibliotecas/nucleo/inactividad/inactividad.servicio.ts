import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, effect, inject } from '@angular/core';
import { ENTORNO } from '../configuracion/entorno';
import { SesionServicio } from '../sesion/sesion.servicio';

/** Lo que cuenta como actividad del usuario. */
export const EVENTOS_DE_ACTIVIDAD = [
  'pointerdown',
  'pointermove',
  'keydown',
  'wheel',
  'touchstart',
] as const;

/**
 * Bloqueo por inactividad (CP-CORE-53; SPEC-CORE-001). Con la sesión activa cuenta el tiempo sin
 * actividad; al cumplirse los minutos del entorno, bloquea la pantalla. No cierra la sesión ni
 * destruye nada: lo capturado queda en su sitio. Los minutos son un valor de prueba del entorno.
 *
 * Se compara contra la hora de la última actividad, no solo contra un temporizador, para que una
 * suspensión del equipo no deje la pantalla abierta más de lo debido.
 */
@Injectable({ providedIn: 'root' })
export class InactividadServicio {
  private readonly documento = inject(DOCUMENT);
  private readonly sesion = inject(SesionServicio);
  private readonly limiteMs = inject(ENTORNO).minutosInactividad * 60_000;

  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private ultimaActividad = 0;
  private escuchando = false;
  private readonly alActuar = () => (this.ultimaActividad = Date.now());

  constructor() {
    effect(() => {
      if (this.sesion.estado() === 'activa' && this.limiteMs > 0) this.armar();
      else this.desarmar();
    });
    inject(DestroyRef).onDestroy(() => this.desarmar());
  }

  private armar(): void {
    if (this.escuchando) return;
    this.escuchando = true;
    this.ultimaActividad = Date.now();
    for (const nombre of EVENTOS_DE_ACTIVIDAD) {
      this.documento.addEventListener(nombre, this.alActuar, { capture: true, passive: true });
    }
    this.esperar(this.limiteMs);
  }

  private desarmar(): void {
    if (!this.escuchando) return;
    this.escuchando = false;
    for (const nombre of EVENTOS_DE_ACTIVIDAD) {
      this.documento.removeEventListener(nombre, this.alActuar, { capture: true });
    }
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
  }

  private esperar(ms: number): void {
    this.temporizador = setTimeout(() => {
      this.temporizador = null;
      const falta = this.limiteMs - (Date.now() - this.ultimaActividad);
      if (falta > 0) this.esperar(falta);
      else {
        this.sesion.bloquear();
        this.desarmar();
      }
    }, ms);
  }
}
