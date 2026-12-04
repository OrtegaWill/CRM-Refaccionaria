/**
 * Reembolsos que una consulta confirmó (IT-123, condición C7). Al resolverse, la entrada sale del diario de dinero; sin
 * esto, cerrar sin imprimir dejaba sin camino al comprobante. Solo identificadores de documento, sin importes ni datos
 * del cliente. Desde aquí solo se consulta el comprobante: nunca se cobra ni se reembolsa.
 */
const CLAVE = 'ven.reembolsos-por-ver';
const TOPE = 50;

export interface ReembolsoPorVer {
  readonly documentoId: string;
  /** Ya se abrió su comprobante: lo siguiente es copia. */
  readonly abierto: boolean;
}

function leer(): readonly ReembolsoPorVer[] {
  try {
    const x: unknown = JSON.parse(localStorage.getItem(CLAVE) ?? '[]');
    return Array.isArray(x)
      ? x.filter(
          (e): e is ReembolsoPorVer =>
            typeof e?.documentoId === 'string' && typeof e.abierto === 'boolean',
        )
      : [];
  } catch {
    return [];
  }
}

function guardar(documentoId: string, abierto: boolean): void {
  const otros = leer().filter((e) => e.documentoId !== documentoId);
  try {
    localStorage.setItem(CLAVE, JSON.stringify([...otros, { documentoId, abierto }].slice(-TOPE)));
  } catch {
    // Sin espacio: queda lo que ya ofrece la pantalla abierta.
  }
}

export const reembolsoPorVer = (documentoId: string): ReembolsoPorVer | undefined =>
  leer().find((e) => e.documentoId === documentoId);

/** Un reembolso recién confirmado: su comprobante todavía no se ha abierto. */
export const recordarReembolso = (documentoId: string): void => guardar(documentoId, false);

export function marcarReembolsoAbierto(documentoId: string): void {
  if (reembolsoPorVer(documentoId)) guardar(documentoId, true);
}
