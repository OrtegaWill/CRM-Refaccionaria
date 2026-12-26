import { HttpClient, HttpErrorResponse, HttpHeaders, HttpResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ENTORNO } from '../configuracion/entorno';
import { TODOS_LOS_MODULOS } from './permisos';
import { motivosDePolitica } from './politica-contrasena';
import { CapturaServicio } from '../captura/captura.servicio';
import {
  DispositivoServicio,
  MotivoDePcNoAutorizada,
  motivoDeError,
} from '../dispositivo/dispositivo.servicio';
import { EquipoServicio } from '../dispositivo/equipo.servicio';
import {
  MENSAJE_ACCESO_NO_DISPONIBLE,
  MENSAJE_BLOQUEO_TEMPORAL,
  MENSAJE_CONTRASENA_ACTUAL,
  MENSAJE_CUENTA_BLOQUEADA,
  MENSAJE_CONTRASENA_NUEVA,
  MENSAJE_CREDENCIALES,
  MENSAJE_SERVIDOR,
  MENSAJE_SESION_VENCIDA,
  MENSAJE_SIN_RED,
  MENSAJE_TERMINAL,
  mensajeIntentosRestantes,
} from './mensajes';
import type {
  CuerpoError,
  EstadoSesion,
  FalloCambio,
  FalloInicio,
  MotivoCierre,
  PermisoConcedido,
  RespuestaInicio,
  ContextoDeSesion,
  RespuestaPermisos,
  RespuestaTokens,
  ResultadoCambio,
  ResultadoInicio,
  ResultadoRenovacion,
} from './sesion.tipos';

/** Código de error de una terminal no autorizada (catalogo-api §1, tipo `acceso-denegado`). */
export const CODIGO_TERMINAL_NO_AUTORIZADA = 'core.sesion.dispositivo_no_autorizado';
/** El servidor exige cambiar la contraseña antes de seguir (403 en cualquier otra ruta, IT-011). */
export const CODIGO_DEBE_CAMBIAR_CONTRASENA = 'core.sesion.debe_cambiar_contrasena';
/** Códigos 422 de `POST /core/sesiones/contrasena` (IT-011, RutasDeSesion). */
export const CODIGO_CONTRASENA_ACTUAL_INCORRECTA = 'core.usuario.contrasena_actual_incorrecta';
export const CODIGO_BLOQUEO_TEMPORAL = 'core.usuario.bloqueo_temporal';
export const CODIGO_DATOS_INVALIDOS = 'core.datos_invalidos';
const CODIGO_CONTRASENA_NO_CUMPLE_POLITICA = 'core.usuario.contrasena_no_cumple_politica';

/** Espera antes de reintentar una renovación que falló por la red, mientras el acceso siga vigente. */
export const REINTENTO_RENOVACION_MS = 10_000;
/** La renovación se adelanta lo menor entre este margen y la quinta parte de la vida del acceso. */
export const MARGEN_RENOVACION_MS = 60_000;
/** Un servidor que diera tokens casi vencidos no debe provocar renovaciones sin pausa. */
const ESPERA_MINIMA_MS = 1_000;
/**
 * Piso entre renovaciones PROGRAMADAS: nunca más de una por minuto, pase lo que pase con los
 * relojes. El 401 de una petición sigue siendo la vía de recuperación.
 */
export const INTERVALO_MINIMO_RENOVACION_MS = 60_000;
/**
 * Sin la cabecera `Date` no se conoce el desfase del reloj: un `renovacionVenceEn` que parece
 * vencido puede ser solo un reloj adelantado (origen cruzado). Entonces el vencimiento por reloj
 * espera al menos esto en lugar de un segundo; el 401 de una petición sigue siendo la vía segura.
 */
export const ESPERA_MINIMA_VENCIMIENTO_SIN_FECHA_MS = 60_000;
/** `setTimeout` desborda con más de 2^31 - 1 ms. */
const ESPERA_MAXIMA_MS = 2_147_483_000;

/** Quién tiene la sesión: el texto que tecleó y el identificador que devolvió el servidor. No es un dato secreto. */
export interface PersonaDeLaSesion {
  readonly nombreAcceso: string;
  readonly usuarioId: string;
}

/** Solo en memoria. Lo leen los diarios de envíos, que no tienen inyección de dependencias (IT-347). */
let persona: PersonaDeLaSesion | null = null;
export const personaDeLaSesion = (): PersonaDeLaSesion | null => persona;

