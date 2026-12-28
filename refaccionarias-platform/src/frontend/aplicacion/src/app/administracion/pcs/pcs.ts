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
  DispositivosEdicionServicio,
  DispositivosServicio,
  ETIQUETA_ESTADO_DISPOSITIVO,
  ETIQUETA_METODO,
  ETIQUETA_TIPO_DISPOSITIVO,
  EstadoDispositivo,
  TIPOS_DE_DISPOSITIVO,
  esTelefonoOTableta,
  etiquetaDeProteccion,
} from '@nucleo/dispositivo';
import { EquipoServicio } from '@nucleo/dispositivo/equipo.servicio';
import { ErrorUi } from '@nucleo/administracion';
import {
  Aviso,
  Boton,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
  Tecla,
} from '@ui';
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
import { PERMISO_BITACORA } from '../compartido/permisos';
import { CodigoPc, DatosDeCodigo } from './codigo-pc';
import { DatosDeHistorial, HistorialPc } from './historial-pc';
import { DatosDeEdicionDePc, MENSAJE_PC_CAMBIADA, PcNueva, ResultadoDePcNueva } from './pc-nueva';

export const PERMISO_PCS = 'syn.dispositivo.administrar';

/** Suspendida no se autoriza de nuevo: primero se reactiva o se revoca (enmienda de SPEC-SYN-001 §7; IT-1064). */
export const AYUDA_SUSPENDIDA =
  'Para autorizarla de nuevo, reactívala si va a seguir en uso, o revócala si se reemplaza.';
/** IT-1064: qué significa cada valor de la columna «Método». */
export const AYUDA_METODO =
  'Equipo: autorizado con un certificado instalado en el equipo. Navegador: autorizada desde el navegador.';
/** IT-1064: qué significa cada valor de la columna «Protección» (las etiquetas no cambian). */
export const AYUDA_PROTECCION =
  'Dónde guarda la PC su permiso: TPM es el chip de seguridad; Software, el almacén de Windows; Archivo, un archivo protegido.';
/** 422 `nombre_repetido` al autorizar de nuevo: otra PC ya usa ese nombre. */
export const MENSAJE_AUTORIZAR_NOMBRE_REPETIDO =
  'Ya existe otra PC con ese nombre en esta sucursal. Renombra una de las dos y vuelve a autorizar.';

/** Hora `HH:mm` en la zona de la sucursal (la del navegador de la sucursal). */
export function horaDe(iso: string): string {
  return new Date(iso).toLocaleTimeString('es-MX', {
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  });
}

/** El código de la PC sigue vigente (su vencimiento aún no llega). */
export const tieneCodigoVigente = (p: Dispositivo, ahora = Date.now()): boolean =>
  !!p.codigoVenceEn && new Date(p.codigoVenceEn).getTime() > ahora;

type FiltroDeEstado = 'todos' | EstadoDispositivo;
type FiltroDeTipo = 'todos' | TipoDispositivo;

interface Textos {
  readonly titulo: string;
  readonly confirmar: string;
  readonly destructiva: boolean;
  readonly mensaje: (nombre: string) => string;
  readonly hecho: (nombre: string) => string;
}

/** Textos de cada acción sobre una PC: la revocación pide escribir el nombre. */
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
      `Revocar cierra las sesiones abiertas de ${n} y deja de poder operar. Para usarla otra vez, autorízala de nuevo con un código: conserva su nombre, su caja y su historial.`,
    hecho: (n) => `PC ${n} revocada`,
  },
};

/**
 * PCs (`/administracion/pcs`, IT-017, alcance 4; SPEC-SYN-001 §5 y §7; permiso
 * `syn.dispositivo.administrar`): lista con filtros por estado y tipo, registro de una PC, código de
 * activación (se muestra una sola vez) y suspender, reactivar y revocar con confirmación. IT-851: método, protección
 * y hora del código vigente (nunca el código ni la huella), editar, anular código, autorizar de nuevo e historial. La PC desde
 * la que se trabaja no ofrece suspender ni revocar (DEC-091, DEC-094); si el servidor responde 422, lo explica.
 */
