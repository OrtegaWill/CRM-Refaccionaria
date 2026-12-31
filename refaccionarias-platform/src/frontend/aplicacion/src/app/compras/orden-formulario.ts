import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor, importeDe, sumar } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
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
import { OpcionSelector, Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { PREGUNTA_DE_DESCARTE, capturaDeLaSesion } from '../inventarios/captura-sesion';
import {
  aCantidad,
  aCosto,
  cantidad,
  errorDeCantidad,
  esFecha,
  importe,
} from '../inventarios/comun-inv';
import { ConceptosDeInv } from '../inventarios/conceptos.servicio';
import { SelectorAlmacen } from '../inventarios/selector-almacen';
import { CotizacionesServicio } from './cotizacion.servicio';
import type { Cotizacion } from './cotizacion.servicio';
import { SelectorRequisicion } from './cotizacion-selector-requisicion';
import { esYaRegistrada } from './operacion';
import { OrdenesServicio } from './orden.servicio';
import type { LineaDeOrdenNueva, Orden } from './orden.servicio';
import { PERMISOS_COM } from './permisos';
import { RequisicionesServicio } from './requisicion.servicio';
import { SelectorTercero } from './selector-tercero';

type Origen = '' | 'requisicion' | 'cotizacion';

interface LineaEnCaptura {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly texto: string;
  readonly cantidadTexto: string;
  readonly costoTexto: string;
  readonly requisicionLineaId?: string;
  readonly cotizacionLineaId?: string;
}

type Respuesta = ResultadoApi<Orden>;

const ORIGENES: OpcionSelector[] = [
  { valor: '', etiqueta: 'En blanco' },
  { valor: 'requisicion', etiqueta: 'Desde una requisición' },
  { valor: 'cotizacion', etiqueta: 'Desde una cotización' },
];

const textoDe = (e: Event) => (e.target as HTMLInputElement).value;

/**
 * Alta de una orden de compra (IT-409; SPEC-COM-002 §5.3, FR-COM-008, US-COM-012). Nace en borrador. Origen en blanco, desde
 * una requisición (precarga lo pendiente de cada línea, sin costo: el comprador lo captura) o desde una cotización (precarga
 * proveedor, cantidades y costos). Costos sin impuestos y en MXN. El importe total se calcula con decimales exactos. Con la
 * respuesta perdida el envío queda congelado y se repite igual (L27); un 409 «ya registrada» es un éxito.
 */
@Component({
  selector: 'app-orden-formulario',
  imports: [
    Aviso,
    Boton,
    Campo,
    Selector,
    SelectorAlmacen,
    SelectorConcepto,
    SelectorRequisicion,
    SelectorTercero,
  ],
  template: `
    <form
      class="formulario"
      novalidate
      (submit)="registrar($event)"
      (keydown.enter)="sinEnvioImplicito($event)"
    >
      @if (!puedeCapturar()) {
        <ui-aviso tono="advertencia" data-sin-permiso>
          Para crear una orden necesita los permisos de compras y de consultar costos: el costo de
          cada producto es parte de la orden.
        </ui-aviso>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (envio.porConfirmar()) {
          <ui-aviso
            tono="advertencia"
            titulo="No sabemos si la orden quedó registrada"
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
        <ui-selector
          etiqueta="Origen"
          [opciones]="origenes"
          [deshabilitado]="bloqueado() || lineas().length > 0"
          [valor]="origen()"
          (valorChange)="elegirOrigen($event)"
        />
        @if (origen() === 'requisicion') {
          <app-selector-requisicion
            [deshabilitado]="bloqueado() || lineas().length > 0"
            [valor]="requisicionId()"
            (valorChange)="alElegirRequisicion($event)"
          />
        }
        @if (origen() === 'cotizacion') {
          <ui-selector
            etiqueta="Cotización"
            marcador="Elija la cotización"
            [opciones]="opcionesDeCotizacion()"
            [deshabilitado]="bloqueado() || lineas().length > 0"
            [error]="errorOrigen()"
            [valor]="cotizacionId()"
            (valorChange)="alElegirCotizacion($event)"
          />
          @if (fallaCotizaciones(); as f) {
            <p class="ayuda" role="alert" data-error-cotizaciones>{{ f }}</p>
          }
        }
        @if (cargandoOrigen()) {
          <p role="status" data-cargando-origen>Leyendo el origen…</p>
        }
        @if (lineas().length > 0 && origen() !== '') {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-vaciar
            [disabled]="bloqueado()"
            (click)="vaciar()"
          >
            Cambiar de origen (quita los productos)
          </button>
        }
        @if (origen() === 'cotizacion' && cotizacionId() !== null) {
          <p data-proveedor-fijo>Proveedor: {{ proveedorNombre() }}</p>
        } @else {
          <app-selector-tercero
            etiqueta="Proveedor"
            [error]="errorProveedor()"
            [(valor)]="proveedorId"
          />
        }
        @if (puedeElegirAlmacen()) {
          <app-selector-almacen
            etiqueta="Almacén de destino (opcional)"
            marcador="Sin almacén (el servidor usa el único vendible)"
            [deshabilitado]="bloqueado()"
            [(valor)]="almacenId"
          />
        }
        <ui-campo
          etiqueta="Fecha de entrega esperada (AAAA-MM-DD, opcional)"
          [(valor)]="fechaEntrega"
          [error]="errorFecha()"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Observaciones (opcional)"
          [(valor)]="observaciones"
          [deshabilitado]="bloqueado()"
        />
        <section class="seccion" aria-labelledby="titulo-lineas-orden">
          <h3 id="titulo-lineas-orden">Productos</h3>
          @if (puedeBuscarConceptos()) {
            <app-selector-concepto etiqueta="Producto" [(valor)]="concepto" />
          }
          <ui-campo
            etiqueta="Cantidad"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="cantidadTexto"
            [error]="errorCantidad()"
            [deshabilitado]="bloqueado()"
          />
          <ui-campo
            etiqueta="Costo unitario sin impuestos"
            (keydown.enter)="enterEnLinea($event)"
            [(valor)]="costoTexto"
            [error]="errorCostoNuevo()"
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
          @if (lineas().length) {
            <table class="tabla-simple" aria-label="Productos de la orden" data-lineas>
              <thead>
                <tr>
                  <th scope="col">Producto</th>
                  <th scope="col" class="cifra">Cantidad</th>
                  <th scope="col" class="cifra">Costo unitario sin impuestos</th>
                  <th scope="col" class="cifra">Importe</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (l of lineas(); track l.lineaId) {
                  <tr data-linea>
                    <td>{{ l.texto }}</td>
                    <td class="cifra">
                      <input
                        class="entrada-cantidad"
                        type="text"
                        inputmode="decimal"
                        data-cantidad
                        [attr.aria-label]="'Cantidad de ' + l.texto"
                        [value]="l.cantidadTexto"
                        [disabled]="bloqueado()"
                        (input)="cambiar(l.lineaId, 'cantidadTexto', texto($event))"
                      />
                    </td>
                    <td class="cifra">
                      <input
                        class="entrada-cantidad"
                        type="text"
                        inputmode="decimal"
                        data-costo
                        [attr.aria-label]="'Costo unitario de ' + l.texto"
                        [value]="l.costoTexto"
                        [disabled]="bloqueado()"
                        (input)="cambiar(l.lineaId, 'costoTexto', texto($event))"
                      />
                    </td>
                    <td class="cifra" data-importe-linea>{{ importeDeLinea(l) }}</td>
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
            <p data-total>Importe total sin impuestos: {{ total() }}</p>
          }
          @for (e of erroresDeLinea(); track e) {
            <p class="ayuda" role="alert" data-error-linea>{{ e }}</p>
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
            [disabled]="bloqueado() || agregando() || operacion.enVuelo()"
          >
            Crear orden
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
export class OrdenFormulario {
  private readonly api = inject(OrdenesServicio);
  private readonly apiRequisiciones = inject(RequisicionesServicio);
  private readonly apiCotizaciones = inject(CotizacionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<Orden | false>>(RefSuperposicion);

  /** Un identificador por captura: la base impide repetirlo aunque cambie la clave de idempotencia. */
  private readonly ordenId = uuidV7();
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Orden sin confirmar',
        mensaje:
          'La orden pudo quedar registrada. Si cierra, revise la lista antes de capturarla otra vez.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
    alDescartar: () =>
      this.hayCaptura() ? confirmar(this.superposicion, PREGUNTA_DE_DESCARTE) : true,
  });

  protected readonly origenes = ORIGENES;
  protected readonly puedeCapturar = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly puedeBuscarConceptos = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarConceptos),
  );
  protected readonly puedeElegirAlmacen = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarAlmacenes),
  );
  protected readonly origen = signal<Origen>('');
  protected readonly requisicionId = signal<string | null>(null);
  protected readonly cotizacionId = signal<string | null>(null);
  protected readonly cotizaciones = signal<readonly Cotizacion[]>([]);
  protected readonly fallaCotizaciones = signal<string | null>(null);
  protected readonly cargandoOrigen = signal(false);
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly proveedorNombre = signal('');
  protected readonly almacenId = signal<string | null>(null);
  protected readonly fechaEntrega = signal('');
  protected readonly observaciones = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly costoTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly errorOrigen = signal<string | null>(null);
  protected readonly errorProveedor = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly errorCostoNuevo = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly erroresDeLinea = signal<readonly string[]>([]);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly agregando = signal(false);
  /** Con un envío sin confirmar no se edita nada: se repite ese mismo envío. */
  protected readonly bloqueado = computed(
    () => this.envio.porConfirmar() || this.operacion.enVuelo(),
  );
  protected readonly opcionesDeCotizacion = computed<OpcionSelector[]>(() =>
    this.cotizaciones().map((c) => ({
      valor: c.id,
      etiqueta: `${c.proveedor.nombre} · ${c.fecha}${c.referenciaProveedor ? ' · ' + c.referenciaProveedor : ''}`,
    })),
  );
  /** Suma exacta (diezmilésimas) de las líneas ya válidas. */
  protected readonly total = computed(() =>
    importe(
      this.lineas().reduce((t, l) => {
        const n = aCantidad(l.cantidadTexto);
        const c = aCosto(l.costoTexto);
        return n === null || c === null ? t : sumar(t, importeDe(n, c));
      }, 0),
    ),
  );
  protected cant = cantidad;
  protected texto = textoDe;

  private readonly hayCaptura = () =>
    this.envio.porConfirmar() ||
    this.lineas().length > 0 ||
    this.observaciones().trim() !== '' ||
    this.proveedorId() !== null;

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.lineas.set([]);
      this.observaciones.set('');
      this.proveedorId.set(null);
      this.envio.descartar();
    });
  }

  protected importeDeLinea(l: LineaEnCaptura): string {
    const n = aCantidad(l.cantidadTexto);
    const c = aCosto(l.costoTexto);
    return n === null || c === null ? '' : importe(importeDe(n, c));
  }

  protected cambiar(lineaId: string, campo: 'cantidadTexto' | 'costoTexto', valor: string): void {
    this.lineas.update((ls) =>
      ls.map((l) => (l.lineaId === lineaId ? { ...l, [campo]: valor } : l)),
    );
  }

  protected quitar(lineaId: string): void {
    this.lineas.update((l) => l.filter((x) => x.lineaId !== lineaId));
  }

  /** Vuelve al origen en blanco: quita los productos y deja elegir otro origen. */
  protected vaciar(): void {
    this.lineas.set([]);
    this.requisicionId.set(null);
    this.cotizacionId.set(null);
    this.proveedorNombre.set('');
    this.erroresDeLinea.set([]);
  }

  protected elegirOrigen(o: string | null): void {
    this.origen.set((o ?? '') as Origen);
    this.requisicionId.set(null);
    this.cotizacionId.set(null);
    this.errorOrigen.set(null);
    if (o === 'cotizacion' && this.cotizaciones().length === 0) void this.cargarCotizaciones();
  }

  private async cargarCotizaciones(): Promise<void> {
    const r = await this.apiCotizaciones.listar({ pagina: 1, tamano: 50, vigentes: true });
    if (r.ok) this.cotizaciones.set(r.valor.datos);
    else this.fallaCotizaciones.set(r.error.mensaje);
  }

  protected async alElegirRequisicion(id: string | null): Promise<void> {
    this.requisicionId.set(id);
    if (!id) return;
    this.cargandoOrigen.set(true);
    const r = await this.apiRequisiciones.obtener(id);
    this.cargandoOrigen.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.error.set(null);
    // Solo lo que aún falta: una línea ya atendida del todo no se vuelve a pedir.
    this.lineas.set(
      r.valor.lineas
        .filter((l) => esMayor(l.pendiente, 0))
        .map((l) => ({
          lineaId: uuidV7(),
          conceptoId: l.conceptoId,
          texto: `${l.codigo} · ${l.nombre}`,
          cantidadTexto: String(l.pendiente),
          costoTexto: '',
          requisicionLineaId: l.id,
        })),
    );
  }

  protected async alElegirCotizacion(id: string | null): Promise<void> {
    this.cotizacionId.set(id);
    if (!id) return;
    this.cargandoOrigen.set(true);
    const r = await this.apiCotizaciones.obtener(id);
    this.cargandoOrigen.set(false);
    if (!r.ok) {
      this.cotizacionId.set(null);
      this.error.set(r.error);
      return;
    }
    this.error.set(null);
    this.proveedorId.set(r.valor.proveedor.id);
    this.proveedorNombre.set(r.valor.proveedor.nombre);
    this.lineas.set(
      r.valor.lineas.map((l) => ({
        lineaId: uuidV7(),
        conceptoId: l.conceptoId,
        texto: `${l.codigo} · ${l.nombre}`,
        cantidadTexto: String(l.cantidad),
        costoTexto: l.costoUnitario === undefined ? '' : String(l.costoUnitario),
        cotizacionLineaId: l.id,
        ...(l.requisicionLineaId ? { requisicionLineaId: l.requisicionLineaId } : {}),
      })),
    );
  }

  /** Enter en un campo nunca envía el formulario: crear es solo por su botón. */
  protected sinEnvioImplicito(evento: Event): void {
    if (evento.target instanceof HTMLInputElement) evento.preventDefault();
  }

  /** Enter en un campo de la línea en captura la agrega: es lo que se está escribiendo. */
  protected enterEnLinea(evento: Event): void {
    evento.preventDefault();
    if (!this.bloqueado()) void this.agregarLinea();
  }

  protected async agregarLinea(): Promise<void> {
    if (this.agregando()) return;
    this.errorCantidad.set(null);
    this.errorCostoNuevo.set(null);
    this.errorLineas.set(null);
    const id = this.concepto();
    const n = aCantidad(this.cantidadTexto());
    const c = aCosto(this.costoTexto());
    if (!id) this.errorLineas.set('Elija el producto.');
    if (n === null || !esMayor(n, 0)) {
      this.errorCantidad.set(
        errorDeCantidad(this.cantidadTexto(), 'La cantidad debe ser mayor que cero.'),
      );
    }
    if (c === null) {
      this.errorCostoNuevo.set(
        errorDeCantidad(this.costoTexto(), 'Escriba el costo con punto decimal (puede ser cero).'),
      );
    }
    if (!id || n === null || !esMayor(n, 0) || c === null) return;
    this.agregando.set(true);
    const texto = await this.conceptos.etiqueta(id);
    this.agregando.set(false);
    this.lineas.update((l) => [
      ...l,
      {
        lineaId: uuidV7(),
        conceptoId: id,
        texto,
        cantidadTexto: String(n),
        costoTexto: String(c),
      },
    ]);
    this.concepto.set(null);
    this.cantidadTexto.set('');
    this.costoTexto.set('');
  }

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.agregando() || !this.puedeCapturar()) return;
    this.error.set(null);
    this.errorProveedor.set(null);
    this.errorFecha.set(null);
    this.errorLineas.set(null);
    const proveedor = this.proveedorId();
    const fecha = this.fechaEntrega().trim();
    const problemas: string[] = [];
    if (this.concepto() !== null) {
      this.errorLineas.set(
        'Hay un producto elegido sin agregar: agréguelo o quítelo antes de crear la orden.',
      );
      return;
    }
    if (!proveedor) this.errorProveedor.set('Elija el proveedor.');
    if (fecha && !esFecha(fecha)) this.errorFecha.set('Escriba la fecha como AAAA-MM-DD.');
    if (this.lineas().length === 0) this.errorLineas.set('Agregue al menos un producto.');
    const lineas: LineaDeOrdenNueva[] = [];
    for (const l of this.lineas()) {
      const n = aCantidad(l.cantidadTexto);
      const c = aCosto(l.costoTexto);
      if (n === null || !esMayor(n, 0)) {
        problemas.push(
          `${l.texto}: ${errorDeCantidad(l.cantidadTexto, 'la cantidad debe ser mayor que cero.')}`,
        );
      } else if (c === null) {
        problemas.push(
          `${l.texto}: ${errorDeCantidad(l.costoTexto, 'escriba el costo con punto decimal (puede ser cero).')}`,
        );
      } else {
        lineas.push({
          lineaId: l.lineaId,
          conceptoId: l.conceptoId,
          cantidad: n,
          costoUnitario: c,
          ...(l.requisicionLineaId ? { requisicionLineaId: l.requisicionLineaId } : {}),
          ...(l.cotizacionLineaId ? { cotizacionLineaId: l.cotizacionLineaId } : {}),
        });
      }
    }
    this.erroresDeLinea.set(problemas);
    if (
      !proveedor ||
      (fecha && !esFecha(fecha)) ||
      this.lineas().length === 0 ||
      problemas.length > 0 ||
      (this.origen() === 'cotizacion' && !this.cotizacionId())
    ) {
      if (this.origen() === 'cotizacion' && !this.cotizacionId())
        this.errorOrigen.set('Elija la cotización.');
      return;
    }
    const observaciones = this.observaciones().trim();
    const cuerpo = {
      ordenId: this.ordenId,
      proveedorId: proveedor,
      ...(this.origen() === 'cotizacion' && this.cotizacionId()
        ? { cotizacionId: this.cotizacionId() as string }
        : {}),
      ...(this.almacenId() ? { almacenId: this.almacenId() as string } : {}),
      ...(fecha ? { fechaEntregaEsperada: fecha } : {}),
      ...(observaciones ? { observaciones } : {}),
      lineas,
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
    // Cerrado en vuelo: la lista ya se releyó; aquí no se toca nada ni se avisa sobre otra sesión.
    if (this.operacion.soltada() || this.ref.cerrada) {
      if (this.operacion.soltada() && e.destino === 'aplicado')
        this.notificaciones.mostrar('La orden que usted cerró sí quedó registrada.');
      return;
    }
    if (e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.terminar(r.valor);
      return;
    }
    // «Ya estaba registrada»: un envío anterior sí llegó. Es un éxito, no un error.
    if (esYaRegistrada(r.error.codigo)) {
      const leida = await this.api.obtener(this.ordenId);
      if (leida.ok) this.terminar(leida.valor);
      else {
        this.notificaciones.mostrar('La orden quedó registrada');
        this.ref.cerrar(false);
      }
      return;
    }
    this.error.set(r.error);
  }

  private terminar(o: Orden): void {
    this.notificaciones.mostrar(`Orden ${o.folio} creada en borrador`);
    this.lineas.set([]);
    this.ref.cerrar(o);
  }
}
