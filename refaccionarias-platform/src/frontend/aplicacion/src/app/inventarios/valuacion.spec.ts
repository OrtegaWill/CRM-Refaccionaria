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
import { hoy } from './comun-inv';
import { Valuacion } from './valuacion';

const RENGLON = {
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  almacenId: 'al-1',
  existencia: 4,
  costoPromedio: 10.5,
  valor: 42,
};
const respuesta = (datos: object[]) => ({
  ...pagina(datos),
  fecha: hoy(),
  moneda: 'MXN',
  valorTotal: 1234.5,
});

async function montar(p = ['cat.costo.consultar']) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Valuacion);
  f.detectChanges();
  responderAlmacenes(ctl);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Valuación (IT-030; SPEC-INV-001 §5.1, FR-INV-007; criterio 3)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('criterio 3: sin cat.costo.consultar no se pide ni se muestra nada de costos', async () => {
    const m = await montar(['inv.existencia.consultar']);
    expect(m.el.textContent).toContain('No tienes permiso para consultar costos');
    m.ctl.expectNone((r) => r.url.startsWith(`${INV}/valuacion`));
    expect(m.el.textContent).not.toContain('Costo promedio');
  });

  async function dosFechas() {
    const m = await montar();
    const vieja = m.ctl.expectOne(`${INV}/valuacion?pagina=1&tamano=50&fecha=${hoy()}`);
    escribir(campoPorEtiqueta(m.el, 'Fecha (AAAA-MM-DD)'), '2026-01-15');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    const nueva = m.ctl.expectOne(`${INV}/valuacion?pagina=1&tamano=50&fecha=2026-01-15`);
    const total = () => m.el.querySelector('[data-valor-total]')?.textContent ?? null;
    return { ...m, vieja, nueva, total };
  }

  it('H4: la respuesta tardía de otra fecha no pisa el total ni la moneda de la fecha aplicada', async () => {
    const m = await dosFechas();
    m.nueva.flush({ ...respuesta([RENGLON]), valorTotal: 77 });
    await asentar(m.f);
    m.vieja.flush({ ...respuesta([RENGLON]), valorTotal: 999, moneda: 'USD' });
    await asentar(m.f);
    expect(m.total()).toContain('2026-01-15');
    expect(m.total()).toContain('$77.00');
  });

  it('H4: mientras llega la fecha nueva no se rotula con ella el total de la anterior', async () => {
    const m = await dosFechas();
    m.vieja.flush(respuesta([RENGLON]));
    await asentar(m.f);
    expect(m.total()).toBeNull();
    m.nueva.flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.total()).toBeNull();
  });

  it('con el permiso consulta a la fecha de hoy, con costo de cuatro decimales y total con dos', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${INV}/valuacion?pagina=1&tamano=50&fecha=${hoy()}`)
      .flush(
        respuesta([
          RENGLON,
          { ...RENGLON, conceptoId: 'c-2', existencia: -1, valor: -10.5, negativa: true },
        ]),
      );
    await asentar(m.f);
    const t = m.el.textContent ?? '';
    expect(t).toContain('10.5000');
    expect(t).toContain('$1,234.50');
    expect(t).toContain('Existencia negativa');
  });

  it('una fecha futura o inexistente no se envía y se dice por qué', async () => {
    const m = await montar();
    m.ctl.expectOne(`${INV}/valuacion?pagina=1&tamano=50&fecha=${hoy()}`).flush(respuesta([]));
    await asentar(m.f);
    escribir(campoPorEtiqueta(m.el, 'Fecha'), '2999-01-01');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('no puede ser futura');
    escribir(campoPorEtiqueta(m.el, 'Fecha'), '2026-02-31');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('fecha real');
    m.ctl.expectNone((r) => r.url.startsWith(`${INV}/valuacion`));
    escribir(campoPorEtiqueta(m.el, 'Fecha'), '2026-12-01');
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/valuacion?pagina=1&tamano=50&fecha=2026-12-01`).flush(respuesta([]));
  });

  it('axe', async () => {
    const m = await montar();
    m.ctl
      .expectOne(`${INV}/valuacion?pagina=1&tamano=50&fecha=${hoy()}`)
      .flush(respuesta([RENGLON]));
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
