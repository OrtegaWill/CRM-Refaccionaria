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
  /**
   * `anticipo` (IT-101): `documentoId` es el `anticipoId`; solo lo recupera la pantalla de anticipos. `pendiente` y `credito`
   * (H8, IT-267): la venta que se confirma sin cobrar (`POST /ven/documentos`); antes se anotaban como `venta` y la sonda de la
   * clave necesita saber a qué ruta salió (R5). Una `venta` sin pagos de antes de IT-267 es ambigua: no se sondea.
   */
  readonly tipo: 'venta' | 'documento' | 'abono' | 'anticipo' | 'pendiente' | 'credito';
  readonly documentoId: string;
  readonly pagoIds: readonly string[];
  /**
   * La ruta a la que salió el envío (R5, C4), cuando quien lo anotó la sabe con certeza. Sin ella (entradas de antes de la
   * corrección de IT-267, o la reversa de un abono, que sale a `/pos/reembolsos` con tipo `documento`) un `documento` no se
   * sondea: su ruta no se sabe y un 404 queda «desconocido».
   */
  readonly ruta?: RutaDelCobro;
}

/** Las rutas de sonda de un cobro (subconjunto de `RutaDeSonda` sin identificadores). */
export type RutaDelCobro = 'venta' | 'documento' | 'cobro' | 'reembolso';
const RUTAS_DEL_COBRO: readonly unknown[] = ['venta', 'documento', 'cobro', 'reembolso'];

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
      x['tipo'] === 'anticipo' ||
      x['tipo'] === 'pendiente' ||
      x['tipo'] === 'credito') &&
    esTexto(x['documentoId'], 64) &&
    Array.isArray(x['pagoIds']) &&
    x['pagoIds'].length <= 20 &&
    x['pagoIds'].every((p) => esTexto(p, 64)) &&
    (x['ruta'] === undefined || RUTAS_DEL_COBRO.includes(x['ruta'])),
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

/** El cobro sin resolver de ese documento que esta pestaña puede recuperar (propio o de una pestaña muerta), si lo hay. */
export const cobroSinResolverDe = (
  usuarioId: string,
  documentoId: string,
  ahora = Date.now(),
): EntradaDeDiario | null =>
  diario.sinResolver(usuarioId, ahora, (e) => e.documentoId === documentoId)[0] ?? null;

/** ¿Otra pestaña viva tiene en curso un cobro de ese documento? */
export const cobroDeOtraPestanaDe = (
  usuarioId: string,
  documentoId: string,
  ahora = Date.now(),
): boolean =>
  diario.deOtraPestana(usuarioId, ahora, (e) => e.documentoId === documentoId).length > 0;

/** Esta pestaña se hace cargo de una entrada abandonada (su dueño dejó de dar señales). */
export const tomarCobro = (documentoId: string, ahora = Date.now()): boolean =>
  diario.tomar(documentoId, ahora);

/** El cobro quedó resuelto (registrado o no registrado): se borra del diario, pero solo si es de esta pestaña. */
export const resolverCobro = (documentoId: string, ahora = Date.now()): void =>
  diario.resolver(documentoId, ahora);
