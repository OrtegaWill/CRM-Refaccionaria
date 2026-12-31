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
import { cantidad } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import {
  ETIQUETA_DE_REQUISICION,
  TIPO_DE_MOTIVO_CANCELACION_REQUISICION,
  TIPO_DE_MOTIVO_RECHAZO_REQUISICION,
  TONO_DE_REQUISICION,
} from './requisicion-comun';
import { MENSAJE_SIN_MOTIVOS } from './comun-com';
import { MotivosDeCompras } from './motivos';
import { PERMISOS_COM } from './permisos';
import { RequisicionesServicio } from './requisicion.servicio';
import type { Requisicion } from './requisicion.servicio';

type Accion = 'cancelar' | 'rechazar';
type Respuesta = ResultadoApi<Requisicion>;

/**
 * Detalle de una requisición y sus dos salidas (IT-402; SPEC-COM-002 §5.1): quien la pidió la cancela y el comprador la
 * rechaza, ambos con motivo del catálogo (los valores son del negocio y no se siembran) y solo mientras no se atienda nada.
 * Con la respuesta perdida el envío queda congelado y se repite igual (L27). Un 409 de versión se vuelve a leer: nunca se
 * reenvía solo.
 */
@Component({
  selector: 'app-requisicion-detalle',
  imports: [Aviso, Boton, Insignia, Selector],
  template: `
    @if (cargando()) {
      <p role="status" data-cargando>Cargando…</p>
    } @else if (requisicion(); as r) {
      <section class="formulario" aria-label="Datos de la requisición">
        @if (aviso(); as a) {
          <ui-aviso tono="advertencia" data-releido>{{ a }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        <p data-estado>
          <ui-insignia [tono]="tono(r.estado)" [texto]="etiqueta(r.estado)" />
        </p>
        <dl class="datos">
          <dt>Folio</dt>
          <dd data-folio>{{ r.folio }}</dd>
          <dt>Área</dt>
          <dd>{{ r.area ?? 'Sin área' }}</dd>
          <dt>Solicitante</dt>
          <dd>{{ r.solicitante.nombre }}</dd>
          <dt>Registrada</dt>
          <dd>{{ fecha(r.creadoEn) }}</dd>
          @if (r.observaciones) {
            <dt>Observaciones</dt>
            <dd>{{ r.observaciones }}</dd>
          }
          @if (r.motivo) {
            <dt>Motivo</dt>
            <dd data-motivo>{{ r.motivo }}</dd>
          }
        </dl>
        <table class="tabla-simple" aria-label="Productos de la requisición" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Pedida</th>
              <th scope="col" class="cifra">Atendida</th>
              <th scope="col" class="cifra">Pendiente</th>
              <th scope="col">Fecha requerida</th>
              <th scope="col">Nota</th>
            </tr>
          </thead>
          <tbody>
            @for (l of r.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
                <td class="cifra">{{ cant(l.atendida) }}</td>
                <td class="cifra">{{ cant(l.pendiente) }}</td>
                <td>{{ l.fechaRequerida ?? '' }}</td>
                <td>{{ l.nota ?? '' }}</td>
              </tr>
            }
          </tbody>
        </table>
        @if (acciones().length > 0 && accion() === null) {
          <div class="acciones">
            @for (a of acciones(); track a) {
              <button uiBoton type="button" [attr.data-accion]="a" (click)="elegir(a)">
                {{ a === 'cancelar' ? 'Cancelar requisición' : 'Rechazar requisición' }}
              </button>
            }
          </div>
        }
      </section>
      @if (accion(); as a) {
        <form class="formulario" novalidate (submit)="confirmarAccion($event)">
          <h3>{{ a === 'cancelar' ? 'Cancelar la requisición' : 'Rechazar la requisición' }}</h3>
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
              (click)="accion.set(null)"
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
              {{
                envio.porConfirmar()
                  ? 'Reintentar'
                  : a === 'cancelar'
                    ? 'Cancelar requisición'
                    : 'Rechazar requisición'
              }}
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
export class RequisicionDetalle {
  private readonly api = inject(RequisicionesServicio);
  private readonly apiCompras = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  protected readonly requisicion = signal<Requisicion | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly accion = signal<Accion | null>(null);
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
          'La requisición pudo quedar cancelada o rechazada. Si cierra, revise la lista antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected cant = cantidad;
  protected fecha = mostrarFecha;
  protected etiqueta = (e: Requisicion['estado']) => ETIQUETA_DE_REQUISICION[e];
  protected tono = (e: Requisicion['estado']) => TONO_DE_REQUISICION[e];

  /** Solo mientras nada se atendió, y cada una con su permiso (cancelar: quien la pidió; rechazar: el comprador). */
  protected readonly acciones = computed<Accion[]>(() => {
    const r = this.requisicion();
    if (!r || r.estado !== 'registrada') return [];
    const p = this.sesion.permisos();
    return [
      ...(tienePermiso(p, PERMISOS_COM.requisicion) ? (['cancelar'] as const) : []),
      ...(tienePermiso(p, PERMISOS_COM.compra) ? (['rechazar'] as const) : []),
    ];
  });

  constructor() {
    void this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtener(this.datos.id);
    this.cargando.set(false);
    if (r.ok) {
      this.requisicion.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }

  protected elegir(a: Accion): void {
    this.motivoId.set(null);
    this.errorMotivo.set(null);
    this.error.set(null);
    this.motivos.set(
      new MotivosDeCompras(
        this.apiCompras,
        a === 'cancelar'
          ? TIPO_DE_MOTIVO_CANCELACION_REQUISICION
          : TIPO_DE_MOTIVO_RECHAZO_REQUISICION,
      ),
    );
    this.accion.set(a);
  }

  protected async confirmarAccion(evento: Event): Promise<void> {
    evento.preventDefault();
    const a = this.accion();
    const r = this.requisicion();
    if (!a || !r || this.operacion.enVuelo()) return;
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
            a === 'cancelar'
              ? this.api.cancelar(r.id, { motivoId: motivoId as string, version: r.version }, k)
              : this.api.rechazar(r.id, { motivoId: motivoId as string, version: r.version }, k),
          ),
    );
    if (!e) return;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        e.destino === 'aplicado'
          ? 'La operación que usted cerró sí quedó aplicada.'
          : 'Revise la lista: no sabemos si la operación que usted cerró quedó aplicada.',
      );
      return;
    }
    // Terminó la sesión: no se hace ni se avisa nada (IT-029).
    if (this.ref.cerrada || e.destino === 'por-confirmar') return;
    if (e.resultado.ok) {
      this.notificaciones.mostrar(
        a === 'cancelar' ? 'Requisición cancelada' : 'Requisición rechazada',
      );
      this.ref.cerrar(true);
      return;
    }
    const err = e.resultado.error;
    this.error.set(err);
    // Otra persona la cambió: se vuelve a leer y se confirma sobre lo nuevo; no se reenvía solo.
    if (err.clase === 'version' || err.codigo === 'com.requisicion.estado_no_valido') {
      this.accion.set(null);
      await this.leer();
      this.error.set(err);
      this.aviso.set('Se volvió a leer la requisición: revise su estado antes de continuar.');
    }
  }
}
