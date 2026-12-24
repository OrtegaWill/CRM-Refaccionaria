import { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { APLICACION_A, AUT, configurarAut, peticion } from '../../pruebas/aut';
import { elegirOpcion } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Aplicaciones } from './aplicaciones';

async function montar(p = ['aut.compatibilidad.revisar'], filas: object[] = [APLICACION_A]) {
  const ctl = configurarAut();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Aplicaciones);
  f.detectChanges();
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  if (p.includes('aut.compatibilidad.revisar')) {
    expect(el.querySelector('[data-falta-filtro]')).not.toBeNull();
    (f.componentInstance as unknown as { conceptoId: WritableSignal<string> }).conceptoId.set(
      'k-1',
    );
    await asentar(f);
    peticion(ctl, 'aplicaciones', {
      conceptoId: 'k-1',
      revisada: 'false',
      estado: 'vigente',
    }).flush(pagina(filas));
    await asentar(f);
  }
  return { f, ctl, el };
}

describe('Aplicaciones y su revisión (IT-032; SPEC-AUT-001 §5.1, BR-AUT-007)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('sin permiso de revisar lo dice y no pide nada', async () => {
    const m = await montar(['cat.producto.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para revisar compatibilidades');
    m.ctl.expectNone((r) => r.url.startsWith(AUT));
  });

  it('sin filtro no pide nada y lo dice; con el producto lista las aplicaciones y dice «verificar» con palabras (criterio 1)', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('PRUEBA-0001');
    // Una aplicación sin revisar se dice «verificar», no solo con color (BR-AUT-007).
    expect(t).toContain('Verificar: sin revisar');
    expect(t).toContain('Marca de prueba Modelo de prueba 2020');
  });

  it('IT-870: «Todas» en «Estado de la aplicación» pide estado=todos y una retirada ofrece Reactivar', async () => {
    const m = await montar();
    const opcion = (grupo: string, t: string) =>
      Array.from(m.el.querySelectorAll<HTMLElement>(`[aria-label="${grupo}"] [role="radio"]`)).find(
        (r) => (r.textContent ?? '').trim().startsWith(t),
      );
    expect(opcion('Estado de la aplicación', 'Todas')).toBeTruthy();
    opcion('Estado de la aplicación', 'Todas')?.click();
    await asentar(m.f);
    peticion(m.ctl, 'aplicaciones', { conceptoId: 'k-1', estado: 'todos' }).flush(
      pagina([{ ...APLICACION_A, id: 'ap-9', estado: 'retirada', version: 3 }]),
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-cambiar-estado]')?.textContent).toContain('Reactivar');
  });

  it('revisar: POST /revisar con version y nota; queda quién y cuándo en la respuesta', async () => {
    const m = await montar();
    boton(m.el, 'Revisar la aplicación de PRUEBA-0001')?.click();
    await asentar(m.f);
    const nota = campoPorEtiqueta(capa(), 'Nota');
    escribir(nota, 'Confirmada con el catálogo impreso');
    (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
      new Event('submit', { cancelable: true }),
    );
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/aplicaciones/ap-1/revisar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ nota: 'Confirmada con el catálogo impreso', version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...APLICACION_A, revisada: true, version: 4 });
    await asentar(m.f);
    peticion(m.ctl, 'aplicaciones', { conceptoId: 'k-1' }).flush(pagina([]));
  });

  it('una aplicación de plataforma es solo lectura: sin revisar, editar ni retirar', async () => {
    const m = await montar(undefined, [{ ...APLICACION_A, origen: 'plataforma' }]);
    expect(m.el.querySelector('[data-solo-lectura]')).not.toBeNull();
    expect(boton(m.el, 'Revisar la aplicación')).toBeNull();
    expect(boton(m.el, 'Editar la aplicación')).toBeNull();
    expect(boton(m.el, 'Retirar')).toBeNull();
  });

  it('editar manda solo lo que cambió y version, y avisa que vuelve a «sin revisar»', async () => {
    const m = await montar(undefined, [{ ...APLICACION_A, revisada: true }]);
    boton(m.el, 'Editar la aplicación de PRUEBA-0001')?.click();
    await asentar(m.f);
    await elegirOpcion(() => asentar(m.f), capa(), 'Lado', 'Derecho');
    expect(capa().querySelector('[data-aviso-revision]')).not.toBeNull();
    (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
      new Event('submit', { cancelable: true }),
    );
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/aplicaciones/ap-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ lado: 'derecho', version: 3 });
    q.flush({ ...APLICACION_A, lado: 'derecho', version: 4 });
    await asentar(m.f);
    peticion(m.ctl, 'aplicaciones', { conceptoId: 'k-1' }).flush(pagina([]));
  });

  it('retirar pide confirmación y manda estado retirada con version; nunca borra', async () => {
    const m = await montar();
    boton(m.el, 'Retirar la aplicación de PRUEBA-0001')?.click();
    await asentar(m.f);
    expect(m.ctl.match((r) => r.method === 'PUT')).toEqual([]);
    boton(capa(), 'Retirar')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${AUT}/aplicaciones/ap-1`);
    expect(q.request.method).toBe('PUT');
    expect(q.request.body).toEqual({ estado: 'retirada', version: 3 });
    q.flush({ ...APLICACION_A, estado: 'retirada', version: 4 });
    await asentar(m.f);
    peticion(m.ctl, 'aplicaciones', { conceptoId: 'k-1' }).flush(pagina([]));
  });

  it('una aplicación nueva sin datos dice qué falta en cada campo y no envía nada', async () => {
    const m = await montar();
    boton(m.el, 'Nueva aplicación')?.click();
    await asentar(m.f);
    // Sin datos: los errores van en su campo y no se envía nada.
    (capa().querySelector('form') as HTMLFormElement).dispatchEvent(
      new Event('submit', { cancelable: true }),
    );
    await asentar(m.f);
    expect(capa().textContent).toContain('Elige la parte.');
    expect(capa().textContent).toContain('Elige el vehículo.');
    expect(capa().textContent).toContain('Escribe la fuente');
    m.ctl.expectNone((r) => r.method === 'POST');
  });

  it('axe, con el panel de edición abierto', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    boton(m.el, 'Editar la aplicación de PRUEBA-0001')?.click();
    await asentar(m.f);
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
