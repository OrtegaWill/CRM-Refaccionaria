import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { esMayor, restar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { ErrorDeApi, OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton, EstadoVacio, Insignia } from '@ui';
import { descargarArchivo } from '../reportes/descargar';
import { AutorizacionDelCliente } from './autorizacion';
import { TIPO_DE_LINEA_TEXTO, estadoLegible } from './etiquetas';
import { EnvioDeOrden, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { LineaFormulario } from './linea-formulario';
import { PERMISOS_TAL } from './permisos';
import { PresupuestoServicio } from './presupuesto.servicio';
import type {
  Autorizacion,
  DatosDeLinea,
  Hallazgo,
  LineaDeOrden,
  Presupuesto,
  ResumenDePresupuesto,
} from './presupuesto.tipos';

export const LARGO_DE_OBSERVACIONES_DE_PRESUPUESTO = 1000;
/** Qué versión se puede crear según el estado de la orden (SPEC-TAL-002 §6.1 punto 4, «Crear versión»). */
const PRINCIPAL = new Set(['recibida', 'enDiagnostico', 'presupuestada', 'rechazada']);
const COMPLEMENTARIO = new Set(['autorizada', 'enProceso', 'enEsperaRefaccion']);

interface Cambio {
  readonly descripcion: string;
  readonly antes: number | undefined;
  readonly ahora: number | undefined;
}

/**
 * Presupuesto de la orden (SPEC-TAL-002 §6.1 puntos 4 y 7): versiones, líneas del borrador con su existencia, presentar,
 * descartar, imprimir y la autorización del cliente. No suma ni calcula importes: muestra los del servidor. En teléfono
 * es de lectura (lo que escribe lleva `.solo-escritorio`). Toda escritura sale una sola vez y, sin respuesta, se repite
 * igual.
 */
@Component({
  selector: 'app-taller-presupuesto',
  imports: [AutorizacionDelCliente, Aviso, Boton, EstadoVacio, Insignia, LineaFormulario],
  template: `
    <div class="paso" data-presupuesto>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>{{ e }}</ui-aviso>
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

      @if (autorizando(); as a) {
        @if (detalle(); as d) {
          <app-taller-autorizacion
            class="solo-escritorio"
            [orden]="orden()"
            [presupuesto]="d"
            [corrige]="a.corrige"
            (cambiada)="cambiada.emit($event)"
            (hecho)="terminarAutorizacion()"
          />
        }
      } @else if (versiones(); as vs) {
        @if (vs.length > 1) {
          <div class="campo-nativo">
            <label for="version-presupuesto">Versión</label>
            <select
              id="version-presupuesto"
              data-versiones
              [disabled]="envio.ocupado()"
              (change)="elegir(+$any($event.target).value)"
            >
              @for (v of vs; track v.version) {
                <option [value]="v.version" [selected]="v.version === seleccionada()">
                  {{ v.version }}{{ v.esComplementario ? ' (complementario)' : '' }} ·
                  {{ estado(v.estado) }}
                </option>
              }
            </select>
          </div>
        }
        @if (puedeCrear()) {
          <button
            uiBoton
            type="button"
            variante="primario"
            class="grande solo-escritorio"
            data-crear
            [disabled]="envio.bloqueado()"
            (click)="crear()"
          >
            {{ etiquetaDeCrear() }}
          </button>
        }

        @if (!vs.length) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Todavía no hay presupuesto"
            descripcion="Cree la primera versión y agregue refacciones, mano de obra o conceptos."
          >
            <button uiBoton accion type="button" data-releer (click)="cargar()">
              Volver a leer
            </button>
          </ui-estado-vacio>
        } @else if (detalle(); as p) {
          <header class="encabezado">
            <h3>Versión {{ p.version }}{{ p.esComplementario ? ' · complementario' : '' }}</h3>
            <span class="acciones">
              <ui-insignia
                [tono]="p.estado === 'rechazado' ? 'peligro' : 'neutra'"
                [texto]="estado(p.estado)"
              />
              @if (p.vencido) {
                <ui-insignia tono="advertencia" texto="Vencido" data-vencido />
              }
              @if (p.estado === 'reemplazado') {
                <span data-reemplazado>Hay una versión más nueva.</span>
              }
            </span>
          </header>
          @if (p.vigenteHasta) {
            <p>Vigente hasta {{ p.vigenteHasta }}.</p>
          }
          @if (p.vencido) {
            <ui-aviso tono="advertencia" data-aviso-vencido>
              El presupuesto venció: cree una versión nueva con los precios de hoy.
            </ui-aviso>
          }
          @for (a of p.advertencias; track a.codigo) {
            <ui-aviso tono="advertencia">{{ a.mensaje }}</ui-aviso>
          }
          @if (cambios(); as c) {
            <ui-aviso tono="advertencia" data-desactualizado>
              Los precios cambiaron y el total ya no es el que vio. Revise y vuelva a presentar.
              <ul class="lista">
                @for (x of c.lineas; track x.descripcion) {
                  <li>{{ x.descripcion }}: {{ importe(x.antes) }} → {{ importe(x.ahora) }}</li>
                }
                <li>Total: {{ importe(c.total.antes) }} → {{ importe(c.total.ahora) }}</li>
              </ul>
            </ui-aviso>
          }

          <ul class="lista tarjetas" aria-label="Líneas del presupuesto">
            @for (l of p.lineas; track l.id) {
              <li class="tarjeta" [attr.data-linea]="l.id">
                <div class="encabezado">
                  <strong>{{ l.numero }}. {{ l.descripcion }}</strong>
                  <span class="importe">{{ importe(l.importe) }}</span>
                </div>
                <p>
                  {{ tipo(l.tipo) }} · {{ l.codigo }} · {{ l.cantidades.presupuestada }}
                  {{ l.unidad.nombre }} × {{ importe(l.precioAplicado) }}
                  @if (l.descuento && l.descuento.porcentaje > 0) {
                    · descuento {{ l.descuento.porcentaje }} %
                  }
                </p>
                @if (textoDeCompatibilidad(l.compatibilidad); as c) {
                  <p data-compatibilidad>{{ c }}</p>
                }
                @if (l.existencia; as x) {
                  <p data-existencia>
                    Disponible: {{ x.disponible }}
                    @if (faltante(l); as f) {
                      · <strong data-faltante>Faltan {{ f }}</strong>
                    }
                  </p>
                }
                @if (editable()) {
                  <div class="acciones solo-escritorio">
                    <button
                      uiBoton
                      type="button"
                      data-editar-linea
                      [disabled]="envio.ocupado()"
                      (click)="abrirLinea(l)"
                    >
                      Editar
                    </button>
                    <button
                      uiBoton
                      type="button"
                      data-retirar-linea
                      [disabled]="envio.bloqueado()"
                      (click)="retirar(l)"
                    >
                      Retirar
                    </button>
                  </div>
                }
              </li>
            } @empty {
              <li>Sin líneas. Agregue refacciones, mano de obra o conceptos.</li>
            }
          </ul>

          @if (p.total !== undefined) {
            <dl class="totales" data-totales>
              <dt>Subtotal</dt>
              <dd>{{ importe(p.subtotal) }}</dd>
              <dt>Descuento</dt>
              <dd>{{ importe(p.descuentoTotal) }}</dd>
              <dt>Impuestos</dt>
              <dd>{{ importe(p.impuestos) }}</dd>
              <dt>Total</dt>
              <dd class="total" data-total>{{ importe(p.total) }}</dd>
            </dl>
          }

          @if (editable()) {
            <div class="paso solo-escritorio">
              @if (linea(); as f) {
                <app-taller-linea-formulario
                  [linea]="f.linea"
                  [hallazgos]="hallazgos()"
                  [ocupado]="envio.bloqueado()"
                  [unidadId]="orden().unidad.id"
                  [errores]="erroresDeLinea()"
                  (guardar)="guardarLinea($event)"
                  (cancelar)="linea.set(null)"
                />
              } @else {
                <button
                  uiBoton
                  type="button"
                  class="grande"
                  data-agregar-linea
                  [disabled]="envio.ocupado()"
                  (click)="abrirLinea(null)"
                >
                  Agregar línea
                </button>
              }
              <div class="campo-nativo">
                <label for="observaciones-presupuesto">Observaciones (opcional)</label>
                <textarea
                  id="observaciones-presupuesto"
                  data-observaciones
                  [maxLength]="largoObservaciones"
                  [value]="observaciones()"
                  (input)="observaciones.set($any($event.target).value)"
                ></textarea>
              </div>
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande"
                data-presentar
                [disabled]="envio.bloqueado() || !p.lineas.length || linea() !== null"
                (click)="presentar()"
              >
                Presentar al cliente por {{ importe(p.total) }}
              </button>
              @if (envio.enviando()) {
                <p role="status">
                  Guardando… Si hace falta una autorización interna se pedirá aquí mismo.
                </p>
              }
            </div>
          }

          <div class="acciones">
            <button uiBoton type="button" data-imprimir (click)="imprimir()">Imprimir</button>
            @if (puedeAutorizar()) {
              <button
                uiBoton
                type="button"
                variante="primario"
                class="grande solo-escritorio"
                data-autorizar
                [disabled]="envio.ocupado()"
                (click)="autorizando.set({ corrige: null })"
              >
                Autorización del cliente
              </button>
            }
            @if (corregible(); as c) {
              <button
                uiBoton
                type="button"
                class="solo-escritorio"
                data-corregir
                [disabled]="envio.ocupado()"
                (click)="autorizando.set({ corrige: c })"
              >
                Corregir la autorización
              </button>
            }
            @if (puedeDescartar()) {
              <button
                uiBoton
                type="button"
                class="solo-escritorio"
                data-descartar
                [disabled]="envio.ocupado()"
                (click)="descartando.set(true)"
              >
                Descartar versión
              </button>
            }
          </div>
          @if (descartando()) {
            <form
              class="paso solo-escritorio"
              data-formulario-descarte
              (submit)="descartar($event)"
            >
              <div class="campo-nativo">
                <label for="motivo-descarte-presupuesto">Motivo del descarte</label>
                <textarea
                  id="motivo-descarte-presupuesto"
                  data-motivo
                  maxlength="300"
                  [value]="motivo()"
                  (input)="motivo.set($any($event.target).value)"
                ></textarea>
              </div>
              <div class="acciones">
                <button
                  uiBoton
                  type="submit"
                  variante="destructivo"
                  data-confirmar-descarte
                  [disabled]="!motivo().trim() || envio.bloqueado()"
                >
                  Descartar
                </button>
                <button uiBoton type="button" (click)="descartando.set(false)">Cancelar</button>
              </div>
            </form>
          }
        } @else if (!error()) {
          <p data-cargando-version>Cargando la versión…</p>
        }
      } @else if (!error()) {
        <p data-cargando>Cargando el presupuesto…</p>
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PresupuestoDeOrden {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();

  private readonly api = inject(PresupuestoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly autorizacion = viewChild(AutorizacionDelCliente);

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly largoObservaciones = LARGO_DE_OBSERVACIONES_DE_PRESUPUESTO;
  protected readonly estado = estadoLegible;
  /** Informa, no impide (BR-AUT-001): el servidor decide, la pantalla solo lo dice con texto. */
  protected readonly textoDeCompatibilidad = (c: string | null | undefined): string | null =>
    c === 'aplica'
      ? 'Compatible con el vehículo'
      : c === 'verificar'
        ? 'Verificar compatibilidad'
        : c === 'sin_aplicacion'
          ? 'Sin aplicación registrada para el vehículo'
          : null;
  protected readonly tipo = (t: string) => TIPO_DE_LINEA_TEXTO[t] ?? t;

  protected readonly versiones = signal<readonly ResumenDePresupuesto[] | null>(null);
  protected readonly seleccionada = signal<number | null>(null);
  protected readonly detalle = signal<Presupuesto | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly linea = signal<{ linea: LineaDeOrden | null } | null>(null);
  protected readonly erroresDeLinea = signal<Readonly<Record<string, string>>>({});
  protected readonly hallazgos = signal<readonly Hallazgo[]>([]);
  protected readonly observaciones = signal('');
  protected readonly descartando = signal(false);
  protected readonly motivo = signal('');
  protected readonly cambios = signal<{
    lineas: readonly Cambio[];
    total: { antes: number | undefined; ahora: number | undefined };
  } | null>(null);
  protected readonly autorizando = signal<{ corrige: Autorizacion | null } | null>(null);
  private readonly autorizaciones = signal<readonly Autorizacion[]>([]);
  private consulta = 0;

  private puede(permiso: string): boolean {
    return tienePermiso(this.sesion.permisos(), permiso);
  }
  private readonly elabora = computed(() => this.puede(PERMISOS_TAL.presupuestar));
  private readonly autoriza = computed(() => this.puede(PERMISOS_TAL.autorizarCliente));

  protected readonly editable = computed(
    () => this.elabora() && this.detalle()?.estado === 'borrador',
  );
  protected readonly puedeCrear = computed(() => {
    const estado = this.orden().estado;
    return (
      this.elabora() &&
      (PRINCIPAL.has(estado) || COMPLEMENTARIO.has(estado)) &&
      !this.versiones()?.some((v) => v.estado === 'borrador')
    );
  });
  protected readonly etiquetaDeCrear = computed(() => {
    if (COMPLEMENTARIO.has(this.orden().estado)) return 'Presupuesto complementario';
    return this.versiones()?.length ? 'Nueva versión' : 'Crear presupuesto';
  });
  protected readonly puedeAutorizar = computed(() => {
    const d = this.detalle();
    return this.autoriza() && d?.estado === 'enviado' && !d.vencido;
  });
  protected readonly puedeDescartar = computed(() => {
    const d = this.detalle();
    if (!this.elabora() || !d) return false;
    return d.estado === 'borrador' || (d.estado === 'enviado' && d.esComplementario);
  });
  /** La última autorización de la versión (la que nadie ha corregido): la única que se corrige. */
  protected readonly corregible = computed(() => {
    const d = this.detalle();
    if (!d || !this.autoriza() || !COMPLEMENTARIO.has(this.orden().estado)) return null;
    if (d.estado !== 'autorizado' && d.estado !== 'rechazado') return null;
    const todas = this.autorizaciones().filter((a) => a.presupuestoVersion === d.version);
    return todas.find((a) => !todas.some((b) => b.corrigeId === a.id)) ?? null;
  });

  /** Algo quedó sin confirmar: la ficha pide confirmación antes de salir. */
  porConfirmar(): boolean {
    return this.envio.porConfirmar() || (this.autorizacion()?.envio.porConfirmar() ?? false);
  }

  constructor() {
    queueMicrotask(() => void this.cargar());
  }

  async cargar(numero?: number): Promise<void> {
    const mia = ++this.consulta;
    const id = this.orden().id;
    this.error.set(null);
    const lista = await this.api.versiones(id);
    if (mia !== this.consulta) return;
    if (!lista.ok) {
      this.error.set(lista.error);
      return;
    }
    const versiones = [...lista.valor.elementos].sort((a, b) => a.version - b.version);
    this.versiones.set(versiones);
    const pedida = numero ?? this.seleccionada();
    const elegida = versiones.find((v) => v.version === pedida) ?? versiones.at(-1);
    if (!elegida) {
      this.seleccionada.set(null);
      this.detalle.set(null);
      return;
    }
    await this.leerVersion(elegida.version, mia);
  }

  private async leerVersion(numero: number, mia: number): Promise<void> {
    const id = this.orden().id;
    this.seleccionada.set(numero);
    this.detalle.set(null);
    const r = await this.api.version(id, numero);
    if (mia !== this.consulta) return;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.poner(r.valor);
  }

  private poner(p: Presupuesto): void {
    this.detalle.set(p);
    this.seleccionada.set(p.version);
    this.observaciones.set(p.observaciones ?? '');
    if (this.autoriza() && (p.estado === 'autorizado' || p.estado === 'rechazado'))
      void this.leerAutorizaciones();
  }

  private async leerAutorizaciones(): Promise<void> {
    const r = await this.api.autorizaciones(this.orden().id);
    if (r.ok) this.autorizaciones.set(r.valor.elementos);
    else this.error.set(r.error);
  }

  protected elegir(numero: number): void {
    this.cerrarFormularios();
    void this.leerVersion(numero, ++this.consulta);
  }

  private cerrarFormularios(): void {
    this.linea.set(null);
    this.descartando.set(false);
    this.cambios.set(null);
    this.errorEnvio.set(null);
  }

  protected importe(n: number | undefined): string {
    return n === undefined ? '' : formatearImporte(n, this.detalle()?.moneda);
  }

  protected faltante(l: LineaDeOrden): number | null {
    if (!l.existencia) return null;
    return esMayor(l.cantidades.presupuestada, l.existencia.disponible)
      ? restar(l.cantidades.presupuestada, l.existencia.disponible)
      : null;
  }

  // ---- escrituras ----

  private async escribir(
    llamada: (clave: string) => Promise<ResultadoApi<Presupuesto>>,
    alGuardar: (p: Presupuesto) => void | Promise<void>,
    alFallar?: (e: ErrorDeApi) => void,
  ): Promise<void> {
    if (this.envio.ocupado()) return;
    this.errorEnvio.set(null);
    this.erroresDeLinea.set({});
    await this.envio.enviar(llamada, async (r) => {
      if (r.ok) {
        this.cambiada.emit(r.valor.ordenVersion);
        await alGuardar(r.valor);
        return;
      }
      this.errorEnvio.set(r.error.mensaje);
      alFallar?.(r.error);
      if (esConflicto(r.error)) {
        this.cambiada.emit(null);
        const version = r.error.cuerpo?.['version'];
        this.linea.set(null);
        await this.cargar(typeof version === 'number' ? version : undefined);
      }
    });
  }

  protected crear(): void {
    const ordenId = this.orden().id;
    const cuerpo = {
      presupuestoId: uuidV7(),
      esComplementario: COMPLEMENTARIO.has(this.orden().estado),
      version: this.orden().version,
    };
    this.cerrarFormularios();
    void this.escribir(
      (k) => this.api.crearVersion(ordenId, cuerpo, k),
      async (p) => this.cargar(p.version),
    );
  }

  protected abrirLinea(linea: LineaDeOrden | null): void {
    if (this.envio.ocupado()) return;
    this.cambios.set(null);
    this.erroresDeLinea.set({});
    this.linea.set({ linea });
    // Los hallazgos vigentes, para ligar la línea; sin ellos la línea se captura igual.
    void this.api.hallazgos(this.orden().id).then((r) => {
      if (r.ok) this.hallazgos.set(r.valor.elementos.filter((h) => h.estado !== 'descartado'));
    });
  }

  protected guardarLinea(datos: Omit<DatosDeLinea, 'version'>): void {
    const actual = this.linea();
    if (!actual) return;
    const ordenId = this.orden().id;
    const cuerpo = { ...datos, version: this.orden().version };
    void this.escribir(
      (k) =>
        actual.linea
          ? this.api.editarLinea(ordenId, cuerpo, k)
          : this.api.agregarLinea(ordenId, cuerpo, k),
      (p) => {
        this.linea.set(null);
        this.cambios.set(null);
        this.poner({ ...p });
      },
      (e) => {
        const detalle = e.cuerpo?.['detalle'];
        if (Array.isArray(detalle))
          this.erroresDeLinea.set(
            Object.fromEntries(
              (detalle as { campo: string; mensaje: string }[]).map((d) => [d.campo, d.mensaje]),
            ),
          );
      },
    );
  }

  protected retirar(l: LineaDeOrden): void {
    const ordenId = this.orden().id;
    const version = this.orden().version;
    this.cambios.set(null);
    void this.escribir(
      (k) => this.api.retirarLinea(ordenId, l.id, version, k),
      (p) => this.poner(p),
    );
  }

  protected presentar(): void {
    const p = this.detalle();
    if (!p || p.total === undefined) return;
    const ordenId = this.orden().id;
    const observaciones = this.observaciones().trim();
    const cuerpo = {
      totalEsperado: p.total,
      ...(observaciones ? { observaciones } : {}),
      version: this.orden().version,
    };
    void this.escribir(
      (k) => this.api.enviar(ordenId, p.version, cuerpo, k),
      async (nuevo) => {
        this.cambios.set(null);
        await this.cargar(nuevo.version);
      },
      (e) => this.alDesactualizarse(p, e),
    );
  }

  /** 422 `tal.presupuesto.desactualizado`: se enseña qué cambió y se presenta de nuevo solo si la persona lo pide. */
  private alDesactualizarse(antes: Presupuesto, e: ErrorDeApi): void {
    if (e.codigo !== 'tal.presupuesto.desactualizado') return;
    const nuevo = e.cuerpo?.['calculo'] as Presupuesto | undefined;
    if (!nuevo) return;
    this.cambios.set({
      lineas: nuevo.lineas
        .map((l) => ({
          descripcion: l.descripcion,
          antes: antes.lineas.find((x) => x.id === l.id)?.importe,
          ahora: l.importe,
        }))
        .filter((c) => c.antes !== c.ahora),
      total: { antes: antes.total, ahora: nuevo.total },
    });
    this.detalle.set(nuevo);
  }

  protected descartar(evento: Event): void {
    evento.preventDefault();
    const p = this.detalle();
    const motivo = this.motivo().trim();
    if (!p || !motivo) return;
    const ordenId = this.orden().id;
    const cuerpo = { motivo, version: this.orden().version };
    void this.escribir(
      (k) => this.api.descartar(ordenId, p.version, cuerpo, k),
      async (nuevo) => {
        this.descartando.set(false);
        this.motivo.set('');
        await this.cargar(nuevo.version);
      },
    );
  }

  protected terminarAutorizacion(): void {
    this.autorizando.set(null);
    void this.cargar();
  }

  protected async imprimir(): Promise<void> {
    const p = this.detalle();
    if (!p) return;
    this.errorEnvio.set(null);
    const r = await this.api.imprimir(this.orden().id, p.version);
    if (r.ok) descargarArchivo(r.valor, `presupuesto-${this.orden().folio}-v${p.version}.pdf`);
    else this.errorEnvio.set(r.error.mensaje);
  }
}
