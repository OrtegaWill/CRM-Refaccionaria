import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  TallerServicio,
  type EntradaDeBitacora,
  type ErrorDeApi,
  type OrdenDetalle,
  type RecepcionGuardada,
} from '@nucleo/taller';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, Insignia, SuperposicionServicio } from '@ui';
import { Pestanas, type Pestana } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { descargarArchivo } from '../reportes/descargar';
import { Aceptacion } from './aceptacion';
import { AsignacionDeLaOrden } from './asignacion';
import { CalidadDeLaOrden } from './calidad';
import { CancelacionDeLaOrden, type ModoDeCancelacion } from './cancelacion';
import { CierreDeLaOrden, type DestinoDeCierre } from './cierre';
import { ComplementarioDeLaOrden } from './complementario';
import { Diagnostico } from './diagnostico';
import { EjecucionDeLaOrden } from './ejecucion';
import { EntregaDeLaOrden } from './entrega';
import { GarantiasActivas } from './garantias-activas';
import {
  COMBUSTIBLE_TEXTO,
  accionLegible,
  alertaLegible,
  estadoLegible,
  fechaHora,
  tonoDeEstado,
} from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { PresupuestoDeOrden } from './presupuesto';
import { RecomendacionesAnteriores } from './recomendaciones-anteriores';
import { RefaccionesDeOrden } from './refacciones';
import { ReingresoDePieza } from './reingreso';
import { SinConexion } from './sin-conexion';
import { MENSAJE_TERMINADO, TerminarTrabajo } from './terminar-trabajo';

export const TAMANO_DE_BITACORA = 25;
/** «Entrega» aloja el cierre, el cobro complementario, el crédito y la entrega. */
const PESTANAS: readonly Pestana[] = [
  { clave: 'recepcion', etiqueta: 'Recepción' },
  { clave: 'diagnostico', etiqueta: 'Diagnóstico' },
  { clave: 'presupuesto', etiqueta: 'Presupuesto' },
  { clave: 'trabajo', etiqueta: 'Trabajo' },
  { clave: 'entrega', etiqueta: 'Entrega' },
  { clave: 'bitacora', etiqueta: 'Bitácora' },
];
/** Lo que esta pantalla sabe hacer con un código de `acciones`; el resto lo traen las siguientes iteraciones. */
const ATENDIDAS = new Set([
  'editarRecepcion',
  'aceptar',
  'asignar',
  'cancelar',
  'clasificarConsumo',
  'registrarCalidad',
  'cerrar',
  'cobroComplementario',
  'pasarACredito',
  'entregar',
  'terminarTrabajo',
  'reingresar',
]);
/** Se hacen por línea o actividad en «Trabajo» (o en almacén): tienen pantalla y no llevan botón en el encabezado. */
const POR_LINEA = new Set([
  'solicitarSurtido',
  'completarReservas',
  'entregarRefaccion',
  'devolverRefaccion',
  'ajustarRequerido',
  'sustituir',
  'cancelarLinea',
  'registrarActividad',
]);
const EN_TELEFONO = new Set(['registrarCalidad', 'pasarACredito', 'entregar']);

/**
 * Ficha de la orden (SPEC-TAL-001 §6.1, punto 8). El encabezado muestra el estado y un botón por cada código de `acciones`:
 * la pantalla no repite la máquina de estados. «Trabajo» trae las refacciones de la orden (OC-24); «Entrega», el cierre técnico, el crédito y la entrega, o un vacío.
 * En teléfono es de lectura (excepción de `diseno-interfaz.md` §3.4, DEC-209 D8): los botones se ocultan por CSS.
 */
