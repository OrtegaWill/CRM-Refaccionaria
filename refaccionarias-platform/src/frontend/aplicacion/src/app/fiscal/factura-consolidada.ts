import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';
import { RouterLink } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { sumar } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import type {
  Comprobante,
  ErrorDeApi,
  PeticionDeConsolidado,
  ReceptorFiscal,
  ResultadoApi,
  ResultadoDeFacturar,
  ValorDeCatalogo,
} from '@nucleo/fiscal';
import { VentasServicio } from '@nucleo/ventas';
import type { ElementoDeDocumento } from '@nucleo/ventas';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { esFecha } from '../inventarios/comun-inv';
import { PERMISOS_VEN } from '../ventas/permisos';
import { CampoDeClave, hoy } from './campo-de-clave';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { ElegirReceptor, type ReceptorElegido } from './elegir-receptor';
import { PERMISOS_FIS } from './permisos';
import { DatosDeFormularioDeReceptor, FormularioDeReceptor } from './receptor-formulario';

/** Documentos por página: el estado fiscal se consulta fila por fila (D1). */
export const TAMANO_DE_PAGINA = 25;
/** Tope del servidor por consolidado (IT-613 D4, técnico). */
export const MAXIMO_DE_DOCUMENTOS = 100;

/** Lo que se sabe del estado fiscal de una fila (`GET /fis/documentos/{id}`). */
type EstadoDeFila =
  | { readonly tipo: 'consultando' }
  | { readonly tipo: 'libre' }
  | { readonly tipo: 'fallo' }
  | { readonly tipo: 'amparado'; readonly comprobanteId: string | null };

interface Marcado {
  readonly id: string;
  readonly folio: string;
  readonly total: number;
}

/** Por qué el servidor rechazó un documento marcado; si bloquea, ya no se puede volver a marcar. */
interface Marca {
  readonly texto: string;
  readonly bloquea: boolean;
}

type Envio = EnvioCongelado<null, ResultadoApi<ResultadoDeFacturar>>;

/**
 * Factura consolidada (IT-621; SPEC-VEN-004 §5 a §8, US-VEN-030b, AC-V2-11 a 13): un comprobante por varios documentos
 * confirmados del mismo cliente. La selección se conserva entre páginas (máximo 100) y solo la vacía cambiar de cliente.
 * Lo ya amparado se ve y no se marca. Con la respuesta perdida el envío queda congelado: mismo `comprobanteId`, cuerpo y
 * clave. Un rechazo marca el documento si el servidor lo dice y no toca la selección.
 */
