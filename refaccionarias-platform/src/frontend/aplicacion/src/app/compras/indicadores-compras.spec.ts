import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { COM } from './datos-de-prueba';
import { IndicadoresCompras } from './indicadores-compras';

/** Indicadores de la lista de compras (diseño 2026-12): solo datos que COM ya da, con el permiso de cada pantalla. */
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
  const ctl = configurar();
  await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(IndicadoresCompras);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores de compras, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-compras').forEach((e) => e.remove());
  });

  it('el comprador con costos: por recibir, sugerencia, órdenes enviadas y cotizaciones vigentes', async () => {
    const m = await montar(['com.compra.registrar', 'cat.costo.consultar']);
    const compras = await llega(m.ctl, `${COM}/compras`);
    expect(compras.request.params.get('pendientesDeRecibir')).toBe('true');
    compras.flush(lista(3));
    (await llega(m.ctl, `${COM}/sugerencia-compra`)).flush(lista(9));
    const ordenes = await llega(m.ctl, `${COM}/ordenes`);
    expect(ordenes.request.params.get('estado')).toBe('enviada');
    ordenes.flush(lista(1));
    const cot = await llega(m.ctl, `${COM}/cotizaciones-proveedor`);
    expect(cot.request.params.get('vigentes')).toBe('true');
    cot.flush(lista(2));
    await asentar(m.f);
    const ids = [...m.el.querySelectorAll('[data-indicador]')].map((e) =>
      e.getAttribute('data-indicador'),
    );
    expect(ids).toEqual(['recibir', 'sugerencia', 'ordenes', 'cotizaciones']);
    expect(m.el.querySelector('[data-indicador="ordenes"]')?.textContent).toContain(
      'espera mercancía',
    );
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('el almacenista (solo recibe) ve solo «Por recibir» y no pide lo demás', async () => {
    const m = await montar(['com.recepcion.registrar']);
    (await llega(m.ctl, `${COM}/compras`)).flush(lista(5));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url !== `${COM}/compras` && r.url.startsWith(COM));
    expect(m.el.querySelectorAll('[data-indicador]').length).toBe(1);
    expect(m.el.textContent).toContain('5');
  });
});