interface Tokens {
  readonly acceso: string;
  readonly accesoVenceEn: number;
  readonly renovacion: string;
  /** Hora del servidor en que vence la renovación: pasada, la sesión ya no se puede extender. */
  readonly renovacionVenceEn: number;
}

/** `POST /core/sesiones/verificar` (IT-015): lleva `Authorization`, pero un 401 es contraseña mala, no token vencido. */
export function esRutaDeVerificacion(url: string, urlApi: string): boolean {
  return url.split('?')[0] === `${urlApi}/core/sesiones/verificar`;
}

/** Rutas de SYN sin sesión (activación y desafío): no llevan `Authorization` ni se reintentan con renovación. */
export function esRutaDeDispositivo(url: string, urlApi: string): boolean {
  const ruta = url.split('?')[0];
  // IT-893: `/syn/equipo` se consulta sin sesión al arrancar y tras un 403 de equipo; no lleva token ni se renueva.
  return (
    ruta === `${urlApi}/syn/activacion` ||
    ruta === `${urlApi}/syn/desafios` ||
    ruta === `${urlApi}/syn/equipo`
  );
}

/** Ruta de sesión: no lleva `Authorization` ni se reintenta con renovación (catalogo-api §2). */
export function esRutaDeSesion(url: string, urlApi: string): boolean {
  const ruta = url.split('?')[0];
  return ruta === `${urlApi}/core/sesiones` || ruta === `${urlApi}/core/sesiones/renovar`;
}

/**
 * Sesión de la aplicación (IT-012; SPEC-CORE-001, paso 7). Los tokens viven SOLO en memoria, en
 * campos privados: no se guardan en `localStorage`, `sessionStorage` ni cookies, ni se exponen
 * como señales (herramientas/almacenamiento.mjs lo vigila). Un refresco de la página pide
 * iniciar sesión de nuevo, a propósito.
 *
 * - Inicia, renueva (antes de vencer; una sola renovación a la vez, porque el token de renovación
 *   rota en cada uso), cierra y bloquea.
 * - Desbloquear vuelve a pedir la contraseña con un inicio de sesión nuevo: el servidor no tiene
 *   una ruta que solo verifique contraseñas.
 * - Los permisos de la usuaria (`GET /core/sesiones/permisos`) se piden al iniciar, desbloquear y
 *   reautenticar, y viven SOLO en memoria, igual que los tokens.
 * - Una terminal revocada (403, DEC-090) lleva a `terminal-no-autorizada`: se conserva la pantalla
 *   y lo capturado, no hay con qué reautenticar y solo se sale con el cierre explícito.
 * - Una respuesta de inicio, desbloqueo o reautenticación que llega después de un cierre se ignora
 *   (`epoca`): la sesión cerrada no revive.
 * - El estado `bloqueada` conserva la pantalla y lo capturado: nada se destruye.
 * - Una sesión que vence (renovación rechazada o pasadas las 10 horas de DEC-085) NO se cierra: pasa
 *   a `reautenticacion`, sin tokens, con la pantalla y lo capturado intactos, y pide la contraseña
 *   del mismo usuario (DEC-088 a). Solo el cierre explícito (`cerrar`, tras confirmar si hay captura)
 *   lo descarta.
 */
