import type { ResultadoEnviable } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { OperacionConDiario } from '@nucleo/comun/operacion-con-diario';
import type {
  EntradaConDatos,
  FaseDeOperacion as FaseComun,
  OperacionRecuperada as RecuperadaComun,
} from '@nucleo/comun/operacion-con-diario';
import {
  INTERVALO_DEL_LATIDO_MS,
  anotarOperacion,
  operacionesDeOtraPestana,
  operacionesSinResolver,
  renovarLatidoDeOperacion,
  resolverOperacion,
  tomarOperacion,
} from '@nucleo/compras';
import type {
  ComprasServicio,
  EntradaDeDiarioDeCompras,
  TipoDeOperacionDeCompras,
} from '@nucleo/compras';

export interface DatosDeOperacion {
  readonly tipo: TipoDeOperacionDeCompras;
  /** `compraId`, `recepcionId`, `correccionId` o `devolucionId`. */
  readonly operacionId: string;
  readonly compraId: string;
}

export type FaseDeOperacion = FaseComun;

/** Lo que el diario dejó sin resolver al recargar y qué dijo el servidor. */
export type OperacionRecuperada = RecuperadaComun<DatosDeOperacion>;

/** Códigos 409 que significan «eso ya estaba registrado»: un envío anterior sí llegó. Es un éxito, no un error. */
export const esYaRegistrada = (codigo: string | undefined): boolean =>
  /\.(?:[a-z_]+_)?ya_registrad[ao]$/.test(codigo ?? '');

/**
 * Una operación de COM que mueve inventario (recepción, corrección, devolución, compra con recepción inmediata), con su
 * respuesta posiblemente perdida (IT-038, criterio 2; L29). Todo el comportamiento (envío congelado, diario, pestañas) es el
 * de `OperacionConDiario`; aquí solo se conecta con el diario de compras.
 */
export class OperacionDeCompras<R extends ResultadoEnviable> extends OperacionConDiario<
  DatosDeOperacion,
  R
> {
  constructor(
    usuarioId: () => string | null,
    /** Pregunta al servidor si la operación quedó registrada: 200 sí, 404 no. */
    consultaDeRegistro: (
      tipo: TipoDeOperacionDeCompras,
      operacionId: string,
      compraId: string,
    ) => Promise<ResultadoApi<unknown>>,
  ) {
    super({
      usuarioId,
      consulta: (d) => consultaDeRegistro(d.tipo, d.operacionId, d.compraId),
      idDe: (d) => d.operacionId,
      grupoDe: (d) => d.compraId,
      claseDe: (d) => d.tipo,
      anotar: (usuario, d, clave) =>
        void anotarOperacion({
          usuarioId: usuario,
          tipo: d.tipo,
          clave,
          operacionId: d.operacionId,
          compraId: d.compraId,
        }),
      renovarLatido: renovarLatidoDeOperacion,
      sinResolver: (u, compra) => operacionesSinResolver(u, compra).map(aEntrada),
      deOtraPestana: (u, compra) => operacionesDeOtraPestana(u, compra).map(aEntrada),
      tomar: tomarOperacion,
      resolver: resolverOperacion,
      intervaloDelLatidoMs: INTERVALO_DEL_LATIDO_MS,
    });
  }
}

const aEntrada = (e: EntradaDeDiarioDeCompras): EntradaConDatos<DatosDeOperacion> => ({
  id: e.operacionId,
  dueno: e.dueno,
  datos: { tipo: e.tipo, operacionId: e.operacionId, compraId: e.compraId },
});

/**
 * La consulta de «¿quedó registrada?» de cada tipo (SPEC-COM-001, «Si se pierde la respuesta»): 200 es que sí, 404 que no. Una
 * corrección se busca entre las `correcciones` de las recepciones de su compra, y si no está se dice 404.
 */
export function consultaDeRegistroDe(
  api: ComprasServicio,
): (
  tipo: TipoDeOperacionDeCompras,
  operacionId: string,
  compraId: string,
) => Promise<ResultadoApi<unknown>> {
  return async (tipo, operacionId, compraId) => {
    switch (tipo) {
      case 'compra':
        return api.obtenerCompra(operacionId);
      case 'recepcion':
        return api.obtenerRecepcion(operacionId);
      case 'devolucion':
        return api.obtenerDevolucion(operacionId);
      case 'correccion': {
        const r = await api.listarRecepciones(compraId);
        if (!r.ok) return r;
        return r.valor.datos.some((x) => x.correcciones?.some((c) => c.id === operacionId))
          ? r
          : { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
      }
    }
  };
}
