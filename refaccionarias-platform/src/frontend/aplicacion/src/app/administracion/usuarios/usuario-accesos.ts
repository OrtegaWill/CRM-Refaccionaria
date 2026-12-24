import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  OnInit,
  afterNextRender,
  inject,
  input,
  signal,
} from '@angular/core';
import {
  Acceso,
  AdministracionServicio,
  ErrorUi,
  EstadoDeAcceso,
  Pagina,
  Sucursal,
} from '@nucleo/administracion';
import { Aviso, Boton, Insignia, TonoInsignia } from '@ui';
import { mostrarFecha } from '../../ter-cat/comun';
import { PiePaginacion } from '../compartido/pie-paginacion';

export const TAMANO_DE_ACCESOS = 20;

/** El estado guardado: «sin cierre registrado» no afirma que alguien esté conectado (SPEC-CORE-001 §5.1). */
const RESULTADO: Readonly<Record<EstadoDeAcceso, { texto: string; tono: TonoInsignia }>> = {
  activa: { texto: 'Aceptado, sin cierre registrado', tono: 'correcto' },
  cerrada: { texto: 'Aceptado, sesión cerrada', tono: 'neutra' },
  rechazada: { texto: 'Rechazado', tono: 'peligro' },
};

/** Los motivos que guarda el servidor (`MotivosDeSesion`), en español. */
const MOTIVOS: Readonly<Record<string, string>> = {
  dispositivo_ausente: 'La petición no identificó la terminal',
  dispositivo_desconocido: 'Terminal no reconocida',
  dispositivo_no_activo: 'La terminal no está activa',
  dispositivo_posesion_no_valida: 'La terminal no comprobó su identidad',
  dispositivo_sin_sucursal: 'La terminal no tiene sucursal asignada',
  credenciales: 'Usuario o contraseña incorrectos',
  usuario_bloqueado: 'La cuenta estaba bloqueada',
  usuario_desactivado: 'La cuenta estaba desactivada',
  bloqueo_temporal: 'La cuenta estaba en bloqueo temporal',
  sin_asignacion: 'Sin un rol asignado en esa sucursal',
  sucursal_no_activa: 'La sucursal no estaba activa',
  cierre_del_usuario: 'La persona cerró la sesión',
  renovacion_reutilizada: 'La sesión se intentó renovar con un dato ya usado',
  otro_dispositivo: 'La sesión se intentó renovar desde otra terminal',
  renovacion_vencida: 'La sesión venció',
  usuario_no_activo: 'La cuenta dejó de estar activa',
  contrasena_cambiada: 'Cambió la contraseña',
  contrasena_restablecida: 'Se restableció la contraseña',
  contrasena_temporal_vencida: 'La contraseña temporal venció',
  bloqueo_temporal_aplicado: 'Se aplicó un bloqueo temporal por intentos fallidos',
  desbloqueo_por_comando: 'Cuenta desbloqueada desde el servidor',
  bloqueo_exige_administrador: 'Bloqueo que solo levanta un administrador',
};

/** Los últimos 8 caracteres: los identificadores seguidos comparten el principio. */
const abreviar = (id: string): string => `…${id.slice(-8)}`;

/**
 * «Historial de accesos» de la ficha de un usuario (FR-CORE-006; SPEC-CORE-001 §5.1 y §11, CP-CORE-66; DEC-226).
 * Solo lectura. La sucursal se nombra si la ficha ya tiene el catálogo; la terminal, por su identificador abreviado
 * (duda A4: su nombre exige otro permiso).
 */
