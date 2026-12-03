import {
  EntradaBase,
  INTERVALO_DEL_LATIDO_MS,
  crearDiario,
  esTexto,
} from '../comun/diario-de-envios';

/**
 * Diario local de las operaciones de COM que mueven inventario (IT-038; SPEC-COM-001 §5.1, «Si se pierde la respuesta»).
 * Antes de enviar una compra con recepción inmediata, una recepción, una corrección o una devolución, la terminal anota la
 * clave de idempotencia y el identificador de la operación: **solo identificadores**, ningún importe, cantidad, producto,
 * proveedor ni costo, y jamás un token. Permite, tras recargar, preguntar al servidor si la operación quedó registrada
 * (`GET /com/recepciones/{recepcionId}`: 200 sí, 404 no) en lugar de repetirla.
 *
 * El funcionamiento (identidad de pestaña que sobrevive a la recarga, latido, entradas de otra pestaña viva) es la del diario
 * común `comun/diario-de-envios.ts`, la misma de cobros: aquí solo viven los campos propios y la clave de almacenamiento.
 */

export type TipoDeOperacionDeCompras = 'compra' | 'recepcion' | 'correccion' | 'devolucion';

export interface EntradaDeDiarioDeCompras extends EntradaBase {
  readonly tipo: TipoDeOperacionDeCompras;
  /** `compraId`, `recepcionId`, `correccionId` o `devolucionId`, según el tipo. */
  readonly operacionId: string;
  /** La compra a la que pertenece: la pantalla de esa compra es la que ofrece resolverla. */
  readonly compraId: string;
}

export { INTERVALO_DEL_LATIDO_MS };

const TIPOS = new Set<string>(['compra', 'recepcion', 'correccion', 'devolucion']);

const diario = crearDiario<EntradaDeDiarioDeCompras>({
  claveDeAlmacen: 'com.diario-de-operaciones',
  idDe: (e) => e.operacionId,
  validar: (x) =>
    typeof x['tipo'] === 'string' &&
    TIPOS.has(x['tipo']) &&
    esTexto(x['operacionId'], 64) &&
    esTexto(x['compraId'], 64),
});

/** ¿Se puede escribir el diario? Se pregunta ANTES de recibir: sin diario, una respuesta perdida no se recupera al recargar. */
export const diarioDeComprasDisponible = (): boolean => diario.disponible();

/** Anota (o actualiza) el envío, a nombre de esta pestaña, antes de salir. Devuelve si pudo escribir. */
export const anotarOperacion = (
  e: Omit<EntradaDeDiarioDeCompras, 'dueno' | 'latido'>,
  ahora = Date.now(),
): boolean => diario.anotar(e, ahora);

/** Esta pestaña sigue con la operación en curso: refresca su latido. */
export const renovarLatidoDeOperacion = (operacionId: string, ahora = Date.now()): void =>
  diario.renovarLatido(operacionId, ahora);

/** Lo que `usuarioId` dejó sin resolver de esa compra y esta pestaña puede recuperar. */
export const operacionesSinResolver = (
  usuarioId: string,
  compraId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeCompras[] =>
  diario.sinResolver(usuarioId, ahora, (e) => e.compraId === compraId);

/** Lo que otra pestaña viva de `usuarioId` tiene en curso sobre esa compra: esta no lo toca. */
export const operacionesDeOtraPestana = (
  usuarioId: string,
  compraId: string,
  ahora = Date.now(),
): readonly EntradaDeDiarioDeCompras[] =>
  diario.deOtraPestana(usuarioId, ahora, (e) => e.compraId === compraId);

/** Esta pestaña se hace cargo de una entrada abandonada (su dueño dejó de dar señales). */
export const tomarOperacion = (
  operacionId: string,
  ahora = Date.now(),
  abandonada = false,
): boolean => diario.tomar(operacionId, ahora, abandonada);

/** La operación quedó resuelta (registrada o no registrada): se borra del diario, pero solo si es de esta pestaña. */
export const resolverOperacion = (operacionId: string, ahora = Date.now()): void =>
  diario.resolver(operacionId, ahora);
