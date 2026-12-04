import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { esMayor } from '@nucleo/comun/decimal';
import { Boton, Campo } from '@ui';
import { capturaDeLaSesion } from './captura-sesion';
import { aCantidad, aCosto, errorDeCantidad } from './comun-inv';

interface Linea {
  readonly id: number;
  readonly codigo: string;
  readonly cantidad: string;
  readonly costo: string;
}

interface ErroresDeLinea {
  readonly codigo: string | null;
  readonly cantidad: string | null;
  readonly costo: string | null;
}

const SIN_ERRORES: ErroresDeLinea = { codigo: null, cantidad: null, costo: null };

/** Distingue dos archivos armados con el mismo tamaño: cada uno es una captura distinta (otra clave de idempotencia). */
let armados = 0;

const celda = (t: string): string => (/[",;]/.test(t) ? `"${t.replaceAll('"', '""')}"` : t);

function revisar(l: Linea): ErroresDeLinea {
  const n = aCantidad(l.cantidad);
  return {
    codigo: l.codigo.trim() ? null : 'Escribe el código del producto.',
    cantidad:
      n === null || !esMayor(n, 0)
        ? errorDeCantidad(l.cantidad, 'La cantidad debe ser mayor que cero.')
        : null,
    costo:
      aCosto(l.costo) === null
        ? errorDeCantidad(l.costo, 'Escribe el costo unitario (hasta cuatro decimales).')
        : null,
  };
}

/**
 * Captura a mano de la existencia inicial de pocos productos (IT-080; SPEC-INV-001 §5.1). No tiene ruta propia en el
 * servidor: arma el mismo CSV de la plantilla (`codigo,cantidad,costo_unitario`, DEC-129 punto 5), con los números tal
 * como se escribieron, y lo entrega a la pantalla, que lo simula y lo aplica como cualquier archivo. La línea N de aquí
 * es la fila N + 1 del archivo; por eso toda línea mostrada se envía.
 */
@Component({
  selector: 'app-captura-apertura',
  imports: [Boton, Campo],
  template: `
    <section class="seccion" aria-labelledby="titulo-captura-apertura">
      <h3 id="titulo-captura-apertura">Capturar a mano</h3>
      <p class="texto">Para pocos productos: escribe una línea por producto, sin usar archivo.</p>
      @for (l of lineas(); track l.id; let i = $index) {
        <div
          class="rejilla"
          role="group"
          [attr.aria-label]="'Línea ' + (i + 1)"
          [attr.data-linea]="i + 1"
        >
          <ui-campo
            data-campo="codigo"
            [etiqueta]="'Código, línea ' + (i + 1)"
            [valor]="l.codigo"
            [error]="errores().get(l.id)?.codigo ?? null"
            [deshabilitado]="bloqueada()"
            (keydown.enter)="preparar()"
            (valorChange)="cambiar(l.id, { codigo: $event })"
          />
          <ui-campo
            data-campo="cantidad"
            [etiqueta]="'Cantidad, línea ' + (i + 1)"
            [valor]="l.cantidad"
            [error]="errores().get(l.id)?.cantidad ?? null"
            [deshabilitado]="bloqueada()"
            (keydown.enter)="preparar()"
            (valorChange)="cambiar(l.id, { cantidad: $event })"
          />
          <ui-campo
            data-campo="costo"
            [etiqueta]="'Costo unitario, línea ' + (i + 1)"
            [valor]="l.costo"
            [error]="errores().get(l.id)?.costo ?? null"
            [deshabilitado]="bloqueada()"
            (keydown.enter)="preparar()"
            (valorChange)="cambiar(l.id, { costo: $event })"
          />
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-quitar-linea
            [attr.aria-label]="'Quitar la línea ' + (i + 1)"
            [disabled]="bloqueada()"
            (click)="quitar(l.id)"
          >
            Quitar
          </button>
        </div>
      }
      <div class="acciones">
        <button
          #agregarBoton
          uiBoton
          type="button"
          data-agregar-linea
          [disabled]="bloqueada()"
          (click)="agregar()"
        >
          Agregar línea
        </button>
        @if (lineas().length) {
          <button
            uiBoton
            type="button"
            data-simular-captura
            [disabled]="bloqueada()"
            (click)="preparar()"
          >
            Simular líneas
          </button>
        }
      </div>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CapturaDeApertura {
  /** Mientras se envía, o hay un envío por confirmar, no se edita nada. */
  readonly bloqueada = input(false);
  /** Las líneas están completas: este es su archivo. */
  readonly lista = output<File>();
  /** Algo cambió: el archivo entregado antes ya no vale. */
  readonly cambio = output<void>();

  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly agregarBoton = viewChild<unknown, ElementRef<HTMLButtonElement>>(
    'agregarBoton',
    { read: ElementRef },
  );
  private readonly documento = inject(DOCUMENT);
  private siguiente = 1;
  /** Quien tenía el foco al pedir la simulación: al bloquearse, el navegador se lo quita. */
  private volverA: HTMLElement | null = null;
  protected readonly lineas = signal<readonly Linea[]>([]);
  protected readonly errores = signal<ReadonlyMap<number, ErroresDeLinea>>(new Map());

  constructor() {
    capturaDeLaSesion(
      () => this.lineas().length > 0,
      () => this.vaciar(),
    );
    effect(() => {
      if (this.bloqueada()) return;
      const antes = this.volverA;
      if (!antes) return;
      this.volverA = null;
      afterNextRender(
        () => {
          const activo = this.documento.activeElement;
          if (!activo || activo === this.documento.body) antes.focus();
        },
        { injector: this.injector },
      );
    });
  }

  vaciar(): void {
    this.lineas.set([]);
    this.errores.set(new Map());
  }

  protected agregar(): void {
    this.lineas.update((l) => [
      ...l,
      { id: this.siguiente++, codigo: '', cantidad: '', costo: '' },
    ]);
    this.cambio.emit();
    const numero = this.lineas().length;
    afterNextRender(
      () =>
        this.anfitrion.nativeElement
          .querySelector<HTMLInputElement>(`[data-linea="${numero}"] input`)
          ?.focus(),
      { injector: this.injector },
    );
  }

  protected quitar(id: number): void {
    this.lineas.update((l) => l.filter((x) => x.id !== id));
    this.cambio.emit();
    this.agregarBoton()?.nativeElement.focus();
  }

  protected cambiar(id: number, parte: Partial<Linea>): void {
    this.lineas.update((l) => l.map((x) => (x.id === id ? { ...x, ...parte } : x)));
    this.errores.update((e) => new Map(e).set(id, SIN_ERRORES));
    this.cambio.emit();
  }

  protected preparar(): void {
    if (this.bloqueada()) return;
    const lineas = this.lineas();
    const errores = new Map(lineas.map((l) => [l.id, revisar(l)]));
    this.errores.set(errores);
    const hayError = [...errores.values()].some((e) => e.codigo || e.cantidad || e.costo);
    if (!lineas.length || hayError) return;
    const filas = lineas.map((l) =>
      [l.codigo, l.cantidad, l.costo].map((t) => celda(t.trim())).join(','),
    );
    const activo = this.documento.activeElement as HTMLElement | null;
    this.volverA = activo && this.anfitrion.nativeElement.contains(activo) ? activo : null;
    const texto = ['codigo,cantidad,costo_unitario', ...filas, ''].join('\r\n');
    this.lista.emit(
      new File([texto], 'existencia-capturada.csv', { type: 'text/csv', lastModified: ++armados }),
    );
  }
}
