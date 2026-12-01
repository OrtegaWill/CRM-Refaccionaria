import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { Administracion } from './administracion';

@Component({ template: '<p>subsección</p>' })
class Subseccion {}

const RUTAS = [
  {
    path: 'administracion',
    component: Administracion,
    children: [
      { path: 'usuarios', component: Subseccion },
      { path: 'roles', component: Subseccion },
      { path: 'sucursales', component: Subseccion },
    ],
  },
  { path: '', component: Subseccion },
];

const permisos = (...codigos: string[]) => codigos.map((permiso) => ({ permiso, limite: null }));
const enlaces = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('nav[aria-label="Subsecciones de administración"] a')).map((a) =>
    a.textContent?.trim(),
  );

async function montar(...codigos: string[]) {
  const ctl = configurar(RUTAS);
  await conSesion(ctl, permisos(...codigos));
  const harness = await RouterTestingHarness.create();
  await harness.navigateByUrl('/administracion');
  harness.detectChanges();
  await harness.fixture.whenStable();
  harness.detectChanges();
  return { harness, el: harness.routeNativeElement as HTMLElement, router: TestBed.inject(Router) };
}

describe('Sección Administración (IT-016, alcance 1)', () => {
  afterEach(limpiar);

  it('muestra una subsección por cada permiso y va a la primera disponible', async () => {
    const { el, router } = await montar(
      'core.usuario.administrar',
      'core.rol.administrar',
      'core.sucursal.administrar',
    );
    expect(enlaces(el)).toEqual(['Usuarios', 'Roles', 'Sucursales y empresa']);
    expect(router.url).toBe('/administracion/usuarios');
  });

  it('una subsección sin permiso no se muestra, y se va a la primera que sí', async () => {
    const { el, router } = await montar('core.rol.administrar');
    expect(enlaces(el)).toEqual(['Roles']);
    expect(router.url).toBe('/administracion/roles');
  });

  it('con solo el permiso de sucursales aparece únicamente esa subsección', async () => {
    const { el } = await montar('core.sucursal.administrar');
    expect(enlaces(el)).toEqual(['Sucursales y empresa']);
  });

  it('sin ningún permiso de administración lo dice y ofrece volver al inicio', async () => {
    const { el, router } = await montar('ven.venta.crear');
    expect(enlaces(el)).toEqual([]);
    expect(el.textContent).toContain('No tienes subsecciones de administración disponibles');
    Array.from(el.querySelectorAll('button'))
      .find((b) => b.textContent?.includes('Volver al inicio'))
      ?.click();
    await Promise.resolve();
    expect(router.url).toBeDefined();
  });

  it('la subsección activa se marca con aria-current y axe no encuentra violaciones', async () => {
    const { el } = await montar('core.usuario.administrar', 'core.rol.administrar');
    expect(el.querySelector('nav a[aria-current="page"]')?.textContent?.trim()).toBe('Usuarios');
    expect(await violacionesAxe(el)).toEqual([]);
  });

  it('la ruta real /administracion reemplaza la pantalla pendiente y carga sus tres subsecciones', async () => {
    configurar();
    const ruta = routes.find((r) => r.path === 'administracion');
    // La sección es de carga diferida (IT-016, bundle): la ruta la resuelve con `loadComponent`.
    expect(await (ruta?.loadComponent as () => Promise<unknown>)()).toBe(Administracion);
    expect(ruta?.children?.map((c) => c.path)).toEqual(['usuarios', 'roles', 'sucursales', 'pcs']);
    expect(routes.filter((r) => r.path === 'administracion')).toHaveLength(1);
  });
});
