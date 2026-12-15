import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { ArchivosServicio } from '@nucleo/archivos/archivos.servicio';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import type { ArchivoGuardado } from '@nucleo/control/control.tipos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { ErrorDeApi, OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton, EstadoVacio, Insignia } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { descargarArchivo } from '../reportes/descargar';
import { CLASE_TEXTO, GRAVEDAD_TEXTO } from './etiquetas';
import { EnvioDeOrden, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { FotosDeIngreso } from './fotos';
import { PERMISOS_TAL } from './permisos';
import { PresupuestoServicio } from './presupuesto.servicio';
import {
  ENTIDAD_HALLAZGO,
  type ClaseDeHallazgo,
  type Gravedad,
  type Hallazgo,
  type HallazgoRespuesta,
} from './presupuesto.tipos';

export const LARGO_DE_DESCRIPCION = 1000;
export const LARGO_DE_MOTIVO = 300;
/** Estados en que el servidor admite hallazgos (SPEC-TAL-002 §6.1 punto 4). */
const ADMITEN = new Set([
  'enDiagnostico',
  'presupuestada',
  'autorizada',
  'enProceso',
  'enEsperaRefaccion',
  'enControlCalidad',
]);
const GRAVEDADES: OpcionSegmentada<Gravedad>[] = [
  { valor: 'baja', etiqueta: 'Baja' },
  { valor: 'media', etiqueta: 'Media' },
  { valor: 'alta', etiqueta: 'Alta' },
];
const CLASES: OpcionSegmentada<ClaseDeHallazgo>[] = [
  { valor: 'necesario', etiqueta: 'Necesario' },
  { valor: 'recomendacion', etiqueta: 'Recomendación' },
];

/**
 * Hallazgos de la orden (SPEC-TAL-002 §6.1 puntos 4 y 7): tarjetas con gravedad en texto, clase y fotografías. Sirve en
 * teléfono y no muestra importes (el mecánico entra aquí). Las fotografías se suben después de guardar el hallazgo.
 */
@Component({
  selector: 'app-taller-diagnostico',
  imports: [Aviso, Boton, EstadoVacio, FotosDeIngreso, Insignia, Segmentado],
  template: `
    <div class="paso" data-diagnostico>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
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
            (click)="envio.reintentar()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }

      @if (puedeRegistrar() && !formulario()) {
        <button
          uiBoton
          type="button"
          variante="primario"
          class="grande"
          data-agregar-hallazgo
          (click)="abrir(null)"
        >
          Agregar hallazgo
        </button>
      }

      @if (formulario(); as f) {
        <form class="paso tarjeta" data-formulario-hallazgo (submit)="guardar($event)" novalidate>
          <h3>{{ f.hallazgo ? 'Editar el hallazgo ' + f.hallazgo.numero : 'Hallazgo nuevo' }}</h3>
          <div class="campo-nativo">
            <label for="descripcion-hallazgo">Qué se encontró</label>
            <textarea
              id="descripcion-hallazgo"
              data-descripcion
              [maxLength]="largoDescripcion"
              [value]="descripcion()"
              (input)="descripcion.set($any($event.target).value)"
              [attr.aria-invalid]="intentado() && !descripcion().trim()"
            ></textarea>
            @if (intentado() && !descripcion().trim()) {
              <p class="error-campo" role="alert">Describa lo que se encontró.</p>
            }
          </div>
          <ui-segmentado etiqueta="Gravedad" [opciones]="gravedades" [(valor)]="gravedad" />
          @if (intentado() && !gravedad()) {
            <p class="error-campo" role="alert">Elija la gravedad.</p>
          }
          <ui-segmentado etiqueta="Clase" [opciones]="clases" [(valor)]="clase" />
          @if (intentado() && !clase()) {
            <p class="error-campo" role="alert">Elija si es necesario o una recomendación.</p>
          }
          <div class="acciones">
            <button
              uiBoton
              type="submit"
              variante="primario"
              class="grande"
              data-guardar-hallazgo
              [disabled]="envio.bloqueado()"
            >
              Guardar hallazgo
            </button>
            <button uiBoton type="button" class="grande" data-cancelar (click)="cerrar()">
              Cancelar
            </button>
          </div>
        </form>
      }

      @if (hallazgos(); as lista) {
        @if (!lista.length && !formulario()) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Todavía no hay hallazgos"
            descripcion="Anote lo que encuentre en la unidad; las fotografías se agregan después de guardar."
          >
            <button uiBoton accion type="button" data-releer (click)="cargar()">
              Volver a leer
            </button>
          </ui-estado-vacio>
        }
        <ul class="lista tarjetas" aria-label="Hallazgos">
          @for (h of lista; track h.id) {
            <li class="tarjeta" [attr.data-hallazgo]="h.id">
              <div class="encabezado">
                <strong>Hallazgo {{ h.numero }}</strong>
                <span class="acciones">
                  @if (h.gravedad) {
                    <ui-insignia
                      [tono]="h.gravedad === 'alta' ? 'peligro' : 'neutra'"
                      [texto]="gravedadTexto(h.gravedad)"
                    />
                  }
                  <ui-insignia tono="neutra" [texto]="claseTexto(h.clase)" />
                  @if (h.estado !== 'abierto') {
                    <ui-insignia tono="advertencia" [texto]="estadoTexto(h.estado)" />
                  }
                </span>
              </div>
              <p>{{ h.descripcion }}</p>
              @if (h.motivoDescarte) {
                <p>Motivo del descarte: {{ h.motivoDescarte }}</p>
              }
              <div class="acciones">
                <button uiBoton type="button" data-ver-fotos (click)="verFotos(h.id)">
                  Fotografías
                </button>
                @if (puedeRegistrar() && h.estado === 'abierto') {
                  <button uiBoton type="button" data-editar (click)="abrir(h)">Editar</button>
                  <button uiBoton type="button" data-descartar (click)="pedirDescarte(h)">
                    Descartar
                  </button>
                }
              </div>
              @if (descartando() === h.id) {
                <form
                  class="paso"
                  data-formulario-descarte
                  (submit)="descartar($event, h)"
                  novalidate
                >
                  <div class="campo-nativo">
                    <label for="motivo-descarte">Motivo del descarte</label>
                    <textarea
                      id="motivo-descarte"
                      data-motivo
                      [maxLength]="largoMotivo"
                      [value]="motivo()"
                      (input)="motivo.set($any($event.target).value)"
                    ></textarea>
                  </div>
                  <div class="acciones">
                    <button
                      uiBoton
                      type="submit"
                      variante="destructivo"
                      data-confirmar-descarte
                      [disabled]="!motivo().trim() || envio.bloqueado()"
                    >
                      Descartar hallazgo
                    </button>
                    <button uiBoton type="button" (click)="descartando.set(null)">Cancelar</button>
                  </div>
                </form>
              }
              @if (conFotos() === h.id) {
                <div data-fotos-hallazgo>
                  @if (errorFotos(); as e) {
                    <ui-aviso tono="peligro">{{ e }}</ui-aviso>
                  }
                  @if (fotos(); as fs) {
                    <ul class="fotos" aria-label="Fotografías guardadas">
                      @for (x of fs; track x.id) {
                        <li>
                          {{ x.nombre }}
                          <button uiBoton type="button" data-descargar-foto (click)="bajar(x)">
                            Ver
                          </button>
                        </li>
                      } @empty {
                        <li>Sin fotografías guardadas.</li>
                      }
                    </ul>
                  }
                  @if (puedeRegistrar() && h.estado === 'abierto') {
                    <app-taller-fotos
                      [ordenId]="h.id"
                      [entidad]="entidad"
                      titulo="Fotografías del hallazgo"
                      (sinSubir)="fotosSinSubir.set($event)"
                    />
                  }
                </div>
              }
            </li>
          }
        </ul>
      } @else if (!error()) {
        <p data-cargando>Cargando los hallazgos…</p>
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Diagnostico {
  readonly orden = input.required<OrdenDetalle>();
  /** La versión de la orden que quedó; `null` si hay que volver a leerla. */
  readonly cambiada = output<number | null>();

  private readonly api = inject(PresupuestoServicio);
  private readonly archivos = inject(ArchivosServicio);
  private readonly sesion = inject(SesionServicio);

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly largoDescripcion = LARGO_DE_DESCRIPCION;
  protected readonly largoMotivo = LARGO_DE_MOTIVO;
  protected readonly gravedades = GRAVEDADES;
  protected readonly clases = CLASES;
  protected readonly entidad = ENTIDAD_HALLAZGO;
  protected readonly gravedadTexto = (g: string) => GRAVEDAD_TEXTO[g] ?? g;
  protected readonly claseTexto = (c: string) => CLASE_TEXTO[c] ?? c;
  protected readonly estadoTexto = (e: string) =>
    e === 'atendido' ? 'Atendido' : e === 'descartado' ? 'Descartado' : e;

  protected readonly hallazgos = signal<readonly Hallazgo[] | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly formulario = signal<{ id: string; hallazgo: Hallazgo | null } | null>(null);
  protected readonly descripcion = signal('');
  protected readonly gravedad = signal<Gravedad | null>(null);
  protected readonly clase = signal<ClaseDeHallazgo | null>(null);
  protected readonly intentado = signal(false);
  protected readonly descartando = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly conFotos = signal<string | null>(null);
  protected readonly fotos = signal<readonly ArchivoGuardado[] | null>(null);
  protected readonly errorFotos = signal<string | null>(null);
  /** Fotografías del hallazgo que siguen sin subir. */
  readonly fotosSinSubir = signal(0);

  protected readonly puedeRegistrar = computed(
    () =>
      ADMITEN.has(this.orden().estado) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_TAL.diagnosticar),
  );
  private consulta = 0;

  constructor() {
    queueMicrotask(() => void this.cargar());
  }

  async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.error.set(null);
    const r = await this.api.hallazgos(this.orden().id);
    if (mia !== this.consulta) return;
    if (r.ok) this.hallazgos.set(r.valor.elementos);
    else this.error.set(r.error);
  }

  protected abrir(h: Hallazgo | null): void {
    if (this.envio.ocupado()) return;
    this.formulario.set({ id: h?.id ?? uuidV7(), hallazgo: h });
    this.descripcion.set(h?.descripcion ?? '');
    this.gravedad.set(h?.gravedad ?? null);
    this.clase.set(h?.clase ?? null);
    this.intentado.set(false);
    this.errorEnvio.set(null);
    this.descartando.set(null);
  }

  protected cerrar(): void {
    if (!this.envio.ocupado()) this.formulario.set(null);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    this.intentado.set(true);
    const f = this.formulario();
    const gravedad = this.gravedad();
    const clase = this.clase();
    const descripcion = this.descripcion().trim();
    if (!f || !gravedad || !clase || !descripcion || this.envio.ocupado()) return;
    this.errorEnvio.set(null);
    const cuerpo = {
      hallazgoId: f.id,
      descripcion,
      gravedad,
      clase,
      version: this.orden().version,
    };
    const ordenId = this.orden().id;
    await this.envio.enviar(
      (k) =>
        f.hallazgo
          ? this.api.editarHallazgo(ordenId, cuerpo, k)
          : this.api.crearHallazgo(ordenId, cuerpo, k),
      async (r) => {
        if (!(await this.resolver(r))) return;
        this.formulario.set(null);
        this.conFotos.set(null);
        // Un hallazgo nuevo abre enseguida sus fotografías.
        if (!f.hallazgo) this.verFotos(f.id);
      },
    );
  }

  protected pedirDescarte(h: Hallazgo): void {
    this.motivo.set('');
    this.formulario.set(null);
    this.descartando.set(h.id);
  }

  protected async descartar(evento: Event, h: Hallazgo): Promise<void> {
    evento.preventDefault();
    const motivo = this.motivo().trim();
    if (!motivo || this.envio.ocupado()) return;
    this.errorEnvio.set(null);
    const cuerpo = { motivo, version: this.orden().version };
    const ordenId = this.orden().id;
    await this.envio.enviar(
      (k) => this.api.descartarHallazgo(ordenId, h.id, cuerpo, k),
      async (r) => {
        if (await this.resolver(r)) this.descartando.set(null);
      },
    );
  }

  private async resolver(r: ResultadoApi<HallazgoRespuesta>): Promise<boolean> {
    if (r.ok) {
      this.cambiada.emit(r.valor.ordenVersion);
      await this.cargar();
      return true;
    }
    this.errorEnvio.set(r.error.mensaje);
    if (esConflicto(r.error)) {
      this.cambiada.emit(null);
      await this.cargar();
    }
    return false;
  }

  protected verFotos(id: string): void {
    if (this.conFotos() === id) {
      this.conFotos.set(null);
      return;
    }
    this.conFotos.set(id);
    this.fotosSinSubir.set(0);
    this.fotos.set(null);
    this.errorFotos.set(null);
    void this.archivos.listar(ENTIDAD_HALLAZGO, id).then((r) => {
      if (this.conFotos() !== id) return;
      if (r.ok) this.fotos.set(r.valor);
      else this.errorFotos.set(r.error.mensaje);
    });
  }

  protected async bajar(a: ArchivoGuardado): Promise<void> {
    const r = await this.archivos.descargar(a.id);
    if (r.ok) descargarArchivo(r.valor, a.nombre);
    else this.errorFotos.set(r.error.mensaje);
  }
}
