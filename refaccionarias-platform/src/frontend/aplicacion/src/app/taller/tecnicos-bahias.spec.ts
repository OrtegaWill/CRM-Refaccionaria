import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { API } from '../../pruebas/aplicacion';
import { TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { TecnicosBahias } from './tecnicos-bahias';

// IT-555 (OC-25; SPEC-TAL-003 §6.1 punto 4): técnicos y bahías.
const TECNICO = {
  id: 'te-1',
  usuario: { id: 'u-9', nombre: 'Técnico Ficticio' },
  especialidades: 'Frenos',
  activo: true,
  version: 4,
};
const BAHIA = {
  id: 'b-1',
  codigo: 'B1',
  nombre: 'Fosa ficticia',
  tiposUnidad: null,
  activa: true,
  ocupadaPor: [],
  version: 2,
};
const pag = (datos: object[]) => ({ datos, total: datos.length, pagina: 1, tamano: 200 });

async function montar() {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.asignacion.administrar'));
  const f = TestBed.createComponent(TecnicosBahias);
  f.detectChanges();
  ctl.expectOne((x) => x.url === `${TAL}/tecnicos`).flush(pag([TECNICO]));
  ctl.expectOne((x) => x.url === `${TAL}/bahias`).flush(pag([BAHIA]));
  ctl.expectOne((x) => x.url === `${API}/ter/tipos-unidad`).flush(pag([]));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
type Montado = Awaited<ReturnType<typeof montar>>;
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};

describe('Técnicos y bahías (IT-555; OC-25, SPEC-TAL-003 §6.1 punto 4)', () => {
  afterEach(() => limpiar());

  it('desactivar un técnico con trabajo abierto muestra los folios que lo impiden', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsar(m, '[data-tecnico="te-1"] [data-alternar]');
    const r = m.ctl.expectOne(`${TAL}/tecnicos/te-1`);
    expect(r.request.method).toBe('PUT');
    expect(r.request.body).toEqual({ activo: false, version: 4 });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush(
      { codigo: 'tal.tecnico.con_trabajo_abierto', folios: ['S-000001', 'S-000002'] },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-folios]')!.textContent).toContain('S-000001, S-000002');
  });

  it('editar una bahía manda solo lo que cambió y la versión', async () => {
    const m = await montar();
    await pulsar(m, '[data-bahia="b-1"] [data-editar]');
    escribir(m.el.querySelector('[data-nombre]'), 'Rampa ficticia');
    await asentar(m.f);
    await pulsar(m, '[data-form-bahia] [data-guardar]');
    const r = m.ctl.expectOne(`${TAL}/bahias/b-1`);
    expect(r.request.body).toEqual({ nombre: 'Rampa ficticia', version: 2 });
    r.flush(BAHIA);
    await asentar(m.f);
    m.ctl.expectOne((x) => x.url === `${TAL}/tecnicos`).flush(pag([TECNICO]));
    m.ctl.expectOne((x) => x.url === `${TAL}/bahias`).flush(pag([BAHIA]));
    await asentar(m.f);
  });

  it('alta de técnico: elige un usuario libre y manda solo lo escrito', async () => {
    const m = await montar();
    await pulsar(m, '[data-nuevo-tecnico]');
    // IT-567: el jefe no tiene permisos de CORE; la lista sale de TAL y se leen todas las páginas.
    m.ctl.expectNone((x) => x.url === `${API}/core/usuarios`);
    const primera = m.ctl.expectOne((x) => x.url === `${TAL}/tecnicos/usuarios-asignables`);
    expect(primera.request.params.get('pagina')).toBe('1');
    expect(primera.request.params.get('tamano')).toBe('200');
    primera.flush({
      datos: [{ id: 'u-9', nombre: 'Técnico Ficticio' }],
      total: 2,
      pagina: 1,
      tamano: 200,
    });
    await asentar(m.f);
    const segunda = m.ctl.expectOne((x) => x.url === `${TAL}/tecnicos/usuarios-asignables`);
    expect(segunda.request.params.get('pagina')).toBe('2');
    segunda.flush({
      datos: [{ id: 'u-10', nombre: 'Otra Persona Ficticia' }],
      total: 2,
      pagina: 2,
      tamano: 200,
    });
    await asentar(m.f);
    const campo = m.el.querySelector<HTMLSelectElement>('[data-usuario]')!;
    expect([...campo.options].map((o) => o.value)).toEqual(['', 'u-10']);
    campo.value = 'u-10';
    campo.dispatchEvent(new Event('change'));
    await asentar(m.f);
    await pulsar(m, '[data-form-tecnico] [data-guardar]');
    const r = m.ctl.expectOne(`${TAL}/tecnicos`);
    expect(r.request.body).toEqual({ usuarioId: 'u-10' });
    r.flush(TECNICO, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    m.ctl.expectOne((x) => x.url === `${TAL}/tecnicos`).flush(pag([TECNICO]));
    m.ctl.expectOne((x) => x.url === `${TAL}/bahias`).flush(pag([BAHIA]));
    await asentar(m.f);
  });
});
