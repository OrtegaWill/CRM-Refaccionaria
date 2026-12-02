import { uuidV7 } from '../comun/identificadores';
import { CandadosLike, Pestana, crearPestana } from './pestana';

/**
 * Diario local de cobros (IT-033; SPEC-POS-001 §5.1, «Si se pierde la respuesta», punto 3). Antes de enviar un cobro la
 * terminal anota la clave de idempotencia, el identificador del documento y los de sus pagos: **solo identificadores**,
 * ningún importe, producto, cliente ni dato de tarjeta, y jamás un token. Es lo que permite, después de recargar o de
 * reiniciar el equipo, preguntar al servidor si el cobro quedó registrado en lugar de cobrar de nuevo.
 *
 * Es la única excepción de `herramientas/almacenamiento.mjs` además del tema y la identidad de la PC. Las entradas son de
 * quien las escribió (`usuarioId`): otra persona no las ve ni las usa.
 *
 * **Varias pestañas.** Cada pestaña tiene un `dueno` y refresca el `latido` de lo que tiene en curso. Una entrada con dueño
 * distinto y latido reciente es de otra pestaña viva: esta no la consulta, no la toma y no la borra (un 404 de la
 * consulta, mientras la otra pestaña aún envía, no dice que el cobro no exista). Si la otra pestaña muere, su latido se
 * vence y cualquiera puede recuperar la entrada.
 */

export interface EntradaDeDiario {
  readonly usuarioId: string;
  readonly tipo: 'venta' | 'documento';
  /** La `Idempotency-Key` con la que salió el envío. */
  readonly clave: string;
  readonly documentoId: string;
  readonly pagoIds: readonly string[];
  /** La pestaña que lo tiene en curso. */
  readonly dueno: string;
  /** La última vez que su dueño lo dio por vivo (milisegundos). También es la antigüedad de la entrada. */
  readonly latido: number;
}

const CLAVE = 'pos.diario-de-cobros';
/**
 * Cuánto sin latido para considerar muerta a la pestaña dueña. El latido se refresca cada 5 s, pero un navegador limita los
 * temporizadores de una pestaña en segundo plano a uno por minuto: la vigencia tolera tres de esos retrasos.
 */
export const VIGENCIA_DEL_LATIDO_MS = 180_000;
export const INTERVALO_DEL_LATIDO_MS = 5_000;
/** Una entrada más vieja que esto se borra, sea de quien sea: la clave de idempotencia ya caducó (T8). */
export const ANTIGUEDAD_MAXIMA_MS = 7 * 24 * 3_600_000;

function candados() {
  try {
    return (globalThis.navigator as unknown as { locks?: CandadosLike } | undefined)?.locks ?? null;
  } catch {
    return null;
  }
}

function almacenDeSesion() {
  try {
    return globalThis.sessionStorage ?? null;
  } catch {
    return null;
  }
}

/**
 * Esta pestaña: su dueño sobrevive a recargarla y no se hereda al duplicarla (ver `pestana.ts`). Se crea la primera vez que
 * hace falta, no al cargar el módulo: nada se escribe en el navegador hasta que hay un cobro de por medio.
 */
let pestana: Pestana | null = null;
function laPestana(): Pestana {
  return (pestana ??= crearPestana({
    sesion: almacenDeSesion(),
    compartido: almacen(),
    candados: candados(),
    ahora: () => Date.now(),
    nuevoId: uuidV7,
    alDescargar: (f) => globalThis.addEventListener?.('pagehide', f),
  }));
}
export const duenoDeEstaPestana = (): string => laPestana().dueno();
/** Ya se sabe cuál es el dueño de esta pestaña (si era un duplicado, ya tiene el suyo). */
export const pestanaLista = (): Promise<void> => laPestana().lista;
/** ¿Sigue viva la pestaña de ese dueño? Con Web Locks lo dice el candado; sin ellos, `null`. */
export const pestanaViva = (dueno: string): Promise<boolean | null> => laPestana().vivaDe(dueno);
/** Solo para pruebas: otra identidad de pestaña. Devuelve la anterior para restaurarla. */
export function usarPestana(p: Pestana): Pestana {
  const anterior = laPestana();
  pestana = p;
  return anterior;
}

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
export function esEntradaValida(e: unknown): e is EntradaDeDiario {
  const x = e as Record<string, unknown> | null;
  return (
    typeof x === 'object' &&
    x !== null &&
    esTexto(x['usuarioId'], 100) &&
    (x['tipo'] === 'venta' || x['tipo'] === 'documento') &&
    esTexto(x['clave'], 64) &&
    esTexto(x['documentoId'], 64) &&
    Array.isArray(x['pagoIds']) &&
    x['pagoIds'].length <= 20 &&
    x['pagoIds'].every((p) => esTexto(p, 64)) &&
    esTexto(x['dueno'], 64) &&
    typeof x['latido'] === 'number' &&
    Number.isFinite(x['latido'])
  );
}

