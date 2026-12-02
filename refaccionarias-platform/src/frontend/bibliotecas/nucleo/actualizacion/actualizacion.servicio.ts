import { DOCUMENT } from '@angular/common';
import { ErrorHandler, Injectable, InjectionToken, inject, signal } from '@angular/core';
import { NavigationError, Router } from '@angular/router';

/** Los textos con que los navegadores dicen que un fragmento (`chunk-*.js`) ya no está en el servidor. */
const FRAGMENTO_PERDIDO = [
  /dynamically imported module/i, // Chrome y Edge («Failed to fetch…») y Firefox («error loading…»)
  /importing a module script failed/i, // Safari
  /loading chunk [^ ]+ failed/i, // empaquetadores con otro cargador
  /failed to load module script/i, // el servidor respondió con la página de inicio en lugar del fragmento
];

/**
 * `true` si el error es de un fragmento de la aplicación que ya no existe: casi siempre porque se publicó una versión
 * nueva mientras esta pestaña seguía abierta con los nombres de la anterior (IT-035, H4).
 */
export function esFalloDeFragmento(error: unknown): boolean {
  if (!(error instanceof Error)) return false;
  return FRAGMENTO_PERDIDO.some((patron) => patron.test(error.message));
}

/** Recarga la pagina. Se sustituye en las pruebas: ninguna prueba recarga el navegador. */
export const RECARGAR_PAGINA = new InjectionToken<() => void>('RECARGAR_PAGINA', {
  providedIn: 'root',
  factory: () => {
    const ventana = inject(DOCUMENT).defaultView;
    return () => ventana?.location.reload();
  },
});

/**
 * Sabe si hay una versión nueva de la aplicación (IT-035, H4). Lo averigua cuando un fragmento ya no existe: una pantalla
 * que no abre, o un diálogo que no carga. Solo lo dice. **Nunca recarga por sí mismo**: quien lo muestra pregunta antes si
 * hay una captura abierta, y recarga solo cuando la persona lo pide. Lo capturado y el diario de cobros no se tocan.
 */
@Injectable({ providedIn: 'root' })
export class ActualizacionServicio {
  private readonly recargarPagina = inject(RECARGAR_PAGINA);
  private readonly router = inject(Router);
  private readonly ventana = inject(DOCUMENT).defaultView;
  private readonly _hayVersionNueva = signal(false);
  readonly hayVersionNueva = this._hayVersionNueva.asReadonly();
  private readonly _sinConexion = signal(false);
  /** Un fragmento no cargó porque no hay red: no es una versión nueva; se reintenta al volver la conexión. */
  readonly sinConexion = this._sinConexion.asReadonly();
  private direccionPendiente: string | null = null;

  constructor() {
    // Una pantalla que no abre por un fragmento perdido llega aquí como error de navegación.
    this.router.events.subscribe((e) => {
      if (!(e instanceof NavigationError) || !esFalloDeFragmento(e.error)) return;
      if (this.sinRed()) {
        this.direccionPendiente = e.url;
        this._sinConexion.set(true);
      } else this.detectar(e.error);
    });
    this.ventana?.addEventListener('online', () => {
      const url = this.direccionPendiente;
      this.direccionPendiente = null;
      this._sinConexion.set(false);
      if (url) void this.router.navigateByUrl(url).catch(() => false);
    });
  }

  private sinRed(): boolean {
    return this.ventana?.navigator.onLine === false;
  }

  /** Anota que hay versión nueva si el error es de un fragmento perdido. Devuelve si lo era. */
  detectar(error: unknown): boolean {
    if (!esFalloDeFragmento(error)) return false;
    // Sin red, el fragmento no llegó por la red, no porque se publicara una versión nueva.
    if (this.sinRed()) return true;
    this._hayVersionNueva.set(true);
    return true;
  }

  /** Recarga la página. Solo se llama porque la persona lo pidió. */
  recargar(): void {
    this.recargarPagina();
  }
}

/** El manejador global de errores de la aplicación: además de registrar el error, detecta el fragmento perdido. */
@Injectable()
export class ManejadorDeErrores extends ErrorHandler {
  private readonly actualizacion = inject(ActualizacionServicio);

  override handleError(error: unknown): void {
    this.actualizacion.detectar(error);
    super.handleError(error);
  }
}
