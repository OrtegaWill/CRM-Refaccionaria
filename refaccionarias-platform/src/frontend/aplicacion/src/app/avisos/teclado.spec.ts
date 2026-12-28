import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { HttpTestingController } from '@angular/common/http/testing';
import { Router } from '@angular/router';
import { vi } from 'vitest';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { CampanaDeAvisos } from './campana-de-avisos';
import { RUTAS_DE_ENLACE } from './enlaces';

/**
 * Teclado completo en la campana y la bandeja de avisos (IT-950; SPEC-CORE-003 §6.2, NFR-USA-01, diseno-interfaz.md §7 y
 * §9). Patrón de `credito/teclado.spec.ts`. Equivalencia, no verificación directa: jsdom no simula Tab ni Enter sobre un
 * botón; «se activa con Enter» queda garantizado por ser un BUTTON nativo (el clic es lo que Enter dispara) y el orden de
 * Tab se verifica como orden del DOM. Datos ficticios; sin cambios de producto.
 */
@Component({ template: '' })
class Destino {}

const LISTA = `${API}/core/avisos`;
const RESUMEN = `${API}/core/avisos/resumen`;
const FOCALIZABLES =
  'button:not([disabled]), input:not([disabled]):not([type="hidden"]), [role="combobox"], [tabindex]:not([tabindex="-1"])';
const tick = () => new Promise((r) => setTimeout(r));

const aviso = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  tipo: 'prueba.tipo',
  titulo: `Titulo ${id}`,
  mensaje: `Mensaje ${id}`,
  severidad: 'info',
  creadoEn: '2026-12-01T10:00:00Z',
  leido: false,
  enlace: null,
  ...extra,
});
const flush204 = (r: ReturnType<HttpTestingController['expectOne']>) =>
  r.flush(null, { status: 204, statusText: 'No Content' });
const esc = (raiz: HTMLElement) =>
  raiz.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );

async function montar() {
  const ctl = configurar(
    [{ path: 'origen/:id', component: Destino }],
    { banderas: { core002: true } },
    [{ provide: RUTAS_DE_ENLACE, useValue: { prueba: (id: string) => `/origen/${id}` } }],
  );
  await conSesion(ctl, []);
  const f = TestBed.createComponent(CampanaDeAvisos);
  f.detectChanges();
  await tick();
  ctl.expectOne(RESUMEN).flush({ noLeidos: 3, criticosNoLeidos: 1 });
  await tick();
  f.detectChanges();
  const el: HTMLElement = f.nativeElement;
  const capa = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const campana = el.querySelector('[data-campana]') as HTMLButtonElement;
  /** Enfoca la campana y la activa (lo que hace Enter sobre un botón nativo). */
  const abrir = async (datos: unknown[], total = datos.length) => {
    campana.focus();
    campana.click();
    f.detectChanges();
    await tick();
    ctl.expectOne((q) => q.url === LISTA).flush({ datos, pagina: 1, tamano: 20, total });
    await tick();
    f.detectChanges();
    return capa();
  };
  return { f, el, ctl, capa, abrir, campana };
}

describe('Teclado en la campana y la bandeja de avisos (IT-950; NFR-USA-01)', () => {
  afterEach(() => {
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    limpiar();
  });

  it('NFR-USA-01: la campana es un botón nativo con nombre accesible y sin tabindex positivo', async () => {
    const { el, campana } = await montar();
    expect(campana.tagName).toBe('BUTTON');
    expect(campana.type).toBe('button');
    expect(campana.getAttribute('aria-label')).toBe('Avisos, 3 sin leer, 1 crítico');
    expect(campana.getAttribute('aria-haspopup')).toBe('dialog');
    expect(el.querySelectorAll('[tabindex]')).toHaveLength(0);
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('NFR-USA-01: la bandeja deja «Marcar todos» primero, cada aviso con abrir y luego marcar, «Ver más» al final; axe limpio', async () => {
    const { abrir } = await montar();
    const c = await abrir([aviso('a1'), aviso('a2', { leido: true }), aviso('a3')], 40);
    const panel = c.querySelector('.ui-panel-lateral') as HTMLElement;
    expect(panel).not.toBeNull();
    expect(
      Array.from(panel.querySelectorAll('[tabindex]')).filter(
        (e) => Number(e.getAttribute('tabindex')) > 0,
      ),
    ).toEqual([]);
    const bandeja = panel.querySelector('.bandeja') as HTMLElement;
    const orden = Array.from(bandeja.querySelectorAll<HTMLElement>(FOCALIZABLES));
    orden.forEach((b) => expect(b.tagName).toBe('BUTTON'));
    const marca = (e: HTMLElement) =>
      e.hasAttribute('data-leer-todos')
        ? 'todos'
        : e.hasAttribute('data-abrir')
          ? 'abrir'
          : e.hasAttribute('data-leer')
            ? 'leer'
            : e.hasAttribute('data-mas')
              ? 'mas'
              : 'otro';
    const secuencia = orden.map(marca).filter((m) => m !== 'otro');
    // a1: abrir, leer; a2 (leído): abrir; a3: abrir, leer.
    expect(secuencia).toEqual(['todos', 'abrir', 'leer', 'abrir', 'abrir', 'leer', 'mas']);
    expect(await violacionesAxe(panel)).toEqual([]);
  });

  it('NFR-USA-01: «Marcar leído» con Enter (botón nativo) escribe con Idempotency-Key y quita el botón', async () => {
    const { f, ctl, abrir } = await montar();
    const c = await abrir([aviso('a1'), aviso('a2')]);
    const leer = c.querySelector('[data-leer]') as HTMLButtonElement;
    expect(leer.tagName).toBe('BUTTON');
    leer.focus();
    leer.click();
    await tick();
    const r = ctl.expectOne(`${LISTA}/a1/leer`);
    expect(r.request.method).toBe('POST');
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    flush204(r);
    await tick();
    ctl.expectOne(RESUMEN).flush({ noLeidos: 2, criticosNoLeidos: 1 });
    await tick();
    f.detectChanges();
    expect(c.querySelectorAll('[data-leer]')).toHaveLength(1);
    expect(c.querySelector('[data-aviso]')?.hasAttribute('data-leido')).toBe(true);
  });

  it('NFR-USA-01: abrir un aviso con Enter lo marca leído y navega a su origen', async () => {
    const { f, ctl, abrir, capa } = await montar();
    const c = await abrir([aviso('a1', { enlace: { tipo: 'prueba', id: 'x9' } })]);
    const abre = c.querySelector('[data-abrir]') as HTMLButtonElement;
    expect(abre.tagName).toBe('BUTTON');
    abre.focus();
    abre.click();
    await tick();
    flush204(ctl.expectOne(`${LISTA}/a1/leer`));
    await tick();
    ctl.match(RESUMEN).forEach((l) => l.flush({ noLeidos: 2, criticosNoLeidos: 1 }));
    await tick();
    f.detectChanges();
    expect(TestBed.inject(Router).url).toBe('/origen/x9');
    expect(capa().querySelector('[data-aviso]')).toBeNull();
  });

  it('NFR-USA-01: Esc cierra la bandeja y devuelve el foco a la campana', async () => {
    const { f, abrir, capa, campana } = await montar();
    const c = await abrir([aviso('a1')]);
    expect(document.activeElement).not.toBe(campana);
    esc(c.querySelector('[role="dialog"]') as HTMLElement);
    f.detectChanges();
    await vi.waitFor(() => {
      expect(capa().querySelector('[role="dialog"]')).toBeNull();
      expect(document.activeElement).toBe(campana);
    });
  });
});
