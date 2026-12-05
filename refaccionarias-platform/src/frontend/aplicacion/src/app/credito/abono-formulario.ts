import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor, sumar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import { FinanzasServicio } from '@nucleo/finanzas';
import type {
  Abono,
  AplicacionSolicitada,
  CobroDeAbonoPeticion,
  DatosDeExcedeAdeudo,
  DatosDeExcedeSaldo,
  DocumentoPorCobrar,
  ErrorDeApi,
  Excedente,
} from '@nucleo/finanzas';
import {
  PosServicio,
  cobrosDeOtraPestana,
  cobrosPendientesDe,
  cobrosSinResolver,
  duenoDeEstaPestana,
} from '@nucleo/pos';
import { AVISO_SIN_PESTANA, pestanaDisponible } from '@nucleo/comun/operacion-con-diario';
import type { PagoPeticion } from '@nucleo/pos';
import { VentasServicio } from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Segmentado } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { ControladorDeCobro } from '../ventas/cobro';
import { CobroDialogo, DatosDelDialogoDeCobro } from '../ventas/cobro-dialogo';
import { EnvioSinRespuesta } from '../ventas/envio-sin-respuesta';
import { htmlDeImpresion, ImpresionServicio, textoDeComprobante } from '../ventas/impresion';
import { adaptadorDePos } from './adaptador-de-pos';
import { MONEDA_DE_LA_EMPRESA, diasVencidos, importeFin, marcaDeSaldoInicial } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

type Modo = 'antiguedad' | 'elegir';
type Sobrante = 'ninguno' | Excedente;
const MODOS = [
  { valor: 'antiguedad' as Modo, etiqueta: 'Del más antiguo al más reciente' },
  { valor: 'elegir' as Modo, etiqueta: 'Elegir documentos' },
];
const SOBRANTES = [
  { valor: 'ninguno' as Sobrante, etiqueta: 'Sin sobrante' },
  { valor: 'saldoFavor' as Sobrante, etiqueta: 'Saldo a favor' },
  { valor: 'cambio' as Sobrante, etiqueta: 'Cambio' },
];

export const AVISO_ABONO_EN_OTRA_PESTANA =
  'Hay un abono sin confirmar en otra pestaña. Antes de cobrar otro, confirma allá si quedó registrado: si es el mismo, se cobraría dos veces. Si esa pestaña ya se cerró, vuelve a abrir «Registrar abono» en unos minutos para consultarlo.';

/**
 * Abono de un cliente (IT-038; SPEC-FIN-001 §5.1, BR-FIN-003, AC-FIN-03; DEC-132, punto 1). Aquí **se prepara**: el cliente, el
 * importe, a qué documentos se aplica y qué hacer con un sobrante. **El dinero entra por caja** (`POST /pos/cobros` con
 * `fin.abono`, en el turno de quien atiende): el cobro es el diálogo de cobro del mostrador, con su diario y su envío congelado.
 * Por antigüedad es lo normal; «Elegir documentos» aplica exactamente lo indicado. La pantalla no decide saldos: el servidor
 * aplica sobre los saldos ya bloqueados y dice cómo quedó. Un cliente con crédito cancelado sí puede abonar.
 */