@Injectable({ providedIn: 'root' })
export class SesionServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);
  private readonly captura = inject(CapturaServicio);
  private readonly dispositivo = inject(DispositivoServicio);
  private readonly equipo = inject(EquipoServicio);

  private readonly _estado = signal<EstadoSesion>('sin-sesion');
  private readonly _usuario = signal<string | null>(null);
  private readonly _debeCambiarContrasena = signal(false);
  private readonly _motivoCierre = signal<MotivoCierre | null>(null);
  private readonly _cierrePendiente = signal(false);
  private readonly _permisos = signal<readonly PermisoConcedido[]>([]);
  private readonly _permisosListos = signal(false);
  /**
   * IT-850 (Q-011, coordinador 2026-12-25): el servidor ya abrió o renovó una sesión de este equipo sin el desafío del
   * método anterior. Solo entonces se puede retirar la llave anterior del navegador sin dejar la PC sin entrada.
   */
  private readonly _entroSinDesafio = signal(false);
  readonly entroSinDesafio = this._entroSinDesafio.asReadonly();
  private readonly _modulosDeLaPc = signal<readonly string[]>(TODOS_LOS_MODULOS);
  private readonly _motivoTerminal = signal<MotivoDePcNoAutorizada | null>(null);

  /** Sube con cada cierre o revocación: una respuesta en vuelo de otra época se descarta. */
  private epoca = 0;
  private tokens: Tokens | null = null;
  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private temporizadorVencimiento: ReturnType<typeof setTimeout> | null = null;
  /** Servidor menos terminal, en ms, según la cabecera `Date`; 0 si no la hubo. */
  private desfase = 0;
  /** La última respuesta traía la cabecera `Date`, así que `desfase` es una medida y no un supuesto. */
  private desfaseMedido = false;
  /** Cuándo corrió la última renovación programada (para el piso). */
  private ultimaProgramada = -INTERVALO_MINIMO_RENOVACION_MS;
  private renovando: Promise<ResultadoRenovacion> | null = null;
  /** El servidor exigió el cambio de contraseña con la pantalla bloqueada o por reautenticar. */
  private cambioPendiente = false;

  constructor() {
    persona = null;
  }

  readonly estado = this._estado.asReadonly();
  /** Nombre de acceso con el que se abrió la sesión (no es un dato secreto). */
  readonly usuario = this._usuario.asReadonly();
  readonly debeCambiarContrasena = this._debeCambiarContrasena.asReadonly();
  /** Por qué se cerró la última sesión; `null` si nunca hubo o se inició otra. */
  readonly motivoCierre = this._motivoCierre.asReadonly();
  /** Hay un cierre de sesión esperando confirmación: lo capturado se perdería. */
  readonly cierrePendiente = this._cierrePendiente.asReadonly();
  /** Permisos de la sesión; vacío mientras se consultan o si la consulta falla. Solo en memoria. */
  readonly permisos = this._permisos.asReadonly();
  /** Módulos que admite esta PC según su tipo (`["*"]`: todos). Se llena con los permisos (IT-029, C4). */
  readonly modulosDeLaPc = this._modulosDeLaPc.asReadonly();
  /** Motivo del 403 que dejó la PC en `terminal-no-autorizada`; `null` si el servidor no lo dio. */
  readonly motivoTerminal = this._motivoTerminal.asReadonly();
  /** La consulta de permisos ya terminó (bien o mal): el menú puede decir que no hay secciones. */
  readonly permisosListos = this._permisosListos.asReadonly();
  /** El cascarón se muestra con sesión activa, bloqueada o por reautenticar. */
  readonly conAcceso = computed(() => this._estado() !== 'sin-sesion');

  private get urlSesiones(): string {
    return `${this.entorno.urlApi}/core/sesiones`;
  }

  /** Token de acceso vigente, para el interceptor. `null` sin sesión. */
  tokenDeAcceso(): string | null {
    return this.tokens?.acceso ?? null;
  }

  /** Cambia al cerrar o revocar la sesión, no al renovar ni reautenticar: lo enviado antes ya no se repite. */
  generacion(): number {
    return this.epoca;
  }

  /**
   * IT-893: un 403 de equipo al iniciar sesión, con la PC autorizada por certificado, dice que el servidor ya no la reconoce
   * así (suspendida, revocada): se vuelve a consultar `/syn/equipo` para que la aplicación muestre el motivo y no una salida
   * que no sirve. Con la sesión abierta no: «Terminal no autorizada» ya muestra el motivo y conserva lo capturado (DEC-090),
   * y una consulta en curso cambiaría la pantalla por «Cargando».
   */
  private refrescarEquipo(): void {
    if (this.equipo.estado() === 'autorizado') void this.equipo.consultar();
  }

  /** Prueba de posesión del método anterior: con la bandera, y solo si el equipo no está autorizado (IT-850). */
  private conPruebaDePosesion(): boolean {
    return this.dispositivo.habilitado && this.equipo.estado() !== 'autorizado';
  }

  async iniciar(nombreAcceso: string, contrasena: string): Promise<ResultadoInicio> {
    const epoca = this.epoca;
    try {
      // Con la bandera `pcConParDeClaves` el inicio lleva la prueba de posesión (un desafío por intento), salvo que el
      // servidor ya reconozca el equipo por su certificado (IT-850): entonces ni desafío ni `dispositivo`.
      const prueba = this.conPruebaDePosesion() ? await this.dispositivo.probarPosesion() : null;
      if (prueba && !prueba.ok) {
        if (epoca !== this.epoca) return CANCELADO;
        if (prueba.fallo === 'terminal' && this._estado() !== 'sin-sesion') {
          this.revocarTerminal(prueba.motivo);
        }
        return {
          correcto: false,
          fallo: prueba.fallo,
          mensaje: mensajeDe(prueba.fallo),
          ...(prueba.motivo ? { motivo: prueba.motivo } : {}),
        };
      }
      if (epoca !== this.epoca) return CANCELADO;
      const respuesta = await firstValueFrom(
        this.http.post<RespuestaInicio>(
          this.urlSesiones,
          { nombreAcceso, contrasena, ...(prueba ? { dispositivo: prueba.dispositivo } : {}) },
          { observe: 'response' },
        ),
      );
      const r = respuesta.body as RespuestaInicio;
      if (epoca !== this.epoca) {
        // Se cerró la sesión mientras la respuesta venía en camino: no revive. La sesión que el
        // servidor acaba de abrir no la usará nadie, así que se cierra allá.
        void this.cerrarEnServidor(r.tokens.tokenAcceso);
        return CANCELADO;
      }
      this.guardar(r.tokens, respuesta);
      if (!prueba && this.equipo.estado() === 'autorizado') this._entroSinDesafio.set(true);
      this._usuario.set(nombreAcceso);
      persona = r.usuarioId ? { nombreAcceso, usuarioId: r.usuarioId } : null;
      this._debeCambiarContrasena.set(r.debeCambiarContrasena || this.cambioPendiente);
      this.cambioPendiente = false;
      this._motivoCierre.set(null);
      this._estado.set('activa');
      void this.cargarPermisos();
      return { correcto: true, debeCambiarContrasena: r.debeCambiarContrasena };
    } catch (e) {
      if (epoca !== this.epoca) return CANCELADO;
      const fallo = clasificar(e);
      // Con la pantalla ya abierta (desbloqueo o reautenticación), la terminal revocada no descarta nada.
      const motivo = fallo === 'terminal' ? motivoDeError(e) : undefined;
      if (fallo === 'terminal') this.refrescarEquipo();
      if (fallo === 'terminal' && this._estado() !== 'sin-sesion') this.revocarTerminal(motivo);
      return { correcto: false, fallo, mensaje: mensajeDe(fallo), ...(motivo ? { motivo } : {}) };
    }
  }

  /** Pasa a `bloqueada`; no toca nada de lo que hay en pantalla. */
  bloquear(): void {
    if (this._estado() === 'activa') this._estado.set('bloqueada');
  }

  /**
   * Pide la contraseña de nuevo. Con éxito abre una sesión nueva del mismo usuario y cierra la
   * anterior en el servidor; con error, sigue bloqueada y el mensaje es el mismo para cualquier causa.
   */
  async desbloquear(contrasena: string): Promise<ResultadoInicio> {
    const usuario = this._usuario();
    if (this._estado() !== 'bloqueada' || usuario === null) {
      return { correcto: false, fallo: 'credenciales', mensaje: MENSAJE_CREDENCIALES };
    }
    // Con la bandera encendida (IT-015) solo se verifica la contraseña: no se abre otra sesión.
    if (this.entorno.banderas?.verificarParaDesbloquear === true) {
      return this.verificarParaDesbloquear(contrasena);
    }
    const anterior = this.tokens;
    const r = await this.iniciar(usuario, contrasena);
    if (r.correcto && anterior) void this.cerrarEnServidor(anterior.acceso);
    return r;
  }

  /**
   * `POST /core/sesiones/verificar` (IT-015): 204 devuelve la pantalla sin tocar los tokens; un 401 con
   * `intentosRestantes` dice cuántos intentos quedan (con 0, la cuenta quedó bloqueada y la salida es el
   * administrador); un 401 sin ese campo es un token que ya no vale: la sesión pasa a reautenticación.
   */
  private async verificarParaDesbloquear(contrasena: string): Promise<ResultadoInicio> {
    const epoca = this.epoca;
    try {
      await firstValueFrom(this.http.post<void>(`${this.urlSesiones}/verificar`, { contrasena }));
      if (epoca !== this.epoca) return CANCELADO;
      if (this.cambioPendiente) this._debeCambiarContrasena.set(true);
      this.cambioPendiente = false;
      this._estado.set('activa');
      return { correcto: true, debeCambiarContrasena: this._debeCambiarContrasena() };
    } catch (e) {
      if (epoca !== this.epoca) return CANCELADO;
      if (e instanceof HttpErrorResponse && e.status === 401) {
        const restantes = (e.error as CuerpoError | null)?.intentosRestantes;
        if (typeof restantes === 'number' && Number.isInteger(restantes) && restantes >= 0) {
          return restantes === 0
            ? {
                correcto: false,
                fallo: 'cuenta-bloqueada',
                mensaje: MENSAJE_CUENTA_BLOQUEADA,
                intentosRestantes: 0,
              }
            : {
                correcto: false,
                fallo: 'credenciales',
                mensaje: mensajeIntentosRestantes(restantes),
                intentosRestantes: restantes,
              };
        }
        // Sin `intentosRestantes` no fue la contraseña: el token venció. Se pide la contraseña con un inicio nuevo.
        this.vencer();
        return { correcto: false, fallo: 'credenciales', mensaje: MENSAJE_SESION_VENCIDA };
      }
      const fallo = clasificar(e);
      if (fallo === 'terminal') this.revocarTerminal(motivoDeError(e));
      return { correcto: false, fallo, mensaje: mensajeDe(fallo) };
    }
  }

  /**
   * La sesión venció: se descartan los tokens y se pide la contraseña, sin tocar la pantalla ni lo
   * capturado. No hace nada si no hay sesión o ya se está reautenticando.
   */
  vencer(): void {
    const estado = this._estado();
    if (estado !== 'activa' && estado !== 'bloqueada') return;
    this.detenerTemporizador();
    this.detenerVencimiento();
    this.tokens = null;
    this._estado.set('reautenticacion');
  }

  /**
   * Con la contraseña del mismo usuario abre una sesión nueva y devuelve al trabajo. Con error
   * sigue en `reautenticacion` y el mensaje es el mismo para cualquier causa de un 401.
   */
  async reautenticar(contrasena: string): Promise<ResultadoInicio> {
    const usuario = this._usuario();
    if (this._estado() !== 'reautenticacion' || usuario === null) {
      return { correcto: false, fallo: 'credenciales', mensaje: MENSAJE_CREDENCIALES };
    }
    const r = await this.iniciar(usuario, contrasena);
    // Un 401 aquí puede ser la contraseña o un acceso que ya no está disponible (sucursal suspendida o de baja):
    // el servidor no lo distingue, así que el mensaje no culpa solo a las credenciales.
    return !r.correcto && r.fallo === 'credenciales'
      ? { ...r, mensaje: MENSAJE_ACCESO_NO_DISPONIBLE }
      : r;
  }

  /**
   * Cierre pedido por la persona (botón, paleta). Si hay algo capturado, espera la confirmación
   * (`cierrePendiente`); si no, cierra de inmediato. Es la única vía que descarta lo capturado.
   */
  solicitarCierre(): void {
    if (this._estado() === 'sin-sesion') return;
    if (this.captura.hay()) this._cierrePendiente.set(true);
    else void this.cerrar();
  }

  confirmarCierre(): Promise<void> {
    return this.cerrar();
  }

  cancelarCierre(): void {
    this._cierrePendiente.set(false);
  }

  /** El servidor exige el cambio de contraseña (403): la pantalla de cambio aparece. Solo con la sesión activa. */
  exigirCambioDeContrasena(): void {
    const estado = this._estado();
    if (estado === 'activa') this._debeCambiarContrasena.set(true);
    // Con la pantalla bloqueada o por reautenticar se recuerda, y aparece al volver a la sesión activa.
    else if (estado === 'bloqueada' || estado === 'reautenticacion') this.cambioPendiente = true;
  }

  /**
   * Terminal revocada (DEC-090): se descartan los tokens, no la pantalla ni lo capturado. No hay
   * reautenticación posible; solo el cierre explícito sale de aquí. Sin sesión no hace nada. `motivo`
   * es el del 403 (`suspendida`, `revocada` o `no-reconocida`): decide si se ofrece «Activar de nuevo».
   */
  revocarTerminal(motivo?: MotivoDePcNoAutorizada): void {
    const estado = this._estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    this._motivoTerminal.set(motivo ?? null);
    this.epoca++;
    this.detenerTemporizador();
    this.detenerVencimiento();
    this.tokens = null;
    this._estado.set('terminal-no-autorizada');
  }

  /**
   * Cambio de contraseña obligatorio (`POST /core/sesiones/contrasena`, IT-011). Con 204 la
   * bandera se apaga y la sesión actual sigue (el servidor cierra las demás). La longitud es
   * una guía del cliente; el servidor es la autoridad. Ningún mensaje trae detalles internos.
   */
  async cambiarContrasena(
    contrasenaActual: string,
    contrasenaNueva: string,
  ): Promise<ResultadoCambio> {
    const epoca = this.epoca;
    try {
      await firstValueFrom(
        this.http.post<void>(`${this.urlSesiones}/contrasena`, {
          contrasenaActual,
          contrasenaNueva,
        }),
      );
      // Un 204 tardío, de una sesión que ya se cerró, no apaga la bandera de la sesión de otro usuario.
      if (epoca === this.epoca) {
        this._debeCambiarContrasena.set(false);
        this.cambioPendiente = false;
      }
      return { correcto: true };
    } catch (e) {
      const fallo = falloDeCambio(e);
      return { correcto: false, fallo, mensaje: mensajeDeCambio(fallo, e) };
    }
  }

  /**
   * Empresa y sucursal de la sesión (`GET /core/sesiones/contexto`, IT-492 e IT-493). Sin permiso. `null` si la lectura
   * falla (403, 404 de un servidor anterior, red) o la respuesta no trae la forma del contrato: quien la use no se rompe.
   */
  async contextoDeSesion(): Promise<ContextoDeSesion | null> {
    try {
      const r = await firstValueFrom(
        this.http.get<Partial<ContextoDeSesion>>(`${this.urlSesiones}/contexto`),
      );
      const e = r?.empresa;
      const su = r?.sucursal;
      if (typeof e?.id !== 'string' || typeof e.nombre !== 'string') return null;
      if (
        typeof su?.id !== 'string' ||
        typeof su.codigo !== 'string' ||
        typeof su.nombre !== 'string'
      )
        return null;
      return { empresa: e, sucursal: su };
    } catch {
      return null;
    }
  }

  /** Pide los permisos de la sesión. Si falla, el menú queda vacío y se registra el error. */
  private async cargarPermisos(): Promise<void> {
    const epoca = this.epoca;
    try {
      const r = await firstValueFrom(
        this.http.get<RespuestaPermisos>(`${this.urlSesiones}/permisos`),
      );
      if (epoca !== this.epoca) return;
      this._permisos.set(Array.isArray(r?.permisos) ? r.permisos : []);
      this._modulosDeLaPc.set(
        Array.isArray(r?.modulosDeLaPc)
          ? r.modulosDeLaPc.filter((m): m is string => typeof m === 'string')
          : TODOS_LOS_MODULOS,
      );
    } catch (e) {
      if (epoca !== this.epoca) return;
      this._permisos.set([]);
      this._modulosDeLaPc.set(TODOS_LOS_MODULOS);
      // Solo el estado HTTP: ni cuerpo ni cabeceras de la respuesta.
      console.error(
        'No se pudieron consultar los permisos de la sesión',
        e instanceof HttpErrorResponse ? e.status : 'error',
      );
    }
    this._permisosListos.set(true);
  }

  /** Cierra la sesión: la pantalla de inicio aparece de inmediato; el servidor se avisa después. */
  async cerrar(): Promise<void> {
    const acceso = this.tokens?.acceso ?? null;
    this.cerrarLocal('usuario');
    if (acceso) await this.cerrarEnServidor(acceso);
  }

  /** Cierra solo en este equipo (sin tokens con qué avisar al servidor). */
  cerrarLocal(motivo: MotivoCierre): void {
    this.epoca++;
    this.detenerTemporizador();
    this.detenerVencimiento();
    this.tokens = null;
    this._cierrePendiente.set(false);
    this._usuario.set(null);
    persona = null;
    this._debeCambiarContrasena.set(false);
    this.cambioPendiente = false;
    this._permisos.set([]);
    this._modulosDeLaPc.set(TODOS_LOS_MODULOS);
    this._permisosListos.set(false);
    this._motivoTerminal.set(null);
    this._motivoCierre.set(motivo);
    this._estado.set('sin-sesion');
  }

  /**
   * Renueva los tokens. Las llamadas que coinciden comparten una sola petición. Si `tokenUsado`
   * ya no es el vigente, otra renovación se adelantó y no hace falta repetirla.
   */
  renovar(tokenUsado?: string): Promise<ResultadoRenovacion> {
    if (!this.tokens) return Promise.resolve('rechazada');
    if (this.renovando) return this.renovando;
    if (tokenUsado !== undefined && tokenUsado !== this.tokens.acceso) {
      return Promise.resolve('renovada');
    }
    this.renovando = this.hacerRenovacion().finally(() => (this.renovando = null));
    return this.renovando;
  }

  private async hacerRenovacion(): Promise<ResultadoRenovacion> {
    const actual = this.tokens;
    if (!actual) return 'rechazada';
    try {
      const prueba = this.conPruebaDePosesion() ? await this.dispositivo.probarPosesion() : null;
      if (prueba && !prueba.ok) {
        if (this.tokens !== actual) return 'rechazada'; // se cerró mientras tanto
        if (prueba.fallo === 'terminal') {
          this.revocarTerminal(prueba.motivo);
          return 'rechazada';
        }
        this.programarReintento();
        return 'sin-red';
      }
      const respuesta = await firstValueFrom(
        this.http.post<RespuestaTokens>(
          `${this.urlSesiones}/renovar`,
          {
            tokenRenovacion: actual.renovacion,
            ...(prueba ? { dispositivo: prueba.dispositivo } : {}),
          },
          { observe: 'response' },
        ),
      );
      if (this.tokens !== actual) return 'rechazada'; // se cerró mientras tanto
      this.guardar(respuesta.body as RespuestaTokens, respuesta);
      if (!prueba && this.equipo.estado() === 'autorizado') this._entroSinDesafio.set(true);
      return 'renovada';
    } catch (e) {
      if (e instanceof HttpErrorResponse && (e.status === 401 || e.status === 403)) {
        if (this.tokens === actual) {
          // 403: terminal revocada, no hay con qué reautenticar (DEC-090). 401: venció la sesión.
          if (e.status === 403) this.revocarTerminal(motivoDeError(e));
          else this.vencer();
        }
        return 'rechazada';
      }
      // Sin red o falla del servidor: la sesión sigue; se reintenta mientras el acceso valga.
      if (this.tokens === actual) this.programarReintento();
      return 'sin-red';
    }
  }

  /**
   * Guarda los tokens y mide cuánto se desvía el reloj de esta terminal del del servidor con la
   * cabecera `Date` de la respuesta. La vida del acceso se calcula con la hora del servidor: con un
   * reloj local adelantado, `accesoVenceEn - Date.now()` sería negativa y cada token nacería vencido.
   * Sin cabecera `Date` no se corrige nada, y el piso de una renovación por minuto evita el bucle.
   */
  private guardar(r: RespuestaTokens, respuesta: HttpResponse<unknown>): void {
    const fecha = Date.parse(respuesta.headers.get('Date') ?? '');
    this.desfaseMedido = !Number.isNaN(fecha);
    if (this.desfaseMedido) this.desfase = fecha - Date.now();
    this.tokens = {
      acceso: r.tokenAcceso,
      accesoVenceEn: Date.parse(r.accesoVenceEn),
      renovacion: r.tokenRenovacion,
      renovacionVenceEn: Date.parse(r.renovacionVenceEn),
    };
    this.programarRenovacion();
    this.programarVencimiento();
  }

  private programarRenovacion(): void {
    this.detenerTemporizador();
    if (!this.tokens) return;
    const vida = this.tokens.accesoVenceEn - this.horaDelServidor();
    const margen = Math.min(MARGEN_RENOVACION_MS, vida * 0.2);
    // Piso: no más de una renovación programada por minuto.
    const hasta = this.ultimaProgramada + INTERVALO_MINIMO_RENOVACION_MS - Date.now();
    this.esperar(Math.max(vida - margen, hasta), true);
  }

  /** A la hora en que vence la renovación la sesión pasa a reautenticación, sin esperar a un 401. */
  private programarVencimiento(): void {
    this.detenerVencimiento();
    if (!this.tokens || Number.isNaN(this.tokens.renovacionVenceEn)) return;
    // Sin `Date` un vencimiento que ya parece pasado puede ser un reloj adelantado: no se vence al instante.
    const minimo = this.desfaseMedido ? ESPERA_MINIMA_MS : ESPERA_MINIMA_VENCIMIENTO_SIN_FECHA_MS;
    const espera = Math.min(
      Math.max(this.tokens.renovacionVenceEn - this.horaDelServidor(), minimo),
      ESPERA_MAXIMA_MS,
    );
    const actual = this.tokens;
    this.temporizadorVencimiento = setTimeout(() => {
      this.temporizadorVencimiento = null;
      if (this.tokens === actual) this.vencer();
    }, espera);
  }

  private detenerVencimiento(): void {
    if (this.temporizadorVencimiento !== null) clearTimeout(this.temporizadorVencimiento);
    this.temporizadorVencimiento = null;
  }

  /** Hora del servidor estimada con el desfase medido en la última respuesta. */
  private horaDelServidor(): number {
    return Date.now() + this.desfase;
  }

  private programarReintento(): void {
    this.detenerTemporizador();
    if (!this.tokens || this.horaDelServidor() >= this.tokens.accesoVenceEn) return;
    this.esperar(REINTENTO_RENOVACION_MS);
  }

  private esperar(ms: number, programada = false): void {
    const espera = Math.min(Math.max(ms, ESPERA_MINIMA_MS), ESPERA_MAXIMA_MS);
    this.temporizador = setTimeout(() => {
      this.temporizador = null;
      if (programada) this.ultimaProgramada = Date.now();
      void this.renovar();
    }, espera);
  }

  private detenerTemporizador(): void {
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
  }

  /** El token se manda a mano: el interceptor ya no tiene el de esta sesión. */
  private async cerrarEnServidor(acceso: string): Promise<void> {
    try {
      await firstValueFrom(
        this.http.delete(this.urlSesiones, {
          headers: new HttpHeaders({ Authorization: `Bearer ${acceso}` }),
        }),
      );
    } catch {
      // Ya no hay nada que hacer aquí: el token vence solo en el servidor.
    }
  }
}

