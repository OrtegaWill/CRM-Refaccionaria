import { AVISO_SIN_PESTANA_AL_COMPROBAR } from '@nucleo/comun/operacion-con-diario';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { ComprasServicio, diarioDeComprasDisponible } from '@nucleo/compras';
import type {
  Compra,
  ErrorDeApi,
  LineaDeCompra,
  LineaDeRecepcionNueva,
  Recepcion,
} from '@nucleo/compras';
import { esIgual, esMayor, restar, sumar } from '@nucleo/comun/decimal';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import {
  aCantidad,
  cantidad,
  conMensajeDeConflicto,
  costoUnitario,
  errorDeCantidad,
  importe,
  persona,
  textoDelCampo,
  vaciarCampo,
} from '../inventarios/comun-inv';
import {
  capturaDeLaSesion,
  guardarCierreDelPanel,
  PREGUNTA_DE_DESCARTE,
} from '../inventarios/captura-sesion';
import { AlmacenesDeInv } from '../inventarios/almacenes.servicio';
import { SelectorAlmacen } from '../inventarios/selector-almacen';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { ColaDeLectura } from '../ventas/cola-de-lectura';
import { AvisoOperacion } from './aviso-operacion';
import { CorreccionFormulario } from './correccion-formulario';
import { ETIQUETA_DE_COMPRA, TONO_DE_COMPRA, admiteRecepcion } from './comun-com';
import { DevolucionFormulario } from './devolucion-formulario';
import { lectorDeRecepcion } from './lector-de-recepcion';
import { Lecturas } from './lecturas';
import {
  DatosDeOperacion,
  OperacionDeCompras,
  OperacionRecuperada,
  consultaDeRegistroDe,
  esYaRegistrada,
} from './operacion';
import { conCorrecciones } from './recepcion-vigente';
import { PERMISOS_COM } from './permisos';

type Modo = 'ver' | 'recibir';
type ResultadoDeRecepcion = Awaited<ReturnType<ComprasServicio['registrarRecepcion']>>;
type ResultadoDeAccion = Awaited<ReturnType<ComprasServicio['cerrarCompra']>>;

/**
 * Seguimiento de una compra (IT-038; SPEC-COM-001 §5.1, FR-COM-003 y 004; BR-COM-002 y BR-COM-003; AC-COM-01).
 *
 * - **Recibir** completa o en partes, con lector de código de barras o teclado, sin ratón: cada código leído suma una pieza
 *   recibida a su línea (cola de lectura: nada se descarta porque llegó otro). Lo **dañado** se captura aparte: no reduce lo
 *   pendiente, así la reposición del proveedor entra sin autorización. Recibir **de más** lo decide el servidor: si pasa la
 *   tolerancia responde 428 y la autorización se pide en esta misma terminal (la atiende el interceptor).
 * - Con la respuesta perdida no se recibe otra vez: se repite **ese mismo** envío (misma clave y mismo `recepcionId`) o se
 *   consulta si quedó registrado. Después de recargar, el diario local lo recupera por su identificador.
 * - **Cerrar** una compra parcial que ya no va a llegar y **cancelar** una sin recepciones piden motivo.
 * - **Corregir** una recepción solo hacia menos, y **devolver** a proveedor, se hacen desde la lista de recepciones.
 * - El costo y los importes salen solo con `cat.costo.consultar`: sin él, el servidor no los manda y la pantalla no los pide.
 */
