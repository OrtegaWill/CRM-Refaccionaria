import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ENTORNO } from '@nucleo';
import { firstValueFrom } from 'rxjs';

/** Marca de la instalación (IT-489, DEC-257 y DEC-258): `GET /core/instalacion`, solo sesión, sin permiso. */
export interface MarcaDeInstalacion {
  readonly tipo: 'productiva' | 'demo';
  readonly catalogos: 'no_solicitados' | 'cargados' | 'pendientes';
}

@Injectable({ providedIn: 'root' })
export class InstalacionServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  /** `null` si la lectura falla o la respuesta no tiene la forma del contrato: el aviso no bloquea nada. */
  async consultar(): Promise<MarcaDeInstalacion | null> {
    try {
      const r = await firstValueFrom(
        this.http.get<Partial<MarcaDeInstalacion>>(`${this.entorno.urlApi}/core/instalacion`),
      );
      const tipo = r?.tipo === 'demo' || r?.tipo === 'productiva' ? r.tipo : null;
      const catalogos =
        r?.catalogos === 'pendientes' ||
        r?.catalogos === 'cargados' ||
        r?.catalogos === 'no_solicitados'
          ? r.catalogos
          : null;
      return tipo && catalogos ? { tipo, catalogos } : null;
    } catch {
      return null;
    }
  }
}
