import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { Campo } from '@ui';
import { esFecha } from '../../inventarios/comun-inv';

/**
 * Campo de fecha `AAAA-MM-DD` (diseño 2026-12, pedido de Will): se escribe a mano o se elige en el calendario del
 * navegador o del celular con el botón de la derecha. El valor es siempre el texto `AAAA-MM-DD`; quien lo usa valida y
 * pasa el `error`. El botón va encima del extremo derecho del campo; una fecha `AAAA-MM-DD` no llega hasta él.
 */
@Component({
  selector: 'app-campo-fecha',
  imports: [Campo],
  template: `
    <ui-campo
      [etiqueta]="etiqueta()"
      [(valor)]="valor"
      marcador="AAAA-MM-DD"
      [error]="error()"
      [deshabilitado]="deshabilitado()"
    >
      <label sufijo class="calendario" [attr.title]="'Elegir ' + nombre() + ' en el calendario'">
        <!-- Icono de calendario en línea: no carga la librería de iconos en el paquete inicial. -->
        <svg
          viewBox="0 0 24 24"
          width="1.1em"
          height="1.1em"
          fill="none"
          stroke="currentColor"
          stroke-width="2"
          stroke-linecap="round"
          stroke-linejoin="round"
          aria-hidden="true"
        >
          <path d="M8 2v4" />
          <path d="M16 2v4" />
          <rect width="18" height="18" x="3" y="4" rx="2" />
          <path d="M3 10h18" />
        </svg>
        <input
          type="date"
          data-calendario
          [disabled]="deshabilitado()"
          [attr.aria-label]="'Elegir ' + nombre() + ' en el calendario'"
          [value]="paraCalendario()"
          (click)="abrir($event)"
          (change)="elegir($event)"
        />
      </label>
    </ui-campo>
  `,
  styleUrl: './campo-fecha.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CampoFecha {
  readonly etiqueta = input.required<string>();
  readonly valor = model('');
  readonly error = input<string | null>(null);
  /** Mientras se guarda (o el formulario está congelado), ni se escribe ni se abre el calendario. */
  readonly deshabilitado = input(false);

  /** «Desde (AAAA-MM-DD)» → «desde»: para el nombre del botón. */
  protected readonly nombre = computed(() =>
    this.etiqueta()
      .replace(/\s*\(.*\)\s*$/, '')
      .toLowerCase(),
  );
  /** El calendario solo recibe una fecha real; con texto a medias abre en hoy. */
  protected readonly paraCalendario = computed(() =>
    esFecha(this.valor()) ? this.valor().trim() : '',
  );

  /** En computadora, un clic en cualquier parte del botón abre el calendario (no solo en su icono). */
  protected abrir(e: Event): void {
    const el = e.target as HTMLInputElement & { showPicker?: () => void };
    try {
      el.showPicker?.();
    } catch {
      // Sin gesto válido o sin soporte: el navegador abre el suyo.
    }
  }

  protected elegir(e: Event): void {
    this.valor.set((e.target as HTMLInputElement).value);
  }
}

/** Errores de un periodo «Desde»–«Hasta» escrito como `AAAA-MM-DD` (diseño 2026-12, pedido de Will). */
export interface ErroresDePeriodo {
  readonly desde: string | null;
  readonly hasta: string | null;
  /** Ambas vacías o fechas reales, en orden y, si se pide, sin pasar de hoy: se puede consultar. */
  readonly valido: boolean;
  /** Aviso corto para la lista cuando no se puede consultar. */
  readonly aviso: string;
}

const FORMATO = 'Escribe una fecha real como AAAA-MM-DD o elígela en el calendario.';

/** Mientras se escribe no se marca error: solo con 10 caracteres o más, o con algo que no sea número o guion. */
function malEscrita(texto: string): boolean {
  const t = texto.trim();
  return !!t && (t.length >= 10 || /[^\d-]/.test(t)) && !esFecha(t);
}

/**
 * Valida un periodo: cada fecha vacía o real, «Hasta» no antes de «Desde» y, con `hoy`, ninguna posterior a hoy. Los
 * errores van junto a cada campo; `valido` dice si se puede consultar (una fecha a medias tampoco consulta).
 */
export function validarPeriodo(
  desde: string,
  hasta: string,
  hoy?: string | null,
): ErroresDePeriodo {
  const d = desde.trim();
  const h = hasta.trim();
  const futura = (f: string) => !!hoy && esFecha(f) && f > hoy;
  const errorDesde = malEscrita(d)
    ? FORMATO
    : futura(d)
      ? `«Desde» no puede ser después de hoy (${hoy}).`
      : null;
  const errorHasta = malEscrita(h)
    ? FORMATO
    : futura(h)
      ? `«Hasta» no puede ser después de hoy (${hoy}).`
      : h && d && esFecha(d) && esFecha(h) && h < d
        ? '«Hasta» no puede ser antes de «Desde». Corrige una de las dos.'
        : null;
  const completas = (!d || esFecha(d)) && (!h || esFecha(h));
  const valido = completas && !errorDesde && !errorHasta;
  const aviso = errorHasta?.startsWith('«Hasta» no puede ser antes')
    ? '«Hasta» no puede ser antes de «Desde».'
    : errorDesde?.includes('después de hoy') || errorHasta?.includes('después de hoy')
      ? 'Las fechas no pueden ser posteriores a hoy.'
      : 'Escribe las fechas como AAAA-MM-DD.';
  return { desde: errorDesde, hasta: errorHasta, valido, aviso };
}
