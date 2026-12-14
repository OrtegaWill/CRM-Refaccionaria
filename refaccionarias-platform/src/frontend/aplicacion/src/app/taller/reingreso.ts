import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { esMayor, formatearCantidad, leerDecimal, restar, sumar } from '@nucleo/comun/decimal';
import { InventariosServicio, type Almacen } from '@nucleo/inventarios';
import type { OrdenDetalle } from '@nucleo/taller';
import { Aviso, Boton } from '@ui';
import { LARGO_DE_NOTA_DE_SURTIDO } from './devolucion';
import { IdDeCaptura, MENSAJE_POR_CONFIRMAR, esConflicto } from './envio-tal';
import { EscrituraConIntento } from './escritura-intento';
import { MOTIVOS_DE_DEVOLUCION, fechaHora } from './etiquetas';
import { SurtidoServicio } from './surtido.servicio';
import type { EntregaDeRefaccion, LineaDeOrden } from './surtido.tipos';

export const CODIGO_SIN_DEVOLUCION = 'tal.reingreso.sin_devolucion';
/** El texto de SPEC-TAL-004 §6.1 punto 9; `MENSAJES_SURTIDO` aún no trae este código. */
export const MENSAJE_SIN_DEVOLUCION = 'Primero registra la devolución en ventas.';
export const CODIGO_YA_REGISTRADO = 'tal.entrega_refaccion.ya_registrada';

interface Devolvible {
  readonly entrega: EntregaDeRefaccion;
  readonly cantidad: number;
}

/**
 * Reingreso de una pieza después del cierre (IT-602; SPEC-TAL-004 §6.1 punto 9): la devolución de SPEC-TAL-003 sin
 * reponer, con la orden lista para entrega, entregada o cancelada. El tope (`consumida − cobrada + devuelta` en VEN) lo
 * decide el servidor: si excede, 422 `tal.reingreso.sin_devolucion` con `maximo`. Sin importes.
 */
