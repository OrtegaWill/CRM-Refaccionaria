import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { OpcionSelector, Selector } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';

/** El valor de «todos» en un filtro: texto vacío (los filtros lo tratan como ausente). */
export const TODOS_LOS_ALMACENES = '';

/**
 * Elige un almacén activo de la sucursal (IT-030). Con `conTodos` ofrece «Todos los almacenes» (valor vacío) para los
 * filtros. Los almacenes los comparte `AlmacenesDeInv`: se leen una vez.
 */
@Component({
  selector: 'app-selector-almacen',
  imports: [Selector],
  template: `
    <ui-selector
      [etiqueta]="etiqueta()"
      [marcador]="marcador()"
      [opciones]="opciones()"
      [error]="error()"
      [deshabilitado]="deshabilitado()"
      [(valor)]="valor"
    />
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SelectorAlmacen {
  readonly etiqueta = input('Almacén');
  readonly marcador = input('Elige un almacén');
  readonly valor = model<string | null>(null);
  readonly conTodos = input(false);
  readonly error = input<string | null>(null);
  readonly deshabilitado = input(false);
  /** Almacén que no se ofrece (el origen de un traspaso no es destino). */
  readonly excepto = input<string | null>(null);

  private readonly almacenes = inject(AlmacenesDeInv);
  protected readonly opciones = computed<OpcionSelector[]>(() => [
    ...(this.conTodos() ? [{ valor: TODOS_LOS_ALMACENES, etiqueta: 'Todos los almacenes' }] : []),
    ...this.almacenes
      .activos()
      .filter((a) => a.id !== this.excepto())
      .map((a) => ({ valor: a.id, etiqueta: `${a.clave} · ${a.nombre}` })),
  ]);

  constructor() {
    void this.almacenes.asegurar();
  }
}
