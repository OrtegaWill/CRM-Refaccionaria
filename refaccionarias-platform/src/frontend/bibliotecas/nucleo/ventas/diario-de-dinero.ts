import {
  EntradaBase,
  INTERVALO_DEL_LATIDO_MS,
  crearDiario,
  esTexto,
} from '../comun/diario-de-envios';

/**
 * Diario local de las cancelaciones y devoluciones de VEN-003 (IT-042; SPEC-VEN-003 §5.1, «Si se pierde la respuesta»).
 * Antes de enviar una operación que devuelve dinero o inventario, la terminal anota la clave de idempotencia y los
 * identificadores de la operación y de sus reembolsos: **solo identificadores**, ningún importe, cantidad, motivo, cliente ni
 * dato de tarjeta, y jamás un token. Permite, tras recargar, preguntar al servidor si quedó registrada en lugar de repetirla.
 * El funcionamiento (pestañas, latido) es el del diario común; aquí solo viven los campos propios y la clave de almacenamiento.
 */

/** `devolucionAnticipo` (IT-101): ahí `documentoId` es el `anticipoId`. */
export type TipoDeOperacionDeDinero = 'cancelacion' | 'devolucion' | 'devolucionAnticipo';

export interface EntradaDeDiarioDeDinero extends EntradaBase {
  readonly tipo: TipoDeOperacionDeDinero;
  /** `cancelacionId` o `devolucionId`, generado por la terminal. */
  readonly operacionId: string;
  /** El documento de venta al que pertenece: otra pestaña viva con algo en curso de él bloquea a las demás. */
  readonly documentoId: string;
  /** Los `pagoId` de los reembolsos de caja (vacío si no sale dinero de caja). */
  readonly pagoIds: readonly string[];
}

export { INTERVALO_DEL_LATIDO_MS };

const diario = crearDiario<EntradaDeDiarioDeDinero>({
  claveDeAlmacen: 'ven.diario-de-dinero',
  idDe: (e) => e.operacionId,
  validar: (x) =>
    (x['tipo'] === 'cancelacion' ||
      x['tipo'] === 'devolucion' ||
      x['tipo'] === 'devolucionAnticipo') &&
    esTexto(x['operacionId'], 64) &&
    esTexto(x['documentoId'], 64) &&
    Array.isArray(x['pagoIds']) &&
    x['pagoIds'].length <= 50 &&
    x['pagoIds'].every((p) => esTexto(p, 64)),
});

export const diarioDeDineroDisponible = (): boolean => diario.disponible();

export const anotarOperacionDeDinero = (
  e: Omit<EntradaDeDiarioDeDinero, 'dueno' | 'latido'>,
  ahora = Date.now(),
): boolean => diario.anotar(e, ahora);

export const renovarLatidoDeDinero = (operacionId: string, ahora = Date.now()): void =>
  diario.renovarLatido(operacionId, ahora);

export const dineroSinResolver = (
  usuarioId: string,
  documentoId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeDinero[] =>
  diario.sinResolver(usuarioId, ahora, (e) => e.documentoId === documentoId);

export const dineroDeOtraPestana = (
  usuarioId: string,
  documentoId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeDinero[] =>
  diario.deOtraPestana(usuarioId, ahora, (e) => e.documentoId === documentoId);

export const tomarOperacionDeDinero = (
  operacionId: string,
  ahora = Date.now(),
  abandonada = false,
): boolean => diario.tomar(operacionId, ahora, abandonada);

export const resolverOperacionDeDinero = (operacionId: string, ahora = Date.now()): void =>
  diario.resolver(operacionId, ahora);

/** Devoluciones de anticipo sin confirmar, de cualquier pestaña: con alguna no se cierra el turno (IT-102). */
export const devolucionesDeAnticipoPendientes = (
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeDinero[] =>
  diario.pendientesDe(usuarioId, ahora, (e) => e.tipo === 'devolucionAnticipo');

/**
 * Aplicaciones de anticipo (IT-102). Van en un diario aparte para que cancelar o devolver el mismo documento no las
 * confunda con lo suyo. Solo identificadores: el anticipo es el que se consulta para saber si quedó aplicada.
 */
export interface EntradaDeAplicacion extends EntradaBase {
  readonly aplicacionId: string;
  readonly documentoId: string;
  readonly anticipoId: string;
}

export const diarioDeAplicaciones = crearDiario<EntradaDeAplicacion>({
  claveDeAlmacen: 'ven.diario-de-aplicaciones',
  idDe: (e) => e.aplicacionId,
  validar: (x) =>
    esTexto(x['aplicacionId'], 64) &&
    esTexto(x['documentoId'], 64) &&
    esTexto(x['anticipoId'], 64),
});
