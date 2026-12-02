import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { ErrorDeApi, NumeroAlterno, TipoOpcion, Vinculo } from '@nucleo/automotriz';
import { Aviso, Boton, Campo, EstadoVacio, Insignia, NotificacionServicio } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { ETIQUETA_DE_OPCION } from './comun-aut';
import { PERMISOS_AUT } from './permisos';
import { SelectorDeParte } from './selector-de-parte';
import { detalleDeError } from './valores';

const OPCIONES: OpcionSelector<TipoOpcion>[] = [
  { valor: 'original', etiqueta: 'Original' },
  { valor: 'equivalente', etiqueta: 'Equivalente' },
  { valor: 'generica', etiqueta: 'Genérica' },
];
const TAMANO = 200;

/**
 * Vínculos con productos y números alternos (SPEC-AUT-001 §5.1, FR-AUT-004), con `aut.compatibilidad.revisar`. Se
 * trabaja un producto a la vez: sus partes de referencia y sus números alternos. Un vínculo relaciona un producto del
 * catálogo con una parte de referencia: de ahí sale la compatibilidad del producto (BR-AUT-001). Nada se borra: se
 * desactiva. El número normalizado lo calcula el servidor y no se envía.
 */
@Component({
  selector: 'app-vinculos-y-numeros',
  imports: [
    Aviso,
    Boton,
    Campo,
    EstadoVacio,
    Insignia,
    SelectorConcepto,
    SelectorDeParte,
    Selector,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-vinculos">
      <header class="encabezado">
        <h2 id="titulo-vinculos">Vínculos y números alternos</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para administrar vínculos">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <div class="herramientas">
          <app-selector-concepto etiqueta="Producto" [(valor)]="conceptoId" />
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @for (d of detalle(); track d) {
              <span class="ayuda" data-detalle>{{ d }}</span>
            }
          </ui-aviso>
        }
        @if (!conceptoId()) {
          <ui-aviso tono="informacion" data-falta-filtro>
            Elige un producto para ver y administrar sus vínculos y números alternos.
          </ui-aviso>
        } @else {
          <section class="seccion" aria-labelledby="titulo-partes-vinculadas">
            <h3 id="titulo-partes-vinculadas">Partes de referencia</h3>
            <table class="tabla-simple" aria-label="Vínculos del producto" data-vinculos>
              <thead>
                <tr>
                  <th scope="col">Parte</th>
                  <th scope="col">Opción</th>
                  <th scope="col">Estado</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (v of vinculos(); track v.id) {
                  <tr data-vinculo>
                    <td>
                      @if (v.parte; as p) {
                        <code>{{ p.numero }}</code> {{ p.descripcion ?? '' }}
                      } @else {
                        {{ v.parteReferenciaId }}
                      }
                    </td>
                    <td>{{ opcion(v.tipoOpcion) }}</td>
                    <td>
                      <ui-insignia
                        [tono]="v.activo ? 'correcto' : 'neutra'"
                        [texto]="v.activo ? 'Activo' : 'Inactivo'"
                      />
                    </td>
                    <td>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="
                          'Editar la opción del vínculo ' + (v.parte?.numero ?? v.parteReferenciaId)
                        "
                        (click)="editarVinculo(v)"
                      >
                        Editar
                      </button>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        data-alternar-vinculo
                        [attr.aria-label]="
                          (v.activo ? 'Desactivar' : 'Activar') +
                          ' el vínculo ' +
                          (v.parte?.numero ?? v.parteReferenciaId)
                        "
                        (click)="alternarVinculo(v)"
                      >
                        {{ v.activo ? 'Desactivar' : 'Activar' }}
                      </button>
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="4" data-sin-vinculos>
                      Este producto no está vinculado a ninguna parte.
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            <form class="formulario" novalidate (submit)="guardarVinculo($event)" data-form-vinculo>
              @if (!vinculoEnEdicion()) {
                <app-selector-de-parte [(valor)]="parteId" [error]="errorParte()" />
              } @else {
                <p class="texto">
                  Opción del vínculo con
                  {{ vinculoEnEdicion()?.parte?.numero ?? vinculoEnEdicion()?.parteReferenciaId }}
                </p>
              }
              <ui-selector etiqueta="Opción" [opciones]="opciones" [(valor)]="tipoOpcion" />
              <div class="acciones">
                @if (vinculoEnEdicion()) {
                  <button uiBoton type="button" variante="fantasma" (click)="cancelarVinculo()">
                    Cancelar
                  </button>
                }
                <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
                  {{ vinculoEnEdicion() ? 'Guardar vínculo' : 'Vincular parte' }}
                </button>
              </div>
            </form>
          </section>

          <section class="seccion" aria-labelledby="titulo-alternos">
            <h3 id="titulo-alternos">Números alternos</h3>
            <table class="tabla-simple" aria-label="Números alternos del producto" data-alternos>
              <thead>
                <tr>
                  <th scope="col">Número</th>
                  <th scope="col">Normalizado</th>
                  <th scope="col">Estado</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (n of alternos(); track n.id) {
                  <tr data-alterno>
                    <td>
                      <code>{{ n.numero }}</code>
                    </td>
                    <td>
                      <code>{{ n.numeroNormalizado }}</code>
                    </td>
                    <td>
                      <ui-insignia
                        [tono]="n.activo ? 'correcto' : 'neutra'"
                        [texto]="n.activo ? 'Activo' : 'Inactivo'"
                      />
                    </td>
                    <td>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="'Editar el número alterno ' + n.numero"
                        (click)="editarAlterno(n)"
                      >
                        Editar
                      </button>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        data-alternar-alterno
                        [attr.aria-label]="
                          (n.activo ? 'Desactivar' : 'Activar') + ' el número alterno ' + n.numero
                        "
                        (click)="alternarAlterno(n)"
                      >
                        {{ n.activo ? 'Desactivar' : 'Activar' }}
                      </button>
                    </td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="4" data-sin-alternos>Este producto no tiene números alternos.</td>
                  </tr>
                }
              </tbody>
            </table>
            <form class="formulario" novalidate (submit)="guardarAlterno($event)" data-form-alterno>
              <ui-campo etiqueta="Número alterno" [(valor)]="numero" [error]="errorNumero()" />
              <div class="acciones">
                @if (alternoEnEdicion()) {
                  <button uiBoton type="button" variante="fantasma" (click)="cancelarAlterno()">
                    Cancelar
                  </button>
                }
                <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
                  {{ alternoEnEdicion() ? 'Guardar número' : 'Agregar número' }}
                </button>
              </div>
            </form>
          </section>
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VinculosYNumeros {
  private readonly api = inject(AutomotrizServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_AUT.revisar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly opciones = OPCIONES;
  protected readonly opcion = (o: string) => (ETIQUETA_DE_OPCION as Record<string, string>)[o] ?? o;

  protected readonly conceptoId = signal<string | null>(null);
  protected readonly vinculos = signal<readonly Vinculo[]>([]);
  protected readonly alternos = signal<readonly NumeroAlterno[]>([]);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly detalle = signal<string[]>([]);
  protected readonly ocupado = signal(false);

  protected readonly parteId = signal<string | null>(null);
  protected readonly tipoOpcion = signal<TipoOpcion | null>('original');
  protected readonly errorParte = signal<string | null>(null);
  protected readonly vinculoEnEdicion = signal<Vinculo | null>(null);
  protected readonly numero = signal('');
  protected readonly errorNumero = signal<string | null>(null);
  protected readonly alternoEnEdicion = signal<NumeroAlterno | null>(null);

  private carga = 0;
  private readonly intentoVinculo = new IntentoLogico();
  private readonly intentoAlterno = new IntentoLogico();

  constructor() {
    effect(() => {
      const id = this.conceptoId();
      untracked(() => {
        this.cancelarVinculo();
        this.cancelarAlterno();
        void this.cargar(id);
      });
    });
  }

  private async cargar(id: string | null): Promise<void> {
    const mia = ++this.carga;
    this.vinculos.set([]);
    this.alternos.set([]);
    this.error.set(null);
    if (!id) return;
    const [v, n] = await Promise.all([
      this.api.listarVinculos({ pagina: 1, tamano: TAMANO, conceptoId: id }),
      this.api.listarNumerosAlternos({ pagina: 1, tamano: TAMANO, conceptoId: id }),
    ]);
    if (mia !== this.carga) return;
    if (v.ok) this.vinculos.set(v.valor.datos);
    else this.error.set(v.error);
    if (n.ok) this.alternos.set(n.valor.datos);
    else this.error.set(n.error);
  }

  private fallo(e: ErrorDeApi): void {
    this.error.set(e);
    this.detalle.set(detalleDeError(e.cuerpo));
  }

  // ---- vínculos ----

  protected editarVinculo(v: Vinculo): void {
    this.vinculoEnEdicion.set(v);
    this.tipoOpcion.set(v.tipoOpcion);
  }

  protected cancelarVinculo(): void {
    this.vinculoEnEdicion.set(null);
    this.parteId.set(null);
    this.errorParte.set(null);
    this.tipoOpcion.set('original');
  }

  protected async guardarVinculo(evento: Event): Promise<void> {
    evento.preventDefault();
    const concepto = this.conceptoId();
    const tipoOpcion = this.tipoOpcion();
    if (this.ocupado() || !concepto || !tipoOpcion) return;
    this.error.set(null);
    this.detalle.set([]);
    const edicion = this.vinculoEnEdicion();
    this.errorParte.set(edicion || this.parteId() ? null : 'Elige la parte.');
    if (this.errorParte()) return;
    this.ocupado.set(true);
    const r = edicion
      ? await this.intentoVinculo.ejecutar({ tipoOpcion, version: edicion.version }, (k) =>
          this.api.editarVinculo(edicion.id, { tipoOpcion, version: edicion.version }, k),
        )
      : await this.intentoVinculo.ejecutar(
          { conceptoId: concepto, parteReferenciaId: this.parteId(), tipoOpcion },
          (k) =>
            this.api.crearVinculo(
              {
                conceptoId: concepto,
                parteReferenciaId: this.parteId() as string,
                tipoOpcion,
              },
              k,
            ),
        );
    this.ocupado.set(false);
    if (!r.ok) return this.fallo(r.error);
    this.notificaciones.mostrar(edicion ? 'Vínculo actualizado' : 'Parte vinculada');
    this.cancelarVinculo();
    void this.cargar(concepto);
  }

  protected async alternarVinculo(v: Vinculo): Promise<void> {
    this.error.set(null);
    const cuerpo = { activo: !v.activo, version: v.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarVinculo(v.id, cuerpo, k),
    );
    if (!r.ok) return this.fallo(r.error);
    this.notificaciones.mostrar(v.activo ? 'Vínculo desactivado' : 'Vínculo activado');
    void this.cargar(this.conceptoId());
  }

  // ---- números alternos ----

  protected editarAlterno(n: NumeroAlterno): void {
    this.alternoEnEdicion.set(n);
    this.numero.set(n.numero);
  }

  protected cancelarAlterno(): void {
    this.alternoEnEdicion.set(null);
    this.numero.set('');
    this.errorNumero.set(null);
  }

  protected async guardarAlterno(evento: Event): Promise<void> {
    evento.preventDefault();
    const concepto = this.conceptoId();
    if (this.ocupado() || !concepto) return;
    this.error.set(null);
    this.detalle.set([]);
    const numero = this.numero().trim();
    this.errorNumero.set(numero ? null : 'Escribe el número.');
    if (!numero) return;
    const edicion = this.alternoEnEdicion();
    this.ocupado.set(true);
    const r = edicion
      ? await this.intentoAlterno.ejecutar({ numero, version: edicion.version }, (k) =>
          this.api.editarNumeroAlterno(edicion.id, { numero, version: edicion.version }, k),
        )
      : await this.intentoAlterno.ejecutar({ conceptoId: concepto, numero }, (k) =>
          this.api.crearNumeroAlterno({ conceptoId: concepto, numero }, k),
        );
    this.ocupado.set(false);
    if (!r.ok) return this.fallo(r.error);
    this.notificaciones.mostrar(edicion ? 'Número actualizado' : 'Número agregado');
    this.cancelarAlterno();
    void this.cargar(concepto);
  }

  protected async alternarAlterno(n: NumeroAlterno): Promise<void> {
    this.error.set(null);
    const cuerpo = { activo: !n.activo, version: n.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarNumeroAlterno(n.id, cuerpo, k),
    );
    if (!r.ok) return this.fallo(r.error);
    this.notificaciones.mostrar(n.activo ? 'Número desactivado' : 'Número activado');
    void this.cargar(this.conceptoId());
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
