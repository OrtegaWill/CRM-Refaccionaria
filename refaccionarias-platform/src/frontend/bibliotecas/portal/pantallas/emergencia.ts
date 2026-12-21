import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Campo } from '@ui/campo/campo';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia, type TonoInsignia } from '@ui/insignia/insignia';
import { EmergenciaServicio } from '../emergencia.servicio';
import type {
  CredencialDeEmergencia,
  DetalleDeEmergencia,
  EstadoDeEmergencia,
  OrdenSuspenderDeLista,
} from '../emergencia.tipos';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { Sucursal } from '../organizacion.tipos';
import {
  CODIGO_PERMISO_DENEGADO,
  CODIGO_SESION_CONFIRMAR,
  ESTADOS_DE_CREDENCIAL,
  ESTADOS_DE_EMERGENCIA,
  ESTADOS_DE_ORDEN,
  MENSAJE_ABRIR_CANCELADO,
  MENSAJE_CIERRE_CANCELADO,
  MENSAJE_CONTRASENA_OBLIGATORIA,
  MENSAJE_CREDENCIAL_CANCELADA,
  MENSAJE_MOTIVO_LARGO,
  MENSAJE_MOTIVO_OBLIGATORIO,
  MENSAJE_PASOS_NO_DISPONIBLES,
  MENSAJE_SIN_CONFIRMAR,
  MENSAJE_SIN_PERMISO_LISTA,
  MENSAJE_SUSPENSION_PENDIENTE,
  MENSAJE_USUARIO_FORMATO,
  MENSAJE_USUARIO_OBLIGATORIO,
  TEXTO_ABRIR_EMERGENCIA,
} from '../portal.mensajes';
import type { ErrorDelPortal } from '../portal.tipos';
import { ESTILOS_PORTAL } from './estilos';

type Tono = 'correcto' | 'advertencia' | 'peligro';
type Seccion = 'emergencias' | 'credenciales';
type Dialogo =
  | { readonly tipo: 'abrir'; readonly fila: EstadoDeEmergencia }
  | { readonly tipo: 'cerrar'; readonly fila: EstadoDeEmergencia }
  | { readonly tipo: 'alta'; readonly credencial: CredencialDeEmergencia | null };

const LARGO_MOTIVO = 500;
/** Mismo patrón que el identificador de la auditoría (copia a propósito; no se importa de `auditoria.ts`). */
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const ENFOCABLES =
  'button:not([disabled]), textarea, input, select, [tabindex]:not([tabindex="-1"])';

const TONOS: Readonly<Record<string, TonoInsignia>> = {
  normal: 'neutra',
  emergencia: 'peligro',
  conciliando: 'advertencia',
  cerrada: 'informacion',
};

/**
 * Emergencia del portal (propuesta de enmienda a SPEC-SYN-005 §5 bis y §3; IT-679c). Lista el estado de emergencia de
 * cada sucursal del alcance; abre la emergencia (motivo obligatorio) y pide su cierre (confirmación, no se deshace).
 * Ambas acciones las confirma el servidor y piden repetir el segundo factor (el marco lo abre): si no se repite, la
 * pantalla dice que no se hizo y nunca da la acción por hecha. El detalle va en un panel lateral. La pestaña
 * «Credenciales» da de alta o cambia (segundo factor) y da de baja (sin él) las credenciales de emergencia de la sucursal
 * elegida; la contraseña solo viaja en la petición y el resumen nunca se muestra. Tras cada acción se relee y solo vale
 * la última lectura de cada lista. Sin teclas F (son del POS).
 */
