import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, Saldo } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { AlmacenesDeInv } from './almacenes.servicio';
import { esMayor } from '@nucleo/comun/decimal';
import { aCantidad, aCosto, cantidad, errorDeCantidad, etiquetaDeMovimiento } from './comun-inv';
import { MENSAJE_SIN_MOTIVOS, MotivosDeInv } from './motivos.servicio';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PREGUNTA_DE_DESCARTE } from './captura-sesion';
import { PERMISOS_INV } from './permisos';

/**
 * Los tipos del movimiento manual (DEC-129, punto 9): `entrada_ajuste`, `salida_ajuste` y `salida_merma`. No es un atajo
 * del ajuste: quien no tenga `inv.ajuste.autorizar` con límite suficiente recibe 428 y el interceptor abre la autorización
 * en la misma terminal. Una entrada lleva su costo unitario, y escribir un costo exige `cat.costo.consultar`: sin ese
 * permiso la entrada no se ofrece.
 */
type ResultadoDeMovimiento = Awaited<ReturnType<InventariosServicio['registrarMovimiento']>>;

const TIPOS_MANUALES: readonly string[] = ['entrada_ajuste', 'salida_ajuste', 'salida_merma'];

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
      <ui-selector etiqueta="Tipo de movimiento" [opciones]="tipos()" [(valor)]="tipo" />
      <ui-campo etiqueta="Cantidad" [(valor)]="cantidadTexto" [error]="errorCantidad()" />
      @if (esEntrada()) {
        <ui-campo etiqueta="Costo unitario" [(valor)]="costoTexto" [error]="errorCosto()" />
      }
      <ui-selector
        etiqueta="Motivo"
        marcador="Elige un motivo"
        [opciones]="motivos.opciones()"
        [error]="errorMotivo()"
        [(valor)]="motivoId"
      />
      <ui-campo etiqueta="Observaciones" [(valor)]="observaciones" />
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          [disabled]="ocupado()"
          (click)="ref.intentarCerrar(false)"
        >
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          [disabled]="ocupado() || porConfirmar() || motivos.sinMotivos()"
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
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly motivos = inject(MotivosDeInv);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { saldo: Saldo };
  /** Sin respuesta, el movimiento queda congelado: repetirlo con otra clave lo registraría dos veces. */
  private readonly congelado = new EnvioCongelado<null, ResultadoDeMovimiento>();
  protected readonly porConfirmar = this.congelado.porConfirmar;

  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly cant = cantidad;
  /** Sin `cat.costo.consultar` no se puede escribir un costo y por eso no se ofrece la entrada. */
  protected readonly puedeCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );
  protected readonly tipos = computed<OpcionSelector[]>(() =>
    TIPOS_MANUALES.filter((t) => this.puedeCosto() || !t.startsWith('entrada_')).map((t) => ({
      valor: t,
      etiqueta: etiquetaDeMovimiento(t),
    })),
  );
  protected readonly tipo = signal<string | null>('salida_merma');
  protected readonly esEntrada = computed(() => this.tipo()?.startsWith('entrada_') === true);
  protected readonly costoTexto = signal('');
  protected readonly errorCosto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  /** `BR-INV-006` trae el disponible al nivel del error (DEC-129, punto 8). */
  protected readonly disponibleDelError = computed<number | null>(() => {
    const d = this.error()?.cuerpo?.['disponible'];
    return typeof d === 'number' ? d : null;
  });

  constructor() {
    void this.almacenes.asegurar();
    void this.motivos.asegurar();
    // Con el envío en vuelo no se cierra: se perdería la clave y reabrir registraría otro movimiento (IT-330, K2).
    const superposicion = inject(SuperposicionServicio);
    this.ref.guardia = () => {
      if (this.ocupado()) return false;
      return this.porConfirmar() ? confirmar(superposicion, PREGUNTA_DE_DESCARTE) : true;
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const n = aCantidad(this.cantidadTexto());
    this.errorCantidad.set(
      n === null || !esMayor(n, 0)
        ? errorDeCantidad(this.cantidadTexto(), 'La cantidad debe ser mayor que cero.')
        : null,
    );
    this.errorMotivo.set(this.motivoId() ? null : 'Elige un motivo.');
    const tipo = this.tipo();
    const motivoId = this.motivoId();
    // Una entrada lleva su costo unitario (hasta cuatro decimales); una salida lo toma del promedio vigente y no lo manda.
    const costo = this.esEntrada() ? aCosto(this.costoTexto()) : undefined;
    this.errorCosto.set(
      this.esEntrada() && costo === null
        ? errorDeCantidad(this.costoTexto(), 'Escribe el costo unitario (hasta cuatro decimales).')
        : null,
    );
    if (
      this.errorCantidad() ||
      this.errorMotivo() ||
      this.errorCosto() ||
      n === null ||
      !tipo ||
      !motivoId
    )
      return;

    const obs = this.observaciones().trim();
    const cuerpo = {
      tipo,
      conceptoId: this.datos.saldo.conceptoId,
      almacenId: this.datos.saldo.almacenId,
      cantidad: n,
      ...(this.esEntrada() && costo !== undefined && costo !== null
        ? { costoUnitario: costo }
        : {}),
      motivoId,
      ...(obs ? { observaciones: obs } : {}),
    };
    if (this.porConfirmar()) return;
    this.ocupado.set(true);
    this.resolver(
      await this.congelado.enviar(null, (k) => this.api.registrarMovimiento(cuerpo, k)),
    );
  }

  /** Repite exactamente el movimiento del que no se sabe si se guardó (misma clave y mismo cuerpo). */
  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(e: EnvioResuelto<null, ResultadoDeMovimiento> | null): void {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    if (!e.resultado.ok) {
      this.error.set(e.resultado.error);
      return;
    }
    this.notificaciones.mostrar('Movimiento registrado');
    this.ref.cerrar(true);
  }
}
