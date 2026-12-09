import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import type {
  DestinoDeDevolucion,
  ElementoDeDevolucion,
  ErrorDeApi,
  ResolucionDeDevolucion,
} from '@nucleo/ventas';
import { DevolucionesServicio } from '@nucleo/ventas';
import { Aviso, Boton, DATOS_SUPERPOSICION, Esqueleto, Insignia } from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_VEN } from './permisos';

export interface DatosDeLaDevolucion {
  readonly id: string;
}

export const DESTINOS_DE_DEVOLUCION: Readonly<Record<DestinoDeDevolucion, string>> = {
  vendible: 'Regresa a la venta',
  noVendible: 'No vendible',
  noReingresa: 'No reingresa',
};

export const RESOLUCIONES_DE_DEVOLUCION: Readonly<Record<ResolucionDeDevolucion, string>> = {
  reembolso: 'Reembolso en caja',
  saldoFavor: 'Saldo a favor',
};

/** Lo que el servidor agrega al leer (SPEC-VEN-003 §5.1): las autorizaciones y, solo con `cat.costo.consultar`, el costo. */
export type DevolucionConsultada = Omit<ElementoDeDevolucion, 'lineas'> & {
  readonly lineas: readonly (ElementoDeDevolucion['lineas'][number] & {
    readonly costoUnitario?: number;
  })[];
  readonly autorizaciones?: readonly string[];
};

/**
 * Una devolución ya registrada, solo lectura (IT-477; SPEC-VEN-003 §5.1, `GET /ven/devoluciones/{id}`): importes, resolución,
 * líneas con su destino, autorizaciones y quién la registró. Sin `cat.costo.consultar` no se muestra costo aunque llegara.
 */
@Component({
  selector: 'app-devolucion-detalle',
  imports: [Aviso, Boton, Esqueleto, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-devolucion>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-devolucion (click)="cargar()">
            Reintentar
          </button>
        </ui-aviso>
      } @else if (!dev()) {
        <ui-esqueleto tipo="lineas" [cantidad]="6" texto="Cargando la devolución" />
      }
      @if (dev(); as d) {
        <p class="fila-acciones">
          <ui-insignia tono="correcto" texto="Registrada" />
          @if (d.devueltoTotal) {
            <ui-insignia tono="neutra" texto="Devuelta por completo" />
          }
        </p>
        <dl class="resumen">
          <dt>Folio</dt>
          <dd data-folio>{{ d.folio }}</dd>
          <dt>Documento</dt>
          <dd>{{ d.documentoFolio ?? '' }}</dd>
          <dt>Fecha</dt>
          <dd>{{ fecha(d.creadoEn) }}</dd>
          <dt>Registrada por</dt>
          <dd data-registrador>{{ d.registradoPor?.nombre ?? '' }}</dd>
          <dt>Importe devuelto</dt>
          <dd data-importe>{{ importe(d.importeDevolucion) }}</dd>
          <dt>Resolución</dt>
          <dd data-resolucion>{{ resolucion(d.resolucion) }}</dd>
          @if (d.reembolso !== undefined && d.reembolso > 0) {
            <dt>Reembolsado en caja</dt>
            <dd>{{ importe(d.reembolso) }}</dd>
          }
          @if (d.saldoFavor; as s) {
            <dt>Saldo a favor generado</dt>
            <dd>{{ importe(s.importe) }}</dd>
          }
        </dl>
        <dl class="resumen" data-desglose>
          <dt>Absorbido por saldo pendiente</dt>
          <dd>{{ importe(d.desglose.absorbidoPorSaldoPendiente) }}</dd>
          <dt>Absorbido por crédito</dt>
          <dd>{{ importe(d.desglose.absorbidoPorCredito) }}</dd>
          <dt>A pagos de caja</dt>
          <dd>{{ importe(d.desglose.aPagosDeCaja) }}</dd>
          <dt>A saldo a favor aplicado</dt>
          <dd>{{ importe(d.desglose.aSaldoFavorAplicado) }}</dd>
          <dt>A anticipos</dt>
          <dd>{{ importe(d.desglose.aAnticipos) }}</dd>
        </dl>
        <table class="tabla-simple" data-lineas-devolucion>
          <caption class="texto">
            Líneas devueltas
          </caption>
          <thead>
            <tr>
              <th scope="col">Línea</th>
              <th scope="col" class="cifra">Cantidad</th>
              <th scope="col" class="cifra">Importe</th>
              <th scope="col">Destino</th>
              @if (verCosto()) {
                <th scope="col" class="cifra">Costo unitario</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of d.lineas; track l.lineaId) {
              <tr>
                <td>{{ l.lineaId }}</td>
                <td class="cifra">{{ cantidad(l.cantidad) }}</td>
                <td class="cifra">{{ importe(l.importe) }}</td>
                <td>{{ destino(l.destino) }}</td>
                @if (verCosto()) {
                  <td class="cifra" data-costo>
                    {{ l.costoUnitario === undefined ? '' : importe(l.costoUnitario) }}
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
        <p class="texto" data-autorizaciones>
          @if (d.autorizaciones && d.autorizaciones.length > 0) {
            Autorizaciones: {{ d.autorizaciones.join(', ') }}
          } @else {
            Sin autorizaciones.
          }
        </p>
      }
    </div>
  `,
  styleUrls: ['../ter-cat/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DevolucionDetalle {
  private readonly api = inject(DevolucionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly datos = inject<DatosDeLaDevolucion>(DATOS_SUPERPOSICION);

  protected readonly dev = signal<DevolucionConsultada | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  /** Costo y margen solo con `cat.costo.consultar` (BR-CORE-003): el permiso decide, no lo que llegue. */
  protected readonly verCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.costo),
  );

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.api.obtenerDevolucion(this.datos.id);
    if (r.ok) this.dev.set(r.valor as DevolucionConsultada);
    else this.error.set(r.error);
  }

  protected importe(n: number): string {
    return formatearImporte(n);
  }
  protected cantidad(n: number): string {
    return formatearCantidad(n);
  }
  protected fecha(iso: string): string {
    return mostrarFecha(iso);
  }
  protected destino(d: DestinoDeDevolucion): string {
    return DESTINOS_DE_DEVOLUCION[d] ?? d;
  }
  protected resolucion(r: ResolucionDeDevolucion): string {
    return RESOLUCIONES_DE_DEVOLUCION[r] ?? r;
  }
}
