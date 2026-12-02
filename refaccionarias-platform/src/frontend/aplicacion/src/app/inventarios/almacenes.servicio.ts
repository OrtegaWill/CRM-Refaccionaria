import { Injectable, computed, inject, signal } from '@angular/core';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Almacen, ErrorDeApi } from '@nucleo/inventarios';

/**
 * Los almacenes de la sucursal, leídos una vez por sesión de la pantalla y compartidos por los selectores y por las
 * tablas que solo traen el `almacenId` (IT-030). Un almacén nuevo o editado invalida la copia. Los almacenes reales del
 * negocio no se siembran: sin ninguno, las pantallas lo dicen.
 */
@Injectable({ providedIn: 'root' })
export class AlmacenesDeInv {
  private readonly api = inject(InventariosServicio);
  private promesa: Promise<void> | null = null;

  readonly lista = signal<readonly Almacen[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargando = signal(false);
  readonly activos = computed(() => this.lista().filter((a) => a.activo));
  private readonly porId = computed(() => new Map(this.lista().map((a) => [a.id, a])));

  /** Pide los almacenes si aún no se han pedido. */
  asegurar(): Promise<void> {
    this.promesa ??= this.leer();
    return this.promesa;
  }

  /** Vuelve a pedirlos (después de crear o editar uno). */
  invalidar(): Promise<void> {
    this.promesa = null;
    return this.asegurar();
  }

  /** `clave · nombre` del almacén; el identificador si aún no se conoce. */
  nombre(id: string | null | undefined): string {
    if (!id) return '';
    const a = this.porId().get(id);
    return a ? `${a.clave} · ${a.nombre}` : id;
  }

  private async leer(): Promise<void> {
    this.cargando.set(true);
    const r = await this.api.listarAlmacenes({ pagina: 1, tamano: 200 });
    this.cargando.set(false);
    if (r.ok) {
      this.lista.set(r.valor.datos);
      this.error.set(null);
    } else {
      this.error.set(r.error);
      this.promesa = null;
    }
  }
}
