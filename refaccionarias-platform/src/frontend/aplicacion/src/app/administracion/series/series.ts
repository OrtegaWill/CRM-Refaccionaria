import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import { ControlServicio, SerieDeFolio } from '@nucleo/control';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PERMISO_SERIES } from '../compartido/permisos';
import { PiePaginacion } from '../compartido/pie-paginacion';
import { DatosDeSerie, SerieFormulario } from './serie-formulario';

/**
 * Series de folios de la sucursal de la sesión (IT-020, alcance 7; SPEC-CORE-002 §5.1 y §6.2): lista,
 * alta y edición. No hay forma de pedir un folio desde aquí: los asigna el servidor dentro de la
 * transacción del documento.
 */
@Component({
  selector: 'app-series',
  imports: [AjusteFilas, InterruptorFilas, Aviso, Boton, EstadoVacio, PiePaginacion, Tabla],
  template: `
    <section class="pagina" aria-labelledby="titulo-series">
      <header class="encabezado">
        <h2 id="titulo-series">Series de folios</h2>
        <button
          uiBoton
          type="button"
          variante="primario"
          data-nueva
          [disabled]="sinPermiso()"
          (click)="abrir(null)"
        >
          Nueva serie
        </button>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para administrar series">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }
        <div class="fila-controles"><ui-interruptor-filas /></div>
        <div class="contenedor-tabla ajustada" uiAjusteFilas>
          <ui-tabla
            [ajustar]="filas.ajustar()"
            [desplazar]="!filas.ajustar()"
            etiqueta="Series de folios"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            tituloVacio="Todavía no hay series"
            descripcionVacio="Crea la primera para que los documentos reciban folio."
            varianteVacio="sin-datos"
            accionVacio="Nueva serie"
            (accionVacioElegida)="abrir(null)"
            (activar)="abrir($event)"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="series"
          (ir)="irA($event)"
        />
      }
      <ng-template #celdaEditar let-s>
        <button
          uiBoton
          tamano="compacto"
          type="button"
          variante="fantasma"
          [attr.aria-label]="'Editar la serie de ' + s.tipoDocumento"
          (click)="abrir(s)"
        >
          Editar
        </button>
      </ng-template>
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Series {
  private readonly api = inject(ControlServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_SERIES),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly SerieDeFolio[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaEditar = viewChild<TemplateRef<{ $implicit: SerieDeFolio }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<SerieDeFolio>[]>(() => [
    { clave: 'tipoDocumento', encabezado: 'Tipo de documento', tipo: 'codigo', peso: 3 },
    { clave: 'prefijo', encabezado: 'Prefijo', tipo: 'codigo' },
    { clave: 'siguiente', encabezado: 'Siguiente', tipo: 'cifra' },
    { clave: 'longitud', encabezado: 'Longitud', tipo: 'cifra' },
    { clave: 'activa', encabezado: 'Estado', valor: (s) => (s.activa ? 'Activa' : 'Inactiva') },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
  ]);
  protected readonly claveFila = (s: SerieDeFolio) => s.id;
  private consulta = 0;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarSeries({ pagina: this.pagina(), tamano: this.filas.tamano() });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.error.set(r.error);
    }
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async abrir(serie: SerieDeFolio | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, DatosDeSerie>(SerieFormulario, {
      titulo: serie ? `Serie de ${serie.tipoDocumento}` : 'Nueva serie',
      datos: serie,
    });
    await firstValueFrom(ref.cerrado);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
