import {
  EntradaBase,
  ANTIGUEDAD_MAXIMA_MS,
  INTERVALO_DEL_LATIDO_MS,
  VIGENCIA_DEL_LATIDO_MS,
  crearDiario,
  duenoDeEstaPestana,
  esTexto,
  pestanaLista,
  pestanaViva,
  usarPestana,
} from '../comun/diario-de-envios';

/**
 * Diario local de cobros (IT-033; SPEC-POS-001 §5.1, «Si se pierde la respuesta», punto 3). Antes de enviar un cobro la
 * terminal anota la clave de idempotencia, el identificador del documento y los de sus pagos: **solo identificadores**,
 * ningún importe, producto, cliente ni dato de tarjeta, y jamás un token. El funcionamiento (dueño de pestaña, latido, entradas de
 * otra pestaña viva) es la del diario común `comun/diario-de-envios.ts`; aquí solo viven los campos propios y su clave.
 */

export interface EntradaDeDiario extends EntradaBase {
  /** `anticipo` (IT-101): `documentoId` es el `anticipoId`; solo lo recupera la pantalla de anticipos. */
  readonly tipo: 'venta' | 'documento' | 'abono' | 'anticipo';
  readonly documentoId: string;
  readonly pagoIds: readonly string[];
}

export {
  ANTIGUEDAD_MAXIMA_MS,
  INTERVALO_DEL_LATIDO_MS,
  VIGENCIA_DEL_LATIDO_MS,
  duenoDeEstaPestana,
  pestanaLista,
  pestanaViva,
  usarPestana,
};

const diario = crearDiario<EntradaDeDiario>({
  claveDeAlmacen: 'pos.diario-de-cobros',
  idDe: (e) => e.documentoId,
  validar: (x) =>
    (x['tipo'] === 'venta' ||
      x['tipo'] === 'documento' ||
      x['tipo'] === 'abono' ||
      x['tipo'] === 'anticipo') &&
    esTexto(x['documentoId'], 64) &&
    Array.isArray(x['pagoIds']) &&
    x['pagoIds'].length <= 20 &&
    x['pagoIds'].every((p) => esTexto(p, 64)),
});

/** ¿Se puede escribir el diario? Se pregunta ANTES de cobrar: sin diario, una respuesta perdida no se recupera al recargar. */
export const diarioDisponible = (): boolean => diario.disponible();

/** Anota (o actualiza) el envío del documento, a nombre de esta pestaña, antes de salir. Devuelve si pudo escribir. */
export const anotarCobro = (
  e: Omit<EntradaDeDiario, 'dueno' | 'latido'>,
  ahora = Date.now(),
): boolean => diario.anotar(e, ahora);

/** Esta pestaña sigue con el cobro en curso: refresca su latido. */
export const renovarLatido = (documentoId: string, ahora = Date.now()): void =>
  diario.renovarLatido(documentoId, ahora);

/** Lo que `usuarioId` dejó sin resolver y esta pestaña puede recuperar: propio o de una pestaña que ya no da señales. */
export const cobrosSinResolver = (
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] => diario.sinResolver(usuarioId, ahora, (e) => e.tipo !== 'anticipo');

/** Los anticipos que `usuarioId` dejó sin resolver y esta pestaña puede recuperar (IT-101). */
export const anticiposSinResolver = (
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] => diario.sinResolver(usuarioId, ahora, (e) => e.tipo === 'anticipo');

/** Los cobros de `usuarioId` que sigue teniendo en curso OTRA pestaña viva: esta no los toca. */
export const cobrosDeOtraPestana = (
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] =>
  diario.deOtraPestana(usuarioId, ahora, (e) => e.tipo !== 'anticipo');

/** Todo cobro sin resolver de `usuarioId`, de cualquier pestaña: con alguno no se cierra el turno. */
export const cobrosPendientesDe = (
  usuarioId: string,
  ahora = Date.now(),
): readonly EntradaDeDiario[] => diario.pendientesDe(usuarioId, ahora);

/** Esta pestaña se hace cargo de una entrada abandonada (su dueño dejó de dar señales). */
export const tomarCobro = (documentoId: string, ahora = Date.now()): boolean =>
  diario.tomar(documentoId, ahora);

/** El cobro quedó resuelto (registrado o no registrado): se borra del diario, pero solo si es de esta pestaña. */
export const resolverCobro = (documentoId: string, ahora = Date.now()): void =>
  diario.resolver(documentoId, ahora);

/**
 * El cobro del documento venció el plazo sin respuesta (IT-244): la marca queda en su entrada y sobrevive a recargar. Mientras
 * esté, un 404 de la consulta no dice «no registrado». Solo una respuesta del servidor al mismo envío o un 200 la quitan.
 */
export const marcarCobroVencido = (documentoId: string, ahora = Date.now()): void =>
  diario.marcarVencido(documentoId, ahora);

/** El servidor contestó al mismo envío o la consulta dio 200: se quita la marca de vencido. */
export const quitarCobroVencido = (documentoId: string, ahora = Date.now()): void =>
  diario.quitarVencido(documentoId, ahora);

/** ¿El cobro del documento tiene la marca de vencido en el diario? */
export const cobroVencido = (documentoId: string, ahora = Date.now()): boolean =>
  diario.vencido(documentoId, ahora);
