import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { IndicadoresCatalogo } from './indicadores-catalogo';

/** Indicadores del catálogo (diseño 2026-12): solo datos que CAT ya da, con el permiso de cada consulta. */
const CAT = `${API}/cat`;
const lista = (total: number) => ({ datos: [], pagina: 1, tamano: 1, total });

async function llegan(ctl: HttpTestingController, url: string, n: number) {
  const m: ReturnType<HttpTestingController['match']> = [];
  for (let i = 0; i < 400; i++) {
    m.push(...ctl.match((r) => r.url === url));
    if (m.length >= n) return m;
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(nombres: string[]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(IndicadoresCatalogo);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores del catálogo, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-catalogo').forEach((e) => e.remove());
  });

  it('con precios: productos, servicios, inactivos y listas activas, cada uno con su filtro', async () => {
    const m = await montar(['cat.producto.consultar', 'cat.precio.consultar']);
    const c = await llegan(m.ctl, `${CAT}/conceptos`, 3);
    for (const r of c) {
      const tipo = r.request.params.get('tipo');
      const estado = r.request.params.get('estado');
      r.flush(
        lista(tipo === 'producto' ? 120 : tipo === 'servicio' ? 4 : estado === 'inactivo' ? 7 : -1),
      );
    }
    const listas = (await llegan(m.ctl, `${CAT}/listas-precio`, 1))[0];
    expect(listas.request.params.get('activa')).toBe('true');
    listas.flush(lista(1));
    await asentar(m.f);
    const ids = [...m.el.querySelectorAll('[data-indicador]')].map((e) =>
      e.getAttribute('data-indicador'),
    );
    expect(ids).toEqual(['productos', 'servicios', 'inactivos', 'listas']);
    expect(m.el.querySelector('[data-indicador="productos"]')?.textContent).toContain('120');
    expect(m.el.querySelector('[data-indicador="inactivos"]')?.textContent).toContain('7');
    expect(m.el.querySelector('[data-indicador="listas"]')?.textContent).toContain('lista activa');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin permiso del catálogo no pide ni pinta nada', async () => {
    const n = await montar([]);
    await asentar(n.f);
    n.ctl.expectNone(() => true);
    expect(n.el.querySelector('[data-indicadores-cat]')).toBeNull();
  });

  it('sin permiso de precios no pide las listas', async () => {
    const m = await montar(['cat.producto.consultar']);
    for (const r of await llegan(m.ctl, `${CAT}/conceptos`, 3)) r.flush(lista(2));
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${CAT}/listas-precio`);
    expect(m.el.querySelectorAll('[data-indicador]').length).toBe(3);
  });
});
