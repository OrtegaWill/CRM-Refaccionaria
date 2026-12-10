import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { Aviso, Boton, Insignia } from '@ui';
import { Segmentado } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { costoUnitario } from '../inventarios/comun-inv';
import { plazo } from './cotizacion-comun';
import { SelectorRequisicion } from './cotizacion-selector-requisicion';
import { CotizacionesServicio } from './cotizacion.servicio';
import type { Comparacion } from './cotizacion.servicio';
import { PERMISOS_COM } from './permisos';

type Modo = 'requisicion' | 'producto';
const MODOS = [
  { valor: 'requisicion' as Modo, etiqueta: 'Por requisición' },
  { valor: 'producto' as Modo, etiqueta: 'Por producto' },
];

/**
 * Comparación de cotizaciones (IT-402; SPEC-COM-002 §5.2, FR-COM-007, US-COM-011; DN-05). Por requisición o por producto:
 * un renglón por cotización vigente, con el menor costo y el menor plazo **marcados con texto**, no solo con color. Solo
 * marca: no elige proveedor ni crea órdenes. Las cotizaciones vencidas van aparte y sin marca. Pide `com.compra.registrar` y
 * `cat.costo.consultar`.
 */
@Component({
  selector: 'app-cotizacion-comparacion',
  imports: [Aviso, Boton, Insignia, Segmentado, SelectorConcepto, SelectorRequisicion],
  template: `
    <section class="pagina" aria-labelledby="titulo-comparacion">
      <header class="encabezado">
        <h2 id="titulo-comparacion">Comparar cotizaciones</h2>
      </header>
      @if (!puedeVer()) {
        <ui-aviso tono="advertencia" data-sin-permiso>
          No tienes permiso para comparar cotizaciones: se necesitan los permisos de compras y de
          consultar costos.
        </ui-aviso>
      } @else {
        <div class="herramientas">
          <ui-segmentado etiqueta="Comparar" [opciones]="modos" [(valor)]="modoElegido" />
          @if (modo() === 'requisicion') {
            <app-selector-requisicion [(valor)]="requisicionId" />
          } @else {
            <app-selector-concepto etiqueta="Producto" [(valor)]="conceptoId" />
          }
          <button
            uiBoton
            type="button"
            variante="primario"
            data-comparar
            [disabled]="cargando()"
            (click)="comparar()"
          >
            Comparar
          </button>
        </div>
        <p class="ayuda" data-nota>
          La comparación solo marca el menor costo y el menor plazo: no elige proveedor ni crea
          órdenes.
        </p>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e }}</ui-aviso>
        }
        @if (falta(); as f) {
          <ui-aviso tono="informacion" data-falta>{{ f }}</ui-aviso>
        }
        @if (cargando()) {
          <p role="status" data-cargando>Comparando…</p>
        } @else if (resultado(); as r) {
          @if (r.renglones.length === 0 && r.vencidas.length === 0) {
            <p data-vacio>No hay cotizaciones para comparar.</p>
          }
          @if (r.renglones.length > 0) {
            <div class="marco-tabla">
              <table class="tabla-simple" aria-label="Cotizaciones vigentes" data-renglones>
                <thead>
                  <tr>
                    <th scope="col">Producto</th>
                    <th scope="col">Proveedor</th>
                    <th scope="col" class="cifra">Costo unitario sin IVA</th>
                    <th scope="col">Plazo</th>
                    <th scope="col">Vigente hasta</th>
                    <th scope="col">Marcas</th>
                  </tr>
                </thead>
                <tbody>
                  @for (x of r.renglones; track x.cotizacionId + x.conceptoId) {
                    <tr data-renglon>
                      <td>{{ x.codigo }} · {{ x.nombre }}</td>
                      <td>{{ x.proveedor.nombre }}</td>
                      <td class="cifra">{{ costo(x.costoUnitario) }}</td>
                      <td>{{ plazo(x.plazoEntregaDias) }}</td>
                      <td>{{ x.vigenteHasta ?? 'Sin vigencia' }}</td>
                      <td>
                        @if (x.menorCosto) {
                          <ui-insignia tono="correcto" texto="Menor costo" />
                        }
                        @if (x.menorPlazo) {
                          <ui-insignia tono="informacion" texto="Menor plazo" />
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
          @if (r.vencidas.length > 0) {
            <h3>Vencidas (sin marca)</h3>
            <div class="marco-tabla">
              <table class="tabla-simple" aria-label="Cotizaciones vencidas" data-vencidas>
                <thead>
                  <tr>
                    <th scope="col">Producto</th>
                    <th scope="col">Proveedor</th>
                    <th scope="col" class="cifra">Costo unitario sin IVA</th>
                    <th scope="col">Plazo</th>
                    <th scope="col">Venció</th>
                  </tr>
                </thead>
                <tbody>
                  @for (x of r.vencidas; track x.cotizacionId + x.conceptoId) {
                    <tr data-vencida>
                      <td>{{ x.codigo }} · {{ x.nombre }}</td>
                      <td>{{ x.proveedor.nombre }}</td>
                      <td class="cifra">{{ costo(x.costoUnitario) }}</td>
                      <td>{{ plazo(x.plazoEntregaDias) }}</td>
                      <td>{{ x.vigenteHasta ?? '' }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        }
      }
    </section>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CotizacionComparacion {
  private readonly api = inject(CotizacionesServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly puedeVer = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly modos = MODOS;
  protected readonly modoElegido = signal<Modo | null>('requisicion');
  protected readonly modo = computed<Modo>(() => this.modoElegido() ?? 'requisicion');
  protected readonly requisicionId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly resultado = signal<Comparacion | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly falta = signal<string | null>(null);
  protected costo = costoUnitario;
  protected plazo = plazo;
  /** Cada consulta lleva su número: una respuesta tardía de otra elección no pisa la actual. */
  private consulta = 0;

  protected async comparar(): Promise<void> {
    const porRequisicion = this.modo() === 'requisicion';
    const id = porRequisicion ? this.requisicionId() : this.conceptoId();
    this.error.set(null);
    this.falta.set(null);
    if (!id) {
      this.resultado.set(null);
      this.falta.set(porRequisicion ? 'Elige la requisición.' : 'Elige el producto.');
      return;
    }
    const mia = ++this.consulta;
    this.cargando.set(true);
    const r = await this.api.comparar(porRequisicion ? { requisicionId: id } : { conceptoId: id });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) this.resultado.set(r.valor);
    else {
      this.resultado.set(null);
      this.error.set(r.error.mensaje);
    }
  }
}
