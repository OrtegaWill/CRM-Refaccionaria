import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  input,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { ENTORNO, SesionServicio, formatearFecha, formatearFechaHora, tienePermiso } from '@nucleo';
import { ControlServicio, EstadoDeRespaldo } from '@nucleo/control';
import { Insignia, TonoInsignia } from '@ui';
import type { EstatusDeBarra } from './estatus-de-barra';
import { PERMISO_RESPALDO } from '../administracion/compartido/permisos';

/** Cada cuánto se vuelve a consultar el estado del respaldo (SPEC-CORE-002 §8). */
export const INTERVALO_RESPALDO_MS = 15 * 60_000;

interface Presentacion {
  readonly tono: TonoInsignia;
  readonly texto: string;
  /** Detalle para quien pasa el puntero o lee la etiqueta. */
  readonly detalle: string;
}

interface PresentacionDeTareas extends Presentacion {
  /** Una frase por tarea, para la lista que se abre. */
  readonly renglones: readonly string[];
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
export function presentarTareas(e: EstadoDeRespaldo | null): PresentacionDeTareas | null {
  const fallas = e?.tareasFallidas ?? [];
  if (!fallas.length) return null;
  const renglones = fallas.map(
    (f) =>
      `${f.tarea}: falló el ${formatearFechaHora(f.falloEn)}` +
      (f.detalle ? ` (${f.detalle})` : '') +
      '.',
  );
  return {
    tono: 'peligro',
    texto: fallas.length === 1 ? '1 tarea con falla' : `${fallas.length} tareas con falla`,
    detalle: `${renglones.join(' ')} Avisa al administrador.`,
    renglones,
  };
}

/** Aviso del certificado del servidor, solo en amarillo o rojo (DEC-212, N-04); el semáforo lo decide el servidor. */
export function presentarCertificado(e: EstadoDeRespaldo | null): Presentacion | null {
  const c = e?.certificado;
  if (!c || c.semaforo === 'verde') return null;
  const vencido = c.semaforo === 'rojo';
  return {
    tono: vencido ? 'peligro' : 'advertencia',
    texto: vencido ? 'Certificado vencido' : 'Certificado por vencer',
    detalle:
      `El certificado del servidor ${vencido ? 'venció' : 'vence'} el ${formatearFecha(c.venceEn)}. ` +
      'Vuelva a correr el instalador con los datos de siempre (LEEME del instalador, “Vigencia y renovación”).',
  };
}

/**
 * Semáforo del respaldo en la barra superior (IT-020, alcance 9; SPEC-CORE-002 §5.1 y §8). Solo se
 * dibuja con la bandera `core002` y el permiso `core.respaldo.consultar`. Se consulta al abrir la
 * sesión y cada 15 minutos; en rojo si el respaldo falló o tiene más de 24 horas (lo dice el servidor).
 * Si la consulta falla, no inventa un color: muestra «sin dato».
 * Junto a él, y con la misma consulta, avisa de las tareas programadas que siguen fallando (IT-147) y
 * del certificado del servidor por vencer o vencido (IT-268, N-04).
 */
@Component({
  selector: 'app-indicador-respaldo',
  imports: [Insignia],
  template: `
    @if (visible()) {
      @if (!ocultos().includes('respaldo')) {
        <ui-insignia
          data-respaldo
          [attr.data-semaforo]="estado()?.semaforo ?? 'sin-dato'"
          [attr.title]="p().detalle"
          [tono]="p().tono"
          [texto]="p().texto"
        />
      }
      @if (tareas(); as t) {
        @if (!ocultos().includes('tareas')) {
          <details data-tareas #d>
            <summary #s [attr.title]="t.detalle" (keydown.escape)="cerrar($event, d, s)">
              <ui-insignia [tono]="t.tono" [texto]="t.texto" />
            </summary>
            <div class="detalle">
              <ul>
                @for (r of t.renglones; track $index) {
                  <li>{{ r }}</li>
                }
              </ul>
              <p>Avisa al administrador.</p>
            </div>
          </details>
        }
      }
      @if (certificado(); as c) {
        @if (!ocultos().includes('certificado')) {
          <details data-certificado #dc>
            <summary #sc [attr.title]="c.detalle" (keydown.escape)="cerrar($event, dc, sc)">
              <ui-insignia [tono]="c.tono" [texto]="c.texto" />
            </summary>
            <div class="detalle">
              <p>{{ c.detalle }}</p>
            </div>
          </details>
        }
      }
    }
  `,
  styles: `
    details {
      display: inline-block;
      position: relative;
    }
    summary {
      cursor: pointer;
      list-style: none;
    }
    .detalle {
      position: absolute;
      right: 0;
      z-index: 10;
      width: max-content;
      max-width: min(32rem, 90vw);
      padding: var(--space-3);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: var(--surface);
      color: var(--text);
      font: var(--text-small);
    }
    ul {
      margin: 0;
      padding-left: var(--space-4);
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
  protected readonly certificado = computed(() => presentarCertificado(this.estado()));
  /** Los que el cascarón pasa a «Más» (DEC-320 g): aquí no se pintan. */
  readonly ocultos = input<readonly string[]>([]);
  /** Los estatus que este componente tiene ahora, en el orden de la barra. */
  readonly estatus = computed<readonly EstatusDeBarra[]>(() => {
    if (!this.visible()) return [];
    const p = this.p();
    const t = this.tareas();
    const c = this.certificado();
    return [
      { clave: 'respaldo', texto: p.texto, tono: p.tono, detalle: p.detalle },
      ...(t ? [{ clave: 'tareas', texto: t.texto, tono: t.tono, detalle: t.detalle }] : []),
      ...(c ? [{ clave: 'certificado', texto: c.texto, tono: c.tono, detalle: c.detalle }] : []),
    ];
  });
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

  protected cerrar(evento: Event, detalle: HTMLDetailsElement, resumen: HTMLElement): void {
    if (!detalle.open) return;
    evento.stopPropagation();
    detalle.open = false;
    resumen.focus();
  }

  private async consultar(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.api.consultarRespaldo();
    if (mia !== this.consulta) return;
    this.estado.set(r.ok ? r.valor : null);
  }
}
