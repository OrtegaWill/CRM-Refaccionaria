import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ResultadoApi, llamarApi } from '@nucleo/comun/llamar-api';
import { ENTORNO } from '@nucleo/configuracion/entorno';
import type { Expediente, FiltroDeTablero, Tablero } from './tablero.tipos';

export const TAMANO_DE_EXPEDIENTE = 20;

/** Tablero del taller y expediente de la unidad (SPEC-TAL-001 §6.1 punto 4). Solo lectura. */
@Injectable({ providedIn: 'root' })
export class TableroServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  tablero(f: FiltroDeTablero): Promise<ResultadoApi<Tablero>> {
    return llamarApi(
      this.http.get<Tablero>(`${this.entorno.urlApi}/tal/tablero`, {
        params: {
          ...(f.tecnicoId ? { tecnicoId: f.tecnicoId } : {}),
          ...(f.bahiaId ? { bahiaId: f.bahiaId } : {}),
          ...(f.soloRetrasadas ? { soloRetrasadas: true } : {}),
        },
      }),
      {},
    );
  }

  expediente(unidadId: string, pagina: number): Promise<ResultadoApi<Expediente>> {
    return llamarApi(
      this.http.get<Expediente>(
        `${this.entorno.urlApi}/tal/unidades/${encodeURIComponent(unidadId)}/expediente`,
        { params: { pagina, tamano: TAMANO_DE_EXPEDIENTE } },
      ),
      {},
    );
  }
}
