import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApplicationRef, isSignal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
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

/** Un permiso por módulo: con ellos el riel muestra todas las secciones (solo datos de prueba). */
export const PERMISOS_DE_TODOS_LOS_MODULOS = [
  'ven.venta.crear',
  'pos.caja.abrir',
  'inv.existencia.consultar',
  'tal.orden.crear',
  'cat.parte.consultar',
  'ter.cliente.consultar',
  'core.usuario.administrar',
].map((permiso) => ({ permiso, limite: null }));

/** Responde la consulta de permisos que sigue a todo inicio de sesión. */
export function responderPermisos(
  ctl: HttpTestingController,
  permisos: readonly { permiso: string; limite: unknown }[] = PERMISOS_DE_TODOS_LOS_MODULOS,
): void {
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos });
}

/** Abre una sesión como `ana`, con el servidor simulado, y responde sus permisos. */
export async function conSesion(
  ctl: HttpTestingController,
  permisos: readonly { permiso: string; limite: unknown }[] = PERMISOS_DE_TODOS_LOS_MODULOS,
): Promise<void> {
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  responderPermisos(ctl, permisos);
  await Promise.resolve();
}

/** Limpieza común: cierra paneles y diálogos, y la sesión. */
export function limpiar(): void {
  TestBed.inject(SuperposicionServicio).cerrarTodo();
  TestBed.inject(SesionServicio).cerrarLocal('usuario');
  document.querySelector('.cdk-overlay-container')?.removeAttribute('inert');
}

// ---- Pantallas de administración (IT-016) ----

/** Los tres permisos de administración de CORE (solo datos de prueba). */
export const PERMISOS_DE_ADMINISTRACION = [
  'core.usuario.administrar',
  'core.rol.administrar',
  'core.sucursal.administrar',
].map((permiso) => ({ permiso, limite: null }));

const esperar = () => new Promise<void>((r) => setTimeout(r));

/** Deja correr las promesas y los cambios pendientes de un componente y de los diálogos que abrió. */
export async function asentar(f: ComponentFixture<unknown>): Promise<void> {
  for (let i = 0; i < 3; i++) {
    f.detectChanges();
    await f.whenStable();
    await esperar();
    TestBed.inject(ApplicationRef).tick();
  }
  f.detectChanges();
}

/** jsdom no mide: se le dice al CDK que la lista visible mide 560 px (la tabla pinta sus filas). */
export function simularMedidasDeTabla(): () => void {
  const alto = Object.getOwnPropertyDescriptor(Element.prototype, 'clientHeight');
  const ancho = Object.getOwnPropertyDescriptor(HTMLElement.prototype, 'offsetWidth');
  Object.defineProperty(Element.prototype, 'clientHeight', {
    configurable: true,
    get(this: Element) {
      return this.tagName === 'CDK-VIRTUAL-SCROLL-VIEWPORT' ? 560 : 0;
    },
  });
  Object.defineProperty(HTMLElement.prototype, 'offsetWidth', { configurable: true, get: () => 1 });
  return () => {
    if (alto) Object.defineProperty(Element.prototype, 'clientHeight', alto);
    if (ancho) Object.defineProperty(HTMLElement.prototype, 'offsetWidth', ancho);
    else delete (HTMLElement.prototype as unknown as Record<string, unknown>)['offsetWidth'];
  };
}

/** Escribe en un campo como lo haría una persona. */
export function escribir(campo: Element | null, texto: string): void {
  const el = campo as HTMLInputElement;
  el.value = texto;
  el.dispatchEvent(new Event('input', { bubbles: true }));
}

/** El botón (o enlace) cuyo texto visible o nombre accesible contiene `texto`, dentro de `raiz`. */
export function boton(raiz: ParentNode, texto: string): HTMLButtonElement | null {
  return (
    Array.from(raiz.querySelectorAll<HTMLButtonElement>('button')).find(
      (b) =>
        (b.textContent ?? '').replace(/\s+/g, ' ').includes(texto) ||
        (b.getAttribute('aria-label') ?? '').includes(texto),
    ) ?? null
  );
}

/** Las superposiciones abiertas (paneles y diálogos). */
export const capa = (): HTMLElement =>
  document.querySelector('.cdk-overlay-container') as HTMLElement;

/** Un campo de la superposición por el texto de su etiqueta. */
export function campoPorEtiqueta(raiz: ParentNode, etiqueta: string): HTMLInputElement | null {
  const l = Array.from(raiz.querySelectorAll('label')).find((x) =>
    (x.textContent ?? '').trim().startsWith(etiqueta),
  );
  const id = l?.getAttribute('for');
  return id ? ((raiz as Document | HTMLElement).querySelector(`#${id}`) as HTMLInputElement) : null;
}

/** ¿Aparece `texto` en el valor de alguna propiedad (señal o no) del objeto? Sirve para probar que nada lo guarda. */
export function contieneTexto(objeto: object, texto: string): boolean {
  const vistos = new Set<unknown>();
  const visitar = (v: unknown, nivel: number): boolean => {
    if (v === null || v === undefined || nivel > 6) return false;
    if (typeof v === 'string') return v.includes(texto);
    if (isSignal(v)) return visitar(v(), nivel + 1);
    if (typeof v !== 'object' || vistos.has(v)) return false;
    vistos.add(v);
    if (v instanceof Map) return [...v.values()].some((x) => visitar(x, nivel + 1));
    if (v instanceof Node || v instanceof Event) return false;
    return Object.values(v as Record<string, unknown>).some((x) => visitar(x, nivel + 1));
  };
  return visitar(objeto, 0);
}

/** La instancia del componente que está en un elemento (herramienta de depuración de Angular, solo en pruebas). */
export function componenteDe<T = Record<string, unknown>>(elemento: Element): T {
  const ng = (globalThis as unknown as { ng: { getComponent(e: Element): unknown } }).ng;
  return ng.getComponent(elemento) as T;
}
