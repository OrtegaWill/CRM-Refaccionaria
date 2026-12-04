import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, ResultadoApi, Traspaso } from '@nucleo/inventarios';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { AlmacenesDeInv } from './almacenes.servicio';
import { esMayor } from '@nucleo/comun/decimal';
import { aCantidad, cantidad, errorDeCantidad } from './comun-inv';
import { ConceptosDeInv } from './conceptos.servicio';
import { guardarCierreDeSolicitud } from './ajuste-formulario-envio';
import { capturaDeLaSesion } from './captura-sesion';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

interface LineaEnCaptura {
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly texto: string;
}

/**
 * Solicitud de un traspaso entre almacenes de la sucursal (IT-030; SPEC-INV-002 §5.1, FR-INV-013). Nace `solicitado` y no
 * mueve nada: autorizar tampoco reserva (DEC-122, punto 7); la disponibilidad se valida al enviar. Origen y destino son
 * distintos y un producto aparece una sola vez. El traspaso entre sucursales no existe en E1. Con menos de dos almacenes
 * activos no hay a dónde traspasar y la pantalla lo dice (DEC-127, punto 3).
 */
@Component({
  selector: 'app-traspaso-formulario',
  imports: [Aviso, Boton, Campo, SelectorAlmacen, SelectorConcepto],
  template: `
    <form class="formulario" novalidate (submit)="solicitar($event)">
      @if (pocosAlmacenes()) {
        <ui-aviso tono="advertencia" data-pocos-almacenes>
          Para traspasar se necesitan al menos dos almacenes activos en la sucursal.
        </ui-aviso>
      }
      @if (!puedeBuscarConceptos()) {
        <ui-aviso tono="advertencia" data-sin-catalogo>
          Para elegir productos necesitas el permiso de consultar el catálogo.
        </ui-aviso>
      }
      @if (porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          No sabemos si la solicitud quedó registrada. Reintenta: se vuelve a enviar exactamente lo
          mismo. No la captures otra vez.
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
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <app-selector-almacen
        etiqueta="Almacén de origen"
        [error]="errorOrigen()"
        [(valor)]="origen"
      />
      <app-selector-almacen
        etiqueta="Almacén de destino"
        [excepto]="origen()"
        [error]="errorDestino()"
        [(valor)]="destino"
      />
      <ui-campo etiqueta="Motivo (opcional)" [(valor)]="motivo" />

      <section class="seccion" aria-labelledby="titulo-lineas-traspaso">
        <h3 id="titulo-lineas-traspaso">Productos</h3>
        @if (puedeBuscarConceptos()) {
          <app-selector-concepto etiqueta="Producto" [(valor)]="concepto" />
        }
        <ui-campo etiqueta="Cantidad" [(valor)]="cantidadTexto" [error]="errorLinea()" />
        <button
          uiBoton
          type="button"
          data-agregar-linea
          [disabled]="ocupado() || porConfirmar()"
          (click)="agregarLinea()"
        >
          Agregar producto
        </button>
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
                      [disabled]="ocupado() || porConfirmar()"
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
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado() || porConfirmar()">
          Solicitar traspaso
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TraspasoFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly almacenes = inject(AlmacenesDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<Traspaso | false>>(RefSuperposicion);
  /** Sin respuesta, la solicitud queda congelada: otra clave la registraría dos veces (IT-162, H2; L27). */
  private readonly congelado = new EnvioCongelado<null, ResultadoApi<Traspaso>>();
  protected readonly porConfirmar = this.congelado.porConfirmar;

  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  protected readonly pocosAlmacenes = computed(
    () => this.almacenes.cargando() === false && this.almacenes.activos().length < 2,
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
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected cant = cantidad;

  constructor() {
    void this.almacenes.asegurar();
    capturaDeLaSesion(
      () => this.lineas().length > 0 || this.porConfirmar(),
      () => {
        this.lineas.set([]);
        this.congelado.descartar();
      },
    );
    guardarCierreDeSolicitud(this.ref, {
      enviando: () => this.ocupado(),
      porConfirmar: () => this.porConfirmar(),
      hayCaptura: () => this.lineas().length > 0,
    });
  }

  protected async agregarLinea(): Promise<void> {
    this.errorLinea.set(null);
    this.errorLineas.set(null);
    const id = this.concepto();
    const n = aCantidad(this.cantidadTexto());
    if (!id) this.errorLineas.set('Elige el producto.');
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
    const texto = await this.conceptos.etiqueta(id);
    this.lineas.update((l) => [...l, { conceptoId: id, cantidad: n, texto }]);
    this.concepto.set(null);
    this.cantidadTexto.set('');
  }

  protected quitar(id: string): void {
    this.lineas.update((l) => l.filter((x) => x.conceptoId !== id));
  }

  protected async solicitar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.porConfirmar()) return;
    this.error.set(null);
    const origen = this.origen();
    const destino = this.destino();
    this.errorOrigen.set(origen ? null : 'Elige el almacén de origen.');
    this.errorDestino.set(
      !destino
        ? 'Elige el almacén de destino.'
        : destino === origen
          ? 'El origen y el destino deben ser distintos.'
          : null,
    );
    this.errorLineas.set(this.lineas().length ? null : 'Agrega al menos un producto.');
    if (!origen || !destino || this.errorDestino() || this.lineas().length === 0) return;
    const motivo = this.motivo().trim();
    const cuerpo = {
      almacenOrigenId: origen,
      almacenDestinoId: destino,
      ...(motivo ? { motivo } : {}),
      lineas: this.lineas().map((l) => ({ conceptoId: l.conceptoId, cantidad: l.cantidad })),
    };
    this.ocupado.set(true);
    this.resolver(await this.congelado.enviar(null, (k) => this.api.solicitarTraspaso(cuerpo, k)));
  }

  /** Repite exactamente la solicitud de la que no se sabe si quedó registrada (misma clave y mismo cuerpo). */
  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(e: EnvioResuelto<null, ResultadoApi<Traspaso>> | null): void {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(`Traspaso ${r.valor.folio} solicitado`);
    this.ref.cerrar(r.valor);
  }
}
