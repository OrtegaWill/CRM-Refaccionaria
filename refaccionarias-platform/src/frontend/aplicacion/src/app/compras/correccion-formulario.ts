import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import type { Compra, ErrorDeApi, LineaDeCorreccion, Recepcion } from '@nucleo/compras';
import { esMayor } from '@nucleo/comun/decimal';
import type { EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { Aviso, Boton, DATOS_SUPERPOSICION, NotificacionServicio, RefSuperposicion } from '@ui';
import { Selector } from '@ui/pesados';
import {
  aCantidad,
  cantidad,
  conMensajeDeConflicto,
  distintoDecimal,
  errorDeCantidad,
} from '../inventarios/comun-inv';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { AvisoOperacion } from './aviso-operacion';
import { MENSAJE_SIN_MOTIVOS, TIPO_DE_MOTIVO_CORRECCION } from './comun-com';
import { MotivosDeCompras } from './motivos';
import {
  DatosDeOperacion,
  OperacionDeCompras,
  consultaDeRegistroDe,
  esYaRegistrada,
} from './operacion';

const AFECTA_RESERVAS = 'com.recepcion.correccion_afecta_reservas';

interface ReservasAfectadas {
  existencia: number;
  reservado: number;
  faltante: number;
  reservas: { reservaId: string; origen: { tipo: string }; pendiente: number }[];
}

/** R26-3: lo que el servidor dice de las reservas que la corrección dejaría sin piezas. */
function reservasAfectadas(e: ErrorDeApi | null): ReservasAfectadas | null {
  if (e?.codigo !== AFECTA_RESERVAS || !Array.isArray(e.cuerpo?.['reservas'])) return null;
  return e.cuerpo as unknown as ReservasAfectadas;
}

type Resultado = Awaited<ReturnType<ComprasServicio['corregirRecepcion']>>;

/**
 * Corrección de una recepción por error de captura (IT-038; SPEC-COM-001 §5.1 y §8). **Solo hacia menos**: lo correcto no
 * puede exceder lo capturado; para recibir más, una recepción nueva. La recepción no se edita: el servidor compensa los
 * movimientos y deja una recepción correctiva. Pide motivo y, como toda corrección, la autorización de quien puede dársela
 * (428, que atiende el interceptor). Si parte de lo recibido ya se vendió, el servidor lo dice con la existencia que queda.
 */
@Component({
  selector: 'app-correccion-formulario',
  imports: [Aviso, Boton, AvisoOperacion, Selector],
  template: `
    <form class="formulario" novalidate (submit)="corregir($event)">
      @if (motivos.error(); as e) {
        <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
      } @else if (motivos.sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (disponible() !== null) {
            Existencia que queda: {{ cant(disponible() ?? 0) }}.
          }
          @if (afectadas(); as a) {
            <span data-faltante
              >Existencia: {{ cant(a.existencia) }}; reservado: {{ cant(a.reservado) }}; faltan
              {{ cant(a.faltante) }} para no tocar reservas.</span
            >
            <ul data-reservas>
              @for (r of a.reservas; track r.reservaId) {
                <li>
                  Reserva {{ r.reservaId }} ({{ r.origen.tipo }}): {{ cant(r.pendiente) }}
                  pendientes.
                </li>
              }
            </ul>
            <span>Libere o reduzca esas reservas en Inventarios y vuelva a corregir.</span>
          }
        </ui-aviso>
      }
      <app-aviso-operacion
        que="corrección"
        [fase]="op.fase()"
        [puedeRepetir]="op.hayEnvio"
        (reintentar)="reintentar()"
        (consultar)="consultar()"
        (cancelar)="op.cancelarEnvio()"
      />
      <p class="ayuda">
        Solo se corrige hacia menos. Para recibir más, haga una recepción nueva. Se compensa lo
        capturado de más y queda una recepción correctiva; la original no se edita.
      </p>
      <table class="tabla-simple" aria-label="Líneas de la recepción" data-lineas>
        <thead>
          <tr>
            <th scope="col">Producto</th>
            <th scope="col" class="cifra">Recibida capturada</th>
            <th scope="col" class="cifra">Recibida correcta</th>
            <th scope="col" class="cifra">Dañada capturada</th>
            <th scope="col" class="cifra">Dañada correcta</th>
          </tr>
        </thead>
        <tbody>
          @for (l of datos.recepcion.lineas; track l.recepcionLineaId) {
            <tr data-linea>
              <td>{{ nombre(l.compraLineaId) }}</td>
              <td class="cifra">{{ cant(l.cantidadRecibida) }}</td>
              <td class="cifra">
                <input
                  class="entrada-cantidad"
                  type="text"
                  inputmode="decimal"
                  data-recibida-correcta
                  [attr.aria-label]="'Cantidad recibida correcta de ' + nombre(l.compraLineaId)"
                  [disabled]="bloqueado()"
                  [value]="recibida()[l.recepcionLineaId]"
                  (input)="poner(recibida, l.recepcionLineaId, $any($event.target).value)"
                />
              </td>
              <td class="cifra">{{ cant(l.cantidadDanada) }}</td>
              <td class="cifra">
                <input
                  class="entrada-cantidad"
                  type="text"
                  inputmode="decimal"
                  data-danada-correcta
                  [attr.aria-label]="'Cantidad dañada correcta de ' + nombre(l.compraLineaId)"
                  [disabled]="bloqueado()"
                  [value]="danada()[l.recepcionLineaId]"
                  (input)="poner(danada, l.recepcionLineaId, $any($event.target).value)"
                />
              </td>
            </tr>
          }
        </tbody>
      </table>
      @if (errorLineas()) {
        <p class="ayuda" role="alert" data-error-lineas>{{ errorLineas() }}</p>
      }
      <ui-selector
        etiqueta="Motivo de la corrección"
        marcador="Elija un motivo"
        [opciones]="motivos.opciones()"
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
          data-corregir
          [disabled]="bloqueado() || motivos.sinMotivos()"
        >
          Corregir recepción
        </button>
      </div>
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CorreccionFormulario {
  private readonly api = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as {
    compra: Compra;
    recepcion: Recepcion;
  };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly motivos = new MotivosDeCompras(this.api, TIPO_DE_MOTIVO_CORRECCION);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly op = new OperacionDeCompras<Resultado>(
    () => this.sesion.usuario(),
    consultaDeRegistroDe(this.api),
  );

  private readonly correccionId = uuidV7();
  protected readonly recibida = signal<Record<string, string>>(
    Object.fromEntries(
      this.datos.recepcion.lineas.map((l) => [l.recepcionLineaId, String(l.cantidadRecibida)]),
    ),
  );
  protected readonly danada = signal<Record<string, string>>(
    Object.fromEntries(
      this.datos.recepcion.lineas.map((l) => [l.recepcionLineaId, String(l.cantidadDanada)]),
    ),
  );
  protected readonly motivoId = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly disponible = signal<number | null>(null);
  protected readonly afectadas = computed(() => reservasAfectadas(this.error()));
  protected readonly bloqueado = computed(() => this.op.fase() !== 'libre');
  protected cant = cantidad;

  private readonly hayCaptura = () =>
    this.op.fase() !== 'libre' ||
    this.datos.recepcion.lineas.some(
      (l) =>
        distintoDecimal(aCantidad(this.recibida()[l.recepcionLineaId] ?? ''), l.cantidadRecibida) ||
        distintoDecimal(aCantidad(this.danada()[l.recepcionLineaId] ?? ''), l.cantidadDanada),
    );

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => this.op.descartar());
    guardarCierreDelPanel(this.ref, this.hayCaptura);
  }

  protected nombre(compraLineaId: string): string {
    const l = this.datos.compra.lineas.find((x) => x.id === compraLineaId);
    return l ? `${l.codigo} · ${l.nombre}` : compraLineaId;
  }

  protected poner(
    s: ReturnType<typeof signal<Record<string, string>>>,
    id: string,
    v: string,
  ): void {
    s.update((m) => ({ ...m, [id]: v }));
  }

  protected async corregir(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado()) return;
    this.error.set(null);
    this.disponible.set(null);
    this.errorMotivo.set(this.motivoId() ? null : 'Elija el motivo.');
    const lineas: LineaDeCorreccion[] = [];
    for (const l of this.datos.recepcion.lineas) {
      const rt = this.recibida()[l.recepcionLineaId] ?? '';
      const dt = this.danada()[l.recepcionLineaId] ?? '';
      const r = aCantidad(rt);
      const d = aCantidad(dt);
      if (r === null || d === null) {
        this.errorLineas.set(
          errorDeCantidad(`${rt}${dt}`, 'Revise las cantidades: escríbalas con punto decimal.'),
        );
        return;
      }
      // Solo hacia menos: lo correcto no puede exceder lo capturado.
      if (esMayor(r, l.cantidadRecibida) || esMayor(d, l.cantidadDanada)) {
        this.errorLineas.set(
          `En ${this.nombre(l.compraLineaId)} lo correcto no puede ser mayor que lo capturado. Para recibir más, haga una recepción nueva.`,
        );
        return;
      }
      if (distintoDecimal(r, l.cantidadRecibida) || distintoDecimal(d, l.cantidadDanada))
        lineas.push({
          recepcionLineaId: l.recepcionLineaId,
          cantidadRecibidaCorrecta: r,
          cantidadDanadaCorrecta: d,
        });
    }
    if (lineas.length === 0) {
      this.errorLineas.set('Usted no cambió ninguna cantidad.');
      return;
    }
    this.errorLineas.set(null);
    const motivoId = this.motivoId();
    if (!motivoId) return;
    const cuerpo = {
      correccionId: this.correccionId,
      motivoId,
      lineas,
      version: this.datos.recepcion.version,
    };
    await this.alResolver(
      await this.op.enviar(
        { tipo: 'correccion', operacionId: this.correccionId, compraId: this.datos.compra.id },
        (k) => this.api.corregirRecepcion(this.datos.recepcion.id, cuerpo, k),
      ),
    );
  }

  protected async reintentar(): Promise<void> {
    await this.alResolver(await this.op.reintentar());
  }

  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) === 'si') this.terminar();
  }

  private async alResolver(e: EnvioResuelto<DatosDeOperacion, Resultado> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok || esYaRegistrada(r.error.codigo)) {
      this.terminar();
      return;
    }
    this.error.set(
      conMensajeDeConflicto(
        r.error,
        'Otra persona corrigió o devolvió esta recepción mientras usted trabajaba. Cierre este panel y ábralo de nuevo para ver lo vigente.',
      ),
    );
    const d = r.error.cuerpo?.['disponible'];
    if (r.error.codigo !== AFECTA_RESERVAS && typeof d === 'number') this.disponible.set(d);
  }

  private terminar(): void {
    this.notificaciones.mostrar('Recepción corregida');
    this.ref.cerrar(true);
  }
}
