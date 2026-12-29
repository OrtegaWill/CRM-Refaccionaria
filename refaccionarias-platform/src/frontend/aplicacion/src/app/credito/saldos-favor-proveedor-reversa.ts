import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/comun/llamar-api';
import { FinanzasServicio } from '@nucleo/finanzas';
import type {
  AplicacionDeSaldoFavorProveedor,
  PeticionDeReversaDeSaldoFavorProveedor,
} from '@nucleo/finanzas';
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
import { MENSAJE_SIN_MOTIVOS_DE_PAGO, TIPO_DE_MOTIVO_REVERSA_PAGO, importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

export interface DatosDeReversaDeSaldoFavorProveedor {
  readonly aplicacion: AplicacionDeSaldoFavorProveedor;
}
type Escritura = ResultadoApi<AplicacionDeSaldoFavorProveedor>;

/**
 * Reversa de la aplicación de un saldo a favor de proveedor (IT-631; SPEC-FIN-002 §5.2, §12 T6; BR-CORE-004). **Es total**: el
 * documento recupera su saldo y el saldo a favor lo aplicado. La autoriza otra persona (428, que atiende el interceptor). El
 * motivo es del mismo tipo que la reversa de un pago a proveedor (`reversaPagoProveedor`), sin semilla: vacío se dice y no deja
 * enviar. El `operacionId` se fija al abrir: con la respuesta perdida se repite el mismo envío y `ya_revertido` se da por hecho.
 */
@Component({
  selector: 'app-saldo-favor-proveedor-reversa',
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
      <p class="texto" data-aplicacion>
        Se revierte completa la aplicación de {{ importe(datos.aplicacion.importe) }} al documento
        {{ datos.aplicacion.folioProveedor }}: el documento recupera su saldo y el saldo a favor lo
        aplicado. Lo autoriza otra persona.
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
          data-confirmar-reversa
          [disabled]="bloqueado() || sinMotivos()"
        >
          Revertir aplicación
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldoFavorProveedorReversa {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeReversaDeSaldoFavorProveedor;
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
          'La reversa pudo quedar registrada. Si cierra, revise las aplicaciones del saldo a favor antes de repetirla. ¿Cerrar de todos modos?',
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
    const r = await this.api.listarMotivos(TIPO_DE_MOTIVO_REVERSA_PAGO);
    this.cargado.set(true);
    if (r.ok) this.motivos.set(r.valor);
    else this.errorMotivos.set(r.error);
  }

  protected async revertir(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.sinMotivos()) return;
    if (!tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cxpAdministrar)) return;
    this.error.set(null);
    const motivo = this.motivoId();
    this.errorMotivo.set(motivo ? null : 'Elija el motivo de la reversa.');
    if (!motivo) return;
    const cuerpo: PeticionDeReversaDeSaldoFavorProveedor = {
      operacionId: this.operacionId,
      motivoId: motivo,
    };
    const id = this.datos.aplicacion.id;
    await this.resolver(
      await this.operacion.enviar(() =>
        this.envio.enviar(null, (k) =>
          this.api.revertirAplicacionDeSaldoFavorProveedor(id, cuerpo, k),
        ),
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
      this.notificaciones.mostrar(`Aplicación a ${r.valor.folioProveedor} revertida`);
      this.ref.cerrar(true);
      return;
    }
    if (r.error.codigo === 'fin.saldo_favor_proveedor.ya_revertido') {
      this.notificaciones.mostrar('Esa aplicación ya estaba revertida');
      this.ref.cerrar(true);
      return;
    }
    this.error.set(r.error);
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
          : 'No sabemos si la reversa que usted cerró quedó registrada: revise el saldo a favor.',
    );
  }
}
