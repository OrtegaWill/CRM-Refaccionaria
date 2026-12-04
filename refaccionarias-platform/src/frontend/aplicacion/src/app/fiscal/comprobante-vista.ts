import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { formatearImporte } from '@nucleo/comun/importe';
import { FiscalServicio } from '@nucleo/fiscal';
import type { Comprobante, ErrorDeApi } from '@nucleo/fiscal';
import { Aviso, Boton, Insignia } from '@ui';
import { guardarArchivo } from '../archivos/guardar-archivo';
import { mostrarFecha } from '../ter-cat/comun';
import { ESTADOS_DE_COMPROBANTE, TIPOS_DE_COMPROBANTE } from './comprobante-comun';

/**
 * Un comprobante como lo devuelve el servidor (SPEC-FIS-001 §6.1 puntos 4, 6 y 16): estado con insignia y texto, qué pasó y
 * qué hacer, sus datos, documentos y relacionados, y la descarga del XML timbrado. No calcula importes ni decide acciones.
 */
@Component({
  selector: 'app-comprobante-vista',
  imports: [Aviso, Boton, Insignia],
  template: `
    @let c = comprobante();
    <div class="formulario">
      <p class="fila-acciones" role="status" data-estado-comprobante>
        <ui-insignia [tono]="estados[c.estado].tono" [texto]="estados[c.estado].texto" />
        @if (c.requiereAtencion) {
          <ui-insignia tono="peligro" texto="Requiere atención" />
        }
        @if (c.ambiente !== 'produccion') {
          <ui-insignia tono="advertencia" texto="Sin validez fiscal" />
        }
      </p>
      @if (c.requiereAtencion && c.atencionMotivo) {
        <ui-aviso tono="advertencia" titulo="Requiere atención" data-atencion>
          {{ c.atencionMotivo }}
        </ui-aviso>
      }
      @if (c.estado === 'pendiente' || c.estado === 'porConfirmar') {
        <ui-aviso tono="informacion" data-en-cola>
          @if (c.estado === 'pendiente') {
            Se timbrará sola; puede seguir vendiendo.
          } @else {
            Se envió y aún no se sabe si se timbró. No la repitas: se confirma sola.
          }
        </ui-aviso>
      }
      @if (c.rechazo; as r) {
        <ui-aviso tono="peligro" titulo="Qué pasó" data-rechazo>
          {{ r.mensaje ?? 'El proveedor rechazó el comprobante.' }}
          <p><strong>Qué hacer:</strong> {{ r.queHacer }}</p>
          <details>
            <summary>Detalle</summary>
            <code>{{ r.codigo }}</code>
          </details>
        </ui-aviso>
      }
      @if (c.cancelacion; as x) {
        <ui-aviso
          [tono]="x.rechazo ? 'peligro' : 'advertencia'"
          [titulo]="tituloDeCancelacion(c)"
          data-cancelacion
        >
          Cancelación pedida el {{ fecha(x.solicitadaEn) }}
          @if (x.motivo) {
            con motivo {{ x.motivo }}
          }
          @if (x.canceladoEn) {
            , cancelada el {{ fecha(x.canceladoEn) }}
          }
          .
          @if (x.rechazo) {
            <p data-rechazo-cancelacion>{{ x.rechazo }} El comprobante sigue vigente.</p>
          } @else if (c.estado === 'cancelacionEnProceso') {
            <p>Sigue vigente ante el SAT hasta que se confirme.</p>
          }
          @if (x.sustitutoUuid) {
            <p>Sustituto: {{ x.sustitutoUuid }}</p>
          }
        </ui-aviso>
      }
      <dl class="resumen">
        <dt>Comprobante</dt>
        <dd data-folio>{{ tipos[c.tipo] }} {{ c.serie }}{{ c.folio }}</dd>
        <dt>Folio fiscal</dt>
        <dd data-uuid>{{ c.uuid ?? 'Aún sin folio fiscal' }}</dd>
        <dt>Receptor</dt>
        <dd>{{ c.receptor.rfc }} · {{ c.receptor.nombre }}</dd>
        <dt>Régimen y código postal</dt>
        <dd>{{ c.receptor.regimenFiscal }} · {{ c.receptor.codigoPostal }}</dd>
        <dt>Emisor</dt>
        <dd>{{ c.emisor.rfc }} · {{ c.emisor.nombre }}</dd>
        <dt>Uso, forma y método</dt>
        <dd>{{ c.usoCfdi }} · {{ c.formaPago ?? '—' }} · {{ c.metodoPago ?? '—' }}</dd>
        <dt>Solicitada</dt>
        <dd>{{ fecha(c.creadoEn) }}</dd>
        @if (c.timbradoEn) {
          <dt>Timbrada</dt>
          <dd>{{ fecha(c.timbradoEn) }}</dd>
        }
        <dt>Subtotal</dt>
        <dd>{{ importe(c.subtotal) }}</dd>
        <dt>Descuento</dt>
        <dd>{{ importe(c.descuento) }}</dd>
        <dt>Impuestos</dt>
        <dd>{{ importe(c.impuestos) }}</dd>
        <dt>Total</dt>
        <dd data-total-comprobante>{{ importe(c.total) }}</dd>
      </dl>
      @if (c.documentos.length) {
        <h3>Ventas</h3>
        <ul class="lista-simple" data-documentos>
          @for (d of c.documentos; track d.documentoId) {
            <li>
              <span>{{ d.folio }} ({{ d.papel }})</span>
              <span>{{ importe(d.total) }}</span>
            </li>
          }
        </ul>
      }
      @if (c.relacionados.length) {
        <h3>Relacionados</h3>
        <ul class="lista-simple" data-relacionados>
          @for (r of c.relacionados; track r.id) {
            <li>
              <span>{{ r.uuid }}</span>
              <span>Relación {{ r.tipoRelacion }}</span>
            </li>
          }
        </ul>
      }
      @if (errorDeDescarga(); as e) {
        <ui-aviso tono="peligro" data-error-descarga>{{ e.mensaje }}</ui-aviso>
      }
      @if (c.uuid) {
        <div class="acciones">
          <button uiBoton type="button" data-xml [disabled]="descargando()" (click)="descargar()">
            Descargar XML
          </button>
          <button
            uiBoton
            type="button"
            data-pdf
            [disabled]="descargando()"
            (click)="descargarPdf()"
          >
            Descargar PDF
          </button>
        </div>
      }
    </div>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComprobanteVista {
  private readonly api = inject(FiscalServicio);
  private readonly documento = inject(DOCUMENT);

  readonly comprobante = input.required<Comprobante>();

  protected readonly estados = ESTADOS_DE_COMPROBANTE;
  protected readonly tipos = TIPOS_DE_COMPROBANTE;
  protected readonly fecha = mostrarFecha;
  protected readonly descargando = signal(false);
  protected readonly errorDeDescarga = signal<ErrorDeApi | null>(null);

  protected tituloDeCancelacion(c: Comprobante): string {
    if (c.cancelacion?.rechazo) return 'La cancelación no procedió';
    if (c.estado === 'cancelado') return 'Cancelada';
    return c.estado === 'cancelacionEnProceso' ? 'Cancelación en proceso' : 'Cancelación';
  }

  protected importe(n: number): string {
    return formatearImporte(n, this.comprobante().moneda);
  }

  /** El PDF impreso del comprobante timbrado; el archivo lleva el folio fiscal como nombre (SPEC-FIS-001 §6.1 P2). */
  protected async descargarPdf(): Promise<void> {
    const c = this.comprobante();
    if (this.descargando()) return;
    this.descargando.set(true);
    this.errorDeDescarga.set(null);
    const r = await this.api.descargarPdf(c.id);
    this.descargando.set(false);
    if (r.ok) guardarArchivo(r.valor, `${c.uuid}.pdf`, this.documento);
    else this.errorDeDescarga.set(r.error);
  }

  /** El archivo lleva el folio fiscal como nombre (punto 16). */
  protected async descargar(): Promise<void> {
    const c = this.comprobante();
    if (this.descargando()) return;
    this.descargando.set(true);
    this.errorDeDescarga.set(null);
    const r = await this.api.descargarXml(c.id);
    this.descargando.set(false);
    if (r.ok) guardarArchivo(r.valor, `${c.uuid}.xml`, this.documento);
    else this.errorDeDescarga.set(r.error);
  }
}
