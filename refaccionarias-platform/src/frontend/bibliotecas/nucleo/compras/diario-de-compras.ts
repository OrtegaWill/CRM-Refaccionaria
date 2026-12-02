import { uuidV7 } from '../comun/identificadores';

/**
 * Diario local de las operaciones de COM que mueven inventario (IT-038; SPEC-COM-001 §5.1, «Si se pierde la respuesta»).
 * Antes de enviar una compra con recepción inmediata, una recepción, una corrección o una devolución, la terminal anota la
 * clave de idempotencia y el identificador de la operación: **solo identificadores**, ningún importe, cantidad, producto,
 * proveedor ni costo, y jamás un token. Es lo que permite, después de recargar o de reiniciar el equipo, preguntar al servidor
 * si la operación quedó registrada (`GET /com/recepciones/{recepcionId}`: 200 es que sí, 404 que no) en lugar de repetirla.
 *
 * Mismas reglas que el diario de cobros: las entradas son de quien las escribió (`usuarioId`); cada pestaña tiene un `dueno`
 * y refresca el `latido` de lo que tiene en curso; una entrada de otra pestaña viva no se consulta, no se toma y no se
 * borra. Es una excepción de `herramientas/almacenamiento.mjs` (solo `localStorage`).
 */

export type TipoDeOperacionDeCompras = 'compra' | 'recepcion' | 'correccion' | 'devolucion';

export interface EntradaDeDiarioDeCompras {
  readonly usuarioId: string;
  readonly tipo: TipoDeOperacionDeCompras;
  /** La `Idempotency-Key` con la que salió el envío. */
  readonly clave: string;
  /** `compraId`, `recepcionId`, `correccionId` o `devolucionId`, según el tipo. */
  readonly operacionId: string;
  /** La compra a la que pertenece: la pantalla de esa compra es la que ofrece resolverla. */
  readonly compraId: string;
  readonly dueno: string;
  readonly latido: number;
}

const CLAVE = 'com.diario-de-operaciones';
export const VIGENCIA_DEL_LATIDO_MS = 30_000;
export const INTERVALO_DEL_LATIDO_MS = 5_000;
/** Más viejo que esto se borra, sea de quien sea: la clave de idempotencia ya caducó. */
export const ANTIGUEDAD_MAXIMA_MS = 7 * 24 * 3_600_000;
const TIPOS = new Set<string>(['compra', 'recepcion', 'correccion', 'devolucion']);

const DUENO = uuidV7();
export const duenoDeEstaPestana = (): string => DUENO;

function almacen() {
  try {
    return globalThis.localStorage ?? null;
  } catch {
    return null;
  }
}

const esTexto = (v: unknown, max: number): v is string =>
  typeof v === 'string' && v.length > 0 && v.length <= max;

/** Una entrada solo si cada campo es del tipo y del tamaño que debe: un diario dañado o manipulado no se interpreta. */
export function esEntradaValida(e: unknown): e is EntradaDeDiarioDeCompras {
  const x = e as Record<string, unknown> | null;
  return (
    typeof x === 'object' &&
    x !== null &&
    esTexto(x['usuarioId'], 100) &&
    typeof x['tipo'] === 'string' &&
    TIPOS.has(x['tipo']) &&
    esTexto(x['clave'], 64) &&
    esTexto(x['operacionId'], 64) &&
    esTexto(x['compraId'], 64) &&
    esTexto(x['dueno'], 64) &&
    typeof x['latido'] === 'number' &&
    Number.isFinite(x['latido'])
  );
}

function leer(ahora: number): EntradaDeDiarioDeCompras[] {
  try {
    const crudo = almacen()?.getItem(CLAVE);
    const v: unknown = crudo ? JSON.parse(crudo) : [];
    if (!Array.isArray(v)) return [];
    return v.filter(esEntradaValida).filter((e) => ahora - e.latido <= ANTIGUEDAD_MAXIMA_MS);
  } catch {
    return [];
  }
}

function escribir(entradas: readonly EntradaDeDiarioDeCompras[]): boolean {
  try {
    const a = almacen();
    if (!a) return false;
    if (entradas.length === 0) a.removeItem(CLAVE);
    else a.setItem(CLAVE, JSON.stringify(entradas));
    return true;
  } catch {
    return false;
  }
}

const esDeOtraPestanaViva = (e: EntradaDeDiarioDeCompras, ahora: number): boolean =>
  e.dueno !== DUENO && ahora - e.latido < VIGENCIA_DEL_LATIDO_MS;

/** ¿Se puede escribir el diario? Se pregunta ANTES de recibir: sin diario, una respuesta perdida no se recupera al recargar. */
export function diarioDeComprasDisponible(): boolean {
  try {
    const a = almacen();
    if (!a) return false;
    const prueba = 'com.diario-de-operaciones.prueba';
    a.setItem(prueba, '1');
    a.removeItem(prueba);
    return true;
  } catch {
    return false;
  }
}

/** Anota (o actualiza) el envío, a nombre de esta pestaña, antes de salir. Devuelve si pudo escribir. */
export function anotarOperacion(
  e: Omit<EntradaDeDiarioDeCompras, 'dueno' | 'latido'>,
  ahora = Date.now(),
): boolean {
  const todas = leer(ahora);
  if (todas.some((x) => x.operacionId === e.operacionId && esDeOtraPestanaViva(x, ahora)))
    return false;
  const entrada: EntradaDeDiarioDeCompras = { ...e, dueno: DUENO, latido: ahora };
  return escribir([...todas.filter((x) => x.operacionId !== e.operacionId), entrada]);
}

/** Esta pestaña sigue con la operación en curso: refresca su latido. */
export function renovarLatidoDeOperacion(operacionId: string, ahora = Date.now()): void {
  const todas = leer(ahora);
  if (!todas.some((e) => e.operacionId === operacionId && e.dueno === DUENO)) return;
  escribir(todas.map((e) => (e.operacionId === operacionId ? { ...e, latido: ahora } : e)));
}

/** Lo que `usuarioId` dejó sin resolver de esa compra y esta pestaña puede recuperar. */
export function operacionesSinResolver(
  usuarioId: string,
  compraId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeCompras[] {
  return leer(ahora).filter(
    (e) => e.usuarioId === usuarioId && e.compraId === compraId && !esDeOtraPestanaViva(e, ahora),
  );
}

/** Lo que otra pestaña viva de `usuarioId` tiene en curso sobre esa compra: esta no lo toca. */
export function operacionesDeOtraPestana(
  usuarioId: string,
  compraId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeCompras[] {
  return leer(ahora).filter(
    (e) => e.usuarioId === usuarioId && e.compraId === compraId && esDeOtraPestanaViva(e, ahora),
  );
}

/** Esta pestaña se hace cargo de una entrada abandonada (su dueño dejó de dar señales). */
export function tomarOperacion(operacionId: string, ahora = Date.now()): boolean {
  const todas = leer(ahora);
  const e = todas.find((x) => x.operacionId === operacionId);
  if (!e || esDeOtraPestanaViva(e, ahora)) return false;
  return escribir(todas.map((x) => (x === e ? { ...x, dueno: DUENO, latido: ahora } : x)));
}

/** La operación quedó resuelta (registrada o no registrada): se borra del diario, pero solo si es de esta pestaña. */
export function resolverOperacion(operacionId: string, ahora = Date.now()): void {
  const todas = leer(ahora);
  escribir(todas.filter((e) => e.operacionId !== operacionId || e.dueno !== DUENO));
}
