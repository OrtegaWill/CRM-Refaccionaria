import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Routes, provideRouter } from '@angular/router';
import { ENTORNO, Entorno, SesionServicio, interceptorSesion } from '@nucleo';
import { SuperposicionServicio } from '@ui';

/**
 * Auxiliares de las pruebas de la aplicación (no entran en la compilación: tsconfig.app.json
 * excluye esta carpeta). Montan la misma configuración que app.config.ts, con el servidor
 * simulado por HttpTestingController.
 */
export const API = '/api/v1';
export const TERMINAL_DE_PRUEBA = 'token-de-prueba-de-terminal-0000000000';

export function configurar(rutas: Routes = [], entorno: Partial<Entorno> = {}) {
  TestBed.configureTestingModule({
    providers: [
      provideRouter(rutas),
      {
        provide: ENTORNO,
        useValue: {
          urlApi: API,
          tokenTerminal: TERMINAL_DE_PRUEBA,
          minutosInactividad: 15,
          ...entorno,
        },
      },
      provideHttpClient(withInterceptors([interceptorSesion])),
      provideHttpClientTesting(),
    ],
  });
  return TestBed.inject(HttpTestingController);
}

export function tokensDePrueba(n: number) {
  return {
    tipoToken: 'Bearer',
    tokenAcceso: `acceso-${n}`,
    accesoVenceEn: new Date(Date.now() + 15 * 60_000).toISOString(),
    tokenRenovacion: `renovacion-${n}`,
    renovacionVenceEn: new Date(Date.now() + 12 * 3_600_000).toISOString(),
  };
}

export function respuestaDeInicio(n = 1) {
  return {
    sesionId: 's1',
    usuarioId: 'u1',
    sucursalId: 'suc1',
    debeCambiarContrasena: false,
    tokens: tokensDePrueba(n),
  };
}

/** Abre una sesión como `ana`, con el servidor simulado. */
export async function conSesion(ctl: HttpTestingController): Promise<void> {
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
}

/** Limpieza común: cierra paneles y diálogos, y la sesión. */
export function limpiar(): void {
  TestBed.inject(SuperposicionServicio).cerrarTodo();
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  document.querySelector('.cdk-overlay-container')?.removeAttribute('inert');
}
