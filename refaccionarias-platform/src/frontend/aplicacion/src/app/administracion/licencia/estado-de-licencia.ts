import { Injectable, inject, signal } from '@angular/core';
import {
  AdministracionServicio,
  AvisoDeLicencia,
  LicenciaDeSucursal,
} from '@nucleo/administracion';

/**
 * Los avisos vigentes de la licencia (IT-630): los comparten la franja del cascarón y la pantalla, para que instalar
 * un archivo actualice la franja sin pedir de nuevo. Una respuesta más vieja que lo último recibido se descarta.
 */
@Injectable({ providedIn: 'root' })
export class EstadoDeLicencia {
  private readonly api = inject(AdministracionServicio);
  private vuelta = 0;
  readonly avisos = signal<readonly AvisoDeLicencia[]>([]);

  /** Si la consulta falla no queda aviso y la operación no se estorba (D2). */
  async consultar(): Promise<void> {
    const vuelta = ++this.vuelta;
    const r = await this.api.obtenerLicencia();
    if (vuelta === this.vuelta && r.ok) this.avisos.set(r.valor.avisos);
  }

  /** Una licencia recién leída o instalada: es lo más nuevo que se sabe. */
  poner(licencia: LicenciaDeSucursal): void {
    this.vuelta++;
    this.avisos.set(licencia.avisos);
  }

  olvidar(): void {
    this.vuelta++;
    this.avisos.set([]);
  }
}
