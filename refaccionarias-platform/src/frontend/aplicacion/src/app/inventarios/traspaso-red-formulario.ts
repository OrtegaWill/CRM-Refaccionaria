import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { DATOS_SUPERPOSICION } from '@ui';
import { InventariosServicio } from '@nucleo/inventarios';
import type { SolicitudRed, Traspaso } from '@nucleo/inventarios';
import { Aviso, Boton, Campo, RefSuperposicion } from '@ui';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { AlmacenesDeInv } from './almacenes.servicio';
import { esMayor } from '@nucleo/comun/decimal';
import { aCantidad, cantidad, errorDeCantidad } from './comun-inv';
import { ConceptosDeInv } from './conceptos.servicio';
import { AvisosDeSolicitud, SolicitudSinRespuesta } from './ajuste-formulario-envio';
import { capturaDeLaSesion } from './captura-sesion';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';
import { SelectorSucursalRed, SucursalesDeRed } from './solicitud-red-sucursales';

interface LineaEnCaptura {
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly texto: string;
}

/**
 * Traspaso a otra sucursal (SPEC-INV-003 §5.1, US-INV-020; IT-456): se crea desde cero (almacén de origen, sucursal de
 * destino y productos) o **desde una solicitud recibida**, cuyas líneas copia el servidor (no se envían `lineas`). Nace
 * `solicitado` y no mueve nada: autorizar tampoco aparta; la salida ocurre al enviar. El identificador del documento lo
 * genera la terminal y el envío sin respuesta queda congelado (IT-174, L27).
 */
