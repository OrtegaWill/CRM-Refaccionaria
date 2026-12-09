import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RouterTestingHarness } from '@angular/router/testing';
import { SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, configurar, limpiar, respuestaDeInicio } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import {
  ABIERTAS,
  DEF_ABIERTAS,
  DEF_COMPRAS_PROVEEDOR,
  DEF_PENDIENTES,
  DEF_VENTAS,
  LISTA,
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

const TODOS = LISTA(DEF_VENTAS, DEF_COMPRAS_PROVEEDOR, DEF_PENDIENTES, DEF_ABIERTAS);
const BASE = ['rep.ventas.consultar'];
const consulta = (ctl: HttpTestingController) =>
  ctl.match((r) => r.url === `${REP}/ordenes-abiertas`);

describe('Reportes de compras (IT-468, SPEC-REP-002 §5.1)', () => {
  afterEach(limpiar);

  it('CP-REP-61: la lista muestra el grupo Compras solo con rep.compras.consultar', async () => {
    const con = await montar('/reportes', [...BASE, 'rep.compras.consultar'], TODOS);
    expect(con.el.textContent).toContain('Compras por proveedor');
    expect(con.el.textContent).toContain('Pendientes de recibir');
    expect(con.el.textContent).toContain('Requisiciones y órdenes abiertas');
  });

  it('CP-REP-61: sin rep.compras.consultar la lista no trae los reportes de compras', async () => {
    const sin = await montar('/reportes', BASE, TODOS);
    expect(sin.el.textContent).toContain('Ventas por periodo');
    expect(sin.el.textContent).not.toContain('Pendientes de recibir');
    expect(sin.el.textContent).not.toContain('Compras por proveedor');
  });

  it('solo rep.compras.consultar basta para entrar a la sección', async () => {
    const { el } = await montar('/reportes', ['rep.compras.consultar'], LISTA(DEF_PENDIENTES));
    expect(el.textContent).toContain('Pendientes de recibir');
  });

  it('CP-REP-61: sin cat.costo.consultar no hay columna ni total de importe aunque el servidor lo mande', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/ordenes-abiertas',
      [...BASE, 'rep.compras.consultar'],
      TODOS,
    );
    const q = consulta(ctl);
    expect(q.length).toBe(1);
    q[0].flush(ABIERTAS);
    await asentar(f);
    expect(el.textContent).toContain('OC-0001');
    expect([...el.querySelectorAll('th')].some((t) => t.textContent?.includes('Importe'))).toBe(
      false,
    );
    expect(el.textContent).not.toContain('2,417.63');
    expect(el.textContent).not.toContain('2417.63');
  });

  it('con cat.costo.consultar sí aparece el importe', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/ordenes-abiertas',
      [...BASE, 'rep.compras.consultar', 'cat.costo.consultar'],
      TODOS,
    );
    consulta(ctl)[0].flush(ABIERTAS);
    await asentar(f);
    expect([...el.querySelectorAll('th')].some((t) => t.textContent?.includes('Importe'))).toBe(
      true,
    );
    expect(el.textContent).toContain('2,417.63');
  });

  it('el filtro «tipo» manda requisicion u orden tal cual; el de proveedor (sin opciones) no aparece', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/ordenes-abiertas?tipo=requisicion',
      [...BASE, 'rep.compras.consultar'],
      TODOS,
    );
    const q = consulta(ctl);
    expect(q[0].request.params.get('tipo')).toBe('requisicion');
    q[0].flush(ABIERTAS);
    await asentar(f);
    expect(el.textContent).toContain('Tipo');
    expect(el.textContent).not.toContain('Proveedor');
  });

  it('accesible (axe)', async () => {
    const { ctl, el, f } = await montar(
      '/reportes/ordenes-abiertas',
      [...BASE, 'rep.compras.consultar'],
      TODOS,
    );
    consulta(ctl)[0].flush(ABIERTAS);
    await asentar(f);
    expect(await violacionesAxe(el)).toEqual([]);
  });
});
