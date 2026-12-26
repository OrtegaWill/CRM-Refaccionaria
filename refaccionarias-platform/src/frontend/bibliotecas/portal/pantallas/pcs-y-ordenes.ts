import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { AltaDePcServicio } from '../alta-de-pc.servicio';
import {
  ESTADOS_DE_TOTALES,
  MENSAJES_ALTA_DE_PC,
  TEXTO_ORDEN_ALTA_PC,
  TIPOS_DE_PC,
  TIPO_ORDEN_ALTA_PC,
  dispositivoDeLaOrden,
  textoDelCuerpo,
} from '../alta-de-pc.tipos';
import { HistorialPc } from './historial-pc';
import { Insignia, type TonoInsignia } from '@ui/insignia/insignia';
import { AdministracionDePcsServicio } from '../administracion-de-pcs.servicio';
import type { CajaDelPortal } from '../administracion-de-pcs.tipos';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { Sucursal } from '../organizacion.tipos';
import { PcsYOrdenesServicio } from '../pcs-y-ordenes.servicio';
import type { AccionSobrePc, OrdenDelPortal, PcDelPortal } from '../pcs-y-ordenes.tipos';
import {
  CODIGO_PERMISO_DENEGADO,
  CODIGO_SESION_CONFIRMAR,
  ESTADOS_DE_ORDEN,
  ESTADOS_DE_PC,
  MENSAJE_ORDEN_PENDIENTE,
  MENSAJE_REVOCAR_PC_CANCELADO,
  MENSAJE_SIN_CONFIRMAR,
  MENSAJE_SIN_PERMISO_LISTA,
  TIPOS_DE_ORDEN,
} from '../portal.mensajes';
import type { ErrorDelPortal } from '../portal.tipos';
import { DialogoAltaPc } from './dialogo-alta-pc';
import { DialogoCodigoPc, type AvisoDeCodigoPc, type PcDelCodigo } from './dialogo-codigo-pc';
import { AccionesDePc, type ResultadoDeAccionDePc } from './acciones-de-pc';
import { ESTILOS_PORTAL } from './estilos';

type Tono = 'correcto' | 'advertencia' | 'peligro';

const TONOS_DE_PC: Readonly<Record<string, TonoInsignia>> = {
  pendiente: 'informacion',
  activa: 'correcto',
  suspendida: 'advertencia',
  revocada: 'neutra',
};

/**
 * PCs y órdenes (SPEC-SYN-003 §6, filas PCs y Órdenes; SPEC-SYN-002 §10; IT-678). Se elige la sucursal; sus PCs se
 * suspenden o revocan con una orden que queda pendiente hasta que la sucursal se conecte (202). Revocar pide
 * confirmación en pantalla y luego el servidor pide repetir el segundo factor (el marco lo abre); si no se repite, no se
 * revocó. Suspender no pide nada más. Las órdenes se filtran por estado y se cancelan; «Cancelar» se ofrece siempre y
 * decide el servidor (D1). Un 403 se muestra por sección, sin ocultar nada (D2). Tras cada acción se relee.
 */