@Component({
  selector: 'app-factura-consolidada',
  imports: [Aviso, Boton, CampoDeClave, CampoFecha, ElegirReceptor, EstadoVacio, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-consolidada">
      <header class="encabezado">
        <h2 id="titulo-consolidada">Factura consolidada</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para emitir la factura consolidada"
          data-sin-permiso
        >
          <a accion uiBoton routerLink="/">Volver al inicio</a>
        </ui-estado-vacio>
      } @else if (puede()) {
        <section class="seccion" aria-labelledby="titulo-cliente">
          <h3 id="titulo-cliente">Cliente</h3>
          @if (cliente(); as c) {
            <p data-cliente>
              <strong>{{ c.nombre }}</strong>
              <button
                uiBoton
                type="button"
                variante="fantasma"
                data-cambiar-cliente
                [disabled]="ocupado() || congelado()"
                (click)="cambiarCliente()"
              >
                Cambiar de cliente
              </button>
            </p>
          } @else {
            <app-elegir-receptor (elegido)="elegirCliente($event)" />
          }
        </section>

        @if (cliente()) {
          <form class="herramientas" novalidate (submit)="consultar($event)">
            <app-campo-fecha
              etiqueta="Desde (AAAA-MM-DD)"
              [(valor)]="desde"
              [error]="periodo().desde"
            />
            <app-campo-fecha
              etiqueta="Hasta (AAAA-MM-DD)"
              [(valor)]="hasta"
              [error]="periodo().hasta"
            />
            <button uiBoton type="submit" data-consultar [disabled]="cargando()">Consultar</button>
          </form>
          @if (errorDeLista(); as e) {
            <ui-aviso tono="peligro" data-error-lista>{{ e.mensaje }}</ui-aviso>
          }
          @if (cargando()) {
            <p class="ayuda" role="status">Cargando documentos…</p>
          } @else if (documentos(); as lista) {
            @if (lista.length === 0) {
              <p class="ayuda" role="status" data-vacio>
                El cliente no tiene documentos confirmados en ese periodo.
              </p>
            } @else {
              <table
                class="tabla-simple"
                aria-label="Documentos confirmados del cliente"
                data-documentos
              >
                <thead>
                  <tr>
                    <th scope="col">Marcar</th>
                    <th scope="col">Folio</th>
                    <th scope="col">Fecha</th>
                    <th scope="col">Total</th>
                    <th scope="col">Estado fiscal</th>
                  </tr>
                </thead>
                <tbody>
                  @for (d of lista; track d.id) {
                    <tr [attr.data-fila]="d.id">
                      <td>
                        <input
                          type="checkbox"
                          [attr.aria-label]="'Marcar ' + d.folio"
                          [checked]="estaMarcado(d.id)"
                          [disabled]="!sePuedeAlternar(d.id)"
                          (change)="alternar(d)"
                        />
                      </td>
                      <td>{{ d.folio }}</td>
                      <td>{{ fecha(d.creadoEn) }}</td>
                      <td class="cifra">{{ importe(d.total) }}</td>
                      <td>
                        @switch (estadoDe(d.id).tipo) {
                          @case ('amparado') {
                            <span data-amparado>Ya facturado</span>
                            @if (comprobanteDe(d.id); as cid) {
                              <button
                                uiBoton
                                type="button"
                                variante="fantasma"
                                [attr.aria-label]="'Ver la factura de ' + d.folio"
                                (click)="ver(cid)"
                              >
                                Ver
                              </button>
                            }
                          }
                          @case ('libre') {
                            Sin facturar
                          }
                          @case ('fallo') {
                            <span data-sin-estado>No se pudo consultar</span>
                          }
                          @default {
                            Consultando…
                          }
                        }
                        @if (marcas()[d.id]; as m) {
                          <span class="error" role="status" data-marca>{{ m.texto }}</span>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
              <nav class="acciones" aria-label="Páginas de documentos">
                <button
                  uiBoton
                  type="button"
                  data-anterior
                  [disabled]="pagina() <= 1 || cargando()"
                  (click)="irA(pagina() - 1)"
                >
                  Anterior
                </button>
                <span>Página {{ pagina() }} de {{ paginas() }}</span>
                <button
                  uiBoton
                  type="button"
                  data-siguiente
                  [disabled]="pagina() >= paginas() || cargando()"
                  (click)="irA(pagina() + 1)"
                >
                  Siguiente
                </button>
              </nav>
            }
          }

          <p role="status" data-resumen>
            Marcados: {{ seleccion().length }} · Suma: {{ importe(suma()) }}
          </p>
          @if (seleccion().length >= maximo) {
            <ui-aviso tono="informacion" data-tope>
              Se marcaron {{ maximo }} documentos, el máximo por factura.
            </ui-aviso>
          }
          @if (marcasDeLaSeleccion().length) {
            <ui-aviso tono="advertencia" titulo="Documentos marcados con problema" data-marcas>
              <ul class="lista-simple">
                @for (m of marcasDeLaSeleccion(); track m.folio) {
                  <li>{{ m.folio }}: {{ m.texto }}</li>
                }
              </ul>
            </ui-aviso>
          }
          <ui-aviso tono="informacion" data-devoluciones>
            Se factura cada documento completo. Si alguno tiene devoluciones, salen como notas de
            crédito (egresos) relacionadas con esta factura.
          </ui-aviso>

          @if (errorDeReceptor(); as e) {
            <ui-aviso tono="peligro" data-error-receptor>
              {{ e.mensaje }}
              <button uiBoton type="button" (click)="cargarReceptor()">Reintentar</button>
            </ui-aviso>
          } @else if (cargandoReceptor()) {
            <p class="ayuda" role="status">Cargando datos fiscales…</p>
          } @else if (receptor()) {
            <form class="formulario" novalidate (submit)="facturar($event)">
              <app-campo-de-clave
                etiqueta="Uso del CFDI"
                catalogo="c_UsoCFDI"
                [valor]="uso()"
                (valorChange)="cambiarUso($event)"
                [error]="errorDeUso()"
              />
              @if (opciones().length) {
                <fieldset class="seccion" data-formas>
                  <legend>Forma de pago (elige una)</legend>
                  @for (o of opciones(); track o) {
                    <label class="casilla-fila">
                      <input
                        type="radio"
                        name="forma-pago-consolidada"
                        [value]="o"
                        [checked]="forma() === o"
                        [disabled]="congelado()"
                        (change)="forma.set(o)"
                      />
                      {{ o }} {{ descripciones()[o] ?? '' }}
                    </label>
                  }
                </fieldset>
              }
              @if (error(); as e) {
                <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
              }
              @if (congelado()) {
                <ui-aviso tono="advertencia" titulo="No llegó la respuesta" data-sin-respuesta>
                  La factura pudo haberse registrado. Repite el mismo envío: no se factura dos
                  veces.
                  <button
                    uiBoton
                    type="button"
                    data-repetir
                    [disabled]="ocupado()"
                    (click)="repetir()"
                  >
                    Repetir el mismo envío
                  </button>
                </ui-aviso>
              }
              <div class="acciones">
                <button
                  uiBoton
                  type="submit"
                  variante="primario"
                  data-facturar
                  [disabled]="ocupado() || congelado() || seleccion().length === 0"
                >
                  Emitir factura consolidada
                </button>
              </div>
            </form>
          } @else {
            <ui-aviso
              tono="advertencia"
              titulo="Faltan los datos fiscales del cliente"
              data-sin-datos
            >
              Sus ventas no se bloquean: sin datos fiscales van a la factura global (BR-FIS-001).
              <button uiBoton type="button" data-capturar (click)="capturar()">
                Capturar datos fiscales
              </button>
            </ui-aviso>
          }
        }
      }
    </section>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FacturaConsolidada {
  private readonly api = inject(FiscalServicio);
  private readonly ventas = inject(VentasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  /** El cuerpo y la clave enviados sin respuesta definitiva: es lo único que se puede repetir. */
  private readonly envio: Envio = new EnvioCongelado();
  /** Solo vale la respuesta de la última lista pedida (y de los estados de sus filas). */
  private consulta = 0;
  private consultaDeReceptor = 0;

  protected readonly maximo = MAXIMO_DE_DOCUMENTOS;
  protected readonly cliente = signal<ReceptorElegido | null>(null);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  /** Fechas (pedido de Will, 2026-12): reales y en orden; el error va junto al campo. */
  protected readonly periodo = computed(() => validarPeriodo(this.desde(), this.hasta()));
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly documentos = signal<readonly ElementoDeDocumento[] | null>(null);
  protected readonly cargando = signal(false);
  protected readonly errorDeLista = signal<ErrorDeApi | null>(null);
  private readonly estados = signal<Readonly<Record<string, EstadoDeFila>>>({});
  protected readonly marcas = signal<Readonly<Record<string, Marca>>>({});
  /** En el orden en que se marcaron; se conserva entre páginas. */
  protected readonly seleccion = signal<readonly Marcado[]>([]);
  protected readonly receptor = signal<ReceptorFiscal | null>(null);
  protected readonly cargandoReceptor = signal(false);
  protected readonly errorDeReceptor = signal<ErrorDeApi | null>(null);
  protected readonly uso = signal('');
  protected readonly errorDeUso = signal<string | null>(null);
  protected readonly opciones = signal<readonly string[]>([]);
  protected readonly descripciones = signal<Readonly<Record<string, string>>>({});
  protected readonly forma = signal('');
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly congelado = this.envio.porConfirmar;

  /** D3: sin `rep.ventas.consultar` el servidor solo lista lo propio y ocultaría consumos. */
  protected readonly puede = computed(() => {
    const p = this.sesion.permisos();
    return (
      tienePermiso(p, PERMISOS_FIS.emitir) &&
      tienePermiso(p, PERMISOS_FIS.consultar) &&
      tienePermiso(p, PERMISOS_VEN.consultarVentas)
    );
  });
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puede());
  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / TAMANO_DE_PAGINA)),
  );
  protected readonly suma = computed(() => this.seleccion().reduce((s, d) => sumar(s, d.total), 0));
  protected readonly marcasDeLaSeleccion = computed(() => {
    const m = this.marcas();
    return this.seleccion()
      .filter((d) => m[d.id])
      .map((d) => ({ folio: d.folio, texto: m[d.id].texto }));
  });

  protected importe(v: number): string {
    return formatearImporte(v, 'MXN');
  }

  protected fecha(v: string): string {
    return v.replace('T', ' ').slice(0, 16);
  }

  protected estadoDe(id: string): EstadoDeFila {
    return this.estados()[id] ?? { tipo: 'consultando' };
  }

  protected comprobanteDe(id: string): string | null {
    const e = this.estados()[id];
    return e?.tipo === 'amparado' ? e.comprobanteId : null;
  }

  protected estaMarcado(id: string): boolean {
    return this.seleccion().some((d) => d.id === id);
  }

  /** Lo marcado siempre se puede desmarcar; marcar pide que el servidor diga que está libre y que no haya tope. */
  protected sePuedeAlternar(id: string): boolean {
    if (this.ocupado() || this.congelado()) return false;
    if (this.estaMarcado(id)) return true;
    return (
      this.estadoDe(id).tipo === 'libre' &&
      !this.marcas()[id]?.bloquea &&
      this.seleccion().length < MAXIMO_DE_DOCUMENTOS
    );
  }

  protected alternar(d: ElementoDeDocumento): void {
    if (!this.sePuedeAlternar(d.id)) return;
    if (this.estaMarcado(d.id)) {
      this.seleccion.update((s) => s.filter((x) => x.id !== d.id));
    } else {
      this.seleccion.update((s) => [...s, { id: d.id, folio: d.folio, total: d.total }]);
    }
  }

  protected async elegirCliente(c: ReceptorElegido): Promise<void> {
    this.cliente.set(c);
    await Promise.all([this.cargarReceptor(), this.cargarPagina(1)]);
  }

  /** Otro cliente es otra factura: nada de lo marcado ni de lo revisado se conserva. */
  protected cambiarCliente(): void {
    if (this.ocupado() || this.congelado()) return;
    this.consulta++;
    this.consultaDeReceptor++;
    this.cliente.set(null);
    this.seleccion.set([]);
    this.marcas.set({});
    this.estados.set({});
    this.documentos.set(null);
    this.total.set(0);
    this.pagina.set(1);
    this.receptor.set(null);
    this.uso.set('');
    this.opciones.set([]);
    this.forma.set('');
    this.error.set(null);
    this.errorDeUso.set(null);
    this.errorDeLista.set(null);
    this.errorDeReceptor.set(null);
  }

  protected async consultar(evento: Event): Promise<void> {
    evento.preventDefault();
    await this.cargarPagina(1);
  }

  protected async irA(pagina: number): Promise<void> {
    await this.cargarPagina(pagina);
  }

  private async cargarPagina(pagina: number): Promise<void> {
    const c = this.cliente();
    if (!c) return;
    const desde = this.desde().trim();
    const hasta = this.hasta().trim();
    if (!desde && !hasta) return;
    if (esFecha(desde) && esFecha(hasta) && hasta < desde) {
      this.errorDeLista.set({
        clase: 'regla',
        mensaje: '«Hasta» no puede ser antes de «Desde».',
        recargar: false,
      });
      return;
    }
    if (!esFecha(desde) || !esFecha(hasta)) {
      this.errorDeLista.set({
        clase: 'regla',
        mensaje: 'Escribe el periodo como AAAA-MM-DD.',
        recargar: false,
      });
      return;
    }
    const mia = ++this.consulta;
    this.errorDeLista.set(null);
    this.cargando.set(true);
    const r = await this.ventas.listarDocumentos({
      pagina,
      tamano: TAMANO_DE_PAGINA,
      clienteId: c.id,
      estado: 'confirmado',
      desde,
      hasta,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.errorDeLista.set(r.error);
      return;
    }
    this.pagina.set(pagina);
    this.total.set(r.valor.total);
    this.documentos.set(r.valor.datos);
    // Cada fila agrega su estado al llegar; una respuesta de una lista anterior ya no cuenta (L29).
    const consultando: Record<string, EstadoDeFila> = {};
    for (const d of r.valor.datos) consultando[d.id] = { tipo: 'consultando' };
    this.estados.update((e) => ({ ...e, ...consultando }));
    await Promise.all(r.valor.datos.map((d) => this.consultarEstado(d.id, mia)));
  }

  private async consultarEstado(id: string, mia: number): Promise<void> {
    const r = await this.api.estadoDeDocumento(id);
    if (mia !== this.consulta) return;
    const estado: EstadoDeFila = !r.ok
      ? { tipo: 'fallo' }
      : r.valor.amparado
        ? { tipo: 'amparado', comprobanteId: r.valor.comprobanteId ?? null }
        : { tipo: 'libre' };
    this.estados.update((e) => ({ ...e, [id]: estado }));
  }

  protected async cargarReceptor(): Promise<void> {
    const c = this.cliente();
    if (!c) return;
    const mia = ++this.consultaDeReceptor;
    this.errorDeReceptor.set(null);
    this.cargandoReceptor.set(true);
    const r = await this.api.obtenerReceptor(c.id);
    if (mia !== this.consultaDeReceptor) return;
    this.cargandoReceptor.set(false);
    if (r.ok) {
      this.receptor.set(r.valor);
      // El uso escrito a mano se respeta; si no hay, se precarga el habitual del receptor.
      if (!this.uso()) this.uso.set(r.valor.usoHabitual ?? '');
    } else if (r.error.clase === 'no-existe') {
      this.receptor.set(null);
    } else {
      this.errorDeReceptor.set(r.error);
    }
  }

  protected cambiarUso(uso: string): void {
    if (this.congelado()) return;
    this.uso.set(uso);
    this.errorDeUso.set(null);
  }

  /** BR-FIS-001: el formulario de receptor de siempre; al guardar se relee y la selección sigue igual. */
  protected capturar(): void {
    const c = this.cliente();
    if (!c) return;
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeReceptor>(
      FormularioDeReceptor,
      { titulo: 'Datos fiscales del cliente', datos: { terceroId: c.id, cliente: c.nombre } },
    );
    ref.cerrado.subscribe((guardado) => {
      if (guardado) {
        this.error.set(null);
        void this.cargarReceptor();
      }
    });
  }

  protected async facturar(evento: Event): Promise<void> {
    evento.preventDefault();
    const c = this.cliente();
    if (!c || this.ocupado() || this.congelado()) return;
    this.error.set(null);
    this.errorDeUso.set(null);
    const seleccion = this.seleccion();
    if (seleccion.length === 0) {
      this.error.set({ clase: 'regla', mensaje: 'Marca al menos un documento.', recargar: false });
      return;
    }
    const uso = this.uso().trim();
    if (!uso) {
      this.errorDeUso.set('Elige el uso del CFDI.');
      return;
    }
    const forma = this.forma();
    if (this.opciones().length && !forma) {
      this.error.set({ clase: 'regla', mensaje: 'Elige la forma de pago.', recargar: false });
      return;
    }
    const n = seleccion.length;
    const confirmado = await confirmar(this.superposicion, {
      titulo: 'Emitir factura consolidada',
      mensaje: `Se emitirá una sola factura a ${c.nombre} por ${n} ${n === 1 ? 'documento' : 'documentos'}, con suma de ${this.importe(this.suma())}. Un documento se factura una sola vez.`,
      textoConfirmar: 'Emitir',
    });
    if (!confirmado || this.ocupado() || this.congelado()) return;
    const cuerpo: PeticionDeConsolidado = {
      comprobanteId: uuidV7(),
      clienteId: c.id,
      documentoIds: seleccion.map((d) => d.id),
      usoCfdi: uso,
      ...(forma ? { formaPago: forma } : {}),
    };
    await this.resolver(() => this.envio.enviar(null, (k) => this.api.consolidar(cuerpo, k)));
  }

  protected async repetir(): Promise<void> {
    await this.resolver(() => this.envio.reintentar());
  }

  private async resolver(mandar: () => ReturnType<Envio['enviar']>): Promise<void> {
    if (this.ocupado()) return;
    this.ocupado.set(true);
    const envio = await mandar();
    this.ocupado.set(false);
    if (!envio) return;
    const r = envio.resultado;
    if (r.ok) {
      this.terminar(r.valor.comprobante);
      return;
    }
    this.error.set(r.error);
    if (envio.destino === 'por-confirmar') return;
    await this.explicar(r.error);
  }

  /** Lo emitido se abre con su estado; lo facturado sale de la selección y la página se vuelve a consultar. */
  private terminar(c: Comprobante): void {
    this.error.set(null);
    this.seleccion.set([]);
    this.marcas.set({});
    this.opciones.set([]);
    this.forma.set('');
    abrirComprobanteFiscal(this.superposicion, c.id);
    void this.cargarPagina(this.pagina());
  }

  /** Un rechazo nunca vacía la selección: marca el documento si el servidor dice cuál. */
  private async explicar(e: ErrorDeApi): Promise<void> {
    const cuerpo = e.cuerpo ?? {};
    const documentoId = typeof cuerpo['documentoId'] === 'string' ? cuerpo['documentoId'] : null;
    switch (e.codigo) {
      case 'BR-FIS-002': {
        const c = cuerpo['comprobante'] as Comprobante | null | undefined;
        const marcados = new Set(this.seleccion().map((d) => d.id));
        const amparados = (c?.documentos ?? []).filter(
          (d) => d.papel === 'ampara' && d.activo && marcados.has(d.documentoId),
        );
        const texto = c ? `Ya facturado en ${c.serie}${c.folio}.` : 'Ya facturado.';
        for (const d of amparados) {
          this.marcar(d.documentoId, { texto, bloquea: true });
          this.estados.update((x) => ({
            ...x,
            [d.documentoId]: { tipo: 'amparado', comprobanteId: c?.id ?? null },
          }));
        }
        return;
      }
      case 'fis.documento.otro_cliente':
        if (documentoId) this.marcar(documentoId, { texto: 'Es de otro cliente.', bloquea: true });
        return;
      case 'fis.documento.en_factura_global':
        if (documentoId) {
          this.marcar(documentoId, { texto: 'Está en una factura global.', bloquea: true });
        }
        return;
      case 'fis.forma_pago.requerida':
        this.opciones.set((cuerpo['opciones'] as readonly string[] | undefined) ?? []);
        this.forma.set('');
        await this.describirFormas();
        return;
      case 'BR-FIS-001':
        this.receptor.set(null);
        return;
      default:
        this.errorDeUso.set(errorDeCampo(e, 'usoCfdi'));
        if (e.clase === 'version') void this.cargarPagina(this.pagina());
    }
  }

  private marcar(id: string, m: Marca): void {
    this.marcas.update((x) => ({ ...x, [id]: m }));
  }

  /** Solo la descripción de cada clave ofrecida; si el catálogo no responde, quedan las claves. */
  private async describirFormas(): Promise<void> {
    const contexto = await this.sesion.contextoDeSesion();
    const r = await this.api.buscarEnCatalogo('c_FormaPago', {
      q: '',
      vigenteEn: hoy(contexto?.sucursal.zonaHoraria),
      pagina: 1,
      tamano: 200,
    });
    if (!r.ok) return;
    this.descripciones.set(
      Object.fromEntries(r.valor.datos.map((v: ValorDeCatalogo) => [v.clave, v.descripcion])),
    );
  }

  protected ver(id: string): void {
    abrirComprobanteFiscal(this.superposicion, id);
  }
}
