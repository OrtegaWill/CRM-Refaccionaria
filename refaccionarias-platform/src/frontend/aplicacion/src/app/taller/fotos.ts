import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { ArchivosServicio, motivoDeRechazoDeArchivo } from '@nucleo/archivos/archivos.servicio';
import { claveNueva } from '@nucleo/idempotencia/idempotencia';
import {
  AVISO_SIN_CONEXION,
  CODIFICADOR_DE_FOTOS,
  ENTIDAD_FOTOS_INGRESO,
  prepararFoto,
} from '@nucleo/taller';
import { Boton } from '@ui';
import { sinServidor } from './sin-conexion';

export type EstadoDeFoto = 'preparando' | 'pendiente' | 'subiendo' | 'subida' | 'error';
export interface Foto {
  readonly id: number;
  readonly nombre: string;
  readonly estado: EstadoDeFoto;
  readonly mensaje: string | null;
  readonly archivo: File | null;
  readonly clave: string;
  /** El identificador que le puso el servidor al subirla. */
  readonly archivoId?: string;
}

/**
 * Fotografías de ingreso (SPEC-TAL-001 §6.1, puntos 6 y 8): se suben después de abrir la orden. Cada una se reduce a
 * 1600 px por lado, en JPEG y sin ubicación antes de salir. Sin red se conservan en pantalla con «Sin conexión con el
 * servidor» y se reintentan; nada se guarda en el equipo. La cámara trasera es la del selector de archivos del navegador.
 */
@Component({
  selector: 'app-taller-fotos',
  imports: [Boton],
  template: `
    <section class="paso" [attr.aria-labelledby]="idDelCampo + '-titulo'">
      <h3 [id]="idDelCampo + '-titulo'">{{ titulo() }}</h3>
      @if (!soloPendientes()) {
        <div class="campo-nativo">
          <label [for]="idDelCampo">Agregar fotografías</label>
          <input
            [id]="idDelCampo"
            type="file"
            accept="image/*"
            capture="environment"
            multiple
            data-fotos
            (change)="agregar($event)"
          />
        </div>
      }
      <ul class="fotos" aria-label="Fotografías">
        @for (f of fotos(); track f.id) {
          <li [attr.data-foto]="f.estado">
            {{ f.nombre }} · {{ texto(f) }}
            @if (f.estado === 'error') {
              <button
                uiBoton
                type="button"
                data-reintentar-foto
                [disabled]="sinServidor()"
                (click)="subir(f.id)"
              >
                Reintentar
              </button>
            }
          </li>
        } @empty {
          <li>{{ textoVacio() }}</li>
        }
      </ul>
      @if (pendientes() > 0) {
        <p role="status" data-pendientes>
          {{ pendientes() }} fotografía(s) sin subir.
          <button
            uiBoton
            type="button"
            data-reintentar-todas
            [disabled]="sinServidor()"
            (click)="reintentarTodas()"
          >
            Subir pendientes
          </button>
        </p>
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FotosDeIngreso {
  /** El registro al que se vinculan: la orden en el ingreso, el hallazgo en el diagnóstico. */
  readonly ordenId = input.required<string>();
  readonly entidad = input<string>(ENTIDAD_FOTOS_INGRESO);
  readonly titulo = input('Fotografías de ingreso');
  readonly textoVacio = input(
    'Todavía no hay fotografías. Puede continuar sin ellas y agregarlas después.',
  );
  /** Ya no se admiten nuevas: solo se terminan de subir las que quedaron. */
  readonly soloPendientes = input(false);
  /** Cuántas siguen sin subir: quien contiene la pantalla pide confirmar antes de salir. */
  readonly sinSubir = output<number>();
  /** Los identificadores de las ya subidas, para quien los manda con su registro. */
  readonly subidas = output<readonly string[]>();

  /** Puede haber dos a la vez en la ficha (hallazgo y calidad): cada una con su identificador. */
  protected readonly idDelCampo = `fotos-${claveNueva()}`;
  private readonly archivos = inject(ArchivosServicio);
  private readonly codificador = inject(CODIFICADOR_DE_FOTOS);
  protected readonly sinServidor = sinServidor();
  protected readonly fotos = signal<readonly Foto[]>([]);
  /** Lo que todavía puede subirse: un archivo rechazado o que no se pudo preparar no queda pendiente. */
  protected readonly pendientes = computed(
    () =>
      this.fotos().filter((f) => f.estado !== 'subida' && !(f.estado === 'error' && !f.archivo))
        .length,
  );
  private siguiente = 1;

  protected texto(f: Foto): string {
    switch (f.estado) {
      case 'preparando':
        return 'Preparando';
      case 'pendiente':
        return f.mensaje ? `Pendiente de subir. ${f.mensaje}` : 'Pendiente de subir';
      case 'subiendo':
        return 'Subiendo';
      case 'subida':
        return 'Subida';
      default:
        return f.mensaje ?? 'No se pudo subir';
    }
  }

  private poner(id: number, cambio: Partial<Foto>): void {
    this.fotos.update((l) => l.map((f) => (f.id === id ? { ...f, ...cambio } : f)));
    this.sinSubir.emit(this.pendientes());
  }

  protected async agregar(e: Event): Promise<void> {
    const entrada = e.target as HTMLInputElement;
    const elegidos = Array.from(entrada.files ?? []);
    entrada.value = '';
    for (const original of elegidos) {
      const id = this.siguiente++;
      const rechazo = motivoDeRechazoDeArchivo(original, true);
      this.fotos.update((l) => [
        ...l,
        {
          id,
          nombre: original.name,
          estado: rechazo ? 'error' : 'preparando',
          mensaje: rechazo,
          archivo: null,
          clave: claveNueva(),
        },
      ]);
      this.sinSubir.emit(this.pendientes());
      if (rechazo) continue;
      try {
        const lista = await prepararFoto(original, this.codificador);
        this.poner(id, { archivo: lista, estado: 'pendiente' });
        await this.subir(id);
      } catch {
        this.poner(id, { estado: 'error', mensaje: 'No se pudo preparar la imagen. Elija otra.' });
      }
    }
  }

  protected async subir(id: number): Promise<void> {
    const f = this.fotos().find((x) => x.id === id);
    if (!f?.archivo || f.estado === 'subiendo' || f.estado === 'subida') return;
    if (this.sinServidor())
      return this.poner(id, { estado: 'pendiente', mensaje: AVISO_SIN_CONEXION });
    this.poner(id, { estado: 'subiendo', mensaje: null });
    const r = await this.archivos.subir(f.archivo, this.entidad(), this.ordenId(), f.clave);
    if (r.ok) {
      this.poner(id, { estado: 'subida', archivoId: r.valor.id });
      this.subidas.emit(this.fotos().flatMap((x) => (x.archivoId ? [x.archivoId] : [])));
    } else
      this.poner(id, {
        estado: 'error',
        mensaje: r.error.clase === 'sin-red' ? AVISO_SIN_CONEXION : r.error.mensaje,
      });
  }

  protected async reintentarTodas(): Promise<void> {
    for (const f of this.fotos().filter((x) => x.estado === 'error' || x.estado === 'pendiente'))
      await this.subir(f.id);
  }
}
