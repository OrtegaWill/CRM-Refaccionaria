import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ActualizacionServicio, CapturaServicio, RECARGAR_PAGINA } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { boton, conSesion, configurar, escribir, limpiar } from '../../pruebas/aplicacion';
import { Cascaron } from './cascaron';

@Component({ template: '<label for="cap">Observaciones</label><input id="cap" />' })
class Captura {}

const FRAGMENTO = () =>
  Promise.reject(
    new TypeError('Failed to fetch dynamically imported module: https://x.test/chunk-ABC123.js'),
  );
const tick = (ms = 10) => new Promise((r) => setTimeout(r, ms));

async function montar(conCaptura: boolean) {
  const recargar = vi.fn();
  const ctl = configurar(
    [
      { path: '', component: Captura },
      { path: 'rota', loadComponent: FRAGMENTO },
      { path: 'defectuosa', loadComponent: () => Promise.reject(new Error('otra falla')) },
    ],
    {},
    [{ provide: RECARGAR_PAGINA, useValue: recargar }],
  );
  await conSesion(ctl);
  const f = TestBed.createComponent(Cascaron);
  f.detectChanges();
  const router = TestBed.inject(Router);
  await router.navigateByUrl('/');
  f.detectChanges();
  await f.whenStable();
  const el: HTMLElement = f.nativeElement;
  let hay = conCaptura;
  TestBed.inject(CapturaServicio).registrar(() => hay);
  if (conCaptura) escribir(el.querySelector('#cap'), 'a medias');
  const navegar = async (url: string) => {
    await router.navigateByUrl(url).catch(() => false);
    await tick();
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
  };
  const dialogo = () => document.querySelector('.ui-dialogo') as HTMLElement | null;
  return { f, el, ctl, router, recargar, navegar, dialogo, terminarCaptura: () => (hay = false) };
}
const aviso = (el: HTMLElement) => el.querySelector('[data-version-nueva]') as HTMLElement | null;

describe('Versión nueva con la aplicación abierta (IT-035, H4)', () => {
  afterEach(limpiar);

  it('H4: si un fragmento ya no existe, lo dice y ofrece recargar, sin recargar y sin tocar la captura', async () => {
    const { f, el, router, recargar, navegar } = await montar(true);
    expect(aviso(el)).toBeNull();
    await navegar('/rota');
    expect(aviso(el)?.textContent).toContain('versión nueva');
    expect(boton(aviso(el)!, 'Recargar')).not.toBeNull();
    await tick(60);
    // Sigue donde estaba, con lo capturado.
    expect(router.url).toBe('/');
    expect((el.querySelector('#cap') as HTMLInputElement).value).toBe('a medias');
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
    expect(recargar).not.toHaveBeenCalled();
    expect(f).toBeTruthy();
  });

  it('H4: sin conexión, el fragmento perdido no es versión nueva: lo dice de la conexión y reintenta al volver', async () => {
    const { f, el, router, navegar } = await montar(false);
    const enLinea = vi.spyOn(window.navigator, 'onLine', 'get').mockReturnValue(false);
    await navegar('/rota');
    expect(TestBed.inject(ActualizacionServicio).hayVersionNueva()).toBe(false);
    expect(aviso(el)).toBeNull();
    const sin = el.querySelector('[data-sin-conexion]') as HTMLElement;
    expect(sin.textContent).toContain('Sin conexión');
    expect(sin.textContent).toContain('vuelve a intentar');
    expect(sin.textContent).not.toContain('versión nueva');
    // Vuelve la red: reintenta la misma dirección; si ahora falla con red, sí es versión nueva.
    enLinea.mockReturnValue(true);
    window.dispatchEvent(new Event('online'));
    await tick(30);
    f.detectChanges();
    expect(el.querySelector('[data-sin-conexion]')).toBeNull();
    expect(TestBed.inject(ActualizacionServicio).hayVersionNueva()).toBe(true);
    expect(router.url).toBe('/');
    enLinea.mockRestore();
  });

  it('H4: otro error de navegación no anuncia una versión nueva', async () => {
    const { el, navegar } = await montar(false);
    await navegar('/defectuosa');
    expect(aviso(el)).toBeNull();
    expect(TestBed.inject(ActualizacionServicio).hayVersionNueva()).toBe(false);
  });

  it('H4: «Recargar» con una captura abierta pregunta primero; «Cancelar» la conserva y no recarga', async () => {
    const { f, el, navegar, recargar, dialogo } = await montar(true);
    await navegar('/rota');
    boton(aviso(el)!, 'Recargar')?.click();
    await tick(30);
    f.detectChanges();
    expect(dialogo()?.textContent).toContain('captura sin guardar');
    expect(recargar).not.toHaveBeenCalled();
    boton(dialogo()!, 'Cancelar')?.click();
    await tick(30);
    f.detectChanges();
    expect(recargar).not.toHaveBeenCalled();
    expect((el.querySelector('#cap') as HTMLInputElement).value).toBe('a medias');
    expect(aviso(el)).not.toBeNull();
  });

  it('H4: confirmada la pregunta, recarga una sola vez', async () => {
    const { f, el, navegar, recargar, dialogo } = await montar(true);
    await navegar('/rota');
    boton(aviso(el)!, 'Recargar')?.click();
    await tick(30);
    f.detectChanges();
    boton(dialogo()!, 'Recargar y descartar')?.click();
    await tick(30);
    f.detectChanges();
    expect(recargar).toHaveBeenCalledTimes(1);
  });

  it('H4: sin captura abierta, «Recargar» recarga sin preguntar', async () => {
    const { f, el, navegar, recargar, dialogo } = await montar(false);
    await navegar('/rota');
    boton(aviso(el)!, 'Recargar')?.click();
    await tick(30);
    f.detectChanges();
    expect(dialogo()).toBeNull();
    expect(recargar).toHaveBeenCalledTimes(1);
  });

  it('H4: el aviso pasa axe', async () => {
    const { el, navegar } = await montar(false);
    await navegar('/rota');
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
