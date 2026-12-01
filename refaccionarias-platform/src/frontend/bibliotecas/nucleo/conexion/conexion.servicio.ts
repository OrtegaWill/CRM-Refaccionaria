import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom, timeout } from 'rxjs';
import { ENTORNO } from '../configuracion/entorno';

/**
 * Estados de la conexión (diseno-interfaz.md §8). `verificando` es el de antes de la primera
 * respuesta de `/core/salud`: no se pinta de verde algo que aún no se comprobó.
 */
export type EstadoConexion =
  | 'verificando'
  | 'en-linea'
  | 'sin-internet'
  | 'sincronizando'
  | 'error-sincronizacion'
  | 'sin-servidor';

/** Respuesta de `GET /core/salud` (catalogo-api §2). */
export interface RespuestaSalud {
  readonly estado: 'ok' | 'degradado';
  readonly servidor: string;
  readonly baseDatos: 'ok' | 'no-disponible';
}

type Servidor = 'desconocido' | 'disponible' | 'sin-servidor';

export const INTERVALO_SALUD_MS = 15_000;
export const INTERVALO_SALUD_FALLA_MS = 5_000;
export const ESPERA_SALUD_MS = 4_000;

/**
 * Conexión de la terminal. Distingue dos cosas que no son lo mismo:
 * - «Sin servidor de sucursal»: `/core/salud` no responde o responde con la base caída. No se
 *   puede cobrar; lo capturado se conserva en memoria (§8).
 * - «Sin internet»: el servidor de sucursal responde, pero el navegador no tiene salida. Se sigue
 *   vendiendo.
 * La sincronización con central la reportará SYN con `reportarSincronizacion`; mientras no
 * exista, esos dos estados no se alcanzan solos (pendiente de SYN).
 */
@Injectable({ providedIn: 'root' })
export class ConexionServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);
  private readonly documento = inject(DOCUMENT);

  private readonly _servidor = signal<Servidor>('desconocido');
  private readonly _internet = signal(this.documento.defaultView?.navigator.onLine ?? true);
  private readonly _sincronizacion = signal<{
    estado: 'ninguna' | 'sincronizando' | 'error';
    pendientes: number;
  }>({ estado: 'ninguna', pendientes: 0 });
  private readonly _baseCaida = signal(false);

  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private activo = false;
  private consultando: Promise<void> | null = null;

  readonly estado = computed<EstadoConexion>(() => {
    const servidor = this._servidor();
    if (servidor === 'sin-servidor') return 'sin-servidor';
    if (servidor === 'desconocido') return 'verificando';
    if (!this._internet()) return 'sin-internet';
    const s = this._sincronizacion().estado;
    if (s === 'error') return 'error-sincronizacion';
    if (s === 'sincronizando') return 'sincronizando';
    return 'en-linea';
  });
  /** Sin servidor de sucursal no se cobra (BR de §8); en los demás estados sí. */
  readonly puedeCobrar = computed(() => this.estado() !== 'sin-servidor');
  readonly pendientes = computed(() => this._sincronizacion().pendientes);
  /** Con el servidor arriba pero la base caída, el motivo es otro. */
  readonly baseCaida = this._baseCaida.asReadonly();

  constructor() {
    const vista = this.documento.defaultView;
    const alCambiarRed = () => {
      this._internet.set(vista?.navigator.onLine ?? true);
      void this.verificar();
    };
    vista?.addEventListener('online', alCambiarRed);
    vista?.addEventListener('offline', alCambiarRed);
    inject(DestroyRef).onDestroy(() => {
      vista?.removeEventListener('online', alCambiarRed);
      vista?.removeEventListener('offline', alCambiarRed);
      this.detener();
    });
  }

  /** Empieza a consultar `/core/salud` cada cierto tiempo. */
  iniciar(): void {
    if (this.activo) return;
    this.activo = true;
    void this.verificar();
  }

  detener(): void {
    this.activo = false;
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
  }

  /** Consulta ahora. Varias llamadas a la vez comparten la misma petición. */
  verificar(): Promise<void> {
    this.consultando ??= this.consultar().finally(() => (this.consultando = null));
    return this.consultando;
  }

  /** Una petición falló sin respuesta: comprueba de inmediato en vez de esperar al intervalo. */
  reportarFallaDeRed(): void {
    if (this.activo) void this.verificar();
  }

  /** SYN informa aquí el estado de la sincronización con central (§8). */
  reportarSincronizacion(estado: 'ninguna' | 'sincronizando' | 'error', pendientes = 0): void {
    this._sincronizacion.set({ estado, pendientes });
  }

  private async consultar(): Promise<void> {
    let falla: boolean;
    try {
      const r = await firstValueFrom(
        this.http
          .get<RespuestaSalud>(`${this.entorno.urlApi}/core/salud`)
          .pipe(timeout(ESPERA_SALUD_MS)),
      );
      const baseCaida = r.estado !== 'ok' || r.baseDatos !== 'ok';
      this._baseCaida.set(baseCaida);
      this._servidor.set(baseCaida ? 'sin-servidor' : 'disponible');
      falla = baseCaida;
    } catch {
      this._baseCaida.set(false);
      this._servidor.set('sin-servidor');
      falla = true;
    }
    if (this.activo) {
      if (this.temporizador !== null) clearTimeout(this.temporizador);
      this.temporizador = setTimeout(
        () => void this.verificar(),
        falla ? INTERVALO_SALUD_FALLA_MS : INTERVALO_SALUD_MS,
      );
    }
  }
}
