import { ChangeDetectionStrategy, Component, computed, input, model, signal } from '@angular/core';
import { LucideDynamicIcon, LucideMinus, LucidePlus } from '@lucide/angular';

export type TamanoContador = 'tactil' | 'compacto';

let siguiente = 0;

/**
 * Contador de cantidades (diseno-interfaz.md §4): botones − y + con un `input type="number"` al
 * centro. Táctil (44 px) o compacto (28 px).
 *
 * - `minimo` (0 por omisión), `maximo` (`null` es sin tope) y `paso` (1). Los botones se
 *   deshabilitan en el límite y las flechas del teclado del campo respetan el mismo paso.
 * - El valor escrito se valida al confirmar (Enter o al salir del campo): un número fuera de rango
 *   se corrige al límite más cercano y un texto que no es número vuelve al valor anterior; en
 *   ambos casos se muestra un mensaje que dice qué pasó.
 * - Los cambios que hace el propio contador siempre quedan dentro del rango; un valor puesto desde
 *   fuera con `[(valor)]` no se corrige hasta que el usuario lo cambie.
 *
 * Ejemplo: `<ui-contador etiqueta="Cantidad" [(valor)]="cantidad" [minimo]="1" [maximo]="99" />`
 */
@Component({
  selector: 'ui-contador',
  imports: [LucideDynamicIcon],
  templateUrl: './contador.html',
  styleUrl: './contador.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[attr.data-tamano]': 'tamano()' },
})
export class Contador {
  /** Nombre accesible del campo y de los botones («Cantidad»). */
  readonly etiqueta = input.required<string>();
  readonly valor = model(0);
  readonly minimo = input(0);
  readonly maximo = input<number | null>(null);
  readonly paso = input(1);
  readonly tamano = input<TamanoContador>('tactil');
  readonly deshabilitado = input(false);

  private readonly numero = siguiente++;
  protected readonly idMensaje = `ui-contador-mensaje-${this.numero}`;
  protected readonly iconoMenos = LucideMinus;
  protected readonly iconoMas = LucidePlus;
  protected readonly mensaje = signal('');
  protected readonly enMinimo = computed(() => this.valor() <= this.minimo());
  protected readonly enMaximo = computed(() => {
    const tope = this.maximo();
    return tope !== null && this.valor() >= tope;
  });

  protected disminuir(): void {
    this.fijar(this.valor() - this.paso());
    this.mensaje.set('');
  }

  protected aumentar(): void {
    this.fijar(this.valor() + this.paso());
    this.mensaje.set('');
  }

  /** Confirma lo escrito: lo valida y deja en el campo el valor definitivo. */
  protected confirmar(evento: Event): void {
    const campo = evento.target as HTMLInputElement;
    const texto = campo.value.trim();
    const escrito = texto === '' ? Number.NaN : Number(texto);
    const minimo = this.minimo();
    const maximo = this.maximo();
    if (!Number.isFinite(escrito)) {
      this.mensaje.set(`Escribe un número válido. Se conservó ${this.valor()}.`);
    } else if (escrito < minimo) {
      this.mensaje.set(`El mínimo es ${minimo}. Se ajustó a ${minimo}.`);
      this.fijar(minimo);
    } else if (maximo !== null && escrito > maximo) {
      this.mensaje.set(`El máximo es ${maximo}. Se ajustó a ${maximo}.`);
      this.fijar(maximo);
    } else {
      this.mensaje.set('');
      this.fijar(escrito);
    }
    campo.value = String(this.valor());
  }

  protected alPulsarEnter(evento: Event): void {
    evento.preventDefault();
    this.confirmar(evento);
  }

  private fijar(candidato: number): void {
    const maximo = this.maximo();
    let n = Math.max(this.minimo(), candidato);
    if (maximo !== null) n = Math.min(maximo, n);
    this.valor.set(this.redondear(n));
  }

  /** Evita 0.1 + 0.2 = 0.30000000000000004 con pasos decimales. */
  private redondear(n: number): number {
    const decimales = Math.max(
      this.decimalesDe(this.paso()),
      this.decimalesDe(this.minimo()),
      this.decimalesDe(n),
    );
    return Number(n.toFixed(Math.min(decimales, 10)));
  }

  private decimalesDe(n: number): number {
    const texto = String(n);
    return texto.includes('.') && !texto.includes('e') ? texto.split('.')[1].length : 0;
  }
}
