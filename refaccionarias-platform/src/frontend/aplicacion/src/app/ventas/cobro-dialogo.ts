import {
  ChangeDetectionStrategy,
  Component,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { esMayor, restar, sumar } from '@nucleo/comun/decimal';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { uuidV7 } from '@nucleo/comun/identificadores';
import {
  MENSAJE_COMA,
  formatearImporte,
  importeComoTexto,
  leerImporte,
} from '@nucleo/comun/importe';
import { diarioDisponible } from '@nucleo/pos';
import type { PagoPeticion } from '@nucleo/pos';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, Insignia, RefSuperposicion } from '@ui';
import { EstadoFiscal } from '../fiscal/estado-fiscal';
import type { ControladorDeCobro } from './cobro';
import { FormasDePago, MENSAJE_SIN_FORMAS_DE_PAGO } from './catalogos-pos';
import { EnvioSinRespuesta } from './envio-sin-respuesta';

/** Diseño §8: sin servidor de sucursal no se cobra; lo capturado se conserva en memoria. */
export const AVISO_SIN_SERVIDOR =
  'Sin servidor de sucursal: no se puede cobrar. Lo capturado se conserva.';

/** Origen opaco con el que TAL se identifica en documentos y anticipos (SPEC-TAL-001 §6.1). */
export const ORIGEN_ORDEN_DE_TALLER = 'tal.orden';

export interface DatosDelDialogoDeCobro {
  readonly controlador: ControladorDeCobro;
  /** Lo que se cobra: el total que calculó el servidor, o el saldo del documento. Nunca un cálculo de esta pantalla. */
  readonly total: number;
  readonly moneda: string;
  readonly etiquetaTotal: string;
  /** `origenTipo` de lo que se cobra, si lo trae: de una orden de taller se distingue con su insignia. */
  readonly origenTipo?: string;
  /** Un cobro menor al saldo es válido y deja el resto pendiente (documentos ya confirmados; SPEC-POS-001, N11). */
  readonly parcial: boolean;
  /** Lo cobrado es una venta (no un abono): al quedar registrado ofrece su estado fiscal y facturar (IT-091). */
  readonly esVenta?: boolean;
  /** Arma el cuerpo con estos pagos y lo envía por el controlador. */
  readonly enviar: (pagos: readonly PagoPeticion[]) => Promise<void>;
  /** Sin ella no se ofrece imprimir. */
  readonly imprimir?: (documentoId: string) => void;
  /** Texto del botón que cierra lo ya registrado, si no es «Nueva venta» ni «Listo». */
  readonly textoDeCierre?: string;
}

/** Cómo termina el diálogo: la venta ya está registrada y se sigue con otra, o se cerró sin cobrar. */
export type ResultadoDeCobro = 'nueva';

/**
 * Cobro (IT-033; SPEC-POS-001 §5.1; diseno-interfaz §7): una fila por forma de pago, sin ratón. `F9` abre el diálogo con el
 * efectivo ya escrito por el total y seleccionado: Enter cobra (NFR-USA-01); si se entrega más, se escribe el importe
 * recibido y el cambio sale solo del efectivo. Un pago que no es efectivo nunca pasa de lo que falta (criterio 6). Todo se
 * calcula con la utilidad decimal; el total es el que calculó el servidor. Con la respuesta perdida, el diálogo no vuelve
 * a pedir nada: ofrece repetir el mismo envío o consultar (criterio 3).
 */