@Component({
  selector: 'app-taller-reingreso',
  imports: [Aviso, Boton],
  template: `
    <section class="tarjeta" aria-labelledby="titulo-reingreso" data-reingreso>
      <h3 id="titulo-reingreso" tabindex="-1">Reingresar una pieza</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-reingreso>
          {{ e }}
          <button uiBoton type="button" data-volver-a-leer (click)="cargar()">Volver a leer</button>
        </ui-aviso>
      }
      @if (escritura.porConfirmar()) {
        <ui-aviso tono="advertencia" data-por-confirmar>
          {{ mensajePorConfirmar }}
          <button
            uiBoton
            type="button"
            data-repetir-envio
            [disabled]="escritura.sinServidor() || escritura.enviando()"
            (click)="escritura.reintentar()"
          >
            Repetir envío
          </button>
        </ui-aviso>
      }
      @if (hecho(); as h) {
        <div tabindex="-1" data-reingreso-hecho>
          <ui-aviso tono="correcto">{{ h }}</ui-aviso>
        </div>
      }
      @if (cargando()) {
        <p data-cargando>Cargando las refacciones…</p>
      } @else if (!refacciones().length) {
        <p data-sin-refacciones>La orden no tiene refacciones consumidas que puedan reingresar.</p>
      } @else {
        <form class="paso" (submit)="enviar($event)" (keydown.escape)="salir()">
          <div class="campo-nativo">
            <label for="reingreso-linea">Refacción</label>
            <select
              id="reingreso-linea"
              data-linea
              [disabled]="escritura.ocupado()"
              (change)="elegirLinea($any($event.target).value)"
            >
              <option value="" [selected]="!lineaId()">Elija</option>
              @for (l of refacciones(); track l.lineaId) {
                <option [value]="l.lineaId" [selected]="lineaId() === l.lineaId">
                  {{ l.codigo }} · {{ l.descripcion }} (consumida {{ numero(l.consumida) }})
                </option>
              }
            </select>
          </div>
          @if (lineaId()) {
            @if (cargandoEntregas()) {
              <p data-cargando-entregas>Cargando las entregas…</p>
            } @else if (!disponibles().length) {
              <p data-sin-entregas>No queda nada entregado de esta línea por regresar.</p>
            } @else {
              <fieldset [disabled]="escritura.ocupado()">
                <legend>Entrega de la que regresa</legend>
                @for (d of disponibles(); track d.entrega.id) {
                  <label class="opcion">
                    <input
                      type="radio"
                      name="reingreso-entrega"
                      [value]="d.entrega.id"
                      [checked]="entregaId() === d.entrega.id"
                      (change)="elegirEntrega(d)"
                    />
                    {{ fecha(d.entrega.creadoEn) }} · entregadas sin devolver
                    {{ numero(d.cantidad) }}
                  </label>
                }
              </fieldset>
            }
          }
          <div class="campo-nativo">
            <label for="reingreso-cantidad">Cantidad</label>
            <input
              id="reingreso-cantidad"
              data-cantidad
              inputmode="decimal"
              [disabled]="escritura.ocupado()"
              [value]="cantidad()"
              (input)="cantidad.set($any($event.target).value)"
            />
          </div>
          <div class="campo-nativo">
            <label for="reingreso-motivo">Por qué regresa</label>
            <select
              id="reingreso-motivo"
              data-motivo
              [disabled]="escritura.ocupado()"
              (change)="elegirMotivo($any($event.target).value)"
            >
              <option value="" [selected]="!motivo()">Elija</option>
              @for (m of motivos; track m.valor) {
                <option [value]="m.valor" [selected]="motivo() === m.valor">
                  {{ m.etiqueta }}
                </option>
              }
            </select>
          </div>
          <fieldset [disabled]="escritura.ocupado()">
            <legend>Cómo viene la pieza</legend>
            <label class="opcion">
              <input
                type="radio"
                name="reingreso-condicion"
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
                name="reingreso-condicion"
                value="noVendible"
                [checked]="condicion() === 'noVendible'"
                (change)="condicion.set('noVendible')"
              />
              No vendible
            </label>
          </fieldset>
          @if (almacenes(); as lista) {
            <div class="campo-nativo">
              <label for="reingreso-almacen">Almacén de piezas no vendibles</label>
              <select
                id="reingreso-almacen"
                data-almacen
                [disabled]="escritura.ocupado()"
                (change)="almacenId.set($any($event.target).value)"
              >
                <option value="">Elija</option>
                @for (a of lista; track a.id) {
                  <option [value]="a.id" [selected]="almacenId() === a.id">{{ a.nombre }}</option>
                }
              </select>
            </div>
          }
          <div class="campo-nativo">
            <label for="reingreso-nota"
              >Nota {{ motivo() === 'danada' ? '(obligatoria)' : '(opcional)' }}</label
            >
            <textarea
              id="reingreso-nota"
              data-nota
              [maxLength]="largoNota"
              [disabled]="escritura.ocupado()"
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
              data-confirmar-reingreso
              [disabled]="escritura.bloqueado()"
            >
              Reingresar
            </button>
            <button
              uiBoton
              type="button"
              data-cerrar-reingreso
              [disabled]="escritura.ocupado()"
              (click)="salir()"
            >
              Cerrar
            </button>
          </div>
        </form>
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReingresoDePieza implements OnInit {
  readonly orden = input.required<OrdenDetalle>();
  readonly cambiada = output<number | null>();
  readonly cerrar = output<void>();

  private readonly api = inject(SurtidoServicio);
  private readonly inventarios = inject(InventariosServicio);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly idDeCaptura = new IdDeCaptura();
  readonly escritura = new EscrituraConIntento();

  protected readonly mensajePorConfirmar = MENSAJE_POR_CONFIRMAR;
  protected readonly motivos = MOTIVOS_DE_DEVOLUCION;
  protected readonly largoNota = LARGO_DE_NOTA_DE_SURTIDO;
  protected readonly fecha = fechaHora;
  protected readonly numero = formatearCantidad;

  protected readonly cargando = signal(true);
  protected readonly cargandoEntregas = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorCaptura = signal<string | null>(null);
  protected readonly hecho = signal<string | null>(null);
  private readonly lineas = signal<readonly LineaDeOrden[]>([]);
  private readonly entregas = signal<readonly EntregaDeRefaccion[]>([]);
  protected readonly almacenes = signal<readonly Almacen[] | null>(null);

  protected readonly lineaId = signal('');
  protected readonly entregaId = signal('');
  protected readonly cantidad = signal('');
  protected readonly motivo = signal('');
  protected readonly condicion = signal('');
  protected readonly almacenId = signal('');
  protected readonly nota = signal('');

  /** Refacciones con algo consumido: lo único que puede volver. */
  protected readonly refacciones = computed(() =>
    this.lineas().filter((l) => l.tipo === 'refaccion' && esMayor(l.consumida, 0)),
  );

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

  ngOnInit(): void {
    void this.cargar();
    setTimeout(() => this.host.nativeElement.querySelector<HTMLElement>('h3')?.focus());
  }

  async cargar(): Promise<void> {
    this.error.set(null);
    this.cargando.set(true);
    const r = await this.api.lineas(this.orden().id);
    this.cargando.set(false);
    if (!r.ok) return this.error.set(r.error.mensaje);
    this.lineas.set(r.valor.elementos);
    if (this.lineaId() && !this.refacciones().some((l) => l.lineaId === this.lineaId()))
      this.lineaId.set('');
    if (this.lineaId()) await this.leerEntregas();
  }

  protected async elegirLinea(id: string): Promise<void> {
    this.lineaId.set(id);
    this.entregaId.set('');
    this.cantidad.set('');
    this.entregas.set([]);
    if (id) await this.leerEntregas();
  }

  private async leerEntregas(): Promise<void> {
    this.cargandoEntregas.set(true);
    const r = await this.api.entregas(this.orden().id, this.lineaId());
    this.cargandoEntregas.set(false);
    if (!r.ok) return this.error.set(r.error.mensaje);
    this.entregas.set(r.valor.elementos);
    const unica = this.disponibles();
    if (unica.length === 1 && !this.entregaId()) this.elegirEntrega(unica[0]);
  }

  protected elegirEntrega(d: Devolvible): void {
    this.entregaId.set(d.entrega.id);
    if (!this.cantidad()) this.cantidad.set(String(d.cantidad));
  }

  protected elegirMotivo(valor: string): void {
    this.motivo.set(valor);
    if (valor === 'danada') this.condicion.set('noVendible');
  }

  protected salir(): void {
    if (!this.escritura.ocupado()) this.cerrar.emit();
  }

  protected enviar(evento: Event): void {
    evento.preventDefault();
    if (this.escritura.bloqueado()) return;
    const origen = this.disponibles().find((d) => d.entrega.id === this.entregaId());
    const n = leerDecimal(this.cantidad());
    const nota = this.nota().trim();
    const falta = !this.lineaId()
      ? 'Elija la refacción.'
      : !origen
        ? 'Elija la entrega de la que regresa.'
        : n === null || n <= 0
          ? 'Escriba una cantidad mayor que cero, con punto decimal.'
          : esMayor(n, origen.cantidad)
            ? `No regresa más de ${formatearCantidad(origen.cantidad)}, lo entregado sin devolver de esa entrega (BR-TAL-009).`
            : !this.motivo()
              ? 'Diga por qué regresa.'
              : !this.condicion()
                ? 'Diga cómo viene la pieza.'
                : this.motivo() === 'danada' && !nota
                  ? 'Escriba qué pasó con la pieza dañada.'
                  : this.almacenes() && !this.almacenId() && this.condicion() === 'noVendible'
                    ? 'Elija a qué almacén regresa.'
                    : null;
    this.errorCaptura.set(falta);
    if (falta) return;
    const captura = {
      lineaId: this.lineaId(),
      entregaOriginalId: this.entregaId(),
      cantidad: n!,
      condicion: this.condicion(),
      motivo: this.motivo(),
      ...(nota ? { nota } : {}),
      ...(this.condicion() === 'noVendible' && this.almacenId()
        ? { almacenDestinoId: this.almacenId() }
        : {}),
      version: this.orden().version,
    };
    const cuerpo = { reingresoId: this.idDeCaptura.de(captura), ...captura };
    const ordenId = this.orden().id;
    this.error.set(null);
    this.hecho.set(null);
    void this.escritura.enviar(
      cuerpo,
      (k) => this.api.reingresar(ordenId, cuerpo, k),
      async (r) => {
        if (r.ok) return this.terminar(r.valor.version, r.valor.cantidad);
        const e = r.error;
        if (e.codigo === CODIGO_YA_REGISTRADO) return this.terminar(null, cuerpo.cantidad);
        const maximo = e.cuerpo?.['maximo'];
        this.error.set(
          e.codigo !== CODIGO_SIN_DEVOLUCION
            ? e.mensaje
            : typeof maximo === 'number'
              ? `${MENSAJE_SIN_DEVOLUCION} Lo más que puede reingresar ahora: ${formatearCantidad(maximo)}.`
              : MENSAJE_SIN_DEVOLUCION,
        );
        if (e.codigo === 'tal.almacen.no_definido') await this.leerAlmacenes();
        else if (esConflicto(e) || e.codigo === 'BR-TAL-009') {
          this.cambiada.emit(null);
          await this.cargar();
        }
      },
    );
  }

  private async terminar(version: number | null, cantidad: number): Promise<void> {
    this.idDeCaptura.olvidar();
    this.hecho.set(`Reingreso registrado: ${formatearCantidad(cantidad)}.`);
    this.entregaId.set('');
    this.cantidad.set('');
    this.nota.set('');
    this.cambiada.emit(version);
    await this.cargar();
    setTimeout(() =>
      this.host.nativeElement.querySelector<HTMLElement>('[data-reingreso-hecho]')?.focus(),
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
