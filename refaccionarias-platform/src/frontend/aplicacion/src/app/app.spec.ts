import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { MARGEN_RENOVACION_MS, SesionServicio } from '@nucleo';
import { API, conSesion, configurar, limpiar, tokensDePrueba } from '../pruebas/aplicacion';
import { App } from './app';

const tick = () => new Promise((r) => setTimeout(r));

describe('App (IT-012)', () => {
  afterEach(limpiar);

  function montar() {
    const ctl = configurar();
    const f = TestBed.createComponent(App);
    f.detectChanges();
    ctl.expectOne(`${API}/core/salud`); // la conexión empieza sola
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('sin sesión muestra el inicio de sesión y no el cascarón', () => {
    const { el } = montar();
    expect(el.querySelector('app-inicio-sesion')).not.toBeNull();
    expect(el.querySelector('app-cascaron')).toBeNull();
  });

  it('con sesión muestra el cascarón, con una sola región de notificaciones en toda la aplicación', async () => {
    const { f, ctl, el } = montar();
    await conSesion(ctl);
    f.detectChanges();
    // El cascarón se carga con @defer: se espera a que llegue (IT-016, bundle).
    await f.whenStable();
    f.detectChanges();
    expect(el.querySelector('app-cascaron')).not.toBeNull();
    expect(el.querySelector('app-inicio-sesion')).toBeNull();
    expect(el.querySelectorAll('ui-notificaciones')).toHaveLength(1);
  });

  it('IT-029: al cerrar la sesión la dirección vuelve al inicio, para la siguiente persona', async () => {
    const { f, ctl } = montar();
    const ir = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    await conSesion(ctl);
    f.detectChanges();
    await f.whenStable();
    expect(ir).not.toHaveBeenCalled();
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    f.detectChanges();
    await f.whenStable();
    expect(ir).toHaveBeenCalledWith('/', { replaceUrl: true });
    expect(ir).toHaveBeenCalledTimes(1);
  });

  it('bloqueada sigue siendo el mismo cascarón (no se destruye)', async () => {
    const { f, ctl, el } = montar();
    await conSesion(ctl);
    f.detectChanges();
    // El cascarón se carga con @defer: se espera a que llegue (IT-016, bundle).
    await f.whenStable();
    f.detectChanges();
    const antes = el.querySelector('app-cascaron');
    TestBed.inject(SesionServicio).bloquear();
    f.detectChanges();
    expect(el.querySelector('app-cascaron')).toBe(antes);
  });

  it('IT-013, criterio 2: un 401 cuya renovación se rechaza deja el cascarón y pide la contraseña, no el inicio de sesión', async () => {
    const { f, ctl, el } = montar();
    await conSesion(ctl);
    f.detectChanges();
    // El cascarón se carga con @defer: se espera a que llegue (IT-016, bundle).
    await f.whenStable();
    f.detectChanges();
    // Una petición cualquiera de la aplicación recibe 401 y la renovación se rechaza.
    const http = TestBed.inject((await import('@angular/common/http')).HttpClient);
    http.get(`${API}/core/avisos`).subscribe({ error: () => undefined });
    ctl.expectOne(`${API}/core/avisos`).flush(null, { status: 401, statusText: 'x' });
    await tick();
    ctl.expectOne(`${API}/core/sesiones/renovar`).flush({}, { status: 401, statusText: 'x' });
    await tick();
    f.detectChanges();
    expect(el.querySelector('app-inicio-sesion')).toBeNull();
    expect(el.querySelector('app-cascaron')).not.toBeNull();
    expect(el.querySelector('app-pantalla-bloqueo')?.textContent).toContain('Tu sesión terminó');
  });

  it('criterio 4: la renovación programada llega antes de que venza el token', async () => {
    vi.useFakeTimers();
    try {
      const { ctl } = montar();
      await conSesion(ctl);
      const vida = 15 * 60_000;
      await vi.advanceTimersByTimeAsync(vida - MARGEN_RENOVACION_MS);
      ctl.expectOne(`${API}/core/sesiones/renovar`).flush(tokensDePrueba(2));
    } finally {
      limpiar();
      vi.useRealTimers();
    }
  });
});
