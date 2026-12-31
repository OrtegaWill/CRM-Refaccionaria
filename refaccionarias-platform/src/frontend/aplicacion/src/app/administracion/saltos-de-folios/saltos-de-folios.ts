import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, formatearFechaHora, formatearNumero, tienePermiso } from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import type { Resultado } from '@nucleo/administracion/administracion.servicio';
import { EnvioCongelado, type EnvioResuelto } from '@nucleo/comun/envio-congelado';
import {
  LARGO_MAXIMO_DEL_MOTIVO_DE_SALTO,
  MENSAJE_SALTO_YA_NO_PENDIENTE,
  SaltosDeFoliosServicio,
  type EstadoDeSalto,
  type SaltoDeFolios,
  type SerieSaltada,
} from '@nucleo/sincronizacion/saltos-de-folios.servicio';
import { Aviso, Boton, EstadoVacio, Insignia, NotificacionServicio, type TonoInsignia } from '@ui';

/** Permiso local de IT-1324 para ver los saltos de folios y pedir su firma. */
export const PERMISO_SOLICITAR_SALTO = 'syn.salto_folios.solicitar';

const ESTADOS: Readonly<
  Record<EstadoDeSalto, { readonly texto: string; readonly tono: TonoInsignia }>
> = {
  pendiente: { texto: 'Falta la firma', tono: 'advertencia' },
  firmado: { texto: 'Firmado; falta aplicar', tono: 'informacion' },
  usado: { texto: 'Aplicado', tono: 'correcto' },
  sustituido: { texto: 'Sustituido', tono: 'neutra' },
};

type Envio = EnvioCongelado<string, Resultado<SaltoDeFolios>>;

/**
 * Saltos de folios de una restauración (IT-1324; SPEC-SYN-002 §8.9 punto 4, DEC-346 y DEC-348): la persona que
 * lleva la restauración revisa los folios propuestos, escribe el motivo y pide la firma. La firma la da otra
 * persona en el diálogo de autorización (428) o desde Autorizaciones; firmar no mueve ningún folio. Mientras
 * haya un salto sin aplicar se avisa que la venta no se detiene. El servidor es la autoridad de la regla, del
 * permiso y de la transacción.
 */
