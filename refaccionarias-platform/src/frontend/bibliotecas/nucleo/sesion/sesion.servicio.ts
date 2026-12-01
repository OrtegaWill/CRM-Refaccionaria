import { HttpClient, HttpErrorResponse, HttpHeaders, HttpResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ENTORNO } from '../configuracion/entorno';
import { CapturaServicio } from '../captura/captura.servicio';
import {
  MENSAJE_CAMBIO_POR_ADMINISTRADOR,
  MENSAJE_CREDENCIALES,
  MENSAJE_SERVIDOR,
  MENSAJE_SIN_RED,
  MENSAJE_TERMINAL,
} from './mensajes';
import type {
  CuerpoError,
  EstadoSesion,
  FalloInicio,
  MotivoCierre,
  RespuestaInicio,
  RespuestaTokens,
  ResultadoCambio,
  ResultadoInicio,
  ResultadoRenovacion,
} from './sesion.tipos';

/** Código de error de una terminal no autorizada (catalogo-api §1, tipo `acceso-denegado`). */
export const CODIGO_TERMINAL_NO_AUTORIZADA = 'core.sesion.dispositivo_no_autorizado';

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
/** `setTimeout` desborda con más de 2^31 - 1 ms. */
const ESPERA_MAXIMA_MS = 2_147_483_000;

interface Tokens {
  readonly acceso: string;
  readonly accesoVenceEn: number;
  readonly renovacion: string;
  /** Hora del servidor en que vence la renovación: pasada, la sesión ya no se puede extender. */
  readonly renovacionVenceEn: number;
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

  private readonly _estado = signal<EstadoSesion>('sin-sesion');
  private readonly _usuario = signal<string | null>(null);
  private readonly _debeCambiarContrasena = signal(false);
  private readonly _motivoCierre = signal<MotivoCierre | null>(null);
  private readonly _cierrePendiente = signal(false);

  private tokens: Tokens | null = null;
  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private temporizadorVencimiento: ReturnType<typeof setTimeout> | null = null;
  /** Servidor menos terminal, en ms, según la cabecera `Date`; 0 si no la hubo. */
  private desfase = 0;
  /** Cuándo corrió la última renovación programada (para el piso). */
  private ultimaProgramada = -INTERVALO_MINIMO_RENOVACION_MS;
  private renovando: Promise<ResultadoRenovacion> | null = null;

  readonly estado = this._estado.asReadonly();
  /** Nombre de acceso con el que se abrió la sesión (no es un dato secreto). */
  readonly usuario = this._usuario.asReadonly();
  readonly debeCambiarContrasena = this._debeCambiarContrasena.asReadonly();
  /** Por qué se cerró la última sesión; `null` si nunca hubo o se inició otra. */
  readonly motivoCierre = this._motivoCierre.asReadonly();
  /** Hay un cierre de sesión esperando confirmación: lo capturado se perdería. */
  readonly cierrePendiente = this._cierrePendiente.asReadonly();
  /** El cascarón se muestra con sesión activa, bloqueada o por reautenticar. */
  readonly conAcceso = computed(() => this._estado() !== 'sin-sesion');

  private get urlSesiones(): string {
    return `${this.entorno.urlApi}/core/sesiones`;
  }

  /** Token de acceso vigente, para el interceptor. `null` sin sesión. */
  tokenDeAcceso(): string | null {
    return this.tokens?.acceso ?? null;
  }

  async iniciar(nombreAcceso: string, contrasena: string): Promise<ResultadoInicio> {
    try {
      const respuesta = await firstValueFrom(
        this.http.post<RespuestaInicio>(
          this.urlSesiones,
          { nombreAcceso, contrasena },
          { observe: 'response' },
        ),
      );
      const r = respuesta.body as RespuestaInicio;
      this.guardar(r.tokens, respuesta);
      this._usuario.set(nombreAcceso);
      this._debeCambiarContrasena.set(r.debeCambiarContrasena);
      this._motivoCierre.set(null);
      this._estado.set('activa');
      return { correcto: true, debeCambiarContrasena: r.debeCambiarContrasena };
    } catch (e) {
      const fallo = clasificar(e);
      return { correcto: false, fallo, mensaje: mensajeDe(fallo) };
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
    const anterior = this.tokens;
    const r = await this.iniciar(usuario, contrasena);
    if (r.correcto && anterior) void this.cerrarEnServidor(anterior.acceso);
    return r;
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
    return this.iniciar(usuario, contrasena);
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

  /**
   * Cambio de contraseña obligatorio. La ruta del servidor llega en 4p y el catálogo de API aún no
   * fija su contrato: no se inventa. Con la bandera apagada, o encendida sin implementar, no se
   * llama a nada y se indica que el administrador debe cambiarla.
   */
  async cambiarContrasena(nueva: string): Promise<ResultadoCambio> {
    // Cuando 4p publique la ruta: llamarla aquí con `nueva` si `entorno.cambioContrasenaHabilitado`.
    void nueva; // todavía no hay a dónde enviarla
    return { correcto: false, fallo: 'sin-ruta', mensaje: MENSAJE_CAMBIO_POR_ADMINISTRADOR };
  }

  /** Cierra la sesión: la pantalla de inicio aparece de inmediato; el servidor se avisa después. */
  async cerrar(): Promise<void> {
    const acceso = this.tokens?.acceso ?? null;
    this.cerrarLocal('usuario');
    if (acceso) await this.cerrarEnServidor(acceso);
  }

  /** Cierra solo en este equipo (sesión vencida, terminal rechazada): no hay con qué avisar al servidor. */
  cerrarLocal(motivo: MotivoCierre): void {
    this.detenerTemporizador();
    this.detenerVencimiento();
    this.tokens = null;
    this._cierrePendiente.set(false);
    this._usuario.set(null);
    this._debeCambiarContrasena.set(false);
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
      const respuesta = await firstValueFrom(
        this.http.post<RespuestaTokens>(
          `${this.urlSesiones}/renovar`,
          { tokenRenovacion: actual.renovacion },
          { observe: 'response' },
        ),
      );
      if (this.tokens !== actual) return 'rechazada'; // se cerró mientras tanto
      this.guardar(respuesta.body as RespuestaTokens, respuesta);
      return 'renovada';
    } catch (e) {
      if (e instanceof HttpErrorResponse && (e.status === 401 || e.status === 403)) {
        if (this.tokens === actual) {
          // 403: terminal no autorizada, no hay con qué reautenticar. 401: venció la sesión.
          if (e.status === 403) this.cerrarLocal('terminal');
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
    if (!Number.isNaN(fecha)) this.desfase = fecha - Date.now();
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
    const espera = Math.min(
      Math.max(this.tokens.renovacionVenceEn - this.horaDelServidor(), ESPERA_MINIMA_MS),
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
    default:
      return MENSAJE_SERVIDOR;
  }
}

/** Código de un cuerpo de error del servidor, si lo trae. */
export function codigoDeError(e: HttpErrorResponse): string | undefined {
  const cuerpo = e.error as CuerpoError | null;
  return typeof cuerpo?.codigo === 'string' ? cuerpo.codigo : undefined;
}
