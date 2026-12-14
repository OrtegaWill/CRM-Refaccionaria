import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/comun/llamar-api';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton } from '@ui';
import { ActividadesServicio } from './actividades.servicio';
import type { ActividadConTramos, Tramo } from './actividades.tipos';
import { MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { EscrituraConIntento } from './escritura-intento';
import { ACTIVIDAD_TEXTO, fechaHora } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { LineaDeOrden } from './surtido.tipos';

/** Largo del motivo en el servidor (`Actividades.MotivoMaximo`, `Refacciones.MotivoMaximo`). */
export const LARGO_DE_MOTIVO = 300;
/** Estados en los que se cancela una línea (SPEC-TAL-003 §6.1, tabla de estados: «cancelar una línea»). */
const ADMITE_CANCELAR_LINEA = new Set(['autorizada', 'enProceso', 'enEsperaRefaccion']);
const FINALES = new Set(['entregada', 'cancelada']);
const ABIERTAS = new Set(['pendiente', 'enCurso', 'pausada']);
const LINEA_TEXTO: Readonly<Record<string, string>> = {
  autorizada: 'Autorizada',
  realizada: 'Realizada',
  cancelada: 'Cancelada',
};
/** La línea tiene actividades abiertas: el texto general de este código habla de reasignar. */
const MENSAJE_LINEA_CON_ACTIVIDAD =
  'La línea tiene actividades pendientes, en curso o en pausa: termínelas o cancélelas antes de cancelar la línea.';

type Formulario =
  | { readonly tipo: 'linea'; readonly linea: LineaDeOrden }
  | { readonly tipo: 'actividad'; readonly actividad: ActividadConTramos }
  | { readonly tipo: 'tramo'; readonly actividad: ActividadConTramos; readonly tramo: Tramo };

/** «2026-12-10T16:00:00Z» → «2026-12-10T10:00» en la hora local, para `datetime-local`. */
export function aLocal(iso: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (isNaN(d.getTime())) return '';
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${dos(d.getMonth() + 1)}-${dos(d.getDate())}T${dos(d.getHours())}:${dos(d.getMinutes())}`;
}

const claveDe = (f: Formulario): string =>
  f.tipo === 'linea'
    ? `linea-${f.linea.lineaId}`
    : f.tipo === 'actividad'
      ? `actividad-${f.actividad.id}`
      : `tramo-${f.tramo.id}`;

/**
 * Mano de obra y actividades de la orden, en «Trabajo» (IT-602; SPEC-TAL-003 §6.1 punto 4): cancelar una línea de mano
 * de obra autorizada, cancelar una actividad abierta y corregir un tramo de tiempo. Sin importes. Cada escritura usa
 * `EscrituraConIntento`: sin respuesta queda congelada y solo se repite igual.
 */
@Component({
  selector: 'app-taller-ejecucion',
  imports: [Aviso, Boton, NgTemplateOutlet],
  template: `
    <section class="tarjeta" aria-labelledby="titulo-ejecucion" data-ejecucion>
      <h3 id="titulo-ejecucion">Mano de obra y actividades</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (escritura.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir-envio
            [disabled]="escritura.sinServidor() || escritura.enviando()"
            (click)="escritura.reintentar()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>{{ e }}</ui-aviso>
      }
      @if (hecho(); as h) {
        <div tabindex="-1" data-hecho>
          <ui-aviso tono="correcto">{{ h }}</ui-aviso>
        </div>
      }
      @if (cargando()) {
        <p data-cargando>Cargando la mano de obra y las actividades…</p>
      } @else {
        <h4>Líneas de mano de obra</h4>
        <ul class="lista" aria-label="Líneas de mano de obra">
          @for (l of manoDeObra(); track l.lineaId) {
            <li [attr.data-linea]="l.lineaId">
              {{ l.numero }}. {{ l.descripcion }} · {{ estadoDeLinea(l.estado) }}
              @if (cancelaLinea(l)) {
                <button
                  uiBoton
                  type="button"
                  data-cancelar-linea
                  [attr.data-abre]="'linea-' + l.lineaId"
                  [disabled]="escritura.ocupado()"
                  (click)="abrir({ tipo: 'linea', linea: l })"
                >
                  Cancelar línea
                </button>
              }
              @if (abiertoEs('linea-' + l.lineaId)) {
                <form
                  class="paso"
                  data-form-linea
                  [attr.aria-label]="'Cancelar la línea ' + l.descripcion"
                  (submit)="enviar($event)"
                  (keydown.escape)="cerrarFormulario()"
                >
                  <ng-container *ngTemplateOutlet="campoMotivo" />
                  <div class="acciones">
                    <button uiBoton type="submit" data-confirmar [disabled]="escritura.bloqueado()">
                      Cancelar la línea
                    </button>
                    <button
                      uiBoton
                      type="button"
                      data-no
                      [disabled]="escritura.ocupado()"
                      (click)="cerrarFormulario()"
                    >
                      No cancelar
                    </button>
                  </div>
                </form>
              }
            </li>
          } @empty {
            <li data-sin-mano-de-obra>La orden no tiene líneas de mano de obra autorizadas.</li>
          }
        </ul>

        <h4>Actividades</h4>
        <ul class="lista" aria-label="Actividades">
          @for (a of actividades(); track a.id) {
            <li [attr.data-actividad]="a.id">
              {{ a.descripcion }} · {{ a.tecnico.nombre }} · {{ estadoDeActividad(a.estado) }} ·
              {{ a.minutosReales }} min
              @if (cancelaActividad(a)) {
                <button
                  uiBoton
                  type="button"
                  data-cancelar-actividad
                  [attr.data-abre]="'actividad-' + a.id"
                  [disabled]="escritura.ocupado()"
                  (click)="abrir({ tipo: 'actividad', actividad: a })"
                >
                  Cancelar actividad
                </button>
              }
              @if (abiertoEs('actividad-' + a.id)) {
                <form
                  class="paso"
                  data-form-actividad
                  [attr.aria-label]="'Cancelar la actividad ' + a.descripcion"
                  (submit)="enviar($event)"
                  (keydown.escape)="cerrarFormulario()"
                >
                  <ng-container *ngTemplateOutlet="campoMotivo" />
                  <div class="acciones">
                    <button uiBoton type="submit" data-confirmar [disabled]="escritura.bloqueado()">
                      Cancelar la actividad
                    </button>
                    <button
                      uiBoton
                      type="button"
                      data-no
                      [disabled]="escritura.ocupado()"
                      (click)="cerrarFormulario()"
                    >
                      No cancelar
                    </button>
                  </div>
                </form>
              }
              @if (corrige() && a.tramos.length) {
                <ul class="lista" [attr.aria-label]="'Tramos de ' + a.descripcion">
                  @for (t of a.tramos; track t.id) {
                    <li [attr.data-tramo]="t.id">
                      {{ fecha(t.inicio) }} a {{ t.fin ? fecha(t.fin) : 'sin cerrar' }}
                      @if (t.corregido) {
                        · corregido: {{ t.corregido }}
                      }
                      <button
                        uiBoton
                        type="button"
                        data-corregir-tramo
                        [attr.data-abre]="'tramo-' + t.id"
                        [disabled]="escritura.ocupado()"
                        (click)="abrir({ tipo: 'tramo', actividad: a, tramo: t })"
                      >
                        Corregir tramo
                      </button>
                      @if (abiertoEs('tramo-' + t.id)) {
                        <form
                          class="paso"
                          data-form-tramo
                          [attr.aria-label]="
                            'Corregir el tramo de ' + a.descripcion + ' del ' + fecha(t.inicio)
                          "
                          (submit)="enviar($event)"
                          (keydown.escape)="cerrarFormulario()"
                        >
                          <div class="campo-nativo">
                            <label for="ejec-inicio">Inicio</label>
                            <input
                              id="ejec-inicio"
                              type="datetime-local"
                              data-inicio
                              [value]="inicio()"
                              [attr.aria-invalid]="errorInicio() ? true : null"
                              [attr.aria-describedby]="errorInicio() ? 'ejec-inicio-error' : null"
                              (input)="inicio.set($any($event.target).value)"
                            />
                            @if (errorInicio(); as e) {
                              <p id="ejec-inicio-error" class="error-campo" role="alert">{{ e }}</p>
                            }
                          </div>
                          <div class="campo-nativo">
                            <label for="ejec-fin">Fin</label>
                            <input
                              id="ejec-fin"
                              type="datetime-local"
                              data-fin
                              [value]="fin()"
                              (input)="fin.set($any($event.target).value)"
                            />
                          </div>
                          <ng-container *ngTemplateOutlet="campoMotivo" />
                          <div class="acciones">
                            <button
                              uiBoton
                              type="submit"
                              data-confirmar
                              [disabled]="escritura.bloqueado()"
                            >
                              Guardar la corrección
                            </button>
                            <button
                              uiBoton
                              type="button"
                              data-no
                              [disabled]="escritura.ocupado()"
                              (click)="cerrarFormulario()"
                            >
                              No corregir
                            </button>
                          </div>
                        </form>
                      }
                    </li>
                  }
                </ul>
              }
            </li>
          } @empty {
            <li data-sin-actividades>La orden no tiene actividades.</li>
          }
        </ul>
      }
      <ng-template #campoMotivo>
        <div class="campo-nativo">
          <label for="ejec-motivo">Motivo</label>
          <textarea
            id="ejec-motivo"
            data-motivo
            [maxLength]="largoMotivo"
            [value]="motivo()"
            [attr.aria-invalid]="errorCaptura() ? true : null"
            [attr.aria-describedby]="errorCaptura() ? 'ejec-motivo-error' : null"
            (input)="motivo.set($any($event.target).value)"
          ></textarea>
          @if (errorCaptura(); as e) {
            <p id="ejec-motivo-error" class="error-campo" role="alert" data-error-captura>
              {{ e }}
            </p>
          }
        </div>
      </ng-template>
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EjecucionDeLaOrden implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();

  private readonly actividadesApi = inject(ActividadesServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly escritura = new EscrituraConIntento();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly largoMotivo = LARGO_DE_MOTIVO;
  protected readonly fecha = fechaHora;
  protected readonly estadoDeActividad = (e: string) => ACTIVIDAD_TEXTO[e] ?? e;
  protected readonly estadoDeLinea = (e: string) => LINEA_TEXTO[e] ?? e;

  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly errorInicio = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  private readonly lineas = signal<readonly LineaDeOrden[]>([]);
  protected readonly actividades = signal<readonly ActividadConTramos[]>([]);
  protected readonly abierto = signal<Formulario | null>(null);
  protected readonly motivo = signal('');
  protected readonly inicio = signal('');
  protected readonly fin = signal('');

  private readonly permisos = computed(() => this.sesion.permisos());
  private readonly presupuesta = computed(() =>
    tienePermiso(this.permisos(), PERMISOS_TAL.presupuestar),
  );
  private readonly registraActividad = computed(() =>
    tienePermiso(this.permisos(), PERMISOS_TAL.actividad),
  );
  protected readonly corrige = computed(
    () =>
      tienePermiso(this.permisos(), PERMISOS_TAL.configurar) && !FINALES.has(this.orden().estado),
  );

  /** Solo las líneas de mano de obra que llegaron a autorizarse (no las propuestas ni las rechazadas). */
  protected readonly manoDeObra = computed(() =>
    this.lineas().filter((l) => l.tipo === 'manoObra' && l.estado in LINEA_TEXTO),
  );

  protected readonly cancelaLinea = (l: LineaDeOrden) =>
    this.presupuesta() &&
    l.estado === 'autorizada' &&
    ADMITE_CANCELAR_LINEA.has(this.orden().estado);
  protected readonly cancelaActividad = (a: ActividadConTramos) =>
    this.registraActividad() && ABIERTAS.has(a.estado) && !FINALES.has(this.orden().estado);
  protected readonly abiertoEs = (clave: string) => {
    const f = this.abierto();
    return !!f && claveDe(f) === clave;
  };

  ngOnInit(): void {
    void this.cargar();
  }

  async cargar(): Promise<void> {
    this.error.set(null);
    this.cargando.set(true);
    const id = this.orden().id;
    const [lineas, actividades] = await Promise.all([
      this.surtido.lineas(id),
      this.actividadesApi.actividadesConTramos(id),
    ]);
    this.cargando.set(false);
    if (!lineas.ok) return this.error.set(lineas.error.mensaje);
    if (!actividades.ok) return this.error.set(actividades.error.mensaje);
    this.lineas.set(lineas.valor.elementos);
    this.actividades.set(actividades.valor.elementos);
  }

  protected abrir(f: Formulario): void {
    if (this.escritura.ocupado()) return;
    this.abierto.set(f);
    this.motivo.set('');
    this.errorCaptura.set(null);
    this.errorInicio.set(null);
    this.errorEnvio.set(null);
    this.hecho.set(null);
    if (f.tipo === 'tramo') {
      this.inicio.set(aLocal(f.tramo.inicio));
      this.fin.set(aLocal(f.tramo.fin));
    }
    this.enfocar(f.tipo === 'tramo' ? '#ejec-inicio' : '#ejec-motivo');
  }

  protected cerrarFormulario(): void {
    const f = this.abierto();
    if (!f || this.escritura.ocupado()) return;
    this.abierto.set(null);
    this.enfocar(`[data-abre="${claveDe(f)}"]`);
  }

  protected enviar(evento: Event): void {
    evento.preventDefault();
    const f = this.abierto();
    if (!f || this.escritura.bloqueado()) return;
    const motivo = this.motivo().trim();
    this.errorCaptura.set(motivo ? null : 'Escriba el motivo.');
    this.errorInicio.set(null);
    if (f.tipo === 'tramo') return this.corregir(f.actividad, f.tramo, motivo);
    if (!motivo) return;
    const ordenId = this.orden().id;
    if (f.tipo === 'linea') {
      const cuerpo = { motivo, version: this.orden().version };
      void this.escritura.enviar(
        { lineaId: f.linea.lineaId, ...cuerpo },
        (k) => this.actividadesApi.cancelarLinea(ordenId, f.linea.lineaId, cuerpo, k),
        (r) => this.alResolver(r, `La línea «${f.linea.descripcion}» quedó cancelada.`),
      );
    } else {
      const actividadId = f.actividad.id;
      void this.escritura.enviar(
        { actividadId, motivo },
        (k) => this.actividadesApi.cancelarActividad(ordenId, actividadId, motivo, k),
        (r) => this.alResolver(r, `La actividad «${f.actividad.descripcion}» quedó cancelada.`),
      );
    }
  }

  private corregir(a: ActividadConTramos, t: Tramo, motivo: string): void {
    const inicio = new Date(this.inicio());
    const fin = new Date(this.fin());
    const falta = isNaN(inicio.getTime())
      ? 'Escriba la fecha y hora de inicio.'
      : isNaN(fin.getTime())
        ? 'Escriba la fecha y hora de fin: un tramo se corrige cerrado.'
        : fin.getTime() <= inicio.getTime()
          ? 'El fin debe ser posterior al inicio.'
          : fin.getTime() > Date.now()
            ? 'El fin no puede estar en el futuro.'
            : null;
    this.errorInicio.set(falta);
    if (falta || !motivo) return;
    const cuerpo = {
      inicio: inicio.toISOString(),
      fin: fin.toISOString(),
      motivo,
      version: t.version,
    };
    const ordenId = this.orden().id;
    void this.escritura.enviar(
      { tramoId: t.id, ...cuerpo },
      (k) => this.actividadesApi.corregirTramo(ordenId, a.id, t.id, cuerpo, k),
      (r) => this.alResolver(r, 'El tramo quedó corregido.'),
    );
  }

  private async alResolver(
    r: ResultadoApi<{ readonly version: number }>,
    exito: string,
  ): Promise<void> {
    if (r.ok) {
      this.abierto.set(null);
      this.hecho.set(exito);
      this.cambiada.emit(r.valor.version);
      await this.cargar();
      this.enfocar('[data-hecho]');
      return;
    }
    this.mostrarError(r.error);
    if (esConflicto(r.error) || r.error.codigo === 'tal.actividad.transicion_invalida') {
      this.abierto.set(null);
      this.cambiada.emit(null);
      await this.cargar();
    }
  }

  private mostrarError(e: ErrorDeApi): void {
    if (e.codigo === 'tal.actividad.tramo_traslapado') return this.errorInicio.set(e.mensaje);
    this.errorEnvio.set(
      e.codigo === 'tal.asignacion.actividad_abierta' ? MENSAJE_LINEA_CON_ACTIVIDAD : e.mensaje,
    );
  }

  private enfocar(selector: string): void {
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }
}
