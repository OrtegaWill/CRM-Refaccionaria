import { HttpClient, HttpErrorResponse, HttpParams, HttpResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, from, map, switchMap, throwError } from 'rxjs';
import { ResultadoApi, llamarApi } from '../comun/llamar-api';
import { ENTORNO } from '../configuracion/entorno';
import { MENSAJES_REP } from './reportes.mensajes';
import type {
  ConsultaDeReporte,
  Exportacion,
  FormatoDeExportacion,
  IndicadoresDelTaller,
  PaginaDeExportaciones,
  RespuestaDeLista,
  RespuestaDeOpciones,
  RespuestaDeReporte,
  ResultadoDeExportar,
} from './reportes.tipos';

const seg = encodeURIComponent;

function params(
  filtros: Readonly<Record<string, string>>,
  extra: Record<string, string | number> = {},
): HttpParams {
  let p = new HttpParams();
  for (const [k, v] of Object.entries(filtros)) if (v !== '' && v !== undefined) p = p.set(k, v);
  for (const [k, v] of Object.entries(extra)) p = p.set(k, v);
  return p;
}

/** Un error con cuerpo Blob (la petición pide un archivo) se vuelve un error normal con su JSON. */
function errorLegible(e: unknown): Observable<never> {
  if (e instanceof HttpErrorResponse && e.error instanceof Blob) {
    return from(e.error.text()).pipe(
      switchMap((t) => {
        let cuerpo: unknown = null;
        try {
          cuerpo = JSON.parse(t);
        } catch {
          cuerpo = null;
        }
        return throwError(
          () =>
            new HttpErrorResponse({
              error: cuerpo,
              status: e.status,
              statusText: e.statusText,
              url: e.url ?? undefined,
            }),
        );
      }),
    );
  }
  return throwError(() => e);
}

/** El nombre que manda el servidor, sin rutas ni caracteres de control; un `%` suelto no lo rompe y, vacío, vale el alterno. */
export function nombreDeArchivo(r: HttpResponse<Blob>, alterno: string): string {
  const d = r.headers.get('Content-Disposition') ?? '';
  const m = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(d);
  let n = m ? m[1] : '';
  try {
    n = decodeURIComponent(n);
  } catch {
    // «%» suelto: se queda el texto tal cual.
  }
  n = n
    // eslint-disable-next-line no-control-regex
    .replace(/[\u0000-\u001f\u007f]/g, '')
    .split(/[\\/]/)
    .pop()!
    .replace(/^\.+/, '')
    .trim();
  return n || alterno;
}

/**
 * Cliente de la API de REP (IT-057; SPEC-REP-001 §6.1). Solo lecturas: ninguna ruta crea ni cambia un documento. Empresa y
 * sucursal salen de la sesión y nunca se mandan. La exportación es un `GET` (T3): repetirla no duplica.
 */
