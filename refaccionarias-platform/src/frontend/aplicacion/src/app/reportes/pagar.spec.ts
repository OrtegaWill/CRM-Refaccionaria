import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  ANTIGUEDAD,
  DEF_ANTIGUEDAD,
  DEF_POR_PAGAR,
  DEF_VENTAS,
  LISTA,
  POR_PAGAR,
  REP,
} from './datos-de-prueba';
import { rutasReportes } from './rutas';

async function montar(url: string, concedidos: string[], lista: object) {
  const ctl = configurar(rutasReportes, { banderas: { rep: true } });
  const p = TestBed.inject(SesionServicio).iniciar('ana', 'secreta-123');
  ctl.expectOne(`${API}/core/sesiones`).flush(respuestaDeInicio());
  await p;
  ctl.expectOne(`${API}/core/sesiones/permisos`).flush({ permisos: permisos(...concedidos) });
  await Promise.resolve();
  const h = await RouterTestingHarness.create();
  const nav = h.navigateByUrl(url);
  for (let i = 0; i < 400; i++) {
    await new Promise((r) => setTimeout(r));
    const q = ctl.match(REP);
    if (q.length) {
      q[0].flush(lista);
      break;
    }
  }
  await nav;
  await asentar(h.fixture);
  return { ctl, el: h.fixture.nativeElement as HTMLElement, f: h.fixture };
}

const TODOS = LISTA(DEF_VENTAS, DEF_POR_PAGAR, DEF_ANTIGUEDAD);
const BASE = ['rep.ventas.consultar'];
const PAGAR = [...BASE, 'rep.pagar.consultar'];
async function opcionesDeTipo(
  el: HTMLElement,
  f: Parameters<typeof asentar>[0],
): Promise<string[]> {
  const sel = el.querySelector<HTMLElement>('ui-selector [role="combobox"]')!;
  sel.click();
  await asentar(f);
  return [...document.querySelectorAll('[role="option"]')].map((o) => o.textContent?.trim() ?? '');
}
const de = (ctl: HttpTestingController, r: string) => ctl.match((q) => q.url === `${REP}/${r}`);

