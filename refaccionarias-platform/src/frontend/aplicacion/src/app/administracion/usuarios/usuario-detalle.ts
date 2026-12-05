import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import {
  AccionDeUsuario,
  AdministracionServicio,
  Asignacion,
  Empresa,
  ErrorUi,
  Pagina,
  Resultado,
  Rol,
  Sucursal,
  TipoAlcance,
  Usuario,
} from '@nucleo/administracion';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { OpcionSelector, Segmentado, Selector } from '@ui/pesados';
import { confirmar } from '../compartido/confirmacion';
import { ContrasenaTemporal, DatosDeTemporal } from '../compartido/contrasena-temporal';
import {
  ETIQUETA_ALCANCE,
  ETIQUETA_ESTADO_USUARIO,
  TONO_ESTADO_USUARIO,
} from '../compartido/etiquetas';
import { UsuarioAccesos } from './usuario-accesos';

interface DescripcionDeAccion {
  readonly etiqueta: string;
  readonly titulo: string;
  readonly confirmar: string;
  readonly destructiva: boolean;
  readonly mensaje: (u: Usuario) => string;
  readonly exito: string;
}

const ACCIONES: Readonly<Record<AccionDeUsuario, DescripcionDeAccion>> = {
  bloquear: {
    etiqueta: 'Bloquear',
    titulo: 'Bloquear usuario',
    confirmar: 'Bloquear',
    destructiva: true,
    mensaje: (u) =>
      `${u.nombre} no podrá iniciar sesión hasta que lo desbloquees. Se cerrarán sus sesiones abiertas.`,
    exito: 'Usuario bloqueado',
  },
  desbloquear: {
    etiqueta: 'Desbloquear',
    titulo: 'Desbloquear usuario',
    confirmar: 'Desbloquear',
    destructiva: false,
    mensaje: (u) => `${u.nombre} podrá volver a iniciar sesión.`,
    exito: 'Usuario desbloqueado',
  },
  desactivar: {
    etiqueta: 'Desactivar',
    titulo: 'Desactivar usuario',
    confirmar: 'Desactivar',
    destructiva: true,
    mensaje: (u) =>
      `${u.nombre} dejará de poder entrar al sistema. Su historia se conserva y puedes reactivarlo después.`,
    exito: 'Usuario desactivado',
  },
  reactivar: {
    etiqueta: 'Reactivar',
    titulo: 'Reactivar usuario',
    confirmar: 'Reactivar',
    destructiva: false,
    mensaje: (u) => `${u.nombre} podrá volver a iniciar sesión.`,
    exito: 'Usuario reactivado',
  },
};

const ACCIONES_POR_ESTADO: Readonly<Record<Usuario['estado'], readonly AccionDeUsuario[]>> = {
  activo: ['bloquear', 'desactivar'],
  bloqueado: ['desbloquear', 'desactivar'],
  desactivado: ['reactivar'],
};

/** Tope de páginas de 200 al traer un catálogo: un seguro contra un servidor que nunca termina. */
const MAXIMO_DE_PAGINAS_DE_CATALOGO = 25;

/**
 * Ficha de un usuario en un panel lateral (IT-016, alcance 2): edición del nombre con la versión,
 * cambios de estado, asignaciones de rol, historial de accesos y restablecer contraseña. Todo cambio se confirma antes de
 * llamar al servidor. Un 409 de versión no reenvía nada: ofrece recargar y la persona decide.
 */
