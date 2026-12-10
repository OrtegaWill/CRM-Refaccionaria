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
import {
  AtajosServicio,
  DispositivoServicio,
  SesionServicio,
  TipoDispositivo,
  formatearFechaHora,
  tienePermiso,
} from '@nucleo';
import {
  AccionDeDispositivo,
  Dispositivo,
  DispositivosServicio,
  ETIQUETA_ESTADO_DISPOSITIVO,
  ETIQUETA_TIPO_DISPOSITIVO,
  EstadoDispositivo,
  TIPOS_DE_DISPOSITIVO,
} from '@nucleo/dispositivo';
import { ErrorUi } from '@nucleo/administracion';
import { Aviso, Boton, EstadoVacio, NotificacionServicio, SuperposicionServicio, Tecla } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  OpcionSelector,
  Selector,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { confirmar } from '../compartido/confirmacion';
import { CodigoPc, DatosDeCodigo } from './codigo-pc';
import { PcNueva } from './pc-nueva';

export const PERMISO_PCS = 'syn.dispositivo.administrar';

type FiltroDeEstado = 'todos' | EstadoDispositivo;
type FiltroDeTipo = 'todos' | TipoDispositivo;

interface Textos {
  readonly titulo: string;
  readonly confirmar: string;
  readonly destructiva: boolean;
  readonly mensaje: (nombre: string) => string;
  readonly hecho: (nombre: string) => string;
}

/** Textos de cada acción sobre una PC: la revocación es definitiva y pide escribir el nombre. */
const ACCIONES: Readonly<Record<AccionDeDispositivo, Textos>> = {
  suspender: {
    titulo: 'Suspender PC',
    confirmar: 'Suspender',
    destructiva: false,
    mensaje: (n) =>
      `${n} dejará de poder operar de inmediato. Lo que tenga capturado se conserva en su pantalla. Podrás reactivarla cuando quieras.`,
    hecho: (n) => `PC ${n} suspendida`,
  },
  reactivar: {
    titulo: 'Reactivar PC',
    confirmar: 'Reactivar',
    destructiva: false,
    mensaje: (n) => `${n} volverá a poder iniciar sesión y operar.`,
    hecho: (n) => `PC ${n} reactivada`,
  },
  revocar: {
    titulo: 'Revocar PC',
    confirmar: 'Revocar',
    destructiva: true,
    mensaje: (n) =>
      `Revocar es definitivo: ${n} no podrá volver a operar. Para usar esa computadora otra vez habrá que activarla de nuevo, como otra PC.`,
    hecho: (n) => `PC ${n} revocada`,
  },
};

/**
 * PCs (`/administracion/pcs`, IT-017, alcance 4; SPEC-SYN-001 §5 y §7; permiso
 * `syn.dispositivo.administrar`): lista con filtros por estado y tipo, registro de una PC, código de
 * activación (se muestra una sola vez) y suspender, reactivar y revocar con confirmación. La PC desde
 * la que se trabaja no ofrece suspender ni revocar (DEC-091, DEC-094); si el servidor responde 422, lo explica.
 */
