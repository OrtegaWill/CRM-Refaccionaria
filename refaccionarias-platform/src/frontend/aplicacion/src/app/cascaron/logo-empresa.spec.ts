import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import {
  API,
  conSesion,
  configurar,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import { Cascaron } from './cascaron';

@Component({ template: '<p>Pantalla de prueba</p>' })
class Pantalla {}

const CONTEXTO = `${API}/core/sesiones/contexto`;
const CTX = {
  empresa: { id: 'e-1', nombre: 'Empresa de ejemplo' },
  sucursal: { id: 's-1', codigo: 'CEN', nombre: 'Centro' },
};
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
    ctl.expectOne(CONTEXTO).flush(CTX);
  });

  it('AC-493-01: un usuario sin core.sucursal.administrar ve el nombre a la derecha del logo, con elipsis', async () => {
    const { f, ctl, el } = await montar(SIN_PERMISO);
    ctl.expectOne(CONTEXTO).flush(CTX);
    await tick();
    f.detectChanges();
    const nombre = el.querySelector('header [data-empresa]') as HTMLElement;
    expect(nombre.textContent?.trim()).toBe('Empresa de ejemplo');
    expect(nombre.previousElementSibling?.tagName).toBe('IMG');
    expect(textoDeEstilos()).toMatch(/\.empresa[^{}]*\{[^}]*text-overflow:\s*ellipsis/);
  });

  it('AC-493-01: con el permiso también se ve, y ya no se pide GET /core/empresas', async () => {
    const { f, ctl, el } = await montar(CON_PERMISO);
    ctl.expectOne(CONTEXTO).flush(CTX);
    await tick();
    f.detectChanges();
    expect(el.querySelector('header [data-empresa]')?.textContent?.trim()).toBe(
      'Empresa de ejemplo',
    );
    ctl.expectNone(`${API}/core/empresas`);
  });

  it('AC-493-02: se pide una sola vez; al cambiar de usuario se limpia y se vuelve a pedir', async () => {
    const { f, ctl, el } = await montar(SIN_PERMISO);
    ctl.expectOne(CONTEXTO).flush(CTX);
    await tick();
    f.detectChanges();
    f.detectChanges();
    ctl.expectNone(CONTEXTO);
    const sesion = TestBed.inject(SesionServicio);
    sesion.cerrarLocal('usuario');
    await tick();
    f.detectChanges();
    expect(el.querySelector('[data-empresa]')).toBeNull();
    ctl.expectNone(CONTEXTO);
    const p = sesion.iniciar('beto', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    responderPermisos(ctl, SIN_PERMISO);
    await tick();
    f.detectChanges();
    ctl
      .expectOne(CONTEXTO)
      .flush({ ...CTX, empresa: { id: 'e-2', nombre: 'Otra empresa de ejemplo' } });
    await tick();
    f.detectChanges();
    expect(el.querySelector('[data-empresa]')?.textContent?.trim()).toBe('Otra empresa de ejemplo');
  });

  it('AC-493-02: con el cambio de contraseña pendiente no se pide el contexto; al terminar se pide una vez', async () => {
    const ctl = configurar([{ path: '**', component: Pantalla }]);
    const sesion = TestBed.inject(SesionServicio);
    const p = sesion.iniciar('ana', 'provisional');
    ctl
      .expectOne(`${API}/core/sesiones`)
      .flush({ ...respuestaDeInicio(), debeCambiarContrasena: true });
    await p;
    responderPermisos(ctl, SIN_PERMISO);
    const f = TestBed.createComponent(Cascaron);
    f.detectChanges();
    await tick();
    f.detectChanges();
    ctl.expectNone(CONTEXTO);
    const q = sesion.cambiarContrasena('provisional', 'abcd-1234-xyz');
    ctl.expectOne(`${API}/core/sesiones/contrasena`).flush(null, { status: 204, statusText: 'x' });
    await q;
    await tick();
    f.detectChanges();
    ctl.expectOne(CONTEXTO).flush(CTX);
    await tick();
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelector('[data-empresa]')?.textContent).toContain(
      'Empresa de ejemplo',
    );
  });

  for (const [estado, cuerpo] of [
    [403, { codigo: 'core.sin_permiso' }],
    [404, { codigo: 'core.no_existe' }],
    [500, { codigo: 'x' }],
  ] as const) {
    it(`AC-493-03: si la lectura falla (${estado}), no muestra nombre y la cabecera sigue completa`, async () => {
      const { f, ctl, el } = await montar(SIN_PERMISO);
      ctl.expectOne(CONTEXTO).flush(cuerpo, { status: estado, statusText: 'Error' });
      await tick();
      f.detectChanges();
      expect(el.querySelector('[data-empresa]')).toBeNull();
      expect(el.querySelector('header img.logo')).not.toBeNull();
      expect(el.querySelector('header button[aria-label="Cerrar sesión"]')).not.toBeNull();
    });
  }

  it('AC-493-03: una respuesta sin la forma del contrato no muestra nombre', async () => {
    const { f, ctl, el } = await montar(SIN_PERMISO);
    ctl.expectOne(CONTEXTO).flush({ empresa: { id: 'e-1' } });
    await tick();
    f.detectChanges();
    expect(el.querySelector('[data-empresa]')).toBeNull();
  });

  it('AC-493-04: el nombre se muestra como texto, nunca como HTML', async () => {
    const { f, ctl, el } = await montar(SIN_PERMISO);
    ctl
      .expectOne(CONTEXTO)
      .flush({ ...CTX, empresa: { id: 'e-1', nombre: 'Casa <b>Ejemplo</b>' } });
    await tick();
    f.detectChanges();
    const nombre = el.querySelector('header [data-empresa]') as HTMLElement;
    expect(nombre.textContent).toBe('Casa <b>Ejemplo</b>');
    expect(nombre.querySelector('b')).toBeNull();
  });

  it('colores del riel y del panel por variables; hover y activo con el mismo fondo y texto normal', async () => {
    const { ctl } = await montar(SIN_PERMISO);
    ctl.expectOne(CONTEXTO).flush(CTX);
    const css = textoDeEstilos();
    expect(css).toMatch(/\.riel[^{}]*\{[^}]*background:\s*var\(--riel-fondo\)/);
    expect(css).toMatch(/\.area-trabajo[^{}]*\{[^}]*background:\s*var\(--panel-fondo\)/);
    expect(css).toMatch(/\.seccion[^{}]*:hover[^{}]*\{[^}]*background:\s*var\(--riel-hover\)/);
    expect(css).toMatch(/\.seccion\.activa[^{}]*\{[^}]*background:\s*var\(--riel-hover\)/);
    expect(css).toMatch(/\.seccion\.activa[^{}]*\{[^}]*font-weight:\s*600/);
  });

  it('desplazamiento de página: sin overflow en el área de trabajo, riel con scroll propio y ancho mínimo', async () => {
    const { ctl } = await montar(SIN_PERMISO);
    ctl.expectOne(CONTEXTO).flush(CTX);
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
