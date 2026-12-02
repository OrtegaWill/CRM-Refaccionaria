import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Negativos } from './negativos';

const URL = `${INV}/negativos?pagina=1&tamano=50&estado=pendiente`;
const NEGATIVO = {
  id: 'ng-1',
  conceptoId: 'c-1',
  almacenId: 'al-1',
  cantidad: 4,
  cantidadRegularizada: 1,
  movimientoId: 'mv-7',
  autorizacionId: 'au-1',
  estado: 'pendiente',
  creadoEn: '2026-12-01T10:00:00-06:00',
  regularizadoEn: null,
};

async function montar(p = ['inv.existencia.consultar'], filas: object[] = [NEGATIVO]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Negativos);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.length) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Negativos pendientes (IT-030; SPEC-INV-001 §5.1, BR-INV-006)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista lo pendiente con lo regularizado y sin acciones: no hay ruta para regularizar a mano', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Pendiente');
    expect(m.el.textContent).toContain('Autorizado');
    expect(boton(m.el, 'Regularizar')).toBeNull();
    // El contrato no trae el nombre del producto: se muestra el identificador, sin inventar uno.
    expect(m.el.textContent).toContain('c-1');
  });

  it('los regularizados se piden por estado', async () => {
    const m = await montar();
    boton(m.el, 'Regularizados')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/negativos?pagina=1&tamano=50&estado=regularizado`).flush(pagina([]));
    await asentar(m.f);
    expect(m.el.textContent).toContain('No hay negativos regularizados');
  });

  it('sin permiso no se pide nada; axe', async () => {
    const s = await montar([]);
    expect(s.el.textContent).toContain('No tienes permiso');
    s.ctl.expectNone((r) => r.url.startsWith(`${INV}/negativos`));
    limpiar();
    TestBed.resetTestingModule();
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
