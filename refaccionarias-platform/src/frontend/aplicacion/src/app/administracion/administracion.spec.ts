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
      { path: 'autorizaciones', component: Subseccion },
      { path: 'bitacora', component: Subseccion },
      { path: 'parametros', component: Subseccion },
      { path: 'catalogos', component: Subseccion },
      { path: 'series', component: Subseccion },
      { path: 'modulos', component: Subseccion },
      { path: 'licencia', component: Subseccion },
      { path: 'fiscal', component: Subseccion },
      { path: 'factura-global', component: Subseccion },
      { path: 'cola-fiscal', component: Subseccion },
    ],
  },
  { path: '', component: Subseccion },
];

const permisos = (...codigos: string[]) => codigos.map((permiso) => ({ permiso, limite: null }));
const enlaces = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('nav[aria-label="Subsecciones de administración"] a')).map((a) =>
    a.textContent?.trim(),
  );

/** Diseño 2026-12: las pestañas y, abriendo «Más opciones», lo que está ahí; en ese orden. */
async function todas(m: {
  harness: RouterTestingHarness;
  el: HTMLElement;
}): Promise<(string | undefined)[]> {
  const vistas = enlaces(m.el).filter(
    (t) => !m.el.querySelector('[data-menu-mas]')?.textContent?.includes(t ?? '¬'),
  );
  m.el.querySelector<HTMLButtonElement>('[data-mas-opciones]')?.click();
  m.harness.detectChanges();
  const mas = Array.from(m.el.querySelectorAll('[data-menu-mas] a')).map((a) =>
    a.textContent?.trim(),
  );
  return [...vistas.filter((t) => !mas.includes(t)), ...mas];
}

async function montar(...codigos: string[]) {
  return montarCon({}, ...codigos);
}

async function montarCon(banderas: { core002?: boolean; fis?: boolean }, ...codigos: string[]) {
  const ctl = configurar(RUTAS, { banderas });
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

  for (const [permiso, titulo, ruta] of [
    ['fis.global.emitir', 'Factura global', 'factura-global'],
    ['fis.comprobante.consultar', 'Cola y pendientes', 'cola-fiscal'],
  ]) {
    it(`IT-120: con solo ${permiso} se ve únicamente «${titulo}»`, async () => {
      const { el, router } = await montarCon({ core002: true, fis: true }, permiso);
      expect(enlaces(el)).toEqual([titulo]);
      expect(router.url).toBe(`/administracion/${ruta}`);
    });

    it(`IT-120: con la bandera fis apagada, ${permiso} no muestra nada`, async () => {
      const { el } = await montarCon({ core002: true, fis: false }, permiso);
      expect(enlaces(el)).toEqual([]);
    });
  }

  it('muestra una subsección por cada permiso y va a la primera disponible', async () => {
    const m = await montar(
      'core.usuario.administrar',
      'core.rol.administrar',
      'core.sucursal.administrar',
    );
    const { el, router } = m;
    // Diseño 2026-12: Usuarios es pestaña; Roles y Sucursales, en «Más opciones».
    expect(enlaces(el)).toEqual(['Usuarios']);
    expect(await todas(m)).toEqual(['Usuarios', 'Roles', 'Sucursales y empresa']);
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
    expect(el.textContent).toContain('No tiene subsecciones de administración disponibles');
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
    expect(ruta?.children?.map((c) => c.path)).toEqual([
      'usuarios',
      'roles',
      'sucursales',
      'pcs',
      'autorizaciones',
      'bitacora',
      'exportaciones',
      'parametros',
      'catalogos',
      'series',
      'modulos',
      'licencia',
      'versiones-en-espera',
      'saltos-de-folios',
      'fiscal',
      'factura-global',
      'cola-fiscal',
    ]);
    expect(routes.filter((r) => r.path === 'administracion')).toHaveLength(1);
  });

  describe('entrada de configuración fiscal (IT-073; SPEC-FIS-001 §6.1 punto 17)', () => {
    const enlaceFiscal = (el: HTMLElement) =>
      Array.from(el.querySelectorAll('nav[aria-label="Subsecciones de administración"] a')).find(
        (a) => a.textContent?.trim() === 'Configuración fiscal',
      );

    for (const permiso of ['fis.emisor.administrar', 'fis.clave.administrar']) {
      it(`con la bandera fis encendida, solo ${permiso} ve el enlace y entra`, async () => {
        const { el, router } = await montarCon({ fis: true }, permiso);
        expect(enlaceFiscal(el)?.getAttribute('href')).toBe('/administracion/fiscal');
        expect(enlaces(el)).toEqual(['Configuración fiscal']);
        expect(router.url).toBe('/administracion/fiscal');
      });

      it(`con la bandera fis apagada, ${permiso} no ve el enlace`, async () => {
        const { el } = await montarCon({ fis: false }, permiso);
        expect(enlaceFiscal(el)).toBeUndefined();
        expect(enlaces(el)).toEqual([]);
      });
    }

    it('encendida y sin permiso de emisor ni de claves, no se ve', async () => {
      const { el } = await montarCon(
        { fis: true },
        'fis.factura.emitir',
        'core.usuario.administrar',
      );
      expect(enlaces(el)).toEqual(['Usuarios']);
    });
  });

  describe('subsecciones de SPEC-CORE-002 (IT-020, alcance 11)', () => {
    const TODOS = [
      'ven.descuento.autorizar',
      'core.bitacora.consultar',
      'core.parametro.editar',
      'core.folio.administrar',
      'core.modulo.habilitar',
    ];

    it('criterio 8: con la bandera core002 apagada no aparece ninguna, aunque haya permisos', async () => {
      const { el } = await montarCon({}, 'core.usuario.administrar', ...TODOS);
      expect(enlaces(el)).toEqual(['Usuarios']);
    });

    it('con la bandera encendida, cada una sale por su permiso', async () => {
      const m = await montarCon({ core002: true }, ...TODOS);
      // Diseño 2026-12: Autorizaciones y Bitácora son pestañas; las demás, en «Más opciones».
      expect(enlaces(m.el)).toEqual(['Autorizaciones', 'Bitácora']);
      expect(await todas(m)).toEqual([
        'Autorizaciones',
        'Bitácora',
        'Parámetros',
        'Catálogos',
        'Series de folios',
        'Módulos',
        'Licencia',
      ]);
    });

    it('la bandeja se abre con el permiso de autorizar de cualquier módulo', async () => {
      const { el } = await montarCon({ core002: true }, 'inv.ajuste.autorizar');
      expect(enlaces(el)).toEqual(['Autorizaciones']);
    });

    it('sin permiso, una subsección no aparece', async () => {
      const { el } = await montarCon({ core002: true }, 'core.bitacora.consultar');
      expect(enlaces(el)).toEqual(['Bitácora']);
    });
  });
});
