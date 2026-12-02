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
import type { ErrorUi } from '@nucleo/administracion';
import {
  ArchivoGuardado,
  ArchivosServicio,
  IntentoLogico,
  TAMANO_MAXIMO_DE_ARCHIVO,
  TIPOS_DE_ARCHIVO_PERMITIDOS,
  TIPOS_DE_IMAGEN_PERMITIDOS,
  motivoDeRechazoDeArchivo,
} from '@nucleo/control';
import { Aviso, Boton, NotificacionServicio } from '@ui';

let siguiente = 0;

/**
 * Carga de un archivo vinculado a una entidad (IT-020, alcance 10; SPEC-CORE-002 §5.1). Valida tipo
 * (JPG, PNG o PDF) y tamaño (10 MB, valores de prueba) antes de subir, y muestra los 422 del servidor
 * (`tipo_no_permitido`, `demasiado_grande`, `disco_lleno`). Un solo control de archivo nativo: se opera
 * con el teclado. Emite `subido` con los metadatos que devuelve el servidor. No sobrescribe nada
 * (CP-CORE-55): cada carga es un archivo nuevo. Aún ninguna pantalla de E1 lo usa; queda listo para
 * las entidades que lo necesiten.
 *
 * Ejemplo: `<app-carga-archivo entidad="orden-servicio" [entidadId]="orden.id" (subido)="agregar($event)" />`
 */
@Component({
  selector: 'app-carga-archivo',
  imports: [Aviso, Boton],
  template: `
    <form class="carga" novalidate (submit)="subir($event)">
      <div class="campo-nativo">
        <label [for]="idControl">{{ etiqueta() }}</label>
        <input
          #entrada
          [id]="idControl"
          type="file"
          [accept]="aceptados()"
          [attr.aria-invalid]="rechazo() ? 'true' : null"
          [attr.aria-describedby]="rechazo() ? idError : idAyuda"
          [disabled]="ocupado()"
          (change)="elegir($event)"
        />
        <p class="ayuda" [id]="idAyuda">{{ ayuda() }}</p>
      </div>
      @if (rechazo(); as r) {
        <p class="ayuda" [id]="idError" role="alert" data-rechazo>{{ r }}</p>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      <button uiBoton type="submit" variante="primario" [disabled]="!puedeSubir()">
        {{ ocupado() ? 'Subiendo…' : 'Subir archivo' }}
      </button>
    </form>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../administracion/compartido/estilos-control.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CargaArchivo {
  private readonly api = inject(ArchivosServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly intento = new IntentoLogico();

  /** Tipo de la entidad a la que se vincula el archivo. */
  readonly entidad = input.required<string>();
  readonly entidadId = input.required<string>();
  readonly etiqueta = input('Archivo');
  /** Solo imágenes JPG o PNG (las del producto; IT-029, C6): sin PDF. */
  readonly soloImagenes = input(false);
  readonly subido = output<ArchivoGuardado>();

  private readonly numero = siguiente++;
  protected readonly idControl = `carga-archivo-${this.numero}`;
  protected readonly idAyuda = `carga-archivo-ayuda-${this.numero}`;
  protected readonly idError = `carga-archivo-error-${this.numero}`;
  protected readonly aceptados = computed(() =>
    (this.soloImagenes() ? TIPOS_DE_IMAGEN_PERMITIDOS : TIPOS_DE_ARCHIVO_PERMITIDOS).join(','),
  );
  protected readonly ayuda = computed(() =>
    this.soloImagenes()
      ? 'Imágenes JPG o PNG, de hasta 10 MB.'
      : 'Imágenes JPG o PNG y PDF, de hasta 10 MB.',
  );
  protected readonly maximo = TAMANO_MAXIMO_DE_ARCHIVO;

  private readonly entrada = viewChild<ElementRef<HTMLInputElement>>('entrada');
  private readonly archivo = signal<File | null>(null);
  protected readonly rechazo = signal<string | null>(null);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly puedeSubir = computed(
    () => this.archivo() !== null && !this.rechazo() && !this.ocupado(),
  );

  protected elegir(evento: Event): void {
    const entrada = evento.target as HTMLInputElement;
    const archivo = entrada.files?.[0] ?? null;
    this.error.set(null);
    this.intento.terminar();
    if (!archivo) {
      this.archivo.set(null);
      this.rechazo.set(null);
      return;
    }
    const motivo = motivoDeRechazoDeArchivo(archivo, this.soloImagenes());
    this.rechazo.set(motivo);
    this.archivo.set(motivo ? null : archivo);
  }

  protected async subir(evento: Event): Promise<void> {
    evento.preventDefault();
    const archivo = this.archivo();
    if (!archivo || this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const cuerpo = {
      nombre: archivo.name,
      tamano: archivo.size,
      tipo: archivo.type,
      modificado: archivo.lastModified,
      entidad: this.entidad(),
      entidadId: this.entidadId(),
    };
    const r = await this.intento.ejecutar(cuerpo, (clave) =>
      this.api.subir(archivo, this.entidad(), this.entidadId(), clave),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.archivo.set(null);
    const control = this.entrada()?.nativeElement;
    if (control) control.value = '';
    this.notificaciones.mostrar(`Archivo ${r.valor.nombre} cargado`);
    this.subido.emit(r.valor);
  }
}