@Component({
  selector: 'app-portal-pcs-y-ordenes',
  imports: [
    AccionesDePc,
    Aviso,
    Boton,
    DialogoAltaPc,
    DialogoCodigoPc,
    Esqueleto,
    HistorialPc,
    Insignia,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 64rem;
      }
      h2,
      p {
        margin: 0;
      }
      section {
        display: flex;
        flex-direction: column;
        gap: var(--space-3);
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
      .tabla {
        overflow-x: auto;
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
      .totales {
        display: flex;
        flex-wrap: wrap;
        gap: var(--space-3);
        margin: 0;
        padding: 0;
        list-style: none;
      }
      .totales li {
        display: flex;
        flex-direction: column;
        min-width: 8rem;
        padding: var(--space-3);
        border: 1px solid var(--border);
        border-radius: var(--radius-md);
      }
      .totales strong {
        font: var(--text-display);
      }
      h3 {
        margin: 0;
        font: var(--text-heading);
      }
    `,
  ],
  template: `
    <div class="tarjeta">
      <h1>PCs y órdenes</h1>
      <div class="seleccion">
        <label for="portal-pcs-sucursal">Sucursal</label>
        <select id="portal-pcs-sucursal" (change)="elegirSucursal($event)">
          <option value="" [selected]="!sucursal()">Elige una sucursal</option>
          @for (s of sucursales(); track s.id) {
            <option [value]="s.id" [selected]="s.id === sucursal()">{{ s.nombre }}</option>
          }
        </select>
      </div>
      @if (errorSucursales(); as texto) {
        <ui-aviso tono="peligro" data-error-sucursales>{{ texto }}</ui-aviso>
      }
      @if (aviso(); as a) {
        <ui-aviso [tono]="a.tono" tabindex="-1" data-aviso>{{ a.texto }}</ui-aviso>
      }
      @if (porRevocar(); as pc) {
        <div
          role="alertdialog"
          aria-labelledby="portal-revocar-pc"
          class="tarjeta"
          data-confirmar-revocar
          (keydown.escape)="noRevocar()"
        >
          <h2 id="portal-revocar-pc">¿Revocar la PC {{ pc.nombre }}?</h2>
          <p>
            La PC deja de operar en cuanto la sucursal se conecte y no se puede volver a activar. Se
            te pedirá repetir el segundo factor.
          </p>
          <div class="acciones">
            <button uiBoton type="button" variante="destructivo" (click)="revocar(pc)">
              Sí, revocar
            </button>
            <button uiBoton type="button" data-no-revocar (click)="noRevocar()">No revocar</button>
          </div>
        </div>
      }

      <section aria-labelledby="portal-pcs">
        <h2 id="portal-pcs">PCs</h2>
        @if (sucursal()) {
          <app-portal-dialogo-alta-pc [sucursalId]="sucursal()" (hecho)="alCerrarCodigo($event)" />
          <ul class="totales" aria-label="Totales de PCs" data-totales>
            @for (t of totales(); track t.estado) {
              <li [attr.data-total]="t.estado">
                <strong>{{ t.cuantas }}</strong>
                <span>{{ t.texto }}</span>
              </li>
            }
          </ul>
          @if (altas().length > 0) {
            <h3 id="portal-por-crear">Por crear</h3>
            <ul class="lista" aria-labelledby="portal-por-crear">
              @for (o of altas(); track o.id) {
                <li class="fila" data-por-crear>
                  <span>{{ textoDelCuerpo(o.cuerpo, 'nombre') }}</span>
                  <span>{{ tipoDePc(textoDelCuerpo(o.cuerpo, 'tipo')) }}</span>
                  <span>Por crear: el código vence {{ fecha(o.venceEn) }}</span>
                </li>
              }
            </ul>
          }
        }
        @if (!sucursal()) {
          <p data-sin-sucursal>Elige una sucursal para ver sus PCs.</p>
        } @else if (cargandoPcs()) {
          <ui-esqueleto texto="Cargando las PCs" />
        } @else if (errorPcs(); as texto) {
          <ui-aviso tono="peligro" data-error-pcs>{{ texto }}</ui-aviso>
        } @else if (pcs().length === 0) {
          <p data-sin-pcs>La sucursal no tiene PCs registradas.</p>
        } @else {
          <div class="tabla">
            <table aria-labelledby="portal-pcs">
              <thead>
                <tr>
                  <th scope="col">Nombre</th>
                  <th scope="col">Tipo</th>
                  <th scope="col">Estado</th>
                  <th scope="col">Caja</th>
                  <th scope="col">Activación</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (pc of pcs(); track pc.id) {
                  <tr data-pc>
                    <th scope="row">{{ pc.nombre }}</th>
                    <td>{{ pc.tipo }}</td>
                    <td>
                      <ui-insignia [tono]="tonoDePc(pc.estado)" [texto]="estadoDePc(pc.estado)" />
                    </td>
                    <td data-caja>{{ cajaDe(pc) }}</td>
                    <td>{{ pc.activadaEn ? fecha(pc.activadaEn) : 'Sin activar' }}</td>
                    <td>
                      <div class="acciones">
                        <button
                          uiBoton
                          type="button"
                          data-suspender
                          [attr.aria-label]="'Suspender la PC ' + pc.nombre"
                          [attr.aria-disabled]="enviando()"
                          (click)="suspender(pc)"
                        >
                          Suspender
                        </button>
                        <button
                          uiBoton
                          type="button"
                          variante="destructivo"
                          data-revocar
                          [attr.aria-label]="'Revocar la PC ' + pc.nombre"
                          [attr.aria-disabled]="enviando()"
                          (click)="pedirRevocar(pc, $event)"
                        >
                          Revocar
                        </button>
                        @if (pc.estado === 'pendiente') {
                          <button
                            uiBoton
                            type="button"
                            data-otro-codigo-pc
                            [attr.aria-label]="'Generar otro código para la PC ' + pc.nombre"
                            (click)="otroCodigo(pc.id, pc.nombre, $event)"
                          >
                            Generar otro código
                          </button>
                        } @else if (pc.estado === 'activa' || pc.estado === 'revocada') {
                          <button
                            uiBoton
                            type="button"
                            data-autorizar-de-nuevo-pc
                            [attr.aria-label]="'Autorizar de nuevo la PC ' + pc.nombre"
                            (click)="otroCodigo(pc.id, pc.nombre, $event)"
                          >
                            Autorizar de nuevo
                          </button>
                        }
                        <button
                          uiBoton
                          type="button"
                          data-historial-pc
                          [attr.aria-label]="'Historial de la PC ' + pc.nombre"
                          [attr.aria-expanded]="historialDe()?.id === pc.id"
                          (click)="verHistorial(pc)"
                        >
                          Historial
                        </button>
                      </div>
                      <app-portal-acciones-de-pc
                        [pc]="pc"
                        [cajas]="cajas()"
                        (hecho)="alHacer($event)"
                      />
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        @if (historialDe(); as h) {
          <app-portal-historial-pc
            [pcId]="h.id"
            [pcNombre]="h.nombre"
            (cerrado)="historialDe.set(null)"
          />
        }
      </section>

      <section aria-labelledby="portal-ordenes">
        <h2 id="portal-ordenes">Órdenes</h2>
        <div class="seleccion">
          <label for="portal-ordenes-estado">Estado</label>
          <select id="portal-ordenes-estado" (change)="elegirEstado($event)">
            <option value="" [selected]="!estado()">Todos los estados</option>
            @for (e of estados; track e[0]) {
              <option [value]="e[0]" [selected]="e[0] === estado()">{{ e[1] }}</option>
            }
          </select>
        </div>
        <div class="acciones">
          <button uiBoton type="button" data-actualizar (click)="actualizar()">Actualizar</button>
        </div>
        @if (cargandoOrdenes()) {
          <ui-esqueleto texto="Cargando las órdenes" />
        } @else if (errorOrdenes(); as texto) {
          <ui-aviso tono="peligro" data-error-ordenes>{{ texto }}</ui-aviso>
        } @else if (ordenes().length === 0) {
          <p data-sin-ordenes>No hay órdenes con ese filtro.</p>
        } @else {
          <div class="tabla">
            <table aria-labelledby="portal-ordenes">
              <thead>
                <tr>
                  <th scope="col">Tipo</th>
                  <th scope="col">Sucursal</th>
                  <th scope="col">Estado</th>
                  <th scope="col">Creada</th>
                  <th scope="col">Vence</th>
                  <th scope="col">Entregada</th>
                  <th scope="col">Detalle</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (o of ordenes(); track o.id) {
                  <tr data-orden>
                    <th scope="row">{{ tipoDeOrden(o.tipo) }}</th>
                    <td>{{ nombre(o.sucursalId) }}</td>
                    <td>{{ estadoDeOrden(o.estado) }}</td>
                    <td>{{ fecha(o.creadaEn) }}</td>
                    <td>{{ fecha(o.venceEn) }}</td>
                    <td>{{ o.entregadaEn ? fecha(o.entregadaEn) : 'Sin entregar' }}</td>
                    <td>{{ detalle(o.detalle) }}</td>
                    <td>
                      @if (otroCodigoDe(o); as dispositivoId) {
                        <button
                          uiBoton
                          type="button"
                          data-otro-codigo-orden
                          [attr.aria-label]="
                            'Generar otro código para la PC ' + textoDelCuerpo(o.cuerpo, 'nombre')
                          "
                          (click)="
                            otroCodigo(dispositivoId, textoDelCuerpo(o.cuerpo, 'nombre'), $event)
                          "
                        >
                          Generar otro código
                        </button>
                      }
                      <button
                        uiBoton
                        type="button"
                        data-cancelar
                        [attr.aria-label]="
                          'Cancelar la orden ' +
                          tipoDeOrden(o.tipo) +
                          ' creada ' +
                          fecha(o.creadaEn)
                        "
                        [attr.aria-disabled]="enviando()"
                        (click)="cancelar(o)"
                      >
                        Cancelar
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </section>
      <app-portal-dialogo-codigo-pc (cerrado)="alCerrarCodigo($event)" />
    </div>
  `,
})
export class PcsYOrdenesDelPortal {
  private readonly servicio = inject(PcsYOrdenesServicio);
  private readonly org = inject(OrganizacionServicio);
  private readonly administracion = inject(AdministracionDePcsServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly altaDePc = inject(AltaDePcServicio);
  private readonly dialogoCodigo = viewChild.required(DialogoCodigoPc);
  protected readonly textoDelCuerpo = textoDelCuerpo;
  protected readonly fecha = formatearFechaHora;
  protected readonly estados = Object.entries(ESTADOS_DE_ORDEN);

  private readonly listaDeSucursales = signal<readonly Sucursal[]>([]);
  protected readonly sucursales = computed(() =>
    [...this.listaDeSucursales()].sort((a, b) => a.nombre.localeCompare(b.nombre, 'es')),
  );
  protected readonly errorSucursales = signal<string | null>(null);
  protected readonly sucursal = signal('');
  protected readonly estado = signal('');

  protected readonly pcs = signal<readonly PcDelPortal[]>([]);
  /** Cajas de la sucursal; `null` si no se pudieron leer (la columna dice «Sin dato»). */
  protected readonly cajas = signal<readonly CajaDelPortal[] | null>(null);
  protected readonly cargandoPcs = signal(false);
  protected readonly errorPcs = signal<string | null>(null);
  protected readonly ordenes = signal<readonly OrdenDelPortal[]>([]);
  protected readonly cargandoOrdenes = signal(true);
  protected readonly errorOrdenes = signal<string | null>(null);

  /** `altaPc` pendientes de la sucursal (fila «por crear», IT-697). */
  protected readonly altas = signal<readonly OrdenDelPortal[]>([]);
  protected readonly totales = computed(() =>
    Object.entries(ESTADOS_DE_TOTALES).map(([estado, texto]) => ({
      estado,
      texto,
      cuantas: this.pcs().filter((p) => p.estado === estado).length,
    })),
  );

  protected readonly aviso = signal<{ tono: Tono; texto: string } | null>(null);
  protected readonly porRevocar = signal<PcDelPortal | null>(null);
  protected readonly enviando = signal(false);
  protected readonly historialDe = signal<PcDelPortal | null>(null);

  /** Solo la respuesta de la última lectura pedida se aplica. */
  private lecturaPcs = 0;
  private lecturaOrdenes = 0;
  private lecturaAltas = 0;
  private focoPrevio: HTMLElement | null = null;

  constructor() {
    void this.cargarSucursales();
    void this.cargarOrdenes();
  }

  protected nombre(id: string): string {
    return this.listaDeSucursales().find((s) => s.id === id)?.nombre ?? id;
  }

  protected estadoDePc(e: string): string {
    return ESTADOS_DE_PC[e] ?? e;
  }

  protected estadoDeOrden(e: string): string {
    return ESTADOS_DE_ORDEN[e] ?? e;
  }

  protected tonoDePc(e: string): TonoInsignia {
    return TONOS_DE_PC[e] ?? 'neutra';
  }

  /** Caja de la PC según `GET /cajas`, por `dispositivoId`. */
  protected cajaDe(pc: PcDelPortal): string {
    const cajas = this.cajas();
    if (cajas === null) return 'Sin dato';
    return cajas.find((c) => c.dispositivoId === pc.id)?.nombre ?? 'Sin caja';
  }

  protected tipoDeOrden(t: string): string {
    return t === TIPO_ORDEN_ALTA_PC ? TEXTO_ORDEN_ALTA_PC : (TIPOS_DE_ORDEN[t] ?? t);
  }

  protected tipoDePc(t: string): string {
    return TIPOS_DE_PC[t] ?? t;
  }

  /** Un rechazo de la sucursal llega como código en `detalle`: se dice con su mensaje. */
  protected detalle(d: string | null): string {
    return d === null ? 'Sin detalle' : (MENSAJES_ALTA_DE_PC[d] ?? d);
  }

  /** `altaPc` vencida con su PC: se ofrece «Generar otro código». */
  protected otroCodigoDe(o: OrdenDelPortal): string | null {
    return o.tipo === TIPO_ORDEN_ALTA_PC && o.estado === 'vencida'
      ? dispositivoDeLaOrden(o.cuerpo)
      : null;
  }

  /** PC pendiente o `altaPc` vencida. El código solo pasa por el diálogo del código. */
  protected async otroCodigo(dispositivoId: string, nombre: string, evento: Event): Promise<void> {
    if (this.enviando()) return;
    const foco = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    const pc: PcDelCodigo = { dispositivoId, nombre, sucursalId: this.sucursal() };
    this.enviando.set(true);
    this.aviso.set(null);
    const falla = await this.dialogoCodigo().generarOtro(pc, foco);
    this.enviando.set(false);
    if (falla) this.avisar(falla.tono, falla.texto);
  }

  /** Cerrado el código (o el alta): se avisa que queda pendiente y se relee. */
  protected async alCerrarCodigo(a: AvisoDeCodigoPc): Promise<void> {
    this.avisar(a.tono, a.texto);
    await Promise.all([this.cargarPcs(true), this.cargarOrdenes(true)]);
  }

  private async cargarAltas(sucursalId: string): Promise<void> {
    const lectura = ++this.lecturaAltas;
    if (!sucursalId) return this.altas.set([]);
    const r = await this.altaDePc.altasPendientes(sucursalId);
    if (lectura !== this.lecturaAltas) return;
    this.altas.set(r.ok ? r.valor : []);
  }

  private async cargarSucursales(): Promise<void> {
    const r = await this.org.sucursales();
    if (r.ok) {
      this.listaDeSucursales.set(r.valor);
      this.errorSucursales.set(null);
    } else this.errorSucursales.set(textoDeLista(r.error));
  }

  protected verHistorial(pc: PcDelPortal): void {
    this.historialDe.set(pc);
  }

  protected elegirSucursal(evento: Event): void {
    this.historialDe.set(null);
    this.sucursal.set((evento.target as HTMLSelectElement).value);
    this.aviso.set(null);
    void this.cargarPcs();
    void this.cargarOrdenes();
  }

  protected elegirEstado(evento: Event): void {
    this.estado.set((evento.target as HTMLSelectElement).value);
    void this.cargarOrdenes();
  }

  protected actualizar(): void {
    void this.cargarPcs();
    void this.cargarOrdenes();
  }

  /** `silencioso`: la relectura tras una acción no quita la tabla ni mueve el foco. */
  private async cargarPcs(silencioso = false): Promise<void> {
    const lectura = ++this.lecturaPcs;
    const sucursalId = this.sucursal();
    void this.cargarAltas(sucursalId);
    if (!sucursalId) {
      this.pcs.set([]);
      this.cajas.set(null);
      this.errorPcs.set(null);
      this.cargandoPcs.set(false);
      return;
    }
    if (!silencioso) this.cargandoPcs.set(true);
    const [r, c] = await Promise.all([
      this.servicio.pcs(sucursalId),
      this.administracion.cajas(sucursalId),
    ]);
    if (lectura !== this.lecturaPcs) return;
    this.cargandoPcs.set(false);
    this.cajas.set(c.ok ? c.valor : null);
    if (r.ok) {
      this.errorPcs.set(null);
      this.pcs.set(r.valor);
    } else {
      this.pcs.set([]);
      this.errorPcs.set(textoDeLista(r.error));
    }
  }

  private async cargarOrdenes(silencioso = false): Promise<void> {
    const lectura = ++this.lecturaOrdenes;
    if (!silencioso) this.cargandoOrdenes.set(true);
    const r = await this.servicio.ordenes({ sucursalId: this.sucursal(), estado: this.estado() });
    if (lectura !== this.lecturaOrdenes) return;
    this.cargandoOrdenes.set(false);
    if (r.ok) {
      this.errorOrdenes.set(null);
      this.ordenes.set(r.valor);
    } else {
      this.ordenes.set([]);
      this.errorOrdenes.set(textoDeLista(r.error));
    }
  }

  /** Suspender no pide confirmación ni segundo factor (§8.3): solo revocar. */
  protected async suspender(pc: PcDelPortal): Promise<void> {
    await this.ordenar(pc, 'suspender');
  }

  protected pedirRevocar(pc: PcDelPortal, evento: Event): void {
    if (this.enviando()) return;
    this.focoPrevio = evento.currentTarget instanceof HTMLElement ? evento.currentTarget : null;
    this.aviso.set(null);
    this.porRevocar.set(pc);
    setTimeout(() => this.enfocar('[data-no-revocar]'));
  }

  protected noRevocar(): void {
    this.porRevocar.set(null);
    const previo = this.focoPrevio;
    this.focoPrevio = null;
    if (previo?.isConnected) setTimeout(() => previo.focus());
  }

  /** Solo desde la confirmación en pantalla. El segundo factor lo pide el interceptor; cancelado, no se revocó. */
  protected async revocar(pc: PcDelPortal): Promise<void> {
    if (this.porRevocar()?.id !== pc.id) return;
    this.porRevocar.set(null);
    this.focoPrevio = null;
    await this.ordenar(pc, 'revocar');
  }

  private async ordenar(pc: PcDelPortal, accion: AccionSobrePc): Promise<void> {
    if (this.enviando()) return;
    this.enviando.set(true);
    this.aviso.set(null);
    const r = await this.servicio.ordenar(pc.id, accion);
    this.enviando.set(false);
    if (r.ok) {
      const verbo = accion === 'revocar' ? 'revocar' : 'suspender';
      this.avisar(
        'correcto',
        `Se ordenó ${verbo} la PC ${pc.nombre}. ${MENSAJE_ORDEN_PENDIENTE} La orden vence ${this.fecha(r.valor.venceEn)}.`,
      );
    } else if (accion === 'revocar' && r.error.codigo === CODIGO_SESION_CONFIRMAR) {
      this.avisar('peligro', MENSAJE_REVOCAR_PC_CANCELADO);
    } else {
      this.avisar('peligro', textoDeAccion(r.error));
    }
    await Promise.all([this.cargarPcs(true), this.cargarOrdenes(true)]);
  }

  /** Renombrar, reactivar o asignar caja: el aviso recibe el foco y se relee todo. */
  protected async alHacer(r: ResultadoDeAccionDePc): Promise<void> {
    this.avisar(r.tono, r.texto);
    await Promise.all([this.cargarPcs(true), this.cargarOrdenes(true)]);
  }

  protected async cancelar(o: OrdenDelPortal): Promise<void> {
    if (this.enviando()) return;
    this.enviando.set(true);
    this.aviso.set(null);
    const r = await this.servicio.cancelar(o.id);
    this.enviando.set(false);
    if (r.ok) this.avisar('correcto', `Se canceló la orden ${this.tipoDeOrden(o.tipo)}.`);
    else this.avisar('peligro', textoDeAccion(r.error));
    await this.cargarOrdenes(true);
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
