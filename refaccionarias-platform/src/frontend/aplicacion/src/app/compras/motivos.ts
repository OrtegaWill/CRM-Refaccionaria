import { computed, signal } from '@angular/core';
import type { ComprasServicio, ErrorDeApi, MotivoDeCompras } from '@nucleo/compras';
import type { OpcionSelector } from '@ui/pesados';

/**
 * Los motivos activos de un tipo del catálogo `motivos` (IT-038). Los valores son del negocio (duda N5): no se siembran ni se
 * proponen. Sin ninguno, la pantalla lo dice y no deja guardar; un error al leerlos se dice como error.
 */
export class MotivosDeCompras {
  readonly lista = signal<readonly MotivoDeCompras[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargado = signal(false);
  readonly opciones = computed<OpcionSelector[]>(() =>
    this.lista().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  readonly sinMotivos = computed(
    () => this.cargado() && this.error() === null && this.opciones().length === 0,
  );

  constructor(
    private readonly api: ComprasServicio,
    private readonly tipo: string,
  ) {
    void this.leer();
  }

  async leer(): Promise<void> {
    const r = await this.api.listarMotivos(this.tipo);
    this.cargado.set(true);
    if (r.ok) {
      this.lista.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }
}