@Component({
  selector: 'app-saltos-de-folios',
  imports: [Aviso, Boton, EstadoVacio, Insignia],
  template: `
    <section class="pagina" aria-labelledby="titulo-saltos">
      <header class="encabezado">
        <h2 id="titulo-saltos" tabindex="-1" data-titulo>Saltos de folios</h2>
        @if (puedeVer()) {
          <button uiBoton type="button" data-actualizar [disabled]="cargando()" (click)="cargar()">
            Actualizar
          </button>
        }
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tiene permiso para ver los saltos de folios">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (faltaAplicar()) {
          <ui-aviso tono="advertencia" data-aviso-salto>
            Falta aplicar el salto de folios. La venta no se detiene: los folios nuevos pueden
            repetir los ya impresos antes de la restauración.
          </ui-aviso>
        }
        @if (conflicto()) {
          <ui-aviso tono="advertencia" data-conflicto>
            {{ mensajeConflicto }} La lista ya está actualizada.
          </ui-aviso>
        }
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No se sabe si la solicitud de firma llegó al servidor. Pulse «Reintentar el envío»: se
            manda igual y no se duplica.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (cargando() && !datos()) {
          <p class="texto" role="status">Cargando saltos de folios…</p>
        }
        @if (datos(); as d) {
          @if (d.length === 0) {
            <ui-estado-vacio
              variante="sin-datos"
              titulo="No hay saltos de folios"
              descripcion="Si al aplicar lo recuperado de una restauración hay que saltar folios, aparecerán aquí."
            >
              <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
            </ui-estado-vacio>
          } @else {
            <ul class="saltos" aria-label="Saltos de folios">
              @for (s of d; track s.id) {
                <li class="salto" tabindex="-1" [attr.data-salto]="s.id">
                  <div class="cabeza">
                    <h3>Propuesto el {{ fecha(s.creadoEn) }}</h3>
                    <ui-insignia
                      data-estado
                      [tono]="estado(s).tono"
                      [texto]="estado(s).texto"
                    ></ui-insignia>
                  </div>
                  <p class="texto" data-total>Folios del salto: {{ numero(s.totalFolios) }}</p>
                  <ul class="series" aria-label="Folios por serie">
                    @for (serie of s.series; track serie.tipoDocumento) {
                      <li data-serie>{{ detalle(serie) }}</li>
                    }
                  </ul>
                  @if (s.solicitadoPor) {
                    <p class="texto" data-solicito>Pidió la firma: {{ s.solicitadoPor }}.</p>
                  }
                  @if (s.firmadoEn) {
                    <p class="texto" data-firma>
                      Firmado por {{ s.firmadoPor ?? 'sin dato' }} el {{ fecha(s.firmadoEn) }}.
                    </p>
                  }
                  @switch (s.estado) {
                    @case ('firmado') {
                      <p class="texto" data-falta-comando>
                        Todavía no se saltó ningún folio. Falta volver a correr en el servidor de la
                        sucursal el comando <code>aplicar-recuperacion</code> con la opción
                        <code>--confirmar-salto-de-folios</code>.
                      </p>
                    }
                    @case ('usado') {
                      <p class="texto" data-aplicado>
                        Aplicado el {{ s.usadoEn ? fecha(s.usadoEn) : 'sin dato' }} por
                        {{ s.operador ?? 'sin dato' }}.
                      </p>
                    }
                    @case ('sustituido') {
                      <p class="texto" data-sustituido>Ya no autoriza ningún salto.</p>
                    }
                    @case ('pendiente') {
                      <form
                        class="formulario"
                        novalidate
                        [attr.aria-label]="'Pedir la firma del salto del ' + fecha(s.creadoEn)"
                        (submit)="solicitar($event, s)"
                      >
                        <div class="campo-nativo">
                          <label [for]="'motivo-' + s.id">Motivo del salto</label>
                          <textarea
                            data-motivo
                            [id]="'motivo-' + s.id"
                            [maxLength]="largoMaximo"
                            [value]="motivo()"
                            [readOnly]="enVuelo() || porConfirmar()"
                            [attr.aria-invalid]="faltaMotivo()"
                            [attr.aria-describedby]="'ayuda-' + s.id"
                            (input)="alEscribir($event)"
                          ></textarea>
                          <p class="ayuda" [id]="'ayuda-' + s.id">
                            Otra persona debe firmar: quien pide la firma no puede darla. Máximo
                            {{ largoMaximo }} caracteres.
                          </p>
                          @if (faltaMotivo()) {
                            <p class="error-campo" role="alert" data-falta-motivo>
                              Escriba el motivo del salto.
                            </p>
                          }
                        </div>
                        <div class="acciones">
                          <button
                            uiBoton
                            type="submit"
                            variante="primario"
                            data-solicitar
                            [disabled]="enVuelo()"
                          >
                            {{ porConfirmar() ? 'Reintentar el envío' : 'Solicitar firma' }}
                          </button>
                        </div>
                      </form>
                    }
                  }
                </li>
              }
            </ul>
          }
        }
      }
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  styles: `
    .saltos {
      display: flex;
      flex-direction: column;
      gap: var(--space-3);
      margin: 0;
      padding: 0;
      list-style: none;
    }
    .salto {
      display: flex;
      flex-direction: column;
      gap: var(--space-2);
      padding: var(--space-3);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: var(--surface);
    }
    .salto:focus-visible {
      outline: 2px solid var(--focus);
      outline-offset: 1px;
    }
    .cabeza {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
      align-items: center;
      justify-content: space-between;
    }
    .cabeza h3 {
      margin: 0;
      font: var(--text-label);
    }
    .series {
      margin: 0;
      padding-left: var(--space-4);
    }
    .campo-nativo textarea {
      min-height: var(--control-md);
      padding: var(--space-2) var(--space-3);
      border: 1px solid var(--border-strong);
      border-radius: var(--radius-sm);
      background: var(--surface);
      color: var(--text);
      font: var(--text-body);
      resize: vertical;
    }
    .campo-nativo textarea:focus-visible {
      outline: 2px solid var(--focus);
      outline-offset: 1px;
    }
    .error-campo {
      margin: 0;
      color: var(--danger);
      font: var(--text-small);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaltosDeFoliosPantalla {
  private readonly api = inject(SaltosDeFoliosServicio);
  private readonly router = inject(Router);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  /** El envío sin respuesta se repite igual, con su clave: los datos congelados son el id de la propuesta. */
  private readonly envio: Envio = new EnvioCongelado();
  private lectura = 0;
  private idEnviado: string | null = null;

  protected readonly largoMaximo = LARGO_MAXIMO_DEL_MOTIVO_DE_SALTO;
  protected readonly mensajeConflicto = MENSAJE_SALTO_YA_NO_PENDIENTE;
  protected readonly porConfirmar = this.envio.porConfirmar;

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_SOLICITAR_SALTO),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly SaltoDeFolios[] | null>(null);
  /** AC-17: hay un salto propuesto o firmado que todavía no se aplica. */
  protected readonly faltaAplicar = computed(
    () => this.datos()?.some((s) => s.estado === 'pendiente' || s.estado === 'firmado') ?? false,
  );
  protected readonly cargando = signal(false);
  protected readonly enVuelo = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly conflicto = signal(false);
  protected readonly motivo = signal('');
  protected readonly faltaMotivo = signal(false);

  constructor() {
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected estado(s: SaltoDeFolios) {
    return ESTADOS[s.estado];
  }

  protected numero(n: number): string {
    return formatearNumero(n);
  }

  protected fecha(iso: string): string {
    return formatearFechaHora(iso);
  }

  /** Los folios van sin separador de millares: son los que están impresos. */
  protected detalle(s: SerieSaltada): string {
    const total = s.hasta - s.desde + 1;
    return `${s.tipoDocumento}: del ${s.desde} al ${s.hasta} (${formatearNumero(total)} ${total === 1 ? 'folio' : 'folios'})`;
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.lectura;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.consultar();
    if (mia !== this.lectura) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.datos.set(r.valor.elementos);
    // La propuesta del envío sin respuesta ya no está pendiente: repetirlo no tiene sentido.
    if (
      this.porConfirmar() &&
      !r.valor.elementos.some((s) => s.id === this.idEnviado && s.estado === 'pendiente')
    ) {
      this.envio.descartar();
      this.motivo.set('');
    }
  }

  protected alEscribir(evento: Event): void {
    this.motivo.set((evento.target as HTMLTextAreaElement).value);
    if (this.motivo().trim()) this.faltaMotivo.set(false);
  }

  protected async solicitar(evento: Event, s: SaltoDeFolios): Promise<void> {
    evento.preventDefault();
    if (this.enVuelo()) return;
    const motivo = this.motivo().trim();
    if (!this.porConfirmar() && (!motivo || motivo.length > LARGO_MAXIMO_DEL_MOTIVO_DE_SALTO)) {
      this.faltaMotivo.set(true);
      this.enfocar(`[data-salto="${s.id}"] [data-motivo]`);
      return;
    }
    this.enVuelo.set(true);
    this.error.set(null);
    this.conflicto.set(false);
    let resuelto: EnvioResuelto<string, Resultado<SaltoDeFolios>> | null;
    if (this.porConfirmar()) {
      resuelto = await this.envio.reintentar();
    } else {
      this.idEnviado = s.id;
      resuelto = await this.envio.enviar(s.id, (clave) => this.api.pedirFirma(s.id, motivo, clave));
    }
    this.enVuelo.set(false);
    if (resuelto) await this.alTerminar(resuelto);
  }

  private async alTerminar({
    resultado: r,
    datos: id,
  }: EnvioResuelto<string, Resultado<SaltoDeFolios>>): Promise<void> {
    const fila = `[data-salto="${id}"]`;
    if (r.ok) {
      this.notificaciones.mostrar('Salto de folios firmado. Falta volver a correr el comando.');
      this.motivo.set('');
      this.datos.update((d) => d?.map((s) => (s.id === r.valor.id ? r.valor : s)) ?? null);
      await this.cargar();
      this.enfocar(fila, '[data-titulo]');
      return;
    }
    // Se dejó pendiente o se canceló la autorización: la propuesta sigue sin firma y el motivo se conserva.
    if (r.error.clase === 'autorizacion') {
      this.enfocar(`${fila} [data-solicitar]`);
      return;
    }
    if (r.error.clase === 'conflicto' || r.error.clase === 'no-existe') {
      this.conflicto.set(r.error.clase === 'conflicto');
      this.motivo.set('');
      await this.cargar();
      if (r.error.clase === 'no-existe') this.error.set(r.error);
      this.enfocar(fila, '[data-titulo]');
      return;
    }
    this.error.set(r.error);
    this.enfocar(`${fila} [data-solicitar]`);
  }

  private enfocar(selector: string, alterno?: string): void {
    afterNextRender(
      () => {
        const raiz = this.host.nativeElement;
        const el =
          raiz.querySelector<HTMLElement>(selector) ??
          (alterno ? raiz.querySelector<HTMLElement>(alterno) : null);
        el?.focus();
      },
      { injector: this.injector },
    );
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
