import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { ActividadesServicio } from './actividades.servicio';
import type { ActividadRespuesta, MiActividad } from './actividades.tipos';
import { RelojDelServidor, duracion, segundosTrabajados } from './cronometro';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { ACTIVIDAD_TEXTO, estadoLegible, fechaHora } from './etiquetas';
import { FotosDeIngreso } from './fotos';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { SinConexion } from './sin-conexion';

export const MILISEGUNDOS_ENTRE_LECTURAS_DE_TRABAJOS = 60_000;
export const ENTIDAD_FOTOS_PROCESO = 'tal_orden_proceso';
const CODIGO_EN_CURSO = 'tal.tecnico.con_actividad_en_curso';

type Panel = 'pausar' | 'terminar' | 'incidencia';

interface Pregunta {
  readonly nueva: MiActividad;
  readonly otra: MiActividad;
}

/**
 * «Mis trabajos» del mecánico (SPEC-TAL-003 §6.1 punto 11; OC-25), pensada para teléfono desde 390 px: tarjetas con un
 * botón grande según el estado, cronómetro con la hora del servidor, pedir refacciones, reportar incidencia con foto y
 * trabajo adicional. No muestra importes ni datos fiscales.
 */
@Component({
  selector: 'app-taller-mis-trabajos',
  imports: [SinConexion, Aviso, Boton, EstadoVacio, FotosDeIngreso, Insignia, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-mis-trabajos">
      <header class="encabezado">
        <h2 id="titulo-mis-trabajos">Mis trabajos</h2>
        <button uiBoton type="button" data-releer (click)="cargar()">Actualizar</button>
      </header>
      <app-taller-sin-conexion />
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>{{ e }}</ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir-envio
            [disabled]="envio.sinServidor()"
            (click)="repetir()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }
      @if (trabajos(); as ts) {
        @if (!ts.length) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="No tiene trabajos pendientes"
            descripcion="Aparecen aquí cuando el jefe de taller se los asigna."
          >
            <button uiBoton accion type="button" (click)="cargar()">Volver a leer</button>
          </ui-estado-vacio>
        } @else {
          <ul class="lista tarjetas" aria-label="Mis trabajos">
            @for (t of ts; track t.id) {
              <li class="tarjeta" [attr.data-trabajo]="t.id">
                <div class="encabezado">
                  <strong>Orden {{ t.folio }} · {{ t.unidad.identificador }}</strong>
                  <ui-insignia
                    [tono]="t.estado === 'enCurso' ? 'advertencia' : 'neutra'"
                    [texto]="estadoDe(t.estado)"
                  />
                </div>
                @if (t.unidad.descripcion) {
                  <p>{{ t.unidad.descripcion }}</p>
                }
                <p>{{ t.descripcion }}</p>
                <p>
                  Orden: {{ estadoOrden(t.estadoOrden) }}
                  @if (t.fechaPrometida) {
                    · prometida {{ fecha(t.fechaPrometida) }}
                  }
                  @if (t.tiempoEstimadoMin !== null) {
                    · estimado {{ t.tiempoEstimadoMin }} min
                  }
                </p>
                <p data-cronometro>Tiempo trabajado: {{ tiempoDe(t) }}</p>
                @if (t.refaccionesPendientes > 0) {
                  <p data-pendientes>Refacciones por surtir: {{ t.refaccionesPendientes }}</p>
                }
                <div class="acciones">
                  @if (t.estado === 'enCurso') {
                    <button
                      uiBoton
                      type="button"
                      variante="primario"
                      class="grande"
                      data-terminar
                      [disabled]="envio.ocupado()"
                      (click)="abrir(t, 'terminar')"
                    >
                      Terminar
                    </button>
                    <button
                      uiBoton
                      type="button"
                      class="grande"
                      data-pausar
                      [disabled]="envio.ocupado()"
                      (click)="abrir(t, 'pausar')"
                    >
                      Pausar
                    </button>
                  } @else if (t.estado === 'pendiente' || t.estado === 'pausada') {
                    <button
                      uiBoton
                      type="button"
                      variante="primario"
                      class="grande"
                      data-comenzar
                      [disabled]="envio.bloqueado()"
                      (click)="comenzar(t)"
                    >
                      Comenzar
                    </button>
                  }
                </div>
                <div class="acciones">
                  @if (puedePedir()) {
                    <button
                      uiBoton
                      type="button"
                      data-pedir
                      [disabled]="envio.bloqueado()"
                      (click)="pedirRefacciones(t)"
                    >
                      Pedir refacciones
                    </button>
                  }
                  <button
                    uiBoton
                    type="button"
                    data-incidencia
                    [disabled]="envio.ocupado()"
                    (click)="abrir(t, 'incidencia')"
                  >
                    Reportar incidencia
                  </button>
                  @if (puedeHallazgo()) {
                    <a
                      class="enlace-accion"
                      data-adicional
                      [routerLink]="['/taller/ordenes', t.ordenId]"
                      [queryParams]="{ pestana: 'diagnostico' }"
                    >
                      Reportar trabajo adicional
                    </a>
                  }
                </div>

                @if (pregunta(); as p) {
                  @if (p.nueva.id === t.id) {
                    <ui-aviso tono="advertencia" data-pregunta>
                      Tiene corriendo «{{ p.otra.descripcion }}» (orden {{ p.otra.folio }}). ¿Pausar
                      esa y comenzar esta?
                      <button
                        uiBoton
                        type="button"
                        data-pausar-y-comenzar
                        [disabled]="envio.bloqueado()"
                        (click)="cambiarDeTrabajo()"
                      >
                        Pausar esa y comenzar esta
                      </button>
                      <button uiBoton type="button" data-no-cambiar (click)="pregunta.set(null)">
                        No
                      </button>
                    </ui-aviso>
                  }
                }

                @if (abierto()?.id === t.id) {
                  <form class="paso" data-panel (submit)="guardar($event, t)">
                    @if (panel() === 'pausar') {
                      <div class="campo-nativo">
                        <label [for]="'motivo-' + t.id">Por qué se pausa</label>
                        <textarea
                          [id]="'motivo-' + t.id"
                          data-motivo
                          maxlength="300"
                          [value]="texto()"
                          (input)="texto.set($any($event.target).value)"
                        ></textarea>
                      </div>
                    } @else if (panel() === 'terminar') {
                      @if (t.clase !== 'diagnostico') {
                        <fieldset>
                          <legend>¿Quedó hecho el trabajo?</legend>
                          <label class="opcion">
                            <input
                              type="radio"
                              [name]="'hecho-' + t.id"
                              data-hecho-si
                              [checked]="realizado() === true"
                              (change)="realizado.set(true)"
                            />
                            Sí
                          </label>
                          <label class="opcion">
                            <input
                              type="radio"
                              [name]="'hecho-' + t.id"
                              data-hecho-no
                              [checked]="realizado() === false"
                              (change)="realizado.set(false)"
                            />
                            No
                          </label>
                        </fieldset>
                      }
                      <div class="campo-nativo">
                        <label [for]="'obs-' + t.id">Observaciones (opcional)</label>
                        <textarea
                          [id]="'obs-' + t.id"
                          data-observaciones
                          [value]="texto()"
                          (input)="texto.set($any($event.target).value)"
                        ></textarea>
                      </div>
                    } @else {
                      <div class="campo-nativo">
                        <label [for]="'inc-' + t.id">Qué pasó</label>
                        <textarea
                          [id]="'inc-' + t.id"
                          data-descripcion
                          maxlength="300"
                          [value]="texto()"
                          (input)="texto.set($any($event.target).value)"
                        ></textarea>
                      </div>
                      <app-taller-fotos
                        [ordenId]="t.ordenId"
                        [entidad]="entidadDeFotos"
                        titulo="Fotografía de la incidencia"
                        (subidas)="archivos.set($event)"
                        (sinSubir)="sinSubir.set($event)"
                      />
                    }
                    @if (errorCaptura(); as e) {
                      <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
                    }
                    <div class="acciones">
                      <button
                        uiBoton
                        type="submit"
                        class="grande"
                        data-guardar
                        [disabled]="envio.bloqueado()"
                      >
                        {{ textoDeGuardar() }}
                      </button>
                      <button uiBoton type="button" data-cancelar-panel (click)="cerrar()">
                        Cancelar
                      </button>
                    </div>
                  </form>
                }
              </li>
            }
          </ul>
        }
      } @else if (!error()) {
        <p data-cargando>Cargando sus trabajos…</p>
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MisTrabajos {
  private readonly api = inject(ActividadesServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly reloj = new RelojDelServidor();
  private readonly idDeIncidencia = new IdDeCaptura();

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly entidadDeFotos = ENTIDAD_FOTOS_PROCESO;
  protected readonly fecha = fechaHora;
  protected readonly estadoOrden = estadoLegible;
  protected readonly estadoDe = (e: string) => ACTIVIDAD_TEXTO[e] ?? e;

  protected readonly trabajos = signal<readonly MiActividad[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  protected readonly abierto = signal<MiActividad | null>(null);
  protected readonly panel = signal<Panel | null>(null);
  protected readonly texto = signal('');
  protected readonly realizado = signal<boolean | null>(null);
  protected readonly archivos = signal<readonly string[]>([]);
  protected readonly sinSubir = signal(0);
  protected readonly pregunta = signal<Pregunta | null>(null);
  private readonly tic = signal(0);
  private consulta = 0;
  private siguiente: (() => Promise<void>) | null = null;

  protected readonly puedePedir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.solicitarRefaccion),
  );
  protected readonly puedeHallazgo = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_TAL.diagnosticar) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultar),
  );
  protected readonly textoDeGuardar = computed(() =>
    this.panel() === 'pausar'
      ? 'Pausar'
      : this.panel() === 'terminar'
        ? 'Terminar trabajo'
        : 'Reportar',
  );

  constructor() {
    void this.cargar();
    const reloj = setInterval(() => this.tic.update((n) => n + 1), 1000);
    const lectura = setInterval(
      () => void this.cargar(true),
      MILISEGUNDOS_ENTRE_LECTURAS_DE_TRABAJOS,
    );
    // Al volver al teléfono se lee otra vez: mientras estuvo suspendido el reloj pudo quedarse atrás.
    const alVolver = () => {
      if (document.visibilityState === 'visible') void this.cargar(true);
    };
    document.addEventListener('visibilitychange', alVolver);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(reloj);
      clearInterval(lectura);
      document.removeEventListener('visibilitychange', alVolver);
    });
  }

  protected tiempoDe(t: MiActividad): string {
    this.tic();
    return duracion(segundosTrabajados(t.minutosReales, t.tramoAbiertoDesde, this.reloj.ahora()));
  }

  /** La guardia de la ruta: salir con un envío sin respuesta o fotografías sin subir pide confirmación. */
  async puedeSalir(): Promise<boolean> {
    if (!this.envio.porConfirmar() && this.sinSubir() === 0) return true;
    return confirmar(this.superposicion, {
      titulo: '¿Salir de sus trabajos?',
      mensaje: this.envio.porConfirmar()
        ? 'Hay un envío sin respuesta: pudo quedar guardado. Si sale, revise antes de repetirlo.'
        : 'Hay fotografías sin subir y se perderán.',
      textoConfirmar: 'Salir',
      destructiva: true,
    });
  }

  protected async cargar(silenciosa = false): Promise<void> {
    if (silenciosa && this.envio.ocupado()) return;
    const mia = ++this.consulta;
    const r = await this.api.misTrabajos();
    if (mia !== this.consulta) return;
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      return;
    }
    this.error.set(null);
    this.reloj.fijar(r.valor.horaDelServidor);
    this.trabajos.set(r.valor.pagina.datos);
  }

  protected abrir(t: MiActividad, panel: Panel): void {
    this.abierto.set(t);
    this.panel.set(panel);
    this.texto.set('');
    this.realizado.set(null);
    this.archivos.set([]);
    this.sinSubir.set(0);
    this.errorCaptura.set(null);
    this.pregunta.set(null);
    this.limpiarAvisos();
  }

  protected cerrar(): void {
    this.abierto.set(null);
    this.panel.set(null);
    this.sinSubir.set(0);
  }

  private limpiarAvisos(): void {
    this.errorEnvio.set(null);
    this.hecho.set(null);
  }

  /** Con otra actividad corriendo, se pregunta antes de pausarla (una sola a la vez por mecánico). */
  protected async comenzar(t: MiActividad): Promise<void> {
    if (this.envio.bloqueado()) return;
    this.cerrar();
    this.limpiarAvisos();
    const otra = (this.trabajos() ?? []).find((x) => x.estado === 'enCurso' && x.id !== t.id);
    if (otra) {
      this.pregunta.set({ nueva: t, otra });
      return;
    }
    await this.iniciar(t);
  }

  protected async cambiarDeTrabajo(): Promise<void> {
    const p = this.pregunta();
    if (!p || this.envio.bloqueado()) return;
    this.pregunta.set(null);
    await this.enviar(
      (clave) =>
        this.api.pausar(
          p.otra.ordenId,
          p.otra.id,
          `Comenzó otro trabajo (orden ${p.nueva.folio}).`,
          clave,
        ),
      () => {
        this.siguiente = () => this.iniciar(p.nueva);
      },
    );
  }

  private iniciar(t: MiActividad): Promise<void> {
    return this.enviar(
      (clave) => this.api.iniciar(t.ordenId, t.id, clave),
      () => this.hecho.set('Trabajo comenzado.'),
      async (r) => {
        if (r.ok || r.error.codigo !== CODIGO_EN_CURSO) return false;
        await this.cargar();
        const id = r.error.cuerpo?.['actividadId'];
        const otra = (this.trabajos() ?? []).find((x) => x.id === id);
        if (!otra) return false;
        this.pregunta.set({ nueva: t, otra });
        return true;
      },
    );
  }

  protected async guardar(evento: Event, t: MiActividad): Promise<void> {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    this.errorCaptura.set(null);
    this.limpiarAvisos();
    const texto = this.texto().trim();
    const panel = this.panel();
    if (panel === 'pausar') {
      if (!texto) return this.errorCaptura.set('Escriba por qué se pausa.');
      await this.enviar(
        (clave) => this.api.pausar(t.ordenId, t.id, texto, clave),
        () => this.terminado('Trabajo en pausa.'),
      );
    } else if (panel === 'terminar') {
      const conLinea = t.clase !== 'diagnostico';
      if (conLinea && this.realizado() === null)
        return this.errorCaptura.set('Responda si quedó hecho el trabajo.');
      const cuerpo = {
        ...(texto ? { observaciones: texto } : {}),
        ...(conLinea ? { lineaRealizada: this.realizado()! } : {}),
      };
      await this.enviar(
        (clave) => this.api.terminar(t.ordenId, t.id, cuerpo, clave),
        () => this.terminado('Trabajo terminado.'),
      );
    } else if (panel === 'incidencia') {
      if (!texto) return this.errorCaptura.set('Describa la incidencia.');
      if (this.sinSubir() > 0) return this.errorCaptura.set('Espere a que suban las fotografías.');
      const archivoIds = this.archivos();
      const datos = {
        descripcion: texto,
        ...(archivoIds.length ? { archivoIds } : {}),
      };
      const actividadId = this.idDeIncidencia.de({ ordenId: t.ordenId, ...datos });
      await this.enviar(
        (clave) => this.api.incidencia(t.ordenId, { actividadId, ...datos }, clave),
        () => {
          this.idDeIncidencia.olvidar();
          this.terminado('Incidencia reportada.');
        },
      );
    }
  }

  private terminado(mensaje: string): void {
    this.cerrar();
    this.hecho.set(mensaje);
  }

  protected async pedirRefacciones(t: MiActividad): Promise<void> {
    if (this.envio.ocupado()) return;
    this.cerrar();
    this.limpiarAvisos();
    await this.enviar(
      (clave) => this.surtido.solicitar(t.ordenId, [], clave),
      () => this.hecho.set('Se avisó al almacén.'),
    );
  }

  private async enviar<T = ActividadRespuesta>(
    llamada: (clave: string) => Promise<ResultadoApi<T>>,
    alExito: () => void,
    alFallar?: (r: ResultadoApi<T>) => Promise<boolean>,
  ): Promise<void> {
    await this.envio.enviar(llamada, async (r) => {
      if (r.ok) {
        alExito();
        await this.cargar();
        return;
      }
      if (await alFallar?.(r)) return;
      this.errorEnvio.set(r.error.mensaje);
      if (esConflicto(r.error)) await this.cargar();
    });
    await this.continuar();
  }

  protected async repetir(): Promise<void> {
    await this.envio.reintentar();
    await this.continuar();
  }

  private async continuar(): Promise<void> {
    const paso = this.siguiente;
    if (!paso || this.envio.ocupado()) return;
    this.siguiente = null;
    await paso();
  }
}
