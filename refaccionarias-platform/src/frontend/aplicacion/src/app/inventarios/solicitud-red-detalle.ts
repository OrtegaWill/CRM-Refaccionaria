import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, SolicitudRed, Traspaso } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, conMensajeDeConflicto } from './comun-inv';
import { PERMISOS_INV } from './permisos';
import { ETIQUETA_DE_SOLICITUD_RED, TONO_DE_SOLICITUD_RED } from './solicitud-red-etiquetas';
import { SucursalesDeRed } from './solicitud-red-sucursales';
import { TraspasoRedFormulario } from './traspaso-red-formulario';

type ResultadoDeSolicitud = Awaited<ReturnType<InventariosServicio['cancelarSolicitudRed']>>;

/**
 * Una solicitud entre sucursales (SPEC-INV-003 §5.1, US-INV-020). El destino la **cancela** mientras esté solicitada
 * (`inv.traspaso.solicitar`); el origen la **rechaza** con motivo (`inv.traspaso.autorizar`) o la **atiende** creando el
 * traspaso desde ella (`inv.traspaso.solicitar`). Un envío sin respuesta queda congelado y se repite igual, con la misma
 * clave (L27); un 409 vuelve a leer la lista y no reenvía nada solo.
 */
@Component({
  selector: 'app-solicitud-red-detalle',
  imports: [Aviso, Boton, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <p class="insignias">
        <ui-insignia [tono]="tono()" [texto]="etiqueta()" />
      </p>
      <dl class="datos" data-datos>
        <dt>Folio</dt>
        <dd>{{ s.folio }}</dd>
        <dt>{{ s.direccion === 'recibidas' ? 'Pide la sucursal' : 'Se pide a la sucursal' }}</dt>
        <dd>{{ otra() }}</dd>
        @if (s.almacenDestinoId) {
          <dt>Almacén que recibirá</dt>
          <dd>{{ almacenes.nombre(s.almacenDestinoId) }}</dd>
        }
        @if (s.motivo) {
          <dt>Motivo</dt>
          <dd>{{ s.motivo }}</dd>
        }
        <dt>Solicitada</dt>
        <dd>{{ fecha(s.solicitadaEn) }}</dd>
        @if (s.rechazoMotivo) {
          <dt>Motivo del rechazo</dt>
          <dd data-rechazo>{{ s.rechazoMotivo }}</dd>
        }
        @if (s.cancelacionMotivo) {
          <dt>Motivo de la cancelación</dt>
          <dd data-cancelacion>{{ s.cancelacionMotivo }}</dd>
        }
      </dl>
      <table class="tabla-simple" aria-label="Productos de la solicitud" data-lineas>
        <thead>
          <tr>
            <th scope="col">Producto</th>
            <th scope="col" class="cifra">Cantidad</th>
          </tr>
        </thead>
        <tbody>
          @for (l of s.lineas; track l.conceptoId) {
            <tr data-linea>
              <td>{{ l.codigo }} · {{ l.nombre }}</td>
              <td class="cifra">{{ cant(l.cantidad) }}</td>
            </tr>
          }
        </tbody>
      </table>
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo.
          <button
            uiBoton
            type="button"
            data-reintentar
            [disabled]="ocupado()"
            (click)="reintentar()"
          >
            Reintentar
          </button>
        </ui-aviso>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(huboCambio())">
          Cerrar
        </button>
        @if (solicitada()) {
          @if (puedeCancelar()) {
            <button
              uiBoton
              type="button"
              data-cancelar
              [disabled]="ocupado() || porConfirmar()"
              (click)="cancelar()"
            >
              Cancelar solicitud
            </button>
          }
          @if (puedeRechazar()) {
            <button
              uiBoton
              type="button"
              data-rechazar
              [disabled]="ocupado() || porConfirmar()"
              (click)="rechazar()"
            >
              Rechazar solicitud
            </button>
          }
          @if (puedeAtender()) {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-crear-traspaso
              [disabled]="ocupado() || porConfirmar()"
              (click)="crearTraspaso()"
            >
              Crear traspaso
            </button>
          }
        }
      </div>
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SolicitudRedDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sucursales = inject(SucursalesDeRed);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected s = (inject(DATOS_SUPERPOSICION) as { solicitud: SolicitudRed }).solicitud;
  private readonly congelado = new EnvioCongelado<string, ResultadoDeSolicitud>();
  protected readonly porConfirmar = this.congelado.porConfirmar;
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly huboCambio = signal(false);
  private readonly estadoActual = signal(this.s.estado);

  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  private readonly puedeSolicitar = this.permiso(PERMISOS_INV.solicitarTraspaso);
  private readonly puedeAutorizar = this.permiso(PERMISOS_INV.autorizarTraspaso);
  protected readonly solicitada = computed(() => this.estadoActual() === 'solicitada');
  /** Cancela el destino (quien la hizo), sobre su original. */
  protected readonly puedeCancelar = computed(
    () => this.s.direccion === 'enviadas' && this.puedeSolicitar(),
  );
  /** Rechaza el origen, sobre su copia recibida. */
  protected readonly puedeRechazar = computed(
    () => this.s.direccion === 'recibidas' && this.puedeAutorizar(),
  );
  protected readonly puedeAtender = computed(
    () => this.s.direccion === 'recibidas' && this.puedeSolicitar(),
  );
  protected readonly etiqueta = computed(() => ETIQUETA_DE_SOLICITUD_RED[this.estadoActual()]);
  protected readonly tono = computed(() => TONO_DE_SOLICITUD_RED[this.estadoActual()]);
  protected readonly otra = computed(() =>
    this.sucursales.nombre(
      this.s.direccion === 'recibidas' ? this.s.sucursalDestinoId : this.s.sucursalOrigenId,
    ),
  );
  protected fecha = mostrarFecha;
  protected cant = cantidad;

  constructor() {
    void this.almacenes.asegurar();
    void this.sucursales.asegurar();
  }

  private async aplicar(
    llamada: (clave: string) => Promise<ResultadoDeSolicitud>,
    exito: string,
  ): Promise<void> {
    if (this.porConfirmar() || this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.enviar(exito, llamada));
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.reintentar());
  }

  private async alResolver(e: EnvioResuelto<string, ResultadoDeSolicitud> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') {
      this.ocupado.set(false);
      return;
    }
    this.ocupado.set(false);
    const r = e.resultado;
    if (!r.ok) {
      // Otra persona la cambió: no se reenvía solo; se cierra para que la lista se relea y se vea lo nuevo.
      const conflicto = r.error.codigo === 'core.version_obsoleta';
      if (conflicto) this.huboCambio.set(true);
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió esta solicitud mientras usted trabajaba. Cierre esta ventana: la lista se vuelve a leer y verá lo nuevo.',
        ),
      );
      return;
    }
    this.notificaciones.mostrar(e.datos);
    this.s = r.valor;
    this.estadoActual.set(r.valor.estado);
    this.huboCambio.set(true);
  }

  protected async cancelar(): Promise<void> {
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cancelar solicitud',
      mensaje: 'La otra sucursal ya no verá esta solicitud como pendiente.',
      textoConfirmar: 'Confirmar cancelación',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    const { id, version } = this.s;
    await this.aplicar(
      (k) => this.api.cancelarSolicitudRed(id, motivo, version, k),
      'Solicitud cancelada',
    );
  }

  protected async rechazar(): Promise<void> {
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Rechazar solicitud',
      mensaje: 'Explique por qué no se puede surtir; la sucursal que pidió lo verá.',
      textoConfirmar: 'Confirmar rechazo',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    const { id, version } = this.s;
    await this.aplicar(
      (k) => this.api.rechazarSolicitudRed(id, motivo, version, k),
      'Solicitud rechazada',
    );
  }

  /** Atiende la solicitud: el traspaso copia sus líneas en el servidor (no se envían `lineas`). */
  protected async crearTraspaso(): Promise<void> {
    const ref = this.superposicion.abrirPanel<Traspaso | false, { solicitud: SolicitudRed }>(
      TraspasoRedFormulario,
      {
        titulo: `Traspaso para la solicitud ${this.s.folio}`,
        datos: { solicitud: this.s },
        ancho: 'amplio',
      },
    );
    const creado = await firstValueFrom(ref.cerrado);
    // Con traspaso creado la solicitud quedó atendida: la lista se relee.
    if (creado && typeof creado === 'object') this.ref.cerrar(true);
  }
}
