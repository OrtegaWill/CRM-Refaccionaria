import { ChangeDetectionStrategy, Component, computed, inject, input, model } from '@angular/core';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import type { ImporteDeForma } from '@nucleo/pos';
import { Aviso, Boton, Campo } from '@ui';
import { FormasDePago, MENSAJE_SIN_FORMAS_DE_PAGO } from './catalogos-pos';

/**
 * Lo declarado por forma de pago, a ciegas (FR-POS-007; SPEC-POS-001 §5.1): quien cuenta no ve cuánto debería haber. Las
 * formas que no se llenan se toman como cero (el servidor las completa); un importe lleva dos decimales y punto, sin coma.
 * Esta pieza solo captura: no recibe ni conoce lo esperado.
 */
@Component({
  selector: 'app-declaracion',
  imports: [Aviso, Boton, Campo],
  template: `
    @if (formas.error(); as e) {
      <ui-aviso tono="peligro" data-error-formas>
        {{ e.mensaje }}
        <button uiBoton type="button" data-reintentar-formas (click)="formas.recargar()">
          Reintentar
        </button>
      </ui-aviso>
    } @else if (formas.sinFormas()) {
      <ui-aviso tono="advertencia" data-sin-formas>
        {{ sinFormas }}
        <button uiBoton type="button" data-reintentar-formas (click)="formas.recargar()">
          Volver a consultar
        </button>
      </ui-aviso>
    } @else {
      <div class="renglones" data-declaracion>
        @for (f of formas.lista(); track f.clave) {
          <ui-campo
            [etiqueta]="'Contado en ' + f.descripcion"
            [valor]="textos()[f.clave] ?? ''"
            [error]="errores()[f.clave] ?? null"
            (valorChange)="fijar(f.clave, $event)"
          />
        }
      </div>
    }
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Declaracion {
  protected readonly formas = inject(FormasDePago);
  protected readonly sinFormas = MENSAJE_SIN_FORMAS_DE_PAGO;
  /** Lo escrito por forma de pago (clave → texto). */
  readonly textos = model<Readonly<Record<string, string>>>({});
  readonly mostrarErrores = input(false);

  constructor() {
    void this.formas.asegurar();
  }

  protected readonly errores = computed(() => {
    const e: Record<string, string> = {};
    if (!this.mostrarErrores()) return e;
    for (const [k, t] of Object.entries(this.textos())) {
      if (t.trim() !== '' && leerImporte(t) === null)
        e[k] = t.includes(',')
          ? MENSAJE_COMA
          : 'Escribe el importe con punto decimal y dos decimales como máximo.';
    }
    return e;
  });

  protected fijar(clave: string, texto: string): void {
    this.textos.update((m) => ({ ...m, [clave]: texto }));
  }
}

/**
 * En el formulario de una declaración, Enter no envía (diseno-interfaz.md §5): pasa al campo siguiente y solo envía el
 * botón. Un envío implícito declararía en cero lo que todavía no se ha contado.
 */
export function enterPasaAlSiguiente(evento: KeyboardEvent): void {
  const campo = evento.target;
  if (evento.key !== 'Enter' || !(campo instanceof HTMLInputElement)) return;
  evento.preventDefault();
  const campos = [
    ...(campo.form?.querySelectorAll<HTMLInputElement>('input:not(:disabled)') ?? []),
  ];
  campos[campos.indexOf(campo) + 1]?.focus();
}

/** ¿Está bien lo escrito? `null` si alguna forma tiene un importe mal escrito. Vacío es cero. */
export function declaradoDe(
  formas: readonly { clave: string }[],
  textos: Readonly<Record<string, string>>,
): ImporteDeForma[] | null {
  const salida: ImporteDeForma[] = [];
  for (const f of formas) {
    const t = (textos[f.clave] ?? '').trim();
    if (t === '') {
      salida.push({ formaPagoId: f.clave, importe: 0 });
      continue;
    }
    const n = leerImporte(t);
    if (n === null) return null;
    salida.push({ formaPagoId: f.clave, importe: n });
  }
  return salida;
}
