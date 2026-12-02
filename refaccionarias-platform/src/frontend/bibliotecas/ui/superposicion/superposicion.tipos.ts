import { DialogRef } from '@angular/cdk/dialog';
import { ComponentType } from '@angular/cdk/overlay';
import { InjectionToken, TemplateRef } from '@angular/core';
import { Observable } from 'rxjs';

/** Anchos de panel y de diálogo, ambos a partir de `--panel-width`. */
export type AnchoSuperposicion = 'normal' | 'amplio';

/** Datos que el panel o el diálogo le pasa al componente que muestra. */
export const DATOS_SUPERPOSICION = new InjectionToken<unknown>('DATOS_SUPERPOSICION');

export interface OpcionesSuperposicion<D = unknown> {
  /** Título visible; es el nombre accesible del panel o diálogo (`aria-labelledby`). */
  titulo: string;
  /** Lo que recibe el contenido: por `DATOS_SUPERPOSICION` o como `$implicit` de la plantilla. */
  datos?: D;
  ancho?: AnchoSuperposicion;
  /** Cierra al hacer clic en el fondo. Por omisión: sí en el panel, no en el diálogo. */
  cerrarConFondo?: boolean;
  /** Solo diálogo: `alertdialog` para confirmar algo irreversible. */
  rol?: 'dialog' | 'alertdialog';
}

/** Contexto de una plantilla mostrada en un panel o diálogo. */
export interface ContextoSuperposicion<D = unknown, R = unknown> {
  $implicit: D;
  ref: RefSuperposicion<R>;
}

/**
 * Referencia a un panel o diálogo abierto. El contenido puede inyectarla para cerrarse con un
 * resultado; quien lo abrió se suscribe a `cerrado`.
 */
export class RefSuperposicion<R = unknown> {
  /** Emite una vez, al cerrar, con el resultado (o `undefined` si se cerró con Esc, fondo o la X). */
  readonly cerrado: Observable<R | undefined>;

  constructor(private readonly ref: DialogRef<R, unknown>) {
    this.cerrado = ref.closed;
  }

  /**
   * Quien tiene algo capturado sin guardar fija aquí una pregunta: devuelve `true` para dejar cerrar. Solo la consultan
   * los cierres de quien descarta (Esc, la X, el fondo y «Cancelar» vía `intentarCerrar`); `cerrar` con un resultado, que
   * es un cierre porque se terminó, no la consulta.
   */
  guardia: (() => boolean | Promise<boolean>) | null = null;

  cerrar(resultado?: R): void {
    this.ref.close(resultado);
  }

  /** Cierra como descartando: si hay guardia y no deja cerrar, no hace nada. */
  async intentarCerrar(resultado?: R): Promise<void> {
    if (this.guardia && !(await this.guardia())) return;
    this.ref.close(resultado);
  }
}

/** Uso interno: lo que el servicio le entrega al contenedor visual. */
export interface ConfigInterna {
  tipo: 'panel' | 'dialogo';
  titulo: string;
  idTitulo: string;
  contenido: ComponentType<unknown> | TemplateRef<ContextoSuperposicion>;
  datos: unknown;
  ref: RefSuperposicion;
}

export const CONFIG_SUPERPOSICION = new InjectionToken<ConfigInterna>('CONFIG_SUPERPOSICION');
