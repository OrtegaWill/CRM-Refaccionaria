import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton } from '../../pruebas/aplicacion';
import { configurarConRuta } from '../../pruebas/ter-cat';
import { FichaDuplicados } from './ficha-duplicados';

const URL = (id: string) => `${API}/ter/terceros/${id}/duplicados`;
const COINCIDE = {
  tercero: {
    id: 't-9',
    nombre: 'Ana Pérez Ruiz',
    identificadorFiscal: 'PERA800101AB1',
    roles: ['cliente', 'proveedor'],
    estado: 'activo',
  },
  criterios: ['identificadorFiscal', 'telefono'],
};
const OTRA = {
  tercero: {
    id: 't-7',
    nombre: 'Beto',
    identificadorFiscal: null,
    roles: ['prospecto'],
    estado: 'inactivo',
  },
  criterios: ['nombre'],
};

/** IT-637: pestaña «Duplicados» de la ficha (SPEC-TER-001 §5, DEC-115 punto 2). */
describe('IT-637: posibles duplicados en la ficha del tercero', () => {
  afterEach(() => TestBed.resetTestingModule());

  function montar(id = 't-1') {
    const ctl = configurarConRuta(id, {});
    const f = TestBed.createComponent(FichaDuplicados);
    f.componentRef.setInput('terceroId', id);
    f.detectChanges();
    return { ctl, f, el: f.nativeElement as HTMLElement };
  }

  it('muestra nombre, identificador, roles, estado y criterios de cada coincidencia', async () => {
    const { ctl, f, el } = montar();
    ctl.expectOne(URL('t-1')).flush({ coincidencias: [COINCIDE] });
    await asentar(f);
    const fila = el.querySelector('[data-fila="t-9"]') as HTMLElement;
    expect(fila.textContent).toContain('Ana Pérez Ruiz');
    expect(fila.textContent).toContain('PERA800101AB1');
    expect(fila.textContent).toContain('Cliente, Proveedor');
    expect(fila.textContent).toContain('Activo');
    expect(fila.textContent).toContain('Identificador fiscal, Teléfono');
    ctl.verify();
  });

  it('cada fila abre la ficha coincidente, no la actual (IT-637 mutación 3)', async () => {
    const { ctl, f, el } = montar('t-1');
    ctl.expectOne(URL('t-1')).flush({ coincidencias: [COINCIDE] });
    await asentar(f);
    const enlace = el.querySelector('[data-fila="t-9"] a') as HTMLAnchorElement;
    expect(enlace.getAttribute('href')).toBe('/clientes/terceros/t-9');
    ctl.verify();
  });

  it('sin coincidencias lo dice con un estado vacío (no es un error)', async () => {
    const { ctl, f, el } = montar();
    ctl.expectOne(URL('t-1')).flush({ coincidencias: [] });
    await asentar(f);
    expect(el.textContent).toContain('Sin coincidencias');
    expect(el.querySelector('[data-error]')).toBeNull();
    ctl.verify();
  });

  it('un fallo ofrece reintentar y no se dice «sin coincidencias» (IT-637 mutación 4)', async () => {
    const { ctl, f, el } = montar();
    ctl.expectOne(URL('t-1')).flush({ codigo: 'core.error' }, { status: 500, statusText: 'Error' });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.textContent).not.toContain('Sin coincidencias');
    boton(el, 'Reintentar')?.click();
    await asentar(f);
    ctl.expectOne(URL('t-1')).flush({ coincidencias: [COINCIDE] });
    await asentar(f);
    expect(el.querySelector('[data-fila="t-9"]')).not.toBeNull();
    ctl.verify();
  });

  it('al cambiar de ficha consulta el id nuevo y descarta la respuesta anterior (IT-637 mutación 2)', async () => {
    const { ctl, f, el } = montar('t-1');
    const primera = ctl.expectOne(URL('t-1'));
    f.componentRef.setInput('terceroId', 't-2');
    f.detectChanges();
    ctl.expectOne(URL('t-2')).flush({ coincidencias: [OTRA] });
    await asentar(f);
    primera.flush({ coincidencias: [COINCIDE] });
    await asentar(f);
    expect(el.querySelector('[data-fila="t-7"]')).not.toBeNull();
    expect(el.querySelector('[data-fila="t-9"]')).toBeNull();
    ctl.verify();
  });

  it('no tiene violaciones de accesibilidad con la lista', async () => {
    const { ctl, f, el } = montar();
    ctl.expectOne(URL('t-1')).flush({ coincidencias: [COINCIDE] });
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
    ctl.verify();
  });
});
