import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Ajuste, ClaseDeAjuste, LineaDeAjusteNueva } from '@nucleo/inventarios';
import { Aviso, Boton, Campo, RefSuperposicion } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { esMayor } from '@nucleo/comun/decimal';
import { aCantidad, aCosto, cantidad, costoUnitario, errorDeCantidad } from './comun-inv';
import { ConceptosDeInv } from './conceptos.servicio';
import { MENSAJE_SIN_MOTIVOS, MotivosDeInv } from './motivos.servicio';
import { AvisosDeSolicitud, SolicitudSinRespuesta } from './ajuste-formulario-envio';
import { capturaDeLaSesion } from './captura-sesion';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

interface LineaEnCaptura extends LineaDeAjusteNueva {
  readonly texto: string;
}

const CLASES: OpcionSelector<ClaseDeAjuste>[] = [
  { valor: 'ajuste', etiqueta: 'Ajuste (entrada o salida)' },
  { valor: 'merma', etiqueta: 'Merma (solo salida)' },
];

/**
 * Solicitud de un ajuste o merma (IT-030; SPEC-INV-002 §5.1, FR-INV-010; BR-INV-005). Nace `solicitado`: no mueve nada
 * hasta que otra persona lo autorice, y entonces genera un movimiento nuevo por línea. Lleva un motivo del catálogo
 * (BR-INV-003, valores del negocio: sin motivos configurados no deja guardar). Una merma solo admite salidas. El costo de
 * una entrada es opcional (por omisión, el costo promedio vigente) y solo se pide y se manda con `cat.costo.consultar`.
 * Los productos se eligen del catálogo, por lo que hace falta `cat.producto.consultar`.
 */
