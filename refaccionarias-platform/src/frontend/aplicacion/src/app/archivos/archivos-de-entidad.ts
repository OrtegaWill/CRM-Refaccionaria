import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import type { ErrorUi } from '@nucleo/administracion';
import { ArchivoGuardado, ArchivosServicio } from '@nucleo/control';
import { Aviso, Boton } from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { CargaArchivo } from './carga-archivo';
import { guardarArchivo } from './guardar-archivo';
import { DOCUMENT } from '@angular/common';

/**
 * Los archivos de una entidad (IT-029, C6; SPEC-CORE-002 §5.1): la lista de lo ya cargado, con miniatura si es imagen y
 * descarga, y la carga de uno nuevo si la persona puede subir. No sobrescribe nada: cada carga es un archivo nuevo
 * (CP-CORE-55). El permiso es el de la entidad vinculada y lo decide quien usa el componente (`puedeSubir`); el servidor
 * sigue siendo la autoridad. Sirve a las imágenes de un producto (`cat_concepto`) y a los documentos de un tercero
 * (`ter_tercero`).
 */
@Component({
  selector: 'app-archivos-de-entidad',
  imports: [Aviso, Boton, CargaArchivo],
  template: `
    <section class="seccion" [attr.aria-label]="titulo()">
      <h3>{{ titulo() }}</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (cargado() && archivos().length === 0) {
        <p class="texto" data-vacio>{{ textoVacio() }}</p>
      }
      <ul class="lista" [attr.aria-label]="titulo()">
        @for (a of archivos(); track a.id) {
          <li data-archivo>
            @if (miniaturas()[a.id]; as url) {
              <img [src]="url" [alt]="a.nombre" width="64" height="64" data-miniatura />
            }
            <span> {{ a.nombre }} · {{ tamano(a.tamano) }} · {{ fecha(a.creadoEn) }} </span>
            <button
              uiBoton
              type="button"
              variante="fantasma"
              [attr.aria-label]="'Descargar ' + a.nombre"
              (click)="descargar(a)"
            >
              Descargar
            </button>
          </li>
        }
      </ul>
      @if (puedeSubir()) {
        <app-carga-archivo
          [entidad]="entidad()"
          [entidadId]="entidadId()"
          [etiqueta]="etiquetaCarga()"
          [soloImagenes]="soloImagenes()"
          (subido)="agregar($event)"
        />
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ArchivosDeEntidad {
  readonly entidad = input.required<string>();
  readonly entidadId = input.required<string>();
  readonly titulo = input('Archivos');
  readonly textoVacio = input('Todavía no hay archivos.');
  readonly etiquetaCarga = input('Archivo');
  readonly puedeSubir = input(false);
  readonly soloImagenes = input(false);

  private readonly api = inject(ArchivosServicio);
  private readonly documento = inject(DOCUMENT);
  protected readonly archivos = signal<readonly ArchivoGuardado[]>([]);
  protected readonly cargado = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly miniaturas = signal<Readonly<Record<string, string>>>({});
  protected fecha = mostrarFecha;
  private consulta = 0;
  private destruido = false;

  constructor() {
    effect(() => {
      this.entidad();
      this.entidadId();
      untracked(() => void this.cargar());
    });
    inject(DestroyRef).onDestroy(() => {
      this.destruido = true;
      this.consulta++;
      this.soltarMiniaturas();
    });
  }

  protected tamano(bytes: number): string {
    return bytes >= 1024 * 1024
      ? `${(bytes / (1024 * 1024)).toFixed(1)} MB`
      : `${Math.max(1, Math.round(bytes / 1024))} KB`;
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.error.set(null);
    // Recargar o cambiar de entidad suelta las miniaturas de la anterior.
    this.soltarMiniaturas();
    const r = await this.api.listar(this.entidad(), this.entidadId());
    if (mia !== this.consulta) return;
    this.cargado.set(true);
    if (!r.ok) {
      this.archivos.set([]);
      this.error.set(r.error);
      return;
    }
    this.archivos.set(r.valor);
    void this.verMiniaturas(r.valor, mia);
  }

  protected agregar(a: ArchivoGuardado): void {
    this.archivos.update((l) => [a, ...l]);
    void this.verMiniaturas([a], this.consulta);
  }

  /** Miniatura de las imágenes: se pide el contenido con la sesión y se muestra como objeto local. */
  private async verMiniaturas(lista: readonly ArchivoGuardado[], consulta: number): Promise<void> {
    if (typeof URL === 'undefined' || typeof URL.createObjectURL !== 'function') return;
    for (const a of lista.filter((x) => x.tipo.startsWith('image/')).slice(0, 12)) {
      const r = await this.api.descargar(a.id);
      // Si llegó tarde (otra consulta, otra entidad o el componente ya se destruyó), no se crea ninguna URL.
      if (this.destruido || consulta !== this.consulta || !r.ok) continue;
      const url = URL.createObjectURL(r.valor);
      this.miniaturas.update((m) => ({ ...m, [a.id]: url }));
    }
  }

  private soltarMiniaturas(): void {
    const urls = Object.values(this.miniaturas());
    this.miniaturas.set({});
    if (typeof URL === 'undefined' || typeof URL.revokeObjectURL !== 'function') return;
    for (const url of urls) URL.revokeObjectURL(url);
  }

  protected async descargar(a: ArchivoGuardado): Promise<void> {
    this.error.set(null);
    const r = await this.api.descargar(a.id);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    guardarArchivo(r.valor, a.nombre, this.documento);
  }
}
