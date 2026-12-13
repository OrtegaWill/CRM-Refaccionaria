import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { ArchivosServicio, motivoDeRechazoDeArchivo } from '@nucleo/archivos/archivos.servicio';
import { esMayor, formatearCantidad, leerDecimal } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { ArchivosDeEntidad } from '../archivos/archivos-de-entidad';
import { descargarArchivo } from '../reportes/descargar';
import { ENTIDAD_FIRMA_ENTREGA, ENTIDAD_FOTOS_ENTREGA, EntregaServicio } from './entrega.servicio';
import type {
  DocumentoParaEntrega,
  Entregada,
  Entregar,
  EntregaPrevia,
  GarantiaPedida,
  PasadoACredito,
  PasarACredito,
} from './entrega.tipos';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { fechaCorta, fechaHora } from './etiquetas';
import { FirmaEnPantalla } from './firma-pantalla';
import { FotosDeIngreso } from './fotos';
import { GarantiasServicio } from './garantias.servicio';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { LineaDeOrden } from './surtido.tipos';

type Modo = 'firma' | 'archivo' | 'motivo';
const MODOS: OpcionSegmentada<Modo>[] = [
  { valor: 'firma', etiqueta: 'Firma en pantalla' },
  { valor: 'archivo', etiqueta: 'Documento escaneado' },
  { valor: 'motivo', etiqueta: 'No firma: motivo' },
];

interface Garantia {
  readonly dias: string;
  readonly uso: string;
  readonly condiciones: string;
}

/**
 * Crédito y entrega de la unidad (SPEC-TAL-004 §6.1 puntos 7, 8, 10 y 12). El estado del pago y los importes son los del
 * servidor; la pantalla no los calcula. Con saldo, entregar pide autorización (428). Sirve también en teléfono.
 */
