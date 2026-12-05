import { esMayor } from '@nucleo/comun/decimal';
import type { ErrorDeApi, ResultadoApi } from '@nucleo/ventas';
import type {
  CotizacionesServicio,
  Cotizacion,
  CotizacionPreparada,
  VentasServicio,
} from '@nucleo/ventas';
import { MENSAJES_COTIZACION } from '@nucleo/ventas';
import { guardarArchivo } from '../archivos/guardar-archivo';

/** Una línea cuyo precio de hoy ya no es el de la cotización. Los dos importes los dijo el servidor. */
export interface PrecioCambiado {
  readonly codigo: string;
  readonly nombre: string;
  readonly firme: number;
  readonly hoy: number;
}

export interface Faltante {
  readonly codigo: string;
  readonly nombre: string;
  readonly faltan: number;
}

/** Lo que la persona debe saber ANTES de convertir (IT-042, criterio 5; SPEC-VEN-002 §5.1). */
export interface AvisoDeConversion {
  readonly folio: string;
  readonly vigenteHasta: string;
  readonly vencida: boolean;
  readonly preciosCambiados: readonly PrecioCambiado[];
  /** No se pudo traer el precio de hoy: se dice, no se supone que no cambió. */
  readonly sinComparar: boolean;
  readonly faltantes: readonly Faltante[];
  readonly advertencias: readonly string[];
}

export type PreparacionDeConversion =
  | {
      readonly tipo: 'lista';
      readonly cotizacion: Cotizacion;
      readonly prep: CotizacionPreparada;
      readonly aviso: AvisoDeConversion;
    }
  | { readonly tipo: 'vencida'; readonly cotizacion: Cotizacion; readonly aviso: AvisoDeConversion }
  | { readonly tipo: 'error'; readonly error: ErrorDeApi };

/** La fecha local de la computadora, `AAAA-MM-DD`. El servidor sigue decidiendo con la fecha de la empresa. */
export function fechaLocalDeHoy(ahora = new Date()): string {
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${ahora.getFullYear()}-${dos(ahora.getMonth() + 1)}-${dos(ahora.getDate())}`;
}

const error = (codigo: string, clase: ErrorDeApi['clase'] = 'regla'): PreparacionDeConversion => ({
  tipo: 'error',
  error: { clase, codigo, mensaje: MENSAJES_COTIZACION[codigo] ?? codigo, recargar: false },
});

const diferente = (a: number, b: number): boolean => esMayor(a, b) || esMayor(b, a);

/**
 * Prepara convertir una cotización sin cambiar nada: la lee, pregunta al servidor (preparación sin efecto) y compara con
 * los precios de hoy. Una cotización vencida **no se convierte** sin que la persona lo sepa: se devuelve `vencida` y la
 * decisión es suya (cargar el mismo contenido con los precios de hoy). El precio que se usará es el que calcule el servidor
 * al cargar el ticket; aquí solo se muestra la diferencia.
 */
export async function prepararConversion(
  cotizaciones: CotizacionesServicio,
  ventas: VentasServicio,
  id: string,
  hoy: string,
): Promise<PreparacionDeConversion> {
  const leida = await cotizaciones.obtener(id);
  if (!leida.ok) return { tipo: 'error', error: leida.error };
  const cot = leida.valor;
  const base = { folio: cot.folio, vigenteHasta: cot.vigenteHasta };
  if (cot.estado === 'convertida' || cot.estado === 'perdida')
    return error('ven.cotizacion.transicion_invalida', 'conflicto');
  // `vigenteHasta` es un día sin hora (`DateOnly` en el servidor), inclusive: se compara como texto, sin pasar por zonas.
  const vencida = cot.estado === 'vencida' || cot.vigenteHasta.slice(0, 10) < hoy;
  const sinAviso = { preciosCambiados: [], sinComparar: false, faltantes: [], advertencias: [] };
  if (vencida)
    return { tipo: 'vencida', cotizacion: cot, aviso: { ...base, vencida: true, ...sinAviso } };

  const r = await cotizaciones.convertir(id);
  if (!r.ok) {
    if (r.error.codigo === 'ven.cotizacion.vencida')
      return { tipo: 'vencida', cotizacion: cot, aviso: { ...base, vencida: true, ...sinAviso } };
    return { tipo: 'error', error: r.error };
  }
  const prep = r.valor;
  const hoyCalc: ResultadoApi<{ lineas: readonly { precioAplicado: number }[] }> = await ventas
    .calcular({
      clienteId: prep.venta.clienteId,
      lineas: prep.venta.lineas.map((l) => ({
        lineaId: l.cotizacionLineaId,
        conceptoId: l.conceptoId,
        cantidad: l.cantidad,
      })),
    })
    .then((c) => (c.ok ? { ok: true as const, valor: c.valor } : c));
  const firmes = prep.calculo.lineas;
  const comparable = hoyCalc.ok && hoyCalc.valor.lineas.length === firmes.length;
  const cambiados: PrecioCambiado[] = [];
  if (comparable) {
    firmes.forEach((f, i) => {
      const h = hoyCalc.valor.lineas[i];
      if (h && diferente(f.precioAplicado, h.precioAplicado))
        cambiados.push({
          codigo: f.codigo,
          nombre: f.nombre,
          firme: f.precioAplicado,
          hoy: h.precioAplicado,
        });
    });
  }
  const faltantes = firmes
    .filter((l) => l.faltante !== undefined && esMayor(l.faltante.cantidad, 0))
    .map((l) => ({ codigo: l.codigo, nombre: l.nombre, faltan: l.faltante?.cantidad ?? 0 }));
  return {
    tipo: 'lista',
    cotizacion: cot,
    prep,
    aviso: {
      ...base,
      vencida: false,
      preciosCambiados: cambiados,
      sinComparar: !comparable,
      faltantes,
      advertencias: (prep.advertencias ?? []).map((a) => a.mensaje),
    },
  };
}

/** Baja el PDF guardado de la cotización; el servidor lo genera, aquí no se arma ningún documento. `null` si salió bien. */
export async function descargarPdfDeCotizacion(
  api: CotizacionesServicio,
  id: string,
  folio: string,
  documento: Document,
): Promise<ErrorDeApi | null> {
  const r = await api.pdf(id);
  if (!r.ok) return r.error;
  guardarArchivo(r.valor, `cotizacion-${folio}.pdf`, documento);
  return null;
}