@Component({
  selector: 'app-pcs',
  imports: [
    AjusteFilas,
    Aviso,
    Boton,
    EstadoVacio,
    Insignia,
    InterruptorFilas,
    Selector,
    Tabla,
    Tecla,
  ],
  templateUrl: './pcs.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Pcs {
  private readonly api = inject(DispositivosServicio);
  private readonly edicion = inject(DispositivosEdicionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly dispositivo = inject(DispositivoServicio);
  private readonly equipo = inject(EquipoServicio);
  protected readonly filas = inject(FilasServicio);

  protected readonly puedeVer = computed(() => tienePermiso(this.sesion.permisos(), PERMISO_PCS));
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** «Historial» solo con `core.bitacora.consultar`. */
  protected readonly puedeVerHistorial = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_BITACORA),
  );
  protected readonly ayudaSuspendida = AYUDA_SUSPENDIDA;
  protected readonly ayudaMetodo = AYUDA_METODO;
  protected readonly ayudaProteccion = AYUDA_PROTECCION;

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
  private readonly celdaMetodo = viewChild<TemplateRef<{ $implicit: Dispositivo }>>('celdaMetodo');
  private readonly celdaProteccion =
    viewChild<TemplateRef<{ $implicit: Dispositivo }>>('celdaProteccion');
  protected readonly metodoDe = (p: Dispositivo) => ETIQUETA_METODO[p.metodo] ?? '—';
  protected readonly proteccionDe = (p: Dispositivo) => etiquetaDeProteccion(p.proteccion);
  /** «Anular código» con código vigente, salvo en una suspendida (enmienda §7: solo reactivar, revocar o editar). */
  protected readonly codigoVigente = (p: Dispositivo) =>
    p.estado !== 'suspendida' && tieneCodigoVigente(p);
  protected readonly columnas = computed<ColumnaTabla<Dispositivo>[]>(() => [
    {
      clave: 'nombre',
      encabezado: 'Nombre',
      peso: 3,
      valor: (p) => (this.esPropia(p) ? `${p.nombre} (esta PC)` : p.nombre),
    },
    { clave: 'tipo', encabezado: 'Tipo', valor: (p) => ETIQUETA_TIPO_DISPOSITIVO[p.tipo] },
    { clave: 'estado', encabezado: 'Estado', valor: (p) => ETIQUETA_ESTADO_DISPOSITIVO[p.estado] },
    { clave: 'metodo', encabezado: 'Método', plantilla: this.celdaMetodo() },
    { clave: 'proteccion', encabezado: 'Protección', plantilla: this.celdaProteccion() },
    {
      clave: 'codigoVenceEn',
      encabezado: 'Código sin usar',
      valor: (p) => (tieneCodigoVigente(p) ? `Hasta las ${horaDe(p.codigoVenceEn!)}` : '—'),
    },
    {
      clave: 'ultimaActividadEn',
      encabezado: 'Última actividad',
      valor: (p) =>
        p.ultimaActividadEn ? formatearFechaHora(p.ultimaActividadEn) : 'Sin actividad',
      peso: 2,
    },
    // IT-1072: hasta seis botones juntos (activa con código: Suspender, Revocar, Editar, Autorizar de nuevo, Anular código e
    // Historial). Con este mínimo no se recortan dentro de la celda: si no caben, la tabla se desplaza de lado (regla de Ortega).
    {
      clave: 'acciones',
      encabezado: 'Acciones',
      peso: 4,
      minimo: 14,
      plantilla: this.celdaAcciones(),
    },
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

  /**
   * La PC desde la que se opera: no se suspende ni se revoca (DEC-091, DEC-094). Se reconoce por su certificado
   * (IT-850) o, en el método anterior, por la identidad del navegador.
   */
  protected esPropia(p: Dispositivo): boolean {
    return p.id === (this.equipo.dispositivoId() ?? this.dispositivo.dispositivoId());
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
    const ref = this.superposicion.abrirDialogo<ResultadoDePcNueva>(PcNueva, {
      titulo: 'Registrar PC',
    });
    const pc = await firstValueFrom(ref.cerrado);
    // Se vuelve a leer también si se cerró sin confirmar: el registro pudo quedar guardado (IT-339).
    void this.cargar();
    if (!pc || pc === 'releer') return;
    this.notificaciones.mostrar(`PC ${pc.nombre} registrada. Genera su código para activarla.`);
  }

  /** Editar nombre y tipo (IT-851, tarea 6): el mismo formulario del registro, con la `version` leída. */
  protected async editar(pc: Dispositivo): Promise<void> {
    if (this.ocupada()) return;
    this.errorAccion.set(null);
    const ref = this.superposicion.abrirDialogo<ResultadoDePcNueva, DatosDeEdicionDePc>(PcNueva, {
      titulo: `Editar ${pc.nombre}`,
      datos: { pc },
    });
    const r = await firstValueFrom(ref.cerrado);
    if (r === 'releer') this.errorAccion.set(MENSAJE_PC_CAMBIADA);
    else if (r) this.notificaciones.mostrar(`PC ${r.nombre} guardada`);
    void this.cargar();
  }

  /**
   * Autorizar de nuevo (IT-851, tarea 4): confirma con el nombre y su efecto, pide un código y lo muestra una sola
   * vez. Cuando la PC lo use, el permiso anterior deja de servir.
   */
  protected async autorizarDeNuevo(pc: Dispositivo): Promise<void> {
    if (this.ocupada() || pc.estado === 'suspendida' || pc.estado === 'pendiente') return;
    const acepta = await confirmar(this.superposicion, {
      titulo: `Autorizar de nuevo ${pc.nombre}`,
      mensaje: `Se genera un código para ${pc.nombre}. Cuando la PC lo use, el permiso anterior deja de servir; conserva nombre, caja e historial.`,
      textoConfirmar: 'Generar código',
      destructiva: false,
    });
    if (!acepta) return;
    await this.generarCodigo(pc, true);
  }

  /** Anular el código vigente (IT-851, tarea 5). Un 204 sin código vigente no es error. */
  protected async anularCodigo(pc: Dispositivo): Promise<void> {
    if (this.ocupada()) return;
    const acepta = await confirmar(this.superposicion, {
      titulo: 'Anular código',
      mensaje: `El código vigente de ${pc.nombre} dejará de servir. Podrás generar otro cuando haga falta.`,
      textoConfirmar: 'Anular código',
      destructiva: true,
    });
    if (!acepta) return;
    this.ocupada.set(true);
    this.errorAccion.set(null);
    const r = await this.edicion.anularCodigo(pc.id);
    this.ocupada.set(false);
    if (r.ok) this.notificaciones.mostrar(`Código de ${pc.nombre} anulado`);
    else this.errorAccion.set(r.error.mensaje);
    void this.cargar();
  }

  /** Historial de la PC en la bitácora (IT-851, tarea 7). */
  protected historial(pc: Dispositivo): void {
    if (!this.puedeVerHistorial()) return;
    this.superposicion.abrirDialogo<void, DatosDeHistorial>(HistorialPc, {
      titulo: `Historial de ${pc.nombre}`,
      datos: { id: pc.id, nombre: pc.nombre },
    });
  }

  protected async generarCodigo(pc: Dispositivo, deNuevo = false): Promise<void> {
    if (this.ocupada()) return;
    this.ocupada.set(true);
    this.errorAccion.set(null);
    const r = await this.api.generarCodigo(pc.id);
    this.ocupada.set(false);
    if (!r.ok) {
      this.errorAccion.set(
        deNuevo && r.error.codigo === 'syn.dispositivo.nombre_repetido'
          ? MENSAJE_AUTORIZAR_NOMBRE_REPETIDO
          : r.error.mensaje,
      );
      return;
    }
    // El código pasa por una cajita de un solo uso y no se guarda en este componente.
    const secreto = { valor: r.valor.codigo as string | null };
    const ref = this.superposicion.abrirDialogo<void, DatosDeCodigo>(CodigoPc, {
      titulo: `Código de ${pc.nombre}`,
      datos: {
        nombre: pc.nombre,
        venceEn: r.valor.venceEn,
        secreto,
        // IT-1064: el servidor da `navegador` a toda PC sin huella, también a una nueva (pendiente, sin método);
        // en la fase 1 esa se autoriza con el programa de Windows.
        enGuion: pc.metodo === 'equipo' || pc.estado === 'pendiente',
        // IT-1118: manda sobre `enGuion`, sin importar el método ni el estado.
        enMovil: esTelefonoOTableta(pc.tipo),
      },
    });
    // Al autorizar de nuevo, la lista se vuelve a leer al cerrar: muestra la hora del código vigente.
    if (deNuevo) {
      await firstValueFrom(ref.cerrado);
      void this.cargar();
    }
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
