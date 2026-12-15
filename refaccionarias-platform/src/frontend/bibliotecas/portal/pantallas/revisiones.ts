import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import { OrganizacionServicio } from '../organizacion.servicio';
import {
  CODIGO_PERMISO_DENEGADO,
  ESTADOS_DE_REVISION,
  MENSAJE_NOTA_LARGA,
  MENSAJE_NOTA_OBLIGATORIA,
  MENSAJE_SIN_CONFIRMAR,
  MENSAJE_SIN_PERMISO_LISTA,
  MOTIVOS_DE_REVISION,
} from '../portal.mensajes';
import { RevisionesServicio } from '../revisiones.servicio';
import type { AccionDeRevision, Revision } from '../revisiones.tipos';
import { ESTILOS_PORTAL } from './estilos';

const CERRADA = 'cerrada';
const LARGO_DE_NOTA = 500;

interface Resolviendo {
  readonly id: string;
  readonly accion: AccionDeRevision;
}

/**
 * Cola de revisión (SPEC-SYN-003 §6; SPEC-SYN-002 §8.4; FR-SYN-009; `syn.revision.resolver`): lista con filtros por
 * sucursal y motivo, y «Reintentar» o «Descartar» con nota obligatoria. «Descartar» se ofrece siempre: decide el
 * servidor (D1). Los nombres salen del estado de las sucursales; sin ese permiso se muestra el identificador (D2).
 */
