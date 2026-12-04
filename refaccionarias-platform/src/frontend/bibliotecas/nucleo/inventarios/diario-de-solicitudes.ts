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
