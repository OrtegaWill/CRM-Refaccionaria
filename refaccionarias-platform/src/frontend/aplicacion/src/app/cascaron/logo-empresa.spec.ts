import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { API, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { Cascaron } from './cascaron';

@Component({ template: '<p>Pantalla de prueba</p>' })
class Pantalla {}

const EMPRESA = `${API}/core/empresas`;
const tick = () => new Promise((r) => setTimeout(r));
const CON_PERMISO = [{ permiso: 'core.sucursal.administrar', limite: null }];
const SIN_PERMISO = [{ permiso: 'ven.venta.crear', limite: null }];

async function montar(permisos: { permiso: string; limite: unknown }[]) {
  const ctl = configurar([{ path: '**', component: Pantalla }]);
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Cascaron);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

const textoDeEstilos = () =>
  Array.from(document.querySelectorAll('style'))
    .map((s) => s.textContent ?? '')
    .join('\n');

/** IT-481: logo sin recuadro, nombre de la empresa junto a él y colores del cascarón (DEC-255). */
describe('Cascarón: logo, empresa y colores (IT-481)', () => {
  afterEach(limpiar);

  it('el logo es una imagen de la cabecera, antes de la empresa y sin recuadro propio', async () => {
    const { f, ctl, el } = await montar(SIN_PERMISO);
    f.detectChanges();
    const logo = el.querySelector('header img.logo') as HTMLImageElement;
    expect(logo.getAttribute('src')).toBe('emblema.png');
    expect(el.querySelector('header .marca')).toBeNull();
    const css = textoDeEstilos();
    expect(css).toMatch(/\.logo[^{}]*\{[^}]*max-height:\s*calc\(var\(--topbar-height\)/);
    expect(css).toMatch(/\.logo[^{}]*\{[^}]*object-fit:\s*contain/);
    expect(css).not.toMatch(/\.logo[^{}]*\{[^}]*background/);
    ctl.expectNone(EMPRESA);
  });

  it('con core.sucursal.administrar, muestra la razón social a la derecha del logo, con elipsis', async () => {
    const { f, ctl, el } = await montar(CON_PERMISO);
    ctl.expectOne(EMPRESA).flush({
      datos: [{ id: 'e-1', razonSocial: 'Empresa de ejemplo' }],
      total: 1,
      pagina: 1,
      tamano: 1,
    });
    await tick();
    f.detectChanges();
    const nombre = el.querySelector('header [data-empresa]') as HTMLElement;
    expect(nombre.textContent?.trim()).toBe('Empresa de ejemplo');
    expect(nombre.previousElementSibling?.tagName).toBe('IMG');
    expect(textoDeEstilos()).toMatch(/\.empresa[^{}]*\{[^}]*text-overflow:\s*ellipsis/);
  });

  it('sin ese permiso no se pide la empresa ni se muestra nombre (no hay 403 en cada inicio)', async () => {
    const { f, ctl, el } = await montar(SIN_PERMISO);
    await tick();
    f.detectChanges();
    ctl.expectNone(EMPRESA);
    expect(el.querySelector('[data-empresa]')).toBeNull();
    expect(el.querySelector('header')).not.toBeNull();
  });

  it('si la lectura falla, no muestra nombre y la cabecera sigue completa', async () => {
    const { f, ctl, el } = await montar(CON_PERMISO);
    ctl.expectOne(EMPRESA).flush({ codigo: 'x' }, { status: 500, statusText: 'Error' });
    await tick();
    f.detectChanges();
    expect(el.querySelector('[data-empresa]')).toBeNull();
    expect(el.querySelector('header img.logo')).not.toBeNull();
    expect(el.querySelector('header button[aria-label="Cerrar sesión"]')).not.toBeNull();
  });

  it('si la empresa llega sin razón social, tampoco se muestra nombre', async () => {
    const { f, ctl, el } = await montar(CON_PERMISO);
    ctl.expectOne(EMPRESA).flush({ datos: [], total: 0, pagina: 1, tamano: 1 });
    await tick();
    f.detectChanges();
    expect(el.querySelector('[data-empresa]')).toBeNull();
  });

  it('colores del riel y del panel por variables; hover y activo con el mismo fondo y texto normal', async () => {
    await montar(SIN_PERMISO);
    const css = textoDeEstilos();
    expect(css).toMatch(/\.riel[^{}]*\{[^}]*background:\s*var\(--riel-fondo\)/);
    expect(css).toMatch(/\.area-trabajo[^{}]*\{[^}]*background:\s*var\(--panel-fondo\)/);
    expect(css).toMatch(/\.seccion[^{}]*:hover[^{}]*\{[^}]*background:\s*var\(--riel-hover\)/);
    expect(css).toMatch(/\.seccion\.activa[^{}]*\{[^}]*background:\s*var\(--riel-hover\)/);
    expect(css).toMatch(/\.seccion\.activa[^{}]*\{[^}]*font-weight:\s*600/);
  });

  it('desplazamiento de página: sin overflow en el área de trabajo, riel con scroll propio y ancho mínimo', async () => {
    await montar(SIN_PERMISO);
    const css = textoDeEstilos();
    const area = /\.area-trabajo\s*\{[^}]*\}/.exec(css.replace(/\[_ng[^\]]*\]/g, ''))?.[0] ?? '';
    expect(area).not.toMatch(/overflow/);
    expect(css).toMatch(/\.riel[^{}]*\{[^}]*overflow-y:\s*auto/);
    expect(css).toMatch(/\.riel[^{}]*\{[^}]*position:\s*sticky/);
    expect(css).toMatch(/min-width:\s*var\(--ancho-minimo\)/);
    expect(css).toMatch(/\.barra-superior[^{}]*\{[^}]*position:\s*sticky/);
    expect(css).toMatch(/\.barra-estado[^{}]*\{[^}]*position:\s*sticky/);
  });
});
