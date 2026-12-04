import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { ENTORNO, SesionServicio, formatearFechaHora, tienePermiso } from '@nucleo';
import { ControlServicio, EstadoDeRespaldo } from '@nucleo/control';
import { Insignia, TonoInsignia } from '@ui';
import { PERMISO_RESPALDO } from '../administracion/compartido/permisos';

/** Cada cuánto se vuelve a consultar el estado del respaldo (SPEC-CORE-002 §8). */
export const INTERVALO_RESPALDO_MS = 15 * 60_000;

interface Presentacion {
  readonly tono: TonoInsignia;
  readonly texto: string;
  /** Detalle para quien pasa el puntero o lee la etiqueta. */
  readonly detalle: string;
}

/** Cómo se ve el estado del respaldo: siempre con texto, nunca solo color (diseno-interfaz.md §8). */
export function presentarRespaldo(e: EstadoDeRespaldo | null): Presentacion {
  if (!e)
    return {
      tono: 'neutra',
      texto: 'Respaldo sin dato',
      detalle: 'No se pudo consultar el respaldo.',
    };
  const ultimo = e.ultimoRespaldoEn
    ? `Último respaldo: ${formatearFechaHora(e.ultimoRespaldoEn)}.`
    : 'Todavía no hay respaldos.';
  const disco =
    e.discoUsoPorcentaje === null || e.discoUsoPorcentaje === undefined
      ? ''
      : ` Disco al ${e.discoUsoPorcentaje} %.`;
  if (e.semaforo === 'verde')
    return { tono: 'correcto', texto: 'Respaldo al día', detalle: ultimo + disco };
  const texto =
    e.resultado === 'fallido'
      ? 'Respaldo fallido'
      : e.resultado === 'sin-respaldo'
        ? 'Sin respaldo'
        : 'Respaldo atrasado';
  return { tono: 'peligro', texto, detalle: ultimo + disco + ' Avisa al administrador.' };
}

/** Aviso de tareas programadas que siguen fallando; `null` si no hay ninguna (CP-CORE-56). */
export function presentarTareas(e: EstadoDeRespaldo | null): Presentacion | null {
  const fallas = e?.tareasFallidas ?? [];
  if (!fallas.length) return null;
  const lista = fallas
    .map(
      (f) =>
        `${f.tarea}: falló el ${formatearFechaHora(f.falloEn)}` +
        (f.detalle ? ` (${f.detalle})` : '') +
        '.',
    )
    .join(' ');
  return {
    tono: 'peligro',
    texto: fallas.length === 1 ? '1 tarea con falla' : `${fallas.length} tareas con falla`,
    detalle: `${lista} Avisa al administrador.`,
  };
}

/**
 * Semáforo del respaldo en la barra superior (IT-020, alcance 9; SPEC-CORE-002 §5.1 y §8). Solo se
 * dibuja con la bandera `core002` y el permiso `core.respaldo.consultar`. Se consulta al abrir la
 * sesión y cada 15 minutos; en rojo si el respaldo falló o tiene más de 24 horas (lo dice el servidor).
 * Si la consulta falla, no inventa un color: muestra «sin dato».
 * Junto a él, y con la misma consulta, avisa de las tareas programadas que siguen fallando (IT-147).
 */
@Component({
  selector: 'app-indicador-respaldo',
  imports: [Insignia],
  template: `
    @if (visible()) {
      <ui-insignia
        data-respaldo
        [attr.data-semaforo]="estado()?.semaforo ?? 'sin-dato'"
        [attr.title]="p().detalle"
        [tono]="p().tono"
        [texto]="p().texto"
      />
      @if (tareas(); as t) {
        <ui-insignia data-tareas [attr.title]="t.detalle" [tono]="t.tono" [texto]="t.texto" />
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IndicadorRespaldo {
  private readonly api = inject(ControlServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly encendida = inject(ENTORNO).banderas?.core002 === true;

  protected readonly estado = signal<EstadoDeRespaldo | null>(null);
  protected readonly visible = computed(
    () => this.encendida && tienePermiso(this.sesion.permisos(), PERMISO_RESPALDO),
  );
  protected readonly p = computed(() => presentarRespaldo(this.estado()));
  protected readonly tareas = computed(() => presentarTareas(this.estado()));
  private consulta = 0;

  constructor() {
    const destino = inject(DestroyRef);
    effect((alLimpiar) => {
      // Con el cambio de contraseña obligatorio pendiente el servidor niega la consulta: se espera a que termine y
      // entonces se consulta (IT-029): si no, el semáforo quedaba en «sin dato» hasta 15 minutos.
      if (!this.visible() || this.sesion.debeCambiarContrasena()) return;
      untracked(() => void this.consultar());
      const reloj = setInterval(() => void this.consultar(), INTERVALO_RESPALDO_MS);
      alLimpiar(() => clearInterval(reloj));
    });
    destino.onDestroy(() => this.consulta++);
  }

  private async consultar(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.api.consultarRespaldo();
    if (mia !== this.consulta) return;
    this.estado.set(r.ok ? r.valor : null);
  }
}