/** Qué falló al iniciar o desbloquear, sin distinguir la causa de un 401 (catalogo-api §1). */
export function clasificar(e: unknown): FalloInicio {
  if (!(e instanceof HttpErrorResponse)) return 'servidor';
  if (e.status === 0) return 'sin-red';
  if (e.status === 401) return 'credenciales';
  if (e.status === 403) return 'terminal';
  return 'servidor';
}

export function mensajeDe(fallo: FalloInicio): string {
  switch (fallo) {
    case 'credenciales':
      return MENSAJE_CREDENCIALES;
    case 'terminal':
      return MENSAJE_TERMINAL;
    case 'sin-red':
      return MENSAJE_SIN_RED;
    case 'cancelado':
      return '';
    default:
      return MENSAJE_SERVIDOR;
  }
}

const CANCELADO: ResultadoInicio = { correcto: false, fallo: 'cancelado', mensaje: '' };

/** Los motivos que el servidor da por campo (reglas, no detalles internos); la política de largo es suya. */
function motivosDelServidor(e: unknown): string {
  const detalle = e instanceof HttpErrorResponse ? (e.error as CuerpoError | null)?.detalle : null;
  if (!Array.isArray(detalle)) return '';
  const textos = detalle
    .map((d) => d?.mensaje)
    .filter((m): m is string => typeof m === 'string' && m.length > 0 && m.length <= 200)
    .slice(0, 3);
  return textos.length ? ` ${textos.join(' ')}` : '';
}

