import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  output,
  viewChild,
} from '@angular/core';
import { Boton } from '@ui';

/**
 * Firma con el dedo en pantalla completa (SPEC-TAL-001 §6.1, punto 6): la usan la aceptación de la recepción y la
 * autorización del presupuesto. El trazo solo es posible con dedo o ratón; la vía por teclado es el archivo.
 */
@Component({
  selector: 'app-taller-firma',
  imports: [Boton],
  template: `
    <div
      class="firma"
      role="dialog"
      aria-modal="true"
      aria-label="Firma del cliente"
      (keydown.escape)="cancelar.emit()"
    >
      <canvas
        #lienzo
        data-lienzo
        tabindex="0"
        aria-label="Área de firma: dibuje con el dedo"
        (pointerdown)="empezar($event)"
        (pointermove)="trazar($event)"
        (pointerup)="terminar()"
        (pointercancel)="terminar()"
      ></canvas>
      <div class="acciones">
        <button uiBoton type="button" class="grande" data-borrar-firma (click)="borrarTrazo()">
          Borrar
        </button>
        <button uiBoton type="button" class="grande" data-cancelar-firma (click)="cancelar.emit()">
          Cancelar
        </button>
        <button
          uiBoton
          type="button"
          variante="primario"
          class="grande"
          data-guardar-firma
          (click)="guardar()"
        >
          Usar esta firma
        </button>
      </div>
    </div>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FirmaEnPantalla implements AfterViewInit, OnDestroy {
  readonly firmada = output<File>();
  readonly cancelar = output<void>();

  private readonly lienzo = viewChild.required<ElementRef<HTMLCanvasElement>>('lienzo');
  private dibujando = false;
  private espera: ReturnType<typeof setTimeout> | undefined;
  /** El disparador: al cerrar la firma el foco vuelve a él (IT-670). */
  private readonly disparador =
    document.activeElement instanceof HTMLElement ? document.activeElement : null;

  ngAfterViewInit(): void {
    this.espera = setTimeout(() => {
      const c = this.lienzo().nativeElement;
      c.width = c.clientWidth || 600;
      c.height = c.clientHeight || 300;
      c.focus();
    });
  }
  ngOnDestroy(): void {
    clearTimeout(this.espera);
    if (this.disparador?.isConnected) this.disparador.focus();
  }

  private punto(e: PointerEvent, c: HTMLCanvasElement) {
    const r = c.getBoundingClientRect();
    return { x: e.clientX - r.left, y: e.clientY - r.top };
  }
  protected empezar(e: PointerEvent): void {
    const c = this.lienzo().nativeElement;
    const x = c.getContext('2d');
    if (!x) return;
    this.dibujando = true;
    c.setPointerCapture?.(e.pointerId);
    const p = this.punto(e, c);
    x.lineWidth = 3;
    x.lineCap = 'round';
    x.beginPath();
    x.moveTo(p.x, p.y);
  }
  protected trazar(e: PointerEvent): void {
    if (!this.dibujando) return;
    const c = this.lienzo().nativeElement;
    const x = c.getContext('2d');
    if (!x) return;
    const p = this.punto(e, c);
    x.lineTo(p.x, p.y);
    x.stroke();
  }
  protected terminar(): void {
    this.dibujando = false;
  }
  protected borrarTrazo(): void {
    const c = this.lienzo().nativeElement;
    c.getContext('2d')?.clearRect(0, 0, c.width, c.height);
  }
  protected guardar(): void {
    this.lienzo().nativeElement.toBlob((b) => {
      if (b) this.firmada.emit(new File([b], 'firma.png', { type: 'image/png' }));
      else this.cancelar.emit();
    }, 'image/png');
  }
}
