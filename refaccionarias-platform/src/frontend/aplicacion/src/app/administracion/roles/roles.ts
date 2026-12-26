import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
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
import { AtajosServicio, SesionServicio, tienePermiso } from '@nucleo';
import { Rol } from '@nucleo/administracion';
import { AdministracionServicio, ErrorUi } from '@nucleo/administracion';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio, Tecla } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { RolFormulario } from './rol-formulario';

export const PERMISO_ROLES = 'core.rol.administrar';

/**
 * Roles (IT-016, alcance 3): los de la empresa y los semilla (plantillas de la plataforma, marcados),
 * con alta, edición y copia en un panel lateral.
 */
import { PiePaginacion } from '../compartido/pie-paginacion';

@Component({
  selector: 'app-roles',
  imports: [AjusteFilas, PiePaginacion, Aviso, Boton, EstadoVacio, InterruptorFilas, Tabla, Tecla],
  templateUrl: './roles.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Roles {
  private readonly api = inject(AdministracionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly filas = inject(FilasServicio);

  protected readonly puedeVer = computed(() => tienePermiso(this.sesion.permisos(), PERMISO_ROLES));
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly Rol[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / this.filas.tamano())),
  );

  private readonly celdaAbrir = viewChild<TemplateRef<{ $implicit: Rol }>>('celdaAbrir');
  protected readonly columnas = computed<ColumnaTabla<Rol>[]>(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    {
      clave: 'origen',
      encabezado: 'Origen',
      valor: (r) => (r.esSemilla ? 'Semilla (plataforma)' : 'De la empresa'),
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAbrir() },
  ]);
  protected readonly claveFila = (r: Rol) => r.id;
  private consulta = 0;

  constructor() {
    inject(DestroyRef).onDestroy(
      inject(AtajosServicio).registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Nuevo rol',
        accion: () => void this.abrir(null),
      }),
    );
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
    const r = await this.api.listarRoles({ pagina: this.pagina(), tamano: this.filas.tamano() });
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
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async abrir(rol: Rol | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, Rol | null>(RolFormulario, {
      titulo: rol ? `Rol ${rol.nombre}` : 'Nuevo rol',
      datos: rol,
      ancho: 'amplio',
    });
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
