import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ENTORNO } from '@nucleo';
import { llamarApi, type ResultadoApi } from '@nucleo/comun/llamar-api';
import { MENSAJES_REP } from '@nucleo/reportes';
import type { EstadoDeExportacion, FormatoDeExportacion } from '@nucleo/reportes';

/** Una exportación de la lista del administrador (IT-892): solo metadatos, sin filtros guardados ni archivo. */
export interface ExportacionDeLaEmpresa {
  readonly id: string;
  readonly reporte: string;
  readonly titulo: string;
  readonly formato: FormatoDeExportacion;
  readonly estado: EstadoDeExportacion;
  readonly filas?: number | null;
  readonly solicitadoEn: string;
  readonly terminadoEn?: string | null;
  readonly venceEn?: string | null;
  readonly solicitoId: string;
  readonly sucursalId: string;
  readonly alcance: string;
}

export interface PaginaDeExportacionesDeLaEmpresa {
  readonly datos: readonly ExportacionDeLaEmpresa[];
  readonly pagina: number;
  readonly tamano: number;
  readonly total: number;
}

/** Los filtros de la pantalla; uno vacío es «Todos» y no viaja. Empresa y sucursales permitidas salen de la sesión. */
export interface FiltrosDeExportaciones {
  readonly desde: string;
  readonly hasta: string;
  readonly usuario: string;
  readonly sucursal: string;
  readonly estado: string;
  readonly reporte: string;
}

/** Cliente de `GET /rep/administracion/exportaciones` (IT-892). Solo lectura: no hay descarga desde aquí. */
@Injectable({ providedIn: 'root' })
export class ExportacionesDeLaEmpresaServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  listar(
    filtros: FiltrosDeExportaciones,
    pagina: number,
    tamano: number,
  ): Promise<ResultadoApi<PaginaDeExportacionesDeLaEmpresa>> {
    let params = new HttpParams().set('pagina', pagina).set('tamano', tamano);
    for (const [clave, valor] of Object.entries(filtros) as [string, string][])
      if (valor.trim() !== '') params = params.set(clave, valor.trim());
    return llamarApi(
      this.http.get<PaginaDeExportacionesDeLaEmpresa>(
        `${this.entorno.urlApi}/rep/administracion/exportaciones`,
        { params },
      ),
      MENSAJES_REP,
    );
  }
}
