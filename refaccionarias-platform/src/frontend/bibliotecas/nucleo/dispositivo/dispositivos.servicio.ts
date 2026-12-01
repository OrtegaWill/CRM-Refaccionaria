import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ErrorUi, errorUi } from '../administracion/administracion.errores';
import type { Pagina } from '../administracion/administracion.tipos';
import type { Resultado } from '../administracion/administracion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import type { TipoDispositivo } from './almacen-identidad';
import type {
  AccionDeDispositivo,
  CodigoDeEnrolamiento,
  DatosDeDispositivoNuevo,
  Dispositivo,
  EstadoDeSincronizacion,
  EstadoDispositivo,
} from './dispositivos.tipos';

/** 422 de suspender o revocar: es la PC desde la que se opera (SPEC-SYN-001 §7, DEC-091 y DEC-094). */
export const MENSAJE_PC_PROPIA =
  'No puedes suspender ni revocar la computadora desde la que estás trabajando. Hazlo desde otra PC.';

export interface ConsultaDeDispositivos {
  readonly pagina: number;
  readonly tamano: number;
  readonly estado?: EstadoDispositivo | null;
  readonly tipo?: TipoDispositivo | null;
}

/**
 * Cliente de la administración de PCs de SYN (IT-017; SPEC-SYN-001 §5, permiso
 * `syn.dispositivo.administrar`). Cada método hace una sola petición con el contrato del servidor y
 * nunca lanza: devuelve el valor o el error ya traducido. El código de enrolamiento solo existe en el
 * valor devuelto; este servicio no lo guarda. Empresa y sucursal salen de la sesión del servidor.
 */
@Injectable({ providedIn: 'root' })
export class DispositivosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/syn`;
  }

  private async llamar<T>(
    peticion: Promise<T>,
    traducir: (e: unknown) => ErrorUi = errorUi,
  ): Promise<Resultado<T>> {
    try {
      return { ok: true, valor: await peticion };
    } catch (e) {
      return { ok: false, error: traducir(e) };
    }
  }

  listar(consulta: ConsultaDeDispositivos): Promise<Resultado<Pagina<Dispositivo>>> {
    let params = new HttpParams().set('pagina', consulta.pagina).set('tamano', consulta.tamano);
    if (consulta.estado) params = params.set('estado', consulta.estado);
    if (consulta.tipo) params = params.set('tipo', consulta.tipo);
    return this.llamar(
      firstValueFrom(this.http.get<Pagina<Dispositivo>>(`${this.base}/dispositivos`, { params })),
    );
  }

  /** `POST /syn/dispositivos` → 201 con la PC en estado `pendiente`. */
  registrar(datos: DatosDeDispositivoNuevo): Promise<Resultado<Dispositivo>> {
    return this.llamar(
      firstValueFrom(this.http.post<Dispositivo>(`${this.base}/dispositivos`, datos)),
    );
  }

  /** `POST /syn/dispositivos/{id}/codigo` → 201 `{ codigo, venceEn }`. */
  generarCodigo(id: string): Promise<Resultado<CodigoDeEnrolamiento>> {
    return this.llamar(
      firstValueFrom(
        this.http.post<CodigoDeEnrolamiento>(`${this.base}/dispositivos/${id}/codigo`, null),
      ),
    );
  }

  /** `suspender` y `revocar` responden 422 si es la PC propia: se explica. */
  cambiarEstado(id: string, accion: AccionDeDispositivo): Promise<Resultado<Dispositivo>> {
    return this.llamar(
      firstValueFrom(
        this.http.post<Dispositivo>(`${this.base}/dispositivos/${id}/${accion}`, null),
      ),
      accion === 'reactivar' ? errorUi : errorDePcPropia,
    );
  }

  /** `GET /syn/estado`. Falla en silencio: el indicador no debe alarmar. */
  async estado(): Promise<EstadoDeSincronizacion | null> {
    try {
      const r = await firstValueFrom(this.http.get<EstadoDeSincronizacion>(`${this.base}/estado`));
      return typeof r?.central === 'string' ? r : null;
    } catch {
      return null;
    }
  }
}

function errorDePcPropia(e: unknown): ErrorUi {
  if (e instanceof HttpErrorResponse && e.status === 422) {
    return { clase: 'regla', mensaje: MENSAJE_PC_PROPIA, recargar: false };
  }
  return errorUi(e);
}

/** Estado de la sincronización con central para la barra superior (`GET /syn/estado`). */
@Injectable({ providedIn: 'root' })
export class CentralServicio {
  private readonly api = inject(DispositivosServicio);
  private readonly _central = signal<string | null>(null);
  private consulta = 0;

  /** Valor de `central` (`no-configurado` mientras no exista); `null` si no se pudo consultar. */
  readonly central = this._central.asReadonly();

  async consultar(): Promise<void> {
    const mia = ++this.consulta;
    const r = await this.api.estado();
    if (mia === this.consulta) this._central.set(r?.central ?? null);
  }

  olvidar(): void {
    this.consulta++;
    this._central.set(null);
  }
}
