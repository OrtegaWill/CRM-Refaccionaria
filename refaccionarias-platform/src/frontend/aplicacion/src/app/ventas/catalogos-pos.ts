import { Injectable, computed, inject, signal } from '@angular/core';
import { PosServicio } from '@nucleo/pos';
import type { ErrorDeApi, FormaDePago, MotivoDeCaja } from '@nucleo/pos';

export const MENSAJE_SIN_FORMAS_DE_PAGO =
  'Todavía no hay formas de pago configuradas. Pide al administrador que las dé de alta en Administración, Catálogos, Formas de pago. Sin ellas no se puede cobrar.';
export const MENSAJE_SIN_MOTIVOS_DE_CAJA =
  'Todavía no hay motivos de movimiento de caja configurados. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.';

/**
 * Formas de pago del catálogo de CORE (IT-033, criterio 7). Los valores son del negocio (SPEC-VEN-001, duda 9): ninguno se
 * siembra ni se propone. Sin formas activas, la pantalla lo dice y no deja cobrar.
 */
@Injectable({ providedIn: 'root' })
export class FormasDePago {
  private readonly api = inject(PosServicio);
  private promesa: Promise<void> | null = null;

  readonly lista = signal<readonly FormaDePago[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargado = signal(false);
  /** Ya se leyeron y no hay ninguna activa. */
  readonly sinFormas = computed(
    () => this.cargado() && this.error() === null && this.lista().length === 0,
  );

  asegurar(): Promise<void> {
    this.promesa ??= this.leer();
    return this.promesa;
  }

  /** Vuelve a leer (después de un error). */
  recargar(): Promise<void> {
    this.promesa = null;
    return this.asegurar();
  }

  /** Una forma de pago es efectivo solo si el catálogo lo dice: el cambio solo sale de ahí. */
  esEfectivo(f: FormaDePago): boolean {
    return f.tipo === 'efectivo';
  }

  private async leer(): Promise<void> {
    const r = await this.api.listarFormasDePago();
    this.cargado.set(true);
    if (r.ok) {
      this.lista.set(r.valor);
      this.error.set(null);
      // Sin ninguno no se da por leído para siempre: en cuanto los den de alta, la siguiente pantalla los ve.
      if (r.valor.length === 0) this.promesa = null;
    } else {
      this.error.set(r.error);
      this.promesa = null;
    }
  }
}

/** Motivos de movimiento de caja: valores del negocio, sin sembrar (SPEC-POS-001, duda N7). */
@Injectable({ providedIn: 'root' })
export class MotivosDeCaja {
  private readonly api = inject(PosServicio);
  private promesa: Promise<void> | null = null;

  readonly lista = signal<readonly MotivoDeCaja[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargado = signal(false);
  readonly opciones = computed(() =>
    this.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  readonly sinMotivos = computed(
    () => this.cargado() && this.error() === null && this.lista().length === 0,
  );

  asegurar(): Promise<void> {
    this.promesa ??= this.leer();
    return this.promesa;
  }

  /** Vuelve a leer (después de un error o si no había ninguno). */
  recargar(): Promise<void> {
    this.promesa = null;
    return this.asegurar();
  }

  private async leer(): Promise<void> {
    const r = await this.api.listarMotivosDeCaja();
    this.cargado.set(true);
    if (r.ok) {
      this.lista.set(r.valor);
      this.error.set(null);
      // Sin ninguno no se da por leído para siempre: en cuanto los den de alta, la siguiente pantalla los ve.
      if (r.valor.length === 0) this.promesa = null;
    } else {
      this.error.set(r.error);
      this.promesa = null;
    }
  }
}
