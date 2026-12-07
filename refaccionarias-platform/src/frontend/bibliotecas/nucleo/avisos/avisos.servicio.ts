import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import type { Pagina } from '../administracion/administracion.tipos';
import { ResultadoApi, conClave, llamarApi, parametros } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { claveNueva } from '../idempotencia/idempotencia';
import { MENSAJES_AVISOS } from './avisos.mensajes';
import type { Aviso, ConsultaDeAvisos, ResumenDeAvisos } from './avisos.tipos';

/**
 * Cliente de `/core/avisos` (SPEC-CORE-003 §5). Una petición por método. Empresa y sucursal salen de la sesión, nunca
 * de aquí (BR-CORE-001). Las escrituras llevan `Idempotency-Key`; el reintento de la misma operación reusa su clave.
 */
@Injectable({ providedIn: 'root' })
export class AvisosServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/core/avisos`;
  }

  listar(c: ConsultaDeAvisos): Promise<ResultadoApi<Pagina<Aviso>>> {
    return llamarApi(
      this.http.get<Pagina<Aviso>>(this.base, {
        params: parametros(c, { leido: c.leido, severidad: c.severidad }),
      }),
      MENSAJES_AVISOS,
    );
  }

  resumen(): Promise<ResultadoApi<ResumenDeAvisos>> {
    return llamarApi(this.http.get<ResumenDeAvisos>(`${this.base}/resumen`), MENSAJES_AVISOS);
  }

  marcarLeido(id: string, clave: string = claveNueva()): Promise<ResultadoApi<void>> {
    return llamarApi(
      this.http.post<void>(`${this.base}/${encodeURIComponent(id)}/leer`, null, conClave(clave)),
      MENSAJES_AVISOS,
    );
  }

  leerTodos(clave: string = claveNueva()): Promise<ResultadoApi<void>> {
    return llamarApi(
      this.http.post<void>(`${this.base}/leer-todos`, null, conClave(clave)),
      MENSAJES_AVISOS,
    );
  }
}
