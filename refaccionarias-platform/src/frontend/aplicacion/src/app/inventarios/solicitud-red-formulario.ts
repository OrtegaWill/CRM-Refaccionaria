import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { esMayor } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, SolicitudRed } from '@nucleo/inventarios';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { AlmacenesDeInv } from './almacenes.servicio';
import { capturaDeLaSesion, guardarCierreDelPanel } from './captura-sesion';
import { aCantidad, cantidad, errorDeCantidad } from './comun-inv';
import { ConceptosDeInv } from './conceptos.servicio';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';
import { SelectorSucursalRed } from './solicitud-red-sucursales';

interface LineaEnCaptura {
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly texto: string;
}

type ResultadoDeAlta = Awaited<ReturnType<InventariosServicio['solicitarEnRed']>>;

/**
 * Alta de una solicitud a otra sucursal (SPEC-INV-003 §5.1, US-INV-020; IT-455): sucursal a la que se pide, almacén propio
 * que recibirá, motivo y productos con cantidad. No mueve existencias. El identificador del documento lo genera la
 * terminal y se conserva en los reintentos; sin respuesta, el envío queda congelado y se repite igual, con la misma clave.
 */
@Component({
  selector: 'app-solicitud-red-formulario',
  imports: [Aviso, Boton, Campo, SelectorAlmacen, SelectorConcepto, SelectorSucursalRed],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="solicitar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (!puedeBuscarConceptos()) {
        <ui-aviso tono="advertencia" data-sin-catalogo>
          Para elegir productos necesita el permiso de consultar el catálogo.
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la solicitud quedó registrada. Reintente: se vuelve a enviar exactamente lo
          mismo.
          <button
            uiBoton
            type="button"
            data-reintentar
            [disabled]="ocupado()"
            (click)="reintentar()"
          >
            Reintentar
          </button>
        </ui-aviso>
      }
      <app-selector-sucursal-red
        etiqueta="Pedir a la sucursal"
        [error]="errorSucursal()"
        [(valor)]="sucursal"
      />
      <app-selector-almacen
        etiqueta="Almacén que recibirá"
        [error]="errorAlmacen()"
        [(valor)]="almacen"
      />
      <ui-campo etiqueta="Motivo (opcional)" [(valor)]="motivo" />

      <section class="seccion" aria-labelledby="titulo-lineas-solicitud-red">
        <h3 id="titulo-lineas-solicitud-red">Productos</h3>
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
          [disabled]="bloqueada() || agregando()"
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
            [disabled]="bloqueada() || agregando()"
            (click)="descartarProducto()"
          >
            Quitar el producto elegido
          </button>
        }
        @if (lineas().length) {
          <table class="tabla-simple" aria-label="Productos de la solicitud" data-lineas>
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
                      [disabled]="bloqueada()"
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

      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar(false)">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-solicitar
          [disabled]="bloqueada() || agregando()"
        >
          Enviar solicitud
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SolicitudRedFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly almacenes = inject(AlmacenesDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<SolicitudRed | false>>(RefSuperposicion);
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  /** Identificador del documento: el mismo en todos los reintentos de esta captura. */
  private readonly solicitudId = uuidV7();
  private readonly congelado = new EnvioCongelado<string, ResultadoDeAlta>();
  protected readonly porConfirmar = this.congelado.porConfirmar;
  protected readonly ocupado = signal(false);
  protected readonly bloqueada = computed(() => this.ocupado() || this.porConfirmar());
  protected readonly error = signal<ErrorDeApi | null>(null);

  protected readonly sucursal = signal<string | null>(null);
  protected readonly almacen = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly errorSucursal = signal<string | null>(null);
  protected readonly errorAlmacen = signal<string | null>(null);
  protected readonly errorLinea = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly agregando = signal(false);
  protected cant = cantidad;

  constructor() {
    void this.almacenes.asegurar();
    const hay = () => this.lineas().length > 0 || this.porConfirmar();
    capturaDeLaSesion(hay, () => {
      this.lineas.set([]);
      this.congelado.descartar();
    });
    guardarCierreDelPanel(this.ref, hay);
  }

  protected async agregarLinea(): Promise<void> {
    if (this.agregando() || this.bloqueada()) return;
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
      this.errorLineas.set('Un producto aparece dos veces en la solicitud.');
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

  /** Enter en un campo nunca envía el formulario: se envía solo por su botón. */
  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  protected enterEnLinea(evento: Event): void {
    evento.preventDefault();
    void this.agregarLinea();
  }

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
    if (this.bloqueada() || this.agregando()) return;
    this.error.set(null);
    const sucursal = this.sucursal();
    const almacen = this.almacen();
    this.errorSucursal.set(sucursal ? null : 'Elija la sucursal a la que se pide.');
    this.errorAlmacen.set(almacen ? null : 'Elija el almacén que recibirá.');
    this.errorLineas.set(this.lineas().length ? null : 'Agregue al menos un producto.');
    if (this.concepto() !== null)
      this.errorLineas.set(
        'Hay un producto elegido sin agregar: agréguelo o quítelo antes de enviar.',
      );
    if (!sucursal || !almacen || this.lineas().length === 0 || this.concepto() !== null) return;
    const motivo = this.motivo().trim();
    const cuerpo = {
      solicitudId: this.solicitudId,
      sucursalOrigenId: sucursal,
      almacenDestinoId: almacen,
      ...(motivo ? { motivo } : {}),
      lineas: this.lineas().map((l) => ({ conceptoId: l.conceptoId, cantidad: l.cantidad })),
    };
    this.ocupado.set(true);
    await this.alResolver(
      await this.congelado.enviar('Solicitud enviada', (k) => this.api.solicitarEnRed(cuerpo, k)),
    );
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.reintentar());
  }

  private async alResolver(e: EnvioResuelto<string, ResultadoDeAlta> | null): Promise<void> {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar' || this.ref.cerrada) return;
    const r = e.resultado;
    if (r.ok) {
      this.notificaciones.mostrar(`Solicitud ${r.valor.folio} enviada`);
      this.ref.cerrar(r.valor);
      return;
    }
    if (r.error.codigo === 'inv.traspaso.ya_registrado') {
      this.notificaciones.mostrar(
        'Esa solicitud ya estaba registrada y no se duplicó. Revísela en la lista.',
      );
      this.ref.cerrar(false);
      return;
    }
    this.error.set(r.error);
  }
}
