import { computed, signal } from '@angular/core';
import { sumar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type {
  ContextoDeBusqueda,
  Cotizacion,
  ErrorDeApi,
  LineaDeEntrada,
  LineaDeCotizacionNueva,
  PersonaDeDocumento,
} from '@nucleo/ventas';
import type {
  CalcularPreciosPeticion,
  CalculoDePrecios,
  ConfirmarVentaPeticion,
  DecisionDeFaltante,
  LineaCalculada,
  VentasServicio,
} from '@nucleo/ventas';
import type { VentaEnEspera } from '@nucleo/pos';

/** Una línea del ticket tal como la capturó la persona: sin precios, descuentos calculados ni importes (SPEC-VEN-001 §10). */
export interface LineaCapturada {
  readonly lineaId: string;
  readonly conceptoId: string;
  readonly codigo: string;
  readonly nombre: string;
  readonly cantidad: number;
  readonly precioManual?: number;
  readonly descuentoManual?: number;
  readonly faltante?: DecisionDeFaltante;
  /** La línea de la cotización de la que viene: conserva su precio y descuento firmes (SPEC-VEN-002 §5.1). */
  readonly cotizacionLineaId?: string;
}

/**
 * De dónde viene el ticket: una cotización que se convierte en venta (los precios son los firmes que calcula el servidor) o
 * una cotización abierta que se corrige (se guarda con `version`).
 */
export interface OrigenDeCotizacion {
  readonly modo: 'conversion' | 'edicion';
  readonly cotizacionId: string;
  readonly folio: string;
  readonly version?: number;
  /** La unidad con la que se guardó: al corregir solo se manda `unidadId` si cambió (`null` la quita). */
  readonly unidadId?: string | null;
  /** El contexto con el que se guardó: al corregir solo se manda si cambió. */
  readonly contextoDeBusqueda?: ContextoDeBusqueda | null;
  /** El cliente con el que se guardó la cotización: solo se manda `clienteId` al corregir si cambió. */
  readonly clienteId?: string;
}

/** La última línea que se quitó, con lo necesario para reponerla tal como estaba. */
export interface LineaQuitada {
  readonly linea: LineaCapturada;
  readonly posicion: number;
  /** El contexto de búsqueda que se descartó al quitarla, con las líneas de las que dependía. */
  readonly contexto: {
    readonly valor: ContextoDeBusqueda;
    readonly lineas: ReadonlySet<string>;
  } | null;
}

export interface ClienteElegido {
  readonly id: string;
  readonly nombre: string;
}

/**
 * El ticket de una venta en captura (IT-033; SPEC-VEN-001 §6.1). **La pantalla no decide dinero** (criterio 2): cada cambio
 * pide el cálculo al servidor y lo que se muestra y se manda como `totalEsperado` es `calculo().totales.total`. Aquí no hay
 * ninguna suma de importes, ningún precio ni descuento calculados. Una respuesta vieja no pisa a una nueva (cada petición
 * lleva su número). El `documentoId` y los `lineaId` los genera la terminal y se conservan mientras la venta siga siendo la
 * misma: así una autorización pendiente, una respuesta perdida o un reintento encuentran lo mismo (criterios 3 y 8).
 */
export class CarritoDeVenta {
  readonly lineas = signal<readonly LineaCapturada[]>([]);
  readonly cliente = signal<ClienteElegido | null>(null);
  readonly documentoId = signal(uuidV7());
  readonly calculo = signal<CalculoDePrecios | null>(null);
  readonly calculando = signal(false);
  readonly errorDeCalculo = signal<ErrorDeApi | null>(null);
  /** Con un cobro sin confirmar nada se edita ni se recalcula: se repite ese mismo envío (L27). */
  readonly congelado = signal(false);
  readonly origen = signal<OrigenDeCotizacion | null>(null);
  /** La unidad del cliente que se guarda con la cotización (SPEC-VEN-002, T9) y viaja con la venta (SPEC-VEN-004); no cambia el cálculo. */
  readonly unidadId = signal<string | null>(null);
  /** La venta se hace a crédito (SPEC-VEN-001 §6.1): solo con cliente identificado; se decide al pulsar «Vender a crédito». */
  readonly aCredito = signal(false);
  /** El identificador de la cotización nueva que se guarde desde este ticket: estable para que un reintento no la duplique. */
  readonly cotizacionNuevaId = signal(uuidV7());

  /** El contexto de la búsqueda que se guarda con la cotización (SPEC-VEN-002 §14.5); no entra en el cálculo ni en la venta. */
  readonly contexto = signal<ContextoDeBusqueda | null>(null);
  /** Las líneas con las que llegó el contexto por la entrada: al quitar la última se descarta. `null`: no depende de ellas. */
  private lineasDelContexto: ReadonlySet<string> | null = null;

  private numero = 0;

  /** Lo que se puede deshacer (diseño §5). Solo la última línea quitada y solo dentro del mismo ticket. */
  readonly quitada = signal<LineaQuitada | null>(null);

  readonly hayCaptura = computed(() => this.lineas().length > 0);
  /** El cálculo corresponde a lo que hay en el ticket y no hubo error. */
  readonly listoParaCobrar = computed(
    () =>
      this.lineas().length > 0 &&
      this.calculo() !== null &&
      !this.calculando() &&
      this.errorDeCalculo() === null,
  );
  /** El total que calculó el servidor. `null` mientras no hay cálculo vigente. */
  readonly total = computed(() =>
    this.listoParaCobrar() ? (this.calculo()?.totales.total ?? null) : null,
  );

  constructor(private readonly api: VentasServicio) {}

  /** La línea calculada que corresponde a una capturada, si el servidor ya respondió. */
  calculada(lineaId: string): LineaCalculada | undefined {
    return this.calculo()?.lineas.find((l) => l.lineaId === lineaId);
  }

  /** Agrega un producto; si ya está en el ticket sin ajustes a mano, suma la cantidad (con decimales exactos). */
  agregar(p: { conceptoId: string; codigo: string; nombre: string }, cantidad = 1): void {
    if (this.congelado()) return;
    const igual = this.lineas().find(
      (l) =>
        l.conceptoId === p.conceptoId &&
        l.cotizacionLineaId === undefined &&
        l.precioManual === undefined &&
        l.descuentoManual === undefined,
    );
    if (igual) {
      this.cambiar(igual.lineaId, (l) => ({
        ...l,
        cantidad: sumar(l.cantidad, cantidad),
        faltante: undefined,
      }));
      return;
    }
    this.lineas.update((ls) => [...ls, { ...p, lineaId: uuidV7(), cantidad }]);
    void this.recalcular();
  }

  cambiarCantidad(lineaId: string, cantidad: number): void {
    this.cambiar(lineaId, (l) => ({ ...l, cantidad, faltante: undefined }));
  }

  quitar(lineaId: string): void {
    if (this.congelado()) return;
    const posicion = this.lineas().findIndex((l) => l.lineaId === lineaId);
    const linea = this.lineas()[posicion];
    if (!linea) return;
    this.lineas.update((ls) => ls.filter((l) => l.lineaId !== lineaId));
    let contexto: LineaQuitada['contexto'] = null;
    const llegadas = this.lineasDelContexto;
    if (llegadas && !this.lineas().some((l) => llegadas.has(l.lineaId))) {
      const valor = this.contexto();
      if (valor) contexto = { valor, lineas: llegadas };
      this.contexto.set(null);
      this.lineasDelContexto = null;
    }
    this.quitada.set({ linea, posicion, contexto });
    void this.recalcular();
  }

  /** Deshace el último «Quitar»: la misma línea, con su cantidad y su ajuste, donde estaba. */
  reponer(): void {
    const q = this.quitada();
    if (!q || this.congelado()) return;
    this.quitada.set(null);
    this.lineas.update((ls) => [...ls.slice(0, q.posicion), q.linea, ...ls.slice(q.posicion)]);
    if (q.contexto) {
      this.contexto.set(q.contexto.valor);
      this.lineasDelContexto = q.contexto.lineas;
    }
    void this.recalcular();
  }

  /** Precio a mano o descuento a mano, nunca los dos (BR-VEN-004). Sin ninguno, la línea vuelve a la lista. */
  fijarAjuste(lineaId: string, a: { precioManual?: number; descuentoManual?: number }): void {
    // Una línea que viene de una cotización conserva su precio y descuento: no se ajusta a mano.
    if (this.lineas().find((l) => l.lineaId === lineaId)?.cotizacionLineaId !== undefined) return;
    this.cambiar(lineaId, (l) => {
      const { precioManual: _p, descuentoManual: _d, ...resto } = l;
      void _p;
      void _d;
      return {
        ...resto,
        ...(a.precioManual !== undefined ? { precioManual: a.precioManual } : {}),
        ...(a.descuentoManual !== undefined && a.precioManual === undefined
          ? { descuentoManual: a.descuentoManual }
          : {}),
      };
    });
  }

  fijarFaltante(lineaId: string, decision: DecisionDeFaltante): void {
    this.cambiar(lineaId, (l) => ({ ...l, faltante: decision }));
  }

  fijarCliente(c: ClienteElegido | null): void {
    if (this.congelado()) return;
    // La unidad es del cliente: con otro cliente ya no vale.
    if (c?.id !== this.cliente()?.id) this.unidadId.set(null);
    this.cliente.set(c);
    if (c === null) this.aCredito.set(false);
    void this.recalcular();
  }

  /** Carga el carrito de una venta en espera: los precios son los vigentes de hoy (se vuelve a calcular). */
  restaurar(e: VentaEnEspera): void {
    this.limpiar();
    this.cliente.set(e.cliente ? { id: e.cliente.id, nombre: e.cliente.nombre } : null);
    this.lineas.set(
      e.lineas.map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        codigo: l.codigo,
        nombre: l.nombre,
        cantidad: l.cantidad,
        ...(l.precioManual != null ? { precioManual: l.precioManual } : {}),
        ...(l.precioManual == null && l.descuentoManual != null
          ? { descuentoManual: l.descuentoManual }
          : {}),
      })),
    );
    void this.recalcular();
  }

  /** Un ticket nuevo con lo que reunió otra pantalla: cantidad 1 por entrada y las repetidas se suman. */
  cargarDeEntrada(entradas: readonly LineaDeEntrada[], contexto: ContextoDeBusqueda | null): void {
    this.limpiar();
    const lineas: LineaCapturada[] = [];
    for (const { conceptoId, codigo, nombre } of entradas) {
      const i = lineas.findIndex((l) => l.conceptoId === conceptoId);
      if (i >= 0) lineas[i] = { ...lineas[i]!, cantidad: sumar(lineas[i]!.cantidad, 1) };
      else lineas.push({ conceptoId, codigo, nombre, lineaId: uuidV7(), cantidad: 1 });
    }
    this.lineas.set(lineas);
    this.contexto.set(contexto);
    this.lineasDelContexto = contexto ? new Set(lineas.map((l) => l.lineaId)) : null;
    void this.recalcular();
  }

  /** Lo que lleva crear o corregir la cotización: al crear, solo si lo hay; al corregir, solo si cambió. */
  contextoAlCrear(): { contextoDeBusqueda?: ContextoDeBusqueda } {
    const c = this.contexto();
    return c ? { contextoDeBusqueda: c } : {};
  }

  contextoAlCorregir(): { contextoDeBusqueda?: ContextoDeBusqueda | null } {
    const antes = this.origen()?.contextoDeBusqueda ?? null;
    const ahora = this.contexto();
    const igual =
      antes?.tipo === ahora?.tipo && antes?.id === ahora?.id && antes?.texto === ahora?.texto;
    return igual ? {} : { contextoDeBusqueda: ahora };
  }

  /**
   * Carga el ticket de una cotización que se convierte (IT-042). Solo se toman los conceptos, las cantidades y las líneas de
   * origen: **ningún precio de la cotización entra al ticket**; los firmes los calcula el servidor con `cotizacionId`.
   */
  cargarParaConvertir(
    prep: {
      cotizacionId: string;
      folio: string;
      venta: {
        clienteId: string;
        lineas: readonly { conceptoId: string; cantidad: number; cotizacionLineaId: string }[];
      };
    },
    cliente: PersonaDeDocumento,
    nombres: ReadonlyMap<string, { codigo: string; nombre: string }>,
    unidadId: string | null = null,
  ): void {
    this.limpiar();
    this.origen.set({ modo: 'conversion', cotizacionId: prep.cotizacionId, folio: prep.folio });
    this.cliente.set({ id: prep.venta.clienteId, nombre: cliente.nombre });
    // El servidor no hereda la unidad de la cotización (IT-598 D3): se toma aquí y la persona puede cambiarla.
    this.unidadId.set(unidadId);
    this.lineas.set(
      prep.venta.lineas.map((l) => ({
        lineaId: uuidV7(),
        conceptoId: l.conceptoId,
        codigo: nombres.get(l.conceptoId)?.codigo ?? '',
        nombre: nombres.get(l.conceptoId)?.nombre ?? '',
        cantidad: l.cantidad,
        cotizacionLineaId: l.cotizacionLineaId,
      })),
    );
    void this.recalcular();
  }

  /** Carga una cotización abierta para corregirla: se recalcula todo a precios vigentes (SPEC-VEN-002, «Editar»). */
  cargarParaEditar(c: Cotizacion): void {
    this.limpiar();
    this.origen.set({
      modo: 'edicion',
      cotizacionId: c.id,
      folio: c.folio,
      version: c.version,
      clienteId: c.cliente.id,
      unidadId: c.unidadId ?? null,
      contextoDeBusqueda: c.contextoDeBusqueda ?? null,
    });
    this.unidadId.set(c.unidadId ?? null);
    this.contexto.set(c.contextoDeBusqueda ?? null);
    this.cliente.set({ id: c.cliente.id, nombre: c.cliente.nombre });
    this.lineas.set(
      c.lineas.map((l) => ({
        lineaId: uuidV7(),
        conceptoId: l.conceptoId,
        codigo: l.codigo,
        nombre: l.descripcion,
        cantidad: l.cantidad,
        ...(l.descuento.tipo === 'manual' ? { descuentoManual: l.descuento.porcentaje } : {}),
      })),
    );
    void this.recalcular();
  }

  /** Una cotización vencida se trae como venta nueva: lo pendiente, sin su origen, a los precios de hoy que calcule el servidor. */
  cargarConPreciosDeHoy(c: Cotizacion): void {
    this.limpiar();
    this.contexto.set(c.contextoDeBusqueda ?? null);
    this.unidadId.set(c.unidadId ?? null);
    this.cliente.set({ id: c.cliente.id, nombre: c.cliente.nombre });
    this.lineas.set(
      c.lineas
        .filter((l) => l.pendiente > 0)
        .map((l) => ({
          lineaId: uuidV7(),
          conceptoId: l.conceptoId,
          codigo: l.codigo,
          nombre: l.descripcion,
          cantidad: l.pendiente,
        })),
    );
    void this.recalcular();
  }

  /** Las líneas tal como van en crear o editar una cotización: sin precios ni importes. */
  lineasDeCotizacion(): readonly LineaDeCotizacionNueva[] {
    return this.lineas().map((l) => ({
      lineaId: l.lineaId,
      conceptoId: l.conceptoId,
      cantidad: l.cantidad,
      ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
      ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
    }));
  }

  /** Una venta nueva: otro `documentoId`, sin líneas, sin cliente y sin cálculo. */
  limpiar(): void {
    this.numero++;
    this.lineas.set([]);
    this.quitada.set(null);
    this.cliente.set(null);
    this.unidadId.set(null);
    this.contexto.set(null);
    this.lineasDelContexto = null;
    this.calculo.set(null);
    this.calculando.set(false);
    this.errorDeCalculo.set(null);
    this.congelado.set(false);
    this.origen.set(null);
    this.aCredito.set(false);
    this.cotizacionNuevaId.set(uuidV7());
    this.documentoId.set(uuidV7());
  }

  /** Reemplaza el cálculo con el que el servidor mandó al rechazar un total desactualizado (422 `ven.calculo.desactualizado`). */
  aceptarCalculo(c: CalculoDePrecios): void {
    this.numero++;
    this.calculo.set(c);
    this.calculando.set(false);
    this.errorDeCalculo.set(null);
  }

  peticionDeCalculo(): CalcularPreciosPeticion {
    const c = this.cliente();
    return {
      ...(c ? { clienteId: c.id } : {}),
      ...(this.cotizacionDeVenta() ? { cotizacionId: this.cotizacionDeVenta() } : {}),
      lineas: this.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
        ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
        ...(l.cotizacionLineaId ? { cotizacionLineaId: l.cotizacionLineaId } : {}),
      })),
      incluirExistencia: true,
    };
  }

  /** La confirmación: `totalEsperado` es el total del servidor, nunca uno calculado aquí. `null` si no hay cálculo vigente. */
  peticionDeVenta(): ConfirmarVentaPeticion | null {
    const total = this.total();
    if (total === null) return null;
    const c = this.cliente();
    const unidad = this.unidadId();
    return {
      documentoId: this.documentoId(),
      ...(c ? { clienteId: c.id } : {}),
      ...(this.cotizacionDeVenta() ? { cotizacionId: this.cotizacionDeVenta() } : {}),
      lineas: this.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
        ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
        ...(l.faltante ? { faltante: l.faltante } : {}),
        ...(l.cotizacionLineaId ? { cotizacionLineaId: l.cotizacionLineaId } : {}),
      })),
      totalEsperado: total,
      aCredito: this.aCredito() && c !== null,
      ...(c && unidad ? { unidadId: unidad } : {}),
    };
  }

  /** El `cotizacionId` solo viaja cuando el ticket se convierte; corregir una cotización no es vender. */
  private cotizacionDeVenta(): string | undefined {
    const o = this.origen();
    return o?.modo === 'conversion' ? o.cotizacionId : undefined;
  }

  private cambiar(lineaId: string, f: (l: LineaCapturada) => LineaCapturada): void {
    if (this.congelado()) return;
    this.lineas.update((ls) => ls.map((l) => (l.lineaId === lineaId ? f(l) : l)));
    void this.recalcular();
  }

  /** Pide el cálculo al servidor. Solo la última respuesta se pinta. */
  async recalcular(): Promise<void> {
    const mio = ++this.numero;
    if (this.lineas().length === 0) {
      this.calculo.set(null);
      this.calculando.set(false);
      this.errorDeCalculo.set(null);
      return;
    }
    this.calculando.set(true);
    this.errorDeCalculo.set(null);
    const r = await this.api.calcular(this.peticionDeCalculo());
    if (mio !== this.numero) return;
    this.calculando.set(false);
    if (r.ok) this.calculo.set(r.valor);
    else {
      this.calculo.set(null);
      this.errorDeCalculo.set(r.error);
    }
  }
}
