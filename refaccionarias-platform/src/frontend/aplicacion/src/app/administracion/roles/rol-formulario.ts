import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { PermisoDelCatalogo, PermisoDeRol, Rol, RolDetalle } from '@nucleo/administracion';
import { AdministracionServicio, ErrorUi } from '@nucleo/administracion';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { guardarCierreConEnvio } from '../usuarios/usuario-nuevo';

const PREGUNTA_ROL_EN_VUELO = {
  titulo: 'Cambio de rol sin respuesta',
  mensaje:
    'El rol puede haber quedado guardado o copiado. Si cierras ahora, revisa la lista antes de repetirlo. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin confirmar',
  destructiva: true,
} as const;

/** `null`: rol nuevo. Con un rol: editarlo, o solo verlo si es semilla (plantilla de la plataforma). */
export type DatosDeRolFormulario = Rol | null;

interface GrupoDePermisos {
  readonly modulo: string;
  readonly permisos: readonly PermisoDelCatalogo[];
}

/**
 * Alta, edición y copia de un rol (IT-016, alcance 3). Los permisos salen del catálogo
 * `GET /core/permisos`; el límite solo se ofrece si el permiso lo admite (`admiteLimite`). Un rol
 * semilla es de solo lectura: se copia. El panel se cierra con `true` cuando algo cambió.
 */
