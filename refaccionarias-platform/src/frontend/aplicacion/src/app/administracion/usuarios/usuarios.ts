import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  effect,
  signal,
  TemplateRef,
  untracked,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AtajosServicio, ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { EstadoUsuario, Usuario } from '@nucleo/administracion';
import { AdministracionServicio, ErrorUi } from '@nucleo/administracion';
import { Aviso, Boton, EstadoVacio, NotificacionServicio, SuperposicionServicio, Tecla } from '@ui';
import {
  AjusteFilas,
  Busqueda,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Segmentado,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { ContrasenaTemporal, DatosDeTemporal } from '../compartido/contrasena-temporal';
import { ETIQUETA_ESTADO_USUARIO, simplificarTexto } from '../compartido/etiquetas';
import { UsuarioDetalle } from './usuario-detalle';
import { UsuarioNuevo, UsuarioNuevoResultado } from './usuario-nuevo';
import { IndicadoresAdministracion } from '../indicadores-administracion';

type FiltroDeEstado = 'todos' | EstadoUsuario;

export const PERMISO_USUARIOS = 'core.usuario.administrar';

/**
 * Usuarios (IT-016, alcance 2): lista paginada con filtro por estado y búsqueda, alta, y la ficha
 * en un panel lateral. El servidor solo filtra por estado y por página; la búsqueda por nombre o
 * acceso se aplica a la página que se está viendo (el servidor no tiene `q` en esta ruta).
 */
import { PiePaginacion } from '../compartido/pie-paginacion';

@Component({
  selector: 'app-usuarios',
  imports: [
    AjusteFilas,
    PiePaginacion,
    Aviso,
    Boton,
    Busqueda,
    EstadoVacio,
    IndicadoresAdministracion,
    InterruptorFilas,
    Segmentado,
    Tabla,
    Tecla,
  ],
  templateUrl: './usuarios.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Usuarios {
  private readonly api = inject(AdministracionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly busqueda = viewChild(Busqueda);
  private readonly banderas = inject(ENTORNO).banderas;

  protected readonly filas = inject(FilasServicio);
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !tienePermiso(this.sesion.permisos(), PERMISO_USUARIOS),
  );
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_USUARIOS),
  );

  protected readonly datos = signal<readonly Usuario[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly estado = signal<FiltroDeEstado>('todos');
  protected readonly texto = signal('');

  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / this.filas.tamano())),
  );
  protected readonly visibles = computed(() => {
    const q = simplificarTexto(this.texto().trim());
    if (!q) return this.datos();
    return this.datos().filter((u) =>
      simplificarTexto(`${u.nombre} ${u.nombreAcceso}`).includes(q),
    );
  });
  protected readonly hayFiltro = computed(
    () => this.estado() !== 'todos' || this.texto().trim() !== '',
  );

  protected readonly opcionesEstado = [
    { valor: 'todos' as FiltroDeEstado, etiqueta: 'Todos' },
    { valor: 'activo' as FiltroDeEstado, etiqueta: 'Activos' },
    { valor: 'bloqueado' as FiltroDeEstado, etiqueta: 'Bloqueados' },
    { valor: 'desactivado' as FiltroDeEstado, etiqueta: 'Desactivados' },
  ];

  private readonly celdaAbrir = viewChild<TemplateRef<{ $implicit: Usuario }>>('celdaAbrir');
  protected readonly columnas = computed<ColumnaTabla<Usuario>[]>(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 3 },
    { clave: 'nombreAcceso', encabezado: 'Acceso', tipo: 'codigo', peso: 2 },
    { clave: 'estado', encabezado: 'Estado', valor: (u) => ETIQUETA_ESTADO_USUARIO[u.estado] },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAbrir() },
  ]);
  protected readonly claveFila = (u: Usuario) => u.id;

  /** Evita que una respuesta tardía de una consulta anterior pise a la más reciente. */
  private consulta = 0;

  constructor() {
    const atajos = inject(AtajosServicio);
    const destino = inject(DestroyRef);
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Nuevo usuario',
        accion: () => void this.nuevo(),
      }),
    );
    destino.onDestroy(
      atajos.registrar({
        tecla: 'Alt+B',
        alcance: 'pantalla',
        descripcion: 'Buscar en la lista',
        accion: () => this.busqueda()?.enfocar(),
      }),
    );
    recargarAlCambiarTamano(() => {
      if (!this.puedeVer()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    // Los permisos llegan después de montar la pantalla: se carga cuando ya se sabe que hay acceso.
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarUsuarios({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      estado: this.estado() === 'todos' ? null : (this.estado() as EstadoUsuario),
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

  protected cambiarEstado(valor: FiltroDeEstado | null): void {
    if (!valor || valor === this.estado()) return;
    this.estado.set(valor);
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected quitarFiltros(): void {
    this.texto.set('');
    if (this.estado() !== 'todos') this.cambiarEstado('todos');
  }

  protected accionVacia(): void {
    if (this.hayFiltro()) this.quitarFiltros();
    else void this.nuevo();
  }

  protected async nuevo(): Promise<void> {
    const ref = this.superposicion.abrirDialogo<UsuarioNuevoResultado>(UsuarioNuevo, {
      titulo: 'Nuevo usuario',
    });
    const r = await firstValueFrom(ref.cerrado);
    // Se vuelve a leer también si se cerró sin confirmar: el alta pudo quedar guardada (IT-339).
    void this.cargar();
    if (!r) return;
    const { usuario, temporal } = r;
    if (temporal) {
      // La temporal pasa por una cajita de un solo uso y no se guarda en este componente.
      const secreto = { valor: temporal.contrasenaTemporal as string | null };
      this.superposicion.abrirDialogo<void, DatosDeTemporal>(ContrasenaTemporal, {
        titulo: `Contraseña temporal de ${usuario.nombreAcceso}`,
        datos: { acceso: usuario.nombreAcceso, venceEn: temporal.venceEn, secreto },
      });
    } else if (this.banderas?.contrasenaInicialGeneradaPorServidor === true) {
      this.notificaciones.mostrar(
        `Usuario ${usuario.nombreAcceso} creado. Para darle una contraseña, restablézcala desde su ficha.`,
      );
    } else {
      this.notificaciones.mostrar(`Usuario ${usuario.nombreAcceso} creado`);
    }
  }

  protected async abrir(usuario: Usuario): Promise<void> {
    const ref = this.superposicion.abrirPanel(UsuarioDetalle, {
      titulo: `Usuario ${usuario.nombreAcceso}`,
      datos: usuario,
      ancho: 'amplio',
    });
    await firstValueFrom(ref.cerrado);
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
