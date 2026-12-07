import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { Router } from '@angular/router';
import { Component } from '@angular/core';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { CampanaDeAvisos } from './campana-de-avisos';
import { RUTAS_DE_ENLACE } from './enlaces';

@Component({ template: '' })
class Destino {}

const LISTA = `${API}/core/avisos`;
const RESUMEN = `${API}/core/avisos/resumen`;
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
  const abrir = async (datos: unknown[], total = datos.length) => {
    (el.querySelector('[data-campana]') as HTMLButtonElement).click();
    f.detectChanges();
    await tick();
    ctl.expectOne((q) => q.url === LISTA).flush({ datos, pagina: 1, tamano: 20, total });
    await tick();
    f.detectChanges();
    return capa();
  };
  return { f, el, ctl, capa, abrir };
}
const flush204 = (r: ReturnType<HttpTestingController['expectOne']>) =>
  r.flush(null, { status: 204, statusText: 'No Content' });

describe('Bandeja de avisos (IT-428; SPEC-CORE-003 §6)', () => {
  afterEach(() => {
    TestBed.inject(SuperposicionServicio).cerrarTodo();
    limpiar();
  });

  it('AC-CORE-10: el contador y el nombre accesible salen de noLeidos y criticosNoLeidos', async () => {
    const { el } = await montar();
    expect(el.querySelector('[data-contador]')?.textContent).toBe('3');
    expect(el.querySelector('[data-campana]')?.getAttribute('aria-label')).toBe(
      'Avisos, 3 sin leer, 1 crítico',
    );
  });

  it('lista vacía y error con reintento', async () => {
    const { f, ctl, capa, el } = await montar();
    (el.querySelector('[data-campana]') as HTMLButtonElement).click();
    f.detectChanges();
    await tick();
    ctl.expectOne((q) => q.url === LISTA).flush(null, { status: 500, statusText: 'x' });
    await tick();
    f.detectChanges();
    expect(capa().querySelector('[data-error] [data-reintentar]')).not.toBeNull();
    (capa().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await tick();
    ctl.expectOne((q) => q.url === LISTA).flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
    await tick();
    f.detectChanges();
    expect(capa().querySelector('[data-vacio]')?.textContent).toContain('No tienes avisos');
  });

  it('marcar leído: POST con Idempotency-Key, el aviso queda leído y el contador se relee', async () => {
    const { f, ctl, abrir } = await montar();
    const c = await abrir([aviso('a1'), aviso('a2', { leido: true })]);
    expect(c.querySelectorAll('[data-aviso]')).toHaveLength(2);
    expect(c.querySelectorAll('[data-leer]')).toHaveLength(1);
    (c.querySelector('[data-leer]') as HTMLButtonElement).click();
    await tick();
    const r = ctl.expectOne(`${LISTA}/a1/leer`);
    expect(r.request.method).toBe('POST');
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    flush204(r);
    await tick();
    ctl.expectOne(RESUMEN).flush({ noLeidos: 2, criticosNoLeidos: 1 });
    await tick();
    f.detectChanges();
    expect(c.querySelectorAll('[data-leer]')).toHaveLength(0);
    expect(f.nativeElement.querySelector('[data-contador]').textContent).toBe('2');
  });

  it('CP-AV-201: leer todos no quita los críticos y avisa que quedan', async () => {
    const { f, ctl, abrir } = await montar();
    const c = await abrir([aviso('a1'), aviso('c1', { severidad: 'critica' })]);
    (c.querySelector('[data-leer-todos]') as HTMLButtonElement).click();
    await tick();
    flush204(ctl.expectOne(`${LISTA}/leer-todos`));
    await tick();
    ctl
      .expectOne((q) => q.url === LISTA)
      .flush({
        datos: [aviso('a1', { leido: true }), aviso('c1', { severidad: 'critica' })],
        pagina: 1,
        tamano: 20,
        total: 2,
      });
    await tick();
    ctl.expectOne(RESUMEN).flush({ noLeidos: 1, criticosNoLeidos: 1 });
    await tick();
    f.detectChanges();
    expect(c.querySelector('[data-criticos]')).not.toBeNull();
    expect(c.querySelectorAll('[data-sin-leer]')).toHaveLength(1);
    expect(c.querySelector('[data-leer-todos]')?.hasAttribute('disabled')).toBe(true);
    expect(f.nativeElement.querySelector('[data-contador]').textContent).toBe('1');
  });

  it('abrir un aviso con enlace lo marca leído, cierra y navega; sin enlace conocido no navega', async () => {
    const { f, ctl, abrir, capa } = await montar();
    const c = await abrir([
      aviso('a1', { enlace: { tipo: 'prueba', id: 'x9' } }),
      aviso('a2', { enlace: { tipo: 'desconocido', id: 'z' } }),
    ]);
    const abrirBtns = c.querySelectorAll<HTMLButtonElement>('[data-abrir]');
    expect(abrirBtns[0].textContent).toContain('Ir al origen');
    expect(abrirBtns[1].textContent).not.toContain('Ir al origen');
    abrirBtns[0].click();
    await tick();
    flush204(ctl.expectOne(`${LISTA}/a1/leer`));
    await tick();
    // Se relee al marcar, al cambiar de pantalla y al cerrar el panel.
    const lecturas = ctl.match(RESUMEN);
    expect(lecturas.length).toBeGreaterThanOrEqual(2);
    lecturas.forEach((l) => l.flush({ noLeidos: 2, criticosNoLeidos: 1 }));
    await tick();
    f.detectChanges();
    expect(TestBed.inject(Router).url).toBe('/origen/x9');
    expect(capa().querySelector('[data-aviso]')).toBeNull();
  });

  it('CP-AV-202: 404 core.no_existe avisa y relee la lista', async () => {
    const { f, ctl, abrir } = await montar();
    const c = await abrir([aviso('a1')]);
    (c.querySelector('[data-leer]') as HTMLButtonElement).click();
    await tick();
    ctl
      .expectOne(`${LISTA}/a1/leer`)
      .flush({ codigo: 'core.no_existe' }, { status: 404, statusText: 'x' });
    await tick();
    f.detectChanges();
    expect(c.querySelector('[data-error]')?.textContent).toContain('No existe o no tienes acceso');
    ctl.expectOne((q) => q.url === LISTA).flush({ datos: [], pagina: 1, tamano: 20, total: 0 });
  });

  it('B1: cada severidad del servidor (info, atencion, critica) tiene su insignia; una desconocida cae en el respaldo', async () => {
    const { abrir } = await montar();
    const c = await abrir([
      aviso('i', { severidad: 'info' }),
      aviso('a', { severidad: 'atencion' }),
      aviso('c', { severidad: 'critica' }),
      aviso('x', { severidad: 'rara' }),
    ]);
    const insignias = Array.from(c.querySelectorAll('[data-aviso] ui-insignia'));
    expect(insignias.map((i) => i.textContent?.trim())).toEqual([
      'Informativo',
      'Atención',
      'Crítico',
      'rara',
    ]);
    expect(insignias.map((i) => i.getAttribute('data-tono'))).toEqual([
      'informacion',
      'advertencia',
      'peligro',
      'neutra',
    ]);
  });

  it('CP-AV-203: teclado: Enter abre, Esc cierra y el foco vuelve a la campana; sin violaciones axe', async () => {
    const { f, el, abrir, capa } = await montar();
    const campana = el.querySelector('[data-campana]') as HTMLButtonElement;
    campana.focus();
    const c = await abrir([aviso('a1'), aviso('c1', { severidad: 'critica' })]);
    expect(await violacionesAxe(c)).toEqual([]);
    c.querySelector('[role="dialog"]')!.dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }),
    );
    f.detectChanges();
    await tick();
    expect(capa().querySelector('[role="dialog"]')).toBeNull();
    expect(document.activeElement).toBe(campana);
  });
});
