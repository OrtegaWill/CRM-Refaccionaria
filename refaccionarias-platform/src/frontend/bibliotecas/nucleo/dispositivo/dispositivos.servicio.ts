import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ErrorUi, errorUi } from '../administracion/administracion.errores';
import type { Pagina } from '../administracion/administracion.tipos';
import type { Resultado } from '../administracion/administracion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import type { TipoDispositivo } from './almacen-identidad';
import type {
  AccionDeDispositivo,
  CambiosDeDispositivo,
  CodigoDeEnrolamiento,
  DatosDeDispositivoNuevo,
  Dispositivo,
  EstadoDeSincronizacion,
  EstadoDispositivo,
} from './dispositivos.tipos';

/** 422 `syn.dispositivo.es_el_de_la_sesion`: es la PC desde la que se opera (SPEC-SYN-001 §7, DEC-091 y DEC-094). */
export const MENSAJE_PC_PROPIA =
  'No puedes suspender ni revocar la computadora desde la que estás trabajando. Hazlo desde otra PC.';

export const MENSAJE_NOMBRE_REPETIDO = 'Ya existe una PC con ese nombre en esta sucursal.';
export const MENSAJE_TIPO_NO_VALIDO = 'Ese tipo de PC no es válido.';
export const MENSAJE_TRANSICION_DE_PC = 'Esta acción no es válida en el estado actual de la PC.';

/** Textos por código de los errores de SYN (SPEC-SYN-001 §5, «Precisiones del contrato»). */
const MENSAJES_POR_CODIGO: Readonly<Record<string, string>> = {
  'syn.dispositivo.es_el_de_la_sesion': MENSAJE_PC_PROPIA,
  'syn.dispositivo.nombre_repetido': MENSAJE_NOMBRE_REPETIDO,
  'syn.dispositivo.tipo_no_valido': MENSAJE_TIPO_NO_VALIDO,
  'syn.dispositivo.transicion_invalida': MENSAJE_TRANSICION_DE_PC,
};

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

  private async llamar<T>(peticion: Promise<T>): Promise<Resultado<T>> {
    try {
      return { ok: true, valor: await peticion };
    } catch (e) {
      return { ok: false, error: errorDeDispositivos(e) };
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

  /** `PATCH /syn/dispositivos/{id}` con `version` (IT-851): 409 si otra persona la cambió, 422 `nombre_repetido`. */
  editar(id: string, cambios: CambiosDeDispositivo): Promise<Resultado<Dispositivo>> {
    return this.llamar(
      firstValueFrom(this.http.patch<Dispositivo>(`${this.base}/dispositivos/${id}`, cambios)),
    );
  }

  /** `DELETE /syn/dispositivos/{id}/codigo` → 204 (IT-851). Sin código vigente también responde 204. */
  anularCodigo(id: string): Promise<Resultado<null>> {
    return this.llamar(
      firstValueFrom(this.http.delete<null>(`${this.base}/dispositivos/${id}/codigo`)),
    );
  }

  /** `suspender` y `revocar` responden 422 `es_el_de_la_sesion` si es la PC propia: se explica. */
  cambiarEstado(id: string, accion: AccionDeDispositivo): Promise<Resultado<Dispositivo>> {
    return this.llamar(
      firstValueFrom(
        this.http.post<Dispositivo>(`${this.base}/dispositivos/${id}/${accion}`, null),
      ),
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

/** `errorUi` de CORE más los códigos de SYN: un código que no se conoce cae en el mensaje genérico de su estado. */
export function errorDeDispositivos(e: unknown): ErrorUi {
  const base = errorUi(e);
  const propio = base.codigo ? MENSAJES_POR_CODIGO[base.codigo] : undefined;
  return propio ? { ...base, mensaje: propio } : base;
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
