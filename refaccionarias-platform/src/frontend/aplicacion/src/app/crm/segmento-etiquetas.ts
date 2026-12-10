import type { CriteriosDeSegmento, RolDeSegmento } from '@nucleo/crm';

/** Roles de un segmento en el orden en que se muestran (esquema versión 1). */
export const ROLES_DE_SEGMENTO: readonly RolDeSegmento[] = ['cliente', 'proveedor', 'prospecto'];

export const ETIQUETA_ROL: Readonly<Record<RolDeSegmento, string>> = {
  cliente: 'Cliente',
  proveedor: 'Proveedor',
  prospecto: 'Prospecto',
};

/** Resumen de una línea para la lista. Sin criterios, el segmento no filtra y abarca a todos los terceros. */
export function resumenDeCriterios(c: CriteriosDeSegmento): string {
  const partes: string[] = [];
  if (c.clasificaciones?.length) partes.push(`Clasificaciones: ${c.clasificaciones.length}`);
  if (c.roles?.length) partes.push(`Roles: ${c.roles.map((r) => ETIQUETA_ROL[r]).join(', ')}`);
  if (c.conUnidades !== undefined) partes.push(c.conUnidades ? 'Con unidades' : 'Sin unidades');
  if (c.compras) partes.push(`Compras del ${c.compras.desde} al ${c.compras.hasta}`);
  return partes.length > 0 ? partes.join(' · ') : 'Todos los terceros';
}

/**
 * Forma canónica para comparar lo capturado con lo guardado: mismas claves, listas ordenadas. Así un cambio solo de
 * orden no se manda como cambio.
 */
export function canonicoDeCriterios(c: CriteriosDeSegmento): string {
  return JSON.stringify({
    version: 1,
    clasificaciones: c.clasificaciones ? [...c.clasificaciones].sort() : undefined,
    roles: c.roles ? [...c.roles].sort() : undefined,
    conUnidades: c.conUnidades,
    compras: c.compras ? { desde: c.compras.desde, hasta: c.compras.hasta } : undefined,
  });
}

/** Importe con dos decimales y su moneda. Sin conversión ni suma entre monedas. */
export function importeConMoneda(total: number, moneda: string): string {
  return `${total.toLocaleString('es-MX', { minimumFractionDigits: 2, maximumFractionDigits: 4 })} ${moneda}`;
}
