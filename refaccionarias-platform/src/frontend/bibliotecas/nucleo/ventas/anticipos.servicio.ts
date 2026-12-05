import { HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, httpConPlazo, llamarApi, parametros } from '../comun/llamar-api';
import { type RutaDeSonda, sondarClave } from '../comun/sonda-de-clave';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_POS } from '../pos/pos.mensajes';
import { MENSAJES_ANTICIPO } from './anticipos.mensajes';
import type {
  Anticipo,
  AnticipoAplicado,
  AplicarAnticipoPeticion,
  AnticipoConMovimientos,
  AnticipoDevuelto,
  AnticipoRecibido,
  ConsultaDeAnticipos,
  DevolverAnticipoPeticion,
  RecibirAnticipoPeticion,
  ReembolsarAnticipoPeticion,
  ReembolsoDeAnticipo,
} from './anticipos.tipos';
import { MENSAJES_DEVOLUCION } from './devoluciones.mensajes';
import type { PagosReembolsables } from './devoluciones.tipos';

const seg = encodeURIComponent;
const MENSAJES = { ...MENSAJES_POS, ...MENSAJES_DEVOLUCION, ...MENSAJES_ANTICIPO };

/**
 * Anticipos (IT-101; SPEC-VEN-003 §5.1). Recibir y devolver en dinero pasan por la caja (`/pos`); consultar y devolver a saldo
 * a favor son de VEN. Toda escritura lleva `Idempotency-Key`. No hay `PUT`, `PATCH` ni `DELETE` (BR-CORE-005).
 */
@Injectable({ providedIn: 'root' })
export class AnticiposServicio {
  private readonly http = httpConPlazo();
  private readonly entorno = inject(ENTORNO);

  private get ven(): string {
    return `${this.entorno.urlApi}/ven/anticipos`;
  }
  private get pos(): string {
    return `${this.entorno.urlApi}/pos`;
  }

  private llamar<T>(p: Parameters<typeof llamarApi<T>>[0]): Promise<ResultadoApi<T>> {
    return llamarApi(p, MENSAJES);
  }

  /** Sonda de la clave (H8, DEC-214): la misma ruta y la misma clave, sin cuerpo. Ver `comun/sonda-de-clave.ts`. */
  sondar(ruta: RutaDeSonda, clave: string): Promise<ResultadoApi<unknown>> {
    return sondarClave(this.http, this.entorno.urlApi, ruta, clave);
  }

  listar(c: ConsultaDeAnticipos): Promise<ResultadoApi<Pagina<Anticipo>>> {
    const params = parametros(c, {
      clienteId: c.clienteId,
      conSaldo: c.conSaldo ? true : undefined,
      folio: c.folio,
    });
    return this.llamar(this.http.get<Pagina<Anticipo>>(this.ven, { params }));
  }

  obtener(id: string): Promise<ResultadoApi<AnticipoConMovimientos>> {
    return this.llamar(this.http.get<AnticipoConMovimientos>(`${this.ven}/${seg(id)}`));
  }

  recibir(c: RecibirAnticipoPeticion, clave: string): Promise<ResultadoApi<AnticipoRecibido>> {
    return this.llamar(this.http.post<AnticipoRecibido>(`${this.pos}/cobros`, c, conClave(clave)));
  }

  aplicar(
    id: string,
    c: AplicarAnticipoPeticion,
    clave: string,
  ): Promise<ResultadoApi<AnticipoAplicado>> {
    return this.llamar(
      this.http.post<AnticipoAplicado>(`${this.ven}/${seg(id)}/aplicar`, c, conClave(clave)),
    );
  }

  devolverASaldoFavor(
    id: string,
    c: DevolverAnticipoPeticion,
    clave: string,
  ): Promise<ResultadoApi<AnticipoDevuelto>> {
    return this.llamar(
      this.http.post<AnticipoDevuelto>(`${this.ven}/${seg(id)}/devolver`, c, conClave(clave)),
    );
  }

  pagosReembolsables(id: string): Promise<ResultadoApi<PagosReembolsables>> {
    return this.llamar(
      this.http.get<PagosReembolsables>(`${this.pos}/reembolsos/pagos-reembolsables`, {
        params: new HttpParams().set('documentoTipo', 'ven.anticipo').set('documentoId', id),
      }),
    );
  }

  reembolsar(
    c: ReembolsarAnticipoPeticion,
    clave: string,
  ): Promise<ResultadoApi<ReembolsoDeAnticipo>> {
    return this.llamar(
      this.http.post<ReembolsoDeAnticipo>(`${this.pos}/reembolsos`, c, conClave(clave)),
    );
  }
}
