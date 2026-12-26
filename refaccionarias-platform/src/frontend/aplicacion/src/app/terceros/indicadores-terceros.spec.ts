import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { IndicadoresTerceros } from './indicadores-terceros';

/** Indicadores de «Terceros» (diseño 2026-12): solo lo que TER ya cuenta, con el permiso de cada lista. */
const TERCEROS = `${API}/ter/terceros`;
const UNIDADES = `${API}/ter/unidades`;
const lista = (total: number) => ({ datos: [], pagina: 1, tamano: 1, total });

async function llegan(ctl: HttpTestingController, url: string, n = 1) {
  const m: ReturnType<HttpTestingController['match']> = [];
  for (let i = 0; i < 400; i++) {
    m.push(...ctl.match((r) => r.url === url));
    if (m.length >= n) return m;
    await new Promise<void>((ok) => setTimeout(ok, 5));
  }
  throw new Error(`No llegó ${url}`);
}

async function montar(nombres: string[]) {
  const ctl = configurar([], { banderas: { terCat: true } });
  await conSesion(ctl, permisos(...nombres));
  const f = TestBed.createComponent(IndicadoresTerceros);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores de clientes, diseño 2026-12', () => {
  afterEach(() => {
    limpiar();
    document.querySelectorAll('app-indicadores-terceros').forEach((e) => e.remove());
  });

  it('con terceros y unidades: clientes, proveedores, incompletos y unidades, cada uno con su consulta', async () => {
    const m = await montar(['ter.tercero.consultar', 'ter.unidad.administrar']);
    for (const q of await llegan(m.ctl, TERCEROS, 3)) {
      const p = q.request.params;
      expect(p.get('tamano')).toBe('1');
      if (p.get('incompleto') === 'true') {
        expect(p.has('rol')).toBe(false);
        q.flush(lista(4));
      } else {
        expect(p.get('estado')).toBe('activo');
        q.flush(lista(p.get('rol') === 'cliente' ? 64 : 9));
      }
    }
    const u = (await llegan(m.ctl, UNIDADES))[0];
    expect(u.request.params.get('estado')).toBe('activa');
    u.flush(lista(38));
    await asentar(m.f);
    const ids = [...m.el.querySelectorAll('[data-indicador]')].map((e) =>
      e.getAttribute('data-indicador'),
    );
    expect(ids).toEqual(['clientes', 'proveedores', 'incompletos', 'unidades']);
    expect(m.el.querySelector('[data-indicador="clientes"]')?.textContent).toContain('64');
    expect(m.el.querySelector('[data-indicador="incompletos"]')?.textContent).toContain('4');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin permiso de unidades no las pide; un fallo deja fuera solo su indicador', async () => {
    const m = await montar(['ter.tercero.consultar']);
    for (const q of await llegan(m.ctl, TERCEROS, 3)) {
      if (q.request.params.get('rol') === 'proveedor')
        q.flush({}, { status: 500, statusText: 'x' });
      else q.flush(lista(2));
    }
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === UNIDADES);
    expect(
      [...m.el.querySelectorAll('[data-indicador]')].map((e) => e.getAttribute('data-indicador')),
    ).toEqual(['clientes', 'incompletos']);
  });
});