@Component({
  selector: 'app-traspaso-red-formulario',
  imports: [
    AvisosDeSolicitud,
    Aviso,
    Boton,
    Campo,
    SelectorAlmacen,
    SelectorConcepto,
    SelectorSucursalRed,
  ],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="solicitar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (solicitud(); as sol) {
        <ui-aviso tono="informacion" data-desde-solicitud>
          Traspaso para la solicitud {{ sol.folio }}: los productos y cantidades son los que se
          pidieron.
        </ui-aviso>
      } @else if (!puedeBuscarConceptos()) {
        <ui-aviso tono="advertencia" data-sin-catalogo>
          Para elegir productos necesita el permiso de consultar el catálogo.
        </ui-aviso>
      }
      <app-avisos-de-solicitud [solicitud]="envio" />
      <app-selector-almacen
        etiqueta="Almacén de origen"
        [error]="errorOrigen()"
        [(valor)]="origen"
      />
      @if (solicitud(); as sol) {
        <p data-destino-solicitud>
          Sucursal de destino: {{ sucursales.nombre(sol.sucursalDestinoId) }}
        </p>
      } @else {
        <app-selector-sucursal-red
          etiqueta="Sucursal de destino"
          [error]="errorDestino()"
          [(valor)]="destino"
        />
      }
      <ui-campo etiqueta="Motivo (opcional)" [(valor)]="motivo" />

      @if (solicitud(); as sol) {
        <table class="tabla-simple" aria-label="Productos de la solicitud" data-lineas-solicitud>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Cantidad</th>
            </tr>
          </thead>
          <tbody>
            @for (l of sol.lineas; track l.conceptoId) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <section class="seccion" aria-labelledby="titulo-lineas-traspaso-red">
          <h3 id="titulo-lineas-traspaso-red">Productos</h3>
          @if (puedeBuscarConceptos()) {
            <app-selector-concepto etiqueta="Producto" [(valor)]="concepto" />
          }
          <ui-campo
            etiqueta="Cantidad"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="cantidadTexto"
            [error]="errorLinea()"
          />
          <button
            uiBoton
            type="button"
            data-agregar-linea
            [disabled]="envio.op.fase() !== 'libre'"
            [attr.aria-busy]="agregando()"
            (click)="agregarLinea()"
          >
            Agregar producto
          </button>
          @if (concepto() !== null) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-descartar-producto
              [disabled]="envio.op.fase() !== 'libre' || agregando()"
              (click)="descartarProducto()"
            >
              Quitar el producto elegido
            </button>
          }
          @if (lineas().length) {
            <table class="tabla-simple" aria-label="Productos del traspaso" data-lineas>
              <thead>
                <tr>
                  <th scope="col">Producto</th>
                  <th scope="col" class="cifra">Cantidad</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (l of lineas(); track l.conceptoId) {
                  <tr data-linea>
                    <td>{{ l.texto }}</td>
                    <td class="cifra">{{ cant(l.cantidad) }}</td>
                    <td>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="'Quitar ' + l.texto"
                        [disabled]="envio.op.fase() !== 'libre'"
                        (click)="quitar(l.conceptoId)"
                      >
                        Quitar
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }
          @if (errorLineas()) {
            <p class="ayuda" role="alert" data-error-lineas>{{ errorLineas() }}</p>
          }
        </section>
      }

      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar(false)">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          [disabled]="envio.bloqueada() || agregando()"
        >
          Solicitar traspaso
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TraspasoRedFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly almacenes = inject(AlmacenesDeInv);
  protected readonly ref = inject<RefSuperposicion<Traspaso | false>>(RefSuperposicion);
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  protected readonly sucursales = inject(SucursalesDeRed);
  /** La solicitud recibida que se atiende, si hay. */
  protected readonly solicitud = signal(
    (inject(DATOS_SUPERPOSICION, { optional: true }) as { solicitud?: SolicitudRed } | null)
      ?.solicitud ?? null,
  );
  protected readonly origen = signal<string | null>(null);
  protected readonly destino = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly errorOrigen = signal<string | null>(null);
  protected readonly errorDestino = signal<string | null>(null);
  protected readonly errorLinea = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  /** Se está agregando una línea: hasta que entre no se agrega otra ni se solicita sin ella. */
  protected readonly agregando = signal(false);
  /** Sin respuesta, la solicitud queda congelada y se consulta por su identificador (IT-174, H2; L27). */
  protected readonly envio = new SolicitudSinRespuesta<Traspaso>(
    'traspaso',
    (id) => this.api.obtenerTraspaso(id),
    this.ref,
  );
  protected cant = cantidad;

  constructor() {
    void this.almacenes.asegurar();
    capturaDeLaSesion(
      () => this.lineas().length > 0 || this.envio.op.hayEnvio,
      () => {
        this.lineas.set([]);
        this.envio.limpiar();
      },
    );
    this.envio.guardarCierre(() => this.lineas().length > 0);
  }

  protected async agregarLinea(): Promise<void> {
    if (this.agregando()) return;
    this.errorLinea.set(null);
    this.errorLineas.set(null);
    const id = this.concepto();
    const n = aCantidad(this.cantidadTexto());
    if (!id) this.errorLineas.set('Elija el producto.');
    if (n === null || !esMayor(n, 0)) {
      this.errorLinea.set(
        errorDeCantidad(this.cantidadTexto(), 'La cantidad debe ser mayor que cero.'),
      );
      return;
    }
    if (!id) return;
    if (this.lineas().some((l) => l.conceptoId === id)) {
      this.errorLineas.set('Un producto aparece dos veces en el traspaso.');
      return;
    }
    this.agregando.set(true);
    let texto: string;
    try {
      texto = await this.conceptos.etiqueta(id);
    } catch {
      this.errorLinea.set('No se pudo agregar el producto. Inténtelo de nuevo.');
      return;
    } finally {
      this.agregando.set(false);
    }
    this.lineas.update((l) => [...l, { conceptoId: id, cantidad: n, texto }]);
    this.concepto.set(null);
    this.cantidadTexto.set('');
  }

  /** Enter en un campo nunca envía el formulario: registrar o solicitar es solo por su botón (IT-330, K1). */
  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  /** Enter en un campo de la línea en captura la agrega: es lo que se está escribiendo. */
  protected enterEnLinea(evento: Event): void {
    evento.preventDefault();
    if (this.envio.op.fase() !== 'libre') return;
    void this.agregarLinea();
  }

  /** Quita el producto elegido que no se va a agregar. */
  protected descartarProducto(): void {
    this.concepto.set(null);
    this.cantidadTexto.set('');
    this.errorLineas.set(null);
    this.errorLinea.set(null);
  }

  protected quitar(id: string): void {
    this.lineas.update((l) => l.filter((x) => x.conceptoId !== id));
  }

  protected async solicitar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.envio.bloqueada() || this.agregando()) return;
    this.envio.error.set(null);
    const sol = this.solicitud();
    const origen = this.origen();
    const destino = this.destino();
    this.errorOrigen.set(origen ? null : 'Elija el almacén de origen.');
    this.errorDestino.set(sol || destino ? null : 'Elija la sucursal de destino.');
    const sinAgregar = !sol && this.concepto() !== null;
    this.errorLineas.set(sol || this.lineas().length ? null : 'Agregue al menos un producto.');
    if (sinAgregar)
      this.errorLineas.set(
        'Hay un producto elegido sin agregar: agréguelo o quítelo antes de solicitar.',
      );
    if (!origen || (!sol && !destino) || (!sol && this.lineas().length === 0) || sinAgregar) return;
    const motivo = this.motivo().trim();
    const comun = {
      traspasoId: this.envio.id,
      almacenOrigenId: origen,
      ...(motivo ? { motivo } : {}),
    };
    // Desde una solicitud no se envían `lineas` ni destino: salen de ella (IT-456).
    const cuerpo = sol
      ? { ...comun, solicitudId: sol.id }
      : {
          ...comun,
          sucursalDestinoId: destino as string,
          lineas: this.lineas().map((l) => ({ conceptoId: l.conceptoId, cantidad: l.cantidad })),
        };
    await this.envio.enviar((k) => this.api.solicitarTraspaso(cuerpo, k));
  }
}
