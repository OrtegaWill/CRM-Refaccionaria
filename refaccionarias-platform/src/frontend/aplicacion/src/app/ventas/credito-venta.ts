import { signal } from '@angular/core';
import type { ErrorDeApi, FinanzasServicio, LineaDeCredito } from '@nucleo/finanzas';

/**
 * La línea de crédito del cliente del ticket, a la vista de quien puede verla (`fin.credito.administrar`; SPEC-VEN-001 §6.1).
 * Lo que dice es lo que calculó el servidor: aquí no se suma ni se resta nada. Es informativa: quien decide si se puede vender
 * a crédito es el servidor (422 sin línea o cancelada; 428 si el importe excede el disponible o hay vencido).
 * `estado`: `sin-cargar` (no hay cliente o no se puede ver), `cargando`, `con-linea`, `sin-linea` o `error`.
 */
export class CreditoDelCliente {
  readonly estado = signal<'sin-cargar' | 'cargando' | 'con-linea' | 'sin-linea' | 'error'>(
    'sin-cargar',
  );
  readonly linea = signal<LineaDeCredito | null>(null);
  readonly error = signal<ErrorDeApi | null>(null);
  private numero = 0;

  constructor(private readonly api: FinanzasServicio) {}

  /** Lee la línea del cliente; `null` limpia. Una respuesta vieja no pisa a una nueva. */
  async cargar(clienteId: string | null): Promise<void> {
    const mio = ++this.numero;
    this.linea.set(null);
    this.error.set(null);
    if (clienteId === null) {
      this.estado.set('sin-cargar');
      return;
    }
    this.estado.set('cargando');
    const r = await this.api.obtenerCredito(clienteId);
    if (mio !== this.numero) return;
    if (!r.ok) {
      this.error.set(r.error);
      this.estado.set('error');
    } else if (r.valor === null) this.estado.set('sin-linea');
    else {
      this.linea.set(r.valor);
      this.estado.set('con-linea');
    }
  }
}