@Component({
  selector: 'app-taller-entrega',
  imports: [ArchivosDeEntidad, Aviso, Boton, FirmaEnPantalla, FotosDeIngreso, Segmentado],
  template: `
    <div class="paso" role="group" aria-label="Entrega de la unidad">
      <h3>Entrega</h3>
      @if (errorDeLectura(); as e) {
        <ui-aviso tono="peligro" data-error-lectura>{{ e }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-entrega>{{ e }}</ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir-envio
            [disabled]="envio.sinServidor()"
            (click)="envio.reintentar()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }
      @if (acreditado(); as c) {
        <ui-aviso tono="correcto" data-acreditado>
          Pasado a crédito. Vence el {{ fecha(c.vence) }}.
          @if (verImportes() && c.importeACredito !== undefined) {
            Importe a crédito: {{ importe(c.importeACredito) }}.
          }
        </ui-aviso>
      }

      @if (registro(); as g) {
        <ui-aviso tono="correcto" data-entregada>Unidad entregada: {{ pago(g) }}.</ui-aviso>
        @if (guardada(); as s) {
          <ul class="lista" data-entrega-guardada>
            <li data-entrego>Entregó: {{ s.entrego.nombre }}</li>
            <li data-recibio-guardado>Recibió: {{ s.recibioNombre }}</li>
            <li data-momento>Fecha: {{ momento(s.momento) }}</li>
            <li data-lectura-guardada>
              Lectura de salida:
              {{ s.lecturaUsoSalida === null ? 'sin lectura' : numero(s.lecturaUsoSalida) }}
            </li>
            <li data-aceptacion>
              @if (s.sinAceptacionMotivo) {
                No firmó: {{ s.sinAceptacionMotivo }}
              } @else if (s.aceptacionArchivoId) {
                <button
                  uiBoton
                  type="button"
                  class="grande"
                  data-descargar-firma
                  [disabled]="descargando()"
                  (click)="descargarFirma(s.aceptacionArchivoId)"
                >
                  Descargar firma del cliente
                </button>
              } @else {
                Con firma del cliente; la ve quien consulta todas las órdenes.
              }
            </li>
          </ul>
        }
        @if (g.garantias.length) {
          <h4>Garantías</h4>
          <ul class="lista" data-garantias-otorgadas>
            @for (x of g.garantias; track x.id) {
              <li>
                {{ nombre(x.lineaId) }}:
                @if (x.vigenteHastaFecha) {
                  hasta el {{ fecha(x.vigenteHastaFecha) }}
                }
                @if (x.vigenteHastaUso !== undefined) {
                  hasta {{ numero(x.vigenteHastaUso) }} de uso
                }
                @if (x.condiciones) {
                  · {{ x.condiciones }}
                }
              </li>
            }
          </ul>
        } @else {
          <p data-sin-garantias>Sin garantías otorgadas.</p>
        }
      } @else if (datos(); as d) {
        @if (orden().estado === 'entregada') {
          <ui-aviso tono="correcto" data-ya-entregada>La unidad ya se entregó.</ui-aviso>
        }
        <p class="estado-pago" role="status" data-estado-pago>{{ estadoDePago(d) }}</p>
        @if (d.documentos.length) {
          <ul class="lista" data-documentos>
            @for (x of d.documentos; track x.id) {
              <li>
                {{ x.folio }} · {{ x.clase === 'principal' ? 'Principal' : 'Complementario' }} ·
                {{ x.estado }}
                @if (verImportes() && x.total !== undefined) {
                  · Total {{ importe(x.total) }} · Por pagar {{ importe(x.saldoPorPagar) }}
                }
              </li>
            }
          </ul>
        }

        @if (d.condicionPago === 'documentoCancelado') {
          @if (orden().estado === 'listaEntrega') {
            <ui-aviso tono="advertencia" data-documento-cancelado>
              El documento de la orden está cancelado: primero hay que volver a cerrar.
            </ui-aviso>
            @if (puedeCerrar()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande solo-escritorio"
                data-volver-a-cerrar
                [disabled]="envio.ocupado()"
                (click)="volverACerrar.emit()"
              >
                Volver a cerrar
              </button>
            } @else {
              <p data-sin-permiso-cierre>Quien puede volver a cerrar la orden es otra persona.</p>
            }
          }
        } @else if (orden().estado === 'listaEntrega') {
          @if (d.condicionPago === 'conSaldo') {
            <div class="acciones">
              <button
                uiBoton
                type="button"
                class="grande"
                data-revisar-cobro
                [disabled]="releyendo() || envio.ocupado()"
                (click)="cargar()"
              >
                Ya se cobró, revisar
              </button>
              @if (puedePasarACredito()) {
                @for (x of conSaldo(); track x.id) {
                  <button
                    uiBoton
                    type="button"
                    class="grande"
                    [attr.data-pasar-a-credito]="x.clase"
                    [disabled]="envio.bloqueado() || releyendo() || subiendo()"
                    (click)="pasarACredito(x)"
                  >
                    Pasar a crédito
                    @if (conSaldo().length > 1) {
                      {{ x.folio }}
                    }
                  </button>
                }
              }
            </div>
          }
          @if (esperandoAutorizacion()) {
            <ui-aviso tono="advertencia" data-esperando-autorizacion>
              Esperando autorización. Cuando esté resuelta, vuelva a intentarlo.
            </ui-aviso>
          }

          @if (puedeEntregar()) {
            <div class="campo-nativo">
              <label for="lectura-salida">
                Lectura de salida
                @if (d.lecturaIngreso !== null) {
                  (ingreso: {{ numero(d.lecturaIngreso) }})
                }
              </label>
              <input
                id="lectura-salida"
                data-lectura
                inputmode="decimal"
                [value]="lectura()"
                [disabled]="fijo()"
                (input)="capturarLectura($any($event.target).value)"
              />
            </div>
            <div class="campo-nativo">
              <label for="recibio">Quién recibe</label>
              <input
                id="recibio"
                data-recibio
                maxlength="200"
                [value]="recibio()"
                [disabled]="fijo()"
                (input)="recibio.set($any($event.target).value)"
              />
            </div>

            @if (lineasConGarantia().length) {
              <h4>Garantías por línea</h4>
              @if (!puedeGarantizar()) {
                <p data-garantias-fijas>
                  Se otorgan las propuestas; cambiarlas es de otra persona.
                </p>
              }
              <ul class="lista tarjetas">
                @for (id of lineasConGarantia(); track id) {
                  <li class="tarjeta" [attr.data-garantia]="id">
                    <strong>{{ nombre(id) }}</strong>
                    <div class="rejilla">
                      <div class="campo-nativo">
                        <label [for]="'ga-dias-' + id">Días</label>
                        <input
                          [id]="'ga-dias-' + id"
                          data-dias
                          inputmode="numeric"
                          [value]="garantia(id).dias"
                          [disabled]="fijo() || !puedeGarantizar()"
                          (input)="capturarGarantia(id, { dias: $any($event.target).value })"
                        />
                      </div>
                      <div class="campo-nativo">
                        <label [for]="'ga-uso-' + id">Uso</label>
                        <input
                          [id]="'ga-uso-' + id"
                          data-uso
                          inputmode="decimal"
                          [value]="garantia(id).uso"
                          [disabled]="fijo() || !puedeGarantizar()"
                          (input)="capturarGarantia(id, { uso: $any($event.target).value })"
                        />
                      </div>
                      <div class="campo-nativo">
                        <label [for]="'ga-cond-' + id">Condiciones</label>
                        <input
                          [id]="'ga-cond-' + id"
                          data-condiciones-garantia
                          maxlength="1000"
                          [value]="garantia(id).condiciones"
                          [disabled]="fijo() || !puedeGarantizar()"
                          (input)="capturarGarantia(id, { condiciones: $any($event.target).value })"
                        />
                      </div>
                    </div>
                  </li>
                }
              </ul>
            }

            <h4>Firma del cliente</h4>
            <ui-segmentado
              etiqueta="Forma de aceptación"
              [opciones]="modos"
              [valor]="modo()"
              (valorChange)="elegir($event)"
            />
            @switch (modo()) {
              @case ('firma') {
                @if (firma()) {
                  <p data-firma-lista>Firma capturada.</p>
                }
                <button
                  uiBoton
                  type="button"
                  class="grande"
                  data-abrir-firma
                  [disabled]="fijo()"
                  (click)="lienzoAbierto.set(true)"
                >
                  {{ firma() ? 'Firmar de nuevo' : 'Firmar en pantalla' }}
                </button>
              }
              @case ('archivo') {
                <div class="campo-nativo">
                  <label for="archivo-entrega">Documento firmado (imagen o PDF)</label>
                  <input
                    id="archivo-entrega"
                    type="file"
                    accept="image/jpeg,image/png,application/pdf"
                    data-archivo
                    [disabled]="fijo()"
                    (change)="elegirArchivo($event)"
                  />
                  @if (archivo(); as f) {
                    <p data-archivo-elegido>{{ f.name }}</p>
                  }
                </div>
              }
              @case ('motivo') {
                <div class="campo-nativo">
                  <label for="motivo-entrega">Motivo por el que no firma</label>
                  <textarea
                    id="motivo-entrega"
                    data-motivo
                    maxlength="300"
                    [value]="motivo()"
                    [disabled]="fijo()"
                    (input)="motivo.set($any($event.target).value)"
                  ></textarea>
                </div>
              }
            }
          }
        }
      } @else if (releyendo()) {
        <p data-cargando>Cargando la entrega…</p>
      }
      @if (muestraCaptura() || fotosSinSubir() > 0) {
        <app-taller-fotos
          titulo="Fotografías de entrega"
          textoVacio="Todavía no hay fotografías. Son opcionales y se toman antes de entregar."
          [entidad]="entidadDeFotos"
          [ordenId]="orden().id"
          [soloPendientes]="!muestraCaptura()"
          (sinSubir)="fotosSinSubir.set($event)"
        />
      }
      @if (registro() && fotosSinSubir() === 0) {
        <app-archivos-de-entidad
          data-fotos-guardadas
          titulo="Fotografías de entrega"
          textoVacio="No hay fotografías de entrega."
          [entidad]="entidadDeFotos"
          [entidadId]="orden().id"
        />
      }
      @if (muestraCaptura()) {
        @if (errorCaptura(); as e) {
          <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            class="grande"
            data-entregar
            [disabled]="envio.bloqueado() || releyendo() || subiendo()"
            (click)="entregar()"
          >
            {{
              datos()!.condicionPago === 'conSaldo' ? 'Entregar con saldo' : 'Entregar la unidad'
            }}
          </button>
        </div>
      }
      @if (registro() || orden().estado === 'entregada') {
        <button
          uiBoton
          type="button"
          class="grande"
          data-comprobante-entrega
          [disabled]="descargando()"
          (click)="descargarComprobante()"
        >
          Descargar comprobante de entrega
        </button>
        @if (errorComprobante(); as e) {
          <ui-aviso tono="peligro" data-error-comprobante-entrega>{{ e }}</ui-aviso>
        }
      }
      @if (!guardada()) {
        <button
          uiBoton
          type="button"
          data-actualizar-entrega
          [disabled]="releyendo() || envio.ocupado()"
          (click)="cargar()"
        >
          Actualizar
        </button>
      }
      @if (lienzoAbierto()) {
        <app-taller-firma (firmada)="alFirmar($event)" (cancelar)="lienzoAbierto.set(false)" />
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EntregaDeLaOrden {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();
  readonly volverACerrar = output<void>();
  /** Lo que la última lectura dijo del documento principal: cancelado o no. */
  readonly principalCancelado = output<boolean>();

  private readonly api = inject(EntregaServicio);
  private readonly garantiasApi = inject(GarantiasServicio);
  private readonly surtido = inject(SurtidoServicio);
  private readonly archivos = inject(ArchivosServicio);
  private readonly sesion = inject(SesionServicio);
  readonly envio = new EnvioDeOrden();
  private readonly entregaId = new IdDeCaptura();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly modos = MODOS;
  protected readonly numero = formatearCantidad;
  protected readonly fecha = fechaCorta;
  protected readonly momento = fechaHora;
  protected readonly entidadDeFotos = ENTIDAD_FOTOS_ENTREGA;
  /** Fotografías sin subir: la ficha pide confirmar antes de salir. */
  readonly fotosSinSubir = signal(0);

  protected readonly descargando = signal(false);
  protected readonly errorComprobante = signal<string | null>(null);

  protected readonly datos = signal<EntregaPrevia | null>(null);
  protected readonly releyendo = signal(false);
  protected readonly subiendo = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorDeLectura = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly esperandoAutorizacion = signal(false);
  protected readonly entregada = signal<Entregada | null>(null);
  protected readonly acreditado = signal<PasadoACredito | null>(null);
  protected readonly lectura = signal('');
  protected readonly recibio = signal('');
  protected readonly motivo = signal('');
  protected readonly modo = signal<Modo>('firma');
  protected readonly firma = signal<File | null>(null);
  protected readonly archivo = signal<File | null>(null);
  protected readonly lienzoAbierto = signal(false);
  /** Solo lo que la persona cambió; lo demás sale de la propuesta del servidor. */
  private readonly garantias = signal<Readonly<Record<string, Garantia>>>({});
  private readonly lineasDeOrden = signal<readonly LineaDeOrden[]>([]);
  /** El archivo ya subido: reintentar la entrega no lo sube otra vez. */
  private subido: { archivo: File; id: string; clave: string } | null = null;
  private consulta = 0;
  private versionLeida: number | null = null;

  /** Lo guardado, tal como lo da la lectura. */
  protected readonly guardada = computed(() => this.datos()?.entrega ?? null);
  /** La entrega hecha: lo guardado o, mientras no se relee, la respuesta de entregar. */
  protected readonly registro = computed(() => this.guardada() ?? this.entregada());

  private puede(p: string): boolean {
    return tienePermiso(this.sesion.permisos(), p);
  }
  protected readonly verImportes = computed(() => this.puede(PERMISOS_TAL.importes));
  protected readonly puedeCerrar = computed(() => this.puede(PERMISOS_TAL.cerrar));
  protected readonly puedeGarantizar = computed(() => this.puede(PERMISOS_TAL.garantia));
  protected readonly puedeEntregar = computed(() => this.orden().acciones.includes('entregar'));
  protected readonly puedePasarACredito = computed(() =>
    this.orden().acciones.includes('pasarACredito'),
  );
  protected readonly lineasConGarantia = computed(() => this.datos()?.lineasConGarantia ?? []);
  /** Con un envío en vuelo o por confirmar, lo capturado no se mueve. */
  protected readonly fijo = computed(() => this.envio.ocupado() || this.subiendo());
  /** Los documentos que pueden pasar a crédito; sin importes no se sabe el saldo y decide el servidor. */
  protected readonly conSaldo = computed(() =>
    (this.datos()?.documentos ?? []).filter(
      (x) => x.estado !== 'cancelado' && !x.aCredito && (x.saldoPorPagar ?? 1) > 0,
    ),
  );

  /** Se captura y se entrega solo si no hay entrega, la orden está lista y el servidor lo ofrece. */
  protected readonly muestraCaptura = computed(() => {
    const d = this.datos();
    return (
      !!d &&
      !this.registro() &&
      d.condicionPago !== 'documentoCancelado' &&
      this.orden().estado === 'listaEntrega' &&
      this.puedeEntregar()
    );
  });

  constructor() {
    effect(() => {
      const version = this.orden().version;
      untracked(() => {
        if (this.entregada() || this.envio.ocupado() || version === this.versionLeida) return;
        this.versionLeida = version;
        void this.cargar();
      });
    });
  }

  async cargar(): Promise<void> {
    const mia = ++this.consulta;
    const ordenId = this.orden().id;
    this.releyendo.set(true);
    this.errorDeLectura.set(null);
    const r = await this.api.previa(ordenId);
    if (mia !== this.consulta) return;
    const nombres = r.ok ? await this.surtido.lineas(ordenId) : null;
    if (mia !== this.consulta) return;
    this.releyendo.set(false);
    // Sin las líneas no se sabe el tipo ni su garantía propuesta: no se entrega a ciegas.
    if (!r.ok || !nombres?.ok) {
      this.versionLeida = null;
      this.datos.set(null);
      this.errorDeLectura.set(
        !r.ok ? r.error.mensaje : nombres!.ok ? null : nombres!.error.mensaje,
      );
      return;
    }
    this.lineasDeOrden.set(nombres.valor.elementos);
    this.datos.set(r.valor);
    if (this.orden().estado === 'listaEntrega' && !r.valor.entrega)
      this.principalCancelado.emit(r.valor.condicionPago === 'documentoCancelado');
    if (r.valor.version > this.orden().version && r.valor.version !== this.versionLeida) {
      this.versionLeida = r.valor.version;
      this.cambiada.emit(r.valor.version);
    }
  }

  protected async descargarComprobante(): Promise<void> {
    if (this.descargando()) return;
    const { id, folio } = this.orden();
    this.descargando.set(true);
    this.errorComprobante.set(null);
    const r = await this.garantiasApi.comprobante(id);
    this.descargando.set(false);
    if (r.ok) descargarArchivo(r.valor, `entrega-${folio}.pdf`);
    else this.errorComprobante.set(r.error.mensaje);
  }

  protected async descargarFirma(archivoId: string): Promise<void> {
    if (this.descargando()) return;
    this.descargando.set(true);
    this.errorComprobante.set(null);
    const r = await this.archivos.descargar(archivoId);
    this.descargando.set(false);
    if (!r.ok) return this.errorComprobante.set(r.error.mensaje);
    const extensiones: Readonly<Record<string, string>> = {
      'application/pdf': 'pdf',
      'image/png': 'png',
    };
    const extension = extensiones[r.valor.type] ?? 'jpg';
    descargarArchivo(r.valor, `firma-entrega-${this.orden().folio}.${extension}`);
  }

  protected importe(n: number | undefined): string {
    return n === undefined ? '' : formatearImporte(n);
  }

  protected estadoDePago(d: EntregaPrevia): string {
    switch (d.condicionPago) {
      case 'pagado':
        return 'Pagada';
      case 'credito':
        return 'A crédito';
      case 'sinCobro':
        return 'Sin cobro';
      case 'conSaldo':
        return this.verImportes() && d.saldo !== undefined
          ? `Faltan ${formatearImporte(d.saldo)}`
          : 'Falta pago';
      default:
        return 'Documento cancelado';
    }
  }

  protected pago(g: Pick<Entregada, 'condicionPago' | 'saldoAlEntregar'>): string {
    switch (g.condicionPago) {
      case 'pagado':
        return 'pagada';
      case 'credito':
        return 'a crédito';
      case 'sinCobro':
        return 'sin cobro';
      default:
        return this.verImportes() && g.saldoAlEntregar !== undefined
          ? `con saldo de ${formatearImporte(g.saldoAlEntregar)}`
          : 'con saldo';
    }
  }

  private linea(id: string): LineaDeOrden | undefined {
    return this.lineasDeOrden().find((x) => x.lineaId === id);
  }

  protected nombre(id: string): string {
    const l = this.linea(id);
    return l ? `${l.codigo} · ${l.descripcion}` : 'Línea de la orden';
  }

  protected garantia(id: string): Garantia {
    const propia = this.puedeGarantizar() ? this.garantias()[id] : undefined;
    if (propia) return propia;
    const d = this.datos();
    const tipo = this.linea(id)?.tipo;
    const p = tipo === 'manoObra' ? d?.manoObra : tipo === 'refaccion' ? d?.refaccion : undefined;
    return {
      dias: p?.dias?.toString() ?? '',
      uso: p?.uso?.toString() ?? '',
      condiciones: '',
    };
  }

  protected capturarGarantia(id: string, cambio: Partial<Garantia>): void {
    this.garantias.update((g) => ({ ...g, [id]: { ...this.garantia(id), ...cambio } }));
    this.limpiarAvisos();
  }

  protected capturarLectura(v: string): void {
    this.lectura.set(v);
    this.limpiarAvisos();
  }

  private limpiarAvisos(): void {
    this.errorCaptura.set(null);
    this.esperandoAutorizacion.set(false);
  }

  protected elegir(m: Modo | null): void {
    if (!m || this.fijo()) return;
    this.modo.set(m);
    this.limpiarAvisos();
  }

  protected alFirmar(f: File): void {
    this.firma.set(f);
    this.lienzoAbierto.set(false);
  }

  protected elegirArchivo(e: Event): void {
    const f = (e.target as HTMLInputElement).files?.[0] ?? null;
    this.archivo.set(null);
    this.limpiarAvisos();
    if (!f) return;
    const motivo = motivoDeRechazoDeArchivo(f);
    if (motivo) this.errorCaptura.set(motivo);
    else this.archivo.set(f);
  }

  protected pasarACredito(x: DocumentoParaEntrega): void {
    if (this.envio.bloqueado() || this.releyendo() || this.subiendo()) return;
    const ordenId = this.orden().id;
    const cuerpo: PasarACredito = { clase: x.clase, version: this.orden().version };
    this.error.set(null);
    this.esperandoAutorizacion.set(false);
    void this.envio.enviar(
      (k) => this.api.pasarACredito(ordenId, cuerpo, k),
      async (r) => {
        if (r.ok) {
          this.acreditado.set(r.valor);
          this.versionLeida = r.valor.version;
          this.cambiada.emit(r.valor.version);
          await this.cargar();
          return;
        }
        const e = r.error;
        if (e.clase === 'autorizacion') return this.esperandoAutorizacion.set(true);
        this.error.set(e.mensaje);
        if (esConflicto(e)) this.cambiada.emit(null);
        if (esConflicto(e) || e.codigo === 'ven.documento.sin_saldo') await this.cargar();
      },
    );
  }

  /** Lo capturado como lo espera el servidor (sin el archivo), o el primer error. */
  private captura(): Omit<Entregar, 'entregaId' | 'aceptacionArchivoId'> | { error: string } {
    const d = this.datos()!;
    const texto = this.lectura().trim();
    let lectura: number | undefined;
    if (texto) {
      const n = leerDecimal(texto);
      if (n === null || n < 0) return { error: 'Escriba la lectura con punto decimal.' };
      if (d.lecturaIngreso !== null && esMayor(d.lecturaIngreso, n))
        return {
          error: `La lectura de salida no puede ser menor que la de ingreso (${formatearCantidad(d.lecturaIngreso)}).`,
        };
      lectura = n;
    } else if (d.lecturaIngreso !== null) return { error: 'Escriba la lectura de salida.' };
    const recibioNombre = this.recibio().trim();
    if (!recibioNombre) return { error: 'Escriba quién recibe.' };
    const garantias: GarantiaPedida[] = [];
    for (const lineaId of d.lineasConGarantia) {
      const g = this.garantia(lineaId);
      const nombre = this.nombre(lineaId);
      const textoDias = g.dias.trim();
      const textoUso = g.uso.trim();
      const condiciones = g.condiciones.trim();
      if (!textoDias && !textoUso) {
        if (condiciones) return { error: `${nombre}: la garantía necesita días o uso.` };
        continue;
      }
      const dias = textoDias ? Number(textoDias) : undefined;
      if (textoDias && (!/^\d+$/.test(textoDias) || dias! < 1 || dias! > 3650))
        return { error: `${nombre}: los días van de 1 a 3650, sin decimales.` };
      const uso = textoUso ? leerDecimal(textoUso) : undefined;
      if (uso === null || (uso !== undefined && uso <= 0))
        return { error: `${nombre}: el uso es mayor que cero, con punto decimal.` };
      if (uso !== undefined && lectura === undefined)
        return { error: `${nombre}: la garantía por uso exige la lectura de salida.` };
      garantias.push({
        lineaId,
        ...(dias !== undefined ? { dias } : {}),
        ...(uso !== undefined ? { uso } : {}),
        ...(condiciones ? { condiciones } : {}),
      });
    }
    if (this.modo() === 'motivo' && !this.motivo().trim())
      return { error: 'Escriba el motivo por el que no firma.' };
    if (this.modo() === 'firma' && !this.firma()) return { error: 'Falta la firma del cliente.' };
    if (this.modo() === 'archivo' && !this.archivo())
      return { error: 'Elija el documento firmado.' };
    return {
      ...(lectura !== undefined ? { lecturaUsoSalida: lectura } : {}),
      recibioNombre,
      ...(this.modo() === 'motivo' ? { sinAceptacionMotivo: this.motivo().trim() } : {}),
      garantias,
      version: this.orden().version,
    };
  }

  protected async entregar(): Promise<void> {
    if (this.envio.bloqueado() || this.releyendo() || this.subiendo() || !this.muestraCaptura())
      return;
    const captura = this.captura();
    if ('error' in captura) return this.errorCaptura.set(captura.error);
    const ordenId = this.orden().id;
    this.error.set(null);
    this.errorCaptura.set(null);
    this.esperandoAutorizacion.set(false);
    let archivoId: string | undefined;
    if (this.modo() !== 'motivo') {
      const id = await this.subir(
        ordenId,
        (this.modo() === 'firma' ? this.firma() : this.archivo())!,
      );
      if (!id) return;
      archivoId = id;
    }
    const conArchivo = { ...captura, ...(archivoId ? { aceptacionArchivoId: archivoId } : {}) };
    const cuerpo: Entregar = {
      entregaId: this.entregaId.de([ordenId, conArchivo]),
      ...conArchivo,
    };
    await this.envio.enviar(
      (k) => this.api.entregar(ordenId, cuerpo, k),
      async (r) => {
        if (r.ok) {
          this.entregaId.olvidar();
          this.entregada.set(r.valor);
          this.versionLeida = r.valor.version;
          this.cambiada.emit(r.valor.version);
          await this.cargar();
          return;
        }
        const e = r.error;
        if (e.clase === 'autorizacion') return this.esperandoAutorizacion.set(true);
        this.error.set(e.mensaje);
        const primera = e.cuerpo?.['entrega'] as Entregada | null | undefined;
        if (e.codigo === 'tal.entrega.ya_registrada' && primera) {
          this.entregada.set(primera);
          this.cambiada.emit(null);
          await this.cargar();
          return;
        }
        if (e.codigo === 'tal.entrega.aceptacion_requerida') this.subido = null;
        if (esConflicto(e)) this.cambiada.emit(null);
        if (esConflicto(e) || e.codigo === 'tal.entrega.documento_cancelado') await this.cargar();
      },
    );
  }

  private async subir(ordenId: string, archivo: File): Promise<string | null> {
    if (this.subido?.archivo === archivo && this.subido.id) return this.subido.id;
    if (this.subido?.archivo !== archivo) this.subido = { archivo, id: '', clave: claveNueva() };
    const s = this.subido;
    this.subiendo.set(true);
    try {
      const r = await this.archivos.subir(archivo, ENTIDAD_FIRMA_ENTREGA, ordenId, s.clave);
      if (!r.ok) {
        this.error.set(r.error.mensaje);
        return null;
      }
      s.id = r.valor.id;
      return s.id;
    } finally {
      this.subiendo.set(false);
    }
  }
}