function falloDeCambio(e: unknown): FalloCambio {
  if (!(e instanceof HttpErrorResponse)) return 'servidor';
  if (e.status === 0) return 'sin-red';
  if (e.status === 422) {
    switch (codigoDeError(e)) {
      case CODIGO_CONTRASENA_ACTUAL_INCORRECTA:
        return 'contrasena-actual';
      case CODIGO_BLOQUEO_TEMPORAL:
        return 'bloqueo';
      case CODIGO_DATOS_INVALIDOS:
        return 'datos';
      case CODIGO_CONTRASENA_NO_CUMPLE_POLITICA:
        return 'politica';
    }
  }
  return 'servidor';
}

function mensajeDeCambio(fallo: FalloCambio, e: unknown): string {
  switch (fallo) {
    case 'contrasena-actual':
      return MENSAJE_CONTRASENA_ACTUAL;
    case 'bloqueo':
      return MENSAJE_BLOQUEO_TEMPORAL;
    case 'datos':
      return `${MENSAJE_CONTRASENA_NUEVA}${motivosDelServidor(e)}`;
    case 'politica': {
      // IT-015: el servidor manda el código de cada regla incumplida; se explica una por una.
      const motivos = motivosDePolitica(
        e instanceof HttpErrorResponse ? (e.error as CuerpoError | null) : null,
      );
      return motivos.length
        ? `${MENSAJE_CONTRASENA_NUEVA} La contraseña ${motivos.join('; ')}.`
        : MENSAJE_CONTRASENA_NUEVA;
    }
    case 'sin-red':
      return MENSAJE_SIN_RED;
    default:
      return MENSAJE_SERVIDOR;
  }
}

/** Código de un cuerpo de error del servidor, si lo trae. */
export function codigoDeError(e: HttpErrorResponse): string | undefined {
  const cuerpo = e.error as CuerpoError | null;
  return typeof cuerpo?.codigo === 'string' ? cuerpo.codigo : undefined;
}