@Component({
  selector: 'app-pcs',
  imports: [AjusteFilas, Aviso, Boton, EstadoVacio, InterruptorFilas, Selector, Tabla, Tecla],
  templateUrl: './pcs.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Pcs {
  private readonly api = inject(DispositivosServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly dispositivo = inject(DispositivoServicio);
  protected readonly filas = inject(FilasServicio);

  protected readonly puedeVer = computed(() => tienePermiso(this.sesion.permisos(), PERMISO_PCS));
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());

  protected readonly datos = signal<readonly Dispositivo[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);
  /** Error de una acción (suspender, revocar…), con su explicación. */
  protected readonly errorAccion = signal<string | null>(null);
  protected readonly ocupada = signal(false);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  protected readonly estado = signal<FiltroDeEstado | null>('todos');
  protected readonly tipo = signal<FiltroDeTipo | null>('todos');

  protected readonly paginas = computed(() =>
    Math.max(1, Math.ceil(this.total() / this.filas.tamano())),
  );
  protected readonly hayFiltro = computed(
    () => (this.estado() ?? 'todos') !== 'todos' || (this.tipo() ?? 'todos') !== 'todos',
  );

  protected readonly opcionesEstado: readonly OpcionSelector<FiltroDeEstado>[] = [
    { valor: 'todos', etiqueta: 'Todos los estados' },
    { valor: 'pendiente', etiqueta: 'Pendientes' },
    { valor: 'activa', etiqueta: 'Activas' },
    { valor: 'suspendida', etiqueta: 'Suspendidas' },
    { valor: 'revocada', etiqueta: 'Revocadas' },
  ];
  protected readonly opcionesTipo: readonly OpcionSelector<FiltroDeTipo>[] = [
    { valor: 'todos', etiqueta: 'Todos los tipos' },
    ...TIPOS_DE_DISPOSITIVO.map((t) => ({
      valor: t as FiltroDeTipo,
      etiqueta: ETIQUETA_TIPO_DISPOSITIVO[t],
    })),
  ];

  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: Dispositivo }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<Dispositivo>[]>(() => [
    {
      clave: 'nombre',
      encabezado: 'Nombre',
      peso: 3,
      valor: (p) => (this.esPropia(p) ? `${p.nombre} (esta PC)` : p.nombre),
    },
    { clave: 'tipo', encabezado: 'Tipo', valor: (p) => ETIQUETA_TIPO_DISPOSITIVO[p.tipo] },
    { clave: 'estado', encabezado: 'Estado', valor: (p) => ETIQUETA_ESTADO_DISPOSITIVO[p.estado] },
    {
      clave: 'ultimaActividadEn',
      encabezado: 'Última actividad',
      valor: (p) =>
        p.ultimaActividadEn ? formatearFechaHora(p.ultimaActividadEn) : 'Sin actividad',
      peso: 2,
    },
    { clave: 'acciones', encabezado: 'Acciones', peso: 4, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: Dispositivo) => p.id;

  /** Evita que una respuesta tardía de una consulta anterior pise a la más reciente. */
  private consulta = 0;

  constructor() {
    inject(DestroyRef).onDestroy(
      inject(AtajosServicio).registrar({
        tecla: 'Alt+N',
        alcance: 'pantalla',
        descripcion: 'Registrar PC',
        accion: () => void this.registrar(),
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

  /** La PC desde la que se opera: no se suspende ni se revoca (DEC-091, DEC-094). */
  protected esPropia(p: Dispositivo): boolean {
    return p.id === this.dispositivo.dispositivoId();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const estado = this.estado() ?? 'todos';
    const tipo = this.tipo() ?? 'todos';
    const r = await this.api.listar({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
      estado: estado === 'todos' ? null : estado,
      tipo: tipo === 'todos' ? null : tipo,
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

  protected cambiarTipo(valor: FiltroDeTipo | null): void {
    if (!valor || valor === this.tipo()) return;
    this.tipo.set(valor);
    this.pagina.set(1);
    void this.cargar();
  }

  protected quitarFiltros(): void {
    this.estado.set('todos');
    this.tipo.set('todos');
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(pagina: number): void {
    if (pagina < 1 || pagina > this.paginas() || pagina === this.pagina()) return;
    this.pagina.set(pagina);
    void this.cargar();
  }

  protected accionVacia(): void {
    if (this.hayFiltro()) this.quitarFiltros();
    else void this.registrar();
  }

  protected async registrar(): Promise<void> {
    const ref = this.superposicion.abrirDialogo<Dispositivo>(PcNueva, { titulo: 'Registrar PC' });
    const pc = await firstValueFrom(ref.cerrado);
    // Se vuelve a leer también si se cerró sin confirmar: el registro pudo quedar guardado (IT-339).
    void this.cargar();
    if (!pc) return;
    this.notificaciones.mostrar(`PC ${pc.nombre} registrada. Genera su código para activarla.`);
  }

  protected async generarCodigo(pc: Dispositivo): Promise<void> {
    if (this.ocupada()) return;
    this.ocupada.set(true);
    this.errorAccion.set(null);
    const r = await this.api.generarCodigo(pc.id);
    this.ocupada.set(false);
    if (!r.ok) {
      this.errorAccion.set(r.error.mensaje);
      return;
    }
    // El código pasa por una cajita de un solo uso y no se guarda en este componente.
    const secreto = { valor: r.valor.codigo as string | null };
    this.superposicion.abrirDialogo<void, DatosDeCodigo>(CodigoPc, {
      titulo: `Código de ${pc.nombre}`,
      datos: { nombre: pc.nombre, venceEn: r.valor.venceEn, secreto },
    });
  }

  protected async cambiar(pc: Dispositivo, accion: AccionDeDispositivo): Promise<void> {
    if (this.ocupada()) return;
    if (accion !== 'reactivar' && this.esPropia(pc)) return;
    const t = ACCIONES[accion];
    const acepta = await confirmar(this.superposicion, {
      titulo: t.titulo,
      mensaje: t.mensaje(pc.nombre),
      textoConfirmar: t.confirmar,
      destructiva: t.destructiva,
      // La revocación es reforzada: se escribe el nombre de la PC.
      ...(accion === 'revocar' ? { palabraClave: pc.nombre } : {}),
    });
    if (!acepta) return;
    this.ocupada.set(true);
    this.errorAccion.set(null);
    const r = await this.api.cambiarEstado(pc.id, accion);
    this.ocupada.set(false);
    if (r.ok) {
      this.notificaciones.mostrar(t.hecho(pc.nombre));
    } else {
      this.errorAccion.set(r.error.mensaje);
    }
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
