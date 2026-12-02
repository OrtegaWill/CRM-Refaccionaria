/**
 * Diario local de cobros (IT-033; SPEC-POS-001 §5.1, «Si se pierde la respuesta», punto 3). Antes de enviar un cobro la
 * terminal anota la clave de idempotencia, el identificador del documento y los de sus pagos: **solo identificadores**,
 * ningún importe, producto, cliente ni dato de tarjeta, y jamás un token. Es lo que permite, después de recargar o de
 * reiniciar el equipo, preguntar al servidor si el cobro quedó registrado en lugar de cobrar de nuevo.
 *
 * Es la única excepción de `herramientas/almacenamiento.mjs` además del tema y la identidad de la PC. Las entradas son de
 * quien las escribió (`usuarioId`): otra persona no las ve ni las usa.
 */

export interface EntradaDeDiario {
  readonly usuarioId: string;
  readonly tipo: 'venta' | 'documento';
  /** La `Idempotency-Key` con la que salió el envío. */
  readonly clave: string;
  readonly documentoId: string;
  readonly pagoIds: readonly string[];
}

const CLAVE = 'pos.diario-de-cobros';

function almacen() {
  try {
    return globalThis.localStorage ?? null;
  } catch {
    return null;
  }
}

function leer(): EntradaDeDiario[] {
  try {
    const crudo = almacen()?.getItem(CLAVE);
    const v: unknown = crudo ? JSON.parse(crudo) : [];
    return Array.isArray(v)
      ? v.filter(
          (e): e is EntradaDeDiario =>
            typeof e?.usuarioId === 'string' &&
            typeof e?.clave === 'string' &&
            typeof e?.documentoId === 'string' &&
            Array.isArray(e?.pagoIds),
        )
      : [];
  } catch {
    return [];
  }
}

function escribir(entradas: readonly EntradaDeDiario[]): void {
  try {
    const a = almacen();
    if (!a) return;
    if (entradas.length === 0) a.removeItem(CLAVE);
    else a.setItem(CLAVE, JSON.stringify(entradas));
  } catch {
    // Sin almacenamiento el cobro sigue funcionando; solo se pierde la recuperación tras recargar.
  }
}

/** Anota (o actualiza) el envío del documento, antes de salir. */
export function anotarCobro(e: EntradaDeDiario): void {
  escribir([...leer().filter((x) => x.documentoId !== e.documentoId), e]);
}

/** Lo que `usuarioId` dejó sin resolver, si algo. */
export function cobrosSinResolver(usuarioId: string): readonly EntradaDeDiario[] {
  return leer().filter((e) => e.usuarioId === usuarioId);
}

/** El cobro quedó resuelto (registrado o no registrado): se borra del diario. */
export function resolverCobro(documentoId: string): void {
  escribir(leer().filter((e) => e.documentoId !== documentoId));
}
