import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import { TercerosServicio, type Tercero, type Unidad } from '@nucleo/terceros';
import {
  AVISO_SIN_CONEXION,
  TallerServicio,
  type ErrorDeApi,
  type ListaDeVerificacion,
  type OrdenAbierta,
  type OrdenConAbierta,
  type BorradorDeRecepcion,
  type OrdenDetalle,
} from '@nucleo/taller';
import { Aviso, Boton, Campo, SuperposicionServicio } from '@ui';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { aDecimal } from '../ter-cat/comun';
import { Aceptacion } from './aceptacion';
import { COMBUSTIBLE, COMBUSTIBLE_TEXTO } from './etiquetas';
import { ExpedienteContenido } from './expediente-contenido';
import { FotosDeIngreso } from './fotos';
import { GarantiasActivas } from './garantias-activas';
import { PERMISOS_TAL } from './permisos';
import {
  Captura,
  Paso,
  TITULOS,
  capturaVacia,
  cuerpoDeAbrir,
  fechaPrometidaAIso,
  listaVigente,
  pasoDeCampo,
  pasosDe,
} from './recepcion-datos';
import { sinServidor, SinConexion } from './sin-conexion';
import { CampoFecha } from '../administracion/compartido/campo-fecha';

/** El servidor admite hasta 200 caracteres en el título del borrador. */
const TITULO_DE_BORRADOR_MAX = 200;

/** Cada cuánto se guarda el borrador si hubo cambios (SPEC-TAL-001 §6.1, punto 8). */
export const PERIODO_DE_BORRADOR_MS = 20_000;
const OPCIONES_RESPUESTA: Readonly<Record<string, readonly { valor: string; etiqueta: string }[]>> =
  {
    si_no: [
      { valor: 'si', etiqueta: 'Sí' },
      { valor: 'no', etiqueta: 'No' },
    ],
    bien_regular_mal: [
      { valor: 'bien', etiqueta: 'Bien' },
      { valor: 'regular', etiqueta: 'Regular' },
      { valor: 'mal', etiqueta: 'Mal' },
    ],
  };

/**
 * Recepción de una unidad, asistente de ocho pasos (SPEC-TAL-001 §6.1, puntos 4 y 8): 1) cliente y unidad, 2) motivo,
 * 3) ficha, 4) lista (si hay vigente), 5) pertenencias y daños, 6) revisar y abrir (aquí nace el folio), 7) fotografías,
 * 8) firma o motivo y comprobante. Funciona en PC, tableta y teléfono (excepción de `diseno-interfaz.md` §3.4, D8).
 * - Una sola acción principal por paso.
 * - Borrador en el servidor al cambiar de paso y cada 20 s si hubo cambios; no consume folio.
 * - «Abrir» usa la misma `Idempotency-Key` al repetirse el mismo cuerpo; una orden ya abierta se muestra como éxito.
 * - Salir con algo pendiente (datos sin abrir o fotografías sin subir) pide confirmación.
 */
