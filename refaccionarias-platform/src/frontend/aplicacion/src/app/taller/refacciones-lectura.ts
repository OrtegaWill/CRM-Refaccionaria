import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import type { PresupuestoServicio } from './presupuesto.servicio';
import type { SurtidoServicio } from './surtido.servicio';

export interface RefaccionDeOrden {
  readonly lineaId: string;
  readonly codigo: string;
  readonly descripcion: string;
  readonly unidad: string;
  readonly estado: string;
  readonly presupuestada: number | null;
  readonly autorizada: number;
  readonly consumida: number;
  readonly noRequerida: number;
  readonly cobrada: number;
  readonly reservada: number;
  readonly porSurtir: number;
}

export type LecturaDeRefacciones =
  | { readonly tipo: 'ok'; readonly lineas: readonly RefaccionDeOrden[] }
  | { readonly tipo: 'error'; readonly mensaje: string }
  /** La persona no tiene ninguna de las consultas que traen las líneas. */
  | { readonly tipo: 'sin-fuente' };

const falla = (r: ResultadoApi<unknown>): LecturaDeRefacciones | null =>
  r.ok ? null : { tipo: 'error', mensaje: r.error.mensaje };

/**
 * Las refacciones de una orden. El servidor no tiene todavía una lectura de líneas sin importes, así que salen de las
 * versiones del presupuesto (con `tal.importe.consultar`; aquí no se toma ni un importe) y de «Pendientes de surtir»
 * (con `tal.refaccion.entregar`), que además trae las sustitutas que heredaron la autorización.
 */
export async function leerRefacciones(
  presupuestos: PresupuestoServicio,
  surtido: SurtidoServicio,
  ordenId: string,
  puede: { readonly importes: boolean; readonly entregar: boolean },
): Promise<LecturaDeRefacciones> {
  if (!puede.importes && !puede.entregar) return { tipo: 'sin-fuente' };
  const lineas = new Map<string, RefaccionDeOrden>();
  if (puede.importes) {
    const lista = await presupuestos.versiones(ordenId);
    if (!lista.ok) return falla(lista)!;
    const vistas = lista.valor.elementos
      .filter((v) => v.estado !== 'borrador' && v.estado !== 'descartado')
      .sort((a, b) => a.version - b.version);
    const detalles = await Promise.all(vistas.map((v) => presupuestos.version(ordenId, v.version)));
    for (const d of detalles) {
      if (!d.ok) return falla(d)!;
      for (const l of d.valor.lineas) {
        if (l.tipo !== 'refaccion' || l.estado === 'propuesta' || l.estado === 'rechazada')
          continue;
        const c = l.cantidades as typeof l.cantidades & {
          readonly consumida?: number;
          readonly noRequerida?: number;
          readonly cobrada?: number;
        };
        lineas.set(l.id, {
          lineaId: l.id,
          codigo: l.codigo,
          descripcion: l.descripcion,
          unidad: l.unidad.nombre,
          estado: l.estado,
          presupuestada: c.presupuestada,
          autorizada: c.autorizada,
          consumida: c.consumida ?? 0,
          noRequerida: c.noRequerida ?? 0,
          cobrada: c.cobrada ?? 0,
          reservada: c.reservada,
          porSurtir: c.porSurtir,
        });
      }
    }
  }
  if (puede.entregar) {
    const p = await surtido.pendientes({ pagina: 1, tamano: 200, ordenId });
    if (!p.ok) return falla(p)!;
    for (const f of p.valor.datos) {
      const antes = lineas.get(f.lineaId);
      lineas.set(f.lineaId, {
        lineaId: f.lineaId,
        codigo: f.codigo,
        descripcion: f.descripcion,
        unidad: f.unidadMedida,
        estado: antes?.estado ?? 'autorizada',
        presupuestada: antes?.presupuestada ?? null,
        autorizada: f.autorizada,
        consumida: f.consumida,
        noRequerida: f.noRequerida,
        cobrada: antes?.cobrada ?? 0,
        reservada: f.reservada,
        porSurtir: f.porSurtir,
      });
    }
  }
  return { tipo: 'ok', lineas: [...lineas.values()] };
}
