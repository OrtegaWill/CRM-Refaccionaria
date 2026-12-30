import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import type { OpcionSelector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { PREGUNTA_DE_DESCARTE, capturaDeLaSesion } from '../inventarios/captura-sesion';
import {
  aCantidad,
  aCosto,
  cantidad,
  costoUnitario,
  errorDeCantidad,
  esFecha,
} from '../inventarios/comun-inv';
import { ConceptosDeInv } from '../inventarios/conceptos.servicio';
import { aEntero } from '../ter-cat/comun';
import { SelectorRequisicion } from './cotizacion-selector-requisicion';
import { CotizacionesServicio } from './cotizacion.servicio';
import type { Cotizacion } from './cotizacion.servicio';
import { esYaRegistrada } from './operacion';
import { PERMISOS_COM } from './permisos';
import { RequisicionesServicio } from './requisicion.servicio';
import type { LineaDeRequisicion } from './requisicion.servicio';
import { SelectorTercero } from './selector-tercero';

interface LineaEnCaptura {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly requisicionLineaId: string | null;
  readonly cantidad: number;
  readonly costo: number;
  readonly texto: string;
}

type Respuesta = ResultadoApi<Cotizacion>;

/**
 * Alta de una cotización de proveedor (IT-402; SPEC-COM-002 §5.2, FR-COM-007, US-COM-011). Proveedor, fecha, vigencia, plazo
 * y líneas con cantidad y **costo sin IVA**: sin `cat.costo.consultar` no se captura, porque el costo ni se pide ni se
 * muestra. Una cotización no se edita: se descarta y se registra otra. Con una requisición elegida, cada línea se toma de una
 * línea de esa requisición; sin ella, de cualquier producto. Respuesta perdida: el envío queda congelado y se repite igual.
 */
@Component({
  selector: 'app-cotizacion-formulario',
  imports: [Aviso, Boton, Campo, Selector, SelectorConcepto, SelectorRequisicion, SelectorTercero],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="registrar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (!puedeCapturar()) {
        <ui-aviso tono="advertencia" data-sin-costo>
          Para capturar una cotización necesita los permisos de compras y de consultar costos: el
          costo de cada producto es parte de la cotización.
        </ui-aviso>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (envio.porConfirmar()) {
          <ui-aviso
            tono="advertencia"
            titulo="No sabemos si la cotización quedó registrada"
            data-por-confirmar
          >
            No se recibió respuesta. No la capture de nuevo: reintente con los mismos datos.
            <button
              uiBoton
              type="button"
              variante="primario"
              data-reintentar
              (click)="reintentar()"
            >
              Reintentar con los mismos datos
            </button>
          </ui-aviso>
        }
        <app-selector-tercero
          etiqueta="Proveedor"
          rol="proveedor"
          [error]="errorProveedor()"
          [(valor)]="proveedorId"
        />
        <app-selector-requisicion
          etiqueta="Requisición (opcional)"
          marcador="Sin requisición"
          [deshabilitado]="bloqueado() || lineas().length > 0"
          [valor]="requisicionId()"
          (valorChange)="alElegirRequisicion($event)"
        />
        <ui-campo
          etiqueta="Referencia del proveedor (opcional)"
          [(valor)]="referencia"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Fecha de la cotización (AAAA-MM-DD)"
          [(valor)]="fecha"
          [error]="errorFecha()"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Vigente hasta (AAAA-MM-DD, opcional)"
          [(valor)]="vigente"
          [error]="errorVigente()"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Plazo de entrega en días (opcional)"
          [(valor)]="plazoTexto"
          [error]="errorPlazo()"
          [deshabilitado]="bloqueado()"
        />

        <section class="seccion" aria-labelledby="titulo-lineas-cotizacion">
          <h3 id="titulo-lineas-cotizacion">Productos cotizados</h3>
          @if (requisicionId() !== null) {
            <ui-selector
              etiqueta="Línea de la requisición"
              marcador="Elija la línea"
              [opciones]="opcionesDeLinea()"
              [(valor)]="requisicionLineaId"
            />
          } @else if (puedeBuscarConceptos()) {
            <app-selector-concepto etiqueta="Producto" [(valor)]="concepto" />
          } @else {
            <ui-aviso tono="advertencia" data-sin-catalogo>
              Para elegir productos necesita el permiso de consultar el catálogo.
            </ui-aviso>
          }
          <ui-campo
            etiqueta="Cantidad"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="cantidadTexto"
            [error]="errorCantidad()"
            [deshabilitado]="bloqueado()"
          />
          <ui-campo
            etiqueta="Costo unitario sin IVA"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="costoTexto"
            [error]="errorCosto()"
            [deshabilitado]="bloqueado()"
          />
          <button
            uiBoton
            type="button"
            data-agregar-linea
            [disabled]="bloqueado() || agregando()"
            (click)="agregarLinea()"
          >
            Agregar producto
          </button>
          @if (hayProductoElegido()) {
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-descartar-producto
              [disabled]="bloqueado() || agregando()"
              (click)="descartarProducto()"
            >
              Quitar el producto elegido
            </button>
          }
          @if (lineas().length) {
            <table class="tabla-simple" aria-label="Productos de la cotización" data-lineas>
              <thead>
                <tr>
                  <th scope="col">Producto</th>
                  <th scope="col" class="cifra">Cantidad</th>
                  <th scope="col" class="cifra">Costo</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (l of lineas(); track l.lineaId) {
                  <tr data-linea>
                    <td>{{ l.texto }}</td>
                    <td class="cifra">{{ cant(l.cantidad) }}</td>
                    <td class="cifra">{{ costo(l.costo) }}</td>
                    <td>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="'Quitar ' + l.texto"
                        [disabled]="bloqueado()"
                        (click)="quitar(l.lineaId)"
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
        <button
          uiBoton
          type="button"
          variante="fantasma"
          data-cancelar
          (click)="ref.intentarCerrar(false)"
        >
          Cancelar
        </button>
        @if (puedeCapturar()) {
          <button
            uiBoton
            type="submit"
            variante="primario"
            data-registrar
            [disabled]="bloqueado() || agregando()"
          >
            Registrar cotización
          </button>
        }
      </div>
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CotizacionFormulario {
  private readonly api = inject(CotizacionesServicio);
  private readonly apiRequisiciones = inject(RequisicionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<Cotizacion | false>>(RefSuperposicion);

  private readonly cotizacionId = uuidV7();
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Cotización sin confirmar',
        mensaje:
          'La cotización pudo quedar registrada. Si cierra, revise la lista antes de capturarla otra vez.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.hayCaptura() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true,
  });

  protected readonly puedeCapturar = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarConceptos),
  );
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly requisicionId = signal<string | null>(null);
  private readonly lineasDeRequisicion = signal<readonly LineaDeRequisicion[]>([]);
  protected readonly requisicionLineaId = signal<string | null>(null);
  protected readonly referencia = signal('');
  protected readonly fecha = signal('');
  protected readonly vigente = signal('');
  protected readonly plazoTexto = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly costoTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly errorProveedor = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorVigente = signal<string | null>(null);
  protected readonly errorPlazo = signal<string | null>(null);
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly errorCosto = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly agregando = signal(false);
  protected readonly bloqueado = computed(
    () => this.envio.porConfirmar() || this.operacion.enVuelo(),
  );
  protected readonly opcionesDeLinea = computed<OpcionSelector[]>(() =>
    this.lineasDeRequisicion().map((l) => ({
      valor: l.id,
      etiqueta: `${l.codigo} · ${l.nombre}`,
    })),
  );
  protected readonly hayProductoElegido = computed(
    () => this.concepto() !== null || this.requisicionLineaId() !== null,
  );
  protected cant = cantidad;
  protected costo = costoUnitario;

  private readonly hayCaptura = () =>
    this.envio.porConfirmar() || this.lineas().length > 0 || this.proveedorId() !== null;

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.lineas.set([]);
      this.proveedorId.set(null);
      this.envio.descartar();
    });
    void this.proponerFecha();
  }

  /** El hoy de la sucursal, no el del aparato: el servidor guarda la fecha tal como llega (IT-565). */
  private async proponerFecha(): Promise<void> {
    const c = await this.sesion.contextoDeSesion();
    const hoy = hoyEnZona(c?.sucursal.zonaHoraria);
    // Sin zona se deja vacía; lo que la persona ya haya escrito no se pisa.
    if (hoy !== null && this.fecha() === '') this.fecha.set(hoy);
  }

  /** Con requisición, las líneas se toman de ella; se lee completa para ofrecerlas. */
  protected async alElegirRequisicion(id: string | null): Promise<void> {
    this.requisicionId.set(id);
    this.requisicionLineaId.set(null);
    this.lineasDeRequisicion.set([]);
    if (!id) return;
    const r = await this.apiRequisiciones.obtener(id);
    if (this.requisicionId() !== id) return;
    if (r.ok) this.lineasDeRequisicion.set(r.valor.lineas);
    else this.errorLineas.set(r.error.mensaje);
  }

  protected async agregarLinea(): Promise<void> {
    if (this.agregando()) return;
    this.errorCantidad.set(null);
    this.errorCosto.set(null);
    this.errorLineas.set(null);
    const lineaReq = this.lineasDeRequisicion().find((l) => l.id === this.requisicionLineaId());
    const id = lineaReq ? lineaReq.conceptoId : this.concepto();
    const n = aCantidad(this.cantidadTexto());
    const c = aCosto(this.costoTexto());
    if (!id) this.errorLineas.set('Elija el producto.');
    if (n === null || !esMayor(n, 0)) {
      this.errorCantidad.set(
        errorDeCantidad(this.cantidadTexto(), 'La cantidad debe ser mayor que cero.'),
      );
    }
    // El costo va de cero en adelante (SPEC-COM-002 §5.2).
    if (c === null) {
      this.errorCosto.set(
        errorDeCantidad(this.costoTexto(), 'Escriba el costo con punto decimal (puede ser cero).'),
      );
    }
    if (!id || n === null || !esMayor(n, 0) || c === null) return;
    if (this.lineas().some((l) => l.conceptoId === id)) {
      this.errorLineas.set('Un producto aparece dos veces en la cotización.');
      return;
    }
    this.agregando.set(true);
    const texto = lineaReq
      ? `${lineaReq.codigo} · ${lineaReq.nombre}`
      : await this.conceptos.etiqueta(id);
    this.agregando.set(false);
    this.lineas.update((l) => [
      ...l,
      {
        lineaId: uuidV7(),
        conceptoId: id,
        requisicionLineaId: lineaReq?.id ?? null,
        cantidad: n,
        costo: c,
        texto,
      },
    ]);
    this.descartarProducto();
  }

  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  protected enterEnLinea(evento: Event): void {
    evento.preventDefault();
    if (!this.bloqueado()) void this.agregarLinea();
  }

  protected descartarProducto(): void {
    this.concepto.set(null);
    this.requisicionLineaId.set(null);
    this.cantidadTexto.set('');
    this.costoTexto.set('');
    this.errorLineas.set(null);
    this.errorCantidad.set(null);
    this.errorCosto.set(null);
  }

  protected quitar(lineaId: string): void {
    this.lineas.update((l) => l.filter((x) => x.lineaId !== lineaId));
  }

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.agregando() || !this.puedeCapturar()) return;
    this.error.set(null);
    const proveedor = this.proveedorId();
    const fecha = this.fecha().trim();
    const vigente = this.vigente().trim();
    const plazoTexto = this.plazoTexto().trim();
    const plazo = plazoTexto ? aEntero(plazoTexto) : null;
    this.errorProveedor.set(proveedor ? null : 'Elija el proveedor.');
    this.errorFecha.set(fecha && esFecha(fecha) ? null : 'Escriba la fecha como AAAA-MM-DD.');
    this.errorVigente.set(
      !vigente || esFecha(vigente) ? null : 'Escriba la fecha como AAAA-MM-DD.',
    );
    this.errorPlazo.set(
      plazoTexto && plazo === null ? 'Escriba un número entero de días, desde cero.' : null,
    );
    this.errorLineas.set(
      this.hayProductoElegido()
        ? 'Hay un producto elegido sin agregar: agréguelo o quítelo antes de registrar.'
        : this.lineas().length
          ? null
          : 'Agregue al menos un producto.',
    );
    if (
      !proveedor ||
      this.errorFecha() ||
      this.errorVigente() ||
      this.errorPlazo() ||
      this.errorLineas()
    )
      return;
    const referencia = this.referencia().trim();
    const cuerpo = {
      cotizacionId: this.cotizacionId,
      proveedorId: proveedor,
      ...(this.requisicionId() ? { requisicionId: this.requisicionId() as string } : {}),
      ...(referencia ? { referenciaProveedor: referencia } : {}),
      fecha,
      ...(vigente ? { vigenteHasta: vigente } : {}),
      ...(plazo !== null ? { plazoEntregaDias: plazo } : {}),
      lineas: this.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        costoUnitario: l.costo,
        ...(l.requisicionLineaId ? { requisicionLineaId: l.requisicionLineaId } : {}),
      })),
    };
    await this.enviar(() => this.envio.enviar(null, (k) => this.api.registrar(cuerpo, k)));
  }

  protected async reintentar(): Promise<void> {
    await this.enviar(() => this.envio.reintentar());
  }

  private async enviar(
    hacer: () => ReturnType<EnvioCongelado<null, Respuesta>['enviar']>,
  ): Promise<void> {
    const e = await this.operacion.enviar(hacer);
    if (!e) return;
    if (this.operacion.soltada() || this.ref.cerrada) {
      if (this.operacion.soltada() && e.destino === 'aplicado')
        this.notificaciones.mostrar('La cotización que usted cerró sí quedó registrada.');
      return;
    }
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.terminar(r.valor);
      return;
    }
    if (esYaRegistrada(r.error.codigo)) {
      const leida = await this.api.obtener(this.cotizacionId);
      if (leida.ok) this.terminar(leida.valor);
      else {
        this.notificaciones.mostrar('La cotización quedó registrada');
        this.ref.cerrar(false);
      }
      return;
    }
    this.error.set(r.error);
    if (
      r.error.codigo === 'com.proveedor.no_valido' ||
      r.error.codigo === 'com.proveedor.bloqueado'
    )
      this.errorProveedor.set(r.error.mensaje);
  }

  private terminar(c: Cotizacion): void {
    this.notificaciones.mostrar('Cotización registrada');
    this.lineas.set([]);
    this.ref.cerrar(c);
  }
}
