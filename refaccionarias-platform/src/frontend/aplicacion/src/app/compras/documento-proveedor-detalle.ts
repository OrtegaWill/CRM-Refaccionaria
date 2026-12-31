import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { ComprasServicio } from '@nucleo/compras';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { importe } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { MENSAJE_SIN_MOTIVOS } from './comun-com';
import {
  ETIQUETA_DE_ESTADO,
  ETIQUETA_DE_TIPO,
  TIPO_DE_MOTIVO_CANCELACION_DOCUMENTO,
  TONO_DE_ESTADO,
} from './documento-proveedor-comun';
import { DocumentosProveedorServicio } from './documento-proveedor.servicio';
import type { DocumentoProveedor } from './documento-proveedor.servicio';
import { MotivosDeCompras } from './motivos';
import { PERMISOS_COM } from './permisos';

type Respuesta = ResultadoApi<DocumentoProveedor>;

/**
 * Detalle de un documento del proveedor y su cancelación (IT-470; SPEC-COM-002 §5.4, RP-COM-06). Cancelar pide motivo del
 * catálogo (sus valores son del negocio, DN-07, y no se siembran) y manda `{motivoId, version}`. Con la respuesta perdida el
 * envío queda congelado y se repite igual (L27). Un 409 de versión o un 422 de estado se vuelve a leer: nunca se reenvía solo.
 * Importes de referencia y diferencia solo si el servidor los manda (`cat.costo.consultar`).
 */
