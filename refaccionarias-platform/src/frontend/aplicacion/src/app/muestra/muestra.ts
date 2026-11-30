import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { LucidePlus, LucideSearch, LucideTrash } from '@lucide/angular';
import {
  Aviso,
  Boton,
  Busqueda,
  Campo,
  ClaveFila,
  ColumnaTabla,
  Contador,
  NotificacionServicio,
  Notificaciones,
  OpcionSegmentada,
  OpcionSelector,
  Pestana,
  Pestanas,
  Segmentado,
  Selector,
  EstadoVacio,
  Esqueleto,
  Insignia,
  ModoSeleccion,
  OrdenTabla,
  SuperposicionServicio,
  Tabla,
  Tecla,
} from '@ui';

interface FilaMuestra {
  id: number;
  codigo: string;
  descripcion: string;
  importe: number;
}

/**
 * Página de muestra del Design System (IT-002, T5; ampliada en IT-006, T6). Solo existe en
 * desarrollo (/muestra): muestra cada componente en cada estado para revisarlo a ojo. Los textos
 * son de ejemplo, no de negocio. Cada zona marcada con `data-zona` tiene un solo botón primario.
 */
@Component({
  selector: 'app-muestra',
  imports: [
    Aviso,
    Boton,
    Busqueda,
    Campo,
    Contador,
    EstadoVacio,
    Esqueleto,
    Insignia,
    Notificaciones,
    Pestanas,
    Segmentado,
    Selector,
    Tabla,
    Tecla,
  ],
  templateUrl: './muestra.html',
  styleUrl: './muestra.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Muestra {
  protected readonly iconos = { agregar: LucidePlus, buscar: LucideSearch, eliminar: LucideTrash };
  protected readonly texto = signal('Texto de ejemplo');
  protected readonly vacio = signal('');

  protected readonly textoBusqueda = signal('');
  protected readonly textoLista = signal('');
  protected readonly ultimaBusqueda = signal('');
  protected readonly ultimaAccion = signal('');

  protected readonly columnas: ColumnaTabla<FilaMuestra>[] = [
    { clave: 'codigo', encabezado: 'Código', tipo: 'codigo', ordenable: true },
    { clave: 'descripcion', encabezado: 'Descripción', peso: 3, ordenable: true },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra',
      ordenable: true,
      valor: (f) => f.importe.toFixed(2),
    },
  ];
  protected readonly claveFila = (f: FilaMuestra): ClaveFila => f.id;
  protected readonly modo = signal<ModoSeleccion>('ninguna');
  protected readonly cargando = signal(false);
  protected readonly cantidad = signal(25);
  protected readonly seleccion = signal<readonly ClaveFila[]>([]);
  protected readonly orden = signal<OrdenTabla | null>(null);
  protected readonly activada = signal('ninguna');
  protected readonly filas = computed(() => {
    const filas = Array.from({ length: this.cantidad() }, (_, i): FilaMuestra => ({
      id: i + 1,
      codigo: `EJ-${String(i + 1).padStart(5, '0')}`,
      descripcion: `Elemento de ejemplo ${i + 1}`,
      importe: (i + 1) * 12.5,
    }));
    const o = this.orden();
    if (!o) return filas;
    const signo = o.direccion === 'ascendente' ? 1 : -1;
    const clave = o.clave as keyof FilaMuestra;
    return [...filas].sort((a, b) =>
      a[clave] < b[clave] ? -signo : a[clave] > b[clave] ? signo : 0,
    );
  });

  protected readonly almacenes: OpcionSelector[] = [
    { valor: 'central', etiqueta: 'Almacén central' },
    { valor: 'norte', etiqueta: 'Bodega norte' },
    { valor: 'sur', etiqueta: 'Bodega sur', deshabilitada: true },
    { valor: 'arbol', etiqueta: 'Sucursal Árbol' },
    { valor: 'centro', etiqueta: 'Sucursal centro' },
  ];
  protected readonly almacenSimple = signal<string | null>(null);
  protected readonly almacenBuscable = signal<string | null>('norte');
  protected readonly almacenConError = signal<string | null>(null);

  protected readonly vistas: OpcionSegmentada[] = [
    { valor: 'lista', etiqueta: 'Lista' },
    { valor: 'tarjetas', etiqueta: 'Tarjetas' },
  ];
  protected readonly periodos: OpcionSegmentada[] = [
    { valor: 'dia', etiqueta: 'Día' },
    { valor: 'semana', etiqueta: 'Semana' },
    { valor: 'mes', etiqueta: 'Mes' },
    { valor: 'anio', etiqueta: 'Año', deshabilitada: true },
  ];
  protected readonly vista = signal<string | null>('lista');
  protected readonly periodo = signal<string | null>('semana');

  protected readonly secciones: Pestana[] = [
    { clave: 'datos', etiqueta: 'Datos' },
    { clave: 'historial', etiqueta: 'Historial' },
    { clave: 'notas', etiqueta: 'Notas' },
    { clave: 'archivo', etiqueta: 'Archivo', deshabilitada: true },
  ];
  protected readonly seccionAutomatica = signal<string | null>('datos');
  protected readonly seccionManual = signal<string | null>('datos');

  protected readonly cantidadTactil = signal(3);
  protected readonly cantidadCompacta = signal(1);
  protected readonly cantidadAcotada = signal(5);

  private readonly notificaciones = inject(NotificacionServicio);

  protected notificar(): void {
    this.notificaciones.mostrar('Cambios guardados');
  }

  protected notificarEnCola(): void {
    this.notificaciones.mostrar('Primera notificación');
    this.notificaciones.mostrar('Segunda notificación');
  }

  protected notificarReemplazando(): void {
    this.notificaciones.mostrar('Esta sustituye a las demás', { reemplazar: true });
  }

  private readonly superposicion = inject(SuperposicionServicio);
  private readonly contenidoPanel = viewChild.required<TemplateRef<never>>('contenidoPanel');
  private readonly contenidoDialogo = viewChild.required<TemplateRef<never>>('contenidoDialogo');
  private readonly contenidoConfirmacion =
    viewChild.required<TemplateRef<never>>('contenidoConfirmacion');
  protected readonly resultado = signal('ninguno');
  protected readonly notaPanel = signal('');
  protected readonly notaDialogo = signal('');

  protected abrirPanel(): void {
    this.superposicion
      .abrirPanel<string>(this.contenidoPanel(), { titulo: 'Panel de ejemplo' })
      .cerrado.subscribe((r) => this.resultado.set(r ?? 'cerrado sin resultado'));
  }

  protected abrirDialogo(): void {
    this.superposicion
      .abrirDialogo<string>(this.contenidoDialogo(), { titulo: 'Diálogo de ejemplo' })
      .cerrado.subscribe((r) => this.resultado.set(r ?? 'cerrado sin resultado'));
  }

  protected abrirConfirmacion(): void {
    this.superposicion
      .abrirDialogo<string>(this.contenidoConfirmacion(), {
        titulo: '¿Confirmas esta acción?',
        rol: 'alertdialog',
      })
      .cerrado.subscribe((r) => this.resultado.set(r ?? 'cerrado sin resultado'));
  }
}