@Component({
  selector: 'app-rol-formulario',
  imports: [Aviso, Boton, Campo],
  templateUrl: './rol-formulario.html',
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RolFormulario implements OnInit {
  private readonly api = inject(AdministracionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly inicial = inject(DATOS_SUPERPOSICION) as DatosDeRolFormulario;

  protected readonly rol = signal<RolDetalle | null>(null);
  protected readonly catalogo = signal<readonly PermisoDelCatalogo[]>([]);
  protected readonly cargando = signal(true);
  protected readonly nombre = signal(this.inicial?.nombre ?? '');
  protected readonly nombreCopia = signal('');
  /** Permiso elegido -> límite escrito (texto; vacío = sin límite). */
  protected readonly elegidos = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorCopia = signal<string | null>(null);
  protected readonly errorLimites = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  /** Hay un guardado o una copia en vuelo (releer el rol no cuenta). */
  private readonly enviando = signal(false);
  private readonly soltado = guardarCierreConEnvio(this.ref, {
    enVuelo: () => this.enviando(),
    pregunta: PREGUNTA_ROL_EN_VUELO,
    hay: () => this.hayCaptura(),
    // La lista se vuelve a leer: el rol pudo quedar guardado.
    alSoltar: true,
  });

  protected readonly nuevo = this.inicial === null;
  protected readonly soloLectura = computed(() => this.rol()?.esSemilla === true);
  protected readonly grupos = computed<GrupoDePermisos[]>(() => {
    const porModulo = new Map<string, PermisoDelCatalogo[]>();
    for (const p of this.catalogo()) {
      porModulo.set(p.modulo, [...(porModulo.get(p.modulo) ?? []), p]);
    }
    return [...porModulo].map(([modulo, permisos]) => ({ modulo, permisos }));
  });

  /** Lo escrito o marcado difiere del rol leído. */
  private hayCaptura(): boolean {
    const leido = this.rol();
    const nombre = leido?.nombre ?? this.inicial?.nombre ?? '';
    const permisos = new Map(
      (leido?.permisos ?? []).map((p) => [p.permiso, p.limite === null ? '' : String(p.limite)]),
    );
    const elegidos = this.elegidos();
    return (
      this.nombre() !== nombre ||
      this.nombreCopia().trim() !== '' ||
      elegidos.size !== permisos.size ||
      [...elegidos].some(([codigo, limite]) => permisos.get(codigo) !== limite)
    );
  }

  async ngOnInit(): Promise<void> {
    const [permisos, rol] = await Promise.all([
      this.api.listarPermisos(),
      this.inicial ? this.api.obtenerRol(this.inicial.id) : Promise.resolve(null),
    ]);
    if (permisos.ok) this.catalogo.set(permisos.valor);
    else this.error.set(permisos.error);
    if (rol) {
      if (rol.ok) this.aplicarRol(rol.valor);
      else this.error.set(rol.error);
    }
    this.cargando.set(false);
  }

  private aplicarRol(r: RolDetalle): void {
    this.rol.set(r);
    this.nombre.set(r.nombre);
    this.elegidos.set(
      new Map(r.permisos.map((p) => [p.permiso, p.limite === null ? '' : String(p.limite)])),
    );
  }

  /** Tras un 409 de versión: vuelve a leer el rol y descarta lo escrito. */
  protected async recargar(): Promise<void> {
    if (!this.inicial) return;
    this.ocupado.set(true);
    const r = await this.api.obtenerRol(this.inicial.id);
    this.ocupado.set(false);
    if (r.ok) {
      this.aplicarRol(r.valor);
      this.error.set(null);
    } else {
      this.error.set(r.error);
    }
  }

  protected elegido(codigo: string): boolean {
    return this.elegidos().has(codigo);
  }

  protected limiteDe(codigo: string): string {
    return this.elegidos().get(codigo) ?? '';
  }

  protected alternar(codigo: string, marcado: boolean): void {
    const siguiente = new Map(this.elegidos());
    if (marcado) siguiente.set(codigo, siguiente.get(codigo) ?? '');
    else siguiente.delete(codigo);
    this.elegidos.set(siguiente);
  }

  protected escribirLimite(codigo: string, texto: string): void {
    this.elegidos.set(new Map(this.elegidos()).set(codigo, texto));
  }

  /** Convierte lo escrito en permisos con límite numérico; `null` si algún límite no es válido. */
  private permisosParaEnviar(): PermisoDeRol[] | null {
    const salida: PermisoDeRol[] = [];
    for (const [permiso, texto] of this.elegidos()) {
      const limpio = texto.trim();
      if (limpio === '') {
        salida.push({ permiso, limite: null });
        continue;
      }
      const numero = Number(limpio);
      if (!Number.isFinite(numero) || numero < 0) return null;
      salida.push({ permiso, limite: numero });
    }
    return salida;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado() || this.soloLectura()) return;
    this.error.set(null);
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre del rol.');
    const permisos = this.permisosParaEnviar();
    this.errorLimites.set(
      permisos ? null : 'Un límite debe ser un número de cero en adelante, o quedar vacío.',
    );
    if (this.errorNombre() || !permisos) return;
    this.ocupado.set(true);
    this.enviando.set(true);
    const datos = { nombre: this.nombre().trim(), permisos };
    const actual = this.rol();
    const r = actual
      ? await this.api.editarRol(actual.id, datos, actual.version)
      : await this.api.crearRol(datos);
    this.ocupado.set(false);
    this.enviando.set(false);
    if (this.soltado()) {
      this.notificaciones.mostrar(
        r.ok ? `Rol «${datos.nombre}» guardado` : `El rol no se guardó: ${r.error.mensaje}`,
      );
      return;
    }
    if (r.ok) {
      this.notificaciones.mostrar(actual ? 'Rol guardado' : 'Rol creado');
      this.ref.cerrar(true);
    } else {
      this.error.set(r.error);
    }
  }

  protected async copiar(evento: Event): Promise<void> {
    evento.preventDefault();
    const actual = this.rol();
    if (this.ocupado() || !actual) return;
    this.errorCopia.set(this.nombreCopia().trim() ? null : 'Escribe el nombre de la copia.');
    if (this.errorCopia()) return;
    this.ocupado.set(true);
    this.enviando.set(true);
    this.error.set(null);
    const r = await this.api.copiarRol(actual.id, this.nombreCopia().trim());
    this.ocupado.set(false);
    this.enviando.set(false);
    if (this.soltado()) {
      this.notificaciones.mostrar(
        r.ok ? `Rol «${r.valor.nombre}» creado` : `La copia no se creó: ${r.error.mensaje}`,
      );
      return;
    }
    if (r.ok) {
      this.notificaciones.mostrar(`Rol «${r.valor.nombre}» creado`);
      this.ref.cerrar(true);
    } else {
      this.error.set(r.error);
    }
  }
}
