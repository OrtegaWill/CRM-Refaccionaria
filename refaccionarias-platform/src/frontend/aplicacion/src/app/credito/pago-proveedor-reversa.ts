import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/comun/llamar-api';
import { FinanzasServicio } from '@nucleo/finanzas';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { conMensajeDeConflicto } from '../inventarios/comun-inv';
import {
  MENSAJE_SIN_MOTIVOS_DE_PAGO,
  PagoProveedor,
  PagosProveedorServicio,
  PeticionDeReversaDePago,
  TIPO_DE_MOTIVO_REVERSA_PAGO,
  importeFin,
} from './comun-fin';

export interface DatosDeReversaDePago {
  readonly pago: PagoProveedor;
}
type Escritura = ResultadoApi<PagoProveedor>;

/**
 * Reversa de un pago a proveedor (SPEC-FIN-002 §5.2, RP-FIN-04; BR-CORE-004). **Es total**: se revierte el pago entero y sus
 * documentos recuperan el saldo; uno equivocado se revierte y se captura de nuevo. Exige la autorización de otra persona (428, que
 * atiende el interceptor). El `operacionId` se fija al abrir: con la respuesta perdida se repite el mismo envío y, si el
 * servidor dice «ya revertido», se da por hecho. El motivo sale del catálogo, sin semilla: vacío se dice y no deja guardar.
 */
@Component({
  selector: 'app-pago-proveedor-reversa',
  imports: [Aviso, Boton, Selector],
  template: `
    <form class="formulario" novalidate (submit)="revertir($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la reversa quedó registrada. Reintente: se vuelve a enviar exactamente lo
          mismo.
          <button
            uiBoton
            type="button"
            data-reintentar
            [disabled]="operacion.enVuelo()"
            (click)="reintentar()"
          >
            Reintentar
          </button>
        </ui-aviso>
      }
      @if (errorMotivos(); as e) {
        <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
      } @else if (sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>{{ mensajeSinMotivos }}</ui-aviso>
      }
      <p class="texto" data-pago>
        Se revierte el pago {{ datos.pago.folio }} de {{ datos.pago.proveedor.nombre }} por
        {{ importe(datos.pago.importe) }}, completo. Sus documentos recuperan el saldo. Lo autoriza
        otra persona.
      </p>
      <ui-selector
        etiqueta="Motivo de la reversa"
        marcador="Elija un motivo"
        [opciones]="opciones()"
        [error]="errorMotivo()"
        [deshabilitado]="bloqueado()"
        [(valor)]="motivoId"
      />
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-cancelar
          (click)="ref.intentarCerrar(false)"
        >
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-revertir
          [disabled]="bloqueado() || sinMotivos()"
        >
          Revertir pago
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PagoProveedorReversa {
  private readonly api = inject(PagosProveedorServicio);
  private readonly finanzas = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeReversaDePago;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly usuario = this.sesion.usuario();
  /** Fijo al abrir: el reintento es la misma operación. */
  private readonly operacionId = uuidV7();
  protected readonly mensajeSinMotivos = MENSAJE_SIN_MOTIVOS_DE_PAGO;

  protected readonly motivoId = signal<string | null>(null);
  protected readonly motivos = signal<
    readonly { id: string; descripcion: string; clave: string }[]
  >([]);
  protected readonly cargado = signal(false);
  protected readonly errorMotivos = signal<ErrorDeApi | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly opciones = computed(() =>
    this.motivos().map((m) => ({ valor: m.id, etiqueta: m.descripcion || m.clave })),
  );
  protected readonly sinMotivos = computed(
    () => this.cargado() && this.errorMotivos() === null && this.motivos().length === 0,
  );

  protected readonly envio = new EnvioCongelado<null, Escritura>();
  protected readonly porConfirmar = this.envio.porConfirmar;
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Reversa sin confirmar',
        mensaje:
          'La reversa pudo quedar registrada. Si cierra, revise la lista de pagos antes de repetirla. ¿Cerrar de todos modos?',
        textoConfirmar: 'Cerrar sin confirmar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });
  protected readonly bloqueado = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  protected readonly importe = (n: number) => importeFin(n);

  constructor() {
    void this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.finanzas.listarMotivos(TIPO_DE_MOTIVO_REVERSA_PAGO);
    this.cargado.set(true);
    if (r.ok) this.motivos.set(r.valor);
    else this.errorMotivos.set(r.error);
  }

  protected async revertir(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.sinMotivos()) return;
    this.error.set(null);
    const motivo = this.motivoId();
    this.errorMotivo.set(motivo ? null : 'Elija el motivo de la reversa.');
    if (!motivo) return;
    const cuerpo: PeticionDeReversaDePago = {
      operacionId: this.operacionId,
      motivoId: motivo,
      version: this.datos.pago.version,
    };
    await this.resolver(
      await this.operacion.enviar(() =>
        this.envio.enviar(null, (k) => this.api.revertir(this.datos.pago.id, cuerpo, k)),
      ),
    );
  }

  protected async reintentar(): Promise<void> {
    if (this.operacion.enVuelo() || !this.porConfirmar()) return;
    await this.resolver(await this.operacion.enviar(() => this.envio.reintentar()));
  }

  private async resolver(
    e: { destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'; resultado: Escritura } | null,
  ): Promise<void> {
    if (!e) return;
    if (this.operacion.soltada()) {
      this.avisarTarde(e.destino);
      return;
    }
    if (this.ref.cerrada) return;
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.notificaciones.mostrar(`Pago ${r.valor.folio} revertido`);
      this.ref.cerrar(true);
      return;
    }
    if (r.error.codigo === 'fin.pago_proveedor.ya_revertido') {
      this.notificaciones.mostrar('Ese pago ya estaba revertido');
      this.ref.cerrar(true);
      return;
    }
    // Un 409 de versión no se reenvía: se cierra y se vuelve a leer la lista (`releer`).
    this.error.set(
      conMensajeDeConflicto(
        r.error,
        'Otra persona cambió este pago mientras usted trabajaba. Cierre este panel y ábralo de nuevo para ver lo vigente.',
      ),
    );
  }

  private avisarTarde(destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      destino === 'aplicado'
        ? 'La reversa que usted cerró sí quedó registrada.'
        : destino === 'no-aplicado'
          ? 'La reversa que usted cerró no se registró.'
          : 'No sabemos si la reversa que usted cerró quedó registrada: revise la lista.',
    );
  }
}
