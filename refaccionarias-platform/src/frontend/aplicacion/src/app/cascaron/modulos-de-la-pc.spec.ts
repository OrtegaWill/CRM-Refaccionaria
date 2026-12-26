import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ComandosServicio, SesionServicio } from '@nucleo';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { routes } from '../app.routes';
import { Cascaron } from './cascaron';

const TODOS = [
  'ven.venta.crear',
  'inv.existencia.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
  'core.usuario.administrar',
].map((permiso) => ({ permiso, limite: null }));

/** Abre sesión y responde los permisos con la lista de módulos que admite esta PC (IT-029, C4; DEC-125). */
async function entrar(modulos: string[] | undefined, rutas = routes) {
  const ctl = configurar(rutas, { banderas: { terCat: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl
    .expectOne(`${API}/core/sesiones/permisos`)
    .flush({ permisos: TODOS, ...(modulos ? { modulosDeLaPc: modulos } : {}) });
  await Promise.resolve();
  return ctl;
}

// Sin «Inicio», que encabeza el riel siempre que hay secciones (diseño 2026-12).
const enlaces = (el: HTMLElement) =>
  Array.from(el.querySelectorAll('nav .secciones li:not([data-inicio-riel]) a')).map((a) =>
    (a.textContent ?? '').replace(/\u00AD/g, '').trim(),
  );

async function montarCascaron(modulos: string[] | undefined) {
  const ctl = await entrar(modulos, [{ path: '**', children: [] }]);
  const f = TestBed.createComponent(Cascaron);
  f.detectChanges();
  await asentar(f);
  return { ctl, f, el: f.nativeElement as HTMLElement };
}

describe('Cada tipo de PC ve solo sus módulos (IT-029 C4; BR-SYN-003, DEC-124)', () => {
  afterEach(limpiar);

  it('el menú solo muestra los módulos que la PC admite; Administración (CORE) siempre', async () => {
    const { el } = await montarCascaron(['ven', 'inv']);
    const nombres = enlaces(el);
    expect(nombres).toContain('Venta');
    expect(nombres).toContain('Existencias');
    expect(nombres).toContain('Administración');
    expect(nombres).not.toContain('Catálogo');
    expect(nombres).not.toContain('Clientes');
  });

  it('con «*» la PC lo ve todo y sin la lista (servidor anterior) también', async () => {
    const a = await montarCascaron(['*']);
    expect(enlaces(a.el)).toEqual(expect.arrayContaining(['Catálogo', 'Clientes', 'Venta']));
    limpiar();
    TestBed.resetTestingModule();
    const b = await montarCascaron(undefined);
    expect(enlaces(b.el)).toEqual(expect.arrayContaining(['Catálogo', 'Clientes', 'Venta']));
  });

  it('una lista vacía no admite ningún módulo de negocio', async () => {
    const { el } = await montarCascaron([]);
    expect(enlaces(el)).toEqual(['Administración']);
  });

  it('la paleta «Ir a» tampoco ofrece lo que la PC no admite', async () => {
    const { f } = await montarCascaron(['ter']);
    f.detectChanges();
    const ids = TestBed.inject(ComandosServicio)
      .comandos()
      .map((c) => c.id)
      .filter((id) => id.startsWith('ir.'));
    expect(ids).toEqual(['ir.clientes', 'ir.administracion']);
  });

  it('por la dirección: dice que ESTA PC no abre el módulo, no que falte un permiso', async () => {
    const ctl = await entrar(['ter']);
    const h = await RouterTestingHarness.create();
    await h.navigateByUrl('/catalogo');
    for (let i = 0; i < 3; i++) {
      await asentar(h.fixture);
      await new Promise((r) => setTimeout(r));
    }
    ctl.match(() => true);
    expect(TestBed.inject(Router).url).toContain('/modulo-no-admitido');
    const texto = (h.fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(texto).toContain('Esta PC no abre Catálogo');
    expect(texto).not.toContain('No tienes permiso');
  });

  it('al cerrar la sesión modulosDeLaPc se repone: la siguiente persona no hereda los módulos de la anterior', async () => {
    await entrar(['ter']);
    const sesion = TestBed.inject(SesionServicio);
    expect(sesion.modulosDeLaPc()).toEqual(['ter']);
    sesion.cerrarLocal('usuario');
    expect(sesion.modulosDeLaPc()).toEqual(['*']);
  });

  it('un módulo que la PC sí admite se abre', async () => {
    const ctl = await entrar(['ter']);
    const h = await RouterTestingHarness.create();
    await h.navigateByUrl('/clientes');
    for (let i = 0; i < 3; i++) {
      await asentar(h.fixture);
      await new Promise((r) => setTimeout(r));
    }
    ctl.match(() => true);
    expect(TestBed.inject(Router).url).toContain('/clientes');
  });

  it('la sección que viene en la dirección solo se toma de las conocidas', async () => {
    const ctl = await entrar(['ter']);
    const h = await RouterTestingHarness.create();
    await h.navigateByUrl('/modulo-no-admitido?seccion=<b>x</b>');
    await asentar(h.fixture);
    ctl.match(() => true);
    const texto = (h.fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(texto).toContain('Esta PC no abre ese módulo');
    expect(texto).not.toContain('<b>');
  });

  it('H5: si lo único que falta es por el tipo de PC, el riel habla de la PC y no del usuario', async () => {
    const ctl = configurar([{ path: '**', children: [] }], { banderas: { terCat: true } });
    const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
    ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
    await p;
    ctl.expectOne(`${API}/core/sesiones/permisos`).flush({
      permisos: [{ permiso: 'inv.existencia.consultar', limite: null }],
      modulosDeLaPc: ['ter'],
    });
    await Promise.resolve();
    const f = TestBed.createComponent(Cascaron);
    f.detectChanges();
    await asentar(f);
    const texto = (f.nativeElement as HTMLElement).querySelector(
      '[data-sin-secciones]',
    )?.textContent;
    expect(texto).toContain('Esta PC no incluye los módulos de tus permisos');
    expect(texto).toContain('otra PC');
    expect(texto).not.toContain('tu usuario');
  });
});
