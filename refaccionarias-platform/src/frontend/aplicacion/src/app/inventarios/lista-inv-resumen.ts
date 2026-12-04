import { computed, signal } from '@angular/core';
import type { ResultadoApi } from '@nucleo/inventarios';

/**
 * Un dato de encabezado (un total) que viene en la misma respuesta que las filas de `ListaInv` (IT-162, H3 y H4). La lista
 * descarta las filas de una respuesta atrasada, pero `consulta` ya se ejecutó: aquí solo la última petición escribe, y el
 * dato solo se muestra mientras los filtros (`clave`) sean los de la petición que lo trajo. Si falla, no queda ninguno.
 */
export class ResumenVigente<R> {
  private numero = 0;
  private readonly guardado = signal<{ readonly clave: string; readonly dato: R } | null>(null);
  readonly dato = computed(() => {
    const g = this.guardado();
    return g !== null && g.clave === this.clave() ? g.dato : null;
  });

  constructor(private readonly clave: () => string) {}

  async pedir<T>(
    llamada: () => Promise<ResultadoApi<T>>,
    extraer: (valor: T) => R,
  ): Promise<ResultadoApi<T>> {
    const mia = ++this.numero;
    const clave = this.clave();
    const r = await llamada();
    if (mia === this.numero) this.guardado.set(r.ok ? { clave, dato: extraer(r.valor) } : null);
    return r;
  }
}
