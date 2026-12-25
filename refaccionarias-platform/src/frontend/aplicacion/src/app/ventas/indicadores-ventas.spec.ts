import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { IndicadoresVentas } from './indicadores-ventas';

/** Indicadores de la lista de ventas (diseño 2026-12): solo datos que el sistema ya da, con su bandera y su permiso. */
const CONTEXTO = {
  empresa: { id: 'e-1', nombre: 'Empresa de prueba' },
  sucursal: {
    id: 's-1',
    codigo: 'S1',
    nombre: 'Sucursal de prueba',
    zonaHoraria: 'America/Mexico_City',
  },
};
const BANDERAS = { venPos: true, cotizaciones: true, rep: true };
const lista = (total: number) => ({ datos: [], pagina: 1, tamano: 1, total });

async function llega(
  ctl: HttpTestingController,
  url: string,
  cond: (p: URLSearchParams) => boolean = () => true,
) {
  for (let i = 0; i < 400; i++) {
    const m = ctl.match((r) => r.url === url && cond(new URLSearchParams(r.params.toString())));
    if (m.length) return m[0];
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(nombres: string[], banderas: Record<string, boolean> = BANDERAS) {
  const ctl = configurar([], { banderas });
  await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(IndicadoresVentas);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores de ventas, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-ventas').forEach((e) => e.remove());
  });

  it('con todo: vendido hoy, ticket promedio, pendientes de cobro y cotizaciones abiertas', async () => {
    const m = await montar(['ven.venta.crear', 'ven.cotizacion.crear', 'rep.ventas.consultar']);
    (await llega(m.ctl, `${API}/core/sesiones/contexto`)).flush(CONTEXTO);
    const rep = await llega(m.ctl, `${API}/rep/ventas`);
    expect(rep.request.params.get('desde')).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    expect(rep.request.params.get('desde')).toBe(rep.request.params.get('hasta'));
    rep.flush({
      reporte: 'ventas',
      alcance: 'sucursal',
      generadoEn: '2026-12-22T12:00:00-06:00',
      moneda: 'MXN',
      columnas: [],
      datos: [],
      totales: { documentos: 4, ventaNeta: 1000 },
      avisos: [],
      pagina: 1,
      tamano: 1,
      total: 0,
    });
    (
      await llega(m.ctl, `${API}/ven/documentos`, (p) => p.get('pendienteDeCobro') === 'true')
    ).flush(lista(3));
    (await llega(m.ctl, `${API}/ven/cotizaciones`, (p) => p.get('estado') === 'abierta')).flush(
      lista(6),
    );
    (await llega(m.ctl, `${API}/ven/cotizaciones`, (p) => p.get('porVencer') === 'true')).flush(
      lista(1),
    );
    await asentar(m.f);
    const t = (id: string) => m.el.querySelector(`[data-indicador="${id}"]`)?.textContent ?? '';
    expect(t('vendido')).toContain('Vendido hoy');
    expect(t('vendido')).toContain('$1,000.00');
    expect(t('vendido')).toContain('4 ventas');
    expect(t('promedio')).toContain('$250.00');
    expect(t('pendientes')).toContain('3');
    expect(t('cotizaciones')).toContain('6');
    expect(t('cotizaciones')).toContain('1 vence hoy o mañana');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin permiso de reportes ni de cotizar solo muestra pendientes de cobro', async () => {
    const m = await montar(['ven.venta.crear']);
    (await llega(m.ctl, `${API}/ven/documentos`)).flush(lista(1));
    await asentar(m.f);
    m.ctl.expectNone(`${API}/rep/ventas`);
    m.ctl.expectNone((r) => r.url === `${API}/ven/cotizaciones`);
    expect(m.el.querySelectorAll('[data-indicador]').length).toBe(1);
    expect(m.el.querySelector('[data-indicador="pendientes"]')?.textContent).toContain('documento');
  });

  it('si la consulta falla, ese indicador no se pinta y no hay aviso', async () => {
    const m = await montar(['ven.venta.crear']);
    (await llega(m.ctl, `${API}/ven/documentos`)).flush(
      { codigo: 'x' },
      { status: 500, statusText: 'x' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-indicadores-ventas]')).toBeNull();
  });
});
