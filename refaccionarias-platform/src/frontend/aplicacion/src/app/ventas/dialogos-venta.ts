import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { MENSAJE_COMA, leerPorcentaje, leerPrecio } from '@nucleo/comun/importe';
import { PosServicio } from '@nucleo/pos';
import type { ErrorDeApi, VentaEnEspera } from '@nucleo/pos';
import { TercerosServicio } from '@nucleo/terceros';
import type { Tercero } from '@nucleo/terceros';
import type { DecisionDeFaltante, LineaConFaltante } from '@nucleo/ventas';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, EstadoVacio, RefSuperposicion } from '@ui';
import { Busqueda, Segmentado } from '@ui/pesados';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { mostrarFecha } from '../ter-cat/comun';
import type { ClienteElegido } from './carrito';

// ---------------------------------------------------------------------------------------------------------------------
// Cliente (F3)
// ---------------------------------------------------------------------------------------------------------------------

/** `cliente: null` es «público en general»: la venta no lleva `clienteId` (BR-TER-005). */
export interface ResultadoDeCliente {
  readonly cliente: ClienteElegido | null;
}

@Component({
  selector: 'app-dialogo-cliente',
  imports: [Aviso, Boton, Busqueda, EstadoVacio],
  template: `
    <div class="formulario">
      <ui-busqueda
        etiqueta="Buscar cliente"
        marcador="Nombre, teléfono o identificador"
        [(valor)]="texto"
        [retardo]="250"
        (buscar)="buscar($event)"
        (accion)="elegirPrimero()"
      />
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-clientes>{{ e.mensaje }}</ui-aviso>
      } @else if (resultados().length > 0) {
        <ul class="resultados" data-clientes>
          @for (c of resultados(); track c.id) {
            <li>
              <span
                >{{ c.nombre }}
                @if (c.bloqueadoVentas) {
                  · bloqueado para ventas
                }
              </span>
              <button
                uiBoton
                type="button"
                [disabled]="c.bloqueadoVentas"
                [attr.aria-label]="'Elegir a ' + c.nombre"
                (click)="elegir(c)"
              >
                Elegir
              </button>
            </li>
          }
        </ul>
      } @else if (buscado()) {
        <ui-estado-vacio variante="sin-resultados" titulo="No hay clientes con ese dato">
          <button
            uiBoton
            accion
            type="button"
            (click)="texto.set(''); resultados.set([]); buscado.set(false)"
          >
            Buscar de nuevo
          </button>
        </ui-estado-vacio>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">Cancelar</button>
        <button uiBoton type="button" data-publico (click)="ref.cerrar({ cliente: null })">
          Público en general
        </button>
      </div>
    </div>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDeCliente {
  protected readonly ref = inject<RefSuperposicion<ResultadoDeCliente>>(RefSuperposicion);
  private readonly api = inject(TercerosServicio);
  protected readonly texto = signal('');
  protected readonly resultados = signal<readonly Tercero[]>([]);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly buscado = signal(false);
  private numero = 0;

  /** Devuelve lo que pintó, o `null` si no pintó resultados (sin texto, falla o respuesta atrasada). */
  protected async buscar(q: string): Promise<readonly Tercero[] | null> {
    const mio = ++this.numero;
    if (!q.trim()) {
      this.resultados.set([]);
      this.buscado.set(false);
      return null;
    }
    const r = await this.api.listarTerceros({
      pagina: 1,
      tamano: 10,
      q,
      rol: 'cliente',
      estado: 'activo',
    });
    if (mio !== this.numero) return null;
    this.buscado.set(true);
    if (r.ok) {
      this.error.set(null);
      this.resultados.set(r.valor.datos);
      return r.valor.datos;
    }
    this.resultados.set([]);
    this.error.set(r.error);
    return null;
  }

  protected async elegirPrimero(): Promise<void> {
    const q = this.texto();
    const datos = await this.buscar(q);
    // Si mientras tanto se siguió escribiendo, Enter ya no habla de lo que está en el campo.
    if (this.texto() !== q) return;
    const primero = datos?.find((c) => !c.bloqueadoVentas);
    if (primero) this.elegir(primero);
  }

  protected elegir(c: Tercero): void {
    this.ref.cerrar({ cliente: { id: c.id, nombre: c.nombre } });
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Precio o descuento a mano
// ---------------------------------------------------------------------------------------------------------------------

export interface DatosDeAjuste {
  readonly nombre: string;
  readonly puedeDescuento: boolean;
  readonly puedePrecio: boolean;
  readonly precioManual?: number;
  readonly descuentoManual?: number;
}

/** Vacío es «quitar el ajuste»: la línea vuelve al precio de lista. */
export interface ResultadoDeAjuste {
  readonly precioManual?: number;
  readonly descuentoManual?: number;
}

type TipoDeAjuste = 'descuento' | 'precio' | 'ninguno';

/**
 * Descuento o precio a mano de una línea (BR-VEN-004: nunca los dos; BR-VEN-005 y 006). Pide autorización el servidor si
 * pasa del límite del rol, y mientras no haya límite definido, siempre (DEC-131: un límite sin definir vale 0).
 */
@Component({
  selector: 'app-dialogo-ajuste',
  imports: [Aviso, Boton, Campo, Segmentado],
  template: `
    <form class="formulario" novalidate (submit)="aplicar($event)">
      <p class="texto">{{ datos.nombre }}</p>
      <ui-segmentado
        etiqueta="Qué ajustar"
        [opciones]="opciones"
        [valor]="tipo()"
        (valorChange)="cambiarTipo($event)"
      />
      @if (tipo() === 'descuento') {
        <ui-campo etiqueta="Descuento (%)" [(valor)]="texto" [error]="error()" />
      } @else if (tipo() === 'precio') {
        <ui-campo etiqueta="Precio unitario" [(valor)]="texto" [error]="error()" />
      }
      <ui-aviso tono="informacion">
        Un descuento o un precio a mano pide la autorización de otra persona. Un precio a mano no
        recibe además el descuento del cliente.
      </ui-aviso>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" data-aplicar-ajuste>Aplicar</button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDeAjuste {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeAjuste;
  protected readonly ref = inject<RefSuperposicion<ResultadoDeAjuste>>(RefSuperposicion);
  protected readonly opciones = [
    ...(this.datos.puedeDescuento
      ? [{ valor: 'descuento' as TipoDeAjuste, etiqueta: 'Descuento' }]
      : []),
    ...(this.datos.puedePrecio ? [{ valor: 'precio' as TipoDeAjuste, etiqueta: 'Precio' }] : []),
    { valor: 'ninguno' as TipoDeAjuste, etiqueta: 'Quitar ajuste' },
  ];
  protected readonly tipo = signal<TipoDeAjuste>(
    this.datos.precioManual !== undefined && this.datos.puedePrecio
      ? 'precio'
      : this.datos.puedeDescuento
        ? 'descuento'
        : 'precio',
  );
  protected readonly texto = signal(
    this.datos.precioManual !== undefined
      ? String(this.datos.precioManual)
      : this.datos.descuentoManual !== undefined
        ? String(this.datos.descuentoManual)
        : '',
  );
  protected readonly error = signal<string | null>(null);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);
  /** Lo que traía al abrir: solo un cambio respecto de esto es un ajuste a medias. */
  private readonly tipoInicial = this.tipo();
  private readonly textoInicial = this.texto().trim();

  constructor() {
    // IT-1057: un ajuste escrito y no aplicado no se pierde sin preguntar (como la cancelación y el retiro).
    guardarCierreDelPanel(
      this.ref,
      () => this.tipo() !== this.tipoInicial || this.texto().trim() !== this.textoInicial,
    );
    // IT-515 (DEC-262, cambio 4): al abrir, el cursor queda en el campo, con lo que traía seleccionado.
    this.enfocarCampo();
  }

  private enfocarCampo(): void {
    afterNextRender(
      () => {
        const campo = this.host.nativeElement.querySelector<HTMLInputElement>('ui-campo input');
        campo?.focus();
        campo?.select();
      },
      { injector: this.inyector },
    );
  }

  protected cambiarTipo(t: TipoDeAjuste | null): void {
    if (!t) return;
    this.tipo.set(t);
    this.texto.set('');
    this.error.set(null);
  }

  protected aplicar(e: Event): void {
    e.preventDefault();
    if (this.tipo() === 'ninguno') {
      this.ref.cerrar({});
      return;
    }
    const t = this.texto();
    if (this.tipo() === 'descuento') {
      const n = leerPorcentaje(t);
      if (n === null) {
        this.error.set(
          t.includes(',')
            ? MENSAJE_COMA
            : 'Escriba un porcentaje mayor que 0 y hasta 100, con punto decimal.',
        );
        return;
      }
      this.ref.cerrar({ descuentoManual: n });
    } else {
      const n = leerPrecio(t);
      if (n === null) {
        this.error.set(
          t.includes(',') ? MENSAJE_COMA : 'Escriba un precio mayor que 0, con punto decimal.',
        );
        return;
      }
      this.ref.cerrar({ precioManual: n });
    }
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Faltantes (BR-VEN-003)
// ---------------------------------------------------------------------------------------------------------------------

export interface LineaDeFaltante extends LineaConFaltante {
  readonly nombre: string;
}
export interface DatosDeFaltantes {
  readonly lineas: readonly LineaDeFaltante[];
  /** `negativoPermitido` del 422 `BR-VEN-003`. Ausente vale apagado: la opción no se ofrece (AC-INV-06). */
  readonly negativoPermitido?: boolean;
}
export type DecisionesDeFaltante = Readonly<Record<string, DecisionDeFaltante>>;

/**
 * Ninguna venta cobra líneas con faltante sin decidir (BR-VEN-003). Vender sin existencia pide autorización y solo se ofrece
 * si el servidor dice que la sucursal lo permite (BR-INV-006, AC-INV-06).
 */
@Component({
  selector: 'app-dialogo-faltantes',
  imports: [Boton],
  template: `
    <form class="formulario" novalidate (submit)="aplicar($event)">
      <p class="texto">No hay existencia suficiente. Decida qué hacer con cada producto.</p>
      @for (l of datos.lineas; track l.lineaId) {
        <fieldset class="renglones" [attr.data-faltante]="l.lineaId">
          <legend>
            {{ l.nombre }}: pides {{ cantidad(l.solicitada) }}, hay {{ cantidad(l.disponible) }}
          </legend>
          @for (o of opciones; track o.valor) {
            <label class="casilla-fila">
              <input
                type="radio"
                [name]="'faltante-' + l.lineaId"
                [value]="o.valor"
                [checked]="elegidas()[l.lineaId] === o.valor"
                (change)="elegir(l.lineaId, o.valor)"
              />
              {{ o.etiqueta }}
            </label>
          }
        </fieldset>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-aplicar-faltantes
          [disabled]="!completo()"
        >
          Aplicar
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDeFaltantes {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFaltantes;
  protected readonly ref = inject<RefSuperposicion<DecisionesDeFaltante>>(RefSuperposicion);
  protected readonly cantidad = formatearCantidad;
  protected readonly opciones: readonly { valor: DecisionDeFaltante; etiqueta: string }[] = [
    { valor: 'venderDisponible', etiqueta: 'Vender solo lo disponible' },
    { valor: 'quitar', etiqueta: 'Quitar de la venta' },
    ...(this.datos.negativoPermitido === true
      ? [
          {
            valor: 'autorizarNegativo' as const,
            etiqueta: 'Vender sin existencia (pide autorización)',
          },
        ]
      : []),
  ];
  protected readonly elegidas = signal<Readonly<Record<string, DecisionDeFaltante>>>({});
  protected readonly completo = computed(() =>
    this.datos.lineas.every((l) => this.elegidas()[l.lineaId] !== undefined),
  );

  constructor() {
    // IT-1058: las decisiones elegidas y no aplicadas no se pierden sin preguntar (como la cancelación y el retiro).
    guardarCierreDelPanel(this.ref, () => Object.keys(this.elegidas()).length > 0);
  }

  protected elegir(lineaId: string, d: DecisionDeFaltante): void {
    this.elegidas.update((m) => ({ ...m, [lineaId]: d }));
  }

  protected aplicar(e: Event): void {
    e.preventDefault();
    if (this.completo()) this.ref.cerrar(this.elegidas());
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Ventas en espera
// ---------------------------------------------------------------------------------------------------------------------

/**
 * Las ventas que alguien dejó en espera en esta sucursal. Recuperar es una sola operación del servidor (`DELETE`): responde
 * con el carrito y lo elimina, de modo que dos terminales no la recuperan a la vez; la segunda recibe un 404 y se dice.
 */
@Component({
  selector: 'app-dialogo-espera',
  imports: [Aviso, Boton, EstadoVacio],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-espera>{{ e.mensaje }}</ui-aviso>
      }
      @if (cargando()) {
        <p class="texto">Cargando…</p>
      } @else if (errorDeLista(); as e) {
        <ui-aviso tono="peligro" data-error-lista-espera>
          No se pudieron leer las ventas en espera. {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-espera (click)="cargar()">
            Reintentar
          </button>
        </ui-aviso>
      } @else if (lista().length === 0) {
        <ui-estado-vacio
          variante="sin-datos"
          titulo="No hay ventas en espera"
          descripcion="Con F8 deja la venta en espera y la recupera aquí, usted o quien cobre."
        >
          <button uiBoton accion type="button" (click)="ref.cerrar()">Cerrar</button>
        </ui-estado-vacio>
      } @else {
        <ul class="resultados" data-espera aria-label="Ventas en espera; ↑↓ cambia de venta">
          @for (v of lista(); track v.id) {
            <li>
              <span>
                {{ v.etiqueta || 'Sin etiqueta' }} · {{ v.lineas.length }} líneas ·
                {{ v.cliente?.nombre ?? 'Público en general' }} · {{ v.creadaPor.nombre }} ·
                {{ fecha(v.creadaEn) }}
              </span>
              <button
                uiBoton
                type="button"
                data-recuperar
                [disabled]="recuperando()"
                (keydown)="mover($event)"
                [attr.aria-label]="'Recuperar ' + (v.etiqueta || 'venta sin etiqueta')"
                (click)="recuperar(v)"
              >
                Recuperar
              </button>
            </li>
          }
        </ul>
      }
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          [disabled]="recuperando()"
          (click)="ref.cerrar()"
        >
          Cerrar
        </button>
      </div>
    </div>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DialogoDeEspera {
  protected readonly ref = inject<RefSuperposicion<VentaEnEspera>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly lista = signal<readonly VentaEnEspera[]>([]);
  protected readonly cargando = signal(true);
  protected readonly recuperando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorDeLista = signal<ErrorDeApi | null>(null);
  protected readonly fecha = mostrarFecha;
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);

  constructor() {
    // Recuperar borra la venta en el servidor: si el diálogo se cierra con la respuesta en vuelo, el carrito se pierde.
    this.ref.guardia = () => !this.recuperando();
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.errorDeLista.set(null);
    const r = await this.api.listarEnEspera({ pagina: 1, tamano: 50 });
    this.cargando.set(false);
    if (r.ok) {
      this.lista.set(r.valor.datos);
      // IT-515 (cambio 5): la lista se recorre con el teclado desde la primera venta.
      afterNextRender(() => this.botones()[0]?.focus(), { injector: this.inyector });
    } else this.errorDeLista.set(r.error);
  }

  private botones(): HTMLButtonElement[] {
    return [...this.host.nativeElement.querySelectorAll<HTMLButtonElement>('[data-recuperar]')];
  }

  /** ↑↓ pasan de una venta a otra; Enter recupera la que tiene el foco. */
  protected mover(evento: KeyboardEvent): void {
    if (evento.key !== 'ArrowDown' && evento.key !== 'ArrowUp') return;
    const botones = this.botones();
    if (botones.length === 0) return;
    evento.preventDefault();
    const i = botones.indexOf(document.activeElement as HTMLButtonElement);
    const j =
      i < 0
        ? 0
        : evento.key === 'ArrowDown'
          ? Math.min(i + 1, botones.length - 1)
          : Math.max(i - 1, 0);
    botones[j]?.focus();
  }

  protected async recuperar(v: VentaEnEspera): Promise<void> {
    if (this.recuperando()) return;
    this.recuperando.set(true);
    this.error.set(null);
    const r = await this.api.recuperarDeEspera(v.id);
    this.recuperando.set(false);
    if (r.ok) {
      this.ref.cerrar(r.valor);
      return;
    }
    // 404: otra terminal ya la recuperó (o se borró). Se dice y se actualiza la lista.
    this.error.set(
      r.error.clase === 'no-existe'
        ? { ...r.error, mensaje: 'Otra terminal ya recuperó esta venta. Se actualizó la lista.' }
        : r.error,
    );
    await this.cargar();
  }
}