@Component({
  selector: 'app-usuario-accesos',
  imports: [Aviso, Boton, Insignia, PiePaginacion],
  template: `
    <section class="seccion" aria-labelledby="usuario-accesos">
      <h3 id="usuario-accesos" tabindex="-1">Historial de accesos</h3>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-accesos>
          {{ e.mensaje }}
          <button uiBoton type="button" data-reintentar-accesos (click)="reintentar()">
            Reintentar
          </button>
        </ui-aviso>
      }
      @if (cargando()) {
        <p class="texto" role="status" data-cargando-accesos>Cargando accesos…</p>
      }
      @if (hoja(); as h) {
        @if (h.total === 0) {
          <p class="texto" data-sin-accesos>
            Este usuario no tiene accesos registrados en las sucursales de esta empresa.
          </p>
        } @else {
          <ul class="lista" aria-label="Accesos del usuario, del más reciente al más antiguo">
            @for (a of h.datos; track a.id) {
              <li data-acceso>
                <strong data-fecha>{{ fecha(a.fecha) }}</strong>
                <ui-insignia [tono]="resultado(a).tono" [texto]="resultado(a).texto" />
                <span data-motivo>Motivo: {{ motivo(a) }}</span>
                <span data-sucursal>Sucursal: {{ sucursal(a) }}</span>
                <span data-terminal>Terminal: {{ terminal(a) }}</span>
              </li>
            }
          </ul>
          <app-pie-paginacion
            [pagina]="h.pagina"
            [total]="h.total"
            [tamano]="tamano"
            elementos="accesos"
            (ir)="irA($event)"
          />
        }
      }
    </section>
  `,
  styleUrl: '../compartido/estilos.css',
  styles: `
    :host > .seccion {
      padding-block: var(--space-4);
      border-top: 1px solid var(--border);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsuarioAccesos implements OnInit {
  private readonly api = inject(AdministracionServicio);
  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);

  readonly usuarioId = input.required<string>();
  readonly sucursales = input<readonly Sucursal[]>([]);

  protected readonly tamano = TAMANO_DE_ACCESOS;
  protected readonly hoja = signal<Pagina<Acceso> | null>(null);
  protected readonly error = signal<ErrorUi | null>(null);
  protected readonly cargando = signal(false);
  protected readonly fecha = mostrarFecha;
  private pedida = 1;
  /** La consulta más reciente: la respuesta de una anterior no se aplica. */
  private consulta = 0;

  ngOnInit(): void {
    void this.cargar();
  }

  protected resultado(a: Acceso) {
    return RESULTADO[a.estado];
  }

  protected motivo(a: Acceso): string {
    if (!a.motivo) return '—';
    return MOTIVOS[a.motivo] ?? 'Motivo sin descripción';
  }

  protected sucursal(a: Acceso): string {
    if (!a.sucursalId) return '—';
    const s = this.sucursales().find((x) => x.id === a.sucursalId);
    return s ? `${s.codigo} · ${s.nombre}` : abreviar(a.sucursalId);
  }

  protected terminal(a: Acceso): string {
    return a.dispositivoId ? abreviar(a.dispositivoId) : '—';
  }

  protected irA(pagina: number): void {
    this.pedida = pagina;
    void this.cargarYConservarFoco();
  }

  protected reintentar(): void {
    void this.cargarYConservarFoco();
  }

  /**
   * Tras paginar o reintentar, el botón usado puede quedar desactivado (última página) o desaparecer: el foco pasa al
   * otro botón de página o al título de la sección, para seguir con el teclado.
   */
  private async cargarYConservarFoco(): Promise<void> {
    const usado = document.activeElement;
    const raiz = this.anfitrion.nativeElement;
    const teniaFoco = raiz.contains(usado);
    if (!(await this.cargar()) || !teniaFoco) return;
    afterNextRender(
      () => {
        const activo = document.activeElement;
        const perdido =
          !activo || activo === document.body || (activo as HTMLButtonElement).disabled === true;
        if (!perdido) return;
        const destino =
          // Primero el botón vecino (Anterior o Siguiente), luego cualquier otro de página.
          raiz.querySelector<HTMLElement>(
            'app-pie-paginacion :is([data-anterior], [data-siguiente]):not([disabled])',
          ) ??
          raiz.querySelector<HTMLElement>('app-pie-paginacion button:not([disabled])') ??
          raiz.querySelector<HTMLElement>('h3');
        destino?.focus();
      },
      { injector: this.inyector },
    );
  }

  /** `false` si la respuesta ya no es la vigente. */
  private async cargar(): Promise<boolean> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    const r = await this.api.listarAccesos(this.usuarioId(), {
      pagina: this.pedida,
      tamano: TAMANO_DE_ACCESOS,
    });
    if (mia !== this.consulta) return false;
    this.cargando.set(false);
    if (r.ok) {
      this.hoja.set(r.valor);
      this.error.set(null);
    } else {
      this.error.set(r.error);
    }
    return true;
  }
}
