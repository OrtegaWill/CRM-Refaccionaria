import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { InventariosServicio } from '@nucleo/inventarios';
import type {
  Ajuste,
  ClaseDeAjuste,
  ErrorDeApi,
  LineaDeAjusteNueva,
  ResultadoApi,
} from '@nucleo/inventarios';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { esMayor } from '@nucleo/comun/decimal';
import { aCantidad, aCosto, cantidad, costoUnitario, errorDeCantidad } from './comun-inv';
import { ConceptosDeInv } from './conceptos.servicio';
import { MENSAJE_SIN_MOTIVOS, MotivosDeInv } from './motivos.servicio';
import { guardarCierreDeSolicitud } from './ajuste-formulario-envio';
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
  imports: [Aviso, Boton, Campo, Selector, SelectorAlmacen, SelectorConcepto],
  template: `
    <form class="formulario" novalidate (submit)="solicitar($event)">
      @if (motivos.sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
      }
      @if (motivos.error(); as e) {
        <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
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
      <ui-selector etiqueta="Clase" [opciones]="clases" [(valor)]="clase" />
      <app-selector-almacen etiqueta="Almacén" [error]="errorAlmacen()" [(valor)]="almacen" />
      <ui-selector
        etiqueta="Motivo"
        marcador="Elige un motivo"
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
        <ui-campo etiqueta="Cantidad" [(valor)]="cantidadTexto" [error]="errorLinea()" />
        @if (puedeCosto() && clase() === 'ajuste' && sentido() === 1) {
          <ui-campo etiqueta="Costo unitario (opcional)" [(valor)]="costoTexto" />
        }
        <button
          uiBoton
          type="button"
          data-agregar-linea
          [disabled]="ocupado() || porConfirmar()"
          (click)="agregarLinea()"
        >
          Agregar línea
        </button>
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
                      [disabled]="ocupado() || porConfirmar()"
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
          [disabled]="ocupado() || porConfirmar() || motivos.sinMotivos()"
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
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly motivos = inject(MotivosDeInv);
  protected readonly ref = inject<RefSuperposicion<Ajuste | false>>(RefSuperposicion);
  /** Sin respuesta, la solicitud queda congelada: otra clave la registraría dos veces (IT-162, H2; L27). */
  private readonly congelado = new EnvioCongelado<null, ResultadoApi<Ajuste>>();
  protected readonly porConfirmar = this.congelado.porConfirmar;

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
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected cant = cantidad;
  protected costo = costoUnitario;

  constructor() {
    void this.motivos.asegurar();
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
    const texto = await this.conceptos.etiqueta(id);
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

  protected quitar(i: number): void {
    this.lineas.update((l) => l.filter((_, j) => j !== i));
  }

  protected async solicitar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.porConfirmar()) return;
    this.error.set(null);
    const clase = this.clase();
    const almacenId = this.almacen();
    const motivoId = this.motivoId();
    this.errorAlmacen.set(almacenId ? null : 'Elige el almacén.');
    this.errorMotivo.set(motivoId ? null : 'Elige un motivo.');
    this.errorLineas.set(this.lineas().length ? null : 'Agrega al menos una línea.');
    if (!clase || !almacenId || !motivoId || this.lineas().length === 0) return;
    const obs = this.observaciones().trim();
    const cuerpo = {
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
    this.ocupado.set(true);
    this.resolver(await this.congelado.enviar(null, (k) => this.api.solicitarAjuste(cuerpo, k)));
  }

  /** Repite exactamente la solicitud de la que no se sabe si quedó registrada (misma clave y mismo cuerpo). */
  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(e: EnvioResuelto<null, ResultadoApi<Ajuste>> | null): void {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(`Ajuste ${r.valor.folio} solicitado`);
    this.ref.cerrar(r.valor);
  }
}
