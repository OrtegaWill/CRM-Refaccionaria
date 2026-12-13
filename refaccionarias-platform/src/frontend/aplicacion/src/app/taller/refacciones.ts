import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { CatalogoServicio, type Concepto } from '@nucleo/catalogo';
import { esMayor, formatearCantidad, leerDecimal, restar, sumar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { formatearImporte } from '@nucleo/comun/importe';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton, EstadoVacio, Insignia } from '@ui';
import { Devolucion } from './devolucion';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { estadoLegible, fechaHora } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { PresupuestoServicio } from './presupuesto.servicio';
import { leerRefacciones, type RefaccionDeOrden } from './refacciones-lectura';
import { SurtidoServicio } from './surtido.servicio';
import type { EntregaDeRefaccion } from './surtido.tipos';

/** Estados de la orden en que se surte (SPEC-TAL-003 §6.1 punto 2); en control de calidad solo se devuelve. */
const SURTEN = new Set(['autorizada', 'enProceso', 'enEsperaRefaccion']);

type Formulario =
  | { readonly tipo: 'ajustar'; readonly linea: RefaccionDeOrden }
  | { readonly tipo: 'sustituir'; readonly linea: RefaccionDeOrden };

/**
 * Refacciones de la orden (SPEC-TAL-003 §6.1 punto 11; OC-24): por línea, presupuestada, autorizada, entregada,
 * devuelta y pendiente. Solo cantidades; los importes de una sustitución solo con `tal.importe.consultar`. En teléfono
 * es de lectura.
 */
