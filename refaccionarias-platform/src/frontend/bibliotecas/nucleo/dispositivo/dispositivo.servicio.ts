import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJE_SERVIDOR, MENSAJE_SIN_RED } from '../sesion/mensajes';
import {
  ALMACEN_IDENTIDAD,
  IdentidadPc,
  SucursalDeLaPc,
  TipoDispositivo,
  indexedDbDisponible,
} from './almacen-identidad';
import { exportarPublica, firmarDesafio, generarPar } from './claves';

export const MENSAJE_ACTIVACION_NO_VALIDA =
  'El código no es válido: puede estar mal escrito, vencido, usado o con demasiados intentos. Pide un código nuevo al administrador.';
export const MENSAJE_SIN_CONTEXTO_SEGURO =
  'Esta computadora debe abrir la aplicación por la dirección segura del servidor (https://). Pide al administrador esa dirección; desde esta dirección no se puede activar.';
export const MENSAJE_SIN_ALMACEN =
  'Este navegador no permite guardar la identidad de la computadora (por ejemplo, en una ventana privada). Abre la aplicación en una ventana normal e inténtalo de nuevo.';
export const MENSAJE_ACTIVADA_SIN_GUARDAR =
  'El servidor aceptó el código, pero este navegador no pudo guardar la identidad. Pide al administrador un código nuevo y activa de nuevo en una ventana normal.';

/** Descripción de la PC que viaja en la activación (SPEC-SYN-001 §5). */
export interface DescripcionDePc {
  readonly nombre?: string;
  readonly navegador: string;
  readonly sistema: string;
}

/** Respuesta 201 de `POST /syn/activacion`. */
interface RespuestaActivacion {
  readonly dispositivoId: string;
  readonly sucursal: SucursalDeLaPc;
  readonly tipo: TipoDispositivo;
}

interface RespuestaDesafio {
  readonly desafio: string;
  readonly venceEn: string;
}

/** Prueba de posesión que se agrega al cuerpo de iniciar y renovar sesión. */
export interface PruebaDePosesion {
  readonly id: string;
  readonly desafio: string;
  readonly firma: string;
}

export type FalloDeActivacion = 'codigo' | 'contexto' | 'almacen' | 'sin-red' | 'servidor';
export type ResultadoActivacion =
  | { readonly correcto: true }
  | { readonly correcto: false; readonly fallo: FalloDeActivacion; readonly mensaje: string };

/** `terminal`: 403, la PC no está autorizada (desconocida, suspendida o revocada). */
export type FalloDePosesion = 'terminal' | 'sin-red' | 'servidor';
export type ResultadoPosesion =
  | { readonly ok: true; readonly dispositivo: PruebaDePosesion }
  | {
      readonly ok: false;
      readonly fallo: FalloDePosesion;
      readonly motivo?: MotivoDePcNoAutorizada;
    };

/** Por qué el servidor no autoriza a la PC (campo `motivo` del 403, SPEC-SYN-001 §5, precisiones del contrato). */
export type MotivoDePcNoAutorizada = 'suspendida' | 'revocada' | 'no-reconocida';

/** El `motivo` de un 403 de PC no autorizada, si el servidor lo dio y es uno de los tres conocidos. */
export function motivoDeError(e: unknown): MotivoDePcNoAutorizada | undefined {
  if (!(e instanceof HttpErrorResponse)) return undefined;
  const motivo = (e.error as { motivo?: unknown } | null)?.motivo;
  return motivo === 'suspendida' || motivo === 'revocada' || motivo === 'no-reconocida'
    ? motivo
    : undefined;
}

/** Estado de la identidad local: `apagado` con la bandera apagada, y no se toca nada. */
export type EstadoIdentidad = 'apagado' | 'cargando' | 'sin-identidad' | 'activada';

