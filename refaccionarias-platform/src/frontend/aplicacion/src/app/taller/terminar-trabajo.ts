import { computed, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { ActividadesServicio } from './actividades.servicio';
import type { FaltaParaTerminar, TrabajoTerminado } from './actividades.tipos';
import { sinServidor } from './sin-conexion';

export const CODIGO_TRABAJO_INCOMPLETO = 'tal.orden.trabajo_incompleto';
export const CODIGO_PERMISO_DENEGADO = 'core.permiso.denegado';
export const MENSAJE_SOLO_RESPONSABLE =
  'Termina el trabajo el técnico responsable de la orden o el jefe de taller.';
export const MENSAJE_TERMINADO =
  'El trabajo quedó terminado: la orden pasó a control de calidad.';

const veces = (n: number, uno: string, varios: string) => (n === 1 ? `1 ${uno}` : `${n} ${varios}`);

/** Cada condición del 422 `tal.orden.trabajo_incompleto` (SPEC-TAL-003 §6.1 punto 8) en una frase. */
export function faltaLegible(f: FaltaParaTerminar): string {
  const lineas = f.lineas?.length ?? 0;
  const actividades = f.actividades?.length ?? 0;
  switch (f.condicion) {
    case 'actividades-abiertas':
      return `Hay ${veces(actividades, 'actividad sin terminar', 'actividades sin terminar')} (pendiente, en curso o en pausa).`;
    case 'mano-obra-sin-realizar':
      return `Hay ${veces(lineas, 'línea de mano de obra autorizada sin realizar', 'líneas de mano de obra autorizadas sin realizar')}.`;
    case 'refaccion-pendiente':
      return `Hay ${veces(lineas, 'refacción autorizada pendiente de entregar', 'refacciones autorizadas pendientes de entregar')}.`;
    case 'complementario-pendiente':
      return 'Hay trabajo adicional por autorizar: la orden no pasa a calidad esperándolo.';
    default:
      return `Condición pendiente: ${f.condicion}.`;
  }
}

function faltasDe(cuerpo?: Readonly<Record<string, unknown>>): readonly string[] {
  const detalle = cuerpo?.['detalle'];
  if (!Array.isArray(detalle)) return [];
  return detalle
    .filter((d): d is FaltaParaTerminar => typeof (d as FaltaParaTerminar)?.condicion === 'string')
    .map(faltaLegible);
}

/**
 * «Terminar el trabajo» de la ficha (IT-601; SPEC-TAL-003 §5.1 y §6.1 punto 8, transición 12 `en_proceso` →
 * `en_control_calidad`). Una sola petición con `{ version }`; la clave sale de un `IntentoLogico`: el reintento del mismo
 * cuerpo (sin red o falla del servidor) repite la clave, y una versión nueva es otro intento. Sin diálogo: no es
 * irreversible (calidad «No pasa» la regresa, SPEC-TAL-004 transición 13; `diseno-interfaz.md` §5).
 */
export class TerminarTrabajo {
  private readonly api = inject(ActividadesServicio);
  private readonly intento = new IntentoLogico();
  private readonly _enviando = signal(false);

  readonly sinServidor = sinServidor();
  readonly enviando = this._enviando.asReadonly();
  readonly bloqueado = computed(() => this._enviando() || this.sinServidor());
  readonly error = signal<string | null>(null);
  readonly faltas = signal<readonly string[]>([]);
  readonly hecho = signal(false);

  /** Devuelve la respuesta si la orden pasó a calidad; `null` si no salió, si ya había uno en vuelo o si falló. */
  async ejecutar(ordenId: string, version: number): Promise<TrabajoTerminado | null> {
    if (this.bloqueado()) return null;
    this._enviando.set(true);
    this.error.set(null);
    this.faltas.set([]);
    this.hecho.set(false);
    try {
      const r = await this.intento.ejecutar({ version }, (clave) =>
        this.api.terminarTrabajo(ordenId, version, clave),
      );
      if (r.ok) {
        this.hecho.set(true);
        return r.valor;
      }
      const e = r.error;
      if (e.codigo === CODIGO_TRABAJO_INCOMPLETO) this.faltas.set(faltasDe(e.cuerpo));
      this.error.set(
        e.clase === 'permiso' && e.codigo === CODIGO_PERMISO_DENEGADO
          ? MENSAJE_SOLO_RESPONSABLE
          : e.mensaje,
      );
      return null;
    } finally {
      this._enviando.set(false);
    }
  }

  limpiar(): void {
    this.error.set(null);
    this.faltas.set([]);
    this.hecho.set(false);
  }
}
