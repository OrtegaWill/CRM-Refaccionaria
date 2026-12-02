import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { SinMovimiento } from './sin-movimiento';

const FILA = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  existencia: 6,
  ultimoMovimientoEn: null,
  diasSinMovimiento: 120,
  costoPromedio: 8.25,
  valor: 49.5,
};

async function montar(p = ['inv.existencia.consultar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(SinMovimiento);
  f.detectChanges();
  responderAlmacenes(ctl);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Sin movimiento (IT-030; SPEC-INV-002 §5.1, FR-INV-015; criterio 6)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('criterio 6: los días no tienen valor por omisión: sin escribirlos no se consulta y la pantalla lo dice', async () => {
    const m = await montar();
    expect(campoPorEtiqueta(m.el, 'Días sin movimiento')?.value).toBe('');
    expect(m.el.querySelector('[data-falta-filtro]')?.textContent).toContain(
      'los define el negocio',
    );
    m.ctl.expectNone((r) => r.url.startsWith(`${INV}/sin-movimiento`));
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('mayor que cero');
    m.ctl.expectNone((r) => r.url.startsWith(`${INV}/sin-movimiento`));
  });

  it('con los días escritos pide solo eso; costo y valor solo con cat.costo.consultar', async () => {
    const m = await montar();
    escribir(campoPorEtiqueta(m.el, 'Días sin movimiento'), '90');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/sin-movimiento?pagina=1&tamano=50&dias=90`).flush(pagina([FILA]));
    await asentar(m.f);
    const t = m.el.textContent ?? '';
    expect(t).toContain('Sin movimientos');
    expect(t).toContain('120');
    expect(t).not.toContain('Costo promedio');
    expect(t).not.toContain('8.25');
    expect(t).not.toContain('49.50');
  });

  it('criterio 3: con cat.costo.consultar aparecen el costo promedio y el valor', async () => {
    const m = await montar(['inv.existencia.consultar', 'cat.costo.consultar']);
    escribir(campoPorEtiqueta(m.el, 'Días sin movimiento'), '30');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/sin-movimiento?pagina=1&tamano=50&dias=30`).flush(pagina([FILA]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('8.2500');
    expect(m.el.textContent).toContain('$49.50');
  });

  it('sin permiso no se pide nada; axe', async () => {
    const s = await montar([]);
    expect(s.el.textContent).toContain('No tienes permiso');
    limpiar();
    TestBed.resetTestingModule();
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
