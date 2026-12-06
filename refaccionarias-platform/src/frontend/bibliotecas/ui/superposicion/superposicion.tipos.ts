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
  /**
   * Quien abre un panel o diálogo que escribe pasa aquí la relectura de su lista. Se llama en todo cierre (con o sin
   * resultado: cerrado con Esc, la escritura pudo quedar guardada) y otra vez cuando responde una escritura que el
   * diálogo dejó en vuelo (`operacionEnDialogo`). No se llama con `cerrarTodo` (fin de sesión). Puede llegar cuando la
   * pantalla ya no está: debe soportarlo.
   */
  releer?: () => void;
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

  private yaCerrada = false;

  constructor(
    private readonly ref: DialogRef<R, unknown>,
    /** Uso interno: la relectura de quien abrió, ya filtrada por el servicio. */
    readonly releer: () => void = () => undefined,
    /** Uso interno: falso después de un `cerrarTodo` (fin de sesión) posterior a la apertura. */
    readonly vigente: () => boolean = () => true,
  ) {
    this.cerrado = ref.closed;
    // Se suscribe antes que nadie: la relectura sale aunque quien abrió no mire el resultado.
    ref.closed.subscribe(() => {
      this.yaCerrada = true;
      this.releer();
    });
  }

  /** El panel o diálogo ya se cerró, por cualquier vía. */
  get cerrada(): boolean {
    return this.yaCerrada;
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