function leer(ahora: number): EntradaDeDiario[] {
  try {
    const crudo = almacen()?.getItem(CLAVE);
    const v: unknown = crudo ? JSON.parse(crudo) : [];
    if (!Array.isArray(v)) return [];
    // Lo inválido se ignora y lo viejo (de cualquier persona) se descarta por antigüedad.
    return v.filter(esEntradaValida).filter((e) => ahora - e.latido <= ANTIGUEDAD_MAXIMA_MS);
  } catch {
    return [];
  }
}

function escribir(entradas: readonly EntradaDeDiario[]): boolean {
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

/** ¿Se puede escribir el diario? Se pregunta ANTES de cobrar: sin diario, una respuesta perdida no se recupera al recargar. */
export function diarioDisponible(): boolean {
  try {
    const a = almacen();
    if (!a) return false;
    const prueba = 'pos.diario-de-cobros.prueba';
    a.setItem(prueba, '1');
    a.removeItem(prueba);
    return true;
  } catch {
    return false;
  }
}

/** Anota (o actualiza) el envío del documento, a nombre de esta pestaña, antes de salir. Devuelve si pudo escribir. */
export function anotarCobro(
  e: Omit<EntradaDeDiario, 'dueno' | 'latido'>,
  ahora = Date.now(),
): boolean {
  const entrada: EntradaDeDiario = { ...e, dueno: duenoDeEstaPestana(), latido: ahora };
  // Lo que esta pestaña vuelve a anotar sobre un documento ajeno vivo no se pisa.
  if (leer(ahora).some((x) => x.documentoId === e.documentoId && esDeOtraPestanaViva(x, ahora)))
    return false;
  return escribir([...leer(ahora).filter((x) => x.documentoId !== e.documentoId), entrada]);
}

const esDeOtraPestanaViva = (e: EntradaDeDiario, ahora: number): boolean =>
  e.dueno !== duenoDeEstaPestana() && ahora - e.latido < VIGENCIA_DEL_LATIDO_MS;

/** Esta pestaña sigue con el cobro en curso: refresca su latido. */
export function renovarLatido(documentoId: string, ahora = Date.now()): void {
  const todas = leer(ahora);
  if (!todas.some((e) => e.documentoId === documentoId && e.dueno === duenoDeEstaPestana())) return;
  escribir(todas.map((e) => (e.documentoId === documentoId ? { ...e, latido: ahora } : e)));
}

/** Lo que `usuarioId` dejó sin resolver y esta pestaña puede recuperar: propio o de una pestaña que ya no da señales. */
export function cobrosSinResolver(
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] {
  return leer(ahora).filter((e) => e.usuarioId === usuarioId && !esDeOtraPestanaViva(e, ahora));
}

/** Los cobros de `usuarioId` que sigue teniendo en curso OTRA pestaña viva: esta no los toca. */
export function cobrosDeOtraPestana(
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] {
  return leer(ahora).filter((e) => e.usuarioId === usuarioId && esDeOtraPestanaViva(e, ahora));
}

/** Todo cobro sin resolver de `usuarioId`, de cualquier pestaña: con alguno no se cierra el turno. */
export function cobrosPendientesDe(
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] {
  return leer(ahora).filter((e) => e.usuarioId === usuarioId);
}

/** Esta pestaña se hace cargo de una entrada abandonada (su dueño dejó de dar señales). */
export function tomarCobro(documentoId: string, ahora = Date.now()): boolean {
  const todas = leer(ahora);
  const e = todas.find((x) => x.documentoId === documentoId);
  if (!e || esDeOtraPestanaViva(e, ahora)) return false;
  return escribir(
    todas.map((x) => (x === e ? { ...x, dueno: duenoDeEstaPestana(), latido: ahora } : x)),
  );
}

/** El cobro quedó resuelto (registrado o no registrado): se borra del diario, pero solo si es de esta pestaña. */
export function resolverCobro(documentoId: string, ahora = Date.now()): void {
  const todas = leer(ahora);
  escribir(todas.filter((e) => e.documentoId !== documentoId || e.dueno !== duenoDeEstaPestana()));
}
