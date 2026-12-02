import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { ArchivosDeEntidad } from './archivos-de-entidad';

@Component({
  imports: [ArchivosDeEntidad],
  template: `@if (montado()) {
    <app-archivos-de-entidad entidad="cat_concepto" [entidadId]="id()" titulo="Imágenes" />
  }`,
})
class Anfitrion {
  readonly id = signal('c-1');
  readonly montado = signal(true);
}

const LISTA = (id: string) => `${API}/core/archivos?entidad=cat_concepto&entidadId=${id}`;
const IMG = {
  id: 'a-1',
  nombre: 'frente.jpg',
  tipo: 'image/jpeg',
  tamano: 2048,
  creadoEn: '2026-12-01T10:00:00-06:00',
};

async function montar() {
  const ctl = configurar();
  await conSesion(ctl, permisos('cat.producto.consultar'));
  let n = 0;
  const crear = vi.fn(() => `blob:${++n}`);
  const soltar = vi.fn();
  vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: crear, revokeObjectURL: soltar }));
  const f = TestBed.createComponent(Anfitrion);
  f.detectChanges();
  return { f, ctl, crear, soltar };
}

describe('Archivos de una entidad: URLs de objeto (IT-029; revisor, ciclo 1)', () => {
  afterEach(() => {
    limpiar();
    vi.unstubAllGlobals();
  });

  it('al cambiar de entidad suelta las miniaturas de la anterior', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA('c-1')).flush([IMG]);
    await asentar(m.f);
    m.ctl.expectOne(`${API}/core/archivos/a-1`).flush(new Blob(['x'], { type: 'image/jpeg' }));
    await asentar(m.f);
    expect(m.crear).toHaveBeenCalledTimes(1);
    m.f.componentInstance.id.set('c-2');
    await asentar(m.f);
    expect(m.soltar).toHaveBeenCalledWith('blob:1');
    m.ctl.expectOne(LISTA('c-2')).flush([]);
  });

  it('al destruir el componente suelta las miniaturas', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA('c-1')).flush([IMG]);
    await asentar(m.f);
    m.ctl.expectOne(`${API}/core/archivos/a-1`).flush(new Blob(['x'], { type: 'image/jpeg' }));
    await asentar(m.f);
    m.f.componentInstance.montado.set(false);
    await asentar(m.f);
    expect(m.soltar).toHaveBeenCalledWith('blob:1');
  });

  it('una miniatura que llega después de destruir el componente no crea ninguna URL', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA('c-1')).flush([IMG]);
    await asentar(m.f);
    const tardia = m.ctl.expectOne(`${API}/core/archivos/a-1`);
    m.f.componentInstance.montado.set(false);
    await asentar(m.f);
    tardia.flush(new Blob(['x'], { type: 'image/jpeg' }));
    await asentar(m.f);
    expect(m.crear).not.toHaveBeenCalled();
  });

  it('una miniatura de la entidad anterior que llega tarde no crea URL', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA('c-1')).flush([IMG]);
    await asentar(m.f);
    const tardia = m.ctl.expectOne(`${API}/core/archivos/a-1`);
    m.f.componentInstance.id.set('c-2');
    await asentar(m.f);
    m.ctl.expectOne(LISTA('c-2')).flush([]);
    tardia.flush(new Blob(['x'], { type: 'image/jpeg' }));
    await asentar(m.f);
    expect(m.crear).not.toHaveBeenCalled();
  });
});