@Injectable({ providedIn: 'root' })
export class ReportesServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/rep`;
  }

  /** El texto de REP gana también en un 403, 404 o 410, donde `llamarApi` solo explica 409 y 422. */
  private async llamar<T>(p: Observable<T>): Promise<ResultadoApi<T>> {
    const r = await llamarApi(p, MENSAJES_REP);
    if (r.ok) return r;
    const { codigo, clase } = r.error;
    const propio = codigo ? MENSAJES_REP[codigo] : undefined;
    return propio && clase !== 'sin-red' && clase !== 'sesion' && clase !== 'credenciales'
      ? { ok: false, error: { ...r.error, mensaje: propio } }
      : r;
  }

  /** Los reportes que el usuario puede abrir. */
  listar(): Promise<ResultadoApi<RespuestaDeLista>> {
    return this.llamar(this.http.get<RespuestaDeLista>(this.base));
  }

  /** Los indicadores del taller. Sin periodo, el servidor usa el mes en curso de la sucursal. */
  taller(periodo?: { desde: string; hasta: string }): Promise<ResultadoApi<IndicadoresDelTaller>> {
    return this.llamar(
      this.http.get<IndicadoresDelTaller>(`${this.base}/taller`, {
        params: params(periodo ?? {}),
      }),
    );
  }

  consultar(c: ConsultaDeReporte): Promise<ResultadoApi<RespuestaDeReporte>> {
    const extra: Record<string, string | number> = { pagina: c.pagina, tamano: c.tamano };
    if (c.orden) extra['orden'] = c.orden;
    return this.llamar(
      this.http.get<RespuestaDeReporte>(`${this.base}/${seg(c.reporte)}`, {
        params: params(c.filtros, extra),
      }),
    );
  }

  /** Opciones de un filtro, con el permiso y el alcance del reporte; `q` busca en el servidor. */
  opciones(
    reporte: string,
    filtro: string,
    c: { desde?: string; hasta?: string; q?: string; pagina?: number; tamano?: number } = {},
  ): Promise<ResultadoApi<RespuestaDeOpciones>> {
    const extra: Record<string, string | number> = {
      pagina: c.pagina ?? 1,
      tamano: c.tamano ?? 20,
    };
    return this.llamar(
      this.http.get<RespuestaDeOpciones>(`${this.base}/${seg(reporte)}/opciones/${seg(filtro)}`, {
        params: params({ desde: c.desde ?? '', hasta: c.hasta ?? '', q: c.q ?? '' }, extra),
      }),
    );
  }

  /** 200 con el archivo, o 202 con el id de la exportación en segundo plano. Sin `pagina` ni `tamano`. */
  exportar(
    reporte: string,
    filtros: Readonly<Record<string, string>>,
    formato: FormatoDeExportacion,
  ): Promise<ResultadoApi<ResultadoDeExportar>> {
    return this.llamar(
      this.http
        .get(`${this.base}/${seg(reporte)}`, {
          params: params(filtros, { formato }),
          observe: 'response',
          responseType: 'blob',
        })
        .pipe(
          catchError(errorLegible),
          switchMap((r) =>
            r.status === 202
              ? from((r.body ?? new Blob()).text()).pipe(
                  map((t): ResultadoDeExportar => {
                    const c = JSON.parse(t || '{}') as { exportacionId?: string; estado?: string };
                    return {
                      tipo: 'segundoPlano',
                      exportacionId: c.exportacionId ?? '',
                      estado: c.estado ?? 'pendiente',
                    };
                  }),
                )
              : from([
                  {
                    tipo: 'archivo' as const,
                    archivo: r.body ?? new Blob(),
                    nombre: nombreDeArchivo(r, `${reporte}.${formato}`),
                  } satisfies ResultadoDeExportar,
                ]),
          ),
        ),
    );
  }

  /** Las exportaciones del usuario, de la más reciente a la más antigua. */
  listarExportaciones(pagina = 1, tamano = 20): Promise<ResultadoApi<PaginaDeExportaciones>> {
    return this.llamar(
      this.http.get<PaginaDeExportaciones>(`${this.base}/exportaciones`, {
        params: new HttpParams().set('pagina', pagina).set('tamano', tamano),
      }),
    );
  }

  obtenerExportacion(id: string): Promise<ResultadoApi<Exportacion>> {
    return this.llamar(this.http.get<Exportacion>(`${this.base}/exportaciones/${seg(id)}`));
  }

  /** 409 `rep.exportacion.no_lista`, 410 `rep.exportacion.caducada`, 403 si ya no tiene el permiso. */
  descargarExportacion(id: string): Promise<ResultadoApi<{ archivo: Blob; nombre: string }>> {
    return this.llamar(
      this.http
        .get(`${this.base}/exportaciones/${seg(id)}/archivo`, {
          observe: 'response',
          responseType: 'blob',
        })
        .pipe(
          catchError(errorLegible),
          map((r) => ({
            archivo: r.body ?? new Blob(),
            nombre: nombreDeArchivo(r, `exportacion-${id}`),
          })),
        ),
    );
  }
}
