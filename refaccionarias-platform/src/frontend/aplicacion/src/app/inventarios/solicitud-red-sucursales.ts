import {
  ChangeDetectionStrategy,
  Component,
  Injectable,
  computed,
  inject,
  input,
  model,
  signal,
} from '@angular/core';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, SucursalDeRed } from '@nucleo/inventarios';
import { Aviso, Boton } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';

/**
 * Las otras sucursales activas de la empresa (SPEC-INV-003 §5.1; `GET /inv/sucursales-red`, pendiente de IT-463): solo
 * id y nombre. Se leen una vez por sesión de la pantalla; un error se dice y deja reintentar. Nunca se muestran datos
 * fiscales ni de contacto: el contrato no los trae.
 */
@Injectable({ providedIn: 'root' })
export class SucursalesDeRed {
  private readonly api = inject(InventariosServicio);
  private promesa: Promise<void> | null = null;

  readonly lista = signal<readonly SucursalDeRed[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargando = signal(false);
  /** Ya se leyó con éxito (distingue «no hay otras sucursales» de «aún no se sabe»). */
  readonly leida = signal(false);
  private readonly porId = computed(() => new Map(this.lista().map((s) => [s.id, s.nombre])));

  asegurar(): Promise<void> {
    this.promesa ??= this.leer();
    return this.promesa;
  }

  /** Vuelve a pedirlas (reintento tras un error). */
  reintentar(): Promise<void> {
    this.promesa = null;
    return this.asegurar();
  }

  /** El nombre de la sucursal; el identificador si aún no se conoce. */
  nombre(id: string | null | undefined): string {
    if (!id) return '';
    return this.porId().get(id) ?? id;
  }

  private async leer(): Promise<void> {
    this.cargando.set(true);
    const r = await this.api.listarSucursalesDeRed();
    this.cargando.set(false);
    if (r.ok) {
      this.lista.set(r.valor);
      this.error.set(null);
      this.leida.set(true);
    } else {
      this.error.set(r.error);
      this.promesa = null;
    }
  }
}

/** Elige la otra sucursal. Sin ninguna, dice «No hay otras sucursales»; con error, lo dice y deja reintentar. */
@Component({
  selector: 'app-selector-sucursal-red',
  imports: [Aviso, Boton, Selector],
  template: `
    @if (sucursales.error(); as e) {
      <ui-aviso tono="peligro" data-error-sucursales>
        {{ e.mensaje }}
        <button uiBoton type="button" data-reintentar-sucursales (click)="sucursales.reintentar()">
          Reintentar
        </button>
      </ui-aviso>
    } @else if (sucursales.leida() && opciones().length === 0) {
      <ui-aviso tono="informacion" data-sin-sucursales>No hay otras sucursales.</ui-aviso>
    } @else {
      <ui-selector
        [etiqueta]="etiqueta()"
        [marcador]="sucursales.cargando() ? 'Cargando sucursales…' : 'Elige una sucursal'"
        [opciones]="opciones()"
        [error]="error()"
        [deshabilitado]="sucursales.cargando()"
        [(valor)]="valor"
      />
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorSucursalRed {
  readonly etiqueta = input('Sucursal');
  readonly valor = model<string | null>(null);
  readonly error = input<string | null>(null);
  protected readonly sucursales = inject(SucursalesDeRed);
  protected readonly opciones = computed<OpcionSelector[]>(() =>
    this.sucursales.lista().map((s) => ({ valor: s.id, etiqueta: s.nombre })),
  );

  constructor() {
    void this.sucursales.asegurar();
  }
}
