import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Compras } from './compras';
import { CostosHistorial } from './costos-historial';
import { COM } from './datos-de-prueba';

const URL = `${COM}/costos-historial?pagina=1&tamano=50`;
const FILA = {
  id: 'ch-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  costoUnitario: 12.3456,
  recepcion: { id: 'rc-1', folio: 'RC-0001', compraId: 'cp-1' },
  fecha: '2026-12-01T11:00:00-06:00',
  corregido: true,
};

describe('Historial de costos (IT-038; SPEC-COM-001 §5.1, FR-COM-010)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p = ['cat.costo.consultar'], filas: object[] = [FILA]) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(CostosHistorial);
    f.detectChanges();
    if (p.includes('cat.costo.consultar')) ctl.expectOne(URL).flush(pagina(filas));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('lista fecha, proveedor, producto, costo con cuatro decimales y si fue corregido', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('Proveedor de prueba');
    expect(t).toContain('COD-001 · Concepto de prueba uno');
    expect(t).toContain('$12.3456');
    expect(t).toContain('RC-0001');
    expect(t).toContain('Sí');
  });

  it('criterio 3: sin cat.costo.consultar no se pide nada y la pantalla dice por qué', async () => {
    const m = await montar(['com.compra.registrar']);
    expect(m.el.textContent).toContain('No tienes permiso para consultar costos');
    m.ctl.expectNone((r) => r.url.startsWith(`${COM}/costos-historial`));
  });

  it('vacío: dice que no hay costos con ese filtro', async () => {
    const m = await montar(['cat.costo.consultar'], []);
    expect(m.el.textContent).toContain('No hay costos con ese filtro');
  });

  it('error: se dice como error con «Reintentar», no como lista vacía', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('cat.costo.consultar'));
    const f = TestBed.createComponent(CostosHistorial);
    f.detectChanges();
    ctl.expectOne(URL).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('No hay costos');
  });

  it('una fecha mal escrita no consulta y lo dice; con fechas válidas manda desde y hasta', async () => {
    const m = await montar();
    // Diseño 2026-12: cada fecha trae su calendario; se escribe en el campo por su etiqueta.
    const desde = () => campoPorEtiqueta(m.el, 'Desde');
    const hasta = () => campoPorEtiqueta(m.el, 'Hasta');
    expect(m.el.querySelectorAll('input[type="date"][data-calendario]').length).toBe(2);
    escribir(desde(), '2026-13-45');
    await asentar(m.f);
    expect(m.el.querySelector('[data-falta-filtro]')?.textContent).toContain('AAAA-MM-DD');
    escribir(desde(), '2026-12-01');
    await asentar(m.f);
    const q = m.ctl.expectOne((r) => r.url === `${COM}/costos-historial`);
    expect(q.request.params.get('desde')).toBe(new Date(2026, 11, 1).toISOString());
    q.flush(pagina([]));
    await asentar(m.f);
    escribir(hasta(), '2026-12-01');
    await asentar(m.f);
    // H6: «Hasta» incluye todo ese día del equipo.
    const h = m.ctl.expectOne((r) => r.url === `${COM}/costos-historial`);
    expect(h.request.params.get('hasta')).toBe(
      new Date(2026, 11, 1, 23, 59, 59, 999).toISOString(),
    );
    h.flush(pagina([]));
    expect(API).toBe('/api/v1');
  });

  it('axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('la lista de compras ante un error de la API dice el error y ofrece reintentar', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('com.compra.registrar'));
    const f = TestBed.createComponent(Compras);
    f.detectChanges();
    ctl.expectOne(`${COM}/compras?pagina=1&tamano=50`).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
  });

  it('la vista «pendientes de recibir» pide pendientesDeRecibir=true y no manda estado', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos('com.recepcion.registrar'));
    const f = TestBed.createComponent(Compras);
    f.detectChanges();
    ctl.expectOne(`${COM}/compras?pagina=1&tamano=50`).flush(pagina([]));
    await asentar(f);
    (
      Array.from(f.nativeElement.querySelectorAll('[role="radio"]')).find((r) =>
        (r as HTMLElement).textContent?.includes('Pendientes'),
      ) as HTMLElement
    ).click();
    await asentar(f);
    const q = ctl.expectOne(
      // La lista pide 50; la cifra «Por recibir» de arriba pide 1 con el mismo filtro.
      (r) =>
        r.url === `${COM}/compras` &&
        r.params.get('pendientesDeRecibir') === 'true' &&
        r.params.get('tamano') === '50',
    );
    expect(q.request.params.has('estado')).toBe(false);
    q.flush(pagina([]));
  });

  it('diseño 2026-12: proveedor en un solo combo; «Hasta» antes de «Desde» no consulta y se dice junto al campo', async () => {
    const m = await montar();
    expect(m.el.querySelectorAll('app-selector-tercero input').length).toBe(1);
    escribir(campoPorEtiqueta(m.el, 'Desde'), '2026-12-10');
    await asentar(m.f);
    m.ctl.expectOne((r) => r.url === `${COM}/costos-historial`).flush(pagina([]));
    escribir(campoPorEtiqueta(m.el, 'Hasta'), '2026-12-01');
    await asentar(m.f);
    expect(m.el.textContent).toContain('«Hasta» no puede ser antes de «Desde»');
    m.ctl.expectNone((r) => r.url === `${COM}/costos-historial`);
  });
});
