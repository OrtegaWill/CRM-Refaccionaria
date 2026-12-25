import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import type { Observable } from 'rxjs';
import { ENTORNO } from '../configuracion/entorno';
import type { SucursalDeLaPc, TipoDispositivo } from './almacen-identidad';

/** Dónde va la consulta del equipo (IT-850; enmienda de SPEC-SYN-001 §5, fila «Estado del equipo»). */
export type EstadoEquipo = 'sin-consultar' | 'consultando' | 'autorizado' | 'no-autorizado';
/** Por qué el servidor no autoriza a este equipo. `sin-certificado`: la conexión no trajo certificado (método anterior). */
export type MotivoEquipo = 'sin-certificado' | 'no-reconocida' | 'suspendida' | 'revocada';
/** Los motivos que dejan al equipo fuera sin el método anterior: se explican en su pantalla. */
export type MotivoEquipoBloqueado = Exclude<MotivoEquipo, 'sin-certificado'>;

/** Respuesta 200 de `GET /syn/equipo`. */
type RespuestaEquipo =
  | {
      readonly autorizado: true;
      readonly dispositivoId: string;
      readonly nombre: string;
      readonly tipo: TipoDispositivo;
      readonly sucursal: SucursalDeLaPc;
    }
  | { readonly autorizado: false; readonly motivo: MotivoEquipo };

/** Tiempo máximo de la consulta: sin respuesta, la aplicación sigue con el método anterior. */
export const ESPERA_DE_EQUIPO_MS = 5000;

const MOTIVOS: readonly MotivoEquipo[] = [
  'sin-certificado',
  'no-reconocida',
  'suspendida',
  'revocada',
];
const esMotivo = (m: unknown): m is MotivoEquipo => MOTIVOS.includes(m as MotivoEquipo);

/**
 * Estado del equipo físico (IT-850; ADR-018 decisiones 3, 6 y 11). Al abrir la aplicación pregunta al servidor, que
 * mira solo la huella del certificado de la conexión, si este equipo está autorizado. Solo con la bandera
 * `pcConParDeClaves`: apagada, no pide nada. La huella no existe en el cliente: este servicio no la lee ni la manda.
 * Un fallo (red, 404, 5xx o más de 5 s) cuenta como `sin-certificado`, es decir, el método anterior tal como es hoy;
 * por un fallo nunca se borra nada.
 */
@Injectable({ providedIn: 'root' })
export class EquipoServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  /** La bandera `pcConParDeClaves` está encendida. */
  readonly habilitado = this.entorno.banderas?.pcConParDeClaves === true;

  private readonly _estado = signal<EstadoEquipo>('sin-consultar');
  private readonly _motivo = signal<MotivoEquipo | null>(null);
  /** `sin-certificado` lo dijo el servidor (y no un fallo). */
  private readonly _confirmado = signal(false);
  private readonly _equipo = signal<Extract<RespuestaEquipo, { autorizado: true }> | null>(null);
  private consulta = 0;

  readonly estado = this._estado.asReadonly();
  readonly motivo = this._motivo.asReadonly();
  readonly dispositivoId = computed(() => this._equipo()?.dispositivoId ?? null);
  readonly nombre = computed(() => this._equipo()?.nombre ?? null);
  readonly tipo = computed(() => this._equipo()?.tipo ?? null);
  readonly sucursal = computed(() => this._equipo()?.sucursal ?? null);
  readonly consultando = computed(() => this._estado() === 'consultando');
  readonly autorizado = computed(() => this._estado() === 'autorizado');
  /** Suspendido, revocado o no reconocido: ni inicio de sesión ni activación en el navegador. */
  readonly bloqueado = computed<MotivoEquipoBloqueado | null>(() => {
    const m = this._motivo();
    return this._estado() === 'no-autorizado' && m && m !== 'sin-certificado' ? m : null;
  });
  /** El servidor respondió de verdad que la conexión no trae certificado. */
  readonly sinCertificadoConfirmado = computed(
    () =>
      this._estado() === 'no-autorizado' &&
      this._motivo() === 'sin-certificado' &&
      this._confirmado(),
  );

  /** Pregunta al servidor por este equipo. Sin bandera no hace nada. Nunca lanza. */
  async consultar(): Promise<void> {
    if (!this.habilitado) return;
    const esta = ++this.consulta;
    this._estado.set('consultando');
    try {
      const r = await conTope(this.http.get<RespuestaEquipo>(`${this.entorno.urlApi}/syn/equipo`));
      if (esta !== this.consulta) return;
      if (r?.autorizado === true) {
        this._equipo.set(r);
        this._motivo.set(null);
        this._confirmado.set(false);
        this._estado.set('autorizado');
        return;
      }
      if (r?.autorizado === false && esMotivo(r.motivo)) {
        this.noAutorizado(r.motivo, true);
        return;
      }
      this.noAutorizado('sin-certificado', false);
    } catch (e) {
      if (esta !== this.consulta) return;
      const motivo = motivoDe403(e);
      this.noAutorizado(motivo ?? 'sin-certificado', motivo !== null);
    }
  }

  private noAutorizado(motivo: MotivoEquipo, confirmado: boolean): void {
    this._equipo.set(null);
    this._motivo.set(motivo);
    this._confirmado.set(confirmado);
    this._estado.set('no-autorizado');
  }
}

/**
 * La primera respuesta de la consulta, o un fallo si tarda más de `ESPERA_DE_EQUIPO_MS`; al vencer cancela la petición.
 * Sin el operador `timeout`, para no crecer el paquete inicial.
 */
function conTope<T>(consulta: Observable<T>): Promise<T> {
  return new Promise<T>((resolver, rechazar) => {
    const reloj = setTimeout(() => {
      suscripcion.unsubscribe();
      rechazar(new Error('sin respuesta'));
    }, ESPERA_DE_EQUIPO_MS);
    const suscripcion = consulta.subscribe({
      next: (v) => {
        clearTimeout(reloj);
        resolver(v);
      },
      error: (e: unknown) => {
        clearTimeout(reloj);
        rechazar(e);
      },
    });
  });
}

/** 403 `core.sesion.dispositivo_no_autorizado` con un `motivo` conocido; cualquier otro error es un fallo. */
function motivoDe403(e: unknown): MotivoEquipoBloqueado | null {
  if (!(e instanceof HttpErrorResponse) || e.status !== 403) return null;
  const m = (e.error as { motivo?: unknown } | null)?.motivo;
  return m === 'suspendida' || m === 'revocada' || m === 'no-reconocida' ? m : null;
}
