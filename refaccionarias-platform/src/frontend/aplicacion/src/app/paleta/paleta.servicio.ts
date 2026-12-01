import { Injectable, inject } from '@angular/core';
import { ComandosServicio } from '@nucleo';
import { SuperposicionServicio } from '@ui';
import { PaletaComandos } from './paleta-comandos';

/** Abre la paleta de comandos (Ctrl K). Una sola a la vez. */
@Injectable({ providedIn: 'root' })
export class PaletaServicio {
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly comandos = inject(ComandosServicio);
  private abierta = false;

  abrir(): void {
    if (this.abierta) return;
    this.abierta = true;
    const ref = this.superposicion.abrirDialogo<string>(PaletaComandos, {
      titulo: 'Paleta de comandos',
      cerrarConFondo: true,
    });
    // El comando corre cuando el diálogo ya cerró y devolvió el foco: así lo que haga manda.
    ref.cerrado.subscribe((id) => {
      this.abierta = false;
      if (id) this.comandos.ejecutar(id);
    });
  }
}
