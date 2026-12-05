import { computed, signal } from '@angular/core';
import type { ResultadoEnviable } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { OperacionConDiario } from '@nucleo/comun/operacion-con-diario';
import type { RutaDeSonda } from '@nucleo/comun/sonda-de-clave';
import type { EntradaConDatos } from '@nucleo/comun/operacion-con-diario';
import {
  INTERVALO_DEL_LATIDO_MS,
  anotarOperacionDeDinero,
  dineroDeOtraPestana,
  dineroSinResolver,
  renovarLatidoDeDinero,
  resolverOperacionDeDinero,
  tomarOperacionDeDinero,
} from '@nucleo/ventas';
import type {
  DevolucionesServicio,
  EntradaDeDiarioDeDinero,
  ErrorDeApi,
  MotivoDeVentas,
  TipoDeOperacionDeDinero,
  VentasServicio,
} from '@nucleo/ventas';
import type { ReembolsosPorVer } from './reembolsos-por-ver';

export type TipoDeOperacion = TipoDeOperacionDeDinero;

export interface DatosDeOperacion {
  readonly tipo: TipoDeOperacion;
  /** `cancelacionId` o `devolucionId`, generado por la terminal. */
  readonly operacionId: string;
  readonly documentoId: string;
  /** Los `pagoId` de los reembolsos de caja (vacío si no sale dinero de caja). */
  readonly pagoIds: readonly string[];
}

/**
 * La consulta de «¿quedó registrada?» (SPEC-VEN-003, «Si se pierde la respuesta»): con reembolso en caja,
 * `GET /pos/pagos/{pagoId}` (200 es que **el dinero ya se devolvió**); una devolución sin caja, `GET /ven/devoluciones/{id}`;
 * una cancelación sin caja, `GET /ven/documentos/{id}` con `estado: "cancelado"` y `cancelacion.id` igual al suyo.
 */
export function consultaDeOperacion(
  ventas: VentasServicio,
  dev: DevolucionesServicio,
  porVer: ReembolsosPorVer,
): (d: DatosDeOperacion) => Promise<ResultadoApi<unknown>> {
  return async (d) => {
    if (d.pagoIds[0]) {
      const pago = await dev.consultarPago(d.pagoIds[0]);
      if (pago.ok) porVer.recordar(d.documentoId, d.pagoIds);
      return pago;
    }
    if (d.tipo === 'devolucion') return dev.obtenerDevolucion(d.operacionId);
    const r = await ventas.obtenerDocumento(d.documentoId);
    if (!r.ok) return r;
    return r.valor.estado === 'cancelado' && r.valor.cancelacion?.id === d.operacionId
      ? r
      : { ok: false, error: { clase: 'no-existe', mensaje: '', recargar: false } };
  };
}

/**
 * La ruta del envío original (R5 de la sonda, DEC-214): con dinero de caja, `/pos/reembolsos`; sin él, la cancelación va a
 * `/ven/documentos/{id}/cancelar`, la devolución a `/ven/devoluciones` y la devolución de anticipo a saldo a favor a
 * `/ven/anticipos/{id}/devolver` (ahí `documentoId` es el anticipo).
 */
export function rutaDeOperacion(d: DatosDeOperacion): RutaDeSonda {
  if (d.pagoIds.length > 0) return { tipo: 'reembolso' };
  if (d.tipo === 'cancelacion') return { tipo: 'cancelacion', documentoId: d.documentoId };
  if (d.tipo === 'devolucion') return { tipo: 'devolucion' };
  return { tipo: 'devolver-anticipo', anticipoId: d.documentoId };
}

/** La sonda de una operación de dinero: su ruta, su clave y sin cuerpo. */
export function sondaDeOperacion(dev: {
  sondar(ruta: RutaDeSonda, clave: string): Promise<ResultadoApi<unknown>>;
}): (d: DatosDeOperacion, clave: string) => Promise<ResultadoApi<unknown>> {
  return (d, clave) => dev.sondar(rutaDeOperacion(d), clave);
}

/**
 * Una cancelación o devolución, con su respuesta posiblemente perdida (IT-042, criterio 2; L27, L29). Todo el comportamiento
 * (envío congelado, diario propio `ven.diario-de-dinero`, espera de la pestaña, otra pestaña viva, recuperación) es el de
 * `OperacionConDiario`. Mientras no se sabe si el servidor la aplicó, **no sale nada más**: el dinero no se devuelve dos veces,
 * ni con otra clave ni después de recargar.
 */
export class OperacionDeDinero<R extends ResultadoEnviable> extends OperacionConDiario<
  DatosDeOperacion,
  R
> {
  constructor(
    usuarioId: () => string | null,
    consultaDeRegistro: (d: DatosDeOperacion) => Promise<ResultadoApi<unknown>>,
    /** La sonda de la clave (H8): con ella, un 404 de la consulta no es «no» por sí solo. */
    sonda: (d: DatosDeOperacion, clave: string) => Promise<ResultadoApi<unknown>>,
  ) {
    super({
      usuarioId,
      consulta: consultaDeRegistro,
      sonda,
      idDe: (d) => d.operacionId,
      grupoDe: (d) => d.documentoId,
      claseDe: (d) => d.tipo,
      anotar: (usuario, d, clave) => {
        const escrito = anotarOperacionDeDinero({
          usuarioId: usuario,
          tipo: d.tipo,
          clave,
          operacionId: d.operacionId,
          documentoId: d.documentoId,
          pagoIds: d.pagoIds,
        });
        // Solo lo que devuelve dinero de caja exige el diario (DEC-196).
        return d.pagoIds.length > 0 ? escrito : undefined;
      },
      exigeDiario: (d) => d.pagoIds.length > 0,
      renovarLatido: renovarLatidoDeDinero,
      sinResolver: (u, doc) => dineroSinResolver(u, doc).map(aEntrada),
      deOtraPestana: (u, doc) => dineroDeOtraPestana(u, doc).map(aEntrada),
      tomar: tomarOperacionDeDinero,
      resolver: resolverOperacionDeDinero,
      intervaloDelLatidoMs: INTERVALO_DEL_LATIDO_MS,
    });
  }
}

const aEntrada = (e: EntradaDeDiarioDeDinero): EntradaConDatos<DatosDeOperacion> => ({
  id: e.operacionId,
  dueno: e.dueno,
  clave: e.clave,
  latido: e.latido,
  enviadoEn: e.enviadoEn,
  datos: {
    tipo: e.tipo,
    operacionId: e.operacionId,
    documentoId: e.documentoId,
    pagoIds: e.pagoIds,
  },
});

/** Los motivos activos de un tipo del catálogo `motivos` (IT-042). Sin ninguno la pantalla lo dice y no deja enviar: no se inventan. */
export class MotivosDeVenta {
  readonly lista = signal<readonly MotivoDeVentas[]>([]);
  readonly error = signal<ErrorDeApi | null>(null);
  readonly cargado = signal(false);
  readonly sinMotivos = computed(
    () => this.cargado() && this.error() === null && this.lista().length === 0,
  );

  constructor(
    private readonly leerMotivos: (
      tipo: string,
    ) => Promise<ResultadoApi<readonly MotivoDeVentas[]>>,
    private readonly tipo: string,
  ) {
    void this.leer();
  }

  async leer(): Promise<void> {
    const r = await this.leerMotivos(this.tipo);
    this.cargado.set(true);
    if (r.ok) {
      this.lista.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }
}
