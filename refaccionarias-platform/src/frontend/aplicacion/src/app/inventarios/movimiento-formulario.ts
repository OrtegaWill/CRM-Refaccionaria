import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, Saldo } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';
import { aCantidad, cantidad, etiquetaDeMovimiento } from './comun-inv';
import { MENSAJE_SIN_MOTIVOS, MotivosDeInv } from './motivos.servicio';

/**
 * Los tipos del movimiento manual. SPEC-INV-001 §5.1, duda T2: mientras no se resuelva, el manual admite `salida_merma`;
 * las entradas se hacen con un ajuste (SPEC-INV-002) o con la existencia inicial. Cuando el servidor admita más tipos,
 * se agregan aquí (una entrada pedirá además el costo unitario, solo con `cat.costo.consultar`).
 */
const TIPOS_MANUALES: readonly string[] = ['salida_merma'];

/**
 * Movimiento manual (IT-030; SPEC-INV-001 §5.1, BR-INV-003 y BR-INV-006): crea un movimiento nuevo con su motivo del
 * catálogo; nunca cambia una existencia ni un movimiento (BR-INV-001 y 002). Una salida sin disponible con la
 * existencia negativa apagada se rechaza (422 `BR-INV-006`) y **no se ofrece autorización**; con ella encendida el
 * servidor responde 428 y el interceptor abre la autorización y reenvía con la misma clave de idempotencia.
 */
@Component({
  selector: 'app-movimiento-formulario',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      <p class="texto" data-concepto>
        <strong>{{ datos.saldo.codigo }}</strong> · {{ datos.saldo.nombre }} ·
        {{ almacenes.nombre(datos.saldo.almacenId) }}
      </p>
      <p class="ayuda" data-disponible>Disponible: {{ cant(datos.saldo.disponible) }}</p>
      @if (motivos.sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
      }
      @if (motivos.error(); as e) {
        <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (disponibleDelError() !== null) {
            <span class="ayuda" data-disponible-error>
              Disponible: {{ cant(disponibleDelError()) }}
            </span>
          }
        </ui-aviso>
      }
      <ui-selector etiqueta="Tipo de movimiento" [opciones]="tipos" [(valor)]="tipo" />
      <ui-campo etiqueta="Cantidad" [(valor)]="cantidadTexto" [error]="errorCantidad()" />
      <ui-selector
        etiqueta="Motivo"
        marcador="Elige un motivo"
        [opciones]="motivos.opciones()"
        [error]="errorMotivo()"
        [(valor)]="motivoId"
      />
      <ui-campo etiqueta="Observaciones" [(valor)]="observaciones" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          [disabled]="ocupado() || motivos.sinMotivos()"
        >
          Registrar movimiento
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MovimientoFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly motivos = inject(MotivosDeInv);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { saldo: Saldo };
  private readonly intento = new IntentoLogico();

  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly cant = cantidad;
  protected readonly tipos: OpcionSelector[] = TIPOS_MANUALES.map((t) => ({
    valor: t,
    etiqueta: etiquetaDeMovimiento(t),
  }));
  protected readonly tipo = signal<string | null>(TIPOS_MANUALES[0]);
  protected readonly cantidadTexto = signal('');
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  /** `BR-INV-006` trae el disponible en su `detalle`. */
  protected readonly disponibleDelError = computed<number | null>(() => {
    const d = this.error()?.cuerpo?.['detalle'] as { disponible?: unknown } | undefined;
    return typeof d?.disponible === 'number' ? d.disponible : null;
  });

  constructor() {
    void this.almacenes.asegurar();
    void this.motivos.asegurar();
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const n = aCantidad(this.cantidadTexto());
    this.errorCantidad.set(n === null || n <= 0 ? 'La cantidad debe ser mayor que cero.' : null);
    this.errorMotivo.set(this.motivoId() ? null : 'Elige un motivo.');
    const tipo = this.tipo();
    const motivoId = this.motivoId();
    if (this.errorCantidad() || this.errorMotivo() || n === null || !tipo || !motivoId) return;

    const obs = this.observaciones().trim();
    const cuerpo = {
      tipo,
      conceptoId: this.datos.saldo.conceptoId,
      almacenId: this.datos.saldo.almacenId,
      cantidad: n,
      motivoId,
      ...(obs ? { observaciones: obs } : {}),
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.registrarMovimiento(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Movimiento registrado');
    this.ref.cerrar(true);
  }
}