@Component({
  selector: 'app-cobro-dialogo',
  imports: [Aviso, Boton, Campo, EnvioSinRespuesta, EstadoFiscal, Insignia],
  template: `
    <div class="cobro">
      <p class="solo-lector" aria-live="polite" data-anuncio-cobro>{{ anuncio() }}</p>
      @if (datos.origenTipo === origenDeTaller) {
        <p data-insignia-taller><ui-insignia tono="informacion" texto="Taller" /></p>
      }
      <p class="total-grande" data-total>
        <span>{{ datos.etiquetaTotal }}</span>
        <strong>{{ importe(datos.total) }}</strong>
      </p>
      @if (fase() === 'registrado') {
        <ui-aviso tono="correcto" titulo="Cobro registrado" data-registrado>
          @if (resuelto()?.folio) {
            Folio <code>{{ resuelto()?.folio }}</code>.
          }
          @if (
            resuelto()?.saldoPorPagar !== undefined && esMayor(resuelto()?.saldoPorPagar ?? 0, 0)
          ) {
            Falta por cobrar {{ importe(resuelto()?.saldoPorPagar ?? 0) }}.
          }
        </ui-aviso>
        @if (resuelto()?.cambio !== undefined) {
          <dl class="resumen">
            <dt>Cambio</dt>
            <dd class="cambio" id="cobro-cambio-registrado" data-cambio-registrado>
              {{ importe(resuelto()?.cambio ?? 0) }}
            </dd>
          </dl>
        }
        @if (datos.esVenta && resuelto()?.documentoId; as venta) {
          <app-estado-fiscal
            [documentoId]="venta"
            [facturable]="!esMayor(resuelto()?.saldoPorPagar ?? 0, 0)"
          />
        }
        <div class="acciones">
          @if (datos.imprimir) {
            <button uiBoton type="button" data-imprimir (click)="imprimir()">
              Imprimir comprobante
            </button>
          }
          <button
            uiBoton
            type="button"
            variante="primario"
            data-nueva-venta
            [attr.aria-describedby]="
              resuelto()?.cambio !== undefined ? 'cobro-cambio-registrado' : null
            "
            (click)="ref.cerrar('nueva')"
          >
            {{ datos.textoDeCierre ?? (datos.parcial ? 'Listo' : 'Nueva venta') }}
          </button>
        </div>
      } @else {
        <form class="formulario" novalidate (submit)="cobrar($event)">
          @if (!diario()) {
            <ui-aviso
              tono="peligro"
              titulo="Este navegador no puede guardar el diario de cobros"
              data-sin-diario
            >
              Sin ese diario no podrás saber, si se pierde la respuesta del servidor, si el cobro
              quedó registrado: no se puede cobrar hasta que haya espacio. Libera espacio de
              almacenamiento y comprueba de nuevo.
              <button uiBoton type="button" data-comprobar-diario (click)="revisarDiario()">
                Comprobar de nuevo
              </button>
            </ui-aviso>
          }
          @if (!conexion.puedeCobrar()) {
            <ui-aviso tono="peligro" data-sin-servidor>{{ sinServidor }}</ui-aviso>
          }
          @if (formas.error(); as e) {
            <ui-aviso tono="peligro" data-error-formas>
              {{ e.mensaje }}
              <button uiBoton type="button" (click)="formas.recargar()">Reintentar</button>
            </ui-aviso>
          } @else if (formas.sinFormas()) {
            <ui-aviso tono="advertencia" data-sin-formas>{{ sinFormas }}</ui-aviso>
          } @else {
            <section
              class="estado-cobro"
              [attr.data-estado]="estado()"
              data-estado-cobro
              aria-label="Estado del cobro"
            >
              <span class="estado-etiqueta">{{ textoDeEstado() }}</span>
              <strong class="estado-cifra" data-estado-cifra>{{ importe(cifraDeEstado()) }}</strong>
              <div class="barra-avance" aria-hidden="true">
                <span [style.width.%]="avance()"></span>
              </div>
              <dl class="resumen" data-resumen>
                <dt>Pagado</dt>
                <dd data-pagado>{{ importe(pagado()) }}</dd>
                @if (esMayor(falta(), 0)) {
                  <dt>Falta</dt>
                  <dd data-falta>{{ importe(falta()) }}</dd>
                }
                @if (esMayor(cambio(), 0)) {
                  <dt>Cambio</dt>
                  <dd class="cambio" data-cambio>{{ importe(cambio()) }}</dd>
                }
              </dl>
              @if (exactoEnEfectivo()) {
                <p class="texto" data-pista-exacto>
                  Enter cobra {{ importe(datos.total) }} en efectivo exacto.
                </p>
              }
            </section>
            <div class="renglones">
              @for (r of renglones(); track r.forma.clave) {
                <div class="renglon" [attr.data-forma]="r.forma.clave">
                  <ui-campo
                    [etiqueta]="r.forma.descripcion"
                    [valor]="r.texto"
                    [error]="r.errorImporte"
                    [deshabilitado]="bloqueado()"
                    (valorChange)="fijarImporte(r.forma.clave, $event)"
                  />
                  <button
                    uiBoton
                    type="button"
                    data-poner-falta
                    [disabled]="bloqueado() || !esMayor(falta(), 0)"
                    [attr.aria-label]="'Poner lo que falta en ' + r.forma.descripcion"
                    (click)="ponerLoQueFalta(r.forma.clave)"
                  >
                    Poner lo que falta
                  </button>
                  @if (r.forma.requiereReferencia) {
                    <ui-campo
                      [etiqueta]="'Folio de aprobación (' + r.forma.descripcion + ')'"
                      [valor]="r.referencia"
                      [error]="r.errorReferencia"
                      [deshabilitado]="bloqueado()"
                      (valorChange)="fijarReferencia(r.forma.clave, $event)"
                    />
                  }
                </div>
              }
            </div>
            @if (errorGeneral(); as e) {
              <p class="error-campo" role="alert" data-error-general>{{ e }}</p>
            }
          }
          @if (controlador.error(); as e) {
            <ui-aviso tono="peligro" data-error-cobro>{{ e.mensaje }}</ui-aviso>
          }
          <app-envio-sin-respuesta [controlador]="controlador" />
          <div class="acciones">
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-cancelar
              [disabled]="fase() === 'enviando' || fase() === 'consultando'"
              (click)="ref.intentarCerrar()"
            >
              {{ bloqueado() ? 'Cerrar' : 'Cancelar' }}
            </button>
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-cobrar
              [disabled]="!puedeCobrar()"
            >
              {{ fase() === 'enviando' ? 'Cobrando…' : textoDeCobrar() }}
            </button>
          </div>
        </form>
      }
    </div>
  `,
  styles: [
    '.solo-lector { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; }',
  ],
  styleUrls: ['./estilos.css', './cobro-diseno.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CobroDialogo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelDialogoDeCobro;
  protected readonly ref = inject<RefSuperposicion<ResultadoDeCobro>>(RefSuperposicion);
  protected readonly formas = inject(FormasDePago);
  protected readonly conexion = inject(ConexionServicio);
  protected readonly sinServidor = AVISO_SIN_SERVIDOR;
  private readonly inyector = inject(Injector);

  protected readonly controlador = this.datos.controlador;
  protected readonly origenDeTaller = ORIGEN_ORDEN_DE_TALLER;
  protected readonly fase = this.controlador.fase;
  protected readonly resuelto = this.controlador.resuelto;
  protected readonly sinFormas = MENSAJE_SIN_FORMAS_DE_PAGO;
  /** Se pregunta al abrir y otra vez ANTES de cobrar: sin diario no se cobra (DEC-195, DEC-196). */
  protected readonly diario = signal(diarioDisponible());
  protected readonly esMayor = esMayor;
  protected readonly importe = (n: number) => formatearImporte(n, this.datos.moneda);

  /** Lo que oye el lector de pantalla al quedar registrado (diseno-interfaz.md §9). */
  protected readonly anuncio = computed(() => {
    if (this.fase() !== 'registrado') return '';
    const r = this.resuelto();
    const folio = r?.folio ? `, folio ${r.folio}` : '';
    const cambio = r?.cambio !== undefined ? ` Cambio ${this.importe(r.cambio)}.` : '';
    return `Cobro registrado${folio}.${cambio}`;
  });

  private readonly importes = signal<Readonly<Record<string, string>>>({});
  private readonly referencias = signal<Readonly<Record<string, string>>>({});
  private readonly pagoIds = new Map<string, string>();
  private enfocado = false;

  /** Con un cobro sin respuesta o ya enviado, los datos no se tocan: se repite ese mismo envío. */
  protected readonly bloqueado = computed(() => this.fase() !== 'captura');

  protected readonly renglones = computed(() =>
    this.formas.lista().map((forma) => {
      const texto = (this.importes()[forma.clave] ?? '').trim();
      const monto = texto === '' ? null : leerImporte(texto);
      const errorImporte =
        texto === ''
          ? null
          : monto === null
            ? texto.includes(',')
              ? MENSAJE_COMA
              : 'Escribe el importe con punto decimal y dos decimales como máximo.'
            : monto === 0
              ? 'El importe debe ser mayor que cero.'
              : null;
      const referencia = (this.referencias()[forma.clave] ?? '').trim();
      const errorReferencia =
        monto !== null && monto > 0 && forma.requiereReferencia && referencia === ''
          ? 'Escribe el folio de aprobación de la terminal.'
          : null;
      return {
        forma,
        texto: this.importes()[forma.clave] ?? '',
        referencia: this.referencias()[forma.clave] ?? '',
        monto: errorImporte === null ? monto : null,
        efectivo: this.formas.esEfectivo(forma),
        errorImporte,
        errorReferencia,
      };
    }),
  );

  protected readonly pagado = computed(() =>
    this.renglones().reduce((s, r) => (r.monto ? sumar(s, r.monto) : s), 0),
  );
  private readonly noEfectivo = computed(() =>
    this.renglones().reduce((s, r) => (r.monto && !r.efectivo ? sumar(s, r.monto) : s), 0),
  );
  protected readonly falta = computed(() =>
    esMayor(this.datos.total, this.pagado()) ? restar(this.datos.total, this.pagado()) : 0,
  );
  /** El cambio solo sale del efectivo: con lo que falta en cero, lo que sobra se devuelve. */
  protected readonly cambio = computed(() =>
    esMayor(this.pagado(), this.datos.total) ? restar(this.pagado(), this.datos.total) : 0,
  );

  protected readonly errorGeneral = computed(() => {
    if (this.renglones().some((r) => r.errorImporte || r.errorReferencia))
      return 'Corrige los campos marcados.';
    // Mutación a vigilar (criterio 6): un pago electrónico mayor que el saldo no se acepta y nunca genera cambio.
    if (esMayor(this.noEfectivo(), this.datos.total))
      return 'Un pago con tarjeta, transferencia u otra forma que no es efectivo no puede ser mayor que lo que falta por cobrar.';
    return null;
  });

  /** La forma de efectivo del catálogo (la primera), si hay. */
  private readonly efectivo = computed(
    () => this.formas.lista().find((f) => this.formas.esEfectivo(f)) ?? null,
  );
  /**
   * IT-515 (DEC-262, cambio 8): el efectivo ya no viene escrito. Sin ningún importe capturado, Enter cobra el total en efectivo
   * exacto (NFR-USA-01): se envía lo mismo que antes enviaba el efectivo prellenado.
   */
  protected readonly exactoEnEfectivo = computed(
    () =>
      esMayor(this.datos.total, 0) &&
      this.efectivo() !== null &&
      this.efectivo()?.requiereReferencia !== true &&
      this.renglones().every((r) => r.texto.trim() === '' && r.referencia.trim() === ''),
  );

  /** Qué dice el recuadro grande: lo que falta, completo, el cambio o que un pago que no es efectivo se pasa. */
  protected readonly estado = computed<'falta' | 'completo' | 'cambio' | 'se-pasa'>(() => {
    if (esMayor(this.noEfectivo(), this.datos.total)) return 'se-pasa';
    if (esMayor(this.cambio(), 0)) return 'cambio';
    return esMayor(this.falta(), 0) ? 'falta' : 'completo';
  });
  protected readonly textoDeEstado = computed(
    () =>
      ({
        falta: 'Falta',
        completo: 'Completo',
        cambio: 'Cambio',
        'se-pasa': 'Se pasa de lo que falta',
      })[this.estado()],
  );
  protected readonly cifraDeEstado = computed(() => {
    switch (this.estado()) {
      case 'falta':
        return this.falta();
      case 'cambio':
        return this.cambio();
      case 'se-pasa':
        return restar(this.noEfectivo(), this.datos.total);
      default:
        return this.pagado();
    }
  });
  /** Solo visual (ancho de la barra): lo pagado contra el total, de 0 a 100. */
  protected readonly avance = computed(() => {
    const total = this.datos.total;
    if (!esMayor(total, 0)) return 100;
    return esMayor(this.pagado(), total) ? 100 : Math.round((this.pagado() / total) * 100);
  });

  protected readonly puedeCobrar = computed(
    () =>
      this.fase() === 'captura' &&
      this.diario() &&
      this.conexion.puedeCobrar() &&
      this.formas.lista().length > 0 &&
      this.errorGeneral() === null &&
      (this.exactoEnEfectivo() ||
        (esMayor(this.pagado(), 0) && (this.datos.parcial || !esMayor(this.falta(), 0)))),
  );

  /** El botón dice cuánto falta o cuánto se cobra. */
  protected readonly textoDeCobrar = computed(() => {
    if (this.exactoEnEfectivo()) return `Cobrar ${this.importe(this.datos.total)} en efectivo`;
    if (esMayor(this.falta(), 0))
      return this.datos.parcial && esMayor(this.pagado(), 0)
        ? `Cobrar ${this.importe(this.pagado())}, quedan ${this.importe(this.falta())}`
        : `Falta ${this.importe(this.falta())}`;
    if (esMayor(this.cambio(), 0)) return `Cobrar y dar ${this.importe(this.cambio())} de cambio`;
    return 'Cobrar';
  });

  constructor() {
    void this.formas.asegurar();
    // El foco en el efectivo, vacío: «F9 y Enter» cobra exacto; lo que se escriba es lo recibido y el cambio sale solo.
    effect(() => {
      const efectivo = this.efectivo();
      if (this.enfocado || !efectivo) return;
      this.enfocado = true;
      afterNextRender(
        () =>
          document
            .querySelector<HTMLInputElement>(
              `app-cobro-dialogo [data-forma="${CSS.escape(efectivo.clave)}"] input`,
            )
            ?.focus(),
        { injector: this.inyector },
      );
    });
    effect(() => {
      if (this.fase() === 'registrado')
        afterNextRender(
          () =>
            document
              .querySelector<HTMLButtonElement>('app-cobro-dialogo [data-nueva-venta]')
              ?.focus(),
          { injector: this.inyector },
        );
    });
    // Mientras se envía o se consulta no se puede cerrar: la respuesta debe llegar a esta pantalla.
    this.ref.guardia = () => this.fase() !== 'enviando' && this.fase() !== 'consultando';
  }

  protected fijarImporte(clave: string, texto: string): void {
    this.importes.update((m) => ({ ...m, [clave]: texto }));
  }

  /** Lo que falta por cobrar sin contar lo escrito en esta forma; cero si las demás ya lo cubren. */
  private faltaSin(clave: string): number {
    const otros = this.renglones()
      .filter((r) => r.forma.clave !== clave)
      .reduce((suma, r) => (r.monto ? sumar(suma, r.monto) : suma), 0);
    return esMayor(this.datos.total, otros) ? restar(this.datos.total, otros) : 0;
  }

  /** «Poner lo que falta»: la forma toma exactamente lo que falta. Nunca más: un pago que no es efectivo no se pasa. */
  protected ponerLoQueFalta(clave: string): void {
    // Con algo por cobrar, lo que ya tenía esta forma más lo que falta: nunca deja cambio ni se pasa.
    if (this.bloqueado() || !esMayor(this.falta(), 0)) return;
    const falta = this.faltaSin(clave);
    this.fijarImporte(clave, importeComoTexto(falta));
    afterNextRender(
      () =>
        document
          .querySelector<HTMLInputElement>(
            `app-cobro-dialogo [data-forma="${CSS.escape(clave)}"] input`,
          )
          ?.focus(),
      { injector: this.inyector },
    );
  }

  protected fijarReferencia(clave: string, texto: string): void {
    this.referencias.update((m) => ({ ...m, [clave]: texto }));
  }

  protected async cobrar(evento: Event): Promise<void> {
    evento.preventDefault();
    // El espacio pudo acabarse (o liberarse) con el diálogo abierto.
    if (!this.revisarDiario() || !this.puedeCobrar()) return;
    // Enter sin importes: lo enviado queda escrito en el efectivo, como lo veía la persona cuando venía prellenado.
    const efectivo = this.efectivo();
    if (this.exactoEnEfectivo() && efectivo)
      this.fijarImporte(efectivo.clave, importeComoTexto(this.datos.total));
    const pagos: PagoPeticion[] = this.renglones()
      .filter((r) => r.monto)
      .map((r) => {
        let pagoId = this.pagoIds.get(r.forma.clave);
        if (!pagoId) this.pagoIds.set(r.forma.clave, (pagoId = uuidV7()));
        return {
          pagoId,
          formaPagoId: r.forma.clave,
          importe: r.monto as number,
          ...(r.referencia.trim() ? { referencia: r.referencia.trim() } : {}),
        };
      });
    await this.datos.enviar(pagos);
  }

  protected revisarDiario(): boolean {
    this.diario.set(diarioDisponible());
    return this.diario();
  }

  protected imprimir(): void {
    const id = this.resuelto()?.documentoId;
    if (id) this.datos.imprimir?.(id);
  }
}
