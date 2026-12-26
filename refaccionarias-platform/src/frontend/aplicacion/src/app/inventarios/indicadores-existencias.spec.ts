import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, limpiar } from '../../pruebas/aplicacion';
import { INV, configurarInv } from '../../pruebas/inv';
import { permisos } from '../../pruebas/ter-cat';
import { IndicadoresExistencias } from './indicadores-existencias';

/** Indicadores de la lista de existencias (diseño 2026-12): solo datos que INV ya da, con su permiso. */
const CONTEXTO = {
  empresa: { id: 'e-1', nombre: 'Empresa de prueba' },
  sucursal: {
    id: 's-1',
    codigo: 'S1',
    nombre: 'Sucursal de prueba',
    zonaHoraria: 'America/Mexico_City',
  },
};
const lista = (total: number) => ({ datos: [], pagina: 1, tamano: 1, total });

async function llega(ctl: HttpTestingController, url: string) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match((r) => r.url === url);
    if (m.length) return m[0];
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(nombres: string[]) {
  const ctl = configurarInv();
  await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(IndicadoresExistencias);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores de existencias, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-existencias').forEach((e) => e.remove());
  });

  it('con costos: con existencia, por resurtir, negativos pendientes y valor del inventario de hoy', async () => {
    const m = await montar(['inv.existencia.consultar', 'cat.costo.consultar']);
    const saldos = await llega(m.ctl, `${INV}/saldos`);
    expect(saldos.request.params.get('soloConExistencia')).toBe('true');
    saldos.flush(lista(705));
    (await llega(m.ctl, `${INV}/resurtido`)).flush(lista(12));
    const neg = await llega(m.ctl, `${INV}/negativos`);
    expect(neg.request.params.get('estado')).toBe('pendiente');
    neg.flush(lista(0));
    (await llega(m.ctl, `${API}/core/sesiones/contexto`)).flush(CONTEXTO);
    const val = await llega(m.ctl, `${INV}/valuacion`);
    expect(val.request.params.get('fecha')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    val.flush({
      datos: [],
      pagina: 1,
      tamano: 1,
      total: 0,
      fecha: '2026-12-23',
      moneda: 'MXN',
      valorTotal: 20584359,
    });
    await asentar(m.f);
    const ids = [...m.el.querySelectorAll('[data-indicador]')].map((e) =>
      e.getAttribute('data-indicador'),
    );
    expect(ids).toEqual(['productos', 'resurtir', 'negativos', 'valor']);
    expect(m.el.textContent).toContain('705');
    expect(m.el.textContent).toContain('$20,584,359.00');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin el permiso de costos no pide la valuación ni muestra el valor', async () => {
    const m = await montar(['inv.existencia.consultar']);
    (await llega(m.ctl, `${INV}/saldos`)).flush(lista(3));
    (await llega(m.ctl, `${INV}/resurtido`)).flush(lista(1));
    (await llega(m.ctl, `${INV}/negativos`)).flush(lista(2));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${INV}/valuacion`);
    expect(m.el.querySelector('[data-indicador="valor"]')).toBeNull();
    expect(m.el.querySelectorAll('[data-indicador]').length).toBe(3);
  });

  it('un fallo deja fuera solo ese indicador, sin aviso', async () => {
    const m = await montar(['inv.existencia.consultar']);
    (await llega(m.ctl, `${INV}/saldos`)).flush(lista(3));
    (await llega(m.ctl, `${INV}/resurtido`)).flush(
      { codigo: 'error', mensaje: 'falló' },
      { status: 500, statusText: 'Error' },
    );
    (await llega(m.ctl, `${INV}/negativos`)).flush(lista(2));
    await asentar(m.f);
    expect(m.el.querySelector('[data-indicador="resurtir"]')).toBeNull();
    expect(m.el.querySelectorAll('[data-indicador]').length).toBe(2);
    expect(m.el.querySelector('ui-aviso')).toBeNull();
  });

  it('sin permiso de consultar no pide nada ni pinta nada', async () => {
    const m = await montar([]);
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url.startsWith(INV));
    expect(m.el.querySelector('[data-indicadores-inv]')).toBeNull();
  });
});
