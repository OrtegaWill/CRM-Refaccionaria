import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { COM } from './datos-de-prueba';
import { SelectorAlmacen } from '../inventarios/selector-almacen';
import { SugerenciaDeCompraPantalla } from './sugerencia';

const URL = `${COM}/sugerencia-compra?pagina=1&tamano=50`;
const FILA = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  existencia: 3,
  disponible: 3,
  enTransito: 0,
  minimo: null,
  maximo: 40,
  puntoReorden: 5,
  cantidadSugerida: 37,
  pendienteDeRecibir: 21,
  pendienteSinAlmacen: 8,
  cantidadAComprar: 16,
  sinMaximo: false,
};
const AMBOS = ['com.compra.registrar', 'inv.existencia.consultar'];

describe('Sugerencia de compra (IT-146; FR-COM-009)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  async function montar(p = AMBOS, filas: object[] = [FILA]) {
    const ctl = configurar();
    await conSesion(ctl, permisos(...p));
    const f = TestBed.createComponent(SugerenciaDeCompraPantalla);
    f.detectChanges();
    if (AMBOS.every((x) => p.includes(x))) responderAlmacenes(ctl);
    if (p.includes('com.compra.registrar')) ctl.expectOne(URL).flush(pagina(filas));
    await asentar(f);
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }

  it('FR-COM-009: muestra sugerida, pendiente, pendiente sin almacén y cantidad a comprar del servidor', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    for (const texto of ['COD-001 · Concepto de prueba uno', '37', '21', '8', '16']) {
      expect(t).toContain(texto);
    }
    expect(t).toContain('no se descuenta');
    m.ctl.verify();
  });

  it('sin máximo no hay cantidad y se dice', async () => {
    const m = await montar(AMBOS, [
      { ...FILA, maximo: null, cantidadSugerida: null, cantidadAComprar: null, sinMaximo: true },
    ]);
    expect(m.el.textContent).toContain('Sin máximo definido');
  });

  it('sin com.compra.registrar no pide nada y dice por qué', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para ver la sugerencia de compra');
    m.ctl.expectNone((r) => r.url.includes('/sugerencia-compra'));
  });

  it('sin permiso de existencias no pide almacenes ni ofrece el filtro', async () => {
    const m = await montar(['com.compra.registrar']);
    expect(m.el.querySelector('app-selector-almacen')).toBeNull();
    expect(m.el.textContent).toContain('Sin permiso para ver el nombre');
    m.ctl.verify();
  });

  it('vacío y error se dicen distinto', async () => {
    const vacio = await montar(AMBOS, []);
    expect(vacio.el.textContent).toContain('Ningún producto necesita resurtido');
    TestBed.resetTestingModule();
    const ctl = configurar();
    await conSesion(ctl, permisos('com.compra.registrar'));
    const f = TestBed.createComponent(SugerenciaDeCompraPantalla);
    f.detectChanges();
    ctl.expectOne(URL).flush({ codigo: 'x' }, { status: 500, statusText: 'x' });
    await asentar(f);
    expect(f.nativeElement.querySelector('[data-error]')).not.toBeNull();
    expect(f.nativeElement.textContent).not.toContain('Ningún producto necesita resurtido');
  });

  it('FR-COM-009: el filtro por almacén envía almacenId y vuelve a la primera página', async () => {
    const m = await montar();
    const selector = m.f.debugElement.query(By.directive(SelectorAlmacen));
    selector.componentInstance.valor.set('al-1');
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&almacenId=al-1`).flush(pagina([FILA]));
    await asentar(m.f);
    selector.componentInstance.valor.set('');
    await asentar(m.f);
    m.ctl.expectOne(URL).flush(pagina([FILA]));
    m.ctl.verify();
  });

  it('pasa axe', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