/** Navegador y sistema para la descripción, a partir de `navigator` (sin datos personales). */
export function describirEquipo(nav: Pick<Navigator, 'userAgent'> & { userAgentData?: unknown }): {
  navegador: string;
  sistema: string;
} {
  const ua = nav.userAgent ?? '';
  const version = (re: RegExp) => re.exec(ua)?.[1];
  let navegador = 'Navegador desconocido';
  if (/Edg\//.test(ua)) navegador = `Edge ${version(/Edg\/(\d+)/) ?? ''}`;
  else if (/OPR\//.test(ua)) navegador = `Opera ${version(/OPR\/(\d+)/) ?? ''}`;
  else if (/Firefox\//.test(ua)) navegador = `Firefox ${version(/Firefox\/(\d+)/) ?? ''}`;
  else if (/Chrome\//.test(ua)) navegador = `Chrome ${version(/Chrome\/(\d+)/) ?? ''}`;
  else if (/Safari\//.test(ua)) navegador = `Safari ${version(/Version\/(\d+)/) ?? ''}`;
  let sistema = 'Sistema desconocido';
  if (/Windows/.test(ua)) sistema = 'Windows';
  else if (/Android/.test(ua)) sistema = 'Android';
  else if (/iPhone|iPad/.test(ua)) sistema = 'iOS';
  else if (/Mac OS X|Macintosh/.test(ua)) sistema = 'macOS';
  else if (/CrOS/.test(ua)) sistema = 'ChromeOS';
  else if (/Linux/.test(ua)) sistema = 'Linux';
  return { navegador: navegador.trim(), sistema };
}

/**
 * Identidad de esta PC (IT-017; SPEC-SYN-001 §6, ADR-016). Con la bandera `pcConParDeClaves`
 * apagada no hace nada. Con ella encendida:
 * - al arrancar lee la identidad de IndexedDB; sin ella la aplicación pide activar la PC;
 * - `activar` genera el par (privada no extraíble), manda el código y la clave pública, y guarda la
 *   identidad SOLO si el servidor la aceptó;
 * - `probarPosesion` pide un desafío (uno por intento), lo firma y lo entrega para iniciar o renovar.
 * La clave privada nunca sale de este servicio ni se expone como señal.
 */
@Injectable({ providedIn: 'root' })
export class DispositivoServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);
  private readonly almacen = inject(ALMACEN_IDENTIDAD);

  /** La bandera `pcConParDeClaves` está encendida. */
  readonly habilitado = this.entorno.banderas?.pcConParDeClaves === true;

  private readonly _estado = signal<EstadoIdentidad>(this.habilitado ? 'cargando' : 'apagado');
  private readonly _identidad = signal<Omit<IdentidadPc, 'par'> | null>(null);
  private par: CryptoKeyPair | null = null;

  readonly estado = this._estado.asReadonly();
  /** Identificador de la PC (no es secreto): va en `X-Dispositivo`. */
  readonly dispositivoId = computed(() => this._identidad()?.dispositivoId ?? null);
  readonly sucursal = computed(() => this._identidad()?.sucursal ?? null);
  readonly tipo = computed(() => this._identidad()?.tipo ?? null);
  /** Hay que mostrar la pantalla de activación en lugar del inicio de sesión. */
  readonly requiereActivacion = computed(() => this._estado() === 'sin-identidad');
  readonly cargando = computed(() => this._estado() === 'cargando');

  private get urlSyn(): string {
    return `${this.entorno.urlApi}/syn`;
  }

  /** Contexto seguro (HTTPS o `localhost`) con WebCrypto: sin él no se puede generar el par. */
  contextoSeguro(): boolean {
    return globalThis.isSecureContext === true && typeof globalThis.crypto?.subtle === 'object';
  }

  /** IndexedDB existe (algunos navegadores lo apagan en ventanas privadas). */
  almacenDisponible(): boolean {
    return indexedDbDisponible();
  }

  /** Lee la identidad guardada. Sin bandera no hace nada. Un fallo del almacén equivale a no tener identidad. */
  async cargar(): Promise<void> {
    if (!this.habilitado) return;
    this._estado.set('cargando');
    try {
      const identidad = await this.almacen.leer();
      if (identidad) {
        this.fijar(identidad);
        return;
      }
    } catch {
      // Sin almacén legible no hay identidad: la pantalla de activación lo explicará.
    }
    this.par = null;
    this._identidad.set(null);
    this._estado.set('sin-identidad');
  }

  private fijar(identidad: IdentidadPc): void {
    this.par = identidad.par;
    this._identidad.set({
      dispositivoId: identidad.dispositivoId,
      sucursal: identidad.sucursal,
      tipo: identidad.tipo,
    });
    this._estado.set('activada');
  }

  /**
   * Activa esta PC con el código de 8 dígitos. El 422 es el mismo para código inválido, vencido,
   * usado o con demasiados intentos: el mensaje también.
   */
  async activar(codigo: string, nombre?: string): Promise<ResultadoActivacion> {
    if (!this.contextoSeguro()) {
      return { correcto: false, fallo: 'contexto', mensaje: MENSAJE_SIN_CONTEXTO_SEGURO };
    }
    if (!this.almacenDisponible()) {
      return { correcto: false, fallo: 'almacen', mensaje: MENSAJE_SIN_ALMACEN };
    }
    let par: CryptoKeyPair;
    let clavePublica;
    try {
      par = await generarPar();
      clavePublica = await exportarPublica(par);
    } catch {
      return { correcto: false, fallo: 'contexto', mensaje: MENSAJE_SIN_CONTEXTO_SEGURO };
    }
    const equipo = describirEquipo(globalThis.navigator);
    const descripcion: DescripcionDePc = {
      ...(nombre?.trim() ? { nombre: nombre.trim() } : {}),
      ...equipo,
    };
    let r: RespuestaActivacion;
    try {
      r = await firstValueFrom(
        this.http.post<RespuestaActivacion>(`${this.urlSyn}/activacion`, {
          codigo,
          clavePublica,
          descripcion,
        }),
      );
    } catch (e) {
      return fallarActivacion(e);
    }
    const identidad: IdentidadPc = {
      dispositivoId: r.dispositivoId,
      par,
      sucursal: r.sucursal,
      tipo: r.tipo,
    };
    try {
      await this.almacen.guardar(identidad);
    } catch {
      return { correcto: false, fallo: 'almacen', mensaje: MENSAJE_ACTIVADA_SIN_GUARDAR };
    }
    this.fijar(identidad);
    return { correcto: true };
  }

  /** Pide un desafío NUEVO (un solo uso), lo firma y lo devuelve listo para el cuerpo de la sesión. */
  async probarPosesion(): Promise<ResultadoPosesion> {
    const id = this.dispositivoId();
    const par = this.par;
    if (!id || !par) return { ok: false, fallo: 'terminal' };
    let respuesta: RespuestaDesafio;
    try {
      respuesta = await firstValueFrom(
        this.http.post<RespuestaDesafio>(`${this.urlSyn}/desafios`, { dispositivoId: id }),
      );
    } catch (e) {
      return { ok: false, fallo: falloDePosesion(e), motivo: motivoDeError(e) };
    }
    try {
      const firma = await firmarDesafio(par.privateKey, respuesta.desafio);
      return { ok: true, dispositivo: { id, desafio: respuesta.desafio, firma } };
    } catch {
      return { ok: false, fallo: 'servidor' };
    }
  }

  /**
   * IT-850: el servidor ya reconoce este equipo por la huella de su certificado, así que la llave del método anterior
   * sobra. La borra de IndexedDB sin pasar a `sin-identidad` (un equipo autorizado no debe ver «Activar esta
   * computadora»). Si el borrado falla no finge nada: la identidad sigue y se intenta otra vez en el siguiente arranque.
   * Con la identidad retirada, `dispositivoId()` es nulo y el interceptor deja de mandar `X-Dispositivo`.
   */
  async retirarIdentidadAnterior(): Promise<boolean> {
    try {
      await this.almacen.borrar();
    } catch {
      return false;
    }
    this.par = null;
    this._identidad.set(null);
    return true;
  }

  /** Borra la identidad local (solo tras confirmar «Activar de nuevo»): la aplicación vuelve a pedir activación. */
  async olvidar(): Promise<void> {
    try {
      await this.almacen.borrar();
    } catch {
      // Si no se pudo borrar, al recargar se leerá de nuevo: no se finge un borrado.
      return;
    }
    this.par = null;
    this._identidad.set(null);
    this._estado.set('sin-identidad');
  }
}

function fallarActivacion(e: unknown): ResultadoActivacion {
  if (e instanceof HttpErrorResponse) {
    if (e.status === 0) return { correcto: false, fallo: 'sin-red', mensaje: MENSAJE_SIN_RED };
    if (e.status === 422) {
      return { correcto: false, fallo: 'codigo', mensaje: MENSAJE_ACTIVACION_NO_VALIDA };
    }
  }
  return { correcto: false, fallo: 'servidor', mensaje: MENSAJE_SERVIDOR };
}

function falloDePosesion(e: unknown): FalloDePosesion {
  if (!(e instanceof HttpErrorResponse)) return 'servidor';
  if (e.status === 0) return 'sin-red';
  if (e.status === 403) return 'terminal';
  return 'servidor';
}