@Component({
  selector: 'app-documento-proveedor-detalle',
  imports: [Aviso, Boton, Insignia, Selector],
  template: `
    @if (cargando()) {
      <p role="status" data-cargando>Cargando…</p>
    } @else if (documento(); as d) {
      <section class="formulario" aria-label="Datos del documento">
        @if (aviso(); as a) {
          <ui-aviso tono="advertencia" data-releido>{{ a }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        <p data-estado>
          <ui-insignia [tono]="tono(d.estado)" [texto]="etiqueta(d.estado)" />
        </p>
        <dl class="datos">
          <dt>Tipo</dt>
          <dd data-tipo>{{ tipo(d.tipo) }}</dd>
          <dt>Folio del proveedor</dt>
          <dd data-folio>{{ d.folioProveedor }}</dd>
          <dt>Proveedor</dt>
          <dd>{{ d.proveedor.nombre }}</dd>
          <dt>Fecha del documento</dt>
          <dd>{{ d.fechaDocumento }}</dd>
          @if (d.vence) {
            <dt>Vence</dt>
            <dd data-vence>{{ d.vence }}</dd>
          }
          <dt>Subtotal</dt>
          <dd data-subtotal>{{ imp(d.subtotal) }}</dd>
          <dt>Impuestos</dt>
          <dd>{{ imp(d.impuestos) }}</dd>
          <dt>Total</dt>
          <dd data-total>{{ imp(d.total) }}</dd>
          @if (d.importeReferencia !== undefined) {
            <dt>{{ d.tipo === 'factura' ? 'Importe recibido' : 'Importe devuelto' }}</dt>
            <dd data-referencia>{{ imp(d.importeReferencia) }}</dd>
          }
          @if (d.diferencia !== undefined) {
            <dt>Diferencia</dt>
            <dd data-diferencia>{{ imp(d.diferencia) }}</dd>
          }
          @if (d.autorizacionId) {
            <dt>Diferencia autorizada</dt>
            <dd data-autorizacion>Sí, con la autorización registrada</dd>
          }
          <dt>Adeudo</dt>
          @if (d.porPagarId) {
            <dd data-adeudo>
              {{ d.tipo === 'factura' ? 'Documento por pagar creado' : 'Saldo a favor creado' }}
            </dd>
          } @else {
            <dd data-sin-adeudo>Sin adeudo en el sistema (finanzas no estaba habilitado)</dd>
          }
          <dt>Registrado</dt>
          <dd>{{ fecha(d.creadoEn) }} por {{ d.creadoPor.nombre }}</dd>
          @if (d.observaciones) {
            <dt>Observaciones</dt>
            <dd>{{ d.observaciones }}</dd>
          }
          @if (d.motivo) {
            <dt>Motivo de cancelación</dt>
            <dd data-motivo>{{ d.motivo }}</dd>
          }
        </dl>
        <table class="tabla-simple" aria-label="Orígenes del documento" data-origenes>
          <thead>
            <tr>
              <th scope="col">{{ d.tipo === 'factura' ? 'Recepción' : 'Devolución' }}</th>
              @if (d.importeReferencia !== undefined) {
                <th scope="col" class="cifra">Importe de referencia</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (o of d.origenes; track o.id) {
              <tr data-origen>
                <td>{{ o.id }}</td>
                @if (d.importeReferencia !== undefined) {
                  <td class="cifra">{{ imp(o.importeReferencia) }}</td>
                }
              </tr>
            }
          </tbody>
        </table>
        @if (puedeCancelar() && !cancelando()) {
          <div class="acciones">
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-cancelar-documento
              (click)="elegir()"
            >
              Cancelar el documento
            </button>
          </div>
        }
      </section>
      @if (cancelando()) {
        <form class="formulario" novalidate (submit)="confirmarCancelacion($event)">
          <h3>Cancelar el documento</h3>
          <p data-explicacion>
            Se libera lo recibido o devuelto para documentarlo de nuevo. Con pagos o aplicaciones no
            se puede cancelar.
          </p>
          @if (envio.porConfirmar()) {
            <ui-aviso tono="advertencia" titulo="No sabemos si se aplicó" data-por-confirmar>
              No se recibió respuesta. Reintente: se repite el mismo envío y no se duplica.
            </ui-aviso>
          }
          @if (motivos(); as m) {
            @if (m.sinMotivos()) {
              <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
            } @else if (m.error(); as e) {
              <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
            }
            <ui-selector
              etiqueta="Motivo"
              marcador="Elija el motivo"
              [opciones]="m.opciones()"
              [error]="errorMotivo()"
              [deshabilitado]="envio.porConfirmar() || operacion.enVuelo()"
              [(valor)]="motivoId"
            />
          }
          <div class="acciones">
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-volver
              [disabled]="operacion.enVuelo() || envio.porConfirmar()"
              (click)="cancelando.set(false)"
            >
              Volver
            </button>
            <button
              uiBoton
              type="submit"
              variante="destructivo"
              data-confirmar
              [disabled]="operacion.enVuelo()"
            >
              {{ envio.porConfirmar() ? 'Reintentar' : 'Cancelar el documento' }}
            </button>
          </div>
        </form>
      }
    } @else if (error(); as e) {
      <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DocumentoProveedorDetalle {
  private readonly api = inject(DocumentosProveedorServicio);
  private readonly apiCompras = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  protected readonly documento = signal<DocumentoProveedor | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly cancelando = signal(false);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly motivos = signal<MotivosDeCompras | null>(null);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Operación sin confirmar',
        mensaje:
          'El documento pudo quedar cancelado. Si cierra, revise la lista antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected imp = importe;
  protected fecha = mostrarFecha;
  protected tipo = (t: DocumentoProveedor['tipo']) => ETIQUETA_DE_TIPO[t];
  protected etiqueta = (e: DocumentoProveedor['estado']) => ETIQUETA_DE_ESTADO[e];
  protected tono = (e: DocumentoProveedor['estado']) => TONO_DE_ESTADO[e];

  protected readonly puedeCancelar = computed(
    () =>
      this.documento()?.estado === 'vigente' &&
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.documentoProveedor),
  );

  constructor() {
    void this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtener(this.datos.id);
    this.cargando.set(false);
    if (r.ok) {
      this.documento.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }

  protected elegir(): void {
    this.motivoId.set(null);
    this.errorMotivo.set(null);
    this.error.set(null);
    this.aviso.set(null);
    this.motivos.set(new MotivosDeCompras(this.apiCompras, TIPO_DE_MOTIVO_CANCELACION_DOCUMENTO));
    this.cancelando.set(true);
  }

  protected async confirmarCancelacion(evento: Event): Promise<void> {
    evento.preventDefault();
    const d = this.documento();
    if (!this.cancelando() || !d || this.operacion.enVuelo()) return;
    const reintento = this.envio.porConfirmar();
    const motivoId = this.motivoId();
    if (!reintento) {
      this.errorMotivo.set(motivoId ? null : 'Elija el motivo.');
      if (!motivoId) return;
    }
    this.error.set(null);
    const e = await this.operacion.enviar(() =>
      reintento
        ? this.envio.reintentar()
        : this.envio.enviar(null, (k) =>
            this.api.cancelar(d.id, { motivoId: motivoId as string, version: d.version }, k),
          ),
    );
    if (!e) return;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        e.destino === 'aplicado'
          ? 'La cancelación que usted cerró sí quedó aplicada.'
          : 'Revise la lista: no sabemos si la cancelación que usted cerró quedó aplicada.',
      );
      return;
    }
    // Terminó la sesión: no se hace ni se avisa nada (IT-029).
    if (this.ref.cerrada || e.destino === 'por-confirmar') return;
    if (e.resultado.ok) {
      this.envio.descartar();
      this.notificaciones.mostrar('Documento cancelado');
      this.ref.cerrar(true);
      return;
    }
    const err = e.resultado.error;
    this.error.set(err);
    // Otra persona lo cambió: se vuelve a leer; no se reenvía solo.
    if (err.clase === 'version' || err.codigo === 'com.documento_proveedor.estado_no_valido') {
      this.cancelando.set(false);
      await this.leer();
      this.error.set(err);
      this.aviso.set('Se volvió a leer el documento: revise su estado antes de continuar.');
    }
  }
}
