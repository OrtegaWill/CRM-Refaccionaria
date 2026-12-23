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
    <ui-campo [etiqueta]="etiqueta()" [(valor)]="valor" marcador="AAAA-MM-DD" [error]="error()">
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
