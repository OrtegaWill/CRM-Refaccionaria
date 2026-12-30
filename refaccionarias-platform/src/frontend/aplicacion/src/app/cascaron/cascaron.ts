import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import {
  LucideDynamicIcon,
  LucideLock,
  LucideLogOut,
  LucideMoon,
  LucideSun,
} from '@lucide/angular';
import {
  ActualizacionServicio,
  AtajosServicio,
  CapturaServicio,
  Comando,
  ComandosServicio,
  ConexionServicio,
  DispositivoServicio,
  ENTORNO,
  EstadoConexion,
  SesionServicio,
  TemaServicio,
  moduloAdmitido,
  seccionVisible,
} from '@nucleo';
import { CentralServicio } from '@nucleo/dispositivo';
import { PendientesCrmServicio } from '@nucleo/crm';
import {
  Aviso,
  Boton,
  Insignia,
  Notificaciones,
  SuperposicionServicio,
  Tecla,
  TonoAviso,
  TonoInsignia,
} from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { PantallaBloqueo } from '../bloqueo/pantalla-bloqueo';
import { CambioContrasena } from '../cambio-contrasena/cambio-contrasena';
import { ConfirmarCierre } from '../confirmar-cierre/confirmar-cierre';
import { PaletaServicio } from '../paleta/paleta.servicio';
import { TerminalNoAutorizada } from '../terminal-no-autorizada/terminal-no-autorizada';
import { CampanaDeAvisos } from '../avisos/campana-de-avisos';
import { FranjaDeLicencia } from './franja-de-licencia';
import { IndicadorRespaldo } from './indicador-respaldo';
import { AvisoInstalacion } from '../instalacion/aviso-instalacion';
import { ESTATUS_EN_BARRA, type EstatusDeBarra } from './estatus-de-barra';
import { SECCIONES } from './menu';
import { puedeLeerCrm } from '../crm/permisos';
import { moduloDeSeccion, prefijosDe, seccionHabilitada } from './secciones';

interface PresentacionConexion {
  readonly tono: TonoInsignia;
  readonly texto: string;
}

/** Cómo se ve cada estado de diseno-interfaz.md §8: siempre con texto, nunca solo color. */
const CONEXION: Record<EstadoConexion, PresentacionConexion> = {
  verificando: { tono: 'neutra', texto: 'Verificando conexión' },
  'en-linea': { tono: 'correcto', texto: 'En línea' },
  'sin-internet': { tono: 'advertencia', texto: 'Sin internet' },
  sincronizando: { tono: 'informacion', texto: 'Sincronizando' },
  'error-sincronizacion': { tono: 'peligro', texto: 'Error de sincronización' },
  'sin-servidor': { tono: 'peligro', texto: 'Sin servidor de sucursal' },
};

interface AvisoConexion {
  readonly tono: TonoAviso;
  readonly titulo: string;
  readonly texto: string;
}

const AVISOS: Partial<Record<EstadoConexion, AvisoConexion>> = {
  'sin-servidor': {
    tono: 'peligro',
    titulo: 'Sin servidor de sucursal',
    texto:
      'No se puede cobrar. Lo que tiene capturado se conserva en pantalla. Revise que el servidor esté encendido y la red conectada; se vuelve a intentar solo.',
  },
  'sin-internet': {
    tono: 'advertencia',
    titulo: 'Sin internet',
    texto:
      'Puedes seguir vendiendo. Lo que registres queda pendiente de enviar a central cuando vuelva la conexión.',
  },
  'error-sincronizacion': {
    tono: 'peligro',
    titulo: 'Error de sincronización',
    texto:
      'Puede seguir vendiendo. Avise al administrador si el aviso no se quita. El botón «Reintentar» llega con la sincronización (SYN).',
  },
};

/** Cada cuánto se consulta `GET /syn/estado` mientras la sesión está activa (IT-017, alcance 5). */
export const INTERVALO_CENTRAL_MS = 60_000;

/**
 * Cascarón de la aplicación (IT-012; SPEC-CORE-001, paso 7; diseno-interfaz.md §6, §7 y §8):
 * barra superior con la conexión y el usuario, riel de secciones, área de trabajo, barra de estado
 * con los atajos vigentes, paleta de comandos (Ctrl K), notificaciones (una sola región) y el
 * bloqueo de pantalla. Con la pantalla bloqueada, la sesión vencida (reautenticación), la terminal
 * revocada, el cambio de contraseña obligatorio o una confirmación de cierre, todo lo demás queda `inert`, sin destruirse.
 */
