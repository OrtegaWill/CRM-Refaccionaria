import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import type {
  Compra,
  Devolucion,
  ErrorDeApi,
  LineaDeDevolucionNueva,
  Recepcion,
  TopeDeDevolucion,
} from '@nucleo/compras';
import { esIgual } from '@nucleo/comun/decimal';
import type { EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { AVISO_SIN_PESTANA_AL_COMPROBAR } from '@nucleo/comun/operacion-con-diario';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { Selector } from '@ui/pesados';
import { aCantidad, cantidad, errorDeCantidad, importe } from '../inventarios/comun-inv';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { AvisoOperacion } from './aviso-operacion';
import { MENSAJE_SIN_MOTIVOS, TIPO_DE_MOTIVO_DEVOLUCION } from './comun-com';
import { MotivosDeCompras } from './motivos';
import { PERMISOS_COM } from './permisos';
import {
  DatosDeOperacion,
  OperacionDeCompras,
  OperacionRecuperada,
  consultaDeRegistroDe,
  esYaRegistrada,
} from './operacion';

type Resultado = Awaited<ReturnType<ComprasServicio['registrarDevolucion']>>;

/**
 * Devolución a proveedor de lo recibido (IT-038; SPEC-COM-001 §5.1, FR-COM-004; BR-COM-003; CP-COM-51). Se devuelve de lo
 * recibido en buen estado (`vendible`) o de lo dañado (`danada`), por línea, hasta lo recibido menos lo ya devuelto y sin
 * pasar de la existencia: el servidor lo vigila y dice cuánto queda. **Nunca se ofrece autorizar un negativo.** La salida baja
 * de inmediato la existencia. El saldo a favor es informativo hasta que existan cuentas por pagar y se ve solo con
 * `cat.costo.consultar`.
 */
@Component({
  selector: 'app-devolucion-formulario',
  imports: [Aviso, Boton, Campo, AvisoOperacion, Selector],
  template: `
    @if (resultado(); as d) {
      <div class="formulario" data-devuelta>
        <ui-aviso tono="correcto" titulo="Devolución registrada">
          Folio <code>{{ d.folio }}</code>. La existencia ya bajó.
          @if (conCosto() && d.importeAFavor !== undefined) {
            <span data-a-favor>
              Saldo a favor del proveedor: {{ importe(d.importeAFavor) }}. Es informativo: no genera
              ningún movimiento financiero.
            </span>
          }
        </ui-aviso>
        <div class="acciones">
          <button uiBoton type="button" variante="primario" data-listo (click)="ref.cerrar(true)">
            Listo
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate (submit)="devolver($event)">
        @if (motivos.error(); as e) {
          <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
        } @else if (motivos.sinMotivos()) {
          <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (disponible() !== null) {
              Disponible en el almacén: {{ cant(disponible() ?? 0) }}.
            }
          </ui-aviso>
          @if (topes().length) {
            <ul class="recepciones" data-topes>
              @for (t of topes(); track t.recepcionLineaId) {
                <li>
                  {{ nombre(t.recepcionLineaId) }}: recibida {{ cant(t.recibida) }}, ya devuelta
                  {{ cant(t.devuelta) }}, se puede devolver {{ cant(t.devolvible) }}.
                </li>
              }
            </ul>
          }
        }
        @if (op.sinPestana()) {
          <ui-aviso tono="advertencia" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
        }
        @for (r of op.recuperadas(); track r.operacionId) {
          <ui-aviso [tono]="r.existe === 'si' ? 'correcto' : 'advertencia'" data-recuperada>
            @switch (r.existe) {
              @case ('si') {
                Lo que usted envió antes ({{ nombreDe(r.tipo) }}) sí quedó registrado. No se envía
                de nuevo: revise las cantidades antes de devolver otra vez.
              }
              @case ('no') {
                Lo que usted envió antes ({{ nombreDe(r.tipo) }}) no llegó al servidor. Puede
                capturarlo de nuevo.
              }
              @default {
                No se pudo saber si lo que usted envió antes ({{ nombreDe(r.tipo) }}) quedó
                registrado. Solo se puede consultar, no repetir: no se captura otro igual hasta
                saberlo.
                <button
                  uiBoton
                  type="button"
                  data-consultar-anterior
                  (click)="consultarAnteriores()"
                >
                  Consultar si ya se registró
                </button>
              }
            }
          </ui-aviso>
        }
        <app-aviso-operacion
          que="devolución"
          [fase]="op.fase()"
          [puedeRepetir]="op.hayEnvio"
          (reintentar)="reintentar()"
          (consultar)="consultar()"
          (cancelar)="op.cancelarEnvio()"
        />
        <table class="tabla-simple" aria-label="Líneas de la recepción" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Recibida</th>
              <th scope="col" class="cifra">Devolver de lo vendible</th>
              <th scope="col" class="cifra">Dañada</th>
              <th scope="col" class="cifra">Devolver de lo dañado</th>
            </tr>
          </thead>
          <tbody>
            @for (l of datos.recepcion.lineas; track l.recepcionLineaId) {
              <tr data-linea>
                <td>{{ nombre(l.recepcionLineaId) }}</td>
                <td class="cifra">{{ cant(l.cantidadRecibida) }}</td>
                <td class="cifra">
                  <input
                    class="entrada-cantidad"
                    type="text"
                    inputmode="decimal"
                    data-devolver-vendible
                    [attr.aria-label]="
                      'Cantidad a devolver de lo vendible de ' + nombre(l.recepcionLineaId)
                    "
                    [disabled]="bloqueado()"
                    [value]="vendible()[l.recepcionLineaId] ?? ''"
                    (input)="poner(vendible, l.recepcionLineaId, $any($event.target).value)"
                  />
                </td>
                <td class="cifra">{{ cant(l.cantidadDanada) }}</td>
                <td class="cifra">
                  <input
                    class="entrada-cantidad"
                    type="text"
                    inputmode="decimal"
                    data-devolver-danada
                    [attr.aria-label]="
                      'Cantidad a devolver de lo dañado de ' + nombre(l.recepcionLineaId)
                    "
                    [disabled]="bloqueado()"
                    [value]="danada()[l.recepcionLineaId] ?? ''"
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
          etiqueta="Motivo de la devolución"
          marcador="Elija un motivo"
          [opciones]="motivos.opciones()"
          [error]="errorMotivo()"
          [deshabilitado]="bloqueado()"
          [(valor)]="motivoId"
        />
        <ui-campo
          etiqueta="Observaciones (opcional)"
          [(valor)]="observaciones"
          [deshabilitado]="bloqueado()"
        />
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cancelar
            (click)="ref.intentarCerrar(huboRegistro())"
          >
            Cancelar
          </button>
          <button
            uiBoton
            type="submit"
            variante="primario"
            data-devolver
            [disabled]="bloqueado() || sinResolver() || motivos.sinMotivos()"
          >
            Devolver al proveedor
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DevolucionFormulario {
  private readonly api = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  /** El saldo a favor es un costo: sin `cat.costo.consultar` no se muestra, aunque el servidor lo mande. */
  protected readonly conCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly datos = inject(DATOS_SUPERPOSICION) as {
    compra: Compra;
    recepcion: Recepcion;
  };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly motivos = new MotivosDeCompras(this.api, TIPO_DE_MOTIVO_DEVOLUCION);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly op = new OperacionDeCompras<Resultado>(
    () => this.sesion.usuario(),
    consultaDeRegistroDe(this.api),
  );

  private readonly devolucionId = uuidV7();
  /** Una línea de devolución por (línea de recepción, origen): su identificador se genera una vez. */
  private readonly lineaIds = new Map<string, string>();
  protected readonly vendible = signal<Record<string, string>>({});
  protected readonly danada = signal<Record<string, string>>({});
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly topes = signal<readonly TopeDeDevolucion[]>([]);
  protected readonly disponible = signal<number | null>(null);
  protected readonly resultado = signal<Devolucion | null>(null);
  protected readonly bloqueado = computed(() => this.op.fase() !== 'libre');
  /** Mientras se pregunta por lo que quedó sin respuesta, o si no se pudo saber de una devolución, no sale otra. */
  private readonly comprobando = signal(true);
  protected readonly sinResolver = computed(
    () =>
      this.comprobando() ||
      this.op.recuperadas().some((r) => r.tipo === 'devolucion' && r.existe === 'desconocido'),
  );
  protected readonly huboRegistro = computed(() =>
    this.op.recuperadas().some((r) => r.existe === 'si'),
  );
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected nombreDe = (t: OperacionRecuperada['tipo']) =>
    ({
      compra: 'la compra',
      recepcion: 'la recepción',
      correccion: 'la corrección',
      devolucion: 'la devolución',
    })[t];
  protected cant = cantidad;
  protected importe = (n: number) => importe(n, 'MXN');

  private readonly hayCaptura = () =>
    (this.op.fase() !== 'libre' && this.op.fase() !== 'otra-pestana') ||
    [this.vendible(), this.danada()].some((m) => Object.values(m).some((v) => v.trim() !== ''));

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.vendible.set({});
      this.danada.set({});
      this.op.descartar();
    });
    guardarCierreDelPanel(this.ref, () => this.resultado() === null && this.hayCaptura());
    void this.recuperar();
  }

  /** Un panel anterior pudo dejar un envío sin respuesta (CP-1): se consulta por su identificador antes de dejar enviar. */
  private async recuperar(): Promise<void> {
    await this.op.recuperar(this.datos.compra.id);
    this.comprobando.set(false);
  }

  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
  }

  protected nombre(recepcionLineaId: string): string {
    const rl = this.datos.recepcion.lineas.find((x) => x.recepcionLineaId === recepcionLineaId);
    const l = this.datos.compra.lineas.find((x) => x.id === rl?.compraLineaId);
    return l ? `${l.codigo} · ${l.nombre}` : recepcionLineaId;
  }

  protected poner(
    s: ReturnType<typeof signal<Record<string, string>>>,
    id: string,
    v: string,
  ): void {
    s.update((m) => ({ ...m, [id]: v }));
  }

  private idDeLinea(recepcionLineaId: string, origen: 'vendible' | 'danada'): string {
    const k = `${recepcionLineaId}|${origen}`;
    let id = this.lineaIds.get(k);
    if (!id) this.lineaIds.set(k, (id = uuidV7()));
    return id;
  }

  protected async devolver(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.sinResolver()) return;
    this.error.set(null);
    this.topes.set([]);
    this.disponible.set(null);
    this.errorMotivo.set(this.motivoId() ? null : 'Elija el motivo.');
    const lineas: LineaDeDevolucionNueva[] = [];
    for (const l of this.datos.recepcion.lineas) {
      for (const origen of ['vendible', 'danada'] as const) {
        const texto = (
          (origen === 'vendible' ? this.vendible() : this.danada())[l.recepcionLineaId] ?? ''
        ).trim();
        if (texto === '') continue;
        const n = aCantidad(texto);
        if (n === null) {
          this.errorLineas.set(
            errorDeCantidad(texto, `Revise la cantidad de ${this.nombre(l.recepcionLineaId)}.`),
          );
          return;
        }
        if (esIgual(n, 0)) continue;
        lineas.push({
          devolucionLineaId: this.idDeLinea(l.recepcionLineaId, origen),
          recepcionLineaId: l.recepcionLineaId,
          cantidad: n,
          origen,
        });
      }
    }
    if (lineas.length === 0) {
      this.errorLineas.set('Escriba la cantidad que devuelve de al menos una línea.');
      return;
    }
    this.errorLineas.set(null);
    const motivoId = this.motivoId();
    if (!motivoId) return;
    const observaciones = this.observaciones().trim();
    const cuerpo = {
      devolucionId: this.devolucionId,
      recepcionId: this.datos.recepcion.id,
      motivoId,
      ...(observaciones ? { observaciones } : {}),
      lineas,
    };
    await this.alResolver(
      await this.op.enviar(
        { tipo: 'devolucion', operacionId: this.devolucionId, compraId: this.datos.compra.id },
        (k) => this.api.registrarDevolucion(cuerpo, k),
      ),
    );
  }

  protected async reintentar(): Promise<void> {
    await this.alResolver(await this.op.reintentar());
  }

  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) !== 'si') return;
    const r = await this.api.obtenerDevolucion(this.devolucionId);
    if (r.ok) this.resultado.set(r.valor);
    else this.ref.cerrar(true);
  }

  private async alResolver(e: EnvioResuelto<DatosDeOperacion, Resultado> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.resultado.set(r.valor);
      return;
    }
    // «Ya estaba registrada»: un envío anterior sí llegó; se muestra el registro, nunca una segunda salida.
    if (esYaRegistrada(r.error.codigo)) {
      const d = await this.api.obtenerDevolucion(this.devolucionId);
      if (d.ok) this.resultado.set(d.valor);
      else this.ref.cerrar(true);
      return;
    }
    this.error.set(r.error);
    const cuerpo = r.error.cuerpo ?? {};
    const lineas = cuerpo['lineas'];
    if (r.error.codigo === 'BR-COM-003' && Array.isArray(lineas))
      this.topes.set(lineas as TopeDeDevolucion[]);
    if (typeof cuerpo['disponible'] === 'number') this.disponible.set(cuerpo['disponible']);
  }
}