@Component({
  selector: 'app-taller-refacciones',
  imports: [Aviso, Boton, Devolucion, EstadoVacio, Insignia],
  template: `
    <div class="paso" data-refacciones>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-refacciones>
          {{ e }}
          <button uiBoton type="button" data-releer (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (errorEnvio(); as e) {
        <ui-aviso tono="peligro" data-error-envio>{{ e }}</ui-aviso>
      }
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button uiBoton type="button" data-repetir-envio (click)="envio.reintentar()">
            Repetir envío
          </button>
        </ui-aviso>
      }

      @if (sinFuente()) {
        <ui-aviso tono="informacion" data-sin-fuente>
          Su usuario no puede ver las líneas de esta orden. Pida a quien surte o al asesor.
        </ui-aviso>
      } @else if (lineas(); as ls) {
        @if (!ls.length) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="Sin refacciones autorizadas"
            descripcion="Aparecen aquí cuando el cliente autoriza un presupuesto."
          >
            <button uiBoton accion type="button" data-releer (click)="cargar()">
              Volver a leer
            </button>
          </ui-estado-vacio>
        } @else {
          @if (puedeSolicitar()) {
            <div class="acciones solo-escritorio">
              <button
                uiBoton
                type="button"
                data-solicitar-todo
                [disabled]="envio.ocupado() || !conPendiente().length"
                (click)="solicitar(conPendiente())"
              >
                Solicitar todo lo pendiente
              </button>
              <button
                uiBoton
                type="button"
                data-completar
                [disabled]="envio.ocupado()"
                (click)="completarReservas()"
              >
                Completar reservas
              </button>
            </div>
          }
          <ul class="lista tarjetas" aria-label="Refacciones de la orden">
            @for (l of ls; track l.lineaId) {
              <li class="tarjeta" [attr.data-refaccion]="l.lineaId">
                <div class="encabezado">
                  <strong>{{ l.codigo }} · {{ l.descripcion }}</strong>
                  <ui-insignia tono="neutra" [texto]="estado(l.estado)" />
                </div>
                <p data-cantidades>
                  @if (l.presupuestada !== null) {
                    Presupuestada {{ numero(l.presupuestada) }} ·
                  }
                  autorizada {{ numero(l.autorizada) }} · entregada {{ numero(l.consumida) }} ·
                  pendiente {{ numero(pendiente(l)) }} {{ l.unidad }}
                  @if (l.noRequerida > 0) {
                    · no requerida {{ numero(l.noRequerida) }}
                  }
                  @if (l.porSurtir > 0) {
                    · faltan {{ numero(l.porSurtir) }} por apartar
                  }
                  @if (l.cobrada > 0) {
                    · cobrada {{ numero(l.cobrada) }}
                  }
                </p>
                @if (historial()[l.lineaId]; as h) {
                  <ul class="lista" data-historial>
                    @for (e of h; track e.id) {
                      <li>
                        {{ e.sentido === 'entrega' ? 'Entregada' : 'Devuelta' }}
                        {{ numero(e.cantidad) }} · {{ fecha(e.creadoEn) }}
                      </li>
                    } @empty {
                      <li>Todavía no se ha entregado nada.</li>
                    }
                  </ul>
                  <p data-devuelta>Devuelta en total: {{ numero(devuelta(h)) }}</p>
                }
                <div class="acciones">
                  <button uiBoton type="button" data-ver-entregas (click)="verEntregas(l)">
                    Ver entregas
                  </button>
                  @if (l.estado !== 'cancelada' || l.consumida > 0) {
                    <span class="acciones solo-escritorio">
                      @if (puedeSolicitar() && pendiente(l) > 0) {
                        <button
                          uiBoton
                          type="button"
                          data-solicitar
                          [disabled]="envio.ocupado()"
                          (click)="solicitar([l])"
                        >
                          Solicitar
                        </button>
                      }
                      @if (puedeElaborar()) {
                        <button
                          uiBoton
                          type="button"
                          data-ajustar
                          [disabled]="envio.ocupado()"
                          (click)="abrirAjuste(l)"
                        >
                          Ajustar lo requerido
                        </button>
                        @if (pendiente(l) > 0) {
                          <button
                            uiBoton
                            type="button"
                            data-sustituir
                            [disabled]="envio.ocupado()"
                            (click)="abrirSustitucion(l)"
                          >
                            Sustituir
                          </button>
                        }
                      }
                      @if (puedeDevolver() && l.consumida > 0) {
                        <button
                          uiBoton
                          type="button"
                          data-devolver
                          [disabled]="envio.ocupado()"
                          (click)="abrirDevolucion(l)"
                        >
                          Devolver
                        </button>
                      }
                    </span>
                  }
                </div>
              </li>
            }
          </ul>
        }
      } @else if (!error()) {
        <p data-cargando>Cargando las refacciones…</p>
      }

      @if (devolviendo(); as l) {
        <app-taller-devolucion
          class="solo-escritorio"
          [ordenId]="orden().id"
          [lineaId]="l.lineaId"
          [descripcion]="l.descripcion"
          [estadoOrden]="orden().estado"
          (hecha)="alDevolver($event)"
          (conflicto)="alConflicto()"
          (cerrar)="devolviendo.set(null)"
        />
      }

      @if (formulario(); as f) {
        @if (f.tipo === 'ajustar') {
          <form
            class="tarjeta solo-escritorio"
            data-formulario-ajuste
            (submit)="ajustar($event, f)"
          >
            <h3>Ajustar lo requerido: {{ f.linea.descripcion }}</h3>
            <p>
              Escriba cuánto de lo autorizado ya no hace falta (entre 0 y
              {{ numero(maximoNoRequerido(f.linea)) }}).
            </p>
            <div class="campo-nativo">
              <label for="ajuste-cantidad">No requerida</label>
              <input
                id="ajuste-cantidad"
                data-cantidad
                inputmode="decimal"
                [value]="cantidad()"
                (input)="cantidad.set($any($event.target).value)"
              />
            </div>
            <div class="campo-nativo">
              <label for="ajuste-motivo">Motivo</label>
              <textarea
                id="ajuste-motivo"
                data-motivo
                maxlength="300"
                [value]="motivo()"
                (input)="motivo.set($any($event.target).value)"
              ></textarea>
            </div>
            @if (errorCaptura(); as e) {
              <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
            }
            <div class="acciones">
              <button
                uiBoton
                type="submit"
                variante="primario"
                data-confirmar-ajuste
                [disabled]="envio.ocupado()"
              >
                Ajustar
              </button>
              <button uiBoton type="button" data-cerrar-formulario (click)="formulario.set(null)">
                Cancelar
              </button>
            </div>
          </form>
        } @else {
          <form
            class="tarjeta solo-escritorio"
            data-formulario-sustitucion
            (submit)="sustituir($event, f)"
          >
            <h3>Sustituir: {{ f.linea.descripcion }}</h3>
            <div class="campo-nativo">
              <label for="sustituto-buscar">Buscar la pieza nueva</label>
              <input
                id="sustituto-buscar"
                data-buscar-concepto
                [value]="busqueda()"
                (input)="busqueda.set($any($event.target).value)"
                (keydown.enter)="buscar($event)"
              />
            </div>
            <button uiBoton type="button" data-buscar-boton (click)="buscar()">Buscar</button>
            @if (resultados(); as rs) {
              <ul class="lista">
                @for (c of rs; track c.id) {
                  <li>
                    <button uiBoton type="button" [attr.data-resultado]="c.id" (click)="elegir(c)">
                      {{ c.codigo }} · {{ c.nombre }}
                    </button>
                  </li>
                } @empty {
                  <li>Sin resultados.</li>
                }
              </ul>
            }
            @if (concepto(); as c) {
              <p data-elegido>Pieza nueva: {{ c.codigo }} · {{ c.nombre }}</p>
            }
            <div class="campo-nativo">
              <label for="sustituto-cantidad">Cantidad</label>
              <input
                id="sustituto-cantidad"
                data-cantidad
                inputmode="decimal"
                [value]="cantidad()"
                (input)="cantidad.set($any($event.target).value)"
              />
            </div>
            <div class="campo-nativo">
              <label for="sustituto-motivo">Motivo</label>
              <textarea
                id="sustituto-motivo"
                data-motivo
                maxlength="300"
                [value]="motivo()"
                (input)="motivo.set($any($event.target).value)"
              ></textarea>
            </div>
            @if (errorCaptura(); as e) {
              <p class="error-campo" role="alert" data-error-captura>{{ e }}</p>
            }
            <div class="acciones">
              <button
                uiBoton
                type="submit"
                variante="primario"
                data-confirmar-sustitucion
                [disabled]="envio.ocupado()"
              >
                Sustituir
              </button>
              <button uiBoton type="button" data-cerrar-formulario (click)="formulario.set(null)">
                Cancelar
              </button>
            </div>
          </form>
        }
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RefaccionesDeOrden implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();

  private readonly api = inject(SurtidoServicio);
  private readonly presupuestos = inject(PresupuestoServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly devolucion = viewChild(Devolucion);
  private readonly idDeCaptura = new IdDeCaptura();
  private idDeLineaNueva = '';

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly estado = estadoLegible;
  protected readonly numero = formatearCantidad;
  protected readonly fecha = fechaHora;

  protected readonly lineas = signal<readonly RefaccionDeOrden[] | null>(null);
  protected readonly sinFuente = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  protected readonly historial = signal<Readonly<Record<string, readonly EntregaDeRefaccion[]>>>(
    {},
  );
  protected readonly devolviendo = signal<RefaccionDeOrden | null>(null);
  protected readonly formulario = signal<Formulario | null>(null);
  protected readonly cantidad = signal('');
  protected readonly motivo = signal('');
  protected readonly busqueda = signal('');
  protected readonly resultados = signal<readonly Concepto[] | null>(null);
  protected readonly concepto = signal<Concepto | null>(null);
  private consulta = 0;
  private consultaConceptos = 0;

  private puede(permiso: string): boolean {
    return tienePermiso(this.sesion.permisos(), permiso);
  }
  private readonly surtible = computed(() => SURTEN.has(this.orden().estado));
  protected readonly puedeSolicitar = computed(
    () => this.surtible() && this.puede(PERMISOS_TAL.solicitarRefaccion),
  );
  protected readonly puedeElaborar = computed(
    () => this.surtible() && this.puede(PERMISOS_TAL.presupuestar),
  );
  protected readonly puedeDevolver = computed(
    () =>
      (this.surtible() || this.orden().estado === 'enControlCalidad') &&
      this.puede(PERMISOS_TAL.devolverRefaccion),
  );
  protected readonly conPendiente = computed(() =>
    (this.lineas() ?? []).filter((l) => l.estado === 'autorizada' && this.pendiente(l) > 0),
  );

  porConfirmar(): boolean {
    return this.envio.porConfirmar() || (this.devolucion()?.envio.porConfirmar() ?? false);
  }

  ngOnInit(): void {
    void this.cargar();
  }

  async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.error.set(null);
    const r = await leerRefacciones(this.presupuestos, this.api, this.orden().id, {
      importes: this.puede(PERMISOS_TAL.importes),
      entregar: this.puede(PERMISOS_TAL.entregarRefaccion),
    });
    if (mia !== this.consulta) return;
    if (r.tipo === 'sin-fuente') this.sinFuente.set(true);
    else if (r.tipo === 'error') this.error.set(r.mensaje);
    else {
      this.lineas.set(r.lineas);
      this.historial.set({});
    }
  }

  protected pendiente(l: RefaccionDeOrden): number {
    const p = restar(restar(l.autorizada, l.consumida), l.noRequerida);
    return esMayor(p, 0) ? p : 0;
  }

  protected maximoNoRequerido(l: RefaccionDeOrden): number {
    return restar(l.autorizada, l.consumida);
  }

  protected devuelta(h: readonly EntregaDeRefaccion[]): number {
    return h.filter((e) => e.sentido === 'devolucion').reduce((s, e) => sumar(s, e.cantidad), 0);
  }

  protected async verEntregas(l: RefaccionDeOrden): Promise<void> {
    const r = await this.api.entregas(this.orden().id, l.lineaId);
    if (r.ok) this.historial.update((h) => ({ ...h, [l.lineaId]: r.valor.elementos }));
    else this.error.set(r.error.mensaje);
  }

  protected abrirDevolucion(l: RefaccionDeOrden): void {
    this.formulario.set(null);
    this.devolviendo.set(l);
    this.limpiarAvisos();
  }

  protected abrirAjuste(l: RefaccionDeOrden): void {
    this.devolviendo.set(null);
    this.limpiarAvisos();
    this.cantidad.set(String(l.noRequerida));
    this.motivo.set('');
    this.formulario.set({ tipo: 'ajustar', linea: l });
  }

  protected abrirSustitucion(l: RefaccionDeOrden): void {
    this.devolviendo.set(null);
    this.limpiarAvisos();
    this.cantidad.set(String(this.pendiente(l)));
    this.motivo.set('');
    this.busqueda.set('');
    this.resultados.set(null);
    this.concepto.set(null);
    this.idDeLineaNueva = uuidV7();
    this.formulario.set({ tipo: 'sustituir', linea: l });
  }

  private limpiarAvisos(): void {
    this.hecho.set(null);
    this.errorEnvio.set(null);
    this.errorCaptura.set(null);
  }

  protected alDevolver(version: number): void {
    this.devolviendo.set(null);
    this.hecho.set('Devolución registrada.');
    this.cambiada.emit(version || null);
    void this.cargar();
  }

  protected alConflicto(): void {
    this.cambiada.emit(null);
    void this.cargar();
  }

  private async escribir<T extends { version: number }>(
    llamada: (clave: string) => Promise<ResultadoApi<T>>,
    alGuardar: (v: T) => void,
  ): Promise<void> {
    if (this.envio.ocupado()) return;
    this.limpiarAvisos();
    await this.envio.enviar(llamada, async (r) => {
      if (r.ok) {
        this.cambiada.emit(r.valor.version);
        alGuardar(r.valor);
        await this.cargar();
        return;
      }
      const x = r.error.cuerpo ?? {};
      const detalle =
        typeof x['maximo'] === 'number'
          ? ` Máximo: ${formatearCantidad(x['maximo'])}.`
          : typeof x['pendiente'] === 'number'
            ? ` Pendiente: ${formatearCantidad(x['pendiente'])}.`
            : '';
      this.errorEnvio.set(r.error.mensaje + detalle);
      if (esConflicto(r.error)) {
        this.formulario.set(null);
        this.cambiada.emit(null);
        await this.cargar();
      }
    });
  }

  protected solicitar(lineas: readonly RefaccionDeOrden[]): void {
    const ordenId = this.orden().id;
    const ids = lineas.map((l) => l.lineaId);
    void this.escribir(
      (k) => this.api.solicitar(ordenId, ids, k),
      () => this.hecho.set('Surtido solicitado al almacén.'),
    );
  }

  protected completarReservas(): void {
    const ordenId = this.orden().id;
    void this.escribir(
      (k) => this.api.completarReservas(ordenId, k),
      () => this.hecho.set('Se apartó lo que había disponible.'),
    );
  }

  protected ajustar(evento: Event, f: Formulario): void {
    evento.preventDefault();
    const n = leerDecimal(this.cantidad());
    const motivo = this.motivo().trim();
    const falta =
      n === null
        ? 'Escriba la cantidad con punto decimal.'
        : esMayor(n, this.maximoNoRequerido(f.linea))
          ? `No pasa de ${formatearCantidad(this.maximoNoRequerido(f.linea))}.`
          : !motivo
            ? 'Escriba el motivo.'
            : null;
    this.errorCaptura.set(falta);
    if (falta) return;
    const ordenId = this.orden().id;
    const cuerpo = { cantidadNoRequerida: n!, motivo, version: this.orden().version };
    void this.escribir(
      (k) => this.api.ajustarRequerido(ordenId, f.linea.lineaId, cuerpo, k),
      () => {
        this.formulario.set(null);
        this.hecho.set('Lo requerido quedó ajustado.');
      },
    );
  }

  protected async buscar(e?: Event): Promise<void> {
    e?.preventDefault();
    const q = this.busqueda().trim();
    if (!q) return;
    const mia = ++this.consultaConceptos;
    const r = await this.catalogo.listarConceptos({
      pagina: 1,
      tamano: 20,
      q,
      tipo: 'producto',
      estado: 'activo',
    });
    if (mia !== this.consultaConceptos) return;
    if (r.ok) this.resultados.set(r.valor.datos);
    else this.errorCaptura.set(r.error.mensaje);
  }

  protected elegir(c: Concepto): void {
    this.concepto.set(c);
    this.resultados.set(null);
  }

  protected sustituir(evento: Event, f: Formulario): void {
    evento.preventDefault();
    const c = this.concepto();
    const n = leerDecimal(this.cantidad());
    const motivo = this.motivo().trim();
    const pendiente = this.pendiente(f.linea);
    const falta = !c
      ? 'Elija la pieza nueva.'
      : n === null || n <= 0
        ? 'Escriba una cantidad mayor que cero, con punto decimal.'
        : esMayor(n, pendiente)
          ? `No pasa de lo pendiente: ${formatearCantidad(pendiente)}.`
          : !motivo
            ? 'Escriba el motivo.'
            : null;
    this.errorCaptura.set(falta);
    if (falta) return;
    const captura = {
      lineaId: f.linea.lineaId,
      lineaNuevaId: this.idDeLineaNueva,
      conceptoId: c!.id,
      cantidad: n!,
      motivo,
    };
    const { lineaId, ...datos } = captura;
    const cuerpo = {
      sustitucionId: this.idDeCaptura.de(captura),
      ...datos,
      version: this.orden().version,
    };
    const ordenId = this.orden().id;
    void this.escribir(
      (k) => this.api.sustituir(ordenId, lineaId, cuerpo, k),
      (r) => {
        this.idDeCaptura.olvidar();
        this.formulario.set(null);
        const precio =
          this.puede(PERMISOS_TAL.importes) && r.lineaNueva.importe != null
            ? ` Importe: ${formatearImporte(r.lineaNueva.importe)}.`
            : '';
        this.hecho.set(
          (r.heredaAutorizacion
            ? 'Pieza sustituida: la nueva quedó autorizada.'
            : 'La pieza nueva quedó propuesta en el presupuesto complementario; falta que el cliente autorice.') +
            precio,
        );
      },
    );
  }
}
