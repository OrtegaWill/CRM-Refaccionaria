import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import { ResultadoApi, conClave, llamarApi } from '@nucleo/comun/llamar-api';
import { MENSAJES_DE_PRESUPUESTO } from './presupuesto.mensajes';
import type {
  Autorizacion,
  AutorizacionRegistrada,
  CalculoDeVersion,
  DatosDeAutorizacion,
  DatosDeHallazgo,
  DatosDeLinea,
  EnviarDatos,
  Hallazgo,
  HallazgoRespuesta,
  Presupuesto,
  ResumenDePresupuesto,
} from './presupuesto.tipos';

const seg = encodeURIComponent;
interface Elementos<T> {
  readonly elementos: readonly T[];
}

/** Cliente de OC-09 a OC-13: una petición por método; toda escritura lleva `Idempotency-Key`. */
@Injectable({ providedIn: 'root' })
export class PresupuestoServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private orden(id: string): string {
    return `${this.entorno.urlApi}/tal/ordenes/${seg(id)}`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES_DE_PRESUPUESTO);
  }

  // ---- hallazgos ----

  hallazgos(ordenId: string): Promise<ResultadoApi<Elementos<Hallazgo>>> {
    return this.llamar(this.http.get<Elementos<Hallazgo>>(`${this.orden(ordenId)}/hallazgos`));
  }

  crearHallazgo(
    ordenId: string,
    d: DatosDeHallazgo,
    clave: string,
  ): Promise<ResultadoApi<HallazgoRespuesta>> {
    return this.llamar(
      this.http.post<HallazgoRespuesta>(`${this.orden(ordenId)}/hallazgos`, d, conClave(clave)),
    );
  }

  editarHallazgo(
    ordenId: string,
    d: DatosDeHallazgo,
    clave: string,
  ): Promise<ResultadoApi<HallazgoRespuesta>> {
    return this.llamar(
      this.http.put<HallazgoRespuesta>(
        `${this.orden(ordenId)}/hallazgos/${seg(d.hallazgoId)}`,
        d,
        conClave(clave),
      ),
    );
  }

  descartarHallazgo(
    ordenId: string,
    hallazgoId: string,
    d: { motivo: string; version: number },
    clave: string,
  ): Promise<ResultadoApi<HallazgoRespuesta>> {
    return this.llamar(
      this.http.post<HallazgoRespuesta>(
        `${this.orden(ordenId)}/hallazgos/${seg(hallazgoId)}/descartar`,
        d,
        conClave(clave),
      ),
    );
  }

  /** Atiende en `ordenId` una recomendación de otra orden de la misma unidad (SPEC-TAL-002 §6.1; IT-602). */
  atenderHallazgo(
    hallazgoId: string,
    ordenId: string,
    clave: string,
  ): Promise<ResultadoApi<HallazgoRespuesta>> {
    return this.llamar(
      this.http.post<HallazgoRespuesta>(
        `${this.entorno.urlApi}/tal/hallazgos/${seg(hallazgoId)}/atender`,
        { ordenId },
        conClave(clave),
      ),
    );
  }

  // ---- presupuesto ----

  versiones(ordenId: string): Promise<ResultadoApi<Elementos<ResumenDePresupuesto>>> {
    return this.llamar(
      this.http.get<Elementos<ResumenDePresupuesto>>(`${this.orden(ordenId)}/presupuestos`),
    );
  }

  version(ordenId: string, numero: number): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(this.http.get<Presupuesto>(`${this.orden(ordenId)}/presupuestos/${numero}`));
  }

  crearVersion(
    ordenId: string,
    d: { presupuestoId: string; esComplementario: boolean; version: number },
    clave: string,
  ): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(
      this.http.post<Presupuesto>(`${this.orden(ordenId)}/presupuestos`, d, conClave(clave)),
    );
  }

  agregarLinea(
    ordenId: string,
    d: DatosDeLinea,
    clave: string,
  ): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(
      this.http.post<Presupuesto>(`${this.orden(ordenId)}/lineas`, d, conClave(clave)),
    );
  }

  editarLinea(ordenId: string, d: DatosDeLinea, clave: string): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(
      this.http.put<Presupuesto>(
        `${this.orden(ordenId)}/lineas/${seg(d.lineaId)}`,
        d,
        conClave(clave),
      ),
    );
  }

  /** `DELETE` sin cuerpo: la versión de la orden viaja en la dirección. */
  retirarLinea(
    ordenId: string,
    lineaId: string,
    version: number,
    clave: string,
  ): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(
      this.http.delete<Presupuesto>(
        `${this.orden(ordenId)}/lineas/${seg(lineaId)}?version=${version}`,
        conClave(clave),
      ),
    );
  }

  enviar(
    ordenId: string,
    numero: number,
    d: EnviarDatos,
    clave: string,
  ): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(
      this.http.post<Presupuesto>(
        `${this.orden(ordenId)}/presupuestos/${numero}/enviar`,
        d,
        conClave(clave),
      ),
    );
  }

  descartar(
    ordenId: string,
    numero: number,
    d: { motivo: string; version: number },
    clave: string,
  ): Promise<ResultadoApi<Presupuesto>> {
    return this.llamar(
      this.http.post<Presupuesto>(
        `${this.orden(ordenId)}/presupuestos/${numero}/descartar`,
        d,
        conClave(clave),
      ),
    );
  }

  imprimir(ordenId: string, numero: number): Promise<ResultadoApi<Blob>> {
    return this.llamar(
      this.http.get(`${this.orden(ordenId)}/presupuestos/${numero}/pdf`, { responseType: 'blob' }),
    );
  }

  // ---- autorización ----

  autorizaciones(ordenId: string): Promise<ResultadoApi<Elementos<Autorizacion>>> {
    return this.llamar(
      this.http.get<Elementos<Autorizacion>>(`${this.orden(ordenId)}/autorizaciones`),
    );
  }

  /** Total de lo elegido, calculado por el servidor: sin efecto y sin clave (L27). */
  calcular(
    ordenId: string,
    numero: number,
    lineas: readonly string[],
  ): Promise<ResultadoApi<CalculoDeVersion>> {
    return this.llamar(
      this.http.post<CalculoDeVersion>(`${this.orden(ordenId)}/presupuestos/${numero}/calcular`, {
        lineas,
      }),
    );
  }

  autorizar(
    ordenId: string,
    d: DatosDeAutorizacion,
    clave: string,
  ): Promise<ResultadoApi<AutorizacionRegistrada>> {
    return this.llamar(
      this.http.post<AutorizacionRegistrada>(
        `${this.orden(ordenId)}/autorizaciones`,
        d,
        conClave(clave),
      ),
    );
  }
}