@Component({
  selector: 'app-taller-recepcion',
  imports: [
    ExpedienteContenido,
    SinConexion,
    Aceptacion,
    Aviso,
    Boton,
    Busqueda,
    Campo,
    FotosDeIngreso,
    GarantiasActivas,
    Selector,
    CampoFecha,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-recepcion">
      <header class="encabezado">
        <h2 id="titulo-recepcion">Recibir unidad</h2>
      </header>
      <app-taller-sin-conexion />
      @if (sinPermiso()) {
        <ui-aviso tono="peligro" data-sin-permiso
          >No tienes permiso para recibir unidades.</ui-aviso
        >
      } @else {
        @if (!orden() && borradorOfrecido(); as b) {
          <ui-aviso tono="informacion" data-borrador>
            Hay una recepción sin terminar: {{ b.titulo }}.
            <button uiBoton type="button" data-retomar (click)="retomar(b)">Retomar</button>
            <button
              uiBoton
              type="button"
              data-descartar
              [disabled]="sinServidor()"
              (click)="descartar(b)"
            >
              Descartar
            </button>
          </ui-aviso>
        }
        <ol class="pasos" aria-label="Pasos de la recepción">
          @for (p of pasos(); track p; let i = $index) {
            <li [attr.aria-current]="p === paso() ? 'step' : null">{{ i + 1 }}. {{ titulo(p) }}</li>
          }
        </ol>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e }}</ui-aviso>
        }
        @if (cargandoConfig()) {
          <p data-cargando>Cargando la configuración del taller…</p>
        }

        @switch (paso()) {
          @case ('cliente') {
            <div class="paso" data-paso="cliente">
              <h3>Cliente y unidad</h3>
              @if (cliente(); as c) {
                <p data-cliente>
                  Cliente: <strong>{{ c.nombre }}</strong>
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-cambiar-cliente
                    (click)="quitarCliente()"
                  >
                    Cambiar
                  </button>
                </p>
                @if (errorDe('clienteId'); as m) {
                  <p class="error-campo" role="alert">{{ m }}</p>
                }
                @if (errorUnidades(); as m) {
                  <ui-aviso tono="peligro" data-error-unidades>
                    {{ m }}
                    <button uiBoton type="button" (click)="cargarUnidades()">Reintentar</button>
                  </ui-aviso>
                }
                @if (captura().unidadId; as u) {
                  <app-taller-garantias-activas [unidadId]="u" />
                }
                <ui-selector
                  etiqueta="Unidad"
                  marcador="Elige la unidad"
                  [opciones]="opcionesUnidad()"
                  [valor]="captura().unidadId"
                  [error]="errorDe('unidadId')"
                  (valorChange)="elegirUnidad($event)"
                />
                @if (captura().unidadId && veExpediente()) {
                  <!-- Se abre aquí mismo: navegar perdería lo capturado. -->
                  <div
                    role="group"
                    aria-label="Expediente de la unidad"
                    tabindex="-1"
                    (keydown.escape)="cerrarExpediente($event)"
                  >
                    <button
                      uiBoton
                      type="button"
                      data-ver-expediente
                      [attr.aria-expanded]="expedienteAbierto()"
                      (click)="expedienteAbierto.set(!expedienteAbierto())"
                    >
                      {{ expedienteAbierto() ? 'Ocultar' : 'Ver' }} el expediente de la unidad
                    </button>
                    @if (expedienteAbierto()) {
                      <app-taller-expediente-contenido
                        [unidadId]="captura().unidadId!"
                        [enlaces]="false"
                      />
                    }
                  </div>
                }
                @if (unidades().length === 0 && !errorUnidades()) {
                  <p data-sin-unidades>
                    Este cliente no tiene unidades registradas. Registre una para continuar.
                  </p>
                }
                <button
                  uiBoton
                  type="button"
                  data-nueva-unidad
                  [disabled]="sinServidor()"
                  (click)="nuevaUnidad()"
                >
                  Registrar unidad nueva
                </button>
              } @else {
                <ui-busqueda
                  etiqueta="Buscar cliente"
                  marcador="Nombre o teléfono"
                  [(valor)]="busqueda"
                  (buscar)="buscarClientes()"
                />
                @if (errorClientes(); as m) {
                  <ui-aviso tono="peligro" data-error-clientes>
                    {{ m }}
                    <button uiBoton type="button" (click)="buscarClientes()">Reintentar</button>
                  </ui-aviso>
                }
                <ul class="lista" aria-label="Clientes encontrados">
                  @for (t of clientes(); track t.id) {
                    <li>
                      {{ t.nombre }}
                      <button uiBoton type="button" data-elegir-cliente (click)="elegirCliente(t)">
                        Elegir
                      </button>
                    </li>
                  } @empty {
                    @if (buscado()) {
                      <li data-sin-clientes>
                        Nadie coincide con la búsqueda. Registre al cliente nuevo.
                      </li>
                    }
                  }
                </ul>
                <button
                  uiBoton
                  type="button"
                  data-nuevo-cliente
                  [disabled]="sinServidor()"
                  (click)="nuevoCliente()"
                >
                  Registrar cliente nuevo
                </button>
              }
              @if (propietario(); as p) {
                <ui-aviso tono="advertencia" data-propietario>
                  La unidad pertenece a {{ p.nombre }}, no a este cliente. El cambio de propietario
                  se registra en Clientes.
                  <button
                    uiBoton
                    type="button"
                    data-ir-propietario
                    [disabled]="sinServidor()"
                    (click)="irAPropietario()"
                  >
                    Ir a Clientes
                  </button>
                </ui-aviso>
              }
            </div>
          }
          @case ('motivo') {
            <div class="paso" data-paso="motivo">
              <h3>Motivo y síntomas</h3>
              <ui-campo
                etiqueta="Motivo de ingreso"
                [valor]="captura().motivo"
                (valorChange)="poner('motivo', $event)"
                [error]="
                  errorDe('motivoIngreso') ??
                  (intentado() && captura().motivo.trim() === ''
                    ? 'Escribe el motivo del ingreso.'
                    : null)
                "
              />
              <div class="campo-nativo">
                <label for="sintomas">Síntomas</label>
                <textarea
                  id="sintomas"
                  [value]="captura().sintomas"
                  (input)="poner('sintomas', $any($event.target).value)"
                ></textarea>
                @if (errorDe('sintomas'); as m) {
                  <p class="error-campo" role="alert">{{ m }}</p>
                }
              </div>
            </div>
          }
          @case ('ficha') {
            <div class="paso" data-paso="ficha">
              <h3>Ficha de la unidad</h3>
              <div class="rejilla">
                <ui-campo
                  etiqueta="Lectura de uso"
                  tipo="text"
                  [valor]="captura().lectura"
                  (valorChange)="poner('lectura', $event)"
                  [error]="errorLectura()"
                />
                <div class="campo-nativo">
                  <label for="combustible">Nivel de combustible</label>
                  <select
                    id="combustible"
                    [value]="captura().combustible"
                    (change)="poner('combustible', $any($event.target).value)"
                  >
                    <option value="">Sin indicar</option>
                    @for (c of combustibles; track c) {
                      <option [value]="c" [selected]="captura().combustible === c">
                        {{ combustibleTexto[c] }}
                      </option>
                    }
                  </select>
                  @if (errorDe('recepcion.nivelCombustible'); as m) {
                    <p class="error-campo" role="alert">{{ m }}</p>
                  }
                </div>
                <!-- Diseño 2026-12 (pedido de Will): calendario y escritura; la validación es la de siempre. -->
                <app-campo-fecha
                  etiqueta="Fecha prometida"
                  [valor]="captura().fechaPrometida"
                  (valorChange)="poner('fechaPrometida', $event)"
                  [error]="errorDe('fechaPrometida')"
                />
              </div>
              <div class="campo-nativo">
                <label for="condiciones">Condiciones de la unidad</label>
                <textarea
                  id="condiciones"
                  [value]="captura().condiciones"
                  (input)="poner('condiciones', $any($event.target).value)"
                ></textarea>
                @if (errorDe('recepcion.condiciones'); as m) {
                  <p class="error-campo" role="alert">{{ m }}</p>
                }
              </div>
              <div class="campo-nativo">
                <label for="observaciones">Observaciones</label>
                <textarea
                  id="observaciones"
                  [value]="captura().observaciones"
                  (input)="poner('observaciones', $any($event.target).value)"
                ></textarea>
              </div>
            </div>
          }
          @case ('lista') {
            <div class="paso" data-paso="lista">
              <h3>Lista de verificación</h3>
              @if (errorDe('recepcion.respuestas'); as m) {
                <p class="error-campo" role="alert">{{ m }}</p>
              }
              @if (errorDe('recepcion.listaId'); as m) {
                <p class="error-campo" role="alert">{{ m }}</p>
              }
              @for (p of lista()?.puntos ?? []; track p.id) {
                <div class="campo-nativo">
                  @if (p.tipoRespuesta === 'texto') {
                    <label [for]="'punto-' + p.id"
                      >{{ p.texto }}{{ p.obligatorio ? ' (obligatorio)' : '' }}</label
                    >
                    <input
                      [id]="'punto-' + p.id"
                      [value]="respuestaDe(p.id!)"
                      (input)="responder(p.id!, $any($event.target).value)"
                    />
                  } @else {
                    <label [for]="'punto-' + p.id"
                      >{{ p.texto }}{{ p.obligatorio ? ' (obligatorio)' : '' }}</label
                    >
                    <select
                      [id]="'punto-' + p.id"
                      (change)="responder(p.id!, $any($event.target).value)"
                    >
                      <option value="">Sin responder</option>
                      @for (o of opcionesDe(p.tipoRespuesta); track o.valor) {
                        <option [value]="o.valor" [selected]="respuestaDe(p.id!) === o.valor">
                          {{ o.etiqueta }}
                        </option>
                      }
                    </select>
                  }
                  @if (errorDe('recepcion.respuestas[' + p.id + ']'); as m) {
                    <p class="error-campo" role="alert">{{ m }}</p>
                  }
                </div>
              }
            </div>
          }
          @case ('pertenencias') {
            <div class="paso" data-paso="pertenencias">
              <h3>Pertenencias y daños</h3>
              @if (errorDe('recepcion.pertenencias'); as m) {
                <p class="error-campo" role="alert">{{ m }}</p>
              }
              <div class="rejilla">
                <div class="campo-nativo">
                  <label for="clase-pert">Tipo</label>
                  <select
                    id="clase-pert"
                    [value]="clase()"
                    (change)="clase.set($any($event.target).value)"
                  >
                    <option value="pertenencia">Pertenencia</option>
                    <option value="dano">Daño</option>
                  </select>
                </div>
                <ui-campo etiqueta="Descripción" [(valor)]="descripcion" />
                <button
                  uiBoton
                  type="button"
                  data-agregar-pertenencia
                  (click)="agregarPertenencia()"
                >
                  Agregar
                </button>
              </div>
              <ul class="lista" aria-label="Pertenencias y daños registrados">
                @for (p of captura().pertenencias; track $index) {
                  <li>
                    {{ p.clase === 'dano' ? 'Daño' : 'Pertenencia' }}: {{ p.descripcion }}
                    <button
                      uiBoton
                      type="button"
                      data-quitar-pertenencia
                      (click)="quitarPertenencia($index)"
                    >
                      Quitar
                    </button>
                  </li>
                } @empty {
                  <li>
                    Nada registrado. Puede continuar si la unidad llegó sin pertenencias ni daños.
                  </li>
                }
              </ul>
            </div>
          }
          @case ('revisar') {
            <div class="paso" data-paso="revisar">
              <h3>Revisar y abrir</h3>
              <dl>
                <dt>Cliente</dt>
                <dd>{{ cliente()?.nombre }}</dd>
                <dt>Unidad</dt>
                <dd>
                  {{ unidad()?.identificador
                  }}{{ unidad()?.descripcion ? ' · ' + unidad()?.descripcion : '' }}
                </dd>
                <dt>Motivo</dt>
                <dd>{{ captura().motivo }}</dd>
                @if (captura().lectura) {
                  <dt>Lectura de uso</dt>
                  <dd>{{ captura().lectura }}</dd>
                }
                <dt>Pertenencias y daños</dt>
                <dd>{{ captura().pertenencias.length }}</dd>
              </dl>
              @if (pideNota(); as u) {
                <div class="campo-nativo" data-nota-lectura>
                  <label for="nota-lectura">
                    La lectura es menor que la última registrada{{
                      u === true ? '' : ' (' + u + ')'
                    }}. Escriba la nota que lo explica.
                  </label>
                  <textarea
                    id="nota-lectura"
                    [value]="notaLectura()"
                    (input)="notaLectura.set($any($event.target).value)"
                  ></textarea>
                </div>
              }
              @if (conAbierta(); as os) {
                <ui-aviso tono="advertencia" data-orden-abierta>
                  La unidad ya tiene una orden abierta:
                  @for (o of os; track o.id) {
                    <span>{{ o.folio }} ({{ o.estado }}) </span>
                  }
                  Confirme si desea abrir otra.
                </ui-aviso>
              }
            </div>
          }
          @case ('fotos') {
            <div data-paso="fotos">
              <app-taller-fotos [ordenId]="orden()!.id" (sinSubir)="fotosSinSubir.set($event)" />
            </div>
          }
          @case ('firma') {
            <div data-paso="firma">
              @if (aceptada(); as o) {
                <div class="comprobante" data-comprobante>
                  <p class="marca-provisional" data-marca>DOCUMENTO DE PRUEBA</p>
                  <h3>Comprobante de recepción</h3>
                  <dl>
                    <dt>Folio</dt>
                    <dd>{{ orden()?.folio }}</dd>
                    <dt>Cliente</dt>
                    <dd>{{ o.cliente.nombre }}</dd>
                    <dt>Unidad</dt>
                    <dd>{{ o.unidad.identificador }}</dd>
                    <dt>Motivo</dt>
                    <dd>{{ o.motivoIngreso }}</dd>
                    <dt>Aceptación</dt>
                    <dd>{{ o.sinAceptacion ? 'Sin aceptación' : 'Aceptada' }}</dd>
                  </dl>
                </div>
              } @else {
                <app-taller-aceptacion [ordenId]="orden()!.id" (aceptada)="aceptada.set($event)" />
              }
            </div>
          }
        }

        <div class="acciones acciones-asistente" role="group" aria-label="Navegación del asistente">
          @if (puedeRetroceder()) {
            <button uiBoton type="button" class="grande" data-anterior (click)="anterior()">
              Anterior
            </button>
          }
          @switch (paso()) {
            @case ('revisar') {
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande"
                data-abrir
                [disabled]="!puedeAbrir() || abriendo() || sinServidor()"
                (click)="abrir()"
              >
                {{
                  conAbierta()
                    ? 'Abrir otra orden'
                    : pideNota()
                      ? 'Abrir con la nota'
                      : 'Abrir orden'
                }}
              </button>
            }
            @case ('fotos') {
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande"
                data-siguiente
                (click)="continuarALaFirma()"
              >
                Continuar a la firma
              </button>
            }
            @case ('firma') {
              @if (aceptada()) {
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  class="grande"
                  data-terminar
                  (click)="terminar()"
                >
                  Terminar y ver la orden
                </button>
              }
            }
            @default {
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande"
                data-siguiente
                [disabled]="!puedeAvanzar()"
                (click)="siguiente()"
              >
                Siguiente
              </button>
            }
          }
        </div>
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Recepcion {
  private readonly api = inject(TallerServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly sinServidor = sinServidor();
  protected readonly expedienteAbierto = signal(false);
  protected readonly veExpediente = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultarTodas),
  );
  protected readonly combustibles = COMBUSTIBLE;
  protected readonly combustibleTexto = COMBUSTIBLE_TEXTO;
  protected readonly titulo = (p: Paso) => TITULOS[p];
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !tienePermiso(this.sesion.permisos(), PERMISOS_TAL.abrir),
  );

  protected readonly captura = signal<Captura>(capturaVacia());
  protected readonly cliente = signal<Tercero | null>(null);
  protected readonly unidad = signal<Unidad | null>(null);
  protected readonly clientes = signal<readonly Tercero[]>([]);
  protected readonly unidades = signal<readonly Unidad[]>([]);
  protected readonly busqueda = signal('');
  protected readonly buscado = signal(false);
  protected readonly errorClientes = signal<string | null>(null);
  protected readonly errorUnidades = signal<string | null>(null);
  protected readonly lista = signal<ListaDeVerificacion | null>(null);
  protected readonly listas = signal<readonly ListaDeVerificacion[]>([]);
  protected readonly cargandoConfig = signal(false);
  protected readonly clase = signal<'pertenencia' | 'dano'>('pertenencia');
  protected readonly descripcion = signal('');
  protected readonly intentado = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly erroresCampo = signal<Readonly<Record<string, string>>>({});
  protected readonly propietario = signal<{ id: string; nombre: string } | null>(null);
  protected readonly pideNota = signal<string | boolean>(false);
  protected readonly notaLectura = signal('');
  protected readonly conAbierta = signal<readonly OrdenConAbierta[] | null>(null);
  protected readonly abriendo = signal(false);
  protected readonly orden = signal<OrdenAbierta | null>(null);
  protected readonly aceptada = signal<OrdenDetalle | null>(null);
  protected readonly fotosSinSubir = signal(0);
  protected readonly borradorOfrecido = signal<BorradorDeRecepcion | null>(null);

  protected readonly paso = computed(() => this.captura().paso);
  protected readonly pasos = computed(() => pasosDe(this.lista() !== null));
  protected readonly opcionesUnidad = computed<OpcionSelector[]>(() =>
    this.unidades().map((u) => ({
      valor: u.id,
      etiqueta: [u.identificador, u.descripcion].filter(Boolean).join(' · '),
    })),
  );
  protected readonly puedeAbrir = computed(
    () =>
      !!this.captura().clienteId &&
      !!this.captura().unidadId &&
      this.captura().motivo.trim() !== '',
  );
  protected readonly puedeRetroceder = computed(() => {
    const p = this.paso();
    return !this.orden() && p !== 'cliente';
  });
  protected readonly errorLectura = computed(
    () =>
      this.erroresCampo()['recepcion.lecturaUso'] ??
      (this.captura().lectura.trim() !== '' && aDecimal(this.captura().lectura) === null
        ? 'Escribe la lectura con punto decimal, sin comas.'
        : null),
  );

  private readonly ordenId = crypto.randomUUID();
  private borradorId: string = crypto.randomUUID();
  private intento = new IntentoLogico();
  private confirmarOrdenAbierta = false;
  private ultimoGuardado = JSON.stringify(capturaVacia());
  private guardando = false;
  private finalizada = false;

  constructor() {
    const reloj = setInterval(() => void this.guardarBorrador(), PERIODO_DE_BORRADOR_MS);
    const antes = (e: BeforeUnloadEvent) => {
      if (this.hayPendiente()) e.preventDefault();
    };
    window.addEventListener('beforeunload', antes);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(reloj);
      window.removeEventListener('beforeunload', antes);
    });
    void this.cargarConfiguracion();
    void this.buscarBorrador();
    // Al elegir otra unidad se recalcula la lista vigente de su tipo.
    effect(() => {
      const u = this.unidad();
      const ls = this.listas();
      untracked(() => this.lista.set(u ? listaVigente(ls, u.tipoUnidadId) : null));
    });
  }

  // ---- lectura de lo que ya existe ----

  private async cargarConfiguracion(): Promise<void> {
    this.cargandoConfig.set(true);
    const r = await this.api.listarListas();
    this.cargandoConfig.set(false);
    if (r.ok) this.listas.set(r.valor.datos);
    // Sin lista no se inventa: el paso no aparece. Un error de lectura tampoco bloquea la recepción.
  }

  private async buscarBorrador(): Promise<void> {
    const r = await this.api.listarBorradores();
    if (r.ok && r.valor.length > 0 && !this.orden()) this.borradorOfrecido.set(r.valor[0]);
  }

  protected async retomar(b: BorradorDeRecepcion): Promise<void> {
    // Con la orden ya abierta no se retoma: volvería al paso «revisar» y permitiría abrir otra (IT-872).
    if (this.orden()) return;
    this.borradorOfrecido.set(null);
    this.borradorId = b.id;
    const c = { ...capturaVacia(), ...(b.contenido as Partial<Captura>) };
    this.captura.set(c);
    this.ultimoGuardado = JSON.stringify(c);
    if (c.clienteId) {
      const t = await this.terceros.obtenerTercero(c.clienteId);
      if (t.ok) this.cliente.set(t.valor);
      await this.cargarUnidades();
      const u = this.unidades().find((x) => x.id === c.unidadId) ?? null;
      this.unidad.set(u);
    }
  }

  protected async descartar(b: BorradorDeRecepcion): Promise<void> {
    if (this.sinServidor()) return;
    this.borradorOfrecido.set(null);
    await this.api.borrarBorrador(b.id, claveNueva());
  }

  // ---- borrador ----

  private titulo$(): string {
    const c = this.cliente();
    const u = this.unidad();
    const t = [c?.nombre, u?.identificador].filter(Boolean).join(' · ') || 'Recepción en captura';
    return t.slice(0, TITULO_DE_BORRADOR_MAX);
  }

  private haCambiado(): boolean {
    return JSON.stringify(this.captura()) !== this.ultimoGuardado;
  }

  private async guardarBorrador(): Promise<void> {
    // Sin servidor no se intenta: lo capturado queda en pantalla y el siguiente ciclo lo guarda.
    if (this.sinServidor() || this.orden() || this.guardando || !this.haCambiado()) return;
    this.guardando = true;
    const instantanea = JSON.stringify(this.captura());
    const r = await this.api.guardarBorrador(
      this.borradorId,
      { titulo: this.titulo$(), contenido: JSON.parse(instantanea) as Record<string, unknown> },
      claveNueva(),
    );
    this.guardando = false;
    if (r.ok) this.ultimoGuardado = instantanea;
  }

  // ---- captura ----

  protected poner<K extends keyof Captura>(campo: K, valor: Captura[K]): void {
    this.captura.update((c) => ({ ...c, [campo]: valor }));
    this.erroresCampo.update((e) =>
      Object.fromEntries(Object.entries(e).filter(([k]) => k !== campo)),
    );
  }

  protected errorDe(campo: string): string | null {
    return this.erroresCampo()[campo] ?? null;
  }

  protected respuestaDe(id: string): string {
    return this.captura().respuestas[id]?.respuesta ?? '';
  }
  protected responder(id: string, valor: string): void {
    this.captura.update((c) => ({
      ...c,
      respuestas: {
        ...c.respuestas,
        [id]: { respuesta: valor, nota: c.respuestas[id]?.nota ?? '' },
      },
    }));
  }
  protected opcionesDe(tipo: string) {
    return OPCIONES_RESPUESTA[tipo] ?? [];
  }

  protected agregarPertenencia(): void {
    const d = this.descripcion().trim();
    if (!d) return;
    this.captura.update((c) => ({
      ...c,
      pertenencias: [...c.pertenencias, { clase: this.clase(), descripcion: d }],
    }));
    this.descripcion.set('');
  }
  protected quitarPertenencia(i: number): void {
    this.captura.update((c) => ({ ...c, pertenencias: c.pertenencias.filter((_, k) => k !== i) }));
  }

  // ---- cliente y unidad ----

  protected async buscarClientes(): Promise<void> {
    const q = this.busqueda().trim();
    if (!q) return;
    this.errorClientes.set(null);
    const r = await this.terceros.listarTerceros({ pagina: 1, tamano: 10, q, rol: 'cliente' });
    this.buscado.set(true);
    if (r.ok) this.clientes.set(r.valor.datos);
    else this.errorClientes.set(r.error.mensaje);
  }

  protected async elegirCliente(t: Tercero): Promise<void> {
    this.cliente.set(t);
    this.poner('clienteId', t.id);
    this.poner('unidadId', null);
    this.unidad.set(null);
    this.propietario.set(null);
    await this.cargarUnidades();
  }

  /** Escape cierra el expediente y devuelve el foco a su botón. */
  protected cerrarExpediente(e: Event): void {
    this.expedienteAbierto.set(false);
    (e.currentTarget as HTMLElement).querySelector('button')?.focus();
  }

  protected quitarCliente(): void {
    this.cliente.set(null);
    this.unidad.set(null);
    this.unidades.set([]);
    this.captura.update((c) => ({ ...c, clienteId: null, unidadId: null }));
  }

  protected async cargarUnidades(): Promise<void> {
    const id = this.captura().clienteId;
    if (!id) return;
    this.errorUnidades.set(null);
    const r = await this.terceros.listarUnidades({ pagina: 1, tamano: 100, clienteId: id });
    if (r.ok) this.unidades.set(r.valor.datos);
    else this.errorUnidades.set(r.error.mensaje);
  }

  protected elegirUnidad(id: string | null): void {
    this.poner('unidadId', id);
    this.unidad.set(this.unidades().find((u) => u.id === id) ?? null);
    this.propietario.set(null);
  }

  protected async nuevoCliente(): Promise<void> {
    const [{ TerceroFormulario }, c] = await Promise.all([
      import('../terceros/tercero-formulario'),
      this.terceros.listarClasificaciones(),
    ]);
    const ref = this.superposicion.abrirPanel<{ id: string } | undefined, unknown>(
      TerceroFormulario,
      {
        titulo: 'Nuevo cliente',
        datos: { clasificaciones: c.ok ? c.valor.datos : [] },
      },
    );
    const r = await new Promise<{ id: string } | undefined>((ok) =>
      ref.cerrado.subscribe((v) => ok(v)),
    );
    if (!r) return;
    const t = await this.terceros.obtenerTercero(r.id);
    if (t.ok) await this.elegirCliente(t.valor);
  }

  protected async nuevaUnidad(): Promise<void> {
    const [{ UnidadFormulario }, tipos] = await Promise.all([
      import('../terceros/unidad-formulario'),
      this.terceros.listarTiposDeUnidad(),
    ]);
    const ref = this.superposicion.abrirPanel<boolean, unknown>(UnidadFormulario, {
      titulo: 'Nueva unidad',
      datos: { tipos: tipos.ok ? tipos.valor.datos : [], unidad: null },
    });
    const cambio = await new Promise<boolean | undefined>((ok) =>
      ref.cerrado.subscribe((v) => ok(v)),
    );
    if (!cambio) return;
    // El panel solo avisa que hubo alta: la unidad nueva es la que antes no estaba en la lista (CP-TAL-50).
    const previas = new Set(this.unidades().map((u) => u.id));
    await this.cargarUnidades();
    const nuevas = this.unidades().filter((u) => !previas.has(u.id));
    // Solo una nueva se selecciona; con varias, elige el usuario.
    if (nuevas.length === 1) this.elegirUnidad(nuevas[0]!.id);
  }

  protected async irAPropietario(): Promise<void> {
    await this.guardarBorrador();
    this.finalizada = true;
    void this.router.navigate(['/clientes/unidades']);
  }

  // ---- navegación ----

  protected puedeAvanzar(): boolean {
    const c = this.captura();
    switch (c.paso) {
      case 'cliente':
        return !!c.clienteId && !!c.unidadId;
      case 'motivo':
        return c.motivo.trim() !== '';
      case 'ficha':
        return this.errorLectura() === null;
      default:
        return true;
    }
  }

  protected async siguiente(): Promise<void> {
    this.intentado.set(true);
    if (!this.puedeAvanzar()) return;
    const ps = this.pasos();
    const i = ps.indexOf(this.paso());
    await this.ir(ps[i + 1]);
  }

  protected anterior(): void {
    const ps = this.pasos();
    const i = ps.indexOf(this.paso());
    if (i > 0) void this.ir(ps[i - 1]);
  }

  protected async ir(p: Paso): Promise<void> {
    this.poner('paso', p);
    this.error.set(null);
    await this.guardarBorrador();
  }

  /** Las fotografías sin subir se pierden al dejar este paso: se pregunta antes (FR-TAL-048). */
  protected async continuarALaFirma(): Promise<void> {
    if (this.fotosSinSubir() > 0) {
      const seguir = await confirmar(this.superposicion, {
        titulo: '¿Continuar sin esas fotografías?',
        mensaje: 'Hay fotografías sin subir y se perderán si continúa.',
        textoConfirmar: 'Continuar',
        destructiva: true,
      });
      if (!seguir) return;
      this.fotosSinSubir.set(0);
    }
    await this.ir('firma');
  }

  // ---- abrir ----

  private lecturaNumerica(): number | null {
    return this.captura().lectura.trim() === '' ? null : aDecimal(this.captura().lectura);
  }

  protected async abrir(): Promise<void> {
    if (this.sinServidor() || this.abriendo() || !this.puedeAbrir()) return;
    const fecha = this.captura().fechaPrometida.trim();
    if (fecha !== '' && fechaPrometidaAIso(fecha) === null) {
      this.erroresCampo.update((e) => ({
        ...e,
        fechaPrometida: 'Escribe la fecha como AAAA-MM-DD.',
      }));
      this.poner('paso', 'ficha');
      return;
    }
    this.abriendo.set(true);
    this.error.set(null);
    try {
      const cuerpo = cuerpoDeAbrir(this.captura(), {
        ordenId: this.ordenId,
        borradorId: this.borradorId,
        listaId: this.lista()?.id ?? null,
        lectura: this.lecturaNumerica(),
        notaLectura: this.notaLectura(),
        confirmarOrdenAbierta: this.confirmarOrdenAbierta,
      });
      const r = await this.intento.ejecutar(cuerpo, (k) => this.api.abrirOrden(cuerpo, k));
      if (r.ok) return this.abierta(r.valor);
      this.tratarError(r.error);
    } finally {
      this.abriendo.set(false);
    }
  }

  private abierta(o: OrdenAbierta): void {
    this.orden.set(o);
    // El aviso «Retomar / Descartar» ya no aplica: la orden está abierta (IT-872).
    this.borradorOfrecido.set(null);
    this.conAbierta.set(null);
    this.pideNota.set(false);
    // Abrir descarta el borrador (lo borra el servidor en la misma transacción): ya no se guarda más.
    this.ultimoGuardado = JSON.stringify(this.captura());
    this.poner('paso', 'fotos');
  }

  private tratarError(e: ErrorDeApi): void {
    const cuerpo = e.cuerpo ?? {};
    switch (e.codigo) {
      case 'tal.orden.ya_abierta':
        // La repetición de una apertura ya hecha es un éxito, no un error.
        this.abierta({
          id: String(cuerpo['ordenId'] ?? this.ordenId),
          folio: String(cuerpo['folio'] ?? ''),
          estado: 'recibida',
          version: Number(cuerpo['version'] ?? 1),
        });
        return;
      case 'BR-TAL-020': {
        const d = Array.isArray(cuerpo['detalle'])
          ? (cuerpo['detalle'] as { campo?: string; mensaje?: string }[])
          : [];
        const campos: Record<string, string> = {};
        for (const x of d) if (x.campo) campos[x.campo] = x.mensaje || 'Este dato es obligatorio.';
        this.erroresCampo.set(campos);
        const primero = Object.keys(campos)[0];
        this.error.set(e.mensaje);
        if (primero) this.poner('paso', pasoDeCampo(primero));
        // `poner` limpia solo el error del campo `paso`; los demás quedan visibles.
        return;
      }
      case 'tal.recepcion.lectura_menor': {
        const u = cuerpo['ultimaLectura'];
        this.pideNota.set(u !== undefined && u !== null ? String(u) : true);
        this.error.set(e.mensaje);
        return;
      }
      case 'tal.unidad.con_orden_abierta': {
        const os = Array.isArray(cuerpo['ordenes']) ? (cuerpo['ordenes'] as OrdenConAbierta[]) : [];
        this.conAbierta.set(os);
        this.confirmarOrdenAbierta = true;
        return;
      }
      case 'BR-TER-004': {
        const p = cuerpo['propietarioActual'] as { id: string; nombre: string } | undefined;
        this.propietario.set(p ?? { id: '', nombre: 'otro cliente' });
        this.poner('paso', 'cliente');
        return;
      }
      default:
        this.error.set(
          e.clase === 'sin-red'
            ? `${AVISO_SIN_CONEXION}. Lo capturado sigue en pantalla: vuelva a intentar.`
            : e.mensaje,
        );
    }
  }

  // ---- salir ----

  /** Datos sin abrir (o más que el estado inicial) o fotografías sin subir. */
  protected hayPendiente(): boolean {
    if (this.finalizada) return false;
    if (this.fotosSinSubir() > 0) return true;
    return (
      !this.orden() &&
      JSON.stringify({ ...this.captura(), paso: 'cliente' }) !== JSON.stringify(capturaVacia())
    );
  }

  /** Para la guardia de salida de la ruta. */
  async puedeSalir(): Promise<boolean> {
    if (!this.hayPendiente()) return true;
    return confirmar(this.superposicion, {
      titulo: 'Salir de la recepción',
      mensaje: this.orden()
        ? 'Hay fotografías sin subir. Si sale, se pierden.'
        : this.sinServidor()
          ? 'Sin conexión con el servidor: lo capturado desde el último guardado se pierde si sale.'
          : 'La recepción no se ha abierto. Lo capturado queda como borrador y puede retomarse.',
      textoConfirmar: 'Salir',
      destructiva: true,
    });
  }

  protected terminar(): void {
    this.finalizada = true;
    void this.router.navigate(['/taller/ordenes', this.orden()!.id]);
  }
}
