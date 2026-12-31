import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { CatalogoServicio } from '@nucleo/catalogo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, EstadoDeTraspaso, LineaDeTraspaso, Traspaso } from '@nucleo/inventarios';
import type { BuscadorDeMostrador } from '@nucleo/ventas';
import { ColaDeLectura } from '../ventas/cola-de-lectura';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { confirmar } from '../administracion/compartido/confirmacion';
import { pedirMotivo } from '../ter-cat/motivo';
import { AlmacenesDeInv } from './almacenes.servicio';
import { esIgual, esMayor, restar, sumar } from '@nucleo/comun/decimal';
import {
  aCantidad,
  cantidad,
  conMensajeDeConflicto,
  errorDeCantidad,
  persona,
  textoDelCampo,
  vaciarCampo,
} from './comun-inv';
import { capturaDeLaSesion, guardarCierreDelPanel, PREGUNTA_DE_DESCARTE } from './captura-sesion';
import { PERMISOS_INV } from './permisos';

export const ETIQUETA_DE_TRASPASO: Readonly<Record<EstadoDeTraspaso, string>> = {
  solicitado: 'Solicitado',
  autorizado: 'Autorizado',
  rechazado: 'Rechazado',
  enviado: 'Enviado',
  recibidoParcial: 'Recibido parcial',
  recibido: 'Recibido',
  cerrado: 'Cerrado',
};
export const TONO_DE_TRASPASO: Readonly<
  Record<EstadoDeTraspaso, 'informacion' | 'advertencia' | 'correcto' | 'neutra'>
> = {
  solicitado: 'advertencia',
  autorizado: 'informacion',
  rechazado: 'neutra',
  enviado: 'informacion',
  recibidoParcial: 'advertencia',
  recibido: 'correcto',
  cerrado: 'neutra',
};

type Modo = 'ver' | 'enviar' | 'recibir';
type ResultadoDeTraspaso = Awaited<ReturnType<InventariosServicio['autorizarTraspaso']>>;

/**
 * Seguimiento de un traspaso (IT-030; SPEC-INV-002 §5.1, FR-INV-013; BR-INV-007; DEC-122, puntos 3 y 7; DEC-127, punto 2).
 *
 * - **Autorizar** no mueve ni reserva; **enviar** genera la salida en el origen y suma «en tránsito» en el destino: sin
 *   disponible se rechaza (el traspaso no usa la excepción de negativo).
 * - **Recibir** se puede hacer varias veces y es **incremental**: cada recepción manda lo recibido en buen estado y lo
 *   dañado de esa vez; el acumulado no puede exceder lo enviado. Con lector de código de barras o teclado, sin ratón:
 *   cada código leído suma una pieza recibida a su línea.
 * - **Cerrar** con diferencia (faltante o daño) pide motivo y deja un ajuste por autorizar; el destino ya no espera ese
 *   tránsito. Los faltantes y daños son merma autorizada.
 */
