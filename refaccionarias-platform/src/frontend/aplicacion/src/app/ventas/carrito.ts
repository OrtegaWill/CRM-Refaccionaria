import { computed, signal } from '@angular/core';
import { sumar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import type { ErrorDeApi } from '@nucleo/ventas';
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

  private numero = 0;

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
    this.lineas.update((ls) => ls.filter((l) => l.lineaId !== lineaId));
    void this.recalcular();
  }

  /** Precio a mano o descuento a mano, nunca los dos (BR-VEN-004). Sin ninguno, la línea vuelve a la lista. */
  fijarAjuste(lineaId: string, a: { precioManual?: number; descuentoManual?: number }): void {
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
    this.cliente.set(c);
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

  /** Una venta nueva: otro `documentoId`, sin líneas, sin cliente y sin cálculo. */
  limpiar(): void {
    this.numero++;
    this.lineas.set([]);
    this.cliente.set(null);
    this.calculo.set(null);
    this.calculando.set(false);
    this.errorDeCalculo.set(null);
    this.congelado.set(false);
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
      lineas: this.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
        ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
      })),
      incluirExistencia: true,
    };
  }

  /** La confirmación: `totalEsperado` es el total del servidor, nunca uno calculado aquí. `null` si no hay cálculo vigente. */
  peticionDeVenta(): ConfirmarVentaPeticion | null {
    const total = this.total();
    if (total === null) return null;
    const c = this.cliente();
    return {
      documentoId: this.documentoId(),
      ...(c ? { clienteId: c.id } : {}),
      lineas: this.lineas().map((l) => ({
        lineaId: l.lineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
        ...(l.precioManual !== undefined ? { precioManual: l.precioManual } : {}),
        ...(l.descuentoManual !== undefined ? { descuentoManual: l.descuentoManual } : {}),
        ...(l.faltante ? { faltante: l.faltante } : {}),
      })),
      totalEsperado: total,
      aCredito: false,
    };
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
