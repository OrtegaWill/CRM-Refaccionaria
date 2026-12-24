import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { esMayor, formatearCantidad, leerDecimal } from '@nucleo/comun/decimal';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { Devolucion, LARGO_DE_NOTA_DE_SURTIDO } from './devolucion';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { fechaHora } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import { SurtidoServicio } from './surtido.servicio';
import type { AsignacionDeOrden, PendienteDeSurtir } from './surtido.tipos';
import { SinConexion } from './sin-conexion';

export const TAMANO_DE_SURTIDO = 25;
export const MILISEGUNDOS_ENTRE_LECTURAS = 30_000;

/** «Reservada», «Parcial» o «Sin existencia», con lo que dice el servidor (SPEC-TAL-003 §6.1 punto 11). */
export function disponibilidadDe(f: PendienteDeSurtir): {
  texto: string;
  tono: 'neutra' | 'advertencia' | 'peligro';
} {
  if (!esMayor(f.porSurtir, 0)) return { texto: 'Reservada', tono: 'neutra' };
  return esMayor(f.reservada, 0)
    ? { texto: 'Parcial', tono: 'advertencia' }
    : { texto: 'Sin existencia', tono: 'peligro' };
}

/**
 * Surtido del taller (SPEC-TAL-003 §6.1 punto 11; OC-24): pendientes de todas las órdenes, entrega al técnico y
 * devolución. No muestra importes. Se vuelve a leer cada 30 segundos.
 */
