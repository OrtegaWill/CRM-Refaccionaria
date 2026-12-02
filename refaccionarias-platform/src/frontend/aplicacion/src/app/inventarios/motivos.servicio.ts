import { Injectable, computed, inject, signal } from '@angular/core';
import { ControlServicio } from '@nucleo/control';
import type { ElementoDeCatalogo } from '@nucleo/control';
import type { ErrorDeApi } from '@nucleo/inventarios';

/**
 * Motivos del catálogo `motivos` de CORE (BR-INV-003): los movimientos manuales y los ajustes llevan uno. Los valores
 * son del negocio (duda N4): no se siembran ni se proponen. Sin ninguno, las pantallas lo dicen y no dejan guardar.
 */
@Injectable({ providedIn: 'root' })
export class MotivosDeInv {
  private readonly api = inject(ControlServicio);
  private promesa: Promise<void> | null = null;

  readonly lista = signal<readonly ElementoDeCatalogo[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargado = signal(false);
  readonly opciones = computed(() =>
    this.lista()
      .filter((m) => m.activo)
      .map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  /** Ya se leyeron y no hay ninguno activo. */
  readonly sinMotivos = computed(
    () => this.cargado() && this.error() === null && this.opciones().length === 0,
  );

  asegurar(): Promise<void> {
    this.promesa ??= this.leer();
    return this.promesa;
  }

  private async leer(): Promise<void> {
    const r = await this.api.listarCatalogo('motivos', { pagina: 1, tamano: 200, activo: true });
    this.cargado.set(true);
    if (r.ok) {
      this.lista.set(r.valor.datos);
      this.error.set(null);
    } else {
      this.error.set(r.error);
      this.promesa = null;
    }
  }
}

export const MENSAJE_SIN_MOTIVOS =
  'Todavía no hay motivos configurados. Pide al administrador que los dé de alta en Administración, Catálogos, Motivos.';
