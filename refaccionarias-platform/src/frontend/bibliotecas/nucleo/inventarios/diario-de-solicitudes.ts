import { INTERVALO_DEL_LATIDO_MS, crearDiario, esTexto } from '../comun/diario-de-envios';
import type { EntradaBase } from '../comun/diario-de-envios';

/**
 * Diario local de las solicitudes de ajuste y de traspaso sin respuesta (IT-174, H2; SPEC-INV-002 §5.1; L27). Antes de
 * enviar, la terminal anota la clave de idempotencia y el identificador que generó (`ajusteId` o `traspasoId`): **solo
 * identificadores**, ningún producto, cantidad, costo, almacén ni motivo. Permite, tras cerrar el panel o recargar,
 * preguntar con `GET /inv/ajustes/{id}` o `GET /inv/traspasos/{id}` si la solicitud quedó registrada.
 */
export type TipoDeSolicitud = 'ajuste' | 'traspaso';

export interface EntradaDeSolicitud extends EntradaBase {
  readonly tipo: TipoDeSolicitud;
  readonly solicitudId: string;
}

export { INTERVALO_DEL_LATIDO_MS };

const TIPOS = new Set<string>(['ajuste', 'traspaso']);

export const diarioDeSolicitudes = crearDiario<EntradaDeSolicitud>({
  claveDeAlmacen: 'inv.diario-de-solicitudes',
  idDe: (e) => e.solicitudId,
  validar: (x) =>
    typeof x['tipo'] === 'string' && TIPOS.has(x['tipo']) && esTexto(x['solicitudId'], 64),
});

/**
 * Identificadores por reutilizar (IT-174, H2-2): los que el servidor respondió con 404. El original puede llegar tarde, así
 * que la siguiente solicitud de esa persona y ese tipo sale con ese mismo identificador aunque se cierre el panel o se
 * recargue. Guarda solo identificadores, con el almacén del diario común (la única excepción de almacenamiento).
 */
const porReutilizarGuardados = crearDiario<EntradaDeSolicitud>({
  claveDeAlmacen: 'inv.solicitud-por-reutilizar',
  idDe: (e) => e.solicitudId,
  validar: (x) =>
    typeof x['tipo'] === 'string' && TIPOS.has(x['tipo']) && esTexto(x['solicitudId'], 64),
});

export function guardarPorReutilizar(usuarioId: string, tipo: TipoDeSolicitud, id: string): void {
  porReutilizarGuardados.anotar({ usuarioId, clave: id, tipo, solicitudId: id });
}

/** `actual`, si está guardado; si no, el último que se guardó de esa persona y ese tipo (de cualquier pestaña). */
export function porReutilizar(
  usuarioId: string,
  tipo: TipoDeSolicitud,
  actual?: string,
): string | null {
  const ids = porReutilizarGuardados
    .pendientesDe(usuarioId, undefined, (e) => e.tipo === tipo)
    .map((e) => e.solicitudId);
  if (actual !== undefined && ids.includes(actual)) return actual;
  return ids[ids.length - 1] ?? null;
}

/** El identificador ya tiene respuesta definitiva (registrado o inservible): no se vuelve a usar. */
export function soltarPorReutilizar(usuarioId: string, tipo: TipoDeSolicitud, id: string): void {
  if (porReutilizar(usuarioId, tipo, id) !== id) return;
  // Lo pudo guardar otra pestaña: se toma para poder borrarlo.
  porReutilizarGuardados.tomar(id, undefined, true);
  porReutilizarGuardados.resolver(id);
}