@Component({
  selector: 'app-ajuste-formulario',
  imports: [AvisosDeSolicitud, Aviso, Boton, Campo, Selector, SelectorAlmacen, SelectorConcepto],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="solicitar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (motivos.sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
      }
      @if (motivos.error(); as e) {
        <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
      }
      @if (!puedeBuscarConceptos()) {
        <ui-aviso tono="advertencia" data-sin-catalogo>
          Para elegir productos necesita el permiso de consultar el catálogo.
        </ui-aviso>
      }
      <app-avisos-de-solicitud [solicitud]="solicitud" />
      <ui-selector etiqueta="Clase" [opciones]="clases" [(valor)]="clase" />
      <app-selector-almacen etiqueta="Almacén" [error]="errorAlmacen()" [(valor)]="almacen" />
      <ui-selector
        etiqueta="Motivo"
        marcador="Elija un motivo"
        [opciones]="motivos.opciones()"
        [error]="errorMotivo()"
        [(valor)]="motivoId"
      />
      <ui-campo etiqueta="Observaciones" [(valor)]="observaciones" />

      <section class="seccion" aria-labelledby="titulo-lineas-ajuste">
        <h3 id="titulo-lineas-ajuste">Líneas</h3>
        @if (puedeBuscarConceptos()) {
          <app-selector-concepto etiqueta="Producto" [(valor)]="concepto" />
        }
        @if (clase() === 'ajuste') {
          <ui-selector etiqueta="Sentido" [opciones]="sentidos" [(valor)]="sentido" />
        }
        <ui-campo
          etiqueta="Cantidad"
          (keydown.enter)="enterEnLinea($event)"
          [(valor)]="cantidadTexto"
          [error]="errorLinea()"
        />
        @if (puedeCosto() && clase() === 'ajuste' && sentido() === 1) {
          <ui-campo
            etiqueta="Costo unitario (opcional)"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="costoTexto"
          />
        }
        <button
          uiBoton
          type="button"
          data-agregar-linea
          [disabled]="solicitud.op.fase() !== 'libre'"
          [attr.aria-busy]="agregando()"
          (click)="agregarLinea()"
        >
          Agregar línea
        </button>
        @if (concepto() !== null) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-descartar-producto
            [disabled]="solicitud.op.fase() !== 'libre' || agregando()"
            (click)="descartarProducto()"
          >
            Quitar el producto elegido
          </button>
        }
        @if (lineas().length) {
          <table class="tabla-simple" aria-label="Líneas del ajuste" data-lineas>
            <thead>
              <tr>
                <th scope="col">Producto</th>
                <th scope="col">Sentido</th>
                <th scope="col" class="cifra">Cantidad</th>
                @if (puedeCosto()) {
                  <th scope="col" class="cifra">Costo unitario</th>
                }
                <th scope="col">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (l of lineas(); track $index) {
                <tr data-linea>
                  <td>{{ l.texto }}</td>
                  <td>{{ l.sentido === 1 ? 'Entrada' : 'Salida' }}</td>
                  <td class="cifra">{{ cant(l.cantidad) }}</td>
                  @if (puedeCosto()) {
                    <td class="cifra">
                      {{ l.costoUnitario === undefined ? '' : costo(l.costoUnitario) }}
                    </td>
                  }
                  <td>
                    <button
                      uiBoton
                      type="button"
                      variante="fantasma"
                      [attr.aria-label]="'Quitar ' + l.texto"
                      [disabled]="solicitud.op.fase() !== 'libre'"
                      (click)="quitar($index)"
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
          [disabled]="solicitud.bloqueada() || motivos.sinMotivos() || agregando()"
        >
          Solicitar ajuste
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AjusteFormulario {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  protected readonly motivos = inject(MotivosDeInv);
  protected readonly ref = inject<RefSuperposicion<Ajuste | false>>(RefSuperposicion);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly clases = CLASES;
  protected readonly sentidos: OpcionSelector<1 | -1>[] = [
    { valor: 1, etiqueta: 'Entrada' },
    { valor: -1, etiqueta: 'Salida' },
  ];
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultarConceptos),
  );
  /** El costo se pide y se manda solo con este permiso. */
  protected readonly puedeCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );

  protected readonly clase = signal<ClaseDeAjuste | null>('ajuste');
  protected readonly almacen = signal<string | null>(null);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly sentido = signal<1 | -1 | null>(-1);
  protected readonly cantidadTexto = signal('');
  protected readonly costoTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly errorAlmacen = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly errorLinea = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  /** Se está agregando una línea: hasta que entre no se agrega otra ni se solicita sin ella. */
  protected readonly agregando = signal(false);
  /** Sin respuesta, la solicitud queda congelada y se consulta por su identificador (IT-174, H2; L27). */
  protected readonly solicitud = new SolicitudSinRespuesta<Ajuste>(
    'ajuste',
    (id) => this.api.obtenerAjuste(id),
    this.ref,
  );
  protected cant = cantidad;
  protected costo = costoUnitario;

  constructor() {
    void this.motivos.asegurar();
    capturaDeLaSesion(
      () => this.lineas().length > 0 || this.solicitud.op.hayEnvio,
      () => {
        this.lineas.set([]);
        this.solicitud.limpiar();
      },
    );
    this.solicitud.guardarCierre(() => this.lineas().length > 0);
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
    // Una merma solo admite salidas.
    const sentido = this.clase() === 'merma' ? -1 : this.sentido();
    if (sentido === null) return;
    let costo: number | undefined;
    if (sentido === 1 && this.puedeCosto() && this.costoTexto().trim()) {
      const c = aCosto(this.costoTexto());
      if (c === null) {
        this.errorLinea.set(
          errorDeCantidad(
            this.costoTexto(),
            'El costo debe ser un número con hasta cuatro decimales.',
          ),
        );
        return;
      }
      costo = c;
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
    this.lineas.update((l) => [
      ...l,
      {
        conceptoId: id,
        sentido,
        cantidad: n,
        ...(costo !== undefined ? { costoUnitario: costo } : {}),
        texto,
      },
    ]);
    this.concepto.set(null);
    this.cantidadTexto.set('');
    this.costoTexto.set('');
  }

  /** Enter en un campo nunca envía el formulario: registrar o solicitar es solo por su botón (IT-330, K1). */
  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  /** Enter en un campo de la línea en captura la agrega: es lo que se está escribiendo. */
  protected enterEnLinea(evento: Event): void {
    evento.preventDefault();
    if (this.solicitud.op.fase() !== 'libre') return;
    void this.agregarLinea();
  }

  /** Quita el producto elegido que no se va a agregar. */
  protected descartarProducto(): void {
    this.concepto.set(null);
    this.cantidadTexto.set('');
    this.costoTexto.set('');
    this.errorLineas.set(null);
    this.errorLinea.set(null);
  }

  protected quitar(i: number): void {
    this.lineas.update((l) => l.filter((_, j) => j !== i));
  }

  protected async solicitar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.solicitud.bloqueada() || this.agregando()) return;
    this.solicitud.error.set(null);
    const clase = this.clase();
    const almacenId = this.almacen();
    const motivoId = this.motivoId();
    this.errorAlmacen.set(almacenId ? null : 'Elija el almacén.');
    this.errorMotivo.set(motivoId ? null : 'Elija un motivo.');
    this.errorLineas.set(this.lineas().length ? null : 'Agregue al menos una línea.');
    const sinAgregar = this.concepto() !== null;
    if (sinAgregar)
      this.errorLineas.set(
        'Hay un producto elegido sin agregar: agréguelo o quítelo antes de solicitar.',
      );
    if (!clase || !almacenId || !motivoId || this.lineas().length === 0 || sinAgregar) return;
    const obs = this.observaciones().trim();
    const cuerpo = {
      ajusteId: this.solicitud.id,
      clase,
      almacenId,
      motivoId,
      ...(obs ? { observaciones: obs } : {}),
      lineas: this.lineas().map(({ conceptoId, sentido, cantidad, costoUnitario }) => ({
        conceptoId,
        sentido,
        cantidad,
        ...(costoUnitario !== undefined && this.puedeCosto() ? { costoUnitario } : {}),
      })),
    };
    await this.solicitud.enviar((k) => this.api.solicitarAjuste(cuerpo, k));
  }
}
