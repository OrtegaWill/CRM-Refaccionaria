import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Reservas } from './reservas';

const URL = `${INV}/reservas?pagina=1&tamano=50&estado=activa`;
const RESERVA = {
  id: 'rs-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  cantidad: 5,
  cantidadConsumida: 2,
  pendiente: 3,
  vigenteHasta: null,
  estado: 'activa',
  origen: { tipo: 'ven.documento_linea', id: 'doc-9', lineaId: 'l-1' },
  liberadaMotivo: null,
  creadaPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadaEn: '2026-12-01T10:00:00-06:00',
  version: 6,
};

async function montar(
  p = ['inv.existencia.consultar', 'inv.reserva.liberar'],
  filas: object[] = [RESERVA],
) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Reservas);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.includes('inv.existencia.consultar')) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Reservas (IT-030; SPEC-INV-001 §5.1, FR-INV-006, BR-INV-004 y 012)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista quién tiene reservado qué: cantidad, consumido, pendiente, origen y sin vigencia', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('COD-001 · Concepto de prueba uno');
    expect(t).toContain('Sin vigencia');
    expect(t).toContain('ven.documento_linea');
    expect(t).toContain('Usuaria de prueba');
  });

  it('por omisión solo las activas; consumidas y liberadas se piden por estado, y «solo vencidas» también', async () => {
    const m = await montar();
    boton(m.el, 'Consumidas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/reservas?pagina=1&tamano=50&estado=consumida`).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('No hay reservas consumidas');
    boton(m.el, 'Activas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([]));
    await asentar(m.f);
    (m.el.querySelector('[data-vencidas]') as HTMLInputElement).click();
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&vencidas=true`).flush(pagina([]));
  });

  it('IT-870: «Todas» pide estado=todos, con un vacío legible; Liberar solo en las activas', async () => {
    const m = await montar();
    boton(m.el, 'Todas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/reservas?pagina=1&tamano=50&estado=todos`).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('No hay reservas');
    expect(m.el.textContent).not.toContain('No hay reservas todas');
    boton(m.el, 'Activas')?.click();
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([]));
    await asentar(m.f);
    boton(m.el, 'Todas')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/reservas?pagina=1&tamano=50&estado=todos`)
      .flush(pagina([RESERVA, { ...RESERVA, id: 'r-2', estado: 'liberada' }]));
    await asentar(m.f);
    const liberar = Array.from(m.el.querySelectorAll('button')).filter(
      (b) => (b.textContent ?? '').trim() === 'Liberar',
    );
    expect(liberar).toHaveLength(1);
  });

  it('liberar: pide el motivo, manda motivo y version con Idempotency-Key, y recarga', async () => {
    const m = await montar();
    boton(m.el, 'Liberar reserva de COD-001')?.click();
    await asentar(m.f);
    boton(capa(), 'Liberar reserva')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${INV}/reservas/rs-1/liberar`);
    const c = campoPorEtiqueta(capa(), 'Motivo') as HTMLInputElement;
    c.value = 'documento cancelado';
    c.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(m.f);
    boton(capa(), 'Liberar reserva')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/reservas/rs-1/liberar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ motivo: 'documento cancelado', version: 6 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...RESERVA, estado: 'liberada' });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([]));
  });

  it('liberar una reserva ya consumida dice por qué', async () => {
    const m = await montar();
    boton(m.el, 'Liberar reserva de COD-001')?.click();
    await asentar(m.f);
    const c = campoPorEtiqueta(capa(), 'Motivo') as HTMLInputElement;
    c.value = 'x';
    c.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(m.f);
    boton(capa(), 'Liberar reserva')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/reservas/rs-1/liberar`)
      .flush({ codigo: 'inv.reserva.transicion_invalida' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'ya fue consumida o liberada',
    );
  });

  it('H5: si la respuesta de liberar se pierde, vuelve a leer la lista y conserva el error', async () => {
    const m = await montar();
    boton(m.el, 'Liberar reserva de COD-001')?.click();
    await asentar(m.f);
    const c = campoPorEtiqueta(capa(), 'Motivo') as HTMLInputElement;
    c.value = 'x';
    c.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(m.f);
    boton(capa(), 'Liberar reserva')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/reservas/rs-1/liberar`).error(new ProgressEvent('error'));
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([{ ...RESERVA, version: 7 }]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')).not.toBeNull();
    // El siguiente intento sale con la versión recién leída, no con la vieja.
    boton(m.el, 'Liberar reserva de COD-001')?.click();
    await asentar(m.f);
    const d = campoPorEtiqueta(capa(), 'Motivo') as HTMLInputElement;
    d.value = 'x';
    d.dispatchEvent(new Event('input', { bubbles: true }));
    await asentar(m.f);
    boton(capa(), 'Liberar reserva')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/reservas/rs-1/liberar`).request.body).toEqual({
      motivo: 'x',
      version: 7,
    });
  });

  it('sin inv.reserva.liberar no se ofrece liberar; una reserva que no está activa tampoco', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(boton(m.el, 'Liberar reserva')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const n = await montar(undefined, [{ ...RESERVA, estado: 'liberada' }]);
    expect(boton(n.el, 'Liberar reserva')).toBeNull();
  });

  it('sin inv.existencia.consultar no se pide nada; un error se dice como error', async () => {
    const m = await montar([]);
    expect(m.el.textContent).toContain('No tienes permiso');
    m.ctl.expectNone((r) => r.url.startsWith(`${INV}/reservas`));
    limpiar();
    TestBed.resetTestingModule();
    const ctl = configurar();
    await conSesion(ctl, permisos('inv.existencia.consultar'));
    const f = TestBed.createComponent(Reservas);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(URL).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-error]')).not.toBeNull();
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
