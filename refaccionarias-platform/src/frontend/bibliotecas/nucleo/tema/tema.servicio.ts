import { DOCUMENT } from '@angular/common';
import { Injectable, inject, signal } from '@angular/core';

export type Tema = 'claro' | 'oscuro';

/** Clave en el navegador donde se guarda la preferencia (diseno-interfaz.md §3). */
export const CLAVE_TEMA = 'plataforma.tema';

const CLASES: Record<Tema, string> = { claro: 'theme-light', oscuro: 'theme-dark' };

/**
 * Tema claro u oscuro por clase en el elemento raíz. La preferencia se guarda en el navegador;
 * sin preferencia guardada se usa la del sistema operativo.
 */
@Injectable({ providedIn: 'root' })
export class TemaServicio {
  private readonly documento = inject(DOCUMENT);
  private readonly _tema = signal<Tema>(this.inicial());

  readonly tema = this._tema.asReadonly();

  constructor() {
    this.aplicar(this._tema());
  }

  establecer(tema: Tema): void {
    this._tema.set(tema);
    this.aplicar(tema);
    try {
      this.almacen()?.setItem(CLAVE_TEMA, tema);
    } catch {
      // Sin almacenamiento (modo privado o bloqueado): el tema sigue aplicado en esta sesión.
    }
  }

  alternar(): void {
    this.establecer(this._tema() === 'claro' ? 'oscuro' : 'claro');
  }

  private inicial(): Tema {
    try {
      const guardado = this.almacen()?.getItem(CLAVE_TEMA);
      if (guardado === 'claro' || guardado === 'oscuro') {
        return guardado;
      }
    } catch {
      // Se ignora y se usa la preferencia del sistema.
    }
    const vista = this.documento.defaultView;
    return vista?.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'oscuro' : 'claro';
  }

  private almacen(): Storage | null {
    return this.documento.defaultView?.localStorage ?? null;
  }

  private aplicar(tema: Tema): void {
    const lista = this.documento.documentElement.classList;
    lista.remove(CLASES.claro, CLASES.oscuro);
    lista.add(CLASES[tema]);
  }
}