@Component({
  selector: 'app-abono-formulario',
  imports: [Aviso, Boton, Campo, EnvioSinRespuesta, Segmentado, SelectorTercero],
  template: `
    @if (registrados().length > 0) {
      <div class="formulario" data-abono-registrado>
        @if (aviso(); as t) {
          <ui-aviso tono="advertencia" data-aviso>{{ t }}</ui-aviso>
        }
        <app-envio-sin-respuesta
          [controlador]="controlador"
          (resuelta)="alResolverAnterior($event)"
        />
        @for (a of registrados(); track a.id) {
          <div class="formulario" data-abono>
            <ui-aviso tono="correcto" titulo="Abono registrado">
              Folio <code>{{ a.folio }}</code>. Importe {{ importe(a.importe, a.moneda) }}.
            </ui-aviso>
            <table
              class="tabla-simple"
              [attr.aria-label]="'Aplicación del abono ' + a.folio"
              data-aplicaciones
            >
              <thead>
                <tr>
                  <th scope="col">Documento</th>
                  <th scope="col" class="cifra">Aplicado</th>
                  <th scope="col" class="cifra">Saldo después</th>
                </tr>
              </thead>
              <tbody>
                @for (x of a.aplicaciones; track x.documentoPorCobrarId) {
                  <tr data-aplicacion>
                    <td>{{ x.folio ?? x.documentoPorCobrarId }}</td>
                    <td class="cifra">{{ importe(x.importe, a.moneda) }}</td>
                    <td class="cifra">
                      {{ x.saldoDespues === undefined ? '' : importe(x.saldoDespues, a.moneda) }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            @if (a.saldoFavor) {
              <p class="texto" data-saldo-favor>
                El sobrante quedó como saldo a favor: {{ importe(a.saldoFavor.importe, a.moneda) }}.
              </p>
            }
            <div class="acciones">
              <button
                uiBoton
                type="button"
                [attr.data-imprimir-abono]="a.id"
                [attr.aria-label]="'Imprimir abono ' + a.folio"
                (click)="imprimirComprobante(a.id)"
              >
                Imprimir
              </button>
              @if (errorComprobante() === a.id) {
                <span class="texto" role="alert" data-error-comprobante>
                  No se pudo imprimir el comprobante. El abono ya está registrado: reintenta.
                </span>
              }
            </div>
          </div>
        }
        <div class="acciones">
          <button uiBoton type="button" variante="primario" data-listo (click)="ref.cerrar(true)">
            Listo
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate (submit)="cobrar($event)">
        @if (!puedeCobrar()) {
          <ui-aviso tono="advertencia" data-sin-permiso-cobro>
            Para registrar un abono necesitas el permiso de cobrar en caja: el dinero entra a tu
            turno.
          </ui-aviso>
        }
        @if (aviso(); as t) {
          <ui-aviso tono="advertencia" data-aviso>{{ t }}</ui-aviso>
        }
        @if (lecturas() > 0) {
          <ui-aviso tono="informacion" data-leyendo>
            El abono quedó registrado. Leyendo cómo se aplicó…
          </ui-aviso>
        }
        @if (abonosDeOtraPestana().length > 0) {
          <ui-aviso tono="advertencia" data-otra-pestana>{{ avisoOtraPestana }}</ui-aviso>
        }
        <app-envio-sin-respuesta
          [controlador]="controlador"
          (resuelta)="alResolverAnterior($event)"
        />
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        <app-selector-tercero
          etiqueta="Cliente"
          rol="cliente"
          [error]="errorCliente()"
          [(valor)]="clienteId"
          (elegido)="alElegirCliente()"
        />
        @if (errorDocumentos(); as e) {
          <ui-aviso tono="peligro" data-error-documentos>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargarDocumentos()">Reintentar</button>
          </ui-aviso>
        } @else if (clienteId() && documentosCargados()) {
          @if (documentos().length === 0) {
            <ui-aviso tono="informacion" data-sin-adeudo>
              El cliente no tiene documentos abiertos. Un abono solo puede quedar como saldo a
              favor.
            </ui-aviso>
          } @else {
            <table
              class="tabla-simple"
              aria-label="Documentos abiertos del cliente"
              data-documentos
            >
              <thead>
                <tr>
                  <th scope="col">Folio</th>
                  <th scope="col">Vence</th>
                  <th scope="col" class="cifra">Saldo</th>
                  <th scope="col" class="cifra">Vencido hace</th>
                  @if (modo() === 'elegir') {
                    <th scope="col" class="cifra">Aplicar</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (d of documentos(); track d.id) {
                  <tr data-documento>
                    <td>
                      {{ d.folio }}
                      @if (marca(d); as m) {
                        <span class="ayuda" data-marca-saldo-inicial>{{ m }}</span>
                      }
                    </td>
                    <td>{{ d.vence.slice(0, 10) }}</td>
                    <td class="cifra">{{ importe(d.saldo) }}</td>
                    <td class="cifra">{{ dias(d.diasVencido) }}</td>
                    @if (modo() === 'elegir') {
                      <td class="cifra">
                        <input
                          class="entrada-cantidad"
                          type="text"
                          inputmode="decimal"
                          data-aplicar
                          [attr.aria-label]="'Importe a aplicar al documento ' + d.folio"
                          [value]="aplicar()[d.id] ?? ''"
                          (input)="poner(d.id, $any($event.target).value)"
                        />
                      </td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          }
        }
        <ui-campo
          etiqueta="Importe del abono (pesos, con punto decimal)"
          [(valor)]="importeTexto"
          [error]="errorImporte()"
        />
        <ui-segmentado
          etiqueta="A qué documentos se aplica"
          [opciones]="modos"
          [(valor)]="modoElegido"
        />
        @if (errorAplicar()) {
          <p class="ayuda" role="alert" data-error-aplicar>{{ errorAplicar() }}</p>
        }
        <ui-segmentado
          etiqueta="Si sobra sobre lo que debe, lo decide quien cobra con el cliente"
          [opciones]="sobrantes"
          [(valor)]="sobranteElegido"
        />
        <ui-campo etiqueta="Observaciones (opcional)" [(valor)]="observaciones" />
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
          <button
            uiBoton
            type="submit"
            variante="primario"
            data-cobrar
            [disabled]="!puedeCobrar() || bloqueado()"
          >
            Cobrar abono
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    '../compras/estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // El navegador lo dispara cuando OTRA pestaña escribe el diario: con el formulario ya abierto también se avisa.
  host: { '(window:storage)': 'revisarOtraPestana()' },
})
export class AbonoFormulario {
  private readonly api = inject(FinanzasServicio);
  private readonly pos = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly impresion = inject(ImpresionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  /** El cobro de un abono es un cobro de caja: envío congelado, diario y consulta de «¿ya se registró el dinero?». */
  protected readonly controlador = new ControladorDeCobro(
    adaptadorDePos(
      this.pos,
      (c, k) => this.api.cobrarAbono(c as CobroDeAbonoPeticion, k),
      // H8 (DEC-214, C4): `cobrarAbono` sale a `POST /pos/cobros`; la sonda va a esa misma ruta.
      { tipo: 'cobro' },
    ),
    inject(VentasServicio),
    () => this.sesion.usuario(),
  );
  /** El identificador del abono y los de sus pagos los pone la terminal, una vez por captura. */
  private abonoId = uuidV7();

  protected readonly modos = MODOS;
  protected readonly sobrantes = SOBRANTES;
  protected readonly puedeCobrar = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cobrar) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.abono),
  );
  protected readonly clienteId = signal<string | null>(null);
  protected readonly documentos = signal<readonly DocumentoPorCobrar[]>([]);
  protected readonly documentosCargados = signal(false);
  protected readonly errorDocumentos = signal<ErrorDeApi | null>(null);
  protected readonly importeTexto = signal('');
  protected readonly modoElegido = signal<Modo | null>('antiguedad');
  protected readonly modo = computed<Modo>(() => this.modoElegido() ?? 'antiguedad');
  protected readonly sobranteElegido = signal<Sobrante | null>('ninguno');
  protected readonly aplicar = signal<Record<string, string>>({});
  protected readonly observaciones = signal('');
  protected readonly errorCliente = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly errorAplicar = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  /** Todos los abonos que se sabe que quedaron registrados en este panel (IT-230): ninguno se queda sin enseñar. */
  protected readonly registrados = signal<readonly Abono[]>([]);
  protected readonly avisoOtraPestana = AVISO_ABONO_EN_OTRA_PESTANA;
  /**
   * IT-320: abonos de quien atiende sin confirmar en otra pestaña (el diario no guarda el cliente). Solo avisa: no bloquea,
   * no se consultan ni se toman.
   */
  protected readonly abonosDeOtraPestana = signal<readonly string[]>([]);
  /** Hasta saber cuál es el dueño de esta pestaña no se distingue lo propio de lo ajeno. */
  private pestanaConocida = false;
  /** IT-109: sin la marca de la pestaña no se cobra ni se toca el diario. */
  private readonly sinPestana = signal(false);
  /** Lecturas en curso de abonos que ya se sabe que quedaron registrados. */
  protected readonly lecturas = signal(0);
  /**
   * «Cobrar abono» se bloquea con un abono anterior sin confirmar, hasta saber si quedó registrado, y mientras se lee uno
   * que sí quedó: un cobro capturado en ese lapso sería un segundo abono (sin cobrar dos veces).
   */
  protected readonly bloqueado = computed(
    () =>
      this.sinPestana() ||
      this.lecturas() > 0 ||
      this.controlador.sinConfirmar().some((x) => x.abono),
  );
  protected readonly importe = (n: number | null | undefined, moneda?: string) =>
    importeFin(n, moneda ?? MONEDA_DE_LA_EMPRESA);
  protected dias = diasVencidos;
  /** Un saldo inicial se paga como cualquier documento, pero se dice que no viene de una venta de este sistema (§14.4). */
  protected readonly marca = (d: DocumentoPorCobrar) => marcaDeSaldoInicial(d, d.folio);
  private numero = 0;
  /** Cambia al salir la sesión y al destruirse: lo que venga de antes ya no sigue (IT-185). */
  private vigencia = 0;

  private readonly hayCaptura = () =>
    this.controlador.sinRespuesta ||
    // Leyendo un abono ya registrado, lo capturado no está pendiente (IT-340).
    (this.lecturas() === 0 &&
      this.registrados().length === 0 &&
      (this.importeTexto().trim() !== '' || this.clienteId() !== null));

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => this.olvidar());
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    inject(DestroyRef).onDestroy(() => this.cortar());
    void this.recuperar();
  }

  private cortar(): void {
    this.vigencia++;
    this.numero++;
    this.controlador.descartar();
  }

  /**
   * La sesión salió o entró otra persona: nada de la captura ni del envío anterior pasa a la siguiente. El `abonoId` es
   * nuevo: con el anterior, dos abonos distintos serían el mismo documento. La entrada del diario se queda con quien envió.
   */
  private olvidar(): void {
    this.cortar();
    this.abonoId = uuidV7();
    this.clienteId.set(null);
    this.documentos.set([]);
    this.documentosCargados.set(false);
    this.importeTexto.set('');
    this.modoElegido.set('antiguedad');
    this.sobranteElegido.set('ninguno');
    this.aplicar.set({});
    this.observaciones.set('');
    this.errorDocumentos.set(null);
    this.errorCliente.set(null);
    this.errorImporte.set(null);
    this.errorAplicar.set(null);
    this.error.set(null);
    this.aviso.set(this.sinPestana() ? AVISO_SIN_PESTANA : null);
    this.registrados.set([]);
    this.abonosDeOtraPestana.set([]);
    this.lecturas.set(0);
    this.errorComprobante.set(null);
    this.yaImpresos.clear();
    this.alResponder = async () => undefined;
  }

  /**
   * Después de recargar con abonos en duda: se consultan **todos**, uno por uno, por su identificador (y su pago y su clave,
   * que están en el diario). Mientras alguno no se sepa, no se captura otro (`bloqueado`).
   */
  private async recuperar(): Promise<void> {
    const vigencia = this.vigencia;
    const disponible = await pestanaDisponible();
    if (!disponible) {
      this.sinPestana.set(true);
      this.aviso.set(AVISO_SIN_PESTANA);
    }
    // Destruida o con otra sesión: ya no se toma nada del diario ni se arrancan latidos.
    if (!disponible || vigencia !== this.vigencia) return;
    this.pestanaConocida = true;
    this.revisarOtraPestana();
    const usuario = this.sesion.usuario();
    const enDuda = usuario ? cobrosSinResolver(usuario).filter((x) => x.tipo === 'abono') : [];
    if (enDuda.length === 0) return;
    const hechos: string[] = [];
    let noQuedaron = 0;
    for (const e of enDuda) {
      this.aviso.set('Había un abono sin confirmar. Consultando si quedó registrado…');
      await this.controlador.recuperar(e);
      // Sin este corte, las entradas siguientes se apartarían con latidos que ya nadie detiene.
      if (vigencia !== this.vigencia) return;
      const f = this.controlador.fase();
      if (f !== 'registrado' && f !== 'no-registrado') continue;
      if (f === 'registrado') hechos.push(e.documentoId);
      else noQuedaron++;
      this.controlador.cancelarEnvio();
    }
    if (hechos.length === 0) {
      this.aviso.set(noQuedaron > 0 ? this.avisoDeNoRegistrado() : null);
      return;
    }
    this.aviso.set(null);
    // La vista de lo registrado no es la captura: que otro no quedó se notifica.
    if (noQuedaron > 0) this.notificaciones.mostrar('Otro abono sin confirmar no quedó registrado');
    await this.terminar(...hechos);
  }

  /**
   * Entra el abono de una pestaña que da señales; ya avisado, sigue mientras su entrada siga en el diario a nombre de otra:
   * que deje de latir no dice si quedó registrado.
   */
  protected revisarOtraPestana(): void {
    const usuario = this.sesion.usuario();
    if (!this.pestanaConocida || !usuario) return this.abonosDeOtraPestana.set([]);
    const vivos = new Set(cobrosDeOtraPestana(usuario).map((e) => e.documentoId));
    const avisados = new Set(this.abonosDeOtraPestana());
    this.abonosDeOtraPestana.set(
      cobrosPendientesDe(usuario)
        .filter(
          (e) =>
            e.tipo === 'abono' &&
            e.dueno !== duenoDeEstaPestana() &&
            (vivos.has(e.documentoId) || avisados.has(e.documentoId)),
        )
        .map((e) => e.documentoId),
    );
  }

  private avisoDeNoRegistrado(): string {
    return this.bloqueado()
      ? 'Un abono anterior no quedó registrado. Falta confirmar otro.'
      : 'El abono anterior no quedó registrado. Captúralo de nuevo.';
  }

  protected async alResolverAnterior(x: {
    documentoId: string;
    existe: 'si' | 'no';
  }): Promise<void> {
    if (x.existe === 'si') {
      await this.terminar(x.documentoId);
    } else {
      this.abonoId = uuidV7();
      this.aviso.set(this.avisoDeNoRegistrado());
    }
  }

  protected poner(id: string, v: string): void {
    this.aplicar.update((m) => ({ ...m, [id]: v }));
  }

  protected alElegirCliente(): void {
    void this.cargarDocumentos();
  }

  protected async cargarDocumentos(): Promise<void> {
    const id = this.clienteId();
    const mia = ++this.numero;
    this.documentos.set([]);
    this.documentosCargados.set(false);
    this.errorDocumentos.set(null);
    this.aplicar.set({});
    if (!id) return;
    const r = await this.api.listarPorCobrar({
      pagina: 1,
      tamano: 200,
      terceroId: id,
      estado: 'abierto',
    });
    if (mia !== this.numero) return;
    if (r.ok) {
      this.documentos.set(r.valor.datos);
      this.documentosCargados.set(true);
    } else this.errorDocumentos.set(r.error);
  }

  /** Arma lo que se pide al servidor. Devuelve el texto del problema si algo no cuadra: no se envía incompleto. */
  private preparar():
    | { importe: number; aplicaciones?: AplicacionSolicitada[]; excedente?: Excedente }
    | { campo: 'importe' | 'aplicar'; texto: string } {
    const falla = (campo: 'importe' | 'aplicar', texto: string) => ({ campo, texto });
    const importe = leerImporte(this.importeTexto());
    if (importe === null || !esMayor(importe, 0))
      return falla(
        'importe',
        this.importeTexto().includes(',')
          ? MENSAJE_COMA
          : 'Escribe el importe del abono, mayor que cero y con punto decimal.',
      );
    let aplicaciones: AplicacionSolicitada[] | undefined;
    if (this.modo() === 'elegir') {
      aplicaciones = [];
      let total = 0;
      for (const d of this.documentos()) {
        const t = (this.aplicar()[d.id] ?? '').trim();
        if (t === '') continue;
        const n = leerImporte(t);
        if (n === null || !esMayor(n, 0))
          return falla(
            'aplicar',
            t.includes(',') ? MENSAJE_COMA : `Revisa el importe que aplicas a ${d.folio}.`,
          );
        if (esMayor(n, d.saldo))
          return falla(
            'aplicar',
            `Lo que aplicas a ${d.folio} no puede ser mayor que su saldo (${importeFin(d.saldo)}).`,
          );
        total = sumar(total, n);
        aplicaciones.push({ documentoPorCobrarId: d.id, importe: n });
      }
      if (aplicaciones.length === 0)
        return falla('aplicar', 'Escribe cuánto aplicas a al menos un documento.');
      if (esMayor(total, importe))
        return falla('aplicar', 'Lo que aplicas a los documentos no puede ser mayor que el abono.');
    }
    const s = this.sobranteElegido() ?? 'ninguno';
    return {
      importe,
      ...(aplicaciones ? { aplicaciones } : {}),
      ...(s !== 'ninguno' ? { excedente: s } : {}),
    };
  }

  protected cobrar(evento: Event): void {
    evento.preventDefault();
    if (!this.puedeCobrar() || this.controlador.sinRespuesta || this.bloqueado()) return;
    this.error.set(null);
    this.aviso.set(null);
    this.errorCliente.set(this.clienteId() ? null : 'Elige al cliente.');
    const p = this.preparar();
    const falla = 'campo' in p ? p : null;
    this.errorImporte.set(falla?.campo === 'importe' ? falla.texto : null);
    this.errorAplicar.set(falla?.campo === 'aplicar' ? falla.texto : null);
    const cliente = this.clienteId();
    if ('campo' in p || !cliente) return;
    const observaciones = this.observaciones().trim();
    const abono = {
      terceroId: cliente,
      ...(p.aplicaciones ? { aplicaciones: p.aplicaciones } : {}),
      ...(p.excedente ? { excedente: p.excedente } : {}),
      ...(observaciones ? { observaciones } : {}),
    };
    this.controlador.nuevaVenta();
    const vigencia = this.vigencia;
    const datos: DatosDelDialogoDeCobro = {
      controlador: this.controlador,
      total: p.importe,
      moneda: MONEDA_DE_LA_EMPRESA,
      etiquetaTotal: 'Abono',
      parcial: true,
      enviar: async (pagos: readonly PagoPeticion[]) => {
        // Un diálogo que sobrevivió a su sesión no envía la captura de otra persona.
        if (vigencia !== this.vigencia) return ref.cerrar();
        const cuerpo: CobroDeAbonoPeticion = {
          documentoTipo: 'fin.abono',
          documentoId: this.abonoId,
          pagos,
          abono,
        };
        await this.controlador.cobrarDocumento(cuerpo as never, true);
        await this.alResponder();
        if (cerrarDialogo) ref.cerrar();
      },
      imprimir: () => {
        void this.imprimirComprobante(this.abonoId);
      },
    };
    let cerrarDialogo = false;
    const ref = this.superposicion.abrirDialogo<'nueva', DatosDelDialogoDeCobro>(CobroDialogo, {
      titulo: 'Cobrar abono',
      datos,
      ancho: 'amplio',
    });
    this.alResponder = async () => {
      const e = this.controlador.error();
      const c = (e?.cuerpo ?? {}) as DatosDeExcedeAdeudo & DatosDeExcedeSaldo;
      switch (e?.codigo) {
        case 'fin.abono.excede_saldo':
          // Otra caja abonó a ese documento: se vuelve a leer y se dice cuánto debe ahora. No se guardó nada.
          this.controlador.cancelarEnvio();
          this.aviso.set(
            `Otra caja abonó a ese documento y su saldo bajó${typeof c.saldo === 'number' ? ` a ${importeFin(c.saldo)}` : ''}. Revisa los saldos y vuelve a capturar el abono.`,
          );
          await this.cargarDocumentos();
          cerrarDialogo = true;
          break;
        case 'fin.abono.excede_adeudo':
          this.controlador.cancelarEnvio();
          this.errorAplicar.set(
            `El abono es mayor que lo que debe el cliente${typeof c.adeudo === 'number' ? ` (${importeFin(c.adeudo)})` : ''}${typeof c.sobrante === 'number' ? ` y sobran ${importeFin(c.sobrante)}` : ''}. Elige con él si el sobrante queda como saldo a favor o se le da como cambio.`,
          );
          cerrarDialogo = true;
          break;
        case 'fin.abono.ya_registrado':
          // Un envío anterior sí llegó: es un éxito, nunca un segundo cobro.
          this.controlador.cancelarEnvio();
          cerrarDialogo = true;
          await this.terminar();
          break;
      }
    };
    ref.cerrado.subscribe(() => {
      if (this.controlador.fase() === 'registrado') void this.terminar();
    });
  }

  /** Se reasigna en cada cobro: mira el error del cobro recién enviado. */
  private alResponder: () => Promise<void> = async () => undefined;

  /**
   * El dinero ya está registrado: se lee cada abono para mostrar cómo se aplicó, con lo que dice el servidor. Sin
   * identificadores, el de la captura. El panel solo se cierra si no hay ninguno que enseñar.
   */
  private async terminar(...ids: string[]): Promise<void> {
    const vigencia = this.vigencia;
    const falta = (id: string) => !this.registrados().some((a) => a.id === id);
    this.lecturas.update((n) => n + 1);
    for (const id of ids.length > 0 ? ids : [this.abonoId]) {
      if (!falta(id)) continue;
      const r = await this.api.obtenerAbono(id);
      if (vigencia !== this.vigencia) return;
      if (!r.ok) this.notificaciones.mostrar('El abono quedó registrado');
      else if (falta(id)) {
        this.registrados.update((l) => [...l, r.valor]);
        this.notificaciones.mostrar(`Abono ${r.valor.folio} registrado`);
      }
    }
    this.controlador.nuevaVenta();
    // Nada que enseñar y ninguna otra lectura: se cierra sin soltar el bloqueo, el dinero ya está registrado.
    if (this.registrados().length === 0 && this.lecturas() === 1) this.ref.cerrar(true);
    else this.lecturas.update((n) => n - 1);
  }

  /** El comprobante sale del servidor (`GET /pos/comprobantes/{abonoId}`, DEC-145): nunca se arma con datos locales. */
  protected readonly errorComprobante = signal<string | null>(null);
  private readonly yaImpresos = new Set<string>();

  protected async imprimirComprobante(abonoId: string): Promise<void> {
    const vigencia = this.vigencia;
    // La primera impresión no es copia; toda reimpresión sí y queda en bitácora (`pos.comprobante.reimpreso`).
    const r = await this.pos.comprobante(abonoId, this.yaImpresos.has(abonoId), '80');
    // Destruida o con otra sesión mientras se leía: el comprobante de antes no se imprime ni se anuncia.
    if (vigencia !== this.vigencia) return;
    if (!r.ok) {
      this.errorComprobante.set(abonoId);
      return;
    }
    const salio = this.impresion.imprimir(htmlDeImpresion(textoDeComprobante(r.valor, '80'), '80'));
    this.errorComprobante.set(salio ? null : abonoId);
    if (salio) this.yaImpresos.add(abonoId);
  }
}
