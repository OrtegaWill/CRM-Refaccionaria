import { Injectable, inject } from '@angular/core';
import { CatalogoServicio } from '@nucleo/catalogo';

/**
 * El texto `código · nombre` de un producto elegido en un selector, que solo entrega su identificador (IT-030). Se
 * guarda lo ya pedido; si el catálogo no responde, queda el identificador: no se inventa ningún nombre.
 */
@Injectable({ providedIn: 'root' })
export class ConceptosDeInv {
  private readonly catalogo = inject(CatalogoServicio);
  private readonly conocidos = new Map<string, string>();

  async etiqueta(id: string): Promise<string> {
    const previo = this.conocidos.get(id);
    if (previo) return previo;
    const r = await this.catalogo.obtenerConcepto(id);
    if (!r.ok) return id;
    const texto = `${r.valor.codigo} · ${r.valor.nombre}`;
    this.conocidos.set(id, texto);
    return texto;
  }
}
