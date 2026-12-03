import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import { Aviso, Boton, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import type { AvisoDeConversion } from './cotizacion-flujo';

export interface DatosDelAvisoDeConversion {
  readonly aviso: AvisoDeConversion;
  readonly moneda: string;
}

/** Lo que la persona decide: seguir con la cotización tal cual (`convertir`) o traerla como venta nueva a precios de hoy. */
export type DecisionDeConversion = 'convertir' | 'hoy';

/**
 * Aviso antes de convertir una cotización (IT-042, criterio 5): vencida, con precios cambiados o sin existencia. Nada se
 * convierte hasta que la persona decide. La cotización vigente conserva sus precios (BR-VEN-001); la vencida no se convierte.
 */
@Component({
  selector: 'app-aviso-conversion',
  imports: [Aviso, Boton],
  template: `
    <div class="formulario">
      @if (datos.aviso.vencida) {
        <ui-aviso tono="advertencia" titulo="La cotización venció" data-vencida>
          La cotización {{ datos.aviso.folio }} venció el {{ datos.aviso.vigenteHasta }} y ya no se
          puede convertir con sus precios. Puedes traer su contenido como una venta nueva con los
          precios de hoy.
        </ui-aviso>
      } @else {
        @if (datos.aviso.preciosCambiados.length > 0) {
          <ui-aviso tono="advertencia" titulo="Cambiaron los precios" data-precios-cambiados>
            La cotización conserva sus precios mientras esté vigente. Hoy costarían distinto:
            <ul>
              @for (p of datos.aviso.preciosCambiados; track p.codigo) {
                <li>
                  {{ p.codigo }} {{ p.nombre }}: cotizado {{ importe(p.firme) }}, hoy
                  {{ importe(p.hoy) }}
                </li>
              }
            </ul>
          </ui-aviso>
        }
        @if (datos.aviso.sinComparar) {
          <ui-aviso tono="informacion" data-sin-comparar>
            No se pudieron consultar los precios de hoy: no se sabe si cambiaron.
          </ui-aviso>
        }
        @if (datos.aviso.faltantes.length > 0) {
          <ui-aviso tono="advertencia" titulo="Sin existencia suficiente" data-faltantes>
            <ul>
              @for (f of datos.aviso.faltantes; track f.codigo) {
                <li>{{ f.codigo }} {{ f.nombre }}: faltan {{ cantidad(f.faltan) }}</li>
              }
            </ul>
            Al cobrar se decide qué hacer con cada faltante.
          </ui-aviso>
        }
        @for (a of datos.aviso.advertencias; track a) {
          <ui-aviso tono="informacion">{{ a }}</ui-aviso>
        }
        @if (sinNovedad()) {
          <p class="texto" data-sin-novedad>
            La cotización {{ datos.aviso.folio }} está vigente hasta el
            {{ datos.aviso.vigenteHasta }}.
          </p>
        }
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" data-no-convertir (click)="ref.cerrar()">
          Cancelar
        </button>
        @if (datos.aviso.vencida) {
          <button
            uiBoton
            type="button"
            variante="primario"
            data-precios-de-hoy
            (click)="ref.cerrar('hoy')"
          >
            Traer con precios de hoy
          </button>
        } @else {
          <button
            uiBoton
            type="button"
            variante="primario"
            data-convertir
            (click)="ref.cerrar('convertir')"
          >
            Convertir en venta
          </button>
        }
      </div>
    </div>
  `,
  styleUrls: ['../ter-cat/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AvisoConversion {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelAvisoDeConversion;
  protected readonly ref = inject(RefSuperposicion) as RefSuperposicion<DecisionDeConversion>;
  protected readonly cantidad = formatearCantidad;
  protected importe(n: number): string {
    return formatearImporte(n, this.datos.moneda);
  }
  protected sinNovedad(): boolean {
    const a = this.datos.aviso;
    return a.preciosCambiados.length === 0 && !a.sinComparar && a.faltantes.length === 0;
  }
}
