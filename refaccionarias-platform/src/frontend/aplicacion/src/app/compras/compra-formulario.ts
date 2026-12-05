import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import type {
  Compra,
  CuerpoDeRecepcion,
  DatosDeCompraNueva,
  ErrorDeApi,
  LineaDeRecepcionNueva,
} from '@nucleo/compras';
import { esIgual, esMayor } from '@nucleo/comun/decimal';
import type { EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { Aviso, Boton, Campo, NotificacionServicio, RefSuperposicion } from '@ui';
import { Segmentado } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import {
  esFecha,
  aCantidad,
  aCosto,
  cantidad,
  costoUnitario,
  errorDeCantidad,
} from '../inventarios/comun-inv';
import { ConceptosDeInv } from '../inventarios/conceptos.servicio';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { SelectorAlmacen } from '../inventarios/selector-almacen';
import { AvisoOperacion } from './aviso-operacion';
import {
  DatosDeOperacion,
  OperacionDeCompras,
  consultaDeRegistroDe,
  esYaRegistrada,
} from './operacion';
import { PERMISOS_COM } from './permisos';
import { SelectorTercero } from './selector-tercero';

interface LineaEnCaptura {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly cantidad: number;
  readonly costo: number;
  readonly texto: string;
}

type RespuestaDeCompra = Awaited<ReturnType<ComprasServicio['registrarCompra']>>;
type Modo = 'registrar' | 'recibir';
const MODOS = [
  { valor: 'registrar' as Modo, etiqueta: 'Solo registrar la compra' },
  { valor: 'recibir' as Modo, etiqueta: 'Registrar y recibir ahora' },
];

/**
 * Captura de una compra directa (IT-038; SPEC-COM-001 §5.1, FR-COM-002; BR-COM-002). Proveedor, documento del proveedor y
 * líneas con cantidad y **costo sin IVA** (N4): quien no tiene `cat.costo.consultar` no captura compras, porque el costo ni se
 * pide ni se muestra ni se envía. «Registrar y recibir ahora» manda la compra con su recepción en una sola operación (todo o
 * nada). El importe de cada línea y el total los calcula el servidor. Con la respuesta perdida no se vuelve a capturar: se repite
 * el mismo envío o se consulta si ya está registrada.
 */
@Component({
  selector: 'app-compra-formulario',
  imports: [
    Aviso,
    Boton,
    Campo,
    AvisoOperacion,
    Segmentado,
    SelectorAlmacen,
    SelectorConcepto,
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
        <ui-aviso tono="advertencia" data-sin-costo>
          Para capturar una compra necesitas el permiso de consultar costos: el costo de cada
          producto es parte de la compra.
        </ui-aviso>
      } @else {
        @if (!puedeBuscarConceptos()) {
          <ui-aviso tono="advertencia" data-sin-catalogo>
            Para elegir productos necesitas el permiso de consultar el catálogo.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (duplicada(); as d) {
              Es la compra <strong>{{ d }}</strong>.
            }
          </ui-aviso>
        }
        <app-aviso-operacion
          que="compra"
          [fase]="op.fase()"
          [puedeRepetir]="op.hayEnvio"
          (reintentar)="reintentar()"
          (consultar)="consultar()"
          (cancelar)="cancelarEnvio()"
        />
        <app-selector-tercero
          etiqueta="Proveedor"
          rol="proveedor"
          [error]="errorProveedor()"
          [(valor)]="proveedorId"
        />
        <ui-campo
          etiqueta="Documento del proveedor (factura o remisión)"
          [(valor)]="documento"
          [error]="errorDocumento()"
          [deshabilitado]="bloqueado()"
        />
        <ui-campo
          etiqueta="Fecha del documento (AAAA-MM-DD, opcional)"
          [(valor)]="fecha"
          [error]="errorFecha()"
          [deshabilitado]="bloqueado()"
        />
        @if (puedeElegirAlmacen()) {
          <app-selector-almacen
            etiqueta="Almacén de destino (opcional)"
            marcador="El de la sucursal por omisión"
            [(valor)]="almacenId"
            [deshabilitado]="bloqueado()"
          />
        }
        <ui-campo
          etiqueta="Observaciones (opcional)"
          [(valor)]="observaciones"
          [deshabilitado]="bloqueado()"
        />

        <section class="seccion" aria-labelledby="titulo-lineas-compra">
          <h3 id="titulo-lineas-compra">Productos</h3>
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
          @if (concepto() !== null) {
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
            <table class="tabla-simple" aria-label="Productos de la compra" data-lineas>
              <thead>
                <tr>
                  <th scope="col">Producto</th>
                  <th scope="col" class="cifra">Cantidad</th>
                  <th scope="col" class="cifra">Costo</th>
                  @if (modo() === 'recibir') {
                    <th scope="col" class="cifra">Recibida ahora</th>
                    <th scope="col" class="cifra">Dañada ahora</th>
                  }
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (l of lineas(); track l.lineaId) {
                  <tr data-linea>
                    <td>{{ l.texto }}</td>
                    <td class="cifra">{{ cant(l.cantidad) }}</td>
                    <td class="cifra">{{ costo(l.costo) }}</td>
                    @if (modo() === 'recibir') {
                      <td class="cifra">
                        <input
                          class="entrada-cantidad"
                          type="text"
                          inputmode="decimal"
                          data-recibida-linea
                          [attr.aria-label]="'Cantidad recibida ahora de ' + l.texto"
                          [disabled]="bloqueado()"
                          [value]="recibida()[l.lineaId] ?? ''"
                          (input)="poner(recibida, l.lineaId, $any($event.target).value)"
                        />
                      </td>
                      <td class="cifra">
                        <input
                          class="entrada-cantidad"
                          type="text"
                          inputmode="decimal"
                          data-danada-linea
                          [attr.aria-label]="'Cantidad dañada ahora de ' + l.texto"
                          [disabled]="bloqueado()"
                          [value]="danada()[l.lineaId] ?? ''"
                          (input)="poner(danada, l.lineaId, $any($event.target).value)"
                        />
                      </td>
                    }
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

        <ui-segmentado
          etiqueta="Qué hacer al registrar"
          [opciones]="modos"
          [(valor)]="modoElegido"
        />
        @if (errorRecepcion()) {
          <p class="ayuda" role="alert" data-error-recepcion>{{ errorRecepcion() }}</p>
        }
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
            {{ modo() === 'recibir' ? 'Registrar y recibir' : 'Registrar compra' }}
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
export class CompraFormulario {
  private readonly api = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptos = inject(ConceptosDeInv);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<Compra | false>>(RefSuperposicion);

  /** Un identificador por captura: la base impide repetirlos aunque cambie la clave de idempotencia. */
  private readonly compraId = uuidV7();
  private readonly recepcionId = uuidV7();
  private readonly recepcionLineaIds = new Map<string, string>();
  protected readonly op = new OperacionDeCompras<RespuestaDeCompra>(
    () => this.sesion.usuario(),
    consultaDeRegistroDe(this.api),
  );

  protected readonly modos = MODOS;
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
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly documento = signal('');
  protected readonly fecha = signal('');
  protected readonly almacenId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly concepto = signal<string | null>(null);
  protected readonly cantidadTexto = signal('');
  protected readonly costoTexto = signal('');
  protected readonly lineas = signal<readonly LineaEnCaptura[]>([]);
  protected readonly modoElegido = signal<Modo | null>('registrar');
  protected readonly modo = computed<Modo>(() => this.modoElegido() ?? 'registrar');
  protected readonly recibida = signal<Record<string, string>>({});
  protected readonly danada = signal<Record<string, string>>({});
  protected readonly errorProveedor = signal<string | null>(null);
  protected readonly errorDocumento = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorCantidad = signal<string | null>(null);
  protected readonly errorCosto = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly errorRecepcion = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly duplicada = signal<string | null>(null);
  /** Con un envío sin confirmar no se edita nada: se repite ese mismo envío. */
  protected readonly bloqueado = computed(() => this.op.fase() !== 'libre');
  /** Mientras llega la etiqueta del producto no se agrega otro ni se registra: la compra saldría sin esa línea. */
  protected readonly agregando = signal(false);
  protected cant = cantidad;
  protected costo = costoUnitario;

  private readonly hayCaptura = () =>
    this.op.fase() !== 'libre' ||
    this.lineas().length > 0 ||
    this.documento().trim() !== '' ||
    this.proveedorId() !== null;

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => {
      this.lineas.set([]);
      this.documento.set('');
      this.fecha.set('');
      this.proveedorId.set(null);
      this.recibida.set({});
      this.danada.set({});
      this.op.descartar();
    });
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    // Al pasar a «recibir ahora», lo recibido arranca igual a lo comprado: se corrige lo que no llegó.
  }

  protected poner(
    s: ReturnType<typeof signal<Record<string, string>>>,
    id: string,
    v: string,
  ): void {
    s.update((m) => ({ ...m, [id]: v }));
  }

  protected async agregarLinea(): Promise<void> {
    if (this.agregando()) return;
    this.errorCantidad.set(null);
    this.errorCosto.set(null);
    this.errorLineas.set(null);
    const id = this.concepto();
    const n = aCantidad(this.cantidadTexto());
    const c = aCosto(this.costoTexto());
    if (!id) this.errorLineas.set('Elige el producto.');
    if (n === null || !esMayor(n, 0)) {
      this.errorCantidad.set(
        errorDeCantidad(this.cantidadTexto(), 'La cantidad debe ser mayor que cero.'),
      );
    }
    // El costo va de cero en adelante (SPEC-COM-001 §5.1).
    if (c === null) {
      this.errorCosto.set(
        errorDeCantidad(this.costoTexto(), 'Escribe el costo con punto decimal (puede ser cero).'),
      );
    }
    if (!id || n === null || !esMayor(n, 0) || c === null) return;
    if (this.lineas().some((l) => l.conceptoId === id)) {
      this.errorLineas.set('Un producto aparece dos veces en la compra.');
      return;
    }
    this.agregando.set(true);
    const texto = await this.conceptos.etiqueta(id);
    this.agregando.set(false);
    const lineaId = uuidV7();
    this.lineas.update((l) => [...l, { lineaId, conceptoId: id, cantidad: n, costo: c, texto }]);
    this.recibida.update((m) => ({ ...m, [lineaId]: String(n) }));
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
    if (this.bloqueado()) return;
    void this.agregarLinea();
  }

  /** Quita el producto elegido que no se va a agregar. */
  protected descartarProducto(): void {
    this.concepto.set(null);
    this.cantidadTexto.set('');
    this.costoTexto.set('');
    this.errorLineas.set(null);
    this.errorCantidad.set(null);
    this.errorCosto.set(null);
  }

  protected quitar(lineaId: string): void {
    this.lineas.update((l) => l.filter((x) => x.lineaId !== lineaId));
  }

  private recepcionDeLaCaptura(): CuerpoDeRecepcion | string {
    const lineas: LineaDeRecepcionNueva[] = [];
    for (const l of this.lineas()) {
      const rt = (this.recibida()[l.lineaId] ?? '').trim();
      const dt = (this.danada()[l.lineaId] ?? '').trim();
      const r = rt === '' ? 0 : aCantidad(rt);
      const d = dt === '' ? 0 : aCantidad(dt);
      if (r === null || d === null)
        return errorDeCantidad(`${rt}${dt}`, `Revisa las cantidades de ${l.texto}.`);
      if (esIgual(r, 0) && esIgual(d, 0)) continue;
      let recepcionLineaId = this.recepcionLineaIds.get(l.lineaId);
      if (!recepcionLineaId) this.recepcionLineaIds.set(l.lineaId, (recepcionLineaId = uuidV7()));
      lineas.push({
        recepcionLineaId,
        compraLineaId: l.lineaId,
        cantidadRecibida: r,
        cantidadDanada: d,
      });
    }
    return lineas.length === 0
      ? 'Captura al menos una pieza recibida o dañada, o elige solo registrar la compra.'
      : { recepcionId: this.recepcionId, lineas };
  }

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.bloqueado() || this.agregando() || !this.puedeCapturar()) return;
    this.error.set(null);
    this.duplicada.set(null);
    this.errorRecepcion.set(null);
    const proveedor = this.proveedorId();
    const documento = this.documento().trim();
    const fecha = this.fecha().trim();
    this.errorProveedor.set(proveedor ? null : 'Elige el proveedor.');
    this.errorDocumento.set(documento ? null : 'Escribe el documento del proveedor.');
    this.errorFecha.set(!fecha || esFecha(fecha) ? null : 'Escribe la fecha como AAAA-MM-DD.');
    this.errorLineas.set(this.lineas().length ? null : 'Agrega al menos un producto.');
    const sinAgregar = this.concepto() !== null;
    if (sinAgregar)
      this.errorLineas.set(
        'Hay un producto elegido sin agregar: agrégalo o quítalo antes de registrar.',
      );
    if (!proveedor || !documento || this.errorFecha() || this.lineas().length === 0 || sinAgregar)
      return;
    let recepcion: CuerpoDeRecepcion | undefined;
    if (this.modo() === 'recibir') {
      const r = this.recepcionDeLaCaptura();
      if (typeof r === 'string') {
        this.errorRecepcion.set(r);
        return;
      }
      recepcion = r;
    }
    const observaciones = this.observaciones().trim();
    const cuerpo: DatosDeCompraNueva = {
      compraId: this.compraId,
      proveedorId: proveedor,
      documentoProveedor: documento,
      ...(fecha ? { fechaDocumento: fecha } : {}),
      ...(this.almacenId() ? { almacenId: this.almacenId() as string } : {}),
      ...(observaciones ? { observaciones } : {}),
      lineas: this.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        costoUnitario: l.costo,
      })),
      ...(recepcion ? { recepcionInmediata: recepcion } : {}),
    };
    await this.alResolver(
      await this.op.enviar(
        { tipo: 'compra', operacionId: this.compraId, compraId: this.compraId },
        (k) => this.api.registrarCompra(cuerpo, k),
      ),
    );
  }

  protected async reintentar(): Promise<void> {
    await this.alResolver(await this.op.reintentar());
  }

  protected async consultar(): Promise<void> {
    if ((await this.op.consultar()) !== 'si') return;
    const r = await this.api.obtenerCompra(this.compraId);
    if (r.ok) {
      this.terminar(r.valor);
      return;
    }
    this.cerrarSinLeerla();
  }

  protected cancelarEnvio(): void {
    this.op.cancelarEnvio();
  }

  private async alResolver(
    e: EnvioResuelto<DatosDeOperacion, RespuestaDeCompra> | null,
  ): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.terminar(r.valor);
      return;
    }
    // «Ya estaba registrada»: un envío anterior sí llegó. Es un éxito, no un error.
    if (esYaRegistrada(r.error.codigo)) {
      const c = await this.api.obtenerCompra(this.compraId);
      if (c.ok) this.terminar(c.valor);
      else this.cerrarSinLeerla();
      return;
    }
    this.error.set(r.error);
    const cuerpo = r.error.cuerpo ?? {};
    if (r.error.codigo === 'com.compra.documento_repetido' && typeof cuerpo['folio'] === 'string')
      this.duplicada.set(cuerpo['folio']);
  }

  /** La compra ya está registrada pero no se pudo leer: se avisa y se cierra. */
  private cerrarSinLeerla(): void {
    this.notificaciones.mostrar('La compra quedó registrada');
    this.ref.cerrar(false);
  }

  private terminar(c: Compra): void {
    this.notificaciones.mostrar(`Compra ${c.folio} registrada`);
    this.lineas.set([]);
    this.ref.cerrar(c);
  }
}
