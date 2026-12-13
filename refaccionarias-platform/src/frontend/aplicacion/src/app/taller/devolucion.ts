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
import { esMayor, formatearCantidad, leerDecimal, restar, sumar } from '@nucleo/comun/decimal';
import { InventariosServicio, type Almacen } from '@nucleo/inventarios';
import { Aviso, Boton } from '@ui';
import { EnvioDeOrden, IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { MOTIVOS_DE_DEVOLUCION, fechaHora } from './etiquetas';
import { SurtidoServicio } from './surtido.servicio';
import type { AsignacionDeOrden, EntregaDeRefaccion } from './surtido.tipos';

export const LARGO_DE_NOTA_DE_SURTIDO = 300;

interface Devolvible {
  readonly entrega: EntregaDeRefaccion;
  readonly cantidad: number;
}

/**
 * Devolver una pieza entregada (SPEC-TAL-003 §6.1 puntos 4, 5 y 11): se parte de la entrega; nada viene respondido de
 * antemano, salvo que una pieza dañada siempre es no vendible. No muestra importes.
 */
@Component({
  selector: 'app-taller-devolucion',
  imports: [Aviso, Boton],
  template: `
    <div class="tarjeta" role="group" [attr.aria-label]="'Devolver ' + descripcion()">
      <h3>Devolver: {{ descripcion() }}</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-devolucion>
          {{ e }}
          <button uiBoton type="button" (click)="cargar()">Volver a leer</button>
        </ui-aviso>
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
      @if (cargando()) {
        <p data-cargando-entregas>Cargando las entregas…</p>
      } @else if (!disponibles().length) {
        <p data-sin-entregas>No queda nada por devolver de esta línea.</p>
        <button uiBoton type="button" data-cerrar-devolucion (click)="cerrar.emit()">Cerrar</button>
      } @else {
        <form class="paso" (submit)="enviar($event)">
          <fieldset>
            <legend>Entrega</legend>
            @for (d of disponibles(); track d.entrega.id) {
              <label class="opcion">
                <input
                  type="radio"
                  name="entrega-original"
                  [value]="d.entrega.id"
                  [checked]="entregaId() === d.entrega.id"
                  (change)="elegirEntrega(d)"
                />
                {{ fecha(d.entrega.creadoEn) }} · se pueden devolver {{ numero(d.cantidad) }}
              </label>
            }
          </fieldset>
          <div class="campo-nativo">
            <label for="devolucion-cantidad">Cantidad</label>
            <input
              id="devolucion-cantidad"
              data-cantidad
              inputmode="decimal"
              [value]="cantidad()"
              (input)="cantidad.set($any($event.target).value)"
            />
          </div>
          <div class="campo-nativo">
            <label for="devolucion-motivo">Por qué regresa</label>
            <select id="devolucion-motivo" data-motivo (change)="elegirMotivo($event)">
              <option value="" [selected]="!motivo()">Elija</option>
              @for (m of motivos; track m.valor) {
                <option [value]="m.valor" [selected]="motivo() === m.valor">
                  {{ m.etiqueta }}
                </option>
              }
            </select>
          </div>
          <fieldset>
            <legend>Cómo viene la pieza</legend>
            <label class="opcion">
              <input
                type="radio"
                name="condicion"
                value="vendible"
                [checked]="condicion() === 'vendible'"
                [disabled]="motivo() === 'danada'"
                (change)="condicion.set('vendible')"
              />
              Vendible
            </label>
            <label class="opcion">
              <input
                type="radio"
                name="condicion"
                value="noVendible"
                [checked]="condicion() === 'noVendible'"
                (change)="condicion.set('noVendible')"
              />
              No vendible
            </label>
          </fieldset>
          <fieldset>
            <legend>¿Hace falta otra igual?</legend>
            <label class="opcion">
              <input
                type="radio"
                name="reponer"
                value="si"
                [checked]="reponer() === true"
                [disabled]="soloSinReponer()"
                (change)="reponer.set(true)"
              />
              Sí
            </label>
            <label class="opcion">
              <input
                type="radio"
                name="reponer"
                value="no"
                [checked]="reponer() === false"
                (change)="reponer.set(false)"
              />
              No
            </label>
          </fieldset>
          <div class="campo-nativo">
            <label for="devolucion-tecnico">Quién la devuelve</label>
            <select
              id="devolucion-tecnico"
              data-tecnico
              (change)="tecnicoId.set($any($event.target).value)"
            >
              <option value="" [selected]="!tecnicoId()">Elija</option>
              @for (t of tecnicos(); track t.id) {
                <option [value]="t.id" [selected]="tecnicoId() === t.id">{{ t.nombre }}</option>
              }
            </select>
          </div>
          @if (almacenes(); as listaDeAlmacenes) {
            <div class="campo-nativo">
              <label for="devolucion-almacen">Almacén de piezas no vendibles</label>
              <select
                id="devolucion-almacen"
                data-almacen
                (change)="almacenId.set($any($event.target).value)"
              >
                <option value="">Elija</option>
                @for (a of listaDeAlmacenes; track a.id) {
                  <option [value]="a.id" [selected]="almacenId() === a.id">{{ a.nombre }}</option>
                }
              </select>
            </div>
          }
          <div class="campo-nativo">
            <label for="devolucion-nota"
              >Nota {{ motivo() === 'danada' ? '(obligatoria)' : '(opcional)' }}</label
            >
            <textarea
              id="devolucion-nota"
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
              data-confirmar-devolucion
              [disabled]="envio.bloqueado()"
            >
              Devolver
            </button>
            <button
              uiBoton
              type="button"
              data-cerrar-devolucion
              [disabled]="envio.ocupado()"
              (click)="cerrar.emit()"
            >
              Cancelar
            </button>
          </div>
        </form>
      }
    </div>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Devolucion implements OnInit {
  readonly ordenId = input.required<string>();
  readonly lineaId = input.required<string>();
  readonly descripcion = input.required<string>();
  readonly estadoOrden = input.required<string>();
  readonly hecha = output<number>();
  readonly conflicto = output<void>();
  readonly cerrar = output<void>();

  private readonly api = inject(SurtidoServicio);
  private readonly inventarios = inject(InventariosServicio);
  private readonly idDeCaptura = new IdDeCaptura();
  readonly envio = new EnvioDeOrden();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly motivos = MOTIVOS_DE_DEVOLUCION;
  protected readonly largoNota = LARGO_DE_NOTA_DE_SURTIDO;
  protected readonly fecha = fechaHora;
  protected readonly numero = formatearCantidad;

  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  private readonly entregas = signal<readonly EntregaDeRefaccion[]>([]);
  private readonly asignaciones = signal<readonly AsignacionDeOrden[]>([]);
  protected readonly almacenes = signal<readonly Almacen[] | null>(null);

  protected readonly entregaId = signal('');
  protected readonly cantidad = signal('');
  protected readonly motivo = signal('');
  protected readonly condicion = signal('');
  protected readonly reponer = signal<boolean | null>(null);
  protected readonly tecnicoId = signal('');
  protected readonly almacenId = signal('');
  protected readonly nota = signal('');

  /** En control de calidad solo se devuelve sin reponer (SPEC-TAL-003 §6.1 punto 2). */
  protected readonly soloSinReponer = computed(() => this.estadoOrden() === 'enControlCalidad');

  protected readonly disponibles = computed<readonly Devolvible[]>(() => {
    const todas = this.entregas();
    return todas
      .filter((e) => e.sentido === 'entrega')
      .map((entrega) => ({
        entrega,
        cantidad: restar(
          entrega.cantidad,
          todas
            .filter((d) => d.sentido === 'devolucion' && d.entregaOriginalId === entrega.id)
            .reduce((s, d) => sumar(s, d.cantidad), 0),
        ),
      }))
      .filter((d) => esMayor(d.cantidad, 0));
  });

  protected readonly tecnicos = computed(() => {
    const vistos = new Map<string, string>();
    for (const a of this.asignaciones()) if (!a.hasta) vistos.set(a.tecnico.id, a.tecnico.nombre);
    return [...vistos].map(([id, nombre]) => ({ id, nombre }));
  });

  ngOnInit(): void {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    this.cargando.set(true);
    const [entregas, asignaciones] = await Promise.all([
      this.api.entregas(this.ordenId(), this.lineaId()),
      this.api.asignaciones(this.ordenId()),
    ]);
    this.cargando.set(false);
    if (!entregas.ok) return this.error.set(entregas.error.mensaje);
    if (!asignaciones.ok) return this.error.set(asignaciones.error.mensaje);
    this.entregas.set(entregas.valor.elementos);
    this.asignaciones.set(asignaciones.valor.datos);
    const unica = this.disponibles();
    if (unica.length === 1) this.elegirEntrega(unica[0]);
  }

  protected elegirEntrega(d: Devolvible): void {
    this.entregaId.set(d.entrega.id);
    this.cantidad.set(String(d.cantidad));
    const t = d.entrega.tecnicoId;
    this.tecnicoId.set(this.tecnicos().some((x) => x.id === t) ? t : '');
  }

  protected elegirMotivo(e: Event): void {
    this.motivo.set((e.target as HTMLSelectElement).value);
    if (this.motivo() === 'danada') this.condicion.set('noVendible');
  }

  protected enviar(evento: Event): void {
    evento.preventDefault();
    if (this.envio.ocupado()) return;
    const origen = this.disponibles().find((d) => d.entrega.id === this.entregaId());
    const n = leerDecimal(this.cantidad());
    const nota = this.nota().trim();
    const falta = !origen
      ? 'Elija la entrega.'
      : n === null || n <= 0
        ? 'Escriba una cantidad mayor que cero, con punto decimal.'
        : esMayor(n, origen.cantidad)
          ? `No se devuelve más de ${formatearCantidad(origen.cantidad)}, lo que queda de esa entrega (BR-TAL-009).`
          : !this.motivo()
            ? 'Diga por qué regresa.'
            : !this.condicion()
              ? 'Diga cómo viene la pieza.'
              : this.reponer() === null
                ? 'Responda si hace falta otra igual.'
                : !this.tecnicoId()
                  ? 'Elija quién la devuelve.'
                  : this.motivo() === 'danada' && !nota
                    ? 'Escriba qué pasó con la pieza dañada.'
                    : this.almacenes() && !this.almacenId() && this.condicion() === 'noVendible'
                      ? 'Elija a qué almacén regresa.'
                      : null;
    this.errorCaptura.set(falta);
    if (falta) return;
    const captura = {
      entregaOriginalId: this.entregaId(),
      cantidad: n!,
      motivo: this.motivo(),
      condicion: this.condicion(),
      reponer: this.reponer()!,
      tecnicoId: this.tecnicoId(),
      ...(this.condicion() === 'noVendible' && this.almacenId()
        ? { almacenDestinoId: this.almacenId() }
        : {}),
      ...(nota ? { nota } : {}),
    };
    const cuerpo = { devolucionId: this.idDeCaptura.de(captura), ...captura };
    const ordenId = this.ordenId();
    const lineaId = this.lineaId();
    this.error.set(null);
    void this.envio.enviar(
      (k) => this.api.devolver(ordenId, lineaId, cuerpo, k),
      async (r) => {
        if (r.ok) {
          this.idDeCaptura.olvidar();
          this.hecha.emit(r.valor.version);
          return;
        }
        const codigo = r.error.codigo;
        this.error.set(r.error.mensaje);
        if (codigo === 'tal.entrega_refaccion.ya_registrada') {
          this.idDeCaptura.olvidar();
          this.hecha.emit(0);
        } else if (codigo === 'tal.almacen.no_definido') await this.leerAlmacenes();
        else if (codigo === 'BR-TAL-009' || esConflicto(r.error)) {
          this.conflicto.emit();
          await this.cargar();
          this.error.set(r.error.mensaje);
        }
      },
    );
  }

  private async leerAlmacenes(): Promise<void> {
    const r = await this.inventarios.listarAlmacenes({
      pagina: 1,
      tamano: 200,
      activo: true,
      tipo: 'noVendible',
    });
    if (r.ok) this.almacenes.set(r.valor.datos);
    else this.error.set(r.error.mensaje);
  }
}