@Component({
  selector: 'app-taller-surtido',
  imports: [SinConexion, Aviso, Boton, Devolucion, EstadoVacio, Insignia, PiePaginacion],
  template: `
    <section class="pagina" aria-labelledby="titulo-surtido">
      <header class="encabezado">
        <h2 id="titulo-surtido">Surtido del taller</h2>
      </header>
      <app-taller-sin-conexion />
      <div class="rejilla">
        <div class="campo-nativo">
          <label for="buscar-surtido">Buscar por folio, código o descripción</label>
          <input
            id="buscar-surtido"
            data-buscar
            [value]="q()"
            (input)="q.set($any($event.target).value)"
            (keydown.enter)="buscar()"
          />
        </div>
        <label class="opcion">
          <input type="checkbox" data-solicitadas [checked]="solicitadas()" (change)="filtrar()" />
          Solo solicitadas
        </label>
        <div class="campo-nativo">
          <label for="lector-surtido">Leer código de la pieza</label>
          <input
            id="lector-surtido"
            data-lector
            autocomplete="off"
            (keydown.enter)="leerPieza($event)"
          />
        </div>
      </div>
      @if (avisoLector(); as a) {
        <ui-aviso tono="advertencia" data-aviso-lector>{{ a }}</ui-aviso>
      }
      @if (hecho(); as h) {
        <ui-aviso tono="correcto" data-hecho>{{ h }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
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

      @if (seleccionada(); as f) {
        <form class="tarjeta" data-panel-entrega (submit)="entregar($event)">
          <h3>Entregar: {{ f.descripcion }}</h3>
          <p>
            Orden {{ f.folio }} · {{ f.unidad.identificador }} · {{ f.codigo }} · pendiente
            {{ numero(f.pendiente) }} {{ f.unidadMedida }}
          </p>
          <div class="campo-nativo">
            <label for="entrega-cantidad">Cantidad</label>
            <input
              id="entrega-cantidad"
              data-cantidad
              inputmode="decimal"
              [value]="cantidad()"
              (input)="cantidad.set($any($event.target).value)"
            />
          </div>
          <div class="campo-nativo">
            <label for="entrega-tecnico">Técnico que recibe</label>
            <select
              id="entrega-tecnico"
              data-tecnico
              (change)="tecnicoId.set($any($event.target).value)"
            >
              <option value="" [selected]="!tecnicoId()">Elija</option>
              @for (t of tecnicos(); track t.id) {
                <option [value]="t.id" [selected]="tecnicoId() === t.id">{{ t.nombre }}</option>
              }
            </select>
          </div>
          <div class="campo-nativo">
            <label for="entrega-nota">Nota (opcional)</label>
            <textarea
              id="entrega-nota"
              data-nota
              [maxLength]="largoNota"
              [value]="nota()"
              (input)="nota.set($any($event.target).value)"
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
              class="grande"
              data-entregar
              [disabled]="envio.bloqueado()"
            >
              Entregar
            </button>
            <button
              uiBoton
              type="button"
              data-cerrar-entrega
              [disabled]="envio.ocupado()"
              (click)="cerrarPanel()"
            >
              Cancelar
            </button>
          </div>
        </form>
      }
      @if (devolviendo(); as d) {
        <app-taller-devolucion
          [ordenId]="d.ordenId"
          [lineaId]="d.lineaId"
          [descripcion]="d.descripcion"
          [estadoOrden]="d.estadoOrden"
          (hecha)="alDevolver()"
          (conflicto)="cargar()"
          (cerrar)="cerrarDevolucion()"
        />
      }

      @if (filas(); as fs) {
        @if (!fs.length) {
          <ui-estado-vacio
            variante="sin-datos"
            titulo="No hay refacciones pendientes de surtir"
            descripcion="Aparecen aquí cuando el cliente autoriza y falta entregar."
          >
            <button uiBoton accion type="button" data-releer (click)="cargar()">
              Volver a leer
            </button>
          </ui-estado-vacio>
        } @else {
          <ul class="lista tarjetas" aria-label="Pendientes de surtir">
            @for (f of fs; track f.lineaId) {
              <li class="tarjeta" [attr.data-pendiente]="f.lineaId">
                <div class="encabezado">
                  <strong>{{ f.codigo }} · {{ f.descripcion }}</strong>
                  <ui-insignia [tono]="disponibilidad(f).tono" [texto]="disponibilidad(f).texto" />
                </div>
                <p>
                  Orden {{ f.folio }} · {{ f.unidad.identificador }}
                  @if (f.tecnicoResponsable; as t) {
                    · responsable: {{ t.nombre }}
                  }
                </p>
                <p>
                  Autorizada {{ numero(f.autorizada) }} · entregada {{ numero(f.consumida) }} ·
                  pendiente {{ numero(f.pendiente) }} · reservada {{ numero(f.reservada) }}
                  {{ f.unidadMedida }}
                </p>
                @if (f.solicitadaEn) {
                  <p>Solicitada {{ fecha(f.solicitadaEn) }}{{ f.nota ? ' · ' + f.nota : '' }}</p>
                }
                <div class="acciones">
                  <button
                    uiBoton
                    type="button"
                    data-elegir
                    [disabled]="envio.ocupado()"
                    (click)="elegir(f, $any($event.currentTarget))"
                  >
                    Entregar
                  </button>
                  @if (puedeDevolver() && f.consumida > 0) {
                    <button
                      uiBoton
                      type="button"
                      data-devolver
                      [disabled]="envio.ocupado()"
                      (click)="abrirDevolucion(f, $any($event.currentTarget))"
                    >
                      Devolver
                    </button>
                  }
                </div>
              </li>
            }
          </ul>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="tamano"
            [cargando]="cargando()"
            elementos="pendientes"
            (ir)="irA($event)"
          />
        }
      } @else if (!error()) {
        <p data-cargando>Cargando los pendientes…</p>
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Surtido {
  private readonly api = inject(SurtidoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly devolucion = viewChild(Devolucion);
  private readonly idDeCaptura = new IdDeCaptura();

  readonly envio = new EnvioDeOrden();
  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly largoNota = LARGO_DE_NOTA_DE_SURTIDO;
  protected readonly tamano = TAMANO_DE_SURTIDO;
  protected readonly numero = formatearCantidad;
  protected readonly fecha = fechaHora;
  protected readonly disponibilidad = disponibilidadDe;

  protected readonly q = signal('');
  private qAplicada = '';
  protected readonly solicitadas = signal(false);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly filas = signal<readonly PendienteDeSurtir[] | null>(null);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorEnvio = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly avisoLector = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  protected readonly seleccionada = signal<PendienteDeSurtir | null>(null);
  private readonly host = inject(ElementRef);
  private readonly injector = inject(Injector);
  private botonDeOrigen: HTMLElement | null = null;
  protected readonly devolviendo = signal<PendienteDeSurtir | null>(null);
  private readonly asignaciones = signal<readonly AsignacionDeOrden[]>([]);
  protected readonly cantidad = signal('');
  protected readonly tecnicoId = signal('');
  protected readonly nota = signal('');
  private consulta = 0;
  private consultaPanel = 0;

  protected readonly puedeDevolver = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.devolverRefaccion),
  );
  protected readonly tecnicos = computed(() => {
    const vistos = new Map<string, string>();
    for (const a of this.asignaciones()) if (!a.hasta) vistos.set(a.tecnico.id, a.tecnico.nombre);
    return [...vistos].map(([id, nombre]) => ({ id, nombre }));
  });

  constructor() {
    void this.cargar();
    const reloj = setInterval(() => void this.cargar(true), MILISEGUNDOS_ENTRE_LECTURAS);
    inject(DestroyRef).onDestroy(() => clearInterval(reloj));
  }

  /** La guardia de la ruta: salir con un envío sin respuesta pierde su clave. */
  async puedeSalir(): Promise<boolean> {
    if (!this.envio.porConfirmar() && !this.devolucion()?.envio.porConfirmar()) return true;
    return confirmar(this.superposicion, {
      titulo: '¿Salir del surtido?',
      mensaje:
        'Hay un envío sin respuesta: pudo quedar guardado. Si sale, revise la orden antes de repetirlo.',
      textoConfirmar: 'Salir',
      destructiva: true,
    });
  }

  protected async cargar(silenciosa = false): Promise<void> {
    if (silenciosa && (this.envio.ocupado() || this.cargando())) return;
    const mia = ++this.consulta;
    this.cargando.set(true);
    if (!silenciosa) this.error.set(null);
    const r = await this.api.pendientes({
      pagina: this.pagina(),
      tamano: TAMANO_DE_SURTIDO,
      q: this.qAplicada || undefined,
      solicitadas: this.solicitadas() || undefined,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      return;
    }
    this.error.set(null);
    this.filas.set(r.valor.datos);
    this.total.set(r.valor.total);
    const elegida = this.seleccionada();
    if (elegida && !this.envio.ocupado()) {
      const ahora = r.valor.datos.find((f) => f.lineaId === elegida.lineaId);
      if (ahora) this.seleccionada.set(ahora);
      else if (silenciosa) {
        this.seleccionada.set(null);
        this.errorEnvio.set('Esa línea ya no está pendiente de surtir.');
      }
    }
  }

  protected buscar(): void {
    this.qAplicada = this.q().trim();
    this.pagina.set(1);
    void this.cargar();
  }

  protected filtrar(): void {
    this.solicitadas.update((v) => !v);
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(p: number): void {
    this.pagina.set(p);
    void this.cargar();
  }

  protected async elegir(f: PendienteDeSurtir, desde?: HTMLElement): Promise<void> {
    if (this.envio.ocupado()) return;
    const mia = ++this.consultaPanel;
    this.devolviendo.set(null);
    this.seleccionada.set(f);
    this.mostrarPanel('[data-panel-entrega]', desde);
    this.cantidad.set(f.reservada > 0 ? String(f.reservada) : '');
    this.tecnicoId.set('');
    this.nota.set('');
    this.errorCaptura.set(null);
    this.errorEnvio.set(null);
    this.hecho.set(null);
    this.avisoLector.set(null);
    this.asignaciones.set([]);
    const r = await this.api.asignaciones(f.ordenId);
    if (mia !== this.consultaPanel) return;
    if (!r.ok) {
      this.errorEnvio.set(r.error.mensaje);
      return;
    }
    this.asignaciones.set(r.valor.datos);
    const responsable = f.tecnicoResponsable?.id;
    if (!this.tecnicoId() && responsable && this.tecnicos().some((t) => t.id === responsable))
      this.tecnicoId.set(responsable);
  }

  protected cerrarPanel(): void {
    this.consultaPanel++;
    this.seleccionada.set(null);
    this.devolverFoco();
  }

  protected abrirDevolucion(f: PendienteDeSurtir, desde?: HTMLElement): void {
    this.consultaPanel++;
    this.seleccionada.set(null);
    this.devolviendo.set(f);
    this.mostrarPanel('app-taller-devolucion', desde);
  }

  protected cerrarDevolucion(): void {
    this.devolviendo.set(null);
    this.devolverFoco();
  }

  /**
   * IT-872: el panel se dibuja arriba de la lista; si el renglón está abajo, quedaba fuera de la vista. Tras dibujarse se
   * lleva a la vista y el foco entra a su primer campo; al cerrarlo, el foco vuelve al botón del renglón.
   */
  private mostrarPanel(selector: string, desde?: HTMLElement): void {
    this.botonDeOrigen = desde ?? null;
    afterNextRender(
      () => {
        const panel = (this.host.nativeElement as HTMLElement).querySelector<HTMLElement>(selector);
        if (!panel) return;
        panel.scrollIntoView?.({ block: 'nearest' });
        panel.querySelector<HTMLElement>('input, select, textarea')?.focus();
      },
      { injector: this.injector },
    );
  }

  private devolverFoco(): void {
    const b = this.botonDeOrigen;
    this.botonDeOrigen = null;
    if (b?.isConnected) b.focus();
  }

  protected alDevolver(): void {
    this.devolviendo.set(null);
    this.hecho.set('Devolución registrada.');
    void this.cargar();
  }

  /** Leer la pieza elige su línea; con una línea elegida, una pieza de otra avisa y no entrega nada. */
  protected leerPieza(evento: Event): void {
    evento.preventDefault();
    const campo = evento.target as HTMLInputElement;
    const codigo = campo.value.trim().toUpperCase();
    campo.value = '';
    if (!codigo) return;
    const elegida = this.seleccionada();
    const coincide = (f: PendienteDeSurtir) => f.codigo.toUpperCase() === codigo;
    if (elegida) {
      this.avisoLector.set(
        coincide(elegida) ? null : `La pieza ${codigo} es de otra línea. No se entrega.`,
      );
      return;
    }
    const lineas = (this.filas() ?? []).filter(coincide);
    if (lineas.length === 1) void this.elegir(lineas[0]);
    else
      this.avisoLector.set(
        lineas.length
          ? `Hay ${lineas.length} líneas con la pieza ${codigo}: elija una.`
          : `La pieza ${codigo} no está en los pendientes de esta página.`,
      );
  }

  protected entregar(evento: Event): void {
    evento.preventDefault();
    const f = this.seleccionada();
    if (!f || this.envio.ocupado()) return;
    const n = leerDecimal(this.cantidad());
    const nota = this.nota().trim();
    const falta =
      n === null || n <= 0
        ? 'Escriba una cantidad mayor que cero, con punto decimal.'
        : !this.tecnicoId()
          ? 'Elija al técnico que recibe.'
          : null;
    this.errorCaptura.set(falta);
    if (falta) return;
    const captura = {
      lineaId: f.lineaId,
      cantidad: n!,
      tecnicoId: this.tecnicoId(),
      ...(nota ? { nota } : {}),
    };
    const { lineaId, ...datos } = captura;
    const cuerpo = { entregaId: this.idDeCaptura.de(captura), ...datos };
    this.errorEnvio.set(null);
    this.hecho.set(null);
    void this.envio.enviar(
      (k) => this.api.entregar(f.ordenId, lineaId, cuerpo, k),
      async (r) => {
        if (r.ok) {
          this.idDeCaptura.olvidar();
          this.cerrarPanel();
          this.hecho.set(`Entregado: ${formatearCantidad(cuerpo.cantidad)} ${f.unidadMedida}.`);
          await this.cargar();
          return;
        }
        const x = r.error.cuerpo ?? {};
        if (r.error.codigo === 'tal.entrega_refaccion.ya_registrada') {
          const g = x['entrega'] as { cantidad?: number; creadoEn?: string } | undefined;
          this.idDeCaptura.olvidar();
          this.cerrarPanel();
          this.hecho.set(
            'Esa entrega ya estaba registrada' +
              (g?.cantidad === undefined
                ? '.'
                : `: ${formatearCantidad(g.cantidad)} ${f.unidadMedida}, ${fechaHora(g.creadoEn)}.`),
          );
          await this.cargar();
          return;
        }
        const detalle =
          typeof x['pendiente'] === 'number'
            ? ` Pendiente: ${formatearCantidad(x['pendiente'])}.`
            : typeof x['disponible'] === 'number'
              ? ` Disponible: ${formatearCantidad(x['disponible'])}.`
              : '';
        this.errorEnvio.set(r.error.mensaje + detalle);
        if (esConflicto(r.error) || r.error.codigo === 'BR-TAL-008') await this.cargar();
      },
    );
  }
}