@Component({
  selector: 'app-cascaron',
  imports: [
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    Aviso,
    Boton,
    Insignia,
    LucideDynamicIcon,
    Notificaciones,
    Tecla,
    PantallaBloqueo,
    CambioContrasena,
    ConfirmarCierre,
    TerminalNoAutorizada,
    IndicadorRespaldo,
    FranjaDeLicencia,
    AvisoInstalacion,
    CampanaDeAvisos,
  ],
  templateUrl: './cascaron.html',
  styleUrls: ['./cascaron.css', './cascaron-diseno.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Cascaron {
  protected readonly tema = inject(TemaServicio);
  protected readonly sesion = inject(SesionServicio);
  protected readonly atajos = inject(AtajosServicio);
  protected readonly paleta = inject(PaletaServicio);
  private readonly conexion = inject(ConexionServicio);
  private readonly entorno = inject(ENTORNO);
  private readonly dispositivo = inject(DispositivoServicio);
  private readonly central = inject(CentralServicio);
  private readonly comandos = inject(ComandosServicio);
  private readonly router = inject(Router);
  private readonly documento = inject(DOCUMENT);
  private readonly captura = inject(CapturaServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly actualizacion = inject(ActualizacionServicio);

  /** Solo las secciones cuyo módulo tiene algún permiso de la sesión (IT-014). */
  protected readonly secciones = computed(() =>
    SECCIONES.filter(
      (s) =>
        seccionHabilitada(s, this.entorno) &&
        seccionVisible(this.sesion.permisos(), prefijosDe(s, this.entorno)) &&
        moduloAdmitido(this.sesion.modulosDeLaPc(), moduloDeSeccion(s)),
    ),
  );
  /** La consulta de permisos terminó y no hay nada que mostrar: se dice, no se deja el riel mudo. */
  protected readonly sinSecciones = computed(
    () => this.sesion.permisosListos() && this.secciones().length === 0,
  );
  /**
   * Sin secciones, pero no por falta de permisos: los permisos de la persona abren secciones que el tipo de esta PC no
   * incluye (IT-035, H5). Se dice de la PC, no del usuario.
   */
  protected readonly sinSeccionesPorLaPc = computed(
    () =>
      this.sinSecciones() &&
      SECCIONES.some(
        (s) =>
          seccionHabilitada(s, this.entorno) &&
          seccionVisible(this.sesion.permisos(), prefijosDe(s, this.entorno)),
      ),
  );
  /**
   * Nombre de la empresa de la sesión (`GET /core/sesiones/contexto`, IT-492 e IT-493), junto al logo, para todos los usuarios.
   * Si la lectura falla, no hay nombre y la cabecera no se rompe. Se pinta como texto.
   */
  protected readonly empresa = signal<string | null>(null);
  /** Nombre de la sucursal de la sesión; todavía sin lugar en la cabecera. */
  protected readonly sucursal = signal<string | null>(null);
  private readonly pendientesCrm = inject(PendientesCrmServicio);
  /**
   * IT-061: el sondeo de pendientes de CRM corre solo con la bandera, la sesión activa, sin cambio de contraseña pendiente (el
   * servidor lo niega), con el permiso y el módulo admitido en esta PC. La clave incluye al usuario: al cambiar de usuario se detiene y vuelve a empezar.
   */
  private readonly claveDePendientes = computed(() =>
    this.entorno.banderas?.crm === true &&
    this.sesion.estado() === 'activa' &&
    !this.sesion.debeCambiarContrasena() &&
    this.sesion.permisosListos() &&
    puedeLeerCrm(this.sesion.permisos()) &&
    moduloAdmitido(this.sesion.modulosDeLaPc(), 'crm')
      ? (this.sesion.usuario() ?? '')
      : null,
  );
  /**
   * IT-1336, punto 3: de quién son los pendientes mostrados. Con la pantalla bloqueada o por reautenticar siguen siendo
   * del mismo usuario y se conservan; sin sesión (o con la terminal revocada) ya no son de nadie y se borran.
   */
  private readonly duenoDePendientes = computed(() => {
    const estado = this.sesion.estado();
    return estado === 'activa' || estado === 'bloqueada' || estado === 'reautenticacion'
      ? (this.sesion.usuario() ?? '')
      : null;
  });
  /** «3 pendientes» junto a «Seguimiento»; en cero no aparece (IT-061, punto 10). Con la pantalla bloqueada, el último. */
  protected pendientesDe(id: string): number {
    return id === 'seguimiento' && (this.claveDePendientes() !== null || this.bloqueada())
      ? this.pendientesCrm.contador()
      : 0;
  }
  protected nombreDe(id: string, titulo: string): string {
    const n = this.pendientesDe(id);
    return n > 0 ? `${titulo}, ${n === 1 ? '1 pendiente' : `${n} pendientes`}` : titulo;
  }
  /** Bandera de la interfaz de SPEC-CORE-002 (IT-020): apagada, la barra superior no cambia. */
  protected readonly core002 = this.entorno.banderas?.core002 === true;
  /** Diseño 2026-12: «Inicio» encabeza el riel, como en el prototipo; solo se marca en la ruta exacta. */
  protected readonly soloInicio = { exact: true };
  protected readonly iconoBloqueo = LucideLock;
  protected readonly iconoSalir = LucideLogOut;

  /** Bloqueo o sesión vencida: la misma pantalla (IT-013). */
  protected readonly bloqueada = computed(
    () => this.sesion.estado() === 'bloqueada' || this.sesion.estado() === 'reautenticacion',
  );
  protected readonly cambioObligatorio = computed(
    () => this.sesion.estado() === 'activa' && this.sesion.debeCambiarContrasena(),
  );
  /** Terminal revocada (DEC-090): pantalla propia, sin contraseña. */
  protected readonly terminalNoAutorizada = computed(
    () => this.sesion.estado() === 'terminal-no-autorizada',
  );
  /** Algo cubre el cascarón: nada de lo de abajo recibe foco, atajos ni lector de pantalla. */
  protected readonly cubierto = computed(
    () =>
      this.bloqueada() ||
      this.terminalNoAutorizada() ||
      this.cambioObligatorio() ||
      this.sesion.cierrePendiente(),
  );
  /** «Central no configurado», sin alarma (IT-017). Solo con la bandera `pcConParDeClaves`. */
  protected readonly centralNoConfigurado = computed(
    () => this.dispositivo.habilitado && this.central.central() === 'no-configurado',
  );
  protected readonly presentacionConexion = computed(() => CONEXION[this.conexion.estado()]);
  private readonly avisoInstalacion = viewChild(AvisoInstalacion);
  private readonly indicadorRespaldo = viewChild(IndicadorRespaldo);
  /**
   * DEC-320 g (Ortega, 2026-12-24): la barra muestra a lo más cinco estatus, en este orden: conexión, base de
   * demostración, catálogos SAT, respaldo, tareas, certificado y central. Del sexto en adelante van en «Más».
   */
  private readonly estatusDeLaBarra = computed<readonly EstatusDeBarra[]>(() => [
    { clave: 'conexion', ...this.presentacionConexion() },
    ...(this.avisoInstalacion()?.estatus() ?? []),
    ...(this.indicadorRespaldo()?.estatus() ?? []),
    ...(this.centralNoConfigurado()
      ? [{ clave: 'central', texto: 'Central no configurado', tono: 'neutra' as const }]
      : []),
  ]);
  protected readonly estatusEnMas = computed(() => this.estatusDeLaBarra().slice(ESTATUS_EN_BARRA));
  protected readonly estatusOcultos = computed(() => this.estatusEnMas().map((e) => e.clave));

  protected cerrarMasEstatus(e: Event, d: HTMLDetailsElement, s: HTMLElement): void {
    if (!d.open) return;
    e.preventDefault();
    d.open = false;
    s.focus();
  }
  protected readonly avisoConexion = computed(() => {
    const estado = this.conexion.estado();
    const base = AVISOS[estado];
    return base && estado === 'error-sincronizacion' && this.conexion.pendientes() > 0
      ? { ...base, texto: `${this.conexion.pendientes()} pendientes. ${base.texto}` }
      : base;
  });
  protected readonly iconoTema = computed(() =>
    this.tema.tema() === 'claro' ? LucideMoon : LucideSun,
  );
  protected readonly etiquetaTema = computed(() =>
    this.tema.tema() === 'claro' ? 'Cambiar a tema oscuro' : 'Cambiar a tema claro',
  );

  constructor() {
    const destino = inject(DestroyRef);

    destino.onDestroy(
      this.atajos.registrar({
        tecla: 'Ctrl+K',
        alcance: 'global',
        descripcion: 'Comandos',
        accion: () => this.paleta.abrir(),
      }),
    );

    const fijos: Comando[] = [
      {
        id: 'tema.alternar',
        grupo: 'Apariencia',
        titulo: 'Cambiar entre tema claro y oscuro',
        ejecutar: () => this.tema.alternar(),
      },
      {
        id: 'sesion.bloquear',
        grupo: 'Sesión',
        titulo: 'Bloquear pantalla',
        ejecutar: () => this.sesion.bloquear(),
      },
      {
        id: 'sesion.cerrar',
        grupo: 'Sesión',
        titulo: 'Cerrar sesión',
        ejecutar: () => this.sesion.solicitarCierre(),
      },
    ];
    // «Ir a» sigue al menú: solo las secciones que el usuario puede ver, antes de los fijos.
    effect((alLimpiar) => {
      const ir: Comando[] = this.secciones().map((s) => ({
        id: `ir.${s.id}`,
        grupo: 'Ir a',
        titulo: s.titulo,
        ejecutar: () => void this.router.navigateByUrl(s.ruta),
      }));
      alLimpiar(this.comandos.registrar(...ir, ...fijos));
    });

    // Con la bandera encendida, la barra superior pregunta por el central mientras la sesión esté activa.
    // IT-1336, punto 1: con el cambio de contraseña obligatorio pendiente el servidor la niega (403); se pide al terminar.
    if (this.dispositivo.habilitado) {
      effect((alLimpiar) => {
        if (this.sesion.estado() !== 'activa' || this.sesion.debeCambiarContrasena()) return;
        void this.central.consultar();
        const reloj = setInterval(() => void this.central.consultar(), INTERVALO_CENTRAL_MS);
        alLimpiar(() => clearInterval(reloj));
      });
      destino.onDestroy(() => this.central.olvidar());
    }

    // IT-1336, punto 3: lo mostrado se borra solo al cerrar sesión o cambiar de usuario, no al bloquear la pantalla.
    effect((alLimpiar) => {
      if (this.duenoDePendientes() === null) return;
      alLimpiar(() => this.pendientesCrm.detener());
    });

    // IT-061: sin bandera, sin permiso, con el módulo deshabilitado o sin sesión, no hay peticiones a `/crm`.
    // IT-1336, punto 3: al salir se pausa el sondeo sin borrar lo último; `iniciar()` lo vuelve a pedir.
    effect((alLimpiar) => {
      if (this.claveDePendientes() === null) return;
      this.pendientesCrm.iniciar();
      alLimpiar(() => this.pendientesCrm.pausar());
    });

    // El contexto de la sesión (empresa y sucursal) se pide una vez por usuario con la sesión activa, sin permiso (IT-493).
    // Con el cambio de contraseña obligatorio pendiente se espera a que termine.
    effect(() => {
      const usuario =
        this.sesion.estado() === 'activa' && !this.sesion.debeCambiarContrasena()
          ? this.sesion.usuario()
          : null;
      untracked(() => {
        this.empresa.set(null);
        this.sucursal.set(null);
        if (usuario === null) return;
        void this.sesion.contextoDeSesion().then((c) => {
          if (this.sesion.usuario() !== usuario) return;
          this.empresa.set(c?.empresa.nombre.trim() || null);
          this.sucursal.set(c?.sucursal.nombre.trim() || null);
        });
      });
    });

    // Con la pantalla cubierta no corre ningún atajo, y nada de lo que hay abajo (paneles y
    // diálogos incluidos) recibe foco ni lector de pantalla.
    effect(() => {
      const cubierto = this.cubierto();
      this.atajos.suspender(cubierto);
      const capa = this.documento.querySelector('.cdk-overlay-container');
      capa?.toggleAttribute('inert', cubierto);
    });
    destino.onDestroy(() => {
      this.atajos.suspender(false);
      this.documento.querySelector('.cdk-overlay-container')?.removeAttribute('inert');
    });
  }

  protected cerrarSesion(): void {
    this.sesion.solicitarCierre();
  }

  /**
   * Hay una versión nueva y la persona pide recargar (IT-035, H4). Nunca se recarga sola. Con una captura abierta
   * (una venta, un conteo) se pregunta antes; sin ella, se recarga. El diálogo de la pregunta ya está en este
   * paquete: tras una publicación nueva, cargar otro fragmento fallaría.
   */
  protected async recargar(): Promise<void> {
    if (this.captura.hay()) {
      const confirmada = await confirmar(this.superposicion, {
        titulo: 'Hay una captura sin guardar',
        mensaje:
          'Hay una captura sin guardar en esta pantalla. Si recarga ahora se pierde. Termine o guarde lo que está haciendo y recargue después, o recargue y descártela. Un cobro que esté por confirmarse se recupera al recargar.',
        textoConfirmar: 'Recargar y descartar',
        destructiva: true,
      });
      if (!confirmada) return;
    }
    this.actualizacion.recargar();
  }
}
