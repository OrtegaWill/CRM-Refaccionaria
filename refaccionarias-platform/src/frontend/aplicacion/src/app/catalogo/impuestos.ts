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
import type { ErrorDeApi, Impuesto } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import { ImpuestoFormulario } from './impuesto-formulario';

/**
 * Impuestos del catálogo (IT-029, C6; SPEC-CAT-001 §5.1, FR-CAT-008): clave, nombre y tasa en porcentaje. Se asignan a
 * cada concepto desde su formulario. Los valores reales son del negocio y de FIS: no se siembran ni se proponen. Nunca se
 * borran: se desactivan. Leer pide `cat.producto.consultar`; escribir, `cat.producto.administrar`.
 */
@Component({
  selector: 'app-impuestos',
  imports: [
    AjusteFilas,
    InterruptorFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    PiePaginacion,
    Tabla,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-impuestos">
      <header class="encabezado">
        <h2 id="titulo-impuestos">Impuestos</h2>
        @if (puedeAdministrar()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="abrir(null)">
            Nuevo impuesto
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para consultar el catálogo">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        } @else {
          <div class="fila-controles"><ui-interruptor-filas /></div>
          <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
          <div class="contenedor-tabla ajustada" uiAjusteFilas>
            <ui-tabla
              [ajustar]="filas.ajustar()"
              [desplazar]="!filas.ajustar()"
              etiqueta="Impuestos"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              tituloVacio="Todavía no hay impuestos"
              descripcionVacio="Las claves y tasas reales son del negocio: crea el primero cuando las tengas."
              varianteVacio="sin-datos"
              accionVacio="Nuevo impuesto"
              (accionVacioElegida)="abrir(null)"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="impuestos"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-i>
        <ui-insignia
          [tono]="i.activo ? 'correcto' : 'neutra'"
          [texto]="i.activo ? 'Activo' : 'Inactivo'"
        />
      </ng-template>
      <ng-template #celdaEditar let-i>
        @if (puedeAdministrar()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Editar ' + i.nombre"
            (click)="abrir(i)"
          >
            Editar
          </button>
        }
      </ng-template>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Impuestos {
  private readonly api = inject(CatalogoServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarConceptos),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarConceptos),
  );

  protected readonly datos = signal<readonly Impuesto[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Impuesto }>>('celdaEstado');
  private readonly celdaEditar = viewChild<TemplateRef<{ $implicit: Impuesto }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<Impuesto>[]>(() => [
    { clave: 'clave', encabezado: 'Clave', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    {
      clave: 'tasa',
      encabezado: 'Tasa',
      tipo: 'cifra',
      valor: (i) => `${i.tasa} %`,
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
  ]);
  protected readonly claveFila = (i: Impuesto) => i.id;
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
    const r = await this.api.listarImpuestos({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.datos.set([]);
      this.total.set(0);
      this.error.set(r.error);
    }
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async abrir(impuesto: Impuesto | null): Promise<void> {
    if (!this.puedeAdministrar()) return;
    const ref = this.superposicion.abrirPanel<boolean, { impuesto: Impuesto | null }>(
      ImpuestoFormulario,
      { titulo: impuesto ? 'Editar impuesto' : 'Nuevo impuesto', datos: { impuesto } },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
