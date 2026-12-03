import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FinanzasServicio } from '@nucleo/finanzas';
import type { DatosDeLineaDeCredito, ErrorDeApi, LineaDeCredito } from '@nucleo/finanzas';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { Segmentado } from '@ui/pesados';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { conMensajeDeConflicto } from '../inventarios/comun-inv';

type Estado = 'activa' | 'cancelada';
type Resultado = Awaited<ReturnType<FinanzasServicio['guardarCredito']>>;
const ESTADOS = [
  { valor: 'activa' as Estado, etiqueta: 'Activa' },
  { valor: 'cancelada' as Estado, etiqueta: 'Cancelada' },
];

export interface DatosDelFormularioDeLinea {
  readonly terceroId: string;
  readonly nombre: string;
  /** La línea vigente; `null` si el cliente aún no tiene crédito. */
  readonly linea: LineaDeCredito | null;
}

/**
 * Asignar o cambiar el crédito de un cliente (IT-038; SPEC-FIN-001 §5.1, BR-FIN-001, FR-FIN-001). **Ni el límite ni el plazo
 * tienen valor inicial: los asigna una persona** (duda N1). Una sola línea por cliente para toda la empresa. Cambiar el límite
 * o el estado queda en bitácora con el valor anterior y el nuevo; cancelar pide motivo. Bajar el límite por debajo del saldo
 * está permitido: no cobra ni cancela nada. Con la respuesta perdida no se vuelve a capturar: se repite el mismo envío.
 */
@Component({
  selector: 'app-linea-formulario',
  imports: [Aviso, Boton, Campo, Segmentado],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si se guardó. Reintenta: se vuelve a enviar exactamente lo mismo.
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
      <p class="texto" data-cliente>
        Cliente: <strong>{{ datos.nombre }}</strong>
      </p>
      <ui-campo
        etiqueta="Límite de crédito (pesos, con punto decimal)"
        [(valor)]="limite"
        [error]="errorLimite()"
        [deshabilitado]="bloqueado()"
      />
      <ui-campo
        etiqueta="Plazo en días naturales"
        [(valor)]="plazo"
        [error]="errorPlazo()"
        [deshabilitado]="bloqueado()"
      />
      @if (datos.linea) {
        <ui-segmentado
          etiqueta="Estado del crédito"
          [opciones]="estados"
          [(valor)]="estadoElegido"
        />
      }
      @if (cancelando() || (datos.linea && estado() !== datos.linea.estado)) {
        <ui-campo
          etiqueta="Motivo del cambio de estado"
          [(valor)]="motivo"
          [error]="errorMotivo()"
          [deshabilitado]="bloqueado()"
        />
      }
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
        <button uiBoton type="submit" variante="primario" data-guardar [disabled]="bloqueado()">
          {{ datos.linea ? 'Guardar cambios' : 'Asignar crédito' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineaFormulario {
  private readonly api = inject(FinanzasServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelFormularioDeLinea;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly congelado = new EnvioCongelado<number, Resultado>();
  protected readonly porConfirmar = this.congelado.porConfirmar;

  protected readonly estados = ESTADOS;
  protected readonly limite = signal(this.datos.linea ? this.datos.linea.limite.toFixed(2) : '');
  protected readonly plazo = signal(this.datos.linea ? String(this.datos.linea.diasPlazo) : '');
  protected readonly estadoElegido = signal<Estado | null>(this.datos.linea?.estado ?? 'activa');
  protected readonly estado = computed<Estado>(() => this.estadoElegido() ?? 'activa');
  protected readonly motivo = signal('');
  protected readonly errorLimite = signal<string | null>(null);
  protected readonly errorPlazo = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly bloqueado = computed(() => this.ocupado() || this.porConfirmar());
  protected readonly cancelando = computed(
    () => this.estado() === 'cancelada' && this.datos.linea?.estado !== 'cancelada',
  );

  private readonly hayCaptura = () =>
    this.porConfirmar() ||
    this.limite() !== (this.datos.linea ? this.datos.linea.limite.toFixed(2) : '') ||
    this.plazo() !== (this.datos.linea ? String(this.datos.linea.diasPlazo) : '');

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.limite.set('');
      this.plazo.set('');
      this.congelado.descartar();
    });
    guardarCierreDelPanel(this.ref, this.hayCaptura);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    const limite = leerImporte(this.limite());
    const plazoTexto = this.plazo().trim();
    const plazo = /^\d+$/.test(plazoTexto) ? Number(plazoTexto) : null;
    this.errorLimite.set(
      limite !== null
        ? null
        : this.limite().includes(',')
          ? MENSAJE_COMA
          : 'Escribe el límite en pesos, de cero en adelante, con punto decimal.',
    );
    this.errorPlazo.set(
      plazo !== null ? null : 'Escribe el plazo en días naturales, un número entero.',
    );
    const motivo = this.motivo().trim();
    const cambiaEstado = this.datos.linea !== null && this.estado() !== this.datos.linea.estado;
    this.errorMotivo.set(
      cambiaEstado && this.estado() === 'cancelada' && !motivo ? 'Escribe el motivo.' : null,
    );
    if (limite === null || plazo === null || this.errorMotivo()) return;
    const cuerpo: DatosDeLineaDeCredito = {
      limite,
      diasPlazo: plazo,
      ...(cambiaEstado ? { estado: this.estado() } : {}),
      ...(motivo && cambiaEstado ? { motivo } : {}),
      ...(this.datos.linea ? { version: this.datos.linea.version } : {}),
    };
    this.ocupado.set(true);
    await this.alResolver(
      await this.congelado.enviar(0, (k) =>
        this.api.guardarCredito(this.datos.terceroId, cuerpo, k),
      ),
    );
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.reintentar());
  }

  private async alResolver(e: EnvioResuelto<number, Resultado> | null): Promise<void> {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (!r.ok) {
      // Otra persona cambió la línea: nada se reenvía solo.
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió el crédito de este cliente mientras trabajabas. Cierra este panel y ábrelo de nuevo para ver lo vigente.',
        ),
      );
      return;
    }
    this.notificaciones.mostrar('Crédito guardado');
    this.ref.cerrar(true);
  }
}
