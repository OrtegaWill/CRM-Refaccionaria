import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { CatalogoServicio } from '@nucleo/catalogo';
import type { ClaveConcepto, ClaveFaltante, ErrorDeApi } from '@nucleo/fiscal';
import { FiscalServicio } from '@nucleo/fiscal';
import { Aviso, Boton, EstadoVacio, Esqueleto, Insignia, SuperposicionServicio } from '@ui';
import { firstValueFrom } from 'rxjs';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { DatosDeFormularioDeClave, FormularioDeClave, idDeClave } from './clave-formulario';

export const CLAVES_POR_PAGINA = 50;

const CAMPOS: Readonly<Record<ClaveFaltante['campo'], string>> = {
  claveProducto: 'clave de producto',
  claveUnidad: 'clave de unidad',
  objetoImpuesto: 'objeto de impuesto',
};

/**
 * Claves del SAT por categoría y concepto, y las que dejaron de valer en el catálogo vigente (SPEC-FIS-001 §6.1 puntos
 * 6 y 15). El servidor manda la lista completa y solo identificadores: los nombres se piden a CAT para lo que se ve.
 */
@Component({
  selector: 'app-seccion-claves',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, Insignia, PiePaginacion],
  template: `
    <div class="seccion">
      <div class="ficha-cabecera">
        <h3>Claves por categoría y concepto</h3>
        <button uiBoton type="button" variante="primario" data-asignar (click)="abrir(null)">
          Asignar clave
        </button>
      </div>
      @if (cargando()) {
        <ui-esqueleto />
      } @else if (error(); as e) {
        <ui-estado-vacio variante="error" [titulo]="e.mensaje">
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else {
        @if (errorFaltantes(); as e) {
          <ui-aviso tono="advertencia" data-error-faltantes>{{ e.mensaje }}</ui-aviso>
        }
        @if (faltantes().length) {
          <ui-aviso tono="advertencia" data-faltantes>
            Claves que ya no valen en el catálogo vigente:
            <ul>
              @for (f of faltantes(); track $index) {
                <li>
                  {{ nombreDe(f) }}: {{ campo(f) }} {{ f.clave }}
                  {{ f.motivo === 'vencida' ? 'vencida' : 'ya no existe' }}.
                </li>
              }
            </ul>
          </ui-aviso>
        }
        @if (datos().length === 0) {
          <ui-estado-vacio titulo="Todavía no hay claves asignadas">
            <button uiBoton accion type="button" (click)="abrir(null)">Asignar la primera</button>
          </ui-estado-vacio>
        } @else {
          <div class="desplazable">
            <table class="tabla-simple" aria-label="Claves del SAT asignadas">
              <thead>
                <tr>
                  <th scope="col">Asignada a</th>
                  <th scope="col">Producto o servicio</th>
                  <th scope="col">Unidad</th>
                  <th scope="col">Objeto de impuesto</th>
                  <th scope="col">Validación</th>
                  <th scope="col">Acciones</th>
                </tr>
              </thead>
              <tbody>
                @for (c of visibles(); track id(c)) {
                  <tr>
                    <td>{{ nombreDe(c) }}</td>
                    <td>{{ c.claveProducto }}</td>
                    <td>{{ c.claveUnidad || 'Sin definir' }}</td>
                    <td>{{ c.objetoImpuesto || 'Sin definir' }}</td>
                    <td>
                      <ui-insignia
                        [tono]="c.validadaEn ? 'correcto' : 'advertencia'"
                        [texto]="c.validadaEn ? 'Validada' : 'Sin validar'"
                      />
                    </td>
                    <td>
                      <button
                        uiBoton
                        tamano="compacto"
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="'Editar clave de ' + nombreDe(c)"
                        (click)="abrir(c)"
                      >
                        Editar
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="datos().length"
            [tamano]="tamano"
            [cargando]="false"
            elementos="claves"
            (ir)="irA($event)"
          />
        }
      }
    </div>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeccionClaves {
  private readonly api = inject(FiscalServicio);
  private readonly catalogo = inject(CatalogoServicio);
  private readonly superposicion = inject(SuperposicionServicio);

  protected readonly tamano = CLAVES_POR_PAGINA;
  protected readonly id = idDeClave;
  protected readonly datos = signal<readonly ClaveConcepto[]>([]);
  protected readonly faltantes = signal<readonly ClaveFaltante[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorFaltantes = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly visibles = computed(() =>
    this.datos().slice((this.pagina() - 1) * this.tamano, this.pagina() * this.tamano),
  );
  private readonly nombres = signal<ReadonlyMap<string, string>>(new Map());

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const [claves, faltantes] = await Promise.all([
      this.api.listarClaves(),
      this.api.listarClavesFaltantes(),
    ]);
    this.cargando.set(false);
    if (!claves.ok) {
      this.error.set(claves.error);
      return;
    }
    this.datos.set(claves.valor.datos);
    this.faltantes.set(faltantes.ok ? faltantes.valor.faltantes : []);
    this.errorFaltantes.set(faltantes.ok ? null : faltantes.error);
    this.pagina.set(1);
    void this.nombrar();
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.nombrar();
  }

  protected campo(f: ClaveFaltante): string {
    return CAMPOS[f.campo];
  }

  protected nombreDe(c: Pick<ClaveConcepto, 'alcance' | 'conceptoId' | 'categoriaId'>): string {
    const tipo = c.alcance === 'concepto' ? 'Concepto' : 'Categoría';
    return `${tipo} ${this.nombres().get(idDeClave(c)) ?? idDeClave(c)}`;
  }

  /** Pide a CAT las categorías y los conceptos visibles que aún no tienen nombre. Sin permiso queda el identificador. */
  private async nombrar(): Promise<void> {
    const conocidos = new Map(this.nombres());
    const faltan = [...this.visibles(), ...this.faltantes()].filter(
      (c) => !conocidos.has(idDeClave(c)),
    );
    if (faltan.some((c) => c.alcance === 'categoria')) {
      const r = await this.catalogo.listarClasificacion('categorias', { pagina: 1, tamano: 200 });
      if (r.ok) for (const c of r.valor.datos) conocidos.set(c.id, `${c.clave} ${c.nombre}`);
    }
    const ids = new Set(faltan.filter((c) => c.alcance === 'concepto').map(idDeClave));
    await Promise.all(
      [...ids].map(async (id) => {
        const r = await this.catalogo.obtenerConcepto(id);
        if (r.ok) conocidos.set(id, `${r.valor.codigo} ${r.valor.nombre}`);
      }),
    );
    this.nombres.set(new Map([...this.nombres(), ...conocidos]));
  }

  protected async abrir(actual: ClaveConcepto | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeClave>(
      FormularioDeClave,
      {
        titulo: actual ? 'Editar clave' : 'Asignar clave',
        datos: { actual, nombre: actual ? this.nombreDe(actual) : null, existentes: this.datos() },
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }
}
