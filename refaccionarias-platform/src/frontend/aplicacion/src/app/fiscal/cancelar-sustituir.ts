import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { EnvioCongelado, type EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import type {
  Comprobante,
  ErrorDeApi,
  MotivoDeCancelacion,
  ReceptorFiscal,
  RelacionadoVivo,
  ResultadoApi,
  ResultadoDeFacturar,
} from '@nucleo/fiscal';
import { TercerosServicio } from '@nucleo/terceros';
import { VentasServicio } from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { PERMISOS_TER } from '../ter-cat/permisos';
import { CampoDeClave } from './campo-de-clave';
import { ESTADOS_DE_COMPROBANTE } from './comprobante-comun';
import { ElegirReceptor, ReceptorElegido, esPublicoEnGeneral } from './elegir-receptor';
import { PERMISOS_FIS } from './permisos';
import { DatosDeFormularioDeReceptor, FormularioDeReceptor } from './receptor-formulario';

export type ModoDeCambio = 'cancelar' | 'sustituir';

type Respuesta = ResultadoApi<Comprobante> | ResultadoApi<ResultadoDeFacturar>;

/** Tope de las observaciones, el mismo que valida el servidor. */
const MAXIMO_DE_OBSERVACIONES = 500;

const CON_MENSAJE_DEL_SERVIDOR = new Set([
  'fis.cancelacion.motivo_no_valido',
  'fis.comprobante.con_relacionados',
  'fis.comprobante.sustitucion_en_curso',
  'fis.comprobante.transicion_no_valida',
]);

const MOTIVOS: readonly { readonly clave: MotivoDeCancelacion; readonly texto: string }[] = [
  { clave: '02', texto: 'Con errores, sin relación' },
  { clave: '03', texto: 'La operación no se llevó a cabo' },
];

/**
 * Cancelar (motivos 02 y 03) o corregir y sustituir un comprobante timbrado (IT-121; SPEC-FIS-001 §6.1 punto 13). Las
 * reglas las decide el servidor; la autorización (428) la atiende el interceptor. Con la respuesta perdida el envío queda
 * congelado y solo se repite igual (L27). Un 409 no se reenvía: se vuelve a leer el comprobante.
 */
@Component({
  selector: 'app-cancelar-sustituir',
  imports: [Aviso, Boton, Campo, CampoDeClave, ElegirReceptor],
  template: `
    <form class="formulario" novalidate (submit)="enviar($event)">
      @if (modo() === 'cancelar') {
        <h3>Cancelar comprobante</h3>
        <p class="texto">
          Se pide la cancelación al SAT; mientras no se confirme, el comprobante sigue vigente.
          Cancelar la factura no cancela la venta.
        </p>
        <fieldset class="seccion" data-motivos [disabled]="bloqueado()">
          <legend>Motivo</legend>
          @for (m of motivos(); track m.clave) {
            <label class="casilla-fila">
              <input
                type="radio"
                name="motivo-de-cancelacion"
                [value]="m.clave"
                [checked]="motivo() === m.clave"
                (change)="motivo.set(m.clave)"
              />
              {{ m.clave }} · {{ m.texto }}
            </label>
          }
        </fieldset>
        @if (errorDeMotivo(); as e) {
          <p class="ayuda" role="alert" data-error-motivo>{{ e }}</p>
        }
      } @else {
        <h3>Corregir y sustituir</h3>
        <p class="texto">
          Primero se timbra el sustituto; después se pide cancelar este comprobante con motivo 01.
          Los datos fiscales del cliente se corrigen antes de sustituir.
        </p>
        @if (sinSaberSiEsPublico(); as e) {
          <ui-aviso tono="advertencia" data-sin-saber-publico>
            No se pudo saber si la venta fue a público en general: el sustituto conserva el
            receptor.
            {{ e }}
            <button uiBoton type="button" (click)="detectarPublico()">Reintentar</button>
          </ui-aviso>
        }
        @if (ventaAlPublico()) {
          <p class="texto" data-receptor-del-sustituto>
            Se factura a <strong>{{ nuevo()?.nombre ?? comprobante().receptor.nombre }}</strong>
          </p>
          @if (nuevo(); as n) {
            @if (datosDelNuevo(); as d) {
              <p class="ayuda" data-datos-del-nuevo>{{ d.rfc }} · {{ d.nombre }}</p>
            } @else if (datosDelNuevo() === null) {
              <ui-aviso tono="advertencia" data-nuevo-sin-datos>
                {{ n.nombre }} no tiene datos fiscales.
              </ui-aviso>
            } @else if (errorDelNuevo(); as e) {
              <ui-aviso tono="peligro" data-error-del-nuevo>
                {{ e }}
                <button uiBoton type="button" (click)="leerDatosDelNuevo()">Reintentar</button>
              </ui-aviso>
            }
          }
          @if (!bloqueado()) {
            <div class="acciones">
              @if (nuevo()) {
                @if (puedeCapturar() && datosDelNuevo() !== undefined) {
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-capturar-del-nuevo
                    (click)="capturar()"
                  >
                    {{ datosDelNuevo() ? 'Editar datos fiscales' : 'Capturar datos fiscales' }}
                  </button>
                }
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  data-conservar-receptor
                  [disabled]="ocupado()"
                  (click)="conservarReceptor()"
                >
                  Conservar el receptor del original
                </button>
              }
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-cambiar-receptor
                [attr.aria-expanded]="buscando()"
                [disabled]="ocupado()"
                (click)="buscando.set(!buscando())"
              >
                Cambiar receptor
              </button>
            </div>
            @if (buscando()) {
              <app-elegir-receptor (elegido)="elegirReceptor($event)" />
            }
          }
        }
        @if (errorDeReceptor(); as e) {
          <p class="ayuda" role="alert" data-error-receptor>{{ e }}</p>
        }
        <app-campo-de-clave
          etiqueta="Uso del CFDI"
          catalogo="c_UsoCFDI"
          [(valor)]="uso"
          [error]="errorDeUso()"
        />
        @if (formas().length) {
          <fieldset class="seccion" data-formas [disabled]="bloqueado()">
            <legend>Forma de pago (elige una)</legend>
            @for (f of formas(); track f) {
              <label class="casilla-fila">
                <input
                  type="radio"
                  name="forma-de-pago-del-sustituto"
                  [value]="f"
                  [checked]="forma() === f"
                  (change)="forma.set(f)"
                />
                {{ f }}
              </label>
            }
          </fieldset>
        }
      }
      <ui-campo
        [etiqueta]="modo() === 'cancelar' ? 'Por qué se cancela' : 'Qué se corrige'"
        [(valor)]="observaciones"
        [error]="errorDeObservaciones()"
        [deshabilitado]="bloqueado()"
      />
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-cambio>{{ e.mensaje }}</ui-aviso>
      }
      @if (relacionados().length) {
        <ul class="lista-simple" data-relacionados-vivos>
          @for (r of relacionados(); track r.id) {
            <li>
              <span>{{ r.serie }}{{ r.folio }}</span>
              <span>{{ estados[r.estado].texto }}</span>
            </li>
          }
        </ul>
      }
      @if (bloqueado()) {
        <ui-aviso tono="advertencia" titulo="No llegó la respuesta del servidor" data-sin-respuesta>
          No se sabe si la solicitud quedó registrada. Repite el mismo envío; no se pide dos veces.
        </ui-aviso>
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-repetir
            [disabled]="ocupado()"
            (click)="repetir()"
          >
            Repetir el mismo envío
          </button>
        </div>
      } @else {
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-volver
            [disabled]="ocupado()"
            (click)="salir()"
          >
            Volver
          </button>
          <button
            uiBoton
            type="submit"
            data-confirmar
            [variante]="modo() === 'cancelar' ? 'destructivo' : 'primario'"
            [disabled]="ocupado()"
          >
            {{ modo() === 'cancelar' ? 'Pedir la cancelación' : 'Sustituir' }}
          </button>
        </div>
      }
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CancelarSustituir implements OnInit {
  private readonly api = inject(FiscalServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly congelado = new EnvioCongelado<ModoDeCambio, Respuesta>();
  /** Un identificador por captura: el de la cancelación o el del sustituto. */
  private readonly operacionId = uuidV7();
  private terminado = false;

  readonly comprobante = input.required<Comprobante>();
  readonly modo = input.required<ModoDeCambio>();
  readonly releer = output<void>();
  readonly cancelado = output<Comprobante>();
  readonly sustituido = output<ResultadoDeFacturar>();
  readonly volver = output<void>();

  protected readonly estados = ESTADOS_DE_COMPROBANTE;
  /** El motivo 03 solo se usa con la factura de una venta. */
  protected readonly motivos = computed(() =>
    MOTIVOS.filter((m) => m.clave === '02' || this.comprobante().tipo === 'ingreso'),
  );
  protected readonly motivo = signal<MotivoDeCancelacion | null>(null);
  protected readonly uso = signal('');
  protected readonly forma = signal('');
  protected readonly formas = signal<readonly string[]>([]);
  protected readonly observaciones = signal('');
  protected readonly errorDeMotivo = signal<string | null>(null);
  protected readonly errorDeUso = signal<string | null>(null);
  protected readonly errorDeObservaciones = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly relacionados = signal<readonly RelacionadoVivo[]>([]);
  protected readonly ocupado = signal(false);
  protected readonly bloqueado = this.congelado.porConfirmar;
  /** La venta fue a «público en general»: el sustituto puede ir a otro receptor (F15). */
  protected readonly ventaAlPublico = signal(false);
  protected readonly sinSaberSiEsPublico = signal<string | null>(null);
  protected readonly buscando = signal(false);
  protected readonly nuevo = signal<ReceptorElegido | null>(null);
  /** `undefined` mientras no se sabe; `null` si no tiene datos fiscales. */
  protected readonly datosDelNuevo = signal<ReceptorFiscal | null | undefined>(undefined);
  protected readonly errorDelNuevo = signal<string | null>(null);
  protected readonly errorDeReceptor = signal<string | null>(null);
  protected readonly puedeCapturar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIS.emitir),
  );
  private usoPropuesto = '';
  private numeroDeReceptor = 0;

  constructor() {
    const hay = () =>
      !this.terminado &&
      (this.bloqueado() || this.observaciones().trim() !== '' || this.nuevo() !== null);
    capturaDeLaSesion(hay, () => {
      this.congelado.descartar();
      this.observaciones.set('');
      this.nuevo.set(null);
      this.salir();
    });
    if (inject(DATOS_SUPERPOSICION, { optional: true })) {
      guardarCierreDelPanel(inject<RefSuperposicion<void>>(RefSuperposicion), hay);
    }
  }

  ngOnInit(): void {
    this.uso.set(this.comprobante().usoCfdi);
    this.usoPropuesto = this.comprobante().usoCfdi;
    if (this.modo() === 'sustituir') void this.detectarPublico();
  }

  /** Solo con permiso para consultar terceros; sin él, el sustituto conserva el receptor. */
  protected async detectarPublico(): Promise<void> {
    this.sinSaberSiEsPublico.set(null);
    const documentos = this.comprobante().documentos;
    const documento = documentos.find((d) => d.activo) ?? documentos[0];
    if (!documento || !tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar)) return;
    const venta = await this.ventas.obtenerDocumento(documento.documentoId);
    const cliente = venta.ok ? venta.valor.cliente.id : null;
    const r = cliente ? await esPublicoEnGeneral(this.terceros, cliente) : null;
    if (r?.ok) {
      this.ventaAlPublico.set(r.valor);
      return;
    }
    const error = !venta.ok ? venta.error : r && !r.ok ? r.error : null;
    if (error && error.clase !== 'permiso' && error.clase !== 'no-existe') {
      this.sinSaberSiEsPublico.set(error.mensaje);
    }
  }

  protected async elegirReceptor(elegido: ReceptorElegido): Promise<void> {
    this.buscando.set(false);
    this.errorDeReceptor.set(null);
    this.nuevo.set(elegido);
    await this.leerDatosDelNuevo();
  }

  protected conservarReceptor(): void {
    this.numeroDeReceptor++;
    this.nuevo.set(null);
    this.buscando.set(false);
    this.datosDelNuevo.set(undefined);
    this.errorDelNuevo.set(null);
    this.errorDeReceptor.set(null);
    this.proponerUso(this.comprobante().usoCfdi);
  }

  protected async leerDatosDelNuevo(): Promise<void> {
    const n = this.nuevo();
    if (!n) return;
    const mio = ++this.numeroDeReceptor;
    this.datosDelNuevo.set(undefined);
    this.errorDelNuevo.set(null);
    const r = await this.api.obtenerReceptor(n.id);
    if (mio !== this.numeroDeReceptor) return;
    if (r.ok) {
      this.datosDelNuevo.set(r.valor);
      if (r.valor.usoHabitual) this.proponerUso(r.valor.usoHabitual);
    } else if (r.error.clase === 'no-existe') {
      this.datosDelNuevo.set(null);
    } else {
      this.errorDelNuevo.set(r.error.mensaje);
    }
  }

  protected capturar(): void {
    const n = this.nuevo();
    if (!n) return;
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeReceptor>(
      FormularioDeReceptor,
      { titulo: 'Datos fiscales del receptor', datos: { terceroId: n.id, cliente: n.nombre } },
    );
    ref.cerrado.subscribe((guardado) => {
      if (guardado) {
        this.errorDeReceptor.set(null);
        void this.leerDatosDelNuevo();
      }
    });
  }

  /** El uso escrito a mano se respeta; el propuesto sigue al receptor. */
  private proponerUso(uso: string): void {
    if (!this.uso() || this.uso() === this.usoPropuesto) this.uso.set(uso);
    this.usoPropuesto = uso;
  }

  protected salir(): void {
    this.terminado = true;
    this.volver.emit();
  }

  protected async enviar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.bloqueado()) return;
    this.limpiarErrores();
    const modo = this.modo();
    const { id, version } = this.comprobante();
    const observaciones = this.observaciones().trim();
    if (!observaciones || observaciones.length > MAXIMO_DE_OBSERVACIONES) {
      this.errorDeObservaciones.set(`Es obligatorio, hasta ${MAXIMO_DE_OBSERVACIONES} caracteres.`);
    }
    const motivo = this.motivo();
    const uso = this.uso().trim();
    if (modo === 'cancelar' && !motivo) this.errorDeMotivo.set('Elige el motivo.');
    if (modo === 'sustituir' && !uso) this.errorDeUso.set('Elige el uso del CFDI.');
    const nuevo = modo === 'sustituir' ? this.nuevo() : null;
    if (nuevo && !this.datosDelNuevo()) {
      this.errorDeReceptor.set('Faltan los datos fiscales del receptor elegido.');
    }
    if (
      this.errorDeObservaciones() ||
      this.errorDeMotivo() ||
      this.errorDeUso() ||
      this.errorDeReceptor()
    )
      return;
    let llamada: (clave: string) => Promise<Respuesta>;
    if (modo === 'cancelar') {
      const cuerpo = { cancelacionId: this.operacionId, motivo: motivo!, observaciones, version };
      llamada = (k) => this.api.cancelar(id, cuerpo, k);
    } else {
      const cuerpo = {
        comprobanteId: this.operacionId,
        ...(nuevo ? { receptorTerceroId: nuevo.id } : {}),
        usoCfdi: uso,
        ...(this.forma() ? { formaPago: this.forma() } : {}),
        observaciones,
        version,
      };
      llamada = (k) => this.api.sustituir(id, cuerpo, k);
    }
    this.ocupado.set(true);
    this.resolver(await this.congelado.enviar(modo, llamada));
  }

  protected async repetir(): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    this.error.set(null);
    this.resolver(await this.congelado.reintentar());
  }

  private resolver(envio: EnvioResuelto<ModoDeCambio, Respuesta> | null): void {
    this.ocupado.set(false);
    if (!envio) return;
    const r = envio.resultado;
    if (r.ok) {
      this.terminado = true;
      if (envio.datos === 'cancelar') this.cancelado.emit(r.valor as Comprobante);
      else this.sustituido.emit(r.valor as ResultadoDeFacturar);
      return;
    }
    // Sin respuesta definitiva: el aviso de envío congelado ya lo dice.
    if (envio.destino === 'por-confirmar') return;
    this.explicar(r.error);
  }

  private explicar(e: ErrorDeApi): void {
    if (e.clase === 'version') {
      this.error.set({
        ...e,
        mensaje: 'El comprobante cambió. Se volvió a leer: revísalo y envía de nuevo.',
      });
      this.releer.emit();
      return;
    }
    // En estos rechazos la razón exacta la da el servidor (p. ej., la 01 del original sigue en proceso).
    const delServidor = e.cuerpo?.['mensaje'];
    this.error.set(
      e.codigo && CON_MENSAJE_DEL_SERVIDOR.has(e.codigo) && typeof delServidor === 'string'
        ? { ...e, mensaje: delServidor }
        : e,
    );
    this.errorDeUso.set(errorDeCampo(e, 'usoCfdi'));
    this.errorDeObservaciones.set(errorDeCampo(e, 'observaciones'));
    this.relacionados.set(
      (e.cuerpo?.['relacionados'] as readonly RelacionadoVivo[] | undefined) ?? [],
    );
    if (e.codigo === 'fis.forma_pago.requerida') {
      this.formas.set((e.cuerpo?.['opciones'] as readonly string[] | undefined) ?? []);
      this.forma.set('');
    }
    if (e.clase === 'conflicto') this.releer.emit();
  }

  private limpiarErrores(): void {
    this.error.set(null);
    this.relacionados.set([]);
    this.errorDeMotivo.set(null);
    this.errorDeUso.set(null);
    this.errorDeObservaciones.set(null);
    this.errorDeReceptor.set(null);
  }
}