@Component({
  selector: 'app-compra-detalle',
  imports: [Aviso, Boton, Campo, Insignia, AvisoOperacion, Lecturas, Selector, SelectorAlmacen],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @for (r of recuperadas(); track r.operacionId) {
        <ui-aviso [tono]="r.existe === 'si' ? 'correcto' : 'advertencia'" data-recuperada>
          @switch (r.existe) {
            @case ('si') {
              Lo que usted envió antes ({{ nombreDe(r.tipo) }}) sí quedó registrado. No se envía de
              nuevo.
            }
            @case ('no') {
              Lo que usted envió antes ({{ nombreDe(r.tipo) }}) no llegó al servidor. Puede
              capturarlo de nuevo.
            }
            @default {
              No se pudo saber si lo que usted envió antes ({{ nombreDe(r.tipo) }}) quedó
              registrado. Solo se puede consultar, no repetir: no se captura otro igual hasta
              saberlo. Sin red puede seguir con otra operación.
              <button uiBoton type="button" data-consultar-anterior (click)="consultarAnteriores()">
                Consultar si ya se registró
              </button>
            }
          }
        </ui-aviso>
      }
      @if (compra(); as c) {
        <p class="insignias">
          <ui-insignia [tono]="tono(c.estado)" [texto]="etiqueta(c.estado)" />
        </p>
        <dl class="datos" data-datos>
          <dt>Folio</dt>
          <dd>{{ c.folio }}</dd>
          <dt>Proveedor</dt>
          <dd>{{ c.proveedor.nombre }}</dd>
          <dt>Documento del proveedor</dt>
          <dd>{{ c.documentoProveedor }}</dd>
          @if (c.fechaDocumento) {
            <dt>Fecha del documento</dt>
            <dd>{{ c.fechaDocumento }}</dd>
          }
          @if (c.almacenId) {
            <dt>Almacén</dt>
            <dd>{{ almacenes.nombre(c.almacenId) }}</dd>
          }
          @if (c.observaciones) {
            <dt>Observaciones</dt>
            <dd>{{ c.observaciones }}</dd>
          }
          <dt>Registró</dt>
          <dd>{{ persona(c.creadoPor) }} · {{ fecha(c.creadoEn) }}</dd>
          @if (conCosto() && c.importeTotal !== undefined) {
            <dt>Total (sin IVA)</dt>
            <dd data-total>{{ importe(c.importeTotal, c.moneda) }}</dd>
          }
        </dl>

        @if (op.sinPestana()) {
          <ui-aviso tono="peligro" data-sin-pestana>{{ avisoSinPestana }}</ui-aviso>
        }
        <app-aviso-operacion
          que="recepción"
          [fase]="op.fase()"
          [puedeRepetir]="op.hayEnvio"
          (reintentar)="reintentarRecepcion()"
          (consultar)="consultarRecepcion()"
          (cancelar)="cancelarEnvioDeRecepcion()"
        />
        @if (accionPorConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar-accion>
            No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo.
            <button
              uiBoton
              type="button"
              data-reintentar-accion
              [disabled]="ocupado()"
              (click)="reintentarAccion()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (modo() === 'recibir') {
          @if (!diario) {
            <ui-aviso
              tono="advertencia"
              titulo="Este navegador no puede guardar el diario de recepciones"
              data-sin-diario
            >
              Si se pierde la respuesta del servidor, no podrá saber después de recargar si la
              recepción quedó registrada. Puede recibir, pero no cierre ni recargue la pantalla si
              algo falla.
            </ui-aviso>
          }
          @if (veAlmacenes()) {
            <div class="herramientas" data-almacenes>
              <app-selector-almacen
                etiqueta="Almacén de destino (opcional)"
                marcador="El de la compra o el único vendible"
                [deshabilitado]="op.ocupada"
                [(valor)]="almacenId"
              />
              @if (c.danadosDestino === 'noVendible') {
                <ui-selector
                  etiqueta="Almacén de lo dañado"
                  marcador="El definido para lo dañado"
                  [opciones]="almacenesDeDanados()"
                  [deshabilitado]="op.ocupada"
                  [(valor)]="almacenDanadosId"
                />
              }
            </div>
          }
          <form
            class="formulario"
            novalidate
            (submit)="leer($event)"
            aria-label="Lectura de códigos"
            data-lectura
          >
            <ui-campo
              #campoCodigo
              etiqueta="Código de barras o código"
              marcador="Escanee o escriba y pulse Enter: suma una pieza recibida"
              [(valor)]="codigo"
              [error]="errorCodigo()"
              [deshabilitado]="op.ocupada"
            />
          </form>
          <app-lecturas [cola]="cola" />
          @if (aviso()) {
            <p class="ayuda" role="status" data-aviso-lectura>{{ aviso() }}</p>
          }
        }

        <table
          class="tabla-simple"
          [class.tabla-recibiendo]="modo() === 'recibir'"
          aria-label="Productos de la compra"
          data-lineas
        >
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Comprada</th>
              <th scope="col" class="cifra">Recibida</th>
              <th scope="col" class="cifra">Dañada</th>
              <th scope="col" class="cifra">Pendiente</th>
              @if (conCosto()) {
                <th scope="col" class="cifra">Costo</th>
                <th scope="col" class="cifra">Importe</th>
              }
              @if (modo() === 'recibir') {
                <th scope="col" class="cifra">Recibida ahora</th>
                <th scope="col" class="cifra">Dañada ahora</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of c.lineas; track l.id) {
              <tr data-linea>
                <td class="parte">{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
                <td class="cifra">{{ cant(l.recibida) }}</td>
                <td class="cifra">{{ cant(l.danada) }}</td>
                <td class="cifra">{{ cant(l.pendiente) }}</td>
                @if (conCosto()) {
                  <td class="cifra">
                    {{ l.costoUnitario !== undefined ? costo(l.costoUnitario) : '' }}
                  </td>
                  <td class="cifra">
                    {{ l.importe !== undefined ? importe(l.importe, c.moneda) : '' }}
                  </td>
                }
                @if (modo() === 'recibir') {
                  <td class="cifra">
                    <input
                      class="entrada-cantidad"
                      type="text"
                      inputmode="decimal"
                      data-recibida-linea
                      (keydown.enter)="volverALectura($event)"
                      [attr.aria-label]="'Cantidad recibida ahora de ' + l.nombre"
                      [disabled]="op.ocupada"
                      [value]="recibida()[l.id] ?? ''"
                      (input)="poner(recibida, l.id, $any($event.target).value)"
                    />
                    @if (exceso(l); as x) {
                      <span class="ayuda" data-exceso
                        >Excede lo comprado en {{ cant(x) }}: pedirá autorización.</span
                      >
                    }
                  </td>
                  <td class="cifra">
                    <input
                      class="entrada-cantidad"
                      type="text"
                      inputmode="decimal"
                      data-danada-linea
                      (keydown.enter)="volverALectura($event)"
                      [attr.aria-label]="'Cantidad dañada ahora de ' + l.nombre"
                      [disabled]="op.ocupada"
                      [value]="danada()[l.id] ?? ''"
                      (input)="poner(danada, l.id, $any($event.target).value)"
                    />
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
        @if (errorModo()) {
          <p class="ayuda" role="alert" data-error-modo>{{ errorModo() }}</p>
        }

        @if (modo() === 'ver') {
          <section class="seccion" aria-labelledby="titulo-recepciones-compra">
            <h3 id="titulo-recepciones-compra">Recepciones</h3>
            @if (errorRecepciones(); as e) {
              <ui-aviso tono="peligro" data-error-recepciones>{{ e.mensaje }}</ui-aviso>
            } @else if (recepciones().length === 0) {
              <p class="ayuda" data-sin-recepciones>Todavía no se recibe nada de esta compra.</p>
            } @else {
              <ul class="recepciones" data-recepciones>
                @for (r of recepciones(); track r.id) {
                  <li data-recepcion>
                    <span>
                      <strong>{{ r.folio }}</strong>
                      @if (r.tipo === 'correccion') {
                        <ui-insignia tono="advertencia" texto="Corrección" />
                      }
                      · {{ persona(r.creadoPor) }} · {{ fecha(r.creadoEn) }} · {{ r.lineas.length }}
                      {{ r.lineas.length === 1 ? 'producto' : 'productos' }}
                    </span>
                    <span class="acciones-fila">
                      @if (r.tipo !== 'correccion' && puedeRecibir()) {
                        <button
                          uiBoton
                          type="button"
                          data-corregir
                          [attr.aria-label]="'Corregir la recepción ' + r.folio"
                          [disabled]="bloqueado()"
                          (click)="corregir(r)"
                        >
                          Corregir
                        </button>
                      }
                      @if (r.tipo !== 'correccion' && puedeDevolver()) {
                        <button
                          uiBoton
                          type="button"
                          data-devolver
                          [attr.aria-label]="'Devolver a proveedor de la recepción ' + r.folio"
                          [disabled]="bloqueado()"
                          (click)="devolver(r)"
                        >
                          Devolver al proveedor
                        </button>
                      }
                    </span>
                  </li>
                }
              </ul>
            }
          </section>
        }

        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cerrar-panel
            (click)="modo() === 'ver' ? ref.intentarCerrar(huboCambio()) : cancelarModo()"
          >
            {{ modo() === 'ver' ? 'Cerrar' : 'Cancelar' }}
          </button>
          @if (modo() === 'ver') {
            @if (c.estado === 'registrada' && puedeCompra()) {
              <button
                uiBoton
                type="button"
                variante="destructivo"
                data-cancelar-compra
                [disabled]="bloqueado()"
                (click)="cancelarCompra()"
              >
                Cancelar compra
              </button>
            }
            @if (c.estado === 'parcial' && puedeCompra()) {
              <button
                uiBoton
                type="button"
                data-cerrar-compra
                [disabled]="bloqueado()"
                (click)="cerrarCompra()"
              >
                Cerrar compra
              </button>
            }
            @if (admite(c.estado) && puedeRecibir()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                data-recibir
                [disabled]="bloqueado()"
                (click)="prepararRecepcion()"
              >
                Recibir
              </button>
            }
          } @else {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-confirmar-recepcion
              [disabled]="bloqueado() || cola.ocupada()"
              (click)="recibir()"
            >
              Confirmar recepción
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Cargando compra…</p>
      }
    </div>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  styles: [
    `
      /*
       * Que la tabla de productos quepa en el panel a 1280×720 sin desplazar a lo ancho, aun con Costo e Importe (IT-1405):
       * relleno compacto, como las tablas del panel lateral, y el producto parte un código o nombre largo.
       */
      .tabla-simple[data-lineas]:not(.tabla-recibiendo) th,
      .tabla-simple[data-lineas]:not(.tabla-recibiendo) td {
        padding-inline: var(--space-2);
      }
      .tabla-simple[data-lineas] td.parte {
        overflow-wrap: anywhere;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CompraDetalle {
  private readonly api = inject(ComprasServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };

  /** La recepción: con la respuesta perdida solo sale ese mismo envío (misma clave y mismo `recepcionId`). */
  protected readonly op = new OperacionDeCompras<ResultadoDeRecepcion>(
    () => this.sesion.usuario(),
    consultaDeRegistroDe(this.api),
  );
  /** Cerrar y cancelar: un envío sin respuesta queda congelado con su cuerpo, versión y clave exactos. */
  private readonly congelado = new EnvioCongelado<string, ResultadoDeAccion>();
  protected readonly accionPorConfirmar = this.congelado.porConfirmar;
  protected readonly diario = diarioDeComprasDisponible();

  protected readonly compra = signal<Compra | null>(null);
  protected readonly recepciones = signal<readonly Recepcion[]>([]);
  protected readonly errorRecepciones = signal<ErrorDeApi | null>(null);
  protected readonly avisoSinPestana = AVISO_SIN_PESTANA_AL_COMPROBAR;
  protected readonly recuperadas = this.op.recuperadas;
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorModo = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly modo = signal<Modo>('ver');
  /** Con algo enviándose o sin confirmar no sale ninguna otra acción: solo repetir ese mismo envío. */
  protected readonly bloqueado = computed(
    () => this.ocupado() || this.op.fase() !== 'libre' || this.accionPorConfirmar(),
  );
  protected readonly huboCambio = signal(false);
  protected readonly recibida = signal<Record<string, string>>({});
  protected readonly danada = signal<Record<string, string>>({});
  protected readonly codigo = signal('');
  /** Sin elegir, no viajan: el servidor resuelve el destino (SPEC-COM-001 §5.1). */
  protected readonly almacenId = signal<string | null>(null);
  protected readonly almacenDanadosId = signal<string | null>(null);
  protected readonly almacenesDeDanados = computed<OpcionSelector[]>(() =>
    this.almacenes
      .activos()
      .filter((a) => a.tipo === 'noVendible')
      .map((a) => ({ valor: a.id, etiqueta: `${a.clave} · ${a.nombre}` })),
  );
  protected readonly errorCodigo = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  private readonly campoCodigo = viewChild('campoCodigo', { read: ElementRef });

  /** Los identificadores de la recepción en curso: se generan una vez y se reutilizan hasta que quede registrada. */
  private recepcionId = uuidV7();
  private readonly recepcionLineaIds = new Map<string, string>();

  protected readonly cola = new ColaDeLectura(
    lectorDeRecepcion(
      () => this.compra()?.lineas ?? [],
      this.catalogo,
      () => tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarConceptos),
    ),
    (r) => this.sumarLeida(r.conceptoId),
    // La lectura es de ESTA recepción: una respuesta tardía de otra jamás entra a la siguiente.
    () => this.recepcionId,
  );

  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  protected readonly puedeCompra = this.permiso(PERMISOS_COM.compra);
  protected readonly puedeRecibir = this.permiso(PERMISOS_COM.recibir);
  protected readonly puedeDevolver = this.permiso(PERMISOS_COM.devolver);
  /** El costo y los importes los manda el servidor solo con `cat.costo.consultar`: sin él, ni columnas. */
  protected readonly conCosto = this.permiso(PERMISOS_COM.costo);
  protected readonly veAlmacenes = this.permiso(PERMISOS_COM.consultarAlmacenes);

  protected etiqueta = (e: Compra['estado']) => ETIQUETA_DE_COMPRA[e];
  protected tono = (e: Compra['estado']) => TONO_DE_COMPRA[e];
  protected admite = admiteRecepcion;
  protected persona = persona;
  protected fecha = mostrarFecha;
  protected cant = cantidad;
  protected costo = costoUnitario;
  protected importe = importe;
  protected nombreDe = (t: OperacionRecuperada['tipo']) =>
    ({
      compra: 'la compra',
      recepcion: 'la recepción',
      correccion: 'la corrección',
      devolucion: 'la devolución',
    })[t];

  /** Hay una recepción a medias (algo escrito, algo leído o un envío por confirmar). */
  private readonly hayCaptura = () =>
    (this.op.fase() !== 'libre' && this.op.fase() !== 'otra-pestana') ||
    this.congelado.porConfirmar() ||
    this.cola.ocupada() ||
    (this.modo() !== 'ver' &&
      [this.recibida(), this.danada()].some((m) => Object.values(m).some((v) => v.trim() !== '')));

  constructor() {
    if (tienePermiso(this.sesion.permisos(), PERMISOS_COM.consultarAlmacenes))
      void this.almacenes.asegurar();
    void this.iniciar();
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    capturaDeLaSesion(this.hayCaptura, () => {
      this.modo.set('ver');
      this.recibida.set({});
      this.danada.set({});
      this.vaciarAlmacenes();
      this.codigo.set('');
      vaciarCampo(this.campoCodigo());
      this.aviso.set(null);
      this.cola.vaciar();
      this.op.descartar();
      this.congelado.descartar();
      this.compra.set(null);
      this.recepciones.set([]);
    });
  }

  private async iniciar(): Promise<void> {
    // Lo que se envió antes de recargar se consulta por su identificador antes de dejar capturar nada.
    await this.op.recuperar(this.datos.id);
    if (this.recuperadas().some((r) => r.existe === 'si')) this.huboCambio.set(true);
    await this.cargar();
  }

  private async cargar(): Promise<void> {
    const [c, r] = await Promise.all([
      this.api.obtenerCompra(this.datos.id),
      this.api.listarRecepciones(this.datos.id),
    ]);
    if (c.ok) {
      this.compra.set(c.valor);
      this.error.set(null);
    } else this.error.set(c.error);
    if (r.ok) {
      this.recepciones.set(r.valor.datos);
      this.errorRecepciones.set(null);
    } else this.errorRecepciones.set(r.error);
  }

  protected poner(
    s: ReturnType<typeof signal<Record<string, string>>>,
    id: string,
    v: string,
  ): void {
    s.update((m) => ({ ...m, [id]: v }));
  }

  /**
   * Lo que ya se pasa de lo comprado con lo de esta vez; solo informa: la autorización la pide el servidor. La misma regla que él
   * (C-02): si lo dañado entra a inventario (`noVendible`) y hay dañadas ahora, es el mayor de buenas más dañadas sobre lo
   * comprado y de las dañadas acumuladas sobre lo comprado; si no, solo cuentan las buenas.
   */
  protected exceso(l: LineaDeCompra): number | null {
    const rt = (this.recibida()[l.id] ?? '').trim();
    const r = rt === '' ? 0 : aCantidad(rt);
    if (r === null) return null;
    let x = restar(sumar(l.recibida, r), l.cantidad);
    if (this.compra()?.danadosDestino === 'noVendible') {
      const dt = (this.danada()[l.id] ?? '').trim();
      const d = dt === '' ? 0 : aCantidad(dt);
      if (d === null) return null;
      if (esMayor(d, 0)) {
        x = restar(sumar(sumar(l.recibida, r), d), l.cantidad);
        const deDanadas = restar(sumar(l.danada, d), l.cantidad);
        if (esMayor(deDanadas, x)) x = deDanadas;
      }
    }
    return esMayor(x, 0) ? x : null;
  }

  protected async cancelarModo(): Promise<void> {
    if (this.hayCaptura() && !(await confirmar(this.superposicion, PREGUNTA_DE_DESCARTE))) return;
    this.modo.set('ver');
    this.errorModo.set(null);
    this.cola.vaciar();
  }

  // ---- recibir ----

  protected prepararRecepcion(): void {
    // Una captura nueva es otra recepción: identificadores nuevos, salvo que haya un envío por confirmar (ese no se toca).
    if (this.op.fase() === 'libre') {
      this.recepcionId = uuidV7();
      this.recepcionLineaIds.clear();
      this.cola.vaciar();
    }
    this.recibida.set({});
    this.danada.set({});
    this.vaciarAlmacenes();
    this.codigo.set('');
    this.aviso.set(null);
    this.errorModo.set(null);
    this.error.set(null);
    this.modo.set('recibir');
    this.enfocarCodigo();
  }

  private vaciarAlmacenes(): void {
    this.almacenId.set(null);
    this.almacenDanadosId.set(null);
  }

  private enfocarCodigo(): void {
    setTimeout(() =>
      (this.campoCodigo()?.nativeElement as HTMLElement | undefined)
        ?.querySelector('input')
        ?.focus(),
    );
  }

  /** Enter en una cantidad escrita a mano deja el foco listo para la siguiente lectura (IT-330, K5). */
  protected volverALectura(evento: Event): void {
    evento.preventDefault();
    (this.campoCodigo()?.nativeElement as HTMLElement | undefined)?.querySelector('input')?.focus();
  }

  /**
   * Vacía el campo avisando con `input`: si el lector escribe el código entero sin que la pantalla se repinte, vaciar solo
   * el modelo no cambia nada y el texto volvería al campo, con la lectura siguiente pegada detrás.
   */
  private soltarCodigo(): void {
    vaciarCampo(this.campoCodigo());
    (this.campoCodigo()?.nativeElement as HTMLElement | undefined)
      ?.querySelector('input')
      ?.dispatchEvent(new Event('input'));
    this.codigo.set('');
  }

  /** Un código leído entra a la cola y el campo queda libre al instante para el siguiente (L29). */
  protected leer(evento: Event): void {
    evento.preventDefault();
    const texto = textoDelCampo(this.campoCodigo(), this.codigo()).trim();
    this.aviso.set(null);
    if (!texto) {
      this.errorCodigo.set('Escanee o escriba un código.');
      return;
    }
    this.errorCodigo.set(null);
    this.soltarCodigo();
    this.cola.encolar(texto);
    this.enfocarCodigo();
  }

  /** La cola agrega el resultado de cada código en su turno: suma una pieza recibida a su línea. */
  private sumarLeida(conceptoId: string): void {
    const l = this.compra()?.lineas.find((x) => x.conceptoId === conceptoId);
    if (!l) return;
    const ahora = sumar(aCantidad(this.recibida()[l.id] ?? '') ?? 0, 1);
    this.poner(this.recibida, l.id, String(ahora));
    this.aviso.set(`${l.codigo}: ${cantidad(ahora)} recibidas ahora.`);
  }

  /** Solo viajan las líneas con algo que recibir o dañar. Lo dañado no cuenta contra lo pendiente. */
  protected async recibir(): Promise<void> {
    const c = this.compra();
    if (!c || this.ocupado() || this.op.ocupada || this.cola.ocupada()) return;
    const lineas: LineaDeRecepcionNueva[] = [];
    const almacenId = this.almacenId();
    const danadosId = this.almacenDanadosId();
    for (const l of c.lineas) {
      const rt = (this.recibida()[l.id] ?? '').trim();
      const dt = (this.danada()[l.id] ?? '').trim();
      const r = rt === '' ? 0 : aCantidad(rt);
      const d = dt === '' ? 0 : aCantidad(dt);
      if (r === null || d === null) {
        this.errorModo.set(errorDeCantidad(`${rt}${dt}`, `Revise las cantidades de ${l.nombre}.`));
        return;
      }
      if (esIgual(r, 0) && esIgual(d, 0)) continue;
      let recepcionLineaId = this.recepcionLineaIds.get(l.id);
      if (!recepcionLineaId) this.recepcionLineaIds.set(l.id, (recepcionLineaId = uuidV7()));
      lineas.push({
        recepcionLineaId,
        compraLineaId: l.id,
        cantidadRecibida: r,
        cantidadDanada: d,
        ...(c.danadosDestino === 'noVendible' && danadosId && esMayor(d, 0)
          ? { almacenDanadosId: danadosId }
          : {}),
      });
    }
    if (lineas.length === 0) {
      this.errorModo.set('Capture al menos una pieza recibida o dañada.');
      return;
    }
    this.errorModo.set(null);
    this.error.set(null);
    const cuerpo = {
      recepcionId: this.recepcionId,
      ...(almacenId ? { almacenId } : {}),
      lineas,
    };
    this.ocupado.set(true);
    const e = await this.op.enviar(
      { tipo: 'recepcion', operacionId: this.recepcionId, compraId: c.id },
      (k) => this.api.registrarRecepcion(c.id, cuerpo, k),
    );
    await this.alResolverRecepcion(e);
  }

  protected async reintentarRecepcion(): Promise<void> {
    this.ocupado.set(true);
    await this.alResolverRecepcion(await this.op.reintentar());
  }

  /** Vuelve a preguntar por lo que quedó sin saberse al recargar; si sí quedó, la compra se lee de nuevo. */
  protected async consultarAnteriores(): Promise<void> {
    await this.op.consultarRecuperadas();
    if (this.recuperadas().some((r) => r.existe === 'si')) {
      this.huboCambio.set(true);
      await this.cargar();
    }
  }

  protected async consultarRecepcion(): Promise<void> {
    const resultado = await this.op.consultar();
    // «Comprobar de nuevo» pudo recuperar lo que dejó una pestaña ya cerrada.
    if (this.recuperadas().some((r) => r.existe === 'si')) {
      this.huboCambio.set(true);
      await this.cargar();
    }
    if (resultado === 'si') {
      this.recibida.set({});
      this.danada.set({});
      this.terminarRecepcion('Recepción registrada');
      await this.cargar();
    }
  }

  protected cancelarEnvioDeRecepcion(): void {
    this.op.cancelarEnvio();
  }

  private async alResolverRecepcion(
    e: EnvioResuelto<DatosDeOperacion, ResultadoDeRecepcion> | null,
  ): Promise<void> {
    this.ocupado.set(false);
    if (!e || e.destino === 'por-confirmar') return;
    const r = e.resultado;
    if (r.ok) {
      this.terminarRecepcion(`Recepción ${r.valor.folio} registrada`);
      await this.cargar();
      return;
    }
    // «Ya estaba registrada»: un envío anterior sí llegó. Es un éxito, no un error.
    if (esYaRegistrada(r.error.codigo)) {
      this.terminarRecepcion('Recepción registrada');
      await this.cargar();
      return;
    }
    // No se registró nada. Otra persona pudo haber recibido antes: se vuelve a leer y lo capturado se conserva para revisarlo.
    await this.cargar();
    this.error.set(
      conMensajeDeConflicto(
        r.error,
        'Otra persona cambió esta compra mientras usted trabajaba. Ya se volvió a leer: revise lo que ve y lo que usted capturó, y confirme de nuevo.',
      ),
    );
  }

  private terminarRecepcion(texto: string): void {
    this.notificaciones.mostrar(texto);
    this.huboCambio.set(true);
    this.modo.set('ver');
    this.recibida.set({});
    this.danada.set({});
    this.cola.vaciar();
    // La siguiente recepción es otra: identificadores nuevos.
    this.recepcionId = uuidV7();
    this.recepcionLineaIds.clear();
  }

  // ---- cerrar y cancelar ----

  private async aplicarAccion(
    llamada: (clave: string) => Promise<ResultadoDeAccion>,
    exito: string,
  ): Promise<void> {
    if (this.congelado.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolverAccion(await this.congelado.enviar(exito, llamada));
  }

  protected async reintentarAccion(): Promise<void> {
    if (this.ocupado() || !this.congelado.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolverAccion(await this.congelado.reintentar());
  }

  private async alResolverAccion(
    e: EnvioResuelto<string, ResultadoDeAccion> | null,
  ): Promise<void> {
    if (!e || e.destino === 'por-confirmar') {
      this.ocupado.set(false);
      return;
    }
    const r = e.resultado;
    if (!r.ok) {
      // Otra persona cambió la compra: se vuelve a leer; nada se reenvía solo.
      if (r.error.codigo === 'core.version_obsoleta') await this.cargar();
      this.ocupado.set(false);
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió esta compra mientras usted trabajaba. Ya se volvió a leer: revise lo que ve y confirme de nuevo.',
        ),
      );
      return;
    }
    this.ocupado.set(false);
    this.notificaciones.mostrar(e.datos);
    this.compra.set(r.valor);
    this.huboCambio.set(true);
    await this.cargar();
  }

  protected async cancelarCompra(): Promise<void> {
    const c = this.compra();
    if (!c || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cancelar compra',
      mensaje: 'Solo se cancela una compra sin recepciones. Queda cancelada con su folio.',
      textoConfirmar: 'Cancelar compra',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    await this.aplicarAccion(
      (k) => this.api.cancelarCompra(c.id, { motivo, version: c.version }, k),
      'Compra cancelada',
    );
  }

  protected async cerrarCompra(): Promise<void> {
    const c = this.compra();
    if (!c || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cerrar compra',
      mensaje:
        'Lo que falta ya no va a llegar. Lo recibido se queda como está, no se mueve inventario y la compra no admite más recepciones.',
      textoConfirmar: 'Cerrar compra',
      obligatorio: true,
    });
    if (!motivo) return;
    await this.aplicarAccion(
      (k) => this.api.cerrarCompra(c.id, { motivo, version: c.version }, k),
      'Compra cerrada',
    );
  }

  // ---- corregir y devolver ----

  protected async corregir(r: Recepcion): Promise<void> {
    const c = this.compra();
    if (!c || this.ocupado()) return;
    const ref = this.superposicion.abrirPanel<boolean, { compra: Compra; recepcion: Recepcion }>(
      CorreccionFormulario,
      {
        titulo: `Corregir ${r.folio}`,
        datos: { compra: c, recepcion: conCorrecciones(r, this.recepciones()) },
        ancho: 'amplio',
      },
    );
    await this.alCerrarPanel(ref);
  }

  protected async devolver(r: Recepcion): Promise<void> {
    const c = this.compra();
    if (!c || this.ocupado()) return;
    const ref = this.superposicion.abrirPanel<boolean, { compra: Compra; recepcion: Recepcion }>(
      DevolucionFormulario,
      {
        titulo: `Devolver a proveedor de ${r.folio}`,
        datos: { compra: c, recepcion: conCorrecciones(r, this.recepciones()) },
        ancho: 'amplio',
      },
    );
    await this.alCerrarPanel(ref);
  }

  /** Se relee sea cual sea el resultado: tras un conflicto de versión, reabrir debe partir de lo vigente. */
  private async alCerrarPanel(ref: RefSuperposicion<boolean>): Promise<void> {
    if ((await firstValueFrom(ref.cerrado)) === true) this.huboCambio.set(true);
    if (this.compra()) await this.cargar();
  }
}