@Component({
  selector: 'app-taller-orden-ficha',
  imports: [
    SinConexion,
    Aceptacion,
    AsignacionDeLaOrden,
    Aviso,
    Boton,
    CalidadDeLaOrden,
    CancelacionDeLaOrden,
    CierreDeLaOrden,
    ComplementarioDeLaOrden,
    Diagnostico,
    EjecucionDeLaOrden,
    EntregaDeLaOrden,
    GarantiasActivas,
    Insignia,
    PiePaginacion,
    Pestanas,
    PresupuestoDeOrden,
    RecomendacionesAnteriores,
    RefaccionesDeOrden,
    ReingresoDePieza,
    RouterLink,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-orden">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          @if (e.clase === 'no-existe') {
            <span data-no-existe>
              Esta orden no está en su sucursal o no existe. Las órdenes de otra sucursal solo se
              ven en el expediente de la unidad.
            </span>
            <button uiBoton type="button" data-volver-ordenes (click)="volver()">
              Volver a las órdenes
            </button>
          } @else {
            {{ e.mensaje }}
          }
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (orden(); as o) {
        <header class="encabezado">
          <h2 id="titulo-orden">Orden {{ o.folio }}</h2>
          <span class="acciones">
            <ui-insignia [tono]="tono(o.estado)" [texto]="estado(o.estado)" />
            @if (o.sinAceptacion) {
              <ui-insignia tono="advertencia" texto="Sin aceptación" data-sin-aceptacion />
            }
            <!-- «Sin aceptación» ya va en su insignia: la alerta del mismo nombre no se repite (IT-872). -->
            @for (a of alertasDe(o); track a) {
              <ui-insignia tono="advertencia" [texto]="alerta(a)" />
            }
          </span>
        </header>
        <app-taller-sin-conexion />
        <p>
          {{ o.cliente.nombre }} · {{ o.unidad.identificador }}
          @if (o.unidad.descripcion) {
            · {{ o.unidad.descripcion }}
          }
        </p>
        @if (veExpediente()) {
          <p>
            <a
              class="enlace-accion"
              data-expediente
              [routerLink]="['/taller/unidades', o.unidad.id]"
            >
              Ver el expediente de la unidad
            </a>
          </p>
        }
        <app-taller-garantias-activas [unidadId]="o.unidad.id" [recarga]="o.estado" />
        @if (atiendeRecomendaciones(o)) {
          <app-taller-recomendaciones-anteriores
            class="solo-escritorio"
            [orden]="o"
            (cambiada)="alCambiar($event)"
          />
        }
        <div class="acciones acciones-ficha" role="group" aria-label="Acciones de la orden">
          @for (a of accionesDe(o); track a) {
            <button
              uiBoton
              type="button"
              [attr.data-accion]="a"
              [class.tambien-telefono]="enTelefono(a)"
              [disabled]="!atendida(a) || (a === 'terminarTrabajo' && terminar.bloqueado())"
              [attr.title]="atendida(a) ? null : 'Esta acción llega en una próxima entrega.'"
              (click)="accion(a)"
            >
              {{ etiquetaDe(a) }}
            </button>
          }
        </div>
        @if (terminar.error(); as e) {
          <div data-error-terminar>
            <ui-aviso tono="peligro">
              {{ e }}
              @if (terminar.faltas().length) {
                <ul class="lista" data-faltas-terminar>
                  @for (f of terminar.faltas(); track f) {
                    <li>{{ f }}</li>
                  }
                </ul>
              }
            </ui-aviso>
          </div>
        }
        @if (terminar.hecho()) {
          <div tabindex="-1" data-trabajo-terminado #avisoTerminado>
            <ui-aviso tono="correcto">{{ mensajeTerminado }}</ui-aviso>
          </div>
        }
        @if (o.complementarioPendiente) {
          <ui-aviso tono="advertencia" data-complementario>
            Trabajo adicional por autorizar. Lo ya autorizado sigue operable.
          </ui-aviso>
        }
        @if (asignando()) {
          <app-taller-asignacion
            class="solo-escritorio"
            [orden]="o"
            (cambiada)="alCambiar($event)"
            (cerrar)="asignando.set(false)"
          />
        }
        @if (reingresando()) {
          <app-taller-reingreso
            class="solo-escritorio"
            [orden]="o"
            (cambiada)="alCambiar($event)"
            (cerrar)="reingresando.set(false)"
          />
        }
        @if (revisando()) {
          <app-taller-calidad
            [orden]="o"
            (cambiada)="alCambiar($event)"
            (cerrar)="revisando.set(false)"
          />
        }
        @if (cancelando(); as modo) {
          <app-taller-cancelacion
            class="solo-escritorio"
            [orden]="o"
            [modo]="modo"
            (cancelada)="alCancelar($event)"
            (cambiada)="alCambiar($event)"
            (cerrar)="cancelando.set(null)"
          />
        }
        @if (cancelacionDe(o); as c) {
          <ui-aviso tono="peligro" data-cancelacion>
            Cancelada {{ fecha(c.canceladaEn) }}: {{ c.motivo }}
          </ui-aviso>
        }
        <ui-pestanas etiqueta="Secciones de la orden" [pestanas]="pestanas()" [(activa)]="pestana">
          <!-- Se conservan una vez vistas: cambiar de pestaña no pierde un envío por confirmar ni lo capturado. -->
          @if (vistas().diagnostico) {
            <div [hidden]="pestana() !== 'diagnostico'">
              <app-taller-diagnostico [orden]="o" (cambiada)="alCambiar($event)" />
            </div>
          }
          @if (vistas().presupuesto) {
            <div [hidden]="pestana() !== 'presupuesto'">
              <app-taller-presupuesto [orden]="o" (cambiada)="alCambiar($event)" />
            </div>
          }
          @if (vistas().trabajo) {
            <div [hidden]="pestana() !== 'trabajo'">
              <app-taller-refacciones [orden]="o" (cambiada)="alCambiar($event)" />
              <app-taller-ejecucion [orden]="o" (cambiada)="alCambiar($event)" />
            </div>
          }
          @if (vistas().entrega && muestraEntrega(o)) {
            <div [hidden]="pestana() !== 'entrega'">
              <app-taller-entrega
                [orden]="o"
                (cambiada)="alCambiar($event)"
                (volverACerrar)="volverACerrar()"
                (principalCancelado)="volviendoACerrar.set($event)"
              />
            </div>
          }
          @if (vistas().entrega && muestraCierre(o)) {
            <div [hidden]="pestana() !== 'entrega'">
              @if (volviendoACerrar()) {
                <h3 data-volver-a-cerrar-titulo>Nuevo cierre</h3>
              }
              <app-taller-cierre [orden]="o" (cambiada)="alCambiar($event)" (ir)="irA($event)" />
            </div>
          }
          @if (vistas().entrega && muestraComplementario(o)) {
            <div [hidden]="pestana() !== 'entrega'">
              <app-taller-complementario
                [orden]="o"
                (cambiada)="alCambiar($event)"
                (volverACerrar)="volverACerrar()"
              />
            </div>
          }
          @switch (pestana()) {
            @case ('recepcion') {
              <div data-recepcion>
                <dl>
                  <dt>Motivo de ingreso</dt>
                  <dd>{{ o.motivoIngreso }}</dd>
                  @if (o.sintomas) {
                    <dt>Síntomas</dt>
                    <dd>{{ o.sintomas }}</dd>
                  }
                  <dt>Recibida</dt>
                  <dd>{{ fecha(o.creadoEn) }}</dd>
                </dl>
                @if (errorRecepcion(); as e) {
                  <ui-aviso tono="peligro" data-error-recepcion>
                    {{ e.mensaje }}
                    <button uiBoton type="button" (click)="cargarRecepcion()">Reintentar</button>
                  </ui-aviso>
                } @else if (recepcion(); as r) {
                  <dl data-ficha-recepcion>
                    @if (r.lecturaUso !== null) {
                      <dt>Lectura de uso</dt>
                      <dd>{{ r.lecturaUso }} {{ r.medidaUso }}</dd>
                    }
                    @if (r.nivelCombustible) {
                      <dt>Combustible</dt>
                      <dd>{{ combustible(r.nivelCombustible) }}</dd>
                    }
                    @if (r.condiciones) {
                      <dt>Condiciones</dt>
                      <dd>{{ r.condiciones }}</dd>
                    }
                    @if (r.aceptacionNombre) {
                      <dt>Aceptó</dt>
                      <dd>{{ r.aceptacionNombre }} · {{ fecha(r.aceptacionMomento) }}</dd>
                    }
                    @if (r.sinAceptacionMotivo) {
                      <dt>Sin aceptación, motivo</dt>
                      <dd>{{ r.sinAceptacionMotivo }}</dd>
                    }
                  </dl>
                  @if (r.respuestas.length) {
                    <h3>Lista de verificación</h3>
                    <ul class="lista">
                      @for (x of r.respuestas; track x.puntoId) {
                        <li>{{ x.texto }}: {{ x.respuesta ?? 'Sin respuesta' }}</li>
                      }
                    </ul>
                  }
                  @if (r.pertenencias.length) {
                    <h3>Pertenencias y daños</h3>
                    <ul class="lista">
                      @for (p of r.pertenencias; track p.numero) {
                        <li>
                          {{ p.clase === 'dano' ? 'Daño' : 'Pertenencia' }}: {{ p.descripcion }}
                        </li>
                      }
                    </ul>
                  }
                } @else {
                  <p data-cargando-recepcion>Cargando la recepción…</p>
                }
                <button uiBoton type="button" data-comprobante (click)="descargarComprobante()">
                  Descargar comprobante de recepción
                </button>
                @if (errorComprobante(); as e) {
                  <ui-aviso tono="peligro" data-error-comprobante>{{ e }}</ui-aviso>
                }
                @if (aceptando()) {
                  <app-taller-aceptacion [ordenId]="o.id" (aceptada)="alAceptar($event)" />
                }
              </div>
            }
            @case ('bitacora') {
              <div data-bitacora>
                @if (errorBitacora(); as e) {
                  <ui-aviso tono="peligro" data-error-bitacora>
                    {{ e.mensaje }}
                    <button uiBoton type="button" (click)="cargarBitacora()">Reintentar</button>
                  </ui-aviso>
                } @else {
                  <ol class="lista" aria-label="Bitácora de la orden">
                    @for (b of bitacora(); track b.numero) {
                      <li>
                        <strong>{{ b.numero }}.</strong> {{ fecha(b.momento) }} · {{ b.usuario }} ·
                        {{ legible(b.accion) }}
                        @if (b.estadoNuevo) {
                          ({{ estado(b.estadoAnterior ?? '') }} → {{ estado(b.estadoNuevo) }})
                        }
                        @if (b.nota) {
                          — {{ b.nota }}
                        }
                      </li>
                    } @empty {
                      @if (!cargandoBitacora()) {
                        <li>Todavía no hay movimientos en la bitácora.</li>
                      }
                    }
                  </ol>
                  <app-pie-paginacion
                    [pagina]="paginaBitacora()"
                    [total]="totalBitacora()"
                    [tamano]="tamanoBitacora"
                    [cargando]="cargandoBitacora()"
                    elementos="movimientos"
                    (ir)="irABitacora($event)"
                  />
                }
              </div>
            }
            @case ('diagnostico') {}
            @case ('presupuesto') {}
            @case ('trabajo') {}
            @default {}
          }
        </ui-pestanas>
      } @else {
        <p data-cargando>Cargando la orden…</p>
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrdenFicha {
  private readonly api = inject(TallerServicio);
  private readonly router = inject(Router);
  private readonly ruta = inject(ActivatedRoute).snapshot;
  private readonly id = this.ruta.paramMap.get('id') ?? '';

  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly diagnostico = viewChild(Diagnostico);
  private readonly presupuesto = viewChild(PresupuestoDeOrden);
  private readonly refacciones = viewChild(RefaccionesDeOrden);
  private readonly ejecucion = viewChild(EjecucionDeLaOrden);
  private readonly reingreso = viewChild(ReingresoDePieza);
  private readonly recomendaciones = viewChild(RecomendacionesAnteriores);
  private readonly cancelacion = viewChild(CancelacionDeLaOrden);
  private readonly asignacion = viewChild(AsignacionDeLaOrden);
  private readonly calidad = viewChild(CalidadDeLaOrden);
  private readonly cierre = viewChild(CierreDeLaOrden);
  private readonly complementario = viewChild(ComplementarioDeLaOrden);
  private readonly entrega = viewChild(EntregaDeLaOrden);
  private readonly avisoTerminado = viewChild<ElementRef<HTMLElement>>('avisoTerminado');
  protected readonly terminar = new TerminarTrabajo();
  protected readonly mensajeTerminado = MENSAJE_TERMINADO;
  protected readonly veExpediente = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultarTodas),
  );
  /**
   * El presupuesto son importes: sin permiso para verlos, la pestaña no aparece. «Entrega» tampoco mientras no aplique
   * el cierre, el cobro complementario ni la entrega (IT-872): no se promete una sección vacía.
   */
  protected readonly pestanas = computed(() => {
    const o = this.orden();
    const conEntrega =
      !!o && (this.muestraCierre(o) || this.muestraComplementario(o) || this.muestraEntrega(o));
    return PESTANAS.filter(
      (p) =>
        (p.clave !== 'presupuesto' ||
          tienePermiso(this.sesion.permisos(), PERMISOS_TAL.importes)) &&
        (p.clave !== 'entrega' || conEntrega),
    );
  });
  protected readonly vistas = signal({
    diagnostico: false,
    presupuesto: false,
    trabajo: false,
    entrega: false,
  });
  protected readonly cancelando = signal<ModoDeCancelacion | null>(null);
  protected readonly asignando = signal(false);
  protected readonly revisando = signal(false);
  protected readonly reingresando = signal(false);
  /** El documento principal quedó cancelado: se ofrece el nuevo cierre (fila 17). */
  protected readonly volviendoACerrar = signal(false);
  protected readonly tamanoBitacora = TAMANO_DE_BITACORA;
  protected readonly estado = estadoLegible;
  protected readonly tono = tonoDeEstado;
  protected readonly fecha = fechaHora;
  protected readonly legible = estadoLegible;
  protected readonly alerta = alertaLegible;
  protected readonly alertasDe = (o: OrdenDetalle) =>
    o.sinAceptacion ? o.alertas.filter((a) => a !== 'sinAceptacion') : o.alertas;
  protected readonly atendida = (a: string) => ATENDIDAS.has(a);
  protected readonly etiquetaDe = accionLegible;
  protected readonly enTelefono = (a: string) => EN_TELEFONO.has(a);
  /** `cancelacion` viene en el detalle de una orden cancelada (IT-531); el tipo común aún no lo declara. */
  protected readonly cancelacionDe = (o: OrdenDetalle) =>
    (o as OrdenDetalle & { cancelacion?: { motivo: string; canceladaEn: string } | null })
      .cancelacion;
  protected readonly combustible = (c: string) => COMBUSTIBLE_TEXTO[c] ?? c;

  protected readonly orden = signal<OrdenDetalle | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pestana = signal<string | null>('recepcion');
  protected readonly recepcion = signal<RecepcionGuardada | null>(null);
  protected readonly errorRecepcion = signal<ErrorDeApi | null>(null);
  protected readonly errorComprobante = signal<string | null>(null);
  protected readonly aceptando = signal(false);
  protected readonly bitacora = signal<readonly EntradaDeBitacora[]>([]);
  protected readonly paginaBitacora = signal(1);
  protected readonly totalBitacora = signal(0);
  protected readonly cargandoBitacora = signal(false);
  protected readonly errorBitacora = signal<ErrorDeApi | null>(null);
  protected readonly hayOrden = computed(() => this.orden() !== null);
  private consultaBitacora = 0;

  constructor() {
    // «Mis trabajos» entra directo a la pestaña de diagnóstico para reportar trabajo adicional.
    if (this.ruta.queryParamMap?.get('pestana') === 'diagnostico') this.pestana.set('diagnostico');
    void this.cargar();
    effect(() => {
      const p = this.pestana();
      if (!this.hayOrden()) return;
      untracked(() => {
        if (p === 'diagnostico' || p === 'presupuesto' || p === 'trabajo' || p === 'entrega')
          this.vistas.update((v) => ({ ...v, [p]: true }));
        if (p === 'recepcion' && !this.recepcion()) void this.cargarRecepcion();
        if (p === 'bitacora') void this.cargarBitacora();
      });
    });
    // Si «Entrega» deja de mostrarse estando activa, se vuelve a «Recepción» (IT-872).
    effect(() => {
      if (!this.orden() || this.pestana() !== 'entrega') return;
      if (!this.pestanas().some((p) => p.clave === 'entrega')) this.pestana.set('recepcion');
    });
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.api.obtenerOrden(this.id);
    if (r.ok) this.orden.set(r.valor);
    else this.error.set(r.error);
  }

  protected async cargarRecepcion(): Promise<void> {
    this.errorRecepcion.set(null);
    const r = await this.api.obtenerRecepcion(this.id);
    if (r.ok) this.recepcion.set(r.valor);
    else this.errorRecepcion.set(r.error);
  }

  protected async cargarBitacora(): Promise<void> {
    const mia = ++this.consultaBitacora;
    this.cargandoBitacora.set(true);
    this.errorBitacora.set(null);
    const r = await this.api.bitacora(this.id, this.paginaBitacora(), TAMANO_DE_BITACORA);
    if (mia !== this.consultaBitacora) return;
    this.cargandoBitacora.set(false);
    if (r.ok) {
      this.bitacora.set(r.valor.datos);
      this.totalBitacora.set(r.valor.total);
    } else this.errorBitacora.set(r.error);
  }

  /** Una pestaña escribió: se toma la versión nueva al instante y se vuelve a leer la orden. */
  protected alCambiar(version: number | null): void {
    if (version !== null) this.orden.update((o) => (o ? { ...o, version } : o));
    void this.refrescar();
  }

  /**
   * Vuelve a leer la orden sin quitar la ficha: una falla aquí no desmonta las pestañas ni lo que tengan pendiente.
   * Una respuesta atrasada no regresa la versión.
   */
  private async refrescar(): Promise<void> {
    const r = await this.api.obtenerOrden(this.id);
    if (r.ok && r.valor.version >= (this.orden()?.version ?? 0)) this.orden.set(r.valor);
  }

  /** Para la guardia de la ruta: salir con un envío por confirmar pierde su clave. */
  async puedeSalir(): Promise<boolean> {
    const pendiente =
      this.diagnostico()?.envio.porConfirmar() ||
      this.presupuesto()?.porConfirmar() ||
      this.refacciones()?.porConfirmar() ||
      this.ejecucion()?.escritura.porConfirmar() ||
      this.reingreso()?.escritura.porConfirmar() ||
      this.recomendaciones()?.escritura.porConfirmar() ||
      this.cancelacion()?.envio.porConfirmar() ||
      this.complementario()?.envio.porConfirmar() ||
      this.asignacion()?.envio.porConfirmar() ||
      this.calidad()?.envio.porConfirmar() ||
      this.cierre()?.envio.porConfirmar() ||
      this.entrega()?.envio.porConfirmar();
    const fotos =
      (this.diagnostico()?.fotosSinSubir() ?? 0) +
        (this.calidad()?.sinSubir() ?? 0) +
        (this.entrega()?.fotosSinSubir() ?? 0) >
      0;
    if (!pendiente && !fotos) return true;
    return confirmar(this.superposicion, {
      titulo: '¿Salir de la orden?',
      mensaje: pendiente
        ? 'Hay un envío sin respuesta: pudo quedar guardado. Si sale, revise la orden antes de repetirlo.'
        : 'Hay fotografías sin subir y se perderán.',
      textoConfirmar: 'Salir',
      destructiva: true,
    });
  }

  protected irABitacora(p: number): void {
    this.paginaBitacora.set(p);
    void this.cargarBitacora();
  }

  /** Los botones son los de `acciones`; lo que es por línea se ofrece en su pestaña. */
  protected accionesDe(o: OrdenDetalle): readonly string[] {
    return o.acciones.filter((a) => !POR_LINEA.has(a));
  }

  private async terminarTrabajo(): Promise<void> {
    const o = this.orden();
    if (!o) return;
    const r = await this.terminar.ejecutar(o.id, o.version);
    if (r) {
      this.alCambiar(r.version);
      void this.refacciones()?.cargar();
      setTimeout(() => this.avisoTerminado()?.nativeElement.focus());
    } else if (this.terminar.error()) void this.refrescar();
  }

  protected accion(a: string): void {
    if (a !== 'terminarTrabajo') this.terminar.limpiar();
    if (a === 'terminarTrabajo') void this.terminarTrabajo();
    else if (a === 'aceptar' || a === 'editarRecepcion') {
      this.pestana.set('recepcion');
      this.aceptando.set(a === 'aceptar');
    } else if (a === 'asignar') this.asignando.set(true);
    else if (a === 'registrarCalidad') this.revisando.set(true);
    else if (a === 'reingresar') this.reingresando.set(true);
    else if (['cerrar', 'cobroComplementario', 'pasarACredito', 'entregar'].includes(a))
      this.pestana.set('entrega');
    else if (a === 'cancelar') this.cancelando.set('cancelar');
    else if (a === 'clasificarConsumo') this.cancelando.set('clasificar');
  }

  /**
   * Recomendaciones de otras órdenes de la unidad (IT-602): leerlas pide `consultar_todas` (expediente) y atenderlas
   * `presupuesto.elaborar`; con la orden entregada o cancelada no se atienden.
   */
  protected atiendeRecomendaciones(o: OrdenDetalle): boolean {
    const p = this.sesion.permisos();
    return (
      tienePermiso(p, PERMISOS_TAL.consultarTodas) &&
      tienePermiso(p, PERMISOS_TAL.presupuestar) &&
      o.estado !== 'entregada' &&
      o.estado !== 'cancelada'
    );
  }

  /** El cierre se ve mientras la orden admite cerrar y, después, para enseñar el folio que generó. */
  protected muestraCierre(o: OrdenDetalle): boolean {
    return o.acciones.includes('cerrar') || this.volviendoACerrar() || !!this.cierre();
  }

  /** El estado del pago se ve con la unidad lista o entregada; escribir depende de `acciones`. */
  protected muestraEntrega(o: OrdenDetalle): boolean {
    return o.estado === 'listaEntrega' || o.estado === 'entregada' || !!this.entrega();
  }

  protected volverACerrar(): void {
    this.volviendoACerrar.set(true);
    this.cierre()?.reabrir();
  }

  protected muestraComplementario(o: OrdenDetalle): boolean {
    return o.acciones.includes('cobroComplementario') || !!this.complementario();
  }

  protected irA(destino: DestinoDeCierre): void {
    if (destino === 'asignar') this.asignando.set(true);
    else if (destino === 'calidad') this.revisando.set(true);
    else this.pestana.set(destino);
  }

  protected alCancelar(o: OrdenDetalle): void {
    this.orden.set(o);
    this.cancelando.set(null);
    void this.cargarBitacora();
    void this.refacciones()?.cargar();
  }

  protected alAceptar(o: OrdenDetalle): void {
    this.orden.set(o);
    this.aceptando.set(false);
    this.recepcion.set(null);
    void this.cargarRecepcion();
  }

  protected async descargarComprobante(): Promise<void> {
    this.errorComprobante.set(null);
    const r = await this.api.comprobante(this.id);
    if (r.ok) descargarArchivo(r.valor, `recepcion-${this.orden()?.folio ?? this.id}.pdf`);
    else this.errorComprobante.set(r.error.mensaje);
  }

  protected volver(): void {
    void this.router.navigate(['/taller/ordenes']);
  }
}
