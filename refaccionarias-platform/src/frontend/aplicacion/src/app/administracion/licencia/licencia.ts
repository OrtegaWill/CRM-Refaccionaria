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
import { SesionServicio, formatearFechaHora, tienePermiso } from '@nucleo';
import {
  AdministracionServicio,
  ComprobacionDeLicencia,
  DerechoDeLicencia,
  LicenciaDeSucursal,
} from '@nucleo/administracion';
import type { ErrorDeApi } from '@nucleo/comun/llamar-api';
import { Aviso, Boton, EstadoVacio, Insignia, NotificacionServicio, TonoInsignia } from '@ui';
import { PERMISO_MODULOS, PERMISO_PARAMETROS } from '../compartido/permisos';
import { EstadoDeLicencia } from './estado-de-licencia';

const ESTADOS: Record<DerechoDeLicencia['estado'], { texto: string; tono: TonoInsignia }> = {
  por_iniciar: { texto: 'Por iniciar', tono: 'neutra' },
  vigente: { texto: 'Vigente', tono: 'correcto' },
  por_vencer: { texto: 'Por vencer', tono: 'advertencia' },
  en_gracia: { texto: 'En gracia', tono: 'advertencia' },
  vencido: { texto: 'Vencido', tono: 'peligro' },
};
const TIPOS = { modulo: 'Módulo', limite: 'Límite', servicio: 'Servicio' } as const;
const NIVELES = { organizacion: 'Organización', empresa: 'Empresa', sucursal: 'Sucursal' } as const;
const MODALIDADES = {
  renta: 'Renta',
  pagoUnico: 'Pago único',
  prueba: 'Prueba',
  cortesia: 'Cortesía',
} as const;
const LECTURAS = { normal: 'Normal', atrasado: 'Atrasado', dudoso: 'Dudoso' } as const;

interface ErrorDeCarga {
  readonly mensaje: string;
  /** La explicación del servidor para un archivo que no se instala (SPEC-SYN-004 §8). */
  readonly explicacion: string | null;
}

function errorDeCarga(e: ErrorDeApi): ErrorDeCarga {
  const detalle = e.cuerpo?.['detalle'];
  const texto = Array.isArray(detalle) ? (detalle[0] as { mensaje?: unknown })?.mensaje : null;
  return { mensaje: e.mensaje, explicacion: typeof texto === 'string' ? texto : null };
}

/**
 * Licencia (IT-630; SPEC-SYN-004 §7 a §9): la instalada con su uso, avisos, reloj y contacto, y la carga de un
 * archivo en dos pasos (comprobar, mostrar y confirmar). Un archivo rechazado no cambia lo que se ve. El contacto es
 * texto plano, sin enlaces (§11). La licencia nunca limita la venta: esta pantalla solo informa e instala.
 */