@Component({
  selector: 'app-usuario-detalle',
  imports: [Aviso, Boton, Campo, Insignia, Segmentado, Selector, UsuarioAccesos],
  templateUrl: './usuario-detalle.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsuarioDetalle implements OnInit {
  private readonly api = inject(AdministracionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly usuario = signal(inject(DATOS_SUPERPOSICION) as Usuario);
  protected readonly nombre = signal(this.usuario().nombre);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly ocupado = signal(false);

  protected readonly asignaciones = signal<readonly Asignacion[] | null>(null);
  protected readonly roles = signal<readonly Rol[]>([]);
  protected readonly sucursales = signal<readonly Sucursal[]>([]);
  protected readonly empresa = signal<Empresa | null>(null);
  protected readonly rolElegido = signal<string | null>(null);
  protected readonly alcance = signal<TipoAlcance | null>('sucursal');
  protected readonly sucursalElegida = signal<string | null>(null);
  protected readonly errorRol = signal<string | null>(null);
  protected readonly errorSucursal = signal<string | null>(null);

  protected readonly puedeAsignar = computed(
    () =>
      tienePermiso(this.sesion.permisos(), 'core.rol.administrar') &&
      tienePermiso(this.sesion.permisos(), 'core.sucursal.administrar'),
  );
  protected readonly puedeRestablecer =
    inject(ENTORNO).banderas?.contrasenaInicialGeneradaPorServidor === true;

  protected readonly etiquetaEstado = computed(
    () => ETIQUETA_ESTADO_USUARIO[this.usuario().estado],
  );
  protected readonly tonoEstado = computed(() => TONO_ESTADO_USUARIO[this.usuario().estado]);
  protected readonly acciones = computed(() =>
    ACCIONES_POR_ESTADO[this.usuario().estado].map((clave) => ({ clave, ...ACCIONES[clave] })),
  );
  protected readonly nombreCambiado = computed(
    () => this.nombre().trim() !== '' && this.nombre().trim() !== this.usuario().nombre,
  );

  protected readonly opcionesRol = computed<OpcionSelector[]>(() =>
    this.roles().map((r) => ({
      valor: r.id,
      etiqueta: r.esSemilla ? `${r.nombre} (semilla)` : r.nombre,
    })),
  );
  protected readonly opcionesSucursal = computed<OpcionSelector[]>(() =>
    this.sucursales()
      .filter((s) => s.estado !== 'baja')
      .map((s) => ({ valor: s.id, etiqueta: `${s.codigo} · ${s.nombre}` })),
  );
  protected readonly opcionesAlcance = (['sucursal', 'empresa', 'organizacion'] as const).map(
    (valor) => ({ valor, etiqueta: ETIQUETA_ALCANCE[valor] }),
  );

  async ngOnInit(): Promise<void> {
    await this.cargarAsignaciones();
    if (this.puedeAsignar()) await this.cargarCatalogosDeAsignacion();
  }

  protected rolDe(a: Asignacion): string {
    return this.roles().find((r) => r.id === a.rolId)?.nombre ?? 'Rol';
  }

  protected alcanceDe(a: Asignacion): string {
    if (a.tipoAlcance === 'sucursal') {
      const s = this.sucursales().find((x) => x.id === a.alcanceId);
      return s ? `Sucursal ${s.codigo} · ${s.nombre}` : 'Una sucursal';
    }
    return ETIQUETA_ALCANCE[a.tipoAlcance];
  }

  private async cargarAsignaciones(): Promise<void> {
    const r = await this.api.listarAsignaciones(this.usuario().id);
    if (r.ok) this.asignaciones.set(r.valor);
    else this.error.set(r.error);
  }

  /**
   * Trae los catálogos que la asignación necesita. El servidor admite hasta 200 por página: si hay más
   * roles o sucursales, se recorren todas las páginas; si alguna falla, se avisa en vez de dejar un
   * catálogo incompleto sin decirlo.
   */
  private async cargarCatalogosDeAsignacion(): Promise<void> {
    const [roles, sucursales, empresa] = await Promise.all([
      this.todasLasPaginas((pagina) => this.api.listarRoles({ pagina, tamano: 200 })),
      this.todasLasPaginas((pagina) => this.api.listarSucursales({ pagina, tamano: 200 })),
      this.api.obtenerEmpresaPropia(),
    ]);
    if (roles.datos) this.roles.set(roles.datos);
    if (sucursales.datos) this.sucursales.set(sucursales.datos);
    if (empresa.ok) this.empresa.set(empresa.valor);
    const incompleto = roles.error ?? sucursales.error;
    if (incompleto && !this.error()) this.error.set(incompleto);
  }

  private async todasLasPaginas<T>(
    pedir: (pagina: number) => Promise<Resultado<Pagina<T>>>,
  ): Promise<{ datos: readonly T[] | null; error: ErrorUi | null }> {
    let datos: readonly T[] = [];
    for (let pagina = 1; pagina <= MAXIMO_DE_PAGINAS_DE_CATALOGO; pagina++) {
      const r = await pedir(pagina);
      if (!r.ok) return { datos: pagina === 1 ? null : datos, error: r.error };
      datos = [...datos, ...r.valor.datos];
      if (datos.length >= r.valor.total || r.valor.datos.length === 0) break;
    }
    return { datos, error: null };
  }

  /** Vuelve a leer el usuario y sus asignaciones: tras un 409 es la única vía, y descarta lo escrito. */
  protected async recargar(): Promise<void> {
    this.ocupado.set(true);
    const r = await this.api.obtenerUsuario(this.usuario().id);
    if (r.ok) {
      this.usuario.set(r.valor);
      this.nombre.set(r.valor.nombre);
      this.error.set(null);
      await this.cargarAsignaciones();
    } else {
      this.error.set(r.error);
    }
    this.ocupado.set(false);
  }

  protected async guardarNombre(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || !this.nombreCambiado()) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.editarUsuario(
      this.usuario().id,
      this.nombre().trim(),
      this.usuario().version,
    );
    this.ocupado.set(false);
    if (r.ok) {
      this.usuario.set(r.valor);
      this.nombre.set(r.valor.nombre);
      this.notificaciones.mostrar('Nombre guardado');
    } else {
      this.error.set(r.error);
    }
  }

  protected async cambiarEstado(accion: AccionDeUsuario): Promise<void> {
    if (this.ocupado()) return;
    const d = ACCIONES[accion];
    const acepta = await confirmar(this.superposicion, {
      titulo: d.titulo,
      mensaje: d.mensaje(this.usuario()),
      textoConfirmar: d.confirmar,
      destructiva: d.destructiva,
    });
    if (!acepta) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.cambiarEstadoDeUsuario(this.usuario().id, accion);
    this.ocupado.set(false);
    if (r.ok) {
      this.usuario.set(r.valor);
      this.notificaciones.mostrar(d.exito);
    } else {
      this.error.set(r.error);
    }
  }

  protected async restablecer(): Promise<void> {
    if (this.ocupado()) return;
    const u = this.usuario();
    const acepta = await confirmar(this.superposicion, {
      titulo: 'Restablecer contraseña',
      mensaje: `Se cerrarán las sesiones de ${u.nombre}, se desbloqueará su cuenta y recibirá una contraseña temporal que tendrá que cambiar al entrar. La temporal se muestra una sola vez.`,
      textoConfirmar: 'Restablecer',
      destructiva: true,
    });
    if (!acepta) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.restablecerContrasena(u.id);
    if (!r.ok) {
      this.ocupado.set(false);
      this.error.set(r.error);
      return;
    }
    // La temporal pasa por una cajita de un solo uso y no se guarda en este componente.
    const secreto = { valor: r.valor.contrasenaTemporal as string | null };
    this.superposicion.abrirDialogo<void, DatosDeTemporal>(ContrasenaTemporal, {
      titulo: `Contraseña temporal de ${u.nombreAcceso}`,
      datos: { acceso: u.nombreAcceso, venceEn: r.valor.venceEn, secreto },
    });
    await this.recargar();
    this.ocupado.set(false);
  }

  protected async agregarAsignacion(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    const tipo = this.alcance();
    this.errorRol.set(this.rolElegido() ? null : 'Elige el rol que se va a asignar.');
    this.errorSucursal.set(
      tipo !== 'sucursal' || this.sucursalElegida() ? null : 'Elige la sucursal.',
    );
    if (this.errorRol() || this.errorSucursal() || !tipo) return;
    const alcanceId =
      tipo === 'organizacion'
        ? this.usuario().organizacionId
        : tipo === 'empresa'
          ? this.empresa()?.id
          : this.sucursalElegida();
    if (!alcanceId) {
      this.error.set({
        clase: 'no-existe',
        mensaje: 'No se pudo determinar el alcance. Recarga e inténtalo de nuevo.',
        recargar: false,
      });
      return;
    }
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.asignar(this.usuario().id, {
      rolId: this.rolElegido() as string,
      tipoAlcance: tipo,
      alcanceId,
    });
    this.ocupado.set(false);
    if (r.ok) {
      this.rolElegido.set(null);
      this.sucursalElegida.set(null);
      this.notificaciones.mostrar('Asignación agregada');
      await this.cargarAsignaciones();
    } else {
      this.error.set(r.error);
    }
  }

  protected async quitarAsignacion(a: Asignacion): Promise<void> {
    if (this.ocupado()) return;
    const acepta = await confirmar(this.superposicion, {
      titulo: 'Quitar asignación',
      mensaje: `Se quitará el rol «${this.rolDe(a)}» (${this.alcanceDe(a)}) a ${this.usuario().nombre}. Perderá los permisos que solo ese rol le daba.`,
      textoConfirmar: 'Quitar',
      destructiva: true,
    });
    if (!acepta) return;
    this.ocupado.set(true);
    this.error.set(null);
    const r = await this.api.quitarAsignacion(this.usuario().id, a.id);
    this.ocupado.set(false);
    if (r.ok) {
      this.notificaciones.mostrar('Asignación quitada');
      await this.cargarAsignaciones();
    } else {
      this.error.set(r.error);
    }
  }
}
