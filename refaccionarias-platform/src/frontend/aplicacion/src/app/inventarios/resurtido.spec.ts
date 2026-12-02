import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  conSesion,
  configurar,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Resurtido } from './resurtido';

const URL = `${INV}/resurtido?pagina=1&tamano=50`;
const FILA = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  existencia: 3,
  disponible: 2,
  enTransito: 1,
  minimo: null,
  maximo: 10,
  puntoReorden: 4,
  cantidadSugerida: 7,
};

async function montar(p = ['inv.existencia.consultar'], filas: object[] = [FILA]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Resurtido);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.length) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Resurtido (IT-030; SPEC-INV-002 §5.1, FR-INV-015)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('muestra la cantidad sugerida; sin máximo dice que no hay sugerencia y no la calcula', async () => {
    const m = await montar(undefined, [
      FILA,
      {
        ...FILA,
        conceptoId: 'c-2',
        codigo: 'COD-002',
        maximo: null,
        cantidadSugerida: null,
        sinMaximo: true,
      },
    ]);
    const t = m.el.textContent ?? '';
    expect(t).toContain('Cantidad sugerida');
    expect(t).toContain('Sin máximo definido');
    expect(t).toContain('Sin definir');
    expect(t).toContain('no descuenta lo pendiente de recibir');
  });

  it('vacío: ningún producto necesita resurtido', async () => {
    const m = await montar(undefined, []);
    expect(m.el.textContent).toContain('Ningún producto necesita resurtido');
  });

  it('el almacén se filtra en el servidor', async () => {
    const m = await montar();
    (m.el.querySelector('ui-selector [role="combobox"]') as HTMLElement).click();
    await asentar(m.f);
    (
      Array.from(document.querySelectorAll('[role="option"]')).find((o) =>
        o.textContent?.includes('AL2'),
      ) as HTMLElement
    ).click();
    await asentar(m.f);
    m.ctl.expectOne(`${URL}&almacenId=al-2`).flush(pagina([]));
  });

  it('sin permiso no se pide nada; axe', async () => {
    const s = await montar([]);
    expect(s.el.textContent).toContain('No tienes permiso');
    s.ctl.expectNone((r) => r.url.startsWith(`${INV}/resurtido`));
    limpiar();
    TestBed.resetTestingModule();
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