@Component({
  selector: 'app-traspaso-detalle',
  imports: [Aviso, Boton, Campo, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (traspaso(); as t) {
        <p class="insignias">
          <ui-insignia [tono]="tono(t.estado)" [texto]="etiqueta(t.estado)" />
        </p>
        <dl class="datos" data-datos>
          <dt>Folio</dt>
          <dd>{{ t.folio }}</dd>
          <dt>Origen</dt>
          <dd>{{ almacenes.nombre(t.almacenOrigenId) }}</dd>
          <dt>Destino</dt>
          <dd>{{ almacenes.nombre(t.almacenDestinoId) }}</dd>
          @if (t.motivo) {
            <dt>Motivo</dt>
            <dd>{{ t.motivo }}</dd>
          }
          <dt>Solicitó</dt>
          <dd>{{ persona(t.solicitadoPor) }}</dd>
          @if (t.enviadoEn) {
            <dt>Enviado</dt>
            <dd>{{ persona(t.enviadoPor) }} · {{ fecha(t.enviadoEn) }}</dd>
          }
          @if (t.ajusteId) {
            <dt>Ajuste</dt>
            <dd data-ajuste>La diferencia quedó en un ajuste por autorizar.</dd>
          }
        </dl>

        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo. Mientras no
            se confirme no se puede autorizar, enviar, recibir ni cerrar.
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
        @if (modo() === 'recibir') {
          <form
            class="formulario"
            novalidate
            (submit)="leer($event)"
            aria-label="Lectura de códigos"
            data-lectura
          >
            <ui-campo
              #campoCodigo
              etiqueta="Código de barras o código"
              marcador="Escanee o escriba y pulse Enter: suma una pieza recibida"
              [(valor)]="codigo"
              [error]="errorCodigo()"
              [deshabilitado]="ocupado() || porConfirmar()"
            />
            @if (aviso()) {
              <p class="ayuda" role="status" data-aviso-lectura>{{ aviso() }}</p>
            }
          </form>
          @if (cola.lecturas().length) {
            <ul aria-live="polite" aria-label="Códigos leídos" data-lecturas>
              @for (l of cola.lecturas(); track l.id) {
                <li [attr.data-estado]="l.estado">
                  <code>{{ l.codigo }}</code>
                  @switch (l.estado) {
                    @case ('esperando') {
                      Buscando…
                    }
                    @case ('sin-resultados') {
                      Ese código no está en este traspaso. No se sumó nada.
                    }
                    @case ('error') {
                      {{ l.error?.mensaje }} No se sumó; reintente o descarte.
                    }
                  }
                  @if (l.estado !== 'esperando') {
                    <button
                      uiBoton
                      type="button"
                      data-reintentar-lectura
                      [attr.aria-label]="'Reintentar ' + l.codigo"
                      (click)="cola.reintentar(l.id)"
                    >
                      Reintentar
                    </button>
                    <button
                      uiBoton
                      type="button"
                      variante="fantasma"
                      data-descartar-lectura
                      [attr.aria-label]="'Descartar ' + l.codigo"
                      (click)="cola.descartar(l.id)"
                    >
                      Descartar
                    </button>
                  }
                </li>
              }
            </ul>
          }
        }

        <table class="tabla-simple" aria-label="Productos del traspaso" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Solicitada</th>
              <th scope="col" class="cifra">Enviada</th>
              <th scope="col" class="cifra">Recibida</th>
              <th scope="col" class="cifra">Dañada</th>
              <th scope="col" class="cifra">Diferencia</th>
            </tr>
          </thead>
          <tbody>
            @for (l of t.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidadSolicitada) }}</td>
                <td class="cifra">{{ cant(l.cantidadEnviada) }}</td>
                <td class="cifra">{{ cant(l.cantidadRecibida) }}</td>
                <td class="cifra">{{ cant(l.cantidadDanada) }}</td>
                <td class="cifra">{{ cant(l.diferencia) }}</td>
              </tr>
              <!-- La captura va en un renglón propio: con dos columnas más la tabla no cabía en el panel a 1280 × 720 (IT-1229). -->
              @if (modo() === 'enviar') {
                <tr class="captura" data-captura-linea>
                  <td colspan="6">
                    <span class="campo-captura">
                      <span aria-hidden="true">Enviar ahora</span>
                      <input
                        class="entrada-cantidad"
                        type="text"
                        inputmode="decimal"
                        data-enviar-linea
                        (keydown.enter)="seleccionarTexto($event)"
                        [attr.aria-label]="'Cantidad a enviar de ' + l.nombre"
                        [value]="envio()[l.id] ?? ''"
                        (input)="poner(envio, l.id, $any($event.target).value)"
                      />
                    </span>
                  </td>
                </tr>
              }
              @if (modo() === 'recibir') {
                <tr class="captura" data-captura-linea>
                  <td colspan="6">
                    <span class="campo-captura">
                      <span aria-hidden="true">Recibida ahora</span>
                      <input
                        class="entrada-cantidad"
                        type="text"
                        inputmode="decimal"
                        data-recibida-linea
                        (keydown.enter)="volverALectura($event)"
                        [attr.aria-label]="'Cantidad recibida ahora de ' + l.nombre"
                        [value]="recibida()[l.id] ?? ''"
                        (input)="poner(recibida, l.id, $any($event.target).value)"
                      />
                    </span>
                    <span class="campo-captura">
                      <span aria-hidden="true">Dañada ahora</span>
                      <input
                        class="entrada-cantidad"
                        type="text"
                        inputmode="decimal"
                        data-danada-linea
                        (keydown.enter)="volverALectura($event)"
                        [attr.aria-label]="'Cantidad dañada ahora de ' + l.nombre"
                        [value]="danada()[l.id] ?? ''"
                        (input)="poner(danada, l.id, $any($event.target).value)"
                      />
                    </span>
                  </td>
                </tr>
              }
            }
          </tbody>
        </table>
        @if (errorModo()) {
          <p class="ayuda" role="alert" data-error-modo>{{ errorModo() }}</p>
        }

        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            (click)="modo() === 'ver' ? ref.intentarCerrar(huboCambio()) : cancelarModo()"
          >
            {{ modo() === 'ver' ? 'Cerrar' : 'Cancelar' }}
          </button>
          @if (modo() === 'ver') {
            @if (t.estado === 'solicitado' && puedeAutorizar()) {
              <button
                uiBoton
                type="button"
                variante="destructivo"
                data-rechazar
                [disabled]="ocupado() || porConfirmar()"
                (click)="rechazar()"
              >
                Rechazar
              </button>
              <button
                uiBoton
                type="button"
                variante="primario"
                data-autorizar
                [disabled]="ocupado() || porConfirmar()"
                (click)="autorizar()"
              >
                Autorizar
              </button>
            }
            @if (t.estado === 'autorizado' && puedeEnviar()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-enviar
                [disabled]="ocupado() || porConfirmar()"
                (click)="prepararEnvio()"
              >
                Enviar
              </button>
            }
            @if ((t.estado === 'enviado' || t.estado === 'recibidoParcial') && puedeRecibir()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-recibir
                [disabled]="ocupado() || porConfirmar()"
                (click)="prepararRecepcion()"
              >
                Recibir
              </button>
            }
            @if ((t.estado === 'recibido' || t.estado === 'recibidoParcial') && puedeCerrar()) {
              <button
                uiBoton
                type="button"
                data-cerrar
                [disabled]="ocupado() || porConfirmar()"
                (click)="cerrar()"
              >
                Cerrar traspaso
              </button>
            }
          } @else if (modo() === 'enviar') {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-confirmar-envio
              [disabled]="ocupado() || porConfirmar()"
              (click)="enviar()"
            >
              Confirmar envío
            </button>
          } @else {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-confirmar-recepcion
              [disabled]="ocupado() || porConfirmar() || lecturaPendiente()"
              (click)="recibir()"
            >
              Confirmar recepción
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Cargando traspaso…</p>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  styles: [
    `
      .captura td {
        border-top: 0;
        padding-top: 0;
      }
      .campo-captura {
        display: inline-flex;
        align-items: center;
        gap: var(--space-2);
        margin-right: var(--space-4);
        color: var(--text-2);
        font: var(--text-small);
      }
      .entrada-cantidad {
        width: calc(var(--space-12) * 2);
        min-height: var(--control-sm);
        padding: var(--space-1) var(--space-2);
        border: 1px solid var(--border-strong);
        border-radius: var(--radius-md);
        background: var(--surface);
        color: var(--text);
        font: var(--text-body);
        font-variant-numeric: tabular-nums;
        text-align: right;
      }
      .entrada-cantidad:focus-visible {
        outline: 2px solid var(--focus);
        outline-offset: 1px;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TraspasoDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  /**
   * Un envío (autorizar, rechazar, enviar, recibir o cerrar) sin respuesta queda congelado con su cuerpo, versión y clave
   * exactos: repetirlo recalculado o con otra clave movería el inventario dos veces. Solo sale ese mismo envío.
   */
  private readonly congelado = new EnvioCongelado<string, ResultadoDeTraspaso>();
  protected readonly porConfirmar = this.congelado.porConfirmar;

  protected readonly traspaso = signal<Traspaso | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorModo = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly modo = signal<Modo>('ver');
  protected readonly huboCambio = signal(false);
  protected readonly envio = signal<Record<string, string>>({});
  protected readonly recibida = signal<Record<string, string>>({});
  protected readonly danada = signal<Record<string, string>>({});
  protected readonly codigo = signal('');
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  private readonly campoCodigo = viewChild('campoCodigo', { read: ElementRef });

  /** La recepción en curso: un resultado de otra jamás entra a esta. */
  private readonly recepcion = signal(0);
  /** Cada código leído entra a la cola en orden y suma lo suyo (L29; IT-330, K4). */
  protected readonly cola = new ColaDeLectura(
    this.buscador(),
    (r) => this.sumarLeida(r.conceptoId),
    () => String(this.recepcion()),
  );
  /** Algo leído que todavía puede sumar: esperando o con error. Un código ajeno no suma nada y no detiene. */
  protected readonly lecturaPendiente = computed(() =>
    this.cola.lecturas().some((l) => l.estado !== 'sin-resultados'),
  );

  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  protected readonly puedeAutorizar = this.permiso(PERMISOS_INV.autorizarTraspaso);
  protected readonly puedeRecibir = this.permiso(PERMISOS_INV.recibirTraspaso);
  private readonly puedeSolicitar = this.permiso(PERMISOS_INV.solicitarTraspaso);
  /** Enviar pide `inv.traspaso.solicitar`; rechazar, `.autorizar`; cerrar, `.recibir` (DEC-129, punto 7). */
  protected readonly puedeEnviar = this.puedeSolicitar;
  protected readonly puedeCerrar = this.puedeRecibir;

  protected etiqueta = (e: EstadoDeTraspaso) => ETIQUETA_DE_TRASPASO[e];
  protected tono = (e: EstadoDeTraspaso) => TONO_DE_TRASPASO[e];
  protected persona = persona;
  protected fecha = mostrarFecha;
  protected cant = cantidad;

  /** Hay un envío o una recepción a medias (algo escrito en las cantidades de esta vez). */
  private readonly hayCaptura = () =>
    this.porConfirmar() ||
    this.cola.ocupada() ||
    (this.modo() !== 'ver' &&
      [this.envio(), this.recibida(), this.danada()].some((m) =>
        Object.values(m).some((v) => v.trim() !== ''),
      ));

  constructor() {
    void this.almacenes.asegurar();
    void this.cargar();
    // Una recepción o un envío a medias no pasa a la siguiente persona y pregunta antes de descartarse.
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    capturaDeLaSesion(this.hayCaptura, () => {
      this.modo.set('ver');
      this.envio.set({});
      this.recibida.set({});
      this.danada.set({});
      this.codigo.set('');
      vaciarCampo(this.campoCodigo());
      this.aviso.set(null);
      this.cola.vaciar();
      this.traspaso.set(null);
    });
  }

  private async cargar(): Promise<void> {
    const r = await this.api.obtenerTraspaso(this.datos.id);
    if (r.ok) this.traspaso.set(r.valor);
    else this.error.set(r.error);
  }

  protected poner(
    s: ReturnType<typeof signal<Record<string, string>>>,
    id: string,
    v: string,
  ): void {
    s.update((m) => ({ ...m, [id]: v }));
  }

  protected async cancelarModo(): Promise<void> {
    if (this.hayCaptura() && !(await confirmar(this.superposicion, PREGUNTA_DE_DESCARTE))) return;
    this.modo.set('ver');
    this.errorModo.set(null);
    this.cola.vaciar();
  }

  /** Lo que falta por llegar de una línea: enviado menos recibido y dañado. */
  private pendiente(l: LineaDeTraspaso): number {
    return restar(restar(l.cantidadEnviada, l.cantidadRecibida), l.cantidadDanada);
  }

  private async aplicar(
    _nombre: string,
    _cuerpo: unknown,
    llamada: (clave: string) => Promise<ResultadoDeTraspaso>,
    exito: string,
  ): Promise<void> {
    if (this.porConfirmar()) return;
    this.error.set(null);
    this.errorModo.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.enviar(exito, llamada));
  }

  /** Repite exactamente el envío del que no se sabe si se aplicó. */
  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.reintentar());
  }

  private async alResolver(e: EnvioResuelto<string, ResultadoDeTraspaso> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') {
      this.ocupado.set(false);
      return;
    }
    const r = e.resultado;
    if (!r.ok) {
      // No se aplicó. Otra persona cambió el traspaso: se vuelve a leer y lo capturado (cantidades de esta vez, que no
      // dependen de totales viejos) se conserva para revisarlo contra lo nuevo; nada se reenvía solo.
      if (r.error.codigo === 'core.version_obsoleta') await this.cargar();
      this.ocupado.set(false);
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió este traspaso mientras usted trabajaba. Ya se volvió a leer: revise lo que ve y lo que usted capturó, y confirme de nuevo.',
        ),
      );
      return;
    }
    this.ocupado.set(false);
    this.notificaciones.mostrar(e.datos);
    this.traspaso.set(r.valor);
    this.huboCambio.set(true);
    this.modo.set('ver');
    this.envio.set({});
    this.recibida.set({});
    this.danada.set({});
    this.cola.vaciar();
  }

  protected async autorizar(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.ocupado()) return;
    await this.aplicar(
      'autorizar',
      { v: t.version },
      (k) => this.api.autorizarTraspaso(t.id, t.version, k),
      'Traspaso autorizado',
    );
  }

  protected async rechazar(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Rechazar traspaso',
      mensaje: 'Un traspaso rechazado no mueve nada.',
      textoConfirmar: 'Rechazar traspaso',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    await this.aplicar(
      'rechazar',
      { motivo, v: t.version },
      (k) => this.api.rechazarTraspaso(t.id, motivo, t.version, k),
      'Traspaso rechazado',
    );
  }

  // ---- enviar ----

  protected prepararEnvio(): void {
    const t = this.traspaso();
    if (!t) return;
    this.envio.set(Object.fromEntries(t.lineas.map((l) => [l.id, String(l.cantidadSolicitada)])));
    this.errorModo.set(null);
    this.modo.set('enviar');
  }

  /** Sin `lineas` se envía lo solicitado; con ellas, lo que se escribió (nunca más que lo solicitado). */
  protected async enviar(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.ocupado()) return;
    const lineas: { lineaId: string; cantidad: number }[] = [];
    for (const l of t.lineas) {
      const n = aCantidad(this.envio()[l.id] ?? '');
      if (n === null || esMayor(n, l.cantidadSolicitada)) {
        this.errorModo.set(
          n === null && (this.envio()[l.id] ?? '').includes(',')
            ? errorDeCantidad(this.envio()[l.id], '')
            : `Revise la cantidad de ${l.nombre}: no puede ser mayor que la solicitada (${cantidad(l.cantidadSolicitada)}).`,
        );
        return;
      }
      if (esMayor(n, 0)) lineas.push({ lineaId: l.id, cantidad: n });
    }
    if (lineas.length === 0) {
      this.errorModo.set('Escriba al menos una cantidad a enviar.');
      return;
    }
    const todoSolicitado =
      lineas.length === t.lineas.length &&
      t.lineas.every(
        (l) => lineas.find((x) => x.lineaId === l.id)?.cantidad === l.cantidadSolicitada,
      );
    const cuerpo = { ...(todoSolicitado ? {} : { lineas }), version: t.version };
    await this.aplicar(
      'enviar',
      cuerpo,
      (k) => this.api.enviarTraspaso(t.id, cuerpo, k),
      'Traspaso enviado',
    );
  }

  // ---- recibir ----

  protected prepararRecepcion(): void {
    this.recibida.set({});
    this.danada.set({});
    this.codigo.set('');
    this.aviso.set(null);
    this.errorModo.set(null);
    this.recepcion.update((n) => n + 1);
    this.cola.vaciar();
    this.modo.set('recibir');
    setTimeout(() => this.enfocarCodigo());
  }

  private enfocarCodigo(): void {
    (this.campoCodigo()?.nativeElement as HTMLElement | undefined)?.querySelector('input')?.focus();
  }

  /** Enter en una cantidad escrita a mano deja el foco listo para la siguiente lectura (IT-330, K5). */
  protected volverALectura(evento: Event): void {
    evento.preventDefault();
    this.enfocarCodigo();
  }

  /** Al enviar no hay lectura: Enter selecciona el texto para sobrescribirlo. */
  protected seleccionarTexto(evento: Event): void {
    evento.preventDefault();
    (evento.target as HTMLInputElement).select();
  }

  /**
   * Vacía el campo avisando con `input`: si el lector escribe el código entero sin que la pantalla se repinte, vaciar solo
   * el modelo no cambia nada y el texto volvería al campo, con la lectura siguiente pegada detrás.
   */
  private soltarCodigo(): void {
    vaciarCampo(this.campoCodigo());
    (this.campoCodigo()?.nativeElement as HTMLElement | undefined)
      ?.querySelector('input')
      ?.dispatchEvent(new Event('input'));
    this.codigo.set('');
  }

  /** Un código leído entra a la cola y el campo queda libre al instante para el siguiente (L29). */
  protected leer(evento: Event): void {
    evento.preventDefault();
    if (!this.traspaso() || this.ocupado() || this.porConfirmar()) return;
    const texto = textoDelCampo(this.campoCodigo(), this.codigo()).trim();
    this.aviso.set(null);
    if (!texto) {
      this.errorCodigo.set('Escanee o escriba un código.');
      return;
    }
    this.errorCodigo.set(null);
    this.soltarCodigo();
    this.cola.encolar(texto);
    this.enfocarCodigo();
  }

  /** Busca primero entre las líneas del traspaso y, con permiso, por código en el catálogo. */
  private buscador(): BuscadorDeMostrador {
    return {
      buscar: async (texto) => {
        const minus = texto.toLowerCase();
        const lineas = this.traspaso()?.lineas ?? [];
        let linea = lineas.find((l) => l.codigo.toLowerCase() === minus);
        if (!linea && tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos)) {
          const r = await this.catalogo.listarConceptos({ pagina: 1, tamano: 5, codigo: texto });
          if (!r.ok) return r;
          const c = r.valor.datos.find(
            (x) =>
              x.codigo.toLowerCase() === minus ||
              x.codigos.some((k) => k.codigo.toLowerCase() === minus),
          );
          linea = c ? lineas.find((l) => l.conceptoId === c.id) : undefined;
        }
        const datos = linea
          ? [{ conceptoId: linea.conceptoId, codigo: linea.codigo, nombre: linea.nombre }]
          : [];
        return { ok: true, valor: { datos, total: datos.length } };
      },
    };
  }

  /** Suma una pieza recibida a la línea del producto leído. */
  private sumarLeida(conceptoId: string): void {
    const linea = this.traspaso()?.lineas.find((l) => l.conceptoId === conceptoId);
    if (!linea) return;
    const ahora = sumar(aCantidad(this.recibida()[linea.id] ?? '') ?? 0, 1);
    this.poner(this.recibida, linea.id, String(ahora));
    this.aviso.set(`${linea.codigo}: ${cantidad(ahora)} recibidas ahora.`);
  }

  /** Solo viajan las líneas con algo que recibir o dañar: lo que no se tocó no se manda. */
  protected async recibir(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.ocupado() || this.lecturaPendiente()) return;
    const lineas: { lineaId: string; cantidadRecibida: number; cantidadDanada?: number }[] = [];
    for (const l of t.lineas) {
      const r = aCantidad(this.recibida()[l.id] ?? '');
      const d = aCantidad(this.danada()[l.id] ?? '');
      const rt = this.recibida()[l.id]?.trim();
      const dt = this.danada()[l.id]?.trim();
      if ((rt && r === null) || (dt && d === null)) {
        this.errorModo.set(
          errorDeCantidad(`${rt ?? ''}${dt ?? ''}`, `Revise las cantidades de ${l.nombre}.`),
        );
        return;
      }
      const total = sumar(r ?? 0, d ?? 0);
      if (esIgual(total, 0)) continue;
      if (esMayor(total, this.pendiente(l))) {
        this.errorModo.set(
          `Lo recibido más lo dañado de ${l.nombre} no puede exceder lo que falta por llegar (${cantidad(this.pendiente(l))}).`,
        );
        return;
      }
      lineas.push({ lineaId: l.id, cantidadRecibida: r ?? 0, ...(d ? { cantidadDanada: d } : {}) });
    }
    if (lineas.length === 0) {
      this.errorModo.set('Capture al menos una pieza recibida o dañada.');
      return;
    }
    const cuerpo = { lineas, version: t.version };
    await this.aplicar(
      'recibir',
      cuerpo,
      (k) => this.api.recibirTraspaso(t.id, cuerpo, k),
      'Recepción registrada',
    );
  }

  // ---- cerrar ----

  protected async cerrar(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.ocupado()) return;
    const conDiferencia = t.lineas.some(
      (l) =>
        !esIgual(l.diferencia, 0) || esMayor(l.cantidadDanada, 0) || esMayor(this.pendiente(l), 0),
    );
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cerrar traspaso',
      mensaje: conDiferencia
        ? 'Hay faltante o daño. Se cierra con diferencia y se crea un ajuste por autorizar; el destino ya no espera ese tránsito.'
        : 'Todo se recibió: el traspaso se cierra sin más.',
      textoConfirmar: 'Cerrar traspaso',
      obligatorio: conDiferencia,
    });
    if (motivo === null) return;
    await this.aplicar(
      'cerrar',
      { m: motivo, v: t.version },
      (k) => this.api.cerrarTraspaso(t.id, t.version, k, motivo || undefined),
      'Traspaso cerrado',
    );
  }
}