@Component({
  selector: 'app-licencia',
  imports: [Aviso, Boton, EstadoVacio, Insignia],
  template: `
    <section class="pagina" aria-labelledby="titulo-licencia">
      <header class="encabezado">
        <h2 id="titulo-licencia">Licencia</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para ver la licencia">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Actualizar</button>
          </ui-aviso>
        }
        @if (cargando() && !licencia()) {
          <p class="texto" role="status">Cargando la licencia…</p>
        }
        @if (licencia(); as l) {
          @for (a of l.avisos; track $index) {
            <ui-aviso tono="advertencia" data-aviso>{{ a.mensaje }}</ui-aviso>
          }
          <dl class="datos">
            <dt>Estado</dt>
            <dd data-estado>{{ l.estado === 'activa' ? 'Activa' : 'Sin licencia' }}</dd>
            <dt>Número</dt>
            <dd data-numero>{{ l.numero ?? 'Sin dato' }}</dd>
            <dt>Organización</dt>
            <dd class="codigo" data-organizacion>{{ l.organizacion }}</dd>
            <dt>Contacto</dt>
            <dd data-contacto>{{ l.contacto || 'Sin dato' }}</dd>
          </dl>

          <h3 class="titulo-seccion">Derechos</h3>
          @if (l.derechos.length === 0) {
            <p class="texto" data-sin-derechos>No hay derechos que mostrar.</p>
          } @else {
            <table data-derechos>
              <caption class="solo-lectura">
                Derechos de la licencia y su uso
              </caption>
              <thead>
                <tr>
                  <th scope="col">Derecho</th>
                  <th scope="col">Alcance</th>
                  <th scope="col">Usado</th>
                  <th scope="col">Tope</th>
                  <th scope="col">Modalidad</th>
                  <th scope="col">Hasta</th>
                  <th scope="col">Estado</th>
                </tr>
              </thead>
              <tbody>
                @for (d of l.derechos; track $index) {
                  <tr [attr.data-derecho]="d.codigo">
                    <th scope="row">{{ tipoDe(d) }} {{ d.codigo }}</th>
                    <td>{{ nivelDe(d) }}</td>
                    <td data-usado>{{ d.usado ?? 'Sin dato' }}</td>
                    <td data-tope>{{ topeDe(d) }}</td>
                    <td>{{ modalidadDe(d) }}</td>
                    <td data-hasta>{{ d.hasta ?? 'No vence' }}</td>
                    <td>
                      <ui-insignia [tono]="estadoDe(d).tono" [texto]="estadoDe(d).texto" />
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }

          <h3 class="titulo-seccion">Reloj del servidor</h3>
          <dl class="datos" data-reloj>
            <dt>Lectura</dt>
            <dd>{{ lecturaDe(l) }}</dd>
            <dt>Fecha efectiva</dt>
            <dd>{{ l.reloj.fechaEfectiva ?? 'Sin dato' }}</dd>
            <dt>Última hora confiable</dt>
            <dd>{{ fechaHora(l.reloj.ultimaHoraConfiable) }}</dd>
            <dt>Mayor hora vista</dt>
            <dd>{{ fechaHora(l.reloj.mayorHoraVista) }}</dd>
            <dt>Días operados desde la hora confiable</dt>
            <dd>{{ l.reloj.diasOperados }}</dd>
          </dl>
        }

        @if (puedeCargar()) {
          <h3 class="titulo-seccion">Cargar un archivo de licencia</h3>
          <label class="archivo">
            Archivo de licencia
            <input type="file" data-archivo [disabled]="ocupado()" (change)="elegir($event)" />
          </label>
          @if (falla(); as f) {
            <ui-aviso tono="peligro" data-error-carga>
              {{ f.mensaje }}
              @if (f.explicacion) {
                <span data-explicacion>{{ f.explicacion }}</span>
              }
            </ui-aviso>
          }
          @if (propuesta(); as p) {
            <!-- IT-1059 (DEC-330 punto 6): la acción segura es la predeterminada; Esc en sus botones la descarta. -->
            <section class="propuesta" data-propuesta aria-labelledby="titulo-propuesta">
              <h4 id="titulo-propuesta">Licencia número {{ p.comprobacion.numero }}</h4>
              <p class="texto" role="status">Comprobada: todavía no está instalada.</p>
              <p class="texto">Emitida el {{ fechaHora(p.comprobacion.emitidaEn) }}.</p>
              <p class="texto" data-contacto-propuesto>{{ p.comprobacion.contacto }}</p>
              <ul>
                @for (d of p.comprobacion.derechos; track $index) {
                  <li data-derecho-propuesto>
                    {{ tipoDe(d) }} {{ d.codigo }} · {{ nivelDe(d) }} · tope {{ topeDe(d) }} ·
                    {{ modalidadDe(d) }} · hasta {{ d.hasta ?? 'No vence' }} ·
                    {{ estadoDe(d).texto }}
                  </li>
                }
              </ul>
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  data-cancelar-propuesta
                  [disabled]="ocupado()"
                  (click)="cancelar()"
                  (keydown.escape)="descartarConEsc($event)"
                >
                  Cancelar
                </button>
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-instalar
                  [disabled]="ocupado()"
                  (click)="instalar()"
                  (keydown.escape)="descartarConEsc($event)"
                >
                  Confirmar e instalar
                </button>
              </div>
            </section>
          }
        }
      }
    </section>
  `,
  styleUrls: ['../compartido/estilos.css'],
  styles: `
    .datos {
      display: grid;
      grid-template-columns: max-content 1fr;
      gap: var(--space-2) var(--space-4);
      margin: 0;
    }
    .datos dd {
      margin: 0;
    }
    table {
      border-collapse: collapse;
    }
    th,
    td {
      padding: var(--space-2) var(--space-3);
      text-align: left;
    }
    .solo-lectura {
      position: absolute;
      clip-path: inset(50%);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Licencia {
  private readonly api = inject(AdministracionServicio);
  private readonly estado = inject(EstadoDeLicencia);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);
  private vuelta = 0;

  private readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_PARAMETROS),
  );
  protected readonly puedeCargar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_MODULOS),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly licencia = signal<LicenciaDeSucursal | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly falla = signal<ErrorDeCarga | null>(null);
  /** Lo comprobado y el mismo texto que se instalará. */
  protected readonly propuesta = signal<{
    readonly archivo: string;
    readonly comprobacion: ComprobacionDeLicencia;
  } | null>(null);

  constructor() {
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected tipoDe = (d: DerechoDeLicencia) => TIPOS[d.tipo] ?? d.tipo;
  protected nivelDe = (d: DerechoDeLicencia) => NIVELES[d.alcance.nivel] ?? d.alcance.nivel;
  protected modalidadDe = (d: DerechoDeLicencia) => MODALIDADES[d.modalidad] ?? d.modalidad;
  protected estadoDe = (d: DerechoDeLicencia) =>
    ESTADOS[d.estado] ?? { texto: d.estado, tono: 'neutra' };
  protected topeDe = (d: DerechoDeLicencia) =>
    d.tipo === 'limite' ? (d.valor ?? 'Sin tope') : 'No aplica';
  protected lecturaDe = (l: LicenciaDeSucursal) => LECTURAS[l.reloj.lectura] ?? l.reloj.lectura;
  protected fechaHora = (iso: string | null) => (iso ? formatearFechaHora(iso) : 'Sin dato');

  protected async cargar(): Promise<void> {
    const vuelta = ++this.vuelta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.obtenerLicencia();
    if (vuelta !== this.vuelta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.licencia.set(r.valor);
    this.estado.poner(r.valor);
  }

  /** Primer paso: solo comprobar. Nada se instala sin la confirmación. */
  protected async elegir(evento: Event): Promise<void> {
    const campo = evento.target as HTMLInputElement;
    const elegido = campo.files?.[0];
    if (!elegido || this.ocupado()) return;
    this.ocupado.set(true);
    this.falla.set(null);
    this.propuesta.set(null);
    let archivo: string;
    try {
      archivo = await elegido.text();
    } catch {
      this.falla.set({ mensaje: 'No se pudo leer el archivo elegido.', explicacion: null });
      this.ocupado.set(false);
      return;
    } finally {
      // Para que volver a elegir el mismo archivo lo compruebe de nuevo.
      campo.value = '';
    }
    const r = await this.api.comprobarLicencia(archivo);
    this.ocupado.set(false);
    if (r.ok) {
      this.propuesta.set({ archivo, comprobacion: r.valor });
      // Al aparecer la propuesta el foco va a «Cancelar»: un Enter distraído no instala.
      this.enfocar('[data-cancelar-propuesta]');
    } else this.falla.set(errorDeCarga(r.error));
  }

  protected async instalar(): Promise<void> {
    const p = this.propuesta();
    if (!p || this.ocupado()) return;
    this.ocupado.set(true);
    this.falla.set(null);
    const r = await this.api.instalarLicencia(p.archivo);
    this.ocupado.set(false);
    if (!r.ok) {
      // Un rechazo descarta la propuesta; sin respuesta se conserva para repetir el mismo archivo.
      if (r.error.clase === 'sin-red' || r.error.clase === 'servidor') {
        this.falla.set({
          mensaje: 'No se supo si la licencia quedó instalada.',
          explicacion: 'Vuelva a confirmar: instalar el mismo archivo otra vez no cambia nada.',
        });
      } else {
        this.propuesta.set(null);
        this.falla.set(errorDeCarga(r.error));
      }
      return;
    }
    this.vuelta++;
    this.cargando.set(false);
    this.error.set(null);
    this.propuesta.set(null);
    this.licencia.set(r.valor);
    this.estado.poner(r.valor);
    this.notificaciones.mostrar(`Licencia ${r.valor.numero} instalada`);
  }

  protected cancelar(): void {
    this.propuesta.set(null);
    this.falla.set(null);
  }

  /** Esc con la propuesta a la vista la descarta, sin instalar, y el foco vuelve al campo del archivo. */
  protected descartarConEsc(evento: Event): void {
    if (this.ocupado()) return;
    evento.preventDefault();
    this.cancelar();
    this.enfocar('[data-archivo]');
  }

  private enfocar(selector: string): void {
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(), {
      injector: this.inyector,
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