@Component({
  selector: 'app-portal-emergencia',
  imports: [Aviso, Boton, Campo, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 72rem;
      }
      h2,
      p {
        margin: 0;
      }
      section,
      .seleccion,
      .campo {
        display: flex;
        flex-direction: column;
        gap: var(--space-2);
      }
      .cuerpo {
        display: flex;
        flex-wrap: wrap;
        gap: var(--space-4);
        align-items: flex-start;
      }
      .cuerpo > section {
        flex: 3 1 32rem;
        min-width: 0;
      }
      aside {
        flex: 1 1 18rem;
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
        padding: var(--space-4);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
      }
      dl {
        display: grid;
        grid-template-columns: max-content 1fr;
        gap: var(--space-2) var(--space-3);
        margin: 0;
      }
      dd {
        margin: 0;
        overflow-wrap: anywhere;
      }
      select,
      textarea {
        min-height: 2.75rem;
        padding: var(--space-2);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
        background: inherit;
        color: inherit;
        font: inherit;
      }
      textarea {
        min-height: 6rem;
      }
      button {
        min-height: 2.75rem;
        min-width: 2.75rem;
      }
      .dialogo {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
        padding: var(--space-4);
        border: 2px solid var(--border);
        border-radius: var(--radius-md);
      }
      .error {
        color: var(--danger);
      }
      .tabla {
        overflow-x: auto;
      }
      .pestanas {
        display: flex;
        gap: var(--space-2);
        border-bottom: 1px solid var(--border);
      }
      [role='tab'] {
        padding: var(--space-2) var(--space-3);
        border: 0;
        border-bottom: 3px solid transparent;
        background: inherit;
        color: inherit;
        font: inherit;
        cursor: pointer;
      }
      [role='tab'][aria-selected='true'] {
        border-bottom-color: currentColor;
        font-weight: 600;
      }
      table {
        width: 100%;
        border-collapse: collapse;
      }
      th,
      td {
        padding: var(--space-2);
        border-bottom: 1px solid var(--border);
        text-align: left;
        vertical-align: top;
        overflow-wrap: anywhere;
      }
    `,
  ],
  template: `
    <div class="tarjeta">
      <h1>Emergencia</h1>
      <div aria-live="polite">
        @if (aviso(); as a) {
          <ui-aviso [tono]="a.tono" tabindex="-1" data-aviso>{{ a.texto }}</ui-aviso>
        }
      </div>

      @if (dialogo(); as d) {
        <div
          role="dialog"
          aria-modal="true"
          aria-labelledby="portal-emergencia-dialogo"
          class="dialogo"
          data-dialogo
          (keydown)="teclaEnDialogo($event)"
        >
          @switch (d.tipo) {
            @case ('abrir') {
              <h2 id="portal-emergencia-dialogo">Abrir emergencia en {{ d.fila.nombre }}</h2>
              <p data-texto-abrir>{{ textoAbrir }}</p>
              <form class="campo" (submit)="$event.preventDefault(); abrir()">
                <label for="portal-emergencia-motivo">Motivo (obligatorio)</label>
                <textarea
                  id="portal-emergencia-motivo"
                  aria-describedby="portal-emergencia-contador"
                  [attr.aria-invalid]="errorMotivo() ? 'true' : null"
                  [value]="motivo()"
                  (input)="escribirMotivo($event)"
                ></textarea>
                <p id="portal-emergencia-contador" data-contador>
                  {{ motivo().length }} de {{ largoMotivo }} caracteres
                </p>
                @if (errorMotivo(); as texto) {
                  <p class="error" role="alert" data-error-motivo>{{ texto }}</p>
                }
                <div class="acciones">
                  <button
                    uiBoton
                    type="submit"
                    variante="destructivo"
                    [attr.aria-disabled]="enviando()"
                  >
                    Abrir emergencia
                  </button>
                  <button uiBoton type="button" data-no (click)="cancelarDialogo()">
                    No abrir
                  </button>
                </div>
              </form>
            }
            @case ('cerrar') {
              <h2 id="portal-emergencia-dialogo">
                ¿Pedir el cierre de la emergencia de {{ d.fila.nombre }}?
              </h2>
              <p>
                No se puede deshacer: la sucursal deja de aceptar sesiones de emergencia y empieza
                la conciliación. Se te pedirá repetir el segundo factor.
              </p>
              <form class="campo" (submit)="$event.preventDefault(); pedirCierre()">
                <label for="portal-emergencia-motivo-cierre">Motivo (opcional)</label>
                <textarea
                  id="portal-emergencia-motivo-cierre"
                  aria-describedby="portal-emergencia-contador-cierre"
                  [attr.aria-invalid]="errorMotivo() ? 'true' : null"
                  [value]="motivo()"
                  (input)="escribirMotivo($event)"
                ></textarea>
                <p id="portal-emergencia-contador-cierre" data-contador>
                  {{ motivo().length }} de {{ largoMotivo }} caracteres
                </p>
                @if (errorMotivo(); as texto) {
                  <p class="error" role="alert" data-error-motivo>{{ texto }}</p>
                }
                <div class="acciones">
                  <button
                    uiBoton
                    type="submit"
                    variante="destructivo"
                    [attr.aria-disabled]="enviando()"
                  >
                    Sí, pedir cierre
                  </button>
                  <button uiBoton type="button" data-no (click)="cancelarDialogo()">
                    No pedir cierre
                  </button>
                </div>
              </form>
            }
            @case ('alta') {
              <h2 id="portal-emergencia-dialogo">
                @if (d.credencial; as c) {
                  Cambiar la credencial de {{ c.nombreAcceso }}
                } @else {
                  Dar de alta una credencial de emergencia
                }
              </h2>
              <p>
                La contraseña cumple la regla del portal. Se te pedirá repetir el segundo factor.
              </p>
              <form class="campo" (submit)="$event.preventDefault(); darDeAlta()">
                @if (!d.credencial) {
                  <ui-campo
                    etiqueta="Identificador del usuario"
                    [(valor)]="usuarioNuevo"
                    [error]="errorUsuario()"
                  />
                }
                <ui-campo
                  etiqueta="Contraseña de emergencia"
                  tipo="password"
                  [(valor)]="contrasena"
                  [error]="errorContrasena()"
                />
                <div class="acciones">
                  <button
                    uiBoton
                    type="submit"
                    variante="primario"
                    [attr.aria-disabled]="enviando()"
                  >
                    Guardar credencial
                  </button>
                  <button uiBoton type="button" data-no (click)="cancelarDialogo()">
                    No guardar
                  </button>
                </div>
              </form>
            }
          }
        </div>
      }

      <div role="tablist" aria-label="Secciones de emergencia" class="pestanas">
        @for (p of pestanas; track p.clave; let i = $index) {
          <button
            type="button"
            role="tab"
            [id]="'portal-emergencia-pestana-' + p.clave"
            aria-controls="portal-emergencia-panel"
            [attr.aria-selected]="seccion() === p.clave"
            [tabIndex]="seccion() === p.clave ? 0 : -1"
            (click)="elegirSeccion(p.clave)"
            (keydown)="teclaEnPestanas($event, i)"
          >
            {{ p.etiqueta }}
          </button>
        }
      </div>
      <div
        role="tabpanel"
        id="portal-emergencia-panel"
        [attr.aria-labelledby]="'portal-emergencia-pestana-' + seccion()"
      >
        @if (seccion() === 'credenciales') {
          <section aria-labelledby="portal-credenciales">
            <h2 id="portal-credenciales">Credenciales de emergencia</h2>
            <div class="seleccion">
              <label for="portal-emergencia-sucursal">Sucursal</label>
              <select id="portal-emergencia-sucursal" (change)="elegirSucursal($event)">
                <option value="" [selected]="!sucursal()">Elige una sucursal</option>
                @for (s of sucursales(); track s.id) {
                  <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
                }
              </select>
            </div>
            @if (errorSucursales(); as texto) {
              <ui-aviso tono="peligro" data-error-sucursales>{{ texto }}</ui-aviso>
            }
            @if (!sucursal()) {
              <p data-sin-sucursal>Elige una sucursal para ver sus credenciales.</p>
            } @else {
              <div class="acciones">
                <button
                  uiBoton
                  type="button"
                  data-alta-nueva
                  [attr.aria-disabled]="enviando()"
                  (click)="abrirDialogo({ tipo: 'alta', credencial: null }, $event)"
                >
                  Dar de alta a otro usuario
                </button>
              </div>
              @if (cargandoCredenciales()) {
                <ui-esqueleto texto="Cargando las credenciales" />
              } @else if (errorCredenciales(); as texto) {
                <ui-aviso tono="peligro" data-error-credenciales>{{ texto }}</ui-aviso>
              } @else if (credenciales().length === 0) {
                <p data-sin-credenciales>La sucursal no tiene credenciales de emergencia.</p>
              } @else {
                <div class="tabla">
                  <table aria-labelledby="portal-credenciales">
                    <thead>
                      <tr>
                        <th scope="col">Usuario</th>
                        <th scope="col">Estado</th>
                        <th scope="col">Alta</th>
                        <th scope="col">Último cambio</th>
                        <th scope="col">Acciones</th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (c of credenciales(); track c.usuarioId) {
                        <tr data-credencial>
                          <th scope="row">{{ c.nombreAcceso }}</th>
                          <td>{{ estadoDeCredencial(c.estado) }}</td>
                          <td>{{ fecha(c.altaEn) }}</td>
                          <td>{{ c.actualizadaEn ? fecha(c.actualizadaEn) : 'Sin cambios' }}</td>
                          <td>
                            <div class="acciones">
                              <button
                                uiBoton
                                type="button"
                                data-cambiar
                                [attr.aria-label]="
                                  'Dar de alta o cambiar la credencial de ' + c.nombreAcceso
                                "
                                [attr.aria-disabled]="enviando()"
                                (click)="abrirDialogo({ tipo: 'alta', credencial: c }, $event)"
                              >
                                Dar de alta o cambiar
                              </button>
                              @if (c.estado !== 'baja') {
                                <button
                                  uiBoton
                                  type="button"
                                  variante="destructivo"
                                  data-baja
                                  [attr.aria-label]="
                                    'Dar de baja la credencial de ' + c.nombreAcceso
                                  "
                                  [attr.aria-disabled]="enviando()"
                                  (click)="darDeBaja(c)"
                                >
                                  Dar de baja
                                </button>
                              }
                            </div>
                          </td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              }
            }
          </section>
        } @else {
          <div class="cuerpo">
            <section aria-labelledby="portal-emergencias">
              <h2 id="portal-emergencias">Sucursales</h2>
              <div class="acciones">
                <button uiBoton type="button" data-actualizar (click)="actualizar()">
                  Actualizar
                </button>
              </div>
              @if (cargandoLista()) {
                <ui-esqueleto texto="Cargando las emergencias" />
              } @else if (errorLista(); as texto) {
                <ui-aviso tono="peligro" data-error-lista>{{ texto }}</ui-aviso>
              } @else if (filas().length === 0) {
                <p data-sin-filas>No hay sucursales a tu alcance con este permiso.</p>
              } @else {
                <div class="tabla">
                  <table aria-labelledby="portal-emergencias">
                    <thead>
                      <tr>
                        <th scope="col">Sucursal</th>
                        <th scope="col">Estado</th>
                        <th scope="col">Último latido</th>
                        <th scope="col">Época</th>
                        <th scope="col">Abierta</th>
                        <th scope="col">Venta en la sucursal</th>
                        <th scope="col">Acciones</th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (f of filas(); track f.sucursalId) {
                        <tr data-fila>
                          <th scope="row">{{ f.nombre }}</th>
                          <td>
                            <ui-insignia [tono]="tono(f.estado)" [texto]="estado(f.estado)" />
                          </td>
                          <td>{{ f.ultimoLatidoEn ? fecha(f.ultimoLatidoEn) : 'Sin latido' }}</td>
                          <td>{{ f.epoca ?? '—' }}</td>
                          <td>{{ f.abiertaEn ? fecha(f.abiertaEn) : '—' }}</td>
                          <td>{{ venta(f.ordenSuspender) }}</td>
                          <td>
                            <div class="acciones">
                              @if (f.estado === 'normal' || f.estado === 'cerrada') {
                                <button
                                  uiBoton
                                  type="button"
                                  variante="destructivo"
                                  data-abrir
                                  [attr.aria-label]="'Abrir emergencia en ' + f.nombre"
                                  [attr.aria-disabled]="enviando()"
                                  (click)="abrirDialogo({ tipo: 'abrir', fila: f }, $event)"
                                >
                                  Abrir emergencia
                                </button>
                              }
                              @if (f.emergenciaId && f.estado === 'emergencia') {
                                <button
                                  uiBoton
                                  type="button"
                                  data-cerrar
                                  [attr.aria-label]="
                                    'Pedir el cierre de la emergencia de ' + f.nombre
                                  "
                                  [attr.aria-disabled]="enviando()"
                                  (click)="abrirDialogo({ tipo: 'cerrar', fila: f }, $event)"
                                >
                                  Pedir cierre
                                </button>
                              }
                              @if (f.emergenciaId) {
                                <button
                                  uiBoton
                                  type="button"
                                  data-ver
                                  [attr.aria-label]="
                                    'Ver el detalle de la emergencia de ' + f.nombre
                                  "
                                  (click)="verDetalle(f, $event)"
                                >
                                  Ver detalle
                                </button>
                              }
                            </div>
                          </td>
                        </tr>
                      }
                    </tbody>
                  </table>
                </div>
              }
            </section>

            @if (seleccion()) {
              <aside
                aria-labelledby="portal-emergencia-detalle"
                data-detalle
                tabindex="-1"
                (keydown.escape)="cerrarDetalle()"
              >
                <h2 id="portal-emergencia-detalle">Detalle de la emergencia</h2>
                @if (cargandoDetalle()) {
                  <ui-esqueleto texto="Cargando el detalle" />
                } @else if (errorDetalle(); as texto) {
                  <ui-aviso tono="peligro" data-error-detalle>{{ texto }}</ui-aviso>
                } @else if (detalle(); as d) {
                  <dl>
                    <dt>Sucursal</dt>
                    <dd>{{ d.nombre ?? d.sucursalId }}</dd>
                    <dt>Estado</dt>
                    <dd><ui-insignia [tono]="tono(d.estado)" [texto]="estado(d.estado)" /></dd>
                    <dt>Época</dt>
                    <dd>{{ d.epoca }}</dd>
                    <dt>Motivo</dt>
                    <dd>{{ d.motivo }}</dd>
                    <dt>Abierta por</dt>
                    <dd>{{ d.abiertaPor }}</dd>
                    <dt>Abierta en</dt>
                    <dd>{{ fecha(d.abiertaEn) }}</dd>
                    <dt>Último latido visto</dt>
                    <dd>{{ d.ultimoLatidoVisto ? fecha(d.ultimoLatidoVisto) : 'Sin latido' }}</dd>
                    <dt>Cierre pedido por</dt>
                    <dd>{{ d.cerradaPor ?? '—' }}</dd>
                    <dt>Cerrada en</dt>
                    <dd>{{ d.cerradaEn ? fecha(d.cerradaEn) : '—' }}</dd>
                    <dt>Verificación</dt>
                    <dd>{{ d.resultadoVerificacion ?? 'Aún no disponible' }}</dd>
                    <dt>Venta en la sucursal</dt>
                    <dd>{{ venta(d.ordenSuspender) }}</dd>
                  </dl>
                  <h3>Pasos de la conciliación</h3>
                  @if (d.pasos.length === 0) {
                    <p data-sin-pasos>{{ sinPasos }}</p>
                  } @else {
                    <ol aria-label="Pasos de la conciliación">
                      @for (p of d.pasos; track $index) {
                        <li>{{ paso(p) }}</li>
                      }
                    </ol>
                  }
                }
                <div class="acciones">
                  <button uiBoton type="button" data-cerrar-detalle (click)="cerrarDetalle()">
                    Cerrar detalle
                  </button>
                </div>
              </aside>
            }
          </div>
        }
      </div>
    </div>
  `,
})
export class EmergenciaDelPortal {
  private readonly servicio = inject(EmergenciaServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly fecha = formatearFechaHora;
  protected readonly textoAbrir = TEXTO_ABRIR_EMERGENCIA;
  protected readonly sinPasos = MENSAJE_PASOS_NO_DISPONIBLES;
  protected readonly largoMotivo = LARGO_MOTIVO;
  protected readonly pestanas: readonly { clave: Seccion; etiqueta: string }[] = [
    { clave: 'emergencias', etiqueta: 'Emergencias' },
    { clave: 'credenciales', etiqueta: 'Credenciales' },
  ];
  protected readonly seccion = signal<Seccion>('emergencias');

  protected readonly filas = signal<readonly EstadoDeEmergencia[]>([]);
  protected readonly cargandoLista = signal(true);
  protected readonly errorLista = signal<string | null>(null);

  protected readonly seleccion = signal<string | null>(null);
  protected readonly detalle = signal<DetalleDeEmergencia | null>(null);
  protected readonly cargandoDetalle = signal(false);
  protected readonly errorDetalle = signal<string | null>(null);

  private readonly listaDeSucursales = signal<readonly Sucursal[]>([]);
  protected readonly sucursales = computed(() =>
    [...this.listaDeSucursales()].sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')),
  );
  protected readonly errorSucursales = signal<string | null>(null);
  protected readonly sucursal = signal('');
  protected readonly credenciales = signal<readonly CredencialDeEmergencia[]>([]);
  protected readonly cargandoCredenciales = signal(false);
  protected readonly errorCredenciales = signal<string | null>(null);

  protected readonly aviso = signal<{ tono: Tono; texto: string } | null>(null);
  protected readonly dialogo = signal<Dialogo | null>(null);
  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly usuarioNuevo = signal('');
  protected readonly errorUsuario = signal<string | null>(null);
  /** Solo vive mientras el diálogo está abierto: se borra al cerrarlo, con o sin éxito. */
  protected readonly contrasena = signal('');
  protected readonly errorContrasena = signal<string | null>(null);
  protected readonly enviando = signal(false);

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lecturaLista = 0;
  private lecturaDetalle = 0;
  private lecturaCredenciales = 0;
  private focoPrevio: HTMLElement | null = null;
  private focoDetalle: HTMLElement | null = null;

  constructor() {
    void this.cargarLista();
    // La pestaña «Credenciales» pide las sucursales la primera vez que se muestra.
    let pedidas = false;
    effect(() => {
      if (this.seccion() !== 'credenciales' || pedidas) return;
      pedidas = true;
      untracked(() => void this.cargarSucursales());
    });
  }

  protected elegirSeccion(s: Seccion): void {
    this.seccion.set(s);
  }

  /** Patrón de pestañas: flechas, Inicio y Fin mueven y eligen (sin teclas F, que son del POS). */
  protected teclaEnPestanas(e: KeyboardEvent, i: number): void {
    const n = this.pestanas.length;
    const destino =
      e.key === 'ArrowRight'
        ? (i + 1) % n
        : e.key === 'ArrowLeft'
          ? (i - 1 + n) % n
          : e.key === 'Home'
            ? 0
            : e.key === 'End'
              ? n - 1
              : -1;
    const p = this.pestanas[destino];
    if (!p) return;
    e.preventDefault();
    this.seccion.set(p.clave);
    setTimeout(() => this.enfocar(`#portal-emergencia-pestana-${p.clave}`));
  }

  protected estado(e: string): string {
    return ESTADOS_DE_EMERGENCIA[e] ?? e;
  }

  protected tono(e: string): TonoInsignia {
    return TONOS[e] ?? 'neutra';
  }

  protected estadoDeCredencial(e: string): string {
    return ESTADOS_DE_CREDENCIAL[e] ?? e;
  }

  /** La venta solo se da por suspendida cuando la sucursal ejecutó la orden; antes, pendiente de que se conecte. */
  protected venta(orden: OrdenSuspenderDeLista | null): string {
    if (!orden) return 'Sin suspensión';
    if (orden.estado === 'ejecutada')
      return orden.entregadaEn
        ? `Venta suspendida desde ${this.fecha(orden.entregadaEn)}`
        : 'Venta suspendida';
    if (orden.estado === 'pendiente') return MENSAJE_SUSPENSION_PENDIENTE;
    return `Orden de suspensión: ${ESTADOS_DE_ORDEN[orden.estado] ?? orden.estado}`;
  }

  protected paso(p: unknown): string {
    return typeof p === 'string' ? p : JSON.stringify(p);
  }

  protected actualizar(): void {
    void this.cargarLista();
  }

  /** `silencioso`: la relectura tras una acción no quita la tabla ni mueve el foco. */
  private async cargarLista(silencioso = false): Promise<void> {
    const lectura = ++this.lecturaLista;
    if (!silencioso) this.cargandoLista.set(true);
    const r = await this.servicio.lista();
    if (lectura !== this.lecturaLista) return;
    this.cargandoLista.set(false);
    if (r.ok) {
      this.errorLista.set(null);
      this.filas.set(r.valor);
    } else {
      this.filas.set([]);
      this.errorLista.set(textoDeLista(r.error));
    }
  }

  protected verDetalle(f: EstadoDeEmergencia, evento: Event): void {
    if (!f.emergenciaId) return;
    this.focoDetalle = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.seleccion.set(f.emergenciaId);
    void this.cargarDetalle();
    setTimeout(() => this.enfocar('[data-detalle]'));
  }

  protected cerrarDetalle(): void {
    this.lecturaDetalle++;
    this.seleccion.set(null);
    this.detalle.set(null);
    const previo = this.focoDetalle;
    this.focoDetalle = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  private async cargarDetalle(): Promise<void> {
    const lectura = ++this.lecturaDetalle;
    const id = this.seleccion();
    if (!id) return;
    this.cargandoDetalle.set(true);
    const r = await this.servicio.detalle(id);
    if (lectura !== this.lecturaDetalle) return;
    this.cargandoDetalle.set(false);
    if (r.ok) {
      this.errorDetalle.set(null);
      this.detalle.set(r.valor);
    } else {
      this.detalle.set(null);
      this.errorDetalle.set(textoDeLista(r.error));
    }
  }

  // Credenciales

  private async cargarSucursales(): Promise<void> {
    const r = await this.org.sucursales();
    if (r.ok) {
      this.listaDeSucursales.set(r.valor);
      this.errorSucursales.set(null);
    } else this.errorSucursales.set(textoDeLista(r.error));
  }

  protected elegirSucursal(evento: Event): void {
    this.sucursal.set((evento.target as HTMLSelectElement).value);
    this.aviso.set(null);
    void this.cargarCredenciales();
  }

  private async cargarCredenciales(silencioso = false): Promise<void> {
    const lectura = ++this.lecturaCredenciales;
    const sucursalId = this.sucursal();
    if (!sucursalId) {
      this.credenciales.set([]);
      this.errorCredenciales.set(null);
      this.cargandoCredenciales.set(false);
      return;
    }
    if (!silencioso) this.cargandoCredenciales.set(true);
    const r = await this.servicio.credenciales(sucursalId);
    if (lectura !== this.lecturaCredenciales) return;
    this.cargandoCredenciales.set(false);
    if (r.ok) {
      this.errorCredenciales.set(null);
      this.credenciales.set(r.valor);
    } else {
      this.credenciales.set([]);
      this.errorCredenciales.set(textoDeLista(r.error));
    }
  }

  protected async darDeBaja(c: CredencialDeEmergencia): Promise<void> {
    const sucursalId = this.sucursal();
    if (this.enviando() || !sucursalId) return;
    this.enviando.set(true);
    this.aviso.set(null);
    const r = await this.servicio.darDeBaja(sucursalId, c.usuarioId);
    this.enviando.set(false);
    if (r.ok) this.avisar('correcto', `Se dio de baja la credencial de ${c.nombreAcceso}.`);
    else this.avisar('peligro', textoDeAccion(r.error));
    await this.cargarCredenciales(true);
  }

  // Diálogos

  protected abrirDialogo(d: Dialogo, evento: Event): void {
    if (this.enviando() || this.dialogo()) return;
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.aviso.set(null);
    this.limpiarCaptura();
    this.dialogo.set(d);
    setTimeout(() => {
      const caja = this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-dialogo]');
      caja
        ?.querySelector<HTMLElement>(d.tipo === 'cerrar' ? '[data-no]' : 'textarea, input')
        ?.focus();
    });
  }

  /** Esc, «No…»: se cierra sin enviar y el foco vuelve a quien abrió el diálogo. */
  protected cancelarDialogo(): void {
    if (this.enviando()) return;
    this.cerrarDialogo();
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  /** Escape cierra; Tab y Mayús+Tab dan la vuelta dentro del diálogo (foco atrapado). */
  protected teclaEnDialogo(e: KeyboardEvent): void {
    if (e.key === 'Escape') {
      e.preventDefault();
      this.cancelarDialogo();
      return;
    }
    if (e.key !== 'Tab') return;
    const caja = e.currentTarget as HTMLElement;
    const enfocables = Array.from(caja.querySelectorAll<HTMLElement>(ENFOCABLES));
    const primero = enfocables[0];
    const ultimo = enfocables[enfocables.length - 1];
    if (!primero || !ultimo) return;
    const activo = caja.ownerDocument.activeElement;
    if (e.shiftKey && (activo === primero || !caja.contains(activo))) {
      e.preventDefault();
      ultimo.focus();
    } else if (!e.shiftKey && (activo === ultimo || !caja.contains(activo))) {
      e.preventDefault();
      primero.focus();
    }
  }

  protected escribirMotivo(evento: Event): void {
    this.motivo.set((evento.target as HTMLTextAreaElement).value);
    this.errorMotivo.set(null);
  }

  /** Motivo obligatorio de hasta 500 caracteres; el servidor confirma con 201. */
  protected async abrir(): Promise<void> {
    const d = this.dialogo();
    if (d?.tipo !== 'abrir' || this.enviando()) return;
    const motivo = this.motivo().trim();
    if (!motivo) return this.errorDeMotivo(MENSAJE_MOTIVO_OBLIGATORIO);
    if (motivo.length > LARGO_MOTIVO) return this.errorDeMotivo(MENSAJE_MOTIVO_LARGO);
    this.enviando.set(true);
    const r = await this.servicio.abrir(d.fila.sucursalId, motivo);
    this.enviando.set(false);
    if (!r.ok && r.error.campos?.['motivo']) return this.errorDeMotivo(r.error.campos['motivo']);
    this.terminarDialogo();
    if (r.ok)
      this.avisar(
        'correcto',
        `Se abrió la emergencia en ${d.fila.nombre} (época ${r.valor.epoca}). ${MENSAJE_SUSPENSION_PENDIENTE}.`,
      );
    else if (r.error.codigo === CODIGO_SESION_CONFIRMAR)
      this.avisar('peligro', MENSAJE_ABRIR_CANCELADO);
    else this.avisar('peligro', textoDeAccion(r.error));
    await this.cargarLista(true);
  }

  /** Solo desde la confirmación en pantalla; el motivo es opcional (hasta 500). El servidor confirma con 202. */
  protected async pedirCierre(): Promise<void> {
    const d = this.dialogo();
    if (d?.tipo !== 'cerrar' || !d.fila.emergenciaId || this.enviando()) return;
    const motivo = this.motivo().trim();
    if (motivo.length > LARGO_MOTIVO) return this.errorDeMotivo(MENSAJE_MOTIVO_LARGO);
    this.enviando.set(true);
    const r = await this.servicio.pedirCierre(d.fila.emergenciaId, motivo);
    this.enviando.set(false);
    if (!r.ok && r.error.campos?.['motivo']) return this.errorDeMotivo(r.error.campos['motivo']);
    this.terminarDialogo();
    if (r.ok)
      this.avisar(
        'correcto',
        `Se pidió el cierre de la emergencia de ${d.fila.nombre}. Queda en conciliación.`,
      );
    else if (r.error.codigo === CODIGO_SESION_CONFIRMAR)
      this.avisar('peligro', MENSAJE_CIERRE_CANCELADO);
    else this.avisar('peligro', textoDeAccion(r.error));
    const releer = [this.cargarLista(true)];
    if (this.seleccion() === d.fila.emergenciaId) releer.push(this.cargarDetalle());
    await Promise.all(releer);
  }

  /** Alta o cambio: repite el segundo factor; los errores por campo del 422 quedan en su campo. */
  protected async darDeAlta(): Promise<void> {
    const d = this.dialogo();
    const sucursalId = this.sucursal();
    if (d?.tipo !== 'alta' || this.enviando() || !sucursalId) return;
    const usuarioId = d.credencial?.usuarioId ?? this.usuarioNuevo().trim();
    const contrasena = this.contrasena();
    // Solo el alta de otro usuario se escribe a mano; la credencial existente trae un GUID del servidor.
    const sinFormato = !d.credencial && usuarioId !== '' && !GUID.test(usuarioId);
    this.errorUsuario.set(
      usuarioId ? (sinFormato ? MENSAJE_USUARIO_FORMATO : null) : MENSAJE_USUARIO_OBLIGATORIO,
    );
    this.errorContrasena.set(contrasena ? null : MENSAJE_CONTRASENA_OBLIGATORIA);
    if (!usuarioId || sinFormato || !contrasena) return;
    this.enviando.set(true);
    const r = await this.servicio.darDeAlta(sucursalId, usuarioId, contrasena);
    this.enviando.set(false);
    const campos = r.ok ? undefined : r.error.campos;
    if (campos && (campos['contrasena'] || campos['usuarioId'])) {
      this.errorContrasena.set(campos['contrasena'] ?? null);
      this.errorUsuario.set(campos['usuarioId'] ?? null);
      this.contrasena.set('');
      return;
    }
    this.terminarDialogo();
    if (r.ok) {
      // El nombre sale de la lista releída (una credencial nueva aún no estaba en la lista de antes).
      await this.cargarCredenciales(true);
      const nombre = this.credenciales().find((c) => c.usuarioId === usuarioId)?.nombreAcceso;
      this.avisar(
        'correcto',
        nombre
          ? `Se guardó la credencial de emergencia de ${nombre}.`
          : 'Se guardó la credencial de emergencia.',
      );
      return;
    }
    if (r.error.codigo === CODIGO_SESION_CONFIRMAR)
      this.avisar('peligro', MENSAJE_CREDENCIAL_CANCELADA);
    else this.avisar('peligro', textoDeAccion(r.error));
    await this.cargarCredenciales(true);
  }

  private errorDeMotivo(texto: string): void {
    this.errorMotivo.set(texto);
    setTimeout(() => this.enfocar('[data-dialogo] textarea'));
  }

  /** Cierre tras enviar: el foco irá al aviso, no al botón (pudo desaparecer con la relectura). */
  private terminarDialogo(): void {
    this.cerrarDialogo();
    this.focoPrevio = null;
  }

  private cerrarDialogo(): void {
    this.dialogo.set(null);
    this.limpiarCaptura();
  }

  private limpiarCaptura(): void {
    this.motivo.set('');
    this.errorMotivo.set(null);
    this.usuarioNuevo.set('');
    this.errorUsuario.set(null);
    this.contrasena.set('');
    this.errorContrasena.set(null);
  }

  /** El aviso recibe el foco: el botón que lo provocó pudo desaparecer con la relectura. */
  private avisar(tono: Tono, texto: string): void {
    this.aviso.set({ tono, texto });
    setTimeout(() => this.enfocar('[data-aviso]'));
  }

  private enfocar(selector: string): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>(selector)?.focus();
  }
}

function textoDeLista(e: ErrorDelPortal): string {
  return e.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : e.mensaje;
}

/** Sin respuesta (red o 5xx) no se sabe si se hizo: se dice y se pide revisar antes de repetir. */
function textoDeAccion(e: ErrorDelPortal): string {
  return e.estado <= 0 || e.estado >= 500 ? `${e.mensaje} ${MENSAJE_SIN_CONFIRMAR}` : e.mensaje;
}
