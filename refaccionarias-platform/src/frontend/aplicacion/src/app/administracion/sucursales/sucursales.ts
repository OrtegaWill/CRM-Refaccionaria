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
import { Sucursal } from '@nucleo/administracion';
import { AdministracionServicio, ErrorUi } from '@nucleo/administracion';
import { Aviso, Boton, EstadoVacio, SuperposicionServicio, Tecla } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Pestana,
  Pestanas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { ETIQUETA_ESTADO_SUCURSAL } from '../compartido/etiquetas';
import { Empresa } from './empresa';
import { SucursalFormulario } from './sucursal-formulario';

export const PERMISO_SUCURSALES = 'core.sucursal.administrar';

/**
 * Sucursales y empresa (IT-016, alcance 4): la lista de sucursales con alta y edición en un panel
 * lateral, y la empresa propia con la organización (solo consulta) en una segunda pestaña.
 */
import { PiePaginacion } from '../compartido/pie-paginacion';

@Component({
  selector: 'app-sucursales',
  imports: [
    AjusteFilas,
    PiePaginacion,
    Aviso,
    Boton,
    Empresa,
    EstadoVacio,
    InterruptorFilas,
    Pestanas,
    Tabla,
    Tecla,
  ],
  templateUrl: './sucursales.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Sucursales {
  private readonly api = inject(AdministracionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly filas = inject(FilasServicio);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_SUCURSALES),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly pestanas: readonly Pestana[] = [
    { clave: 'sucursales', etiqueta: 'Sucursales' },
    { clave: 'empresa', etiqueta: 'Empresa y organización' },
  ];
  protected readonly pestana = signal<string | null>('sucursales');

  protected readonly datos = signal<readonly Sucursal[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / this.filas.tamano())),
  );

  private readonly celdaAbrir = viewChild<TemplateRef<{ $implicit: Sucursal }>>('celdaAbrir');
  protected readonly columnas = computed<ColumnaTabla<Sucursal>[]>(() => [
    { clave: 'codigo', encabezado: 'Código', tipo: 'codigo' },
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    { clave: 'estado', encabezado: 'Estado', valor: (s) => ETIQUETA_ESTADO_SUCURSAL[s.estado] },
    {
      clave: 'zona',
      encabezado: 'Zona horaria',
      valor: (s) => (s.zonaEfectiva ? `${s.zonaEfectiva}${s.zonaHoraria ? '' : ' (hereda)'}` : ''),
    },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAbrir() },
  ]);
  protected readonly claveFila = (s: Sucursal) => s.id;
  private consulta = 0;

  constructor() {
    inject(DestroyRef).onDestroy(
      inject(AtajosServicio).registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Nueva sucursal',
        accion: () => {
          if (this.pestana() !== 'sucursales') return false;
          void this.abrir(null);
          return true;
        },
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
    const r = await this.api.listarSucursales({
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
      this.error.set(r.error);
    }
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected async abrir(sucursal: Sucursal | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, Sucursal | null>(SucursalFormulario, {
      titulo: sucursal ? `Sucursal ${sucursal.codigo}` : 'Nueva sucursal',
      datos: sucursal,
    });
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
