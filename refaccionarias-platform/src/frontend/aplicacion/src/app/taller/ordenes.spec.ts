import { vi } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  conSesion,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { elegirOpcion } from '../../pruebas/inv';
import { ORDEN, PERMISOS_ABRIR, TAL, configurarTaller, pag, permisosTal } from './ayudas-de-prueba';
import { Ordenes } from './ordenes';

const LISTA = `${TAL}/ordenes?pagina=1&tamano=50`;
async function montar(permisos = permisosTal(...PERMISOS_ABRIR)) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Ordenes);
  f.detectChanges();
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Lista de órdenes (IT-389; SPEC-TAL-001 §6.1, punto 8)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista las órdenes y pasa axe; «Recibir unidad» aparece con «tal.orden.abrir»', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('S-000001');
    expect(m.el.textContent).toContain('Cliente Ficticio');
    expect(m.el.textContent).toContain('Sin aceptación');
    expect(m.el.querySelector('[data-recibir]')).not.toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin «tal.orden.abrir» no hay «Recibir unidad»', async () => {
    const m = await montar(permisosTal('tal.orden.consultar'));
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-recibir]')).toBeNull();
  });

  it('vacío con qué hacer, y la búsqueda manda `q`', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('Todavía no hay órdenes.');
    expect(m.el.textContent).toContain('Recibir unidad');
    (m.f.componentInstance as unknown as { q: { set(v: string): void }; buscar(): void }).q.set(
      'ECO',
    );
    (m.f.componentInstance as unknown as { buscar(): void }).buscar();
    m.ctl.expectOne(`${LISTA}&q=ECO`).flush(pag([]));
  });

  it('error con «Reintentar»', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    boton(m.el, 'Reintentar')!.click();
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
  });

  it('activar una fila lleva a su ficha', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
    await asentar(m.f);
    const ir = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    (m.f.componentInstance as unknown as { abrir(o: object): void }).abrir(ORDEN);
    expect(ir).toHaveBeenCalledWith(['/taller/ordenes', 'o-1']);
  });

  it('diseño 2026-12: el estado filtra (abiertas o uno solo) y «Todos» lo quita', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Estado de la orden', 'Abiertas');
    m.ctl.expectOne(`${LISTA}&abiertas=true`).flush(pag([ORDEN]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Estado de la orden', 'En proceso');
    m.ctl.expectOne(`${LISTA}&estado=enProceso`).flush(pag([]));
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), m.el, 'Estado de la orden', 'Todos');
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
  });

  it('Enter busca lo escrito en ese momento (antes no buscaba si se pulsaba Enter enseguida)', async () => {
    const m = await montar();
    m.ctl.expectOne(LISTA).flush(pag([ORDEN]));
    await asentar(m.f);
    const caja = m.el.querySelector<HTMLInputElement>('ui-busqueda input')!;
    caja.value = 'ECO-1';
    caja.dispatchEvent(new Event('input', { bubbles: true }));
    caja.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
    await asentar(m.f);
    m.ctl.expectOne(`${LISTA}&q=ECO-1`).flush(pag([ORDEN]));
  });
});