@Component({
  selector: 'app-portal-revisiones',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 48rem;
      }
      .fila {
        flex-direction: column;
      }
      h2,
      p,
      dd {
        margin: 0;
      }
      dl {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(12rem, 1fr));
        gap: var(--space-3);
        margin: 0;
      }
      dd,
      p {
        overflow-wrap: anywhere;
      }
      .seleccion {
        display: flex;
        flex-direction: column;
        gap: var(--space-1);
      }
      select {
        min-height: 2.75rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font: inherit;
      }
      form {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-revisiones">
      <h1 id="portal-revisiones">Cola de revisión</h1>
      <div class="seleccion">
        <label for="portal-filtro-sucursal">Sucursal</label>
        <select id="portal-filtro-sucursal" (change)="filtrarSucursal($event)">
          <option value="" [selected]="!sucursal()">Todas las sucursales</option>
          @for (s of sucursales(); track s.id) {
            <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
          }
        </select>
      </div>
      <div class="seleccion">
        <label for="portal-filtro-motivo">Motivo</label>
        <select id="portal-filtro-motivo" (change)="filtrarMotivo($event)">
          <option value="" [selected]="!motivo()">Todos los motivos</option>
          @for (m of motivos; track m[0]) {
            <option [value]="m[0]" [selected]="m[0] === motivo()">{{ m[1] }}</option>
          }
        </select>
      </div>
      <div class="acciones">
        <button data-actualizar uiBoton type="button" (click)="cargar()">Actualizar</button>
      </div>
      @if (aviso(); as a) {
        <ui-aviso [tono]="a.tono" data-aviso>{{ a.texto }}</ui-aviso>
      }
      @if (cargando()) {
        <ui-esqueleto texto="Cargando la cola de revisión" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudo cargar la cola de revisión"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else if (revisiones().length === 0) {
        <ui-estado-vacio titulo="No hay operaciones en la cola">
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Revisiones pendientes">
          @for (r of revisiones(); track r.id) {
            <li class="fila" data-revision>
              <h2>{{ nombre(r.sucursalId) }}</h2>
              <ui-insignia
                [tono]="r.estado === 'cerrada' ? 'neutra' : 'advertencia'"
                [texto]="estado(r.estado)"
              />
              <dl>
                <div>
                  <dt>Motivo</dt>
                  <dd>{{ textoDeMotivo(r.motivo) }}</dd>
                </div>
                <div>
                  <dt>Detalle</dt>
                  <dd>{{ r.detalle ?? 'sin dato' }}</dd>
                </div>
                <div>
                  <dt>Intentos</dt>
                  <dd>{{ r.intentos }}</dd>
                </div>
                <div>
                  <dt>Detenida</dt>
                  <dd>{{ fecha(r.detenidaEn) }}</dd>
                </div>
                @if (r.resolucion) {
                  <div>
                    <dt>Resolución</dt>
                    <dd>{{ r.resolucion }}</dd>
                  </div>
                }
                @if (r.nota) {
                  <div>
                    <dt>Nota</dt>
                    <dd>{{ r.nota }}</dd>
                  </div>
                }
              </dl>
              @if (r.estado !== 'cerrada') {
                @if (resolviendo()?.id === r.id) {
                  <form
                    novalidate
                    data-resolver
                    (submit)="enviar($event)"
                    (keydown.escape)="cancelar()"
                  >
                    <ui-campo
                      [etiqueta]="
                        resolviendo()!.accion === 'reintentar'
                          ? 'Nota del reintento'
                          : 'Nota del descarte'
                      "
                      [(valor)]="nota"
                      [error]="errorNota()"
                    />
                    <div class="acciones">
                      <button
                        uiBoton
                        type="submit"
                        [variante]="
                          resolviendo()!.accion === 'reintentar' ? 'primario' : 'destructivo'
                        "
                        [attr.aria-disabled]="enviando()"
                      >
                        {{
                          enviando()
                            ? 'Enviando…'
                            : resolviendo()!.accion === 'reintentar'
                              ? 'Confirmar reintento'
                              : 'Confirmar descarte'
                        }}
                      </button>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        data-cancelar
                        [attr.aria-disabled]="enviando()"
                        (click)="cancelar()"
                      >
                        Cancelar
                      </button>
                    </div>
                  </form>
                } @else {
                  <div class="acciones">
                    <button
                      uiBoton
                      type="button"
                      data-reintentar
                      [attr.aria-label]="'Reintentar ' + descripcion(r)"
                      [attr.aria-disabled]="enviando()"
                      (click)="pedir(r, 'reintentar', $event)"
                    >
                      Reintentar
                    </button>
                    <button
                      uiBoton
                      type="button"
                      data-descartar
                      [attr.aria-label]="'Descartar ' + descripcion(r)"
                      [attr.aria-disabled]="enviando()"
                      (click)="pedir(r, 'descartar', $event)"
                    >
                      Descartar
                    </button>
                  </div>
                }
              }
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class RevisionesDelPortal {
  private readonly servicio = inject(RevisionesServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly motivos = Object.entries(MOTIVOS_DE_REVISION);

  protected readonly revisiones = signal<readonly Revision[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly sucursal = signal('');
  protected readonly motivo = signal('');
  protected readonly aviso = signal<{
    tono: 'correcto' | 'advertencia' | 'peligro';
    texto: string;
  } | null>(null);
  protected readonly resolviendo = signal<Resolviendo | null>(null);
  protected readonly nota = signal('');
  protected readonly errorNota = signal<string | null>(null);
  protected readonly enviando = signal(false);

  private readonly nombres = signal<ReadonlyMap<string, string>>(new Map());
  /** Las sucursales vistas en la cola: filtran aunque no haya permiso para consultar el estado. */
  private readonly vistas = signal<ReadonlySet<string>>(new Set());
  protected readonly sucursales = computed(() =>
    [...new Set([...this.nombres().keys(), ...this.vistas()])]
      .map((id) => ({ id, nombre: this.nombre(id) }))
      .sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')),
  );

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lectura = 0;
  private focoPrevio: HTMLElement | null = null;

  constructor() {
    void this.cargarNombres();
    void this.cargar();
  }

  protected nombre(id: string): string {
    return this.nombres().get(id) ?? id;
  }

  protected estado(e: string): string {
    return ESTADOS_DE_REVISION[e] ?? e;
  }

  protected textoDeMotivo(m: string): string {
    return MOTIVOS_DE_REVISION[m] ?? m;
  }

  protected descripcion(r: Revision): string {
    return `${this.nombre(r.sucursalId)}, ${this.textoDeMotivo(r.motivo)}, detenida ${this.fecha(r.detenidaEn)}`;
  }

  private async cargarNombres(): Promise<void> {
    const r = await this.org.estadosDeSucursales();
    if (r.ok) this.nombres.set(new Map(r.valor.map((e) => [e.sucursalId, e.nombre])));
  }

  protected filtrarSucursal(evento: Event): void {
    this.sucursal.set((evento.target as HTMLSelectElement).value);
    void this.cargar();
  }

  protected filtrarMotivo(evento: Event): void {
    this.motivo.set((evento.target as HTMLSelectElement).value);
    void this.cargar();
  }

  /** El botón del estado vacío desaparece al cargar: el foco pasa antes a «Actualizar». */
  protected consultarDeNuevo(): void {
    this.enfocar('[data-actualizar]');
    void this.cargar();
  }

  /** `silencioso`: la relectura tras una acción no quita la lista ni mueve el foco. */
  protected async cargar(silencioso = false): Promise<void> {
    const lectura = ++this.lectura;
    if (!silencioso) this.cargando.set(true);
    const r = await this.servicio.listar({
      sucursalId: this.sucursal(),
      motivo: this.motivo(),
    });
    if (lectura !== this.lectura) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.revisiones.set([]);
      this.error.set(
        r.error.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : r.error.mensaje,
      );
      return;
    }
    this.error.set(null);
    this.revisiones.set(r.valor);
    this.vistas.update((v) => new Set([...v, ...r.valor.map((x) => x.sucursalId)]));
    const abierta = this.resolviendo();
    if (abierta && !this.enviando() && !this.sigueAbierta(abierta.id)) this.resolviendo.set(null);
  }

  private sigueAbierta(id: string): boolean {
    return this.revisiones().some((r) => r.id === id && r.estado !== CERRADA);
  }

  protected pedir(r: Revision, accion: AccionDeRevision, evento: Event): void {
    if (this.enviando()) return;
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.resolviendo.set({ id: r.id, accion });
    this.nota.set('');
    this.errorNota.set(null);
    this.aviso.set(null);
    setTimeout(() => this.enfocar('[data-resolver] input'));
  }

  protected cancelar(): void {
    const abierta = this.resolviendo();
    if (!abierta || this.enviando()) return;
    const indice = this.revisiones().findIndex((r) => r.id === abierta.id);
    this.resolviendo.set(null);
    this.focoPrevio = null;
    // El botón que abrió el formulario se vuelve a crear: se enfoca el nuevo.
    setTimeout(() => {
      const filas = this.anfitrion.nativeElement.querySelectorAll('[data-revision]');
      filas[indice]?.querySelector<HTMLElement>(`[data-${abierta.accion}]`)?.focus();
    });
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    const abierta = this.resolviendo();
    if (!abierta || this.enviando()) return;
    const nota = this.nota().trim();
    const falta = !nota
      ? MENSAJE_NOTA_OBLIGATORIA
      : nota.length > LARGO_DE_NOTA
        ? MENSAJE_NOTA_LARGA
        : null;
    this.errorNota.set(falta);
    if (falta) {
      this.enfocar('[data-resolver] input');
      return;
    }
    this.enviando.set(true);
    this.aviso.set(null);
    const r =
      abierta.accion === 'reintentar'
        ? await this.servicio.reintentar(abierta.id, nota)
        : await this.servicio.descartar(abierta.id, nota);
    this.enviando.set(false);
    if (!r.ok) {
      const sinRespuesta = r.error.estado <= 0 || r.error.estado >= 500;
      this.aviso.set({
        tono: 'peligro',
        texto: sinRespuesta ? `${r.error.mensaje} ${MENSAJE_SIN_CONFIRMAR}` : r.error.mensaje,
      });
    } else if (r.valor.estado === CERRADA) {
      this.aviso.set({
        tono: 'correcto',
        texto:
          abierta.accion === 'reintentar' ? 'La operación se aplicó.' : 'La operación se descartó.',
      });
    } else {
      this.aviso.set({
        tono: 'advertencia',
        texto: `Se reintentó, pero la operación sigue detenida: ${this.textoDeMotivo(r.valor.motivo)}.`,
      });
    }
    if (r.ok) this.resolviendo.set(null);
    await this.cargar(true);
    // Lo que tenía el foco pudo desaparecer con la relectura.
    if (!this.resolviendo()) setTimeout(() => this.enfocar('[data-actualizar]'));
  }

  private enfocar(selector: string): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus();
  }
}
