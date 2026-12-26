import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { Resultado } from '../administracion/administracion.servicio';
import { ENTORNO } from '../configuracion/entorno';
import { errorDeDispositivos } from './dispositivos.servicio';
import type { CambiosDeDispositivo, Dispositivo } from './dispositivos.tipos';

/**
 * Editar una PC y anular su código (IT-851; enmienda de SPEC-SYN-001 §5, filas «Editar» y «Anular código»). Va
 * aparte de `DispositivosServicio` porque ese archivo entra al paquete inicial con la barra superior; este solo lo
 * usa Administración > PCs, en su ruta perezosa (Q-009, DEC-317). Nunca lanza: devuelve el valor o el error traducido.
 */
@Injectable({ providedIn: 'root' })
export class DispositivosEdicionServicio {
  private readonly http = inject(HttpClient);
  private readonly entorno = inject(ENTORNO);

  private get base(): string {
    return `${this.entorno.urlApi}/syn/dispositivos`;
  }

  private async llamar<T>(peticion: Promise<T>): Promise<Resultado<T>> {
    try {
      return { ok: true, valor: await peticion };
    } catch (e) {
      return { ok: false, error: errorDeDispositivos(e) };
    }
  }

  /** `PATCH /syn/dispositivos/{id}` con `version`: 409 si otra persona la cambió, 422 `nombre_repetido`. */
  editar(id: string, cambios: CambiosDeDispositivo): Promise<Resultado<Dispositivo>> {
    return this.llamar(firstValueFrom(this.http.patch<Dispositivo>(`${this.base}/${id}`, cambios)));
  }

  /** `DELETE /syn/dispositivos/{id}/codigo` → 204. Sin código vigente también responde 204. */
  anularCodigo(id: string): Promise<Resultado<null>> {
    return this.llamar(firstValueFrom(this.http.delete<null>(`${this.base}/${id}/codigo`)));
  }
}
