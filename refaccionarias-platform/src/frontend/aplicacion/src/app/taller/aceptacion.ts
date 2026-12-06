import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { ArchivosServicio, motivoDeRechazoDeArchivo } from '@nucleo/archivos/archivos.servicio';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import {
  ENTIDAD_FIRMA_INGRESO,
  TallerServicio,
  type OrdenDetalle,
  type RecepcionGuardada,
} from '@nucleo/taller';
import { Aviso, Boton, Campo } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';

type Modo = 'firma' | 'archivo' | 'motivo';
const MODOS: OpcionSegmentada<Modo>[] = [
  { valor: 'firma', etiqueta: 'Firma en pantalla' },
  { valor: 'archivo', etiqueta: 'Hoja firmada (archivo)' },
  { valor: 'motivo', etiqueta: 'No firma: motivo' },
];
export const LARGO_MAXIMO_DE_MOTIVO = 300;

/**
 * Aceptación del cliente (SPEC-TAL-001 §6.1, punto 4, «Aceptación»; N3 «ambas», DEC-209 D4): firma con el dedo en pantalla
 * completa, archivo de la hoja firmada, o motivo por el que no firma (la orden queda «sin aceptación»). Manda la `huella` de
 * la recepción que el servidor devolvió; si cambió mientras firmaba (409 `tal.recepcion.cambio`) se vuelve a leer y se pide
 * firmar de nuevo. Sin textos legales: el negocio los da (N4). El trazo solo es posible con dedo o ratón; el archivo y el
 * motivo son la vía por teclado.
 */