describe('Reportes de por pagar y antigüedad (IT-473, SPEC-REP-002)', () => {
  afterEach(limpiar);

  it('CP-REP-71: la lista los muestra con rep.pagar.consultar', async () => {
    const con = await montar('/reportes', PAGAR, TODOS);
    expect(con.el.textContent).toContain('Por pagar por proveedor');
    expect(con.el.textContent).toContain('Antigüedad de saldos');
  });

  it('CP-REP-71: sin rep.pagar.consultar la lista no los trae', async () => {
    const sin = await montar('/reportes', BASE, TODOS);
    expect(sin.el.textContent).toContain('Ventas por periodo');
    expect(sin.el.textContent).not.toContain('Por pagar por proveedor');
    expect(sin.el.textContent).not.toContain('Antigüedad de saldos');
  });

  it('el grupo «Por pagar» sale justo después de «Compras»', async () => {
    const compras = {
      ...DEF_POR_PAGAR,
      reporte: 'otro',
      titulo: 'Otro de compras',
      grupo: 'Compras',
    };
    const { el } = await montar(
      '/reportes',
      [...PAGAR, 'rep.compras.consultar'],
      LISTA(DEF_VENTAS, DEF_POR_PAGAR, compras),
    );
    const grupos = [...el.querySelectorAll('h3')].map((h) => h.textContent?.trim());
    expect(grupos).toEqual(['Ventas', 'Compras', 'Por pagar']);
  });

  it('solo rep.pagar.consultar basta para entrar a la sección', async () => {
    const { el } = await montar('/reportes', ['rep.pagar.consultar'], LISTA(DEF_POR_PAGAR));
    expect(el.textContent).toContain('Por pagar por proveedor');
  });

  it('por-pagar: manda soloVencidos tal cual, sin filtro de proveedor (sin opciones), y muestra lo del servidor', async () => {
    const { ctl, el, f } = await montar('/reportes/por-pagar?soloVencidos=true', PAGAR, TODOS);
    const q = de(ctl, 'por-pagar');
    expect(q.length).toBe(1);
    expect(q[0].request.params.get('soloVencidos')).toBe('true');
    expect(q[0].request.params.has('proveedorId')).toBe(false);
    q[0].flush(POR_PAGAR);
    await asentar(f);
    expect(el.textContent).toContain('1,830.47');
    expect(el.textContent).toContain('Saldo a favor');
    expect(el.textContent).not.toContain('Proveedor *');
  });

  it('antigüedad: pide tipo=pagar por omisión y pinta rango1..N dinámicos', async () => {
    const { ctl, el, f } = await montar('/reportes/antiguedad', PAGAR, TODOS);
    const q = de(ctl, 'antiguedad');
    expect(q[0].request.params.get('tipo')).toBe('pagar');
    q[0].flush(ANTIGUEDAD);
    await asentar(f);
    const ths = [...el.querySelectorAll('th')].map((t) => t.textContent ?? '');
    expect(ths.some((t) => t.includes('Rango A'))).toBe(true);
    expect(ths.some((t) => t.includes('Rango B'))).toBe(true);
    expect(el.textContent).toContain('351.55');
  });

  it('CP-REP-72: sin rep.caja.consultar no se ofrece cobrar y una dirección con cobrar vuelve a pagar', async () => {
    const { ctl, el, f } = await montar('/reportes/antiguedad?tipo=cobrar', PAGAR, TODOS);
    const q = de(ctl, 'antiguedad');
    expect(q[0].request.params.get('tipo')).toBe('pagar');
    q[0].flush(ANTIGUEDAD);
    await asentar(f);
    const ops = await opcionesDeTipo(el, f);
    expect(ops).toContain('Por pagar');
    expect(ops).not.toContain('Por cobrar');
  });

  it('con rep.caja.consultar, tipo=cobrar se manda', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/antiguedad?tipo=cobrar',
      [...PAGAR, 'rep.caja.consultar'],
      TODOS,
    );
    expect(de(ctl, 'antiguedad')[0].request.params.get('tipo')).toBe('cobrar');
    expect(await opcionesDeTipo(el, f)).toContain('Por cobrar');
  });

  it('CP-REP-73: un corte futuro no se manda y se avisa; uno pasado sí', async () => {
    const { ctl, el, f } = await montar('/reportes/antiguedad?corte=2999-01-01', PAGAR, TODOS);
    expect(de(ctl, 'antiguedad').length).toBe(0);
    expect(el.querySelector('[data-error-filtros]')?.textContent ?? '').toContain(
      'no puede ser futura',
    );
    expect(f).toBeTruthy();
  });

  it('CP-REP-73: un corte igual a hoy (2026-12-03) sí se manda', async () => {
    const { ctl } = await montar('/reportes/antiguedad?corte=2026-12-03', PAGAR, TODOS);
    expect(de(ctl, 'antiguedad')[0].request.params.get('corte')).toBe('2026-12-03');
  });

  it('corte pasado se manda tal cual', async () => {
    const { ctl } = await montar('/reportes/antiguedad?corte=2020-01-31', PAGAR, TODOS);
    expect(de(ctl, 'antiguedad')[0].request.params.get('corte')).toBe('2020-01-31');
  });

  it('BR-REP: sin rangos (422) muestra el mensaje en español, con la regla', async () => {
    const { ctl, el, f } = await montar('/reportes/antiguedad', PAGAR, TODOS);
    de(ctl, 'antiguedad')[0].flush(
      { codigo: 'rep.antiguedad.sin_rangos', mensaje: 'x' },
      { status: 422, statusText: 'Unprocessable' },
    );
    await asentar(f);
    expect(el.querySelector('[data-error]')?.textContent).toContain(
      'Aún no hay rangos de antigüedad configurados.',
    );
  });

  it('vacío: sin documentos muestra el estado vacío', async () => {
    const { ctl, el, f } = await montar('/reportes/por-pagar', PAGAR, TODOS);
    de(ctl, 'por-pagar')[0].flush({ ...POR_PAGAR, datos: [], total: 0 });
    await asentar(f);
    expect(el.querySelector('[data-vacio]')).not.toBeNull();
  });

  it('accesible (axe)', async () => {
    const { ctl, el, f } = await montar('/reportes/antiguedad', PAGAR, TODOS);
    de(ctl, 'antiguedad')[0].flush(ANTIGUEDAD);
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
