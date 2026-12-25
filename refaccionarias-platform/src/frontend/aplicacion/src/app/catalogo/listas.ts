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
import type { ErrorDeApi, ListaDePrecios } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { AdministracionServicio } from '@nucleo/administracion';
import { ControlServicio } from '@nucleo/control';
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
import { DatosDeFormularioDeLista, ListaFormulario } from './lista-formulario';

/**
 * Listas de precios (IT-024; SPEC-CAT-001 §5.1): lista, alta y edición. Nunca se borran: se desactivan. Se leen
 * con `cat.precio.consultar` y se escriben con `cat.precio.administrar`. Qué listas existen es del negocio
 * (DP-26) y no se siembran.
 */
@Component({
  selector: 'app-listas',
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
    <section class="pagina" aria-labelledby="titulo-listas">
      <header class="encabezado">
        <h2 id="titulo-listas">Listas de precios</h2>
        @if (puedeAdministrar()) {
          <button uiBoton type="button" variante="primario" data-nueva (click)="abrir(null)">
            Nueva lista
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para consultar las listas de precios"
        >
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
              etiqueta="Listas de precios"
              [columnas]="columnas()"
              [filas]="datos()"
              [claveFila]="claveFila"
              [cargando]="cargando()"
              tituloVacio="Todavía no hay listas de precios"
              descripcionVacio="Qué listas existen lo define el negocio: crea la primera cuando lo sepas."
              varianteVacio="sin-datos"
              accionVacio="Nueva lista"
              (accionVacioElegida)="abrir(null)"
              (activar)="abrir($event)"
            />
          </div>
          <app-pie-paginacion
            [pagina]="pagina()"
            [total]="total()"
            [tamano]="filas.tamano()"
            [cargando]="cargando()"
            elementos="listas"
            (ir)="irA($event)"
          />
        }
      }
      <ng-template #celdaEstado let-l>
        <ui-insignia
          [tono]="l.activa ? 'correcto' : 'neutra'"
          [texto]="l.activa ? 'Activa' : 'Inactiva'"
        />
      </ng-template>
      <ng-template #celdaEditar let-l>
        @if (puedeAdministrar()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            [attr.aria-label]="'Editar la lista ' + l.nombre"
            (click)="abrir(l)"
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
export class Listas {
  private readonly api = inject(CatalogoServicio);
  private readonly control = inject(ControlServicio);
  private readonly admin = inject(AdministracionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly filas = inject(FilasServicio);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarPrecios),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarPrecios),
  );
  protected readonly datos = signal<readonly ListaDePrecios[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);

  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: ListaDePrecios }>>('celdaEstado');
  private readonly celdaEditar =
    viewChild<TemplateRef<{ $implicit: ListaDePrecios }>>('celdaEditar');
  protected readonly columnas = computed<ColumnaTabla<ListaDePrecios>[]>(() => [
    { clave: 'clave', encabezado: 'Clave', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    {
      clave: 'impuesto',
      encabezado: 'Impuesto',
      valor: (l) => (l.impuestoIncluido ? 'Incluido' : 'Aparte'),
    },
    { clave: 'estado', encabezado: 'Estado', peso: 2, minimo: 4, plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaEditar() },
  ]);
  protected readonly claveFila = (l: ListaDePrecios) => l.id;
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
    const r = await this.api.listarListas({ pagina: this.pagina(), tamano: this.filas.tamano() });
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

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async abrir(lista: ListaDePrecios | null): Promise<void> {
    if (!this.puedeAdministrar()) return;
    const m = await this.control.listarCatalogo('monedas', {
      pagina: 1,
      tamano: 200,
      activo: true,
    });
    const monedas = m.ok
      ? m.valor.datos.map((x) => ({ valor: x.id, etiqueta: x.descripcion || x.clave }))
      : [];
    // El valor de la empresa solo lo lee quien tiene `core.sucursal.administrar`; sin él, no se pide (daría 403).
    let propuestaDeImpuesto: boolean | null = null;
    if (!lista && tienePermiso(this.sesion.permisos(), 'core.sucursal.administrar')) {
      const e = await this.admin.obtenerEmpresaPropia();
      if (e.ok && e.valor) propuestaDeImpuesto = e.valor.preciosConImpuesto;
    }
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeLista>(ListaFormulario, {
      titulo: lista ? `Lista ${lista.nombre}` : 'Nueva lista de precios',
      datos: { lista, monedas, propuestaDeImpuesto },
    });
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