@Component({
  selector: 'app-taller-aceptacion',
  imports: [Aviso, Boton, Campo, Segmentado],
  template: `
    <section class="paso" aria-labelledby="titulo-aceptacion">
      <h3 id="titulo-aceptacion">Aceptación del cliente</h3>
      @if (cargaFallida(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" data-reintentar (click)="leer()">Reintentar</button>
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-aceptacion>{{ e }}</ui-aviso>
      }
      <ui-segmentado
        etiqueta="Forma de aceptación"
        [opciones]="modos"
        [valor]="modo()"
        (valorChange)="elegir($event)"
      />
      @if (modo() !== 'motivo') {
        <ui-campo
          etiqueta="Nombre de quien firma"
          [(valor)]="nombre"
          [error]="faltaNombre() ? 'Escribe el nombre de quien firma.' : null"
        />
      }
      @switch (modo()) {
        @case ('firma') {
          @if (firma(); as f) {
            <p data-firma-lista>Firma capturada ({{ f.size }} bytes).</p>
          }
          <button uiBoton type="button" class="grande" data-abrir-firma (click)="abrirLienzo()">
            {{ firma() ? 'Firmar de nuevo' : 'Firmar en pantalla' }}
          </button>
        }
        @case ('archivo') {
          <div class="campo-nativo">
            <label for="archivo-firma">Archivo de la hoja firmada (imagen o PDF)</label>
            <input
              id="archivo-firma"
              type="file"
              accept="image/jpeg,image/png,application/pdf"
              data-archivo
              (change)="alElegirArchivo($event)"
            />
          </div>
        }
        @case ('motivo') {
          <div class="campo-nativo">
            <label for="motivo-sin-firma">Motivo por el que no firma</label>
            <textarea
              id="motivo-sin-firma"
              data-motivo
              [maxLength]="largoMaximo"
              [value]="motivo()"
              (input)="motivo.set($any($event.target).value)"
            ></textarea>
            @if (faltaMotivo()) {
              <p class="error-campo">Escribe el motivo para continuar sin firma.</p>
            }
          </div>
        }
      }
      <div class="acciones">
        <button
          uiBoton
          type="button"
          variante="primario"
          class="grande"
          data-aceptar
          [disabled]="enviando() || !listo()"
          (click)="enviar()"
        >
          {{ modo() === 'motivo' ? 'Continuar sin firma' : 'Registrar aceptación' }}
        </button>
      </div>
      @if (lienzoAbierto()) {
        <div
          class="firma"
          role="dialog"
          aria-modal="true"
          aria-label="Firma del cliente"
          (keydown.escape)="cerrarLienzo()"
        >
          <canvas
            #lienzo
            data-lienzo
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
            <button
              uiBoton
              type="button"
              class="grande"
              data-cancelar-firma
              (click)="cerrarLienzo()"
            >
              Cancelar
            </button>
            <button
              uiBoton
              type="button"
              variante="primario"
              class="grande"
              data-guardar-firma
              (click)="guardarTrazo()"
            >
              Usar esta firma
            </button>
          </div>
        </div>
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Aceptacion {
  readonly ordenId = input.required<string>();
  readonly aceptada = output<OrdenDetalle>();

  private readonly api = inject(TallerServicio);
  private readonly archivos = inject(ArchivosServicio);
  private readonly intento = new IntentoLogico();
  private readonly lienzo = viewChild<ElementRef<HTMLCanvasElement>>('lienzo');

  protected readonly modos = MODOS;
  protected readonly largoMaximo = LARGO_MAXIMO_DE_MOTIVO;
  protected readonly modo = signal<Modo>('firma');
  protected readonly nombre = signal('');
  protected readonly motivo = signal('');
  protected readonly firma = signal<File | null>(null);
  protected readonly archivo = signal<File | null>(null);
  protected readonly lienzoAbierto = signal(false);
  protected readonly recepcion = signal<RecepcionGuardada | null>(null);
  protected readonly cargaFallida = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly enviando = signal(false);
  protected readonly intentado = signal(false);

  protected readonly faltaNombre = computed(() => this.intentado() && this.nombre().trim() === '');
  protected readonly faltaMotivo = computed(() => this.intentado() && this.motivo().trim() === '');
  /** «Registrar» se habilita con la recepción leída y lo que cada forma necesita. */
  protected readonly listo = computed(() => {
    if (!this.recepcion()) return false;
    if (this.modo() === 'motivo') return this.motivo().trim() !== '';
    return (
      this.nombre().trim() !== '' && (this.modo() === 'firma' ? !!this.firma() : !!this.archivo())
    );
  });

  /** El archivo ya subido de este intento: reintentar la aceptación no lo sube otra vez. */
  private subido: { archivo: File; id: string; clave: string } | null = null;
  private dibujando = false;

  constructor() {
    queueMicrotask(() => void this.leer());
  }

  protected async leer(): Promise<void> {
    this.cargaFallida.set(null);
    const r = await this.api.obtenerRecepcion(this.ordenId());
    if (r.ok) this.recepcion.set(r.valor);
    else this.cargaFallida.set(r.error.mensaje);
  }

  protected elegir(m: Modo | null): void {
    if (m) {
      this.modo.set(m);
      this.error.set(null);
    }
  }

  protected alElegirArchivo(e: Event): void {
    const f = (e.target as HTMLInputElement).files?.[0] ?? null;
    this.archivo.set(null);
    this.error.set(null);
    if (!f) return;
    const motivo = motivoDeRechazoDeArchivo(f);
    if (motivo) this.error.set(motivo);
    else this.archivo.set(f);
  }

  // ---- trazo ----

  protected abrirLienzo(): void {
    this.lienzoAbierto.set(true);
    setTimeout(() => {
      const c = this.lienzo()?.nativeElement;
      if (!c) return;
      c.width = c.clientWidth || 600;
      c.height = c.clientHeight || 300;
      c.focus();
    });
  }
  protected cerrarLienzo(): void {
    this.dibujando = false;
    this.lienzoAbierto.set(false);
  }
  private punto(e: PointerEvent, c: HTMLCanvasElement) {
    const r = c.getBoundingClientRect();
    return { x: e.clientX - r.left, y: e.clientY - r.top };
  }
  protected empezar(e: PointerEvent): void {
    const c = this.lienzo()?.nativeElement;
    const x = c?.getContext('2d');
    if (!c || !x) return;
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
    const c = this.lienzo()?.nativeElement;
    const x = c?.getContext('2d');
    if (!c || !x) return;
    const p = this.punto(e, c);
    x.lineTo(p.x, p.y);
    x.stroke();
  }
  protected terminar(): void {
    this.dibujando = false;
  }
  protected borrarTrazo(): void {
    const c = this.lienzo()?.nativeElement;
    c?.getContext('2d')?.clearRect(0, 0, c.width, c.height);
  }
  protected guardarTrazo(): void {
    const c = this.lienzo()?.nativeElement;
    if (!c) return;
    c.toBlob((b) => {
      if (b) this.firma.set(new File([b], 'firma.png', { type: 'image/png' }));
      this.lienzoAbierto.set(false);
    }, 'image/png');
  }

  // ---- envío ----

  protected async enviar(): Promise<void> {
    this.intentado.set(true);
    const rec = this.recepcion();
    if (this.enviando() || !rec || !this.listo()) return;
    this.enviando.set(true);
    this.error.set(null);
    try {
      if (this.modo() === 'motivo') {
        const cuerpo = { sinAceptacionMotivo: this.motivo().trim(), version: rec.version };
        return await this.terminarEnvio(
          await this.intento.ejecutar(cuerpo, (k) => this.api.aceptar(this.ordenId(), cuerpo, k)),
        );
      }
      const f = this.modo() === 'firma' ? this.firma()! : this.archivo()!;
      if (this.subido?.archivo !== f) this.subido = { archivo: f, id: '', clave: claveNueva() };
      if (!this.subido.id) {
        const s = await this.archivos.subir(
          f,
          ENTIDAD_FIRMA_INGRESO,
          this.ordenId(),
          this.subido.clave,
        );
        if (!s.ok) {
          this.error.set(s.error.mensaje);
          return;
        }
        this.subido.id = s.valor.id;
      }
      const cuerpo = {
        nombre: this.nombre().trim(),
        archivoId: this.subido.id,
        huella: rec.huella,
        version: rec.version,
      };
      await this.terminarEnvio(
        await this.intento.ejecutar(cuerpo, (k) => this.api.aceptar(this.ordenId(), cuerpo, k)),
      );
    } finally {
      this.enviando.set(false);
    }
  }

  private async terminarEnvio(r: Awaited<ReturnType<TallerServicio['aceptar']>>): Promise<void> {
    if (r.ok) {
      this.aceptada.emit(r.valor);
      return;
    }
    if (r.error.codigo === 'tal.recepcion.cambio') {
      // La recepción cambió mientras firmaba: se vuelve a leer y se pide firmar de nuevo.
      this.firma.set(null);
      this.archivo.set(null);
      this.subido = null;
      await this.leer();
    }
    this.error.set(r.error.mensaje);
  }
}
